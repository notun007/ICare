# Offline verification

Verified on 2026-12-18 with .NET SDK 10.0.302:

- All 31 bundled package checksums matched the manifest.
- Restored every project into a new, initially empty package cache using the repository's local-only NuGet.Config and locked dependency versions.
- Inspected the resulting assets: no HTTP/HTTPS package sources were configured.
- Built all projects successfully with zero warnings and zero errors.
- Ran all 29 backend tests successfully without database access.

The preparation machine's network was not disabled. The restore source was restricted to the bundled filesystem feed; no remote package feed was configured for this verification. The target machine must separately have a compatible .NET 10 SDK and normal Windows trust prerequisites installed. User Secrets/Oracle credentials are not bundled.

## Dependency-order Debug build

The one-click Build-Offline.cmd was run in the primary source folder. All five project builds succeeded with zero warnings/errors; all 29 tests passed. ICare.Domain, ICare.Application and ICare.Infrastructure reference DLLs were verified at their standard obj/Debug/net10.0/ref locations. The updated PowerShell helper also uses this explicit project build order. The target machine itself has not been accessed; logs from the first failing stage are available if its SDK/environment prevents a build.

## Branch feature verification

All 45 backend tests passed after adding the branch service. Tests use fake HTTP handlers for the exact ASMX GET, namespace-aware XML parsing, fallback names, duplicate/blank IDs, Unicode, response bounds, invalid XML/DTD, HTTP errors, timeout/cancellation, settings validation and sample-mode gating. No additional NuGet packages were added; the bundled archive count remains 31. Local HTTP sample checks verified /api/branches, OpenAPI and a temporary Angular proxy. Actual dcvtibank connectivity is not verified from this machine.
