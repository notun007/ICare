# ICare offline build bundle

This folder contains 31 NuGet package archives (about 34 MB), covering all current API, Infrastructure and test dependencies, including transitive dependencies. The SHA-256 checksums and package versions are in packages-manifest.json. Each project includes packages.lock.json.

## On the target machine

1. Extract the complete ICare-Offline-Source.zip into a short path such as D:\ICare and keep its ICare folder structure intact. Do not copy only the .sln or src folder; NuGet.Config, Directory.Build.props, lock files and offline/nuget are required.
2. Install the .NET 10 SDK if it is not already installed. This bundle was prepared/tested with SDK 10.0.302. The SDK/Visual Studio installers are not included. The matching SDK supplies the compiler and framework reference packs that NuGet packages alone cannot supply. Visual Studio builds targeting .NET 10 require Visual Studio 2026; the CLI can be used without that IDE.
3. Stop the running ICare.Api/debugger before rebuilding the normal output directories.
4. Double-click Build-Offline.cmd in the extracted ICare folder. It builds Domain, Application, Infrastructure, API and Tests in that order, verifies the reference DLLs and runs the tests. Logs are saved to artifacts/build-diagnostics and the window remains open. Alternatively, PowerShell users can run:

```powershell
.\tools\Build-Offline.ps1 -Configuration Debug -RunTests
```

This verifies every bundled archive's checksum, restores exact locked versions from the local feed, builds the complete solution in Debug by default (matching Visual Studio), and optionally runs the offline tests. No database connection is made by those tests.

If your organization's PowerShell policy does not permit scripts, use the direct commands under your approved process instead:

```powershell
dotnet restore iCare.sln --configfile NuGet.Config --locked-mode
dotnet build iCare.sln -c Debug --no-restore -p:BuildProjectReferences=true
dotnet test iCare.sln -c Debug --no-build --no-restore
```

You can also open iCare.sln in the supported Visual Studio version and rebuild. The repository NuGet.Config automatically selects offline/nuget as its only package source; there is no nuget.org source or inherited fallback folder in this configuration. Packages are extracted into .packages, a build cache excluded from the transfer ZIP.

## What is transferred

The ZIP includes source, solution/project files, documentation, scripts, package lock files, the package manifest and every required .nupkg archive. It excludes bin/obj, .vs, .git, artifacts, user settings and secrets. Existing credentials in Windows User Secrets are not part of the source bundle; configure ConnectionStrings:Oracle privately on the target before running real database requests. Offline building does not require Oracle connectivity or migrations.

For the authorization log feature, use the sample launch profile for fictional preview rows. On the database-connected machine use the http/https profile and AuthorizationLogs:UseSampleData=false. See ../docs/authorization-logs.md.

## Updating dependencies later (connected development machine only)

```powershell
.\tools\Prepare-Offline.ps1 -RestoreFromOnline
.\tools\Build-Offline.ps1 -Configuration Debug -RunTests
.\tools\New-OfflineTransfer.ps1
```

The explicitly selected tools/NuGet.Online.Config uses nuget.org only for preparing updates on a connected machine. It is not used by the default Visual Studio/offline restore configuration. Recreate/retransfer the bundle after changing package references; editing a .csproj without supplying its new dependency archives cannot work offline.

Offline restore cannot obtain current vulnerability advisories from the internet. Review dependency advisories on the connected preparation machine when updating the bundle. Certificate/signature validation is not disabled, and no machine-wide NuGet, proxy or execution-policy settings are changed.


## CS0006 / missing Debug reference assemblies

The API needs the outputs of Domain, Application and Infrastructure for the same configuration. A Release build does not populate obj/Debug/net10.0/ref. CS0006 messages are downstream errors; inspect the earliest error in View > Output > Build if a referenced project fails.

Close Visual Studio/stop the running API, open PowerShell in the extracted ICare folder and run:

```powershell
.\tools\Build-Offline.ps1 -Configuration Debug -RunTests
```

The script builds the entire solution with project-reference builds enabled. To build Release, pass -Configuration Release instead. Reopen iCare.sln (the solution) and choose Debug / Any CPU. In Build > Configuration Manager ensure Build is checked for ICare.Domain, ICare.Application, ICare.Infrastructure and ICare.Api. Keep the project references in the API; do not replace them with copied DLL files or change reference-assembly output paths.



## Windows path length

The local package cache uses .packages at the solution root to keep dependency paths short. Extract the ZIP to a short folder such as D:\ICare. Very deep folder nesting can prevent MSBuild from loading an existing package DLL and can produce follow-on missing-reference errors. No registry or Windows long-path policy setting is changed by the build tools. The package cache is excluded from transfer archives and source control.
