# iCare API

For coordinated local startup, double-click `Start-ICare.cmd` or run `npm start` in the updated sibling ICare.Web workspace. The launcher starts the API, waits for health, then starts Angular, and cleans up processes it creates on exit. See [development startup](docs/development-startup.md).

Login integration uses POST `/api/auth/login` and `is_security.fsp_sms_user_profile_gk` (User Id input, profile cursor output). Development profile login now opens Home for an active, open matching profile and labels the session as a preview; passwords are not verified in this mode. Production requires the existing application's password verifier, which is still pending. `/api/health` remains anonymous. See [login API and verification status](docs/login.md).

.NET 10 solution `iCare.sln` uses Clean Architecture and Oracle stored procedures. The separate Angular workspace remains at `D:\SEBL\Projects\GitHub\ICare.Web`.

## Projects and dependency direction

```text
ICare.Api ------------> ICare.Application ----> ICare.Domain
   |                           ^
   +----> ICare.Infrastructure -+
```

- **ICare.Domain**: business entities, value objects and rules; no external dependencies. Business models will be added with actual feature requirements.
- **ICare.Application**: use cases, DTOs, feature-specific repository interfaces and provider-independent exceptions; references Domain only.
- **ICare.Infrastructure**: Oracle connection factory, stored procedure execution, database mappings and future implementations of application repository interfaces. Oracle packages/types stay here.
- **ICare.Api**: controllers, HTTP error handling, configuration, OpenAPI and dependency-injection composition. References Infrastructure only to register implementations at startup. `wwwroot` remains here.
- **ICare.Tests**: offline architecture, command construction, parameter, cancellation and configuration tests.

The health controller delegates to an application use case. Its existing `/api/health` JSON contract and Angular development proxy remain compatible. No database connection is required for application startup or health checks.

## Data access policy

Use existing, database-managed stored procedures with ODP.NET directly. No Entity Framework, DbContext, migrations, code-first schema generation, database-first scaffolding or automatic schema synchronization is included. Application startup never creates, alters or migrates database objects. Procedure deployment and schema changes remain under the database team's process.

Define repository contracts and typed DTOs in Application, then implement those contracts in Infrastructure using `OracleStoredProcedureExecutor`. Use cases depend on those interfaces, and controllers call use cases. Do not inject Oracle executors or connections into controllers. See [stored procedure guidance](docs/stored-procedures.md).

The executor supports typed IN, OUT and IN OUT parameters, async calls, cancellation, named binding and one result set/REF CURSOR. OUT values are mapped while the command/connection are alive. Query results have a configurable row limit; use server-side pagination for larger queries. Connections/readers/commands are disposed per operation. Writes are not retried automatically. Each invocation uses a separate connection; multi-procedure atomic transactions need an explicitly designed repository operation, not multiple independent executor calls.

## Run and verify

```powershell
Set-Location D:\SEBL\Projects\GitHub\ICare
dotnet restore iCare.sln
dotnet build iCare.sln -c Release
dotnet test iCare.sln -c Release
dotnet run --project src/ICare.Api --launch-profile http
```

API: http://localhost:5100. Health: `/api/health`. Development OpenAPI: `/openapi/v1.json`. Keep this server running while using Angular at http://localhost:4200. In Visual Studio choose the `http` or `https` project profile; IIS Express uses different ports.

The `https` profile also exposes https://localhost:7100. Configure a development certificate through your approved process; certificate trust settings are not modified by this project. Outside Development, HSTS and HTTPS redirection are enabled. Development CORS permits only localhost/127.0.0.1 port 4200. Configure allowed hosts and authentication before adding protected production endpoints.

## Oracle configuration

The supplied connection string remains in the current Windows user's .NET user-secrets store, ID **ICare.Api.Development**, under **ConnectionStrings:Oracle**. Right-click ICare.Api in Visual Studio and select **Manage User Secrets** to edit it. The value in appsettings.json remains empty. Development launch profiles load user secrets automatically; moving Oracle code into Infrastructure does not move or lose those settings.

User secrets are unencrypted development settings protected by profile access, not a production vault. Provide `ConnectionStrings__Oracle` through an approved server-side secret store/environment in production. Never store the connection string in Angular, `wwwroot`, source control or logs.

Non-secret execution limits in appsettings.json:

```json
"Oracle": {
  "CommandTimeoutSeconds": 60,
  "MaxRows": 1000
}
```

Command timeout must be 1–300 seconds; MaxRows must be 1–100000. Options are validated at startup. Connection timeout (60 seconds) and pooling (`false`) remain settings of the supplied connection string and are independent of the command timeout. No real database access is performed by the test suite. Logs record provider error codes, not parameter values or Oracle error text; HTTP failures are sanitized.

## Deployment and limits

Use a .NET 10 compatible SDK and IDE; global.json permits installed stable .NET 10 feature bands. Angular is built and hosted separately; its build output is not automatically copied to wwwroot. No IIS/cloud deployment, startup registration, real stored procedure execution or schema modification is part of this setup. Real integration tests require approved connectivity and actual procedure signatures/test data. No business repository or endpoint is fabricated without its database contract.

Microsoft.OpenApi remains pinned to patched 2.7.5. For Angular development-tool dependency findings, see the Angular README.

## Verified after restructuring

- Release solution build succeeded with zero warnings and errors.
- All 18 offline backend tests passed.
- The running API health endpoint and generated OpenAPI document responded successfully.
- Angular's development proxy received the unchanged Healthy / ICare.Api JSON contract.
- Source checks found no supplied database credentials/host, EF Core, DbContext or schema-migration calls in application code.

Stored procedures were not executed against Oracle. The API development server was restarted on port 5100 after verification; keep it running while testing Angular.

## Authorization log screen

The implemented feature is GET /api/authorization-logs, backed by is_admin.get_is_sms_nft_authorz_log_ibu. The Angular route is /authorization-logs. See [feature configuration, contract and server-transfer steps](docs/authorization-logs.md). Use the explicit sample launch profile for offline preview, and http/https with sample mode false on the database-connected server. Application repository contracts and use cases are implemented for this feature; all Oracle bindings/mappings remain in Infrastructure.

## Offline target machine

The solution now contains an offline-only NuGet.Config, exact package lock files, and offline/nuget with all 31 current NuGet package archives. Run tools/Build-Offline.ps1 -RunTests to restore/build/test without nuget.org access. See [offline transfer instructions](offline/README.md). The ready-to-copy bundle is artifacts/ICare-Offline-Source.zip after tools/New-OfflineTransfer.ps1 runs. Copy/extract the complete ZIP, not only src. The target needs an installed .NET 10 SDK (tested: 10.0.302); SDK installers and development User Secrets are not included. To add/update dependencies on a connected machine, explicitly run tools/Prepare-Offline.ps1 -RestoreFromOnline and regenerate the ZIP.

## One-click Windows offline build

Double-click Build-Offline.cmd before opening the solution on the offline machine. It builds each layer in dependency order, verifies the three Debug reference assemblies, and runs all offline tests. It stops at the first failed project/restore stage and saves readable logs to artifacts/build-diagnostics. To select Release from a terminal use Build-Offline.cmd Release. No execution-policy changes, database operations or internet package sources are involved.

## Branch ID dropdown

The authorization-log Branch ID filter is populated through GET /api/branches. The API calls the intranet ASMX service using SOAP 1.1 POST, WsEnquiryAuthHeader credentials and pName_Value_List=5. Fill in UserName and Password under BranchDirectory in src/ICare.Api/appsettings.json on the API server, then restart the API. See [branch integration and configuration](docs/branch-directory.md). The sample profile provides explicitly labeled fictional branches; normal profiles use the live service. This feature adds no NuGet packages.
# ICare
