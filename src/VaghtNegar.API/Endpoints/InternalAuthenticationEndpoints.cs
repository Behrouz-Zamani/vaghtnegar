using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using VaghtNegar.Infrastructure.Persistence.Identity;

namespace VaghtNegar.API.Endpoints;

public static class InternalAuthenticationEndpoints
{
    public static IEndpointRouteBuilder MapInternalAuthenticationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/internal-auth")
            .WithTags("Internal Authentication");

        group.MapPost("/login", async (
            InternalLoginRequest request,
            UserManager<ApplicationUser> users,
            IConfiguration configuration,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.MobileNumber) || string.IsNullOrWhiteSpace(request.Password))
                return Results.BadRequest(new { message = "شماره موبایل و رمز عبور الزامی است." });

            var mobile = NormalizeMobile(request.MobileNumber);
            var user = await users.Users.SingleOrDefaultAsync(x => x.MobileNumber == mobile, ct);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            if (!await users.CheckPasswordAsync(user, request.Password))
            {
                await users.AccessFailedAsync(user);
                return Results.Unauthorized();
            }

            await users.ResetAccessFailedCountAsync(user);
            var roles = await users.GetRolesAsync(user);
            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
                new(JwtRegisteredClaimNames.UniqueName, user.UserName ?? mobile),
                new("mobile_number", mobile),
                new("display_name", user.DisplayName)
            };
            claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

            var issuer = configuration["Authentication:Jwt:Issuer"] ?? "VaghtNegar";
            var audience = configuration["Authentication:Jwt:Audience"] ?? "VaghtNegar.Web";
            var key = configuration["Authentication:Jwt:SigningKey"] ??\n                (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Development"\n                    ? "VaghtNegar-Development-Only-Signing-Key-Change-Before-Production-2026"\n                    : null);
            if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
                return Results.Problem("کلید امضای JWT باید حداقل ۳۲ بایت باشد.", statusCode: 500);

            var expires = DateTime.UtcNow.AddMinutes(20);
            var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key));
            var token = new JwtSecurityToken(issuer, audience, claims,
                notBefore: DateTime.UtcNow, expires: expires,
                signingCredentials: new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256));

            return Results.Ok(new InternalLoginResponse(
                new JwtSecurityTokenHandler().WriteToken(token),
                expires,
                user.Id,
                user.DisplayName,
                mobile,
                roles));
        }).AllowAnonymous();

        return endpoints;
    }

    private static string NormalizeMobile(string value)
    {
        var result = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (character is >= '0' and <= '9') result.Append(character);
            else if (character is >= '۰' and <= '۹') result.Append((char)('0' + character - '۰'));
            else if (character is >= '٠' and <= '٩') result.Append((char)('0' + character - '٠'));
        }
        return result.ToString();
    }
}

public sealed record InternalLoginRequest(string MobileNumber, string Password);
public sealed record InternalLoginResponse(
    string AccessToken,
    DateTime ExpiresAtUtc,
    Guid UserId,
    string DisplayName,
    string MobileNumber,
    IReadOnlyList<string> Roles);
