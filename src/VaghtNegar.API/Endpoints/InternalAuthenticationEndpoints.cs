using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;
using VaghtNegar.Infrastructure.Persistence.Identity;
using VaghtNegar.Infrastructure.Persistence;

namespace VaghtNegar.API.Endpoints;

public static class InternalAuthenticationEndpoints
{
    public static IEndpointRouteBuilder MapInternalAuthenticationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/internal-auth")
            .WithTags("Internal Authentication");

        group.MapPost("/bootstrap-superadmin", async (
            BootstrapSuperAdminRequest request,
            IConfiguration configuration,
            UserManager<ApplicationUser> users,
            RoleManager<IdentityRole<Guid>> roles,
            CancellationToken ct) =>
        {
            var configuredSecret = configuration["Authentication:BootstrapSecret"];
            if (string.IsNullOrWhiteSpace(configuredSecret) ||
                string.IsNullOrWhiteSpace(request.BootstrapSecret) ||
                !CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(configuredSecret),
                    Encoding.UTF8.GetBytes(request.BootstrapSecret)))
                return Results.Unauthorized();

            if (await users.GetUsersInRoleAsync(ApplicationRoles.SuperAdmin) is { Count: > 0 })
                return Results.Conflict(new { message = "حساب مدیر ارشد قبلاً ایجاد شده است." });

            var mobile = NormalizeMobile(request.MobileNumber);
            if (mobile.Length < 10 || string.IsNullOrWhiteSpace(request.DisplayName))
                return Results.BadRequest(new { message = "نام و شماره موبایل معتبر الزامی است." });

            foreach (var roleName in ApplicationRoles.All)
            {
                if (await roles.RoleExistsAsync(roleName)) continue;
                var roleResult = await roles.CreateAsync(new IdentityRole<Guid>(roleName));
                if (!roleResult.Succeeded)
                    return Results.Problem("ایجاد نقش‌های سامانه ناموفق بود.", statusCode: 500);
            }

            var user = new ApplicationUser
            {
                UserName = mobile,
                MobileNumber = mobile,
                DisplayName = request.DisplayName.Trim(),
                IsActive = true,
                PhoneNumber = mobile,
                PhoneNumberConfirmed = false
            };
            var createResult = await users.CreateAsync(user, request.Password);
            if (!createResult.Succeeded)
                return Results.ValidationProblem(createResult.Errors
                    .GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray()));

            var addRole = await users.AddToRoleAsync(user, ApplicationRoles.SuperAdmin);
            if (!addRole.Succeeded)
            {
                await users.DeleteAsync(user);
                return Results.Problem("اختصاص نقش مدیر ارشد ناموفق بود.", statusCode: 500);
            }

            return Results.Created("/api/v1/internal-auth/bootstrap-superadmin",
                new { userId = user.Id, mobileNumber = mobile, role = ApplicationRoles.SuperAdmin });
        }).AllowAnonymous();

        group.MapPost("/doctor-accounts", async (
            CreateInternalDoctorAccountRequest request,
            UserManager<ApplicationUser> users,
            RoleManager<IdentityRole<Guid>> roles,
            VaghtNegarDbContext db,
            CancellationToken ct) =>
        {
            var mobile = NormalizeMobile(request.MobileNumber);
            var nationalId = NormalizeNationalId(request.NationalId);
            if (request.DoctorId == Guid.Empty || mobile.Length < 10 ||
                string.IsNullOrWhiteSpace(request.DisplayName) || !IsValidIranianNationalId(nationalId))
                return Results.BadRequest(new { message = "شناسه پزشک، نام، موبایل و کد ملی معتبر الزامی است." });

            var doctor = await db.Doctors.SingleOrDefaultAsync(x => x.Id == request.DoctorId, ct);
            if (doctor is null) return Results.NotFound(new { message = "پرونده پزشک پیدا نشد." });
            if (!string.IsNullOrWhiteSpace(doctor.IdentityUserId))
                return Results.Conflict(new { message = "این پزشک از قبل به یک حساب کاربری متصل است." });
            if (await users.Users.AnyAsync(x => x.MobileNumber == mobile, ct))
                return Results.Conflict(new { message = "این شماره موبایل قبلاً برای یک حساب ثبت شده است." });

            if (!await roles.RoleExistsAsync(ApplicationRoles.Doctor))
                return Results.Problem("نقش Doctor ایجاد نشده است؛ ابتدا حساب مدیر ارشد را راه‌اندازی کنید.", statusCode: 500);

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var user = new ApplicationUser
            {
                UserName = mobile,
                MobileNumber = mobile,
                PhoneNumber = mobile,
                DisplayName = request.DisplayName.Trim(),
                IsActive = true,
                PhoneNumberConfirmed = false,
                MustChangePassword = true
            };

            var createResult = await CreateWithInitialNationalIdAsync(users, user, nationalId);
            if (!createResult.Succeeded)
                return Results.ValidationProblem(createResult.Errors
                    .GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray()));

            var roleResult = await users.AddToRoleAsync(user, ApplicationRoles.Doctor);
            if (!roleResult.Succeeded)
                return Results.Problem("اختصاص نقش پزشک ناموفق بود.", statusCode: 500);

            doctor.LinkIdentity(user.Id.ToString());
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return Results.Created($"/api/v1/doctors/{doctor.Id}/internal-account",
                new { doctorId = doctor.Id, userId = user.Id, mobileNumber = mobile, role = ApplicationRoles.Doctor });
        })
        .RequireAuthorization(policy => policy.RequireRole(ApplicationRoles.SuperAdmin))
        .WithName("CreateInternalDoctorAccount")
        .WithSummary("ایجاد حساب داخلی پزشک و اتصال اتمیک آن به پرونده پزشک.");

        group.MapPost("/patient-accounts", async (
            CreateInternalPatientAccountRequest request,
            UserManager<ApplicationUser> users,
            RoleManager<IdentityRole<Guid>> roles,
            VaghtNegarDbContext db,
            CancellationToken ct) =>
        {
            var mobile = NormalizeMobile(request.MobileNumber ?? string.Empty);
            var nationalId = NormalizeNationalId(request.NationalId);
            if (request.PatientId == Guid.Empty || mobile.Length < 10 || mobile.Length > 20 ||
                string.IsNullOrWhiteSpace(request.DisplayName) || !IsValidIranianNationalId(nationalId))
                return Results.BadRequest(new { message = "شناسه بیمار، نام، موبایل و کد ملی معتبر الزامی است." });

            if (!request.MobileNumberVerifiedByStaff)
                return Results.BadRequest(new { message = "پیش از ایجاد حساب، تطبیق شماره موبایل بیمار باید توسط کارمند مجاز تأیید شود." });

            var patient = await db.Patients.SingleOrDefaultAsync(x => x.Id == request.PatientId, ct);
            if (patient is null)
                return Results.NotFound(new { message = "پرونده بیمار پیدا نشد." });
            if (!patient.IsActive)
                return Results.Conflict(new { message = "برای پرونده غیرفعال امکان ایجاد حساب وجود ندارد." });
            if (!string.IsNullOrWhiteSpace(patient.IdentityUserId))
                return Results.Conflict(new { message = "این بیمار از قبل به یک حساب کاربری متصل است." });
            if (!string.Equals(NormalizeMobile(patient.MobileNumber), mobile, StringComparison.Ordinal))
                return Results.BadRequest(new { message = "شماره موبایل حساب باید با شماره ثبت‌شده در پرونده بیمار یکسان باشد؛ ابتدا پرونده را ویرایش کنید." });
            if (await users.Users.AnyAsync(x => x.MobileNumber == mobile, ct))
                return Results.Conflict(new { message = "این شماره موبایل قبلاً برای یک حساب ثبت شده است." });

            if (!await roles.RoleExistsAsync(ApplicationRoles.Patient))
                return Results.Problem("نقش Patient ایجاد نشده است؛ ابتدا حساب مدیر ارشد را راه‌اندازی کنید.", statusCode: 500);

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var user = new ApplicationUser
            {
                UserName = mobile,
                MobileNumber = mobile,
                PhoneNumber = mobile,
                DisplayName = request.DisplayName.Trim(),
                IsActive = true,
                // Staff confirmation is an operational identity check, not an OTP.
                // Keep Identity's phone-confirmed flag false until a real verification flow exists.
                PhoneNumberConfirmed = false,
                IsMobileVerified = false,
                MustChangePassword = true
            };

            var createResult = await CreateWithInitialNationalIdAsync(users, user, nationalId);
            if (!createResult.Succeeded)
                return Results.ValidationProblem(createResult.Errors
                    .GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray()));

            var roleResult = await users.AddToRoleAsync(user, ApplicationRoles.Patient);
            if (!roleResult.Succeeded)
                return Results.Problem("اختصاص نقش بیمار ناموفق بود.", statusCode: 500);

            patient.LinkIdentityAccount(user.Id.ToString(), mobileNumberVerified: true);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return Results.Created($"/api/v1/patients/{patient.Id}/internal-account",
                new
                {
                    patientId = patient.Id,
                    userId = user.Id,
                    mobileNumber = mobile,
                    role = ApplicationRoles.Patient,
                    phoneNumberConfirmed = user.PhoneNumberConfirmed
                });
        })
        .RequireAuthorization(policy => policy.RequireRole(ApplicationRoles.SuperAdmin))
        .WithName("CreateInternalPatientAccount")
        .WithSummary("ایجاد حساب داخلی بیمار و اتصال اتمیک آن به پرونده بیمار.");

        group.MapPost("/login", async (
            InternalLoginRequest request,
            UserManager<ApplicationUser> users,
            SignInManager<ApplicationUser> signInManager,
            IConfiguration configuration,
            IWebHostEnvironment environment,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.MobileNumber) || string.IsNullOrWhiteSpace(request.Password))
                return Results.BadRequest(new { message = "شماره موبایل و رمز عبور الزامی است." });

            var mobile = NormalizeMobile(request.MobileNumber);
            var user = await users.Users.SingleOrDefaultAsync(x => x.MobileNumber == mobile, ct);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            var passwordCheck = await signInManager.CheckPasswordSignInAsync(
                user, request.Password, lockoutOnFailure: true);
            if (!passwordCheck.Succeeded)
                return Results.Unauthorized();
            var roles = await users.GetRolesAsync(user);
            var mustChangePassword = user.MustChangePassword;
            var effectiveRoles = mustChangePassword ? Array.Empty<string>() : roles.ToArray();
            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
                new(JwtRegisteredClaimNames.UniqueName, user.UserName ?? mobile),
                new("preferred_username", mobile),
                new("mobile_number", mobile),
                new("display_name", user.DisplayName),
                new("security_stamp", user.SecurityStamp ?? string.Empty),
                new("must_change_password", mustChangePassword ? "true" : "false")
            };
            claims.AddRange(effectiveRoles.Select(role => new Claim("role", role)));

            var issuer = configuration["Authentication:Jwt:Issuer"] ?? "VaghtNegar";
            var audience = configuration["Authentication:Jwt:Audience"] ?? "VaghtNegar.Web";
            var key = configuration["Authentication:Jwt:SigningKey"] ??
                (environment.IsDevelopment()
                    ? "VaghtNegar-Development-Only-Signing-Key-Change-Before-Production-2026"
                    : null);
            if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
                return Results.Problem("کلید امضای JWT باید حداقل ۳۲ بایت باشد.", statusCode: 500);

            var expires = DateTime.UtcNow.AddHours(8);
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
                mustChangePassword,
                effectiveRoles));
        }).AllowAnonymous();

        group.MapPost("/patient-accounts/{patientId:guid}/reset-password", async (
            Guid patientId,
            ResetInternalAccountPasswordRequest request,
            VaghtNegarDbContext db,
            UserManager<ApplicationUser> users,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.NewPassword))
                return Results.BadRequest(new { message = "رمز عبور جدید الزامی است." });

            var patient = await db.Patients.SingleOrDefaultAsync(x => x.Id == patientId, ct);
            if (patient is null) return Results.NotFound(new { message = "پرونده بیمار پیدا نشد." });
            if (!Guid.TryParse(patient.IdentityUserId, out var userId))
                return Results.Conflict(new { message = "برای این بیمار حساب داخلی متصل نشده است." });

            var user = await users.FindByIdAsync(userId.ToString());
            if (user is null || !user.IsActive || !await users.IsInRoleAsync(user, ApplicationRoles.Patient))
                return Results.Conflict(new { message = "حساب داخلی فعال بیمار پیدا نشد." });

            var resetToken = await users.GeneratePasswordResetTokenAsync(user);
            var resetResult = await users.ResetPasswordAsync(user, resetToken, request.NewPassword);
            if (!resetResult.Succeeded)
                return Results.ValidationProblem(resetResult.Errors
                    .GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray()));

            user.MustChangePassword = true;
            await users.UpdateAsync(user);
            await users.UpdateSecurityStampAsync(user);
            return Results.Ok(new { message = "رمز عبور بیمار بازنشانی شد؛ ورود بعدی فقط برای تغییر رمز مجاز است." });
        })
        .RequireAuthorization(policy => policy.RequireRole(ApplicationRoles.SuperAdmin))
        .WithName("ResetInternalPatientPassword")
        .WithSummary("بازنشانی رمز حساب داخلی بیمار و ابطال نشست‌های قبلی.");

        group.MapPost("/doctor-accounts/{doctorId:guid}/reset-password", async (
            Guid doctorId,
            ResetInternalAccountPasswordRequest request,
            VaghtNegarDbContext db,
            UserManager<ApplicationUser> users,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.NewPassword))
                return Results.BadRequest(new { message = "رمز عبور جدید الزامی است." });

            var doctor = await db.Doctors.SingleOrDefaultAsync(x => x.Id == doctorId, ct);
            if (doctor is null) return Results.NotFound(new { message = "پرونده پزشک پیدا نشد." });
            if (!Guid.TryParse(doctor.IdentityUserId, out var userId))
                return Results.Conflict(new { message = "برای این پزشک حساب داخلی متصل نشده است." });

            var user = await users.FindByIdAsync(userId.ToString());
            if (user is null || !user.IsActive || !await users.IsInRoleAsync(user, ApplicationRoles.Doctor))
                return Results.Conflict(new { message = "حساب داخلی فعال پزشک پیدا نشد." });

            var resetToken = await users.GeneratePasswordResetTokenAsync(user);
            var resetResult = await users.ResetPasswordAsync(user, resetToken, request.NewPassword);
            if (!resetResult.Succeeded)
                return Results.ValidationProblem(resetResult.Errors
                    .GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray()));

            user.MustChangePassword = true;
            await users.UpdateAsync(user);
            await users.UpdateSecurityStampAsync(user);
            return Results.Ok(new { message = "رمز عبور پزشک بازنشانی شد؛ ورود بعدی فقط برای تغییر رمز مجاز است." });
        })
        .RequireAuthorization(policy => policy.RequireRole(ApplicationRoles.SuperAdmin))
        .WithName("ResetInternalDoctorPassword")
        .WithSummary("بازنشانی رمز حساب داخلی پزشک و ابطال نشست‌های قبلی.");

        group.MapPost("/change-password", async (
            ChangeInternalPasswordRequest request,
            ClaimsPrincipal principal,
            UserManager<ApplicationUser> users,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.CurrentPassword) ||
                string.IsNullOrWhiteSpace(request.NewPassword))
                return Results.BadRequest(new { message = "رمز عبور فعلی و رمز عبور جدید الزامی است." });

            var subject = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
            var tokenSecurityStamp = principal.FindFirstValue("security_stamp");
            if (!Guid.TryParse(subject, out var userId) || string.IsNullOrWhiteSpace(tokenSecurityStamp))
                return Results.Unauthorized();

            var user = await users.FindByIdAsync(userId.ToString());
            if (user is null || !user.IsActive ||
                !string.Equals(user.SecurityStamp, tokenSecurityStamp, StringComparison.Ordinal))
                return Results.Unauthorized();

            var changeResult = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
            if (!changeResult.Succeeded)
                return Results.ValidationProblem(changeResult.Errors
                    .GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray()));

            // After changing the initial or reset password, unlock the account's normal roles.
            user.MustChangePassword = false;
            await users.UpdateAsync(user);

            // Rotate the security stamp so every previously issued internal JWT is rejected.
            await users.UpdateSecurityStampAsync(user);

            return Results.Ok(new
            {
                message = "رمز عبور تغییر کرد. برای ادامه، دوباره وارد شوید."
            });
        })
        .RequireAuthorization()
        .WithName("ChangeInternalPassword")
        .WithSummary("تغییر رمز عبور حساب داخلی و بی‌اعتبارسازی نشست‌های قبلی.");

        return endpoints;
    }

    private static async Task<IdentityResult> CreateWithInitialNationalIdAsync(
        UserManager<ApplicationUser> users,
        ApplicationUser user,
        string nationalId)
    {
        // National IDs are digits-only and intentionally bypass the normal strong-password
        // validator for first login only. Identity still stores only its salted password hash.
        var createResult = await users.CreateAsync(user);
        if (!createResult.Succeeded) return createResult;

        user.PasswordHash = users.PasswordHasher.HashPassword(user, nationalId);
        var passwordResult = await users.UpdateAsync(user);
        if (!passwordResult.Succeeded)
            await users.DeleteAsync(user);

        return passwordResult;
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

    private static string NormalizeNationalId(string? value)
    {
        var result = new StringBuilder(value?.Length ?? 0);
        foreach (var character in value ?? string.Empty)
        {
            if (character is >= '0' and <= '9') result.Append(character);
            else if (character is >= '۰' and <= '۹') result.Append((char)('0' + character - '۰'));
            else if (character is >= '٠' and <= '٩') result.Append((char)('0' + character - '٠'));
            else return string.Empty;
        }
        return result.ToString();
    }

    private static bool IsValidIranianNationalId(string value)
    {
        if (value.Length != 10 || value.Distinct().Count() == 1) return false;
        var sum = 0;
        for (var i = 0; i < 9; i++) sum += (value[i] - '0') * (10 - i);
        var remainder = sum % 11;
        var checkDigit = value[9] - '0';
        return remainder < 2 ? checkDigit == remainder : checkDigit == 11 - remainder;
    }
}

public sealed record InternalLoginRequest(string MobileNumber, string Password);
public sealed record InternalLoginResponse(
    string AccessToken,
    DateTime ExpiresAtUtc,
    Guid UserId,
    string DisplayName,
    string MobileNumber,
    bool MustChangePassword,
    IReadOnlyList<string> Roles);

public sealed record BootstrapSuperAdminRequest(string BootstrapSecret, string MobileNumber, string DisplayName, string Password);

public sealed record CreateInternalDoctorAccountRequest(Guid DoctorId, string MobileNumber, string DisplayName, string NationalId);
public sealed record CreateInternalPatientAccountRequest(
    Guid PatientId,
    string MobileNumber,
    string DisplayName,
    string NationalId,
    bool MobileNumberVerifiedByStaff);

public sealed record ResetInternalAccountPasswordRequest(string NewPassword);
public sealed record ChangeInternalPasswordRequest(string CurrentPassword, string NewPassword);
