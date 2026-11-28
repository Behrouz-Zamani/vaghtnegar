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

## Next stages
1. Add internal registration/login/logout endpoints and short-lived signed access tokens.
2. Change the Web login flow to a secure HttpOnly cookie and have the BFF forward the internal access token.
3. Add controlled account provisioning and role assignment for staff; never allow public users to self-assign privileged roles.
4. Link Patient/Doctor rows to the new internal user GUID using explicit verified mappings. Keep old Keycloak subject columns until reconciliation is complete.
5. Update booking, doctor portal, patient portal and medical-record identity resolution to use the internal user ID.
6. Test all roles and booking/payment flows, then remove Keycloak only in a separate final change.

## Security notes
- Mobile verification is represented in the model but no SMS/OTP provider is configured by this change.
- SuperAdmin provisioning must be performed through a protected bootstrap process, not public registration.
- Existing Keycloak subject IDs are preserved for rollback and reconciliation.
