# Internal authentication migration

This branch starts the staged migration from Keycloak to ASP.NET Core Identity.

## First stage included
- Adds `ApplicationUser` with a GUID primary key, display name, mobile number, mobile-verification flag, active flag and creation timestamp.
- Adds ASP.NET Core Identity EF Core storage to the existing `VaghtNegarDbContext`.
- Registers the Identity user/role stores and a baseline password/lockout policy.
- Defines the existing application roles centrally.
- Keeps the existing Keycloak JWT/OIDC configuration and legacy `IdentityUserId` values unchanged. No account or appointment data is migrated or deleted in this stage.

## Important: not switched over yet
The application still authenticates through Keycloak until the next stages are implemented and tested. Do not remove Keycloak settings or its database yet. The new Identity tables must be created by an EF migration before using the new stores.

## Local migration generation
From the repository root:

```powershell
dotnet ef migrations add AddInternalIdentity --project .\src\VaghtNegar.Infrastructure\VaghtNegar.Infrastructure.csproj --startup-project .\src\VaghtNegar.API\VaghtNegar.API.csproj --context VaghtNegarDbContext
```

Review the generated migration before applying it. It should add the standard ASP.NET Core Identity tables and the new user profile columns/indexes; it must not drop or rename any existing VaghtNegar table or legacy identity column.

After reviewing the migration:

```powershell
dotnet ef database update --project .\src\VaghtNegar.Infrastructure\VaghtNegar.Infrastructure.csproj --startup-project .\src\VaghtNegar.API\VaghtNegar.API.csproj --context VaghtNegarDbContext
```

## Internal login implementation

This stage also adds:
- `POST /api/v1/internal-auth/login`: verifies mobile/password using ASP.NET Core Identity lockout checks and issues an eight-hour signed JWT.
- `POST /api/v1/internal-auth/doctor-accounts`: SuperAdmin-only account provisioning. Creates a Doctor-role account and links its GUID to the selected doctor record inside one database transaction; it cannot overwrite an existing link.
- `POST /api/v1/internal-auth/patient-accounts`: SuperAdmin-only account provisioning. Creates a Patient-role account and atomically links it to an active patient record. The supplied mobile must match the mobile already stored on that record, and staff must explicitly attest that they checked the patient's identity/mobile. This is not an OTP verification; `PhoneNumberConfirmed` and `IsMobileVerified` remain false.
- `POST /api/v1/internal-auth/bootstrap-superadmin`: one-time first-admin provisioning, protected by `Authentication:BootstrapSecret`; it creates the five application roles and the first SuperAdmin only when no SuperAdmin exists.
- The API accepts both legacy Keycloak bearer tokens and the new internal JWTs side by side.
- The Web app now uses an internal login screen at `/login`; the server exchanges credentials with the API, then creates an HttpOnly, Secure, SameSite=Lax cookie. The BFF forwards the internal access token to the API.
- The Keycloak OIDC handler and legacy token validation remain in place for rollback, but are no longer the default login flow.

### First local setup

After generating and reviewing the EF migration, set a one-time bootstrap secret and a strong JWT signing key in the API process environment. Do not commit either value:

```powershell
$env:Authentication__BootstrapSecret = "use-a-long-random-one-time-secret"
$env:Authentication__Jwt__SigningKey = "use-a-random-secret-at-least-32-bytes-long"
```

In Development, the API has a development-only fallback signing key if none is configured. Never use that fallback in production.

After applying the migration, create the first SuperAdmin once:

```powershell
$body = @{
  bootstrapSecret = $env:Authentication__BootstrapSecret
  mobileNumber = "09xxxxxxxxx"
  displayName = "مدیر سامانه"
  password = "A-strong-password-123"
} | ConvertTo-Json

Invoke-RestMethod -Method Post `
  -Uri "https://localhost:7180/api/v1/internal-auth/bootstrap-superadmin" `
  -ContentType "application/json" -Body $body
```

The bootstrap endpoint returns a conflict after the first SuperAdmin exists. Keep the bootstrap secret private and remove it from the process environment after use. Then open `https://localhost:7290/login` and sign in with the created mobile/password.

After login, a SuperAdmin can create a doctor's internal account through the clinic-management page. Patient accounts can be created from Admin > Patients; the action is visible only to SuperAdmin and the mobile number is read-only to prevent linking a different number. For API testing, the request shapes are below.

A SuperAdmin can also create a doctor's internal account through the API (Swagger in Development):

```json
{
  "doctorId": "GUID-OF-EXISTING-DOCTOR",
  "mobileNumber": "09xxxxxxxxx",
  "displayName": "نام پزشک",
  "password": "A-strong-password-123"
}
```

Send this body to `POST /api/v1/internal-auth/doctor-accounts` with the SuperAdmin bearer token. The endpoint creates the account with the Doctor role and links the account ID to that exact doctor record. The existing Keycloak link route remains available during transition.

### Current scope limitations

- Public self-registration is intentionally not enabled yet: the project has no SMS/OTP provider configured. Patient account creation is restricted to SuperAdmin and requires staff to attest that the supplied mobile matches the existing patient record. This is an operational identity check, not proof of OTP ownership.
- The first bootstrap account receives only the SuperAdmin role. Doctor and patient accounts are provisioned by SuperAdmin against existing records; public self-registration and automated phone verification remain future work.
- The internal JWT currently lasts eight hours; refresh-token rotation and revocation are not implemented yet. The Web session is bounded to the same lifetime.

## Next stages
1. Add internal registration/login/logout endpoints and short-lived signed access tokens.
2. Change the Web login flow to a secure HttpOnly cookie and have the BFF forward the internal access token.
3. Add controlled account provisioning for remaining staff roles; never allow public users to self-assign privileged roles.
4. Migrate existing Keycloak-linked Patient/Doctor accounts through a reviewed reconciliation process. Keep old Keycloak subject columns until reconciliation is complete.
5. Update booking, doctor portal, patient portal and medical-record identity resolution to use the internal user ID where any legacy assumptions remain.
6. Add real SMS/OTP verification before enabling public patient self-registration.
7. Test all roles and booking/payment flows, then remove Keycloak only in a separate final change.

## Account security

- Signed internal JWTs carry the Identity security stamp. The API checks the account's current active state and security stamp against the database whenever an internal JWT is validated.
- `POST /api/v1/internal-auth/change-password` requires the current password and applies the configured ASP.NET Core Identity password policy.
- A successful password change rotates the security stamp, invalidating every previously issued internal JWT for that account. The user must sign out of the Web cookie and sign in again with the new password.
- SuperAdmin can reset passwords for linked internal Patient and Doctor accounts through the administration pages. The operation uses ASP.NET Core Identity's password-reset token flow, applies the configured password policy, and rotates the security stamp to revoke existing sessions. The temporary password must be delivered securely to the account owner; Keycloak-only accounts must still be reset in Keycloak.
- This validation currently applies to internal VaghtNegar JWTs; legacy Keycloak tokens continue through the separate validation path during migration.

## Security notes
- Mobile verification is represented in the model but no SMS/OTP provider is configured by this change.
- SuperAdmin provisioning must be performed through a protected bootstrap process, not public registration.
- Existing Keycloak subject IDs are preserved for rollback and reconciliation.


## رمز اولیه بیمار و پزشک و اجبار تغییر رمز

- هنگام ایجاد حساب داخلی بیمار یا پزشک، کد ملی ۱۰ رقمی دریافت و checksum کد ملی ایران اعتبارسنجی می‌شود.
- کد ملی فقط برای ساخت رمز اولیه استفاده می‌شود؛ خود کد ملی به‌صورت متن ساده ذخیره نمی‌شود و Identity فقط password hash نمک‌دار را نگه می‌دارد.
- چون کد ملی فقط عدد است، برای همین رمز اولیه به‌صورت مستقیم با Identity PasswordHasher هش می‌شود و اعتبارسنجی رمز قوی برای رمزهای دائمی تضعیف نمی‌شود.
- حساب تازه با `MustChangePassword=true` ایجاد می‌شود. تا تغییر رمز، JWT بدون نقش‌های Patient/Doctor صادر می‌شود و وب‌اپ فقط صفحه امنیت حساب و درخواست تغییر رمز را در دسترس می‌گذارد.
- پس از تغییر رمز، پرچم پاک و SecurityStamp چرخانده می‌شود؛ کاربر باید خارج و با رمز جدید دوباره وارد شود.
- بازنشانی رمز توسط SuperAdmin نیز پرچم اجبار تغییر رمز را دوباره فعال و نشست‌های قبلی را باطل می‌کند.
- کد ملی در فرم ساخت حساب وارد می‌شود؛ تا وقتی فیلد مستقلی در پرونده بیمار/پزشک تعریف نشده، در پرونده ذخیره نمی‌شود.

برای اعمال تغییر مدل `ApplicationUser`، migration زیر را بسازید و اعمال کنید:

```powershell
dotnet ef migrations add AddMustChangePassword --project .\src\VaghtNegar.Infrastructure\VaghtNegar.Infrastructure.csproj --startup-project .\src\VaghtNegar.API\VaghtNegar.API.csproj --context VaghtNegarDbContext
dotnet ef database update --project .\src\VaghtNegar.Infrastructure\VaghtNegar.Infrastructure.csproj --startup-project .\src\VaghtNegar.API\VaghtNegar.API.csproj --context VaghtNegarDbContext
```
