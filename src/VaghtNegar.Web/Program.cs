using System.Security.Claims;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using VaghtNegar.Web.Components;
using VaghtNegar.Web.Services;

var builder = WebApplication.CreateBuilder(args);

var keycloakAuthority = builder.Configuration["Keycloak:Authority"]
    ?? "http://localhost:8080/realms/vaghtnegar";
var keycloakClientId = builder.Configuration["Keycloak:ClientId"] ?? "vaghtnegar-web";
var apiBaseUrl = builder.Configuration["Api:BaseUrl"] ?? "https://localhost:7180/";

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient("VaghtNegarApi", client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddScoped<VaghtNegarApiClient>();

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie(options =>
    {
        options.Cookie.Name = "__Host-VaghtNegar.Session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.SlidingExpiration = false;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.LoginPath = "/account/login";
        options.AccessDeniedPath = "/access-denied";
    })
    .AddOpenIdConnect(options =>
    {
        options.Authority = keycloakAuthority;
        options.ClientId = keycloakClientId;
        options.ResponseType = "code";
        options.UsePkce = true;
        // Keycloak local development can reject PAR requests before processing the
        // registered redirect URI. Keep PKCE enabled and bypass PAR in Development.
        options.PushedAuthorizationBehavior = builder.Environment.IsDevelopment()
            ? PushedAuthorizationBehavior.Disable
            : PushedAuthorizationBehavior.UseIfAvailable;
        options.SaveTokens = true;
        options.GetClaimsFromUserInfoEndpoint = true;
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.CallbackPath = "/signin-oidc";
        options.SignedOutCallbackPath = "/signout-callback-oidc";
        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Scope.Add("email");
        options.TokenValidationParameters = new TokenValidationParameters
        {
            NameClaimType = "preferred_username",
            RoleClaimType = ClaimTypes.Role,
            ValidateIssuer = true
        };
        options.Events = new OpenIdConnectEvents
        {
            // Realm roles are normally present in the access token, not necessarily
            // in the ID token used by OnTokenValidated. Read them after the ticket
            // has been created and SaveTokens has stored the access token.
            OnTicketReceived = context =>
            {
                var accessToken = context.Properties?.GetTokenValue("access_token");
                if (string.IsNullOrWhiteSpace(accessToken))
                    return Task.CompletedTask;

                var parts = accessToken.Split('.');
                if (parts.Length < 2)
                    return Task.CompletedTask;

                try
                {
                    var payload = parts[1].Replace('-', '+').Replace('_', '/');
                    payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
                    using var document = JsonDocument.Parse(Convert.FromBase64String(payload));

                    if (!document.RootElement.TryGetProperty("realm_access", out var realmAccess) ||
                        !realmAccess.TryGetProperty("roles", out var roles) ||
                        roles.ValueKind != JsonValueKind.Array)
                        return Task.CompletedTask;

                    var identity = context.Principal?.Identities
                        .FirstOrDefault(x => x.IsAuthenticated);
                    if (identity is null)
                        return Task.CompletedTask;

                    foreach (var role in roles.EnumerateArray())
                    {
                        if (role.ValueKind != JsonValueKind.String)
                            continue;

                        var value = role.GetString();
                        if (!string.IsNullOrWhiteSpace(value) &&
                            !identity.HasClaim(ClaimTypes.Role, value))
                        {
                            identity.AddClaim(new Claim(ClaimTypes.Role, value));
                        }
                    }
                }
                catch (Exception ex) when (ex is JsonException or FormatException)
                {
                    // Leave the user authenticated; authorization will deny access
                    // when the token does not contain a readable role claim.
                }

                return Task.CompletedTask;
            }
        };
    });

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();
app.UseAuthentication();
app.UseAuthorization();

// Accounts with an initial or reset password may only reach the password-change
// page (and its API call) until the password has been changed.
app.Use(async (context, next) =>
{
    var path = context.Request.Path;
    var passwordChangeRequired = context.User.Identity?.IsAuthenticated == true &&
        context.User.HasClaim("must_change_password", "true");
    var isAllowedDuringPasswordChange =
        path.StartsWithSegments("/account/security") ||
        path.StartsWithSegments("/account/logout") ||
        path.StartsWithSegments("/account/login") ||
        path.StartsWithSegments("/login") ||
        path.StartsWithSegments("/_blazor") ||
        path.StartsWithSegments("/bff/api/v1/internal-auth/change-password");

    if (passwordChangeRequired && !isAllowedDuringPasswordChange)
    {
        context.Response.Redirect("/account/security?required=true");
        return;
    }

    await next();
});

app.MapGet("/account/login", (string? returnUrl) =>
    Results.Redirect($"/login?returnUrl={Uri.EscapeDataString(IsLocalUrl(returnUrl) ? returnUrl! : "/")}"))
    .AllowAnonymous();

app.MapPost("/account/register", async (
    HttpRequest request,
    IHttpClientFactory clients,
    CancellationToken cancellationToken) =>
{
    if (!request.HasFormContentType)
        return Results.Redirect("/register?status=invalid");

    var form = await request.ReadFormAsync(cancellationToken);
    var firstName = form["firstName"].ToString().Trim();
    var lastName = form["lastName"].ToString().Trim();
    var mobileNumber = form["mobileNumber"].ToString().Trim();
    var birthDateText = form["birthDate"].ToString();
    DateOnly? birthDate = null;
    if (!string.IsNullOrWhiteSpace(birthDateText))
    {
        if (!DateOnly.TryParse(birthDateText, out var parsedBirthDate))
            return Results.Redirect("/register?status=invalid");
        birthDate = parsedBirthDate;
    }

    if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName) ||
        string.IsNullOrWhiteSpace(mobileNumber))
        return Results.Redirect("/register?status=invalid");

    try
    {
        using var apiResponse = await clients.CreateClient("VaghtNegarApi")
            .PostAsJsonAsync("api/v1/public/patient-registrations",
                new { firstName, lastName, mobileNumber, birthDate }, cancellationToken);

        if (apiResponse.StatusCode == System.Net.HttpStatusCode.Accepted)
            return Results.Redirect("/register?status=success");
        if (apiResponse.StatusCode == System.Net.HttpStatusCode.Conflict)
            return Results.Redirect("/register?status=exists");
        if (apiResponse.StatusCode == System.Net.HttpStatusCode.BadRequest)
            return Results.Redirect("/register?status=invalid");
        return Results.Redirect("/register?status=server");
    }
    catch (HttpRequestException)
    {
        return Results.Redirect("/register?status=connection");
    }
    catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
        return Results.Redirect("/register?status=connection");
    }
}).DisableAntiforgery().AllowAnonymous();

app.MapPost("/account/login", async (
    HttpRequest request,
    HttpContext context,
    IHttpClientFactory clients,
    CancellationToken cancellationToken) =>
{
    if (!request.HasFormContentType)
        return Results.Redirect("/login?error=invalid");

    var form = await request.ReadFormAsync(cancellationToken);
    var mobileNumber = form["mobileNumber"].ToString().Trim();
    var password = form["password"].ToString();
    var rememberValue = form["rememberMe"].ToString();
    var rememberMe = string.Equals(rememberValue, "true", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(rememberValue, "on", StringComparison.OrdinalIgnoreCase) || rememberValue == "1";
    var returnUrl = form["returnUrl"].ToString();

    if (string.IsNullOrWhiteSpace(mobileNumber) || string.IsNullOrWhiteSpace(password))
        return Results.Redirect("/login?error=invalid");

    try
    {
        using var apiResponse = await clients.CreateClient("VaghtNegarApi")
            .PostAsJsonAsync("api/v1/internal-auth/login",
                new { mobileNumber, password }, cancellationToken);

        if (!apiResponse.IsSuccessStatusCode)
        {
            var error = apiResponse.StatusCode == System.Net.HttpStatusCode.Unauthorized
                ? "invalid"
                : "server";
            return Results.Redirect($"/login?error={error}");
        }

        using var payload = await System.Text.Json.JsonDocument.ParseAsync(
            await apiResponse.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
        var root = payload.RootElement;
        var accessToken = root.GetProperty("accessToken").GetString();
        var userId = root.GetProperty("userId").GetGuid();
        var displayName = root.GetProperty("displayName").GetString() ?? "کاربر";
        var mobile = root.GetProperty("mobileNumber").GetString() ?? mobileNumber;
        var mustChangePassword = root.TryGetProperty("mustChangePassword", out var mustChangeElement) &&
            mustChangeElement.ValueKind == JsonValueKind.True;
        var roles = root.GetProperty("roles").EnumerateArray().Select(x => x.GetString())
            .Where(x => !string.IsNullOrWhiteSpace(x)).Cast<string>().ToArray();

        if (string.IsNullOrWhiteSpace(accessToken))
            return Results.Redirect("/login?error=server");

        var claims = new List<Claim>
        {
            new("sub", userId.ToString()),
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, displayName),
            new("preferred_username", mobile),
            new("mobile_number", mobile),
            new("must_change_password", mustChangePassword ? "true" : "false")
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var identity = new ClaimsIdentity(claims,
            CookieAuthenticationDefaults.AuthenticationScheme, ClaimTypes.Name, ClaimTypes.Role);
        var properties = new AuthenticationProperties
        {
            IsPersistent = rememberMe,
            AllowRefresh = true,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8)
        };
        properties.StoreTokens([new AuthenticationToken { Name = "access_token", Value = accessToken }]);

        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity), properties);

        return Results.Redirect(mustChangePassword
            ? "/account/security?required=true"
            : IsLocalUrl(returnUrl) ? returnUrl : "/");
    }
    catch (HttpRequestException)
    {
        return Results.Redirect("/login?error=connection");
    }
    catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
        return Results.Redirect("/login?error=connection");
    }
}).DisableAntiforgery().AllowAnonymous();

app.MapGet("/account/logout", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/");
}).RequireAuthorization();

// Anonymous proxy is deliberately restricted to public doctor discovery and booking-hold endpoints.
app.MapMethods("/public-bff/{**path}", ["GET", "POST"], async (
    HttpContext context,
    IHttpClientFactory clients,
    string? path,
    CancellationToken cancellationToken) =>
{
    var allowed = !string.IsNullOrWhiteSpace(path) &&
        (path.Equals("api/v1/doctors", StringComparison.OrdinalIgnoreCase) ||
         path.StartsWith("api/v1/doctors/", StringComparison.OrdinalIgnoreCase) &&
         path.Contains("/schedule/available-slots", StringComparison.OrdinalIgnoreCase) ||
         path.StartsWith("api/v1/booking-requests/", StringComparison.OrdinalIgnoreCase));
    if (!allowed) return Results.NotFound();

    var target = new Uri(new Uri(apiBaseUrl), path + context.Request.QueryString);
    using var outgoing = new HttpRequestMessage(new HttpMethod(context.Request.Method), target);
    if (context.Request.ContentLength is > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding"))
    {
        outgoing.Content = new StreamContent(context.Request.Body);
        if (!string.IsNullOrWhiteSpace(context.Request.ContentType))
            outgoing.Content.Headers.TryAddWithoutValidation("Content-Type", context.Request.ContentType);
    }

    using var response = await clients.CreateClient("VaghtNegarApi")
        .SendAsync(outgoing, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    var payload = await response.Content.ReadAsStringAsync(cancellationToken);
    return Results.Content(payload, response.Content.Headers.ContentType?.ToString() ?? "application/json",
        System.Text.Encoding.UTF8, (int)response.StatusCode);
}).AllowAnonymous();

// A fixed-origin backend-for-frontend proxy. The destination host is configured by the server,
// never supplied by the browser. API authorization remains enforced by the API itself.
app.MapMethods("/bff/{**path}", ["GET", "POST", "PUT", "PATCH"], async (
    HttpContext context,
    IHttpClientFactory clients,
    string? path,
    CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(path) || !path.StartsWith("api/v1/", StringComparison.OrdinalIgnoreCase))
        return Results.NotFound();

    var accessToken = await context.GetTokenAsync("access_token");
    if (string.IsNullOrWhiteSpace(accessToken))
        return Results.Unauthorized();

    var target = new Uri(new Uri(apiBaseUrl), path + context.Request.QueryString);
    using var outgoing = new HttpRequestMessage(new HttpMethod(context.Request.Method), target);
    outgoing.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

    if (context.Request.ContentLength is > 0 || context.Request.Headers.ContainsKey("Transfer-Encoding"))
    {
        outgoing.Content = new StreamContent(context.Request.Body);
        if (!string.IsNullOrWhiteSpace(context.Request.ContentType))
            outgoing.Content.Headers.TryAddWithoutValidation("Content-Type", context.Request.ContentType);
    }

    using var response = await clients.CreateClient("VaghtNegarApi")
        .SendAsync(outgoing, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    var payload = await response.Content.ReadAsStringAsync(cancellationToken);
    var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";
    return Results.Content(payload, contentType, System.Text.Encoding.UTF8, (int)response.StatusCode);
}).RequireAuthorization();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

static bool IsLocalUrl(string? value) =>
    !string.IsNullOrWhiteSpace(value) &&
    value.StartsWith('/') &&
    !value.StartsWith("//", StringComparison.Ordinal) &&
    !value.StartsWith("/\\", StringComparison.Ordinal);

public sealed record InternalWebLoginRequest(string MobileNumber, string Password, bool RememberMe = false, string? ReturnUrl = null);
