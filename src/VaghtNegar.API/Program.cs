using System.Security.Claims;
using System.Text.Json;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using VaghtNegar.API.Endpoints;
using VaghtNegar.Application;
using VaghtNegar.Infrastructure;
using VaghtNegar.Infrastructure.Persistence;
using VaghtNegar.Infrastructure.Persistence.Identity;

var builder = WebApplication.CreateBuilder(args);

var keycloakAuthority = builder.Configuration["Keycloak:Authority"]
    ?? "http://localhost:8080/realms/vaghtnegar";
var keycloakAudience = builder.Configuration["Keycloak:Audience"] ?? "vaghtnegar-api";
var internalIssuer = builder.Configuration["Authentication:Jwt:Issuer"] ?? "VaghtNegar";
var internalAudience = builder.Configuration["Authentication:Jwt:Audience"] ?? "VaghtNegar.Web";
var internalSigningKey = builder.Configuration["Authentication:Jwt:SigningKey"] ??
    (builder.Environment.IsDevelopment()
        ? "VaghtNegar-Development-Only-Signing-Key-Change-Before-Production-2026"
        : throw new InvalidOperationException("Authentication:Jwt:SigningKey must be configured outside Development."));

builder.Services.AddSwaggerGen();
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddAuthentication("BearerOrInternal")
    .AddPolicyScheme("BearerOrInternal", "Keycloak or VaghtNegar JWT", options =>
    {
        options.ForwardDefaultSelector = context =>
        {
            var header = context.Request.Headers.Authorization.ToString();
            if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler()
                        .ReadJwtToken(header["Bearer ".Length..].Trim());
                    if (string.Equals(token.Issuer, internalIssuer, StringComparison.Ordinal))
                        return "InternalBearer";
                }
                catch (Microsoft.IdentityModel.Tokens.SecurityTokenException) { }
                catch (ArgumentException) { }
            }
            return "KeycloakBearer";
        };
    })
    .AddJwtBearer("KeycloakBearer", options =>
    {
        options.Authority = keycloakAuthority;
        options.Audience = keycloakAudience;
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = keycloakAuthority,
            ValidateAudience = true,
            ValidAudience = keycloakAudience,
            ValidateLifetime = true,
            NameClaimType = "preferred_username",
            RoleClaimType = ClaimTypes.Role,
            ClockSkew = TimeSpan.FromSeconds(60)
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                var identity = context.Principal?.Identity as ClaimsIdentity;
                var realmAccess = context.Principal?.FindFirst("realm_access")?.Value;
                if (identity is not null && !string.IsNullOrWhiteSpace(realmAccess))
                {
                    try
                    {
                        using var document = JsonDocument.Parse(realmAccess);
                        if (document.RootElement.TryGetProperty("roles", out var roles) &&
                            roles.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var role in roles.EnumerateArray())
                            {
                                if (role.ValueKind != JsonValueKind.String) continue;
                                var roleName = role.GetString();
                                if (!string.IsNullOrWhiteSpace(roleName) &&
                                    !identity.HasClaim(ClaimTypes.Role, roleName))
                                    identity.AddClaim(new Claim(ClaimTypes.Role, roleName));
                            }
                        }
                    }
                    catch (JsonException) { context.Fail("The realm_access claim is malformed."); }
                }
                return Task.CompletedTask;
            }
        };
    })
    .AddJwtBearer("InternalBearer", options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = internalIssuer,
            ValidateAudience = true,
            ValidAudience = internalAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(internalSigningKey)),
            ValidateLifetime = true,
            NameClaimType = JwtRegisteredClaimNames.UniqueName,
            RoleClaimType = "role",
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var subject = context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                var securityStamp = context.Principal?.FindFirst("security_stamp")?.Value;
                if (!Guid.TryParse(subject, out var userId) || string.IsNullOrWhiteSpace(securityStamp))
                {
                    context.Fail("The internal token is missing required account claims.");
                    return;
                }

                await using var scope = context.HttpContext.RequestServices.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<VaghtNegarDbContext>();
                var accountIsValid = await db.Users.AsNoTracking().AnyAsync(
                    user => user.Id == userId && user.IsActive && user.SecurityStamp == securityStamp,
                    context.HttpContext.RequestAborted);

                if (!accountIsValid)
                    context.Fail("The internal account is inactive or its security session has been revoked.");
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("public-patient-registration", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(10),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "application/json; charset=utf-8";
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { message = "تعداد درخواست‌های ثبت‌نام بیش از حد مجاز است. لطفاً ۱۰ دقیقه دیگر دوباره تلاش کنید." },
            cancellationToken);
    };
});

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    //app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/", () => Results.Ok(new
{
    application = "VaghtNegar",
    status = "running",
    version = "0.7.0",
    documentation = "/openapi/v1.json"
})).WithName("GetApiInfo");

app.MapGet("/health/live", () => Results.Ok(new { status = "Healthy" }))
    .WithName("Liveness");

app.MapGet("/health/ready", async (VaghtNegarDbContext db, CancellationToken cancellationToken) =>
{
    var canConnect = await db.Database.CanConnectAsync(cancellationToken);
    return canConnect
        ? Results.Ok(new { status = "Ready", database = "Connected" })
        : Results.Problem(title: "Database unavailable", statusCode: StatusCodes.Status503ServiceUnavailable);
}).WithName("Readiness");

app.MapGet("/api/v1/auth/me", (ClaimsPrincipal user) =>
{
    var roles = user.FindAll(ClaimTypes.Role).Concat(user.FindAll("role")).Select(claim => claim.Value).Distinct().ToArray();
    return Results.Ok(new
    {
        subject = user.FindFirst("sub")?.Value,
        username = user.FindFirst("preferred_username")?.Value,
        email = user.FindFirst("email")?.Value,
        emailVerified = bool.TryParse(user.FindFirst("email_verified")?.Value, out var verified) && verified,
        roles
    });
})
.RequireAuthorization()
.WithTags("Authentication")
.WithName("GetCurrentUser")
.WithSummary("Ø§Ø·Ù„Ø§Ø¹Ø§Øª Ù‡ÙˆÛŒØª Ú©Ø§Ø±Ø¨Ø± ÙˆØ§Ø±Ø¯Ø´Ø¯Ù‡");

app.MapInternalAuthenticationEndpoints();
app.MapClinicEndpoints();
app.MapDoctorEndpoints();
app.MapDoctorPortalEndpoints();
app.MapPatientEndpoints();
app.MapSchedulingEndpoints();
app.MapAppointmentBookingEndpoints();
app.MapAppointmentPaymentEndpoints();
app.MapAppointmentManagementEndpoints();
app.MapPatientPortalEndpoints();
app.MapMedicalRecordEndpoints();

app.Run();

public partial class Program { }


