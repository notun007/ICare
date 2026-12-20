# Start the API and Angular together

The disconnected frontend occurred because the old `npm start` ran only Angular. Its proxy returned 500 when ICare.Api was not listening on port 5100.

In the updated ICare.Web folder, run `npm start`. Alternatively double-click `Start-ICare.cmd` in the ICare folder. Keep the launcher running while using the application.

The launcher reads the target from ICare.Web/proxy.conf.json so the API listening URL and Angular proxy stay aligned. It reuses an already healthy ICare.Api, or starts the local API using the http launch profile, builds/restores through the existing project settings, and waits up to two minutes for `/api/health` to return `service=ICare.Api` and `status=Healthy`. Angular starts only after that check passes. If either child process exits, the launcher stops its other child rather than leaving a disconnected frontend running. Ctrl+C stops the processes it created, including the dotnet-run child tree on Windows. An existing healthy API is never stopped by the launcher.

Open http://localhost:4200/login or http://localhost:4200/api-connection. Login requires Oracle connectivity and the configured password decryption service. The health check verifies the application process only.

## Folder layout and prerequisites

Keep ICare and ICare.Web as sibling directories. Both need their updated source. The machine needs the .NET 10 SDK and the Node/npm version supported by ICare.Web/package.json. Run `dotnet restore iCare.sln --locked-mode` in ICare and `npm ci` in ICare.Web on the first setup. NuGet restore uses NuGet.org and npm installs the dependencies from the committed lock file.

For a different layout, set `ICARE_API_PROJECT` to the full ICare.Api.csproj path before `npm start`, or run `Start-ICare.cmd "D:\path\to\ICare.Web"` from the API workspace.

Stop an old Angular-only server before switching to this launcher. If another process occupies port 5100 but does not return a healthy ICare.Api response, startup stops and reports the problem instead of starting a duplicate API. Missing SDK/project/dependencies and API startup failures produce terminal errors. This launcher does not fix application exceptions or network/database failures by retrying indefinitely.

For Visual Studio debugging, either start the API with the http profile before running `npm start` (it will reuse the API), or use `npm run start:web` to run Angular alone. When the launcher starts its own API, build outputs go under ICare/artifacts/dev-runtime, isolated from Visual Studio/IIS Express bin/obj files. This avoids DLL/PDB copy failures caused by an existing debugger or IIS Express process. Restart the launcher to pick up backend code changes. Extra Angular CLI arguments can follow `npm start --`; for example `npm start -- --port 4201` uses a different frontend port without changing the API target.

## Target server hosting

This is a coordinated development startup command. It is not an installed Windows service and does not run after reboot or after the terminal is closed. An unattended target server needs the published API managed by the organization's host/service (for example its existing IIS setup) with the frontend's `/api` requests routed to it. No IIS, firewall, service, registry or scheduled-task configuration is changed by this implementation. Use `npm run start:web` when the API is independently hosted; automatic local startup accepts only HTTP loopback targets.

## Checks

`npm run test:startup` tests target validation, health identity, HTML/unhealthy responses, redirects, readiness polling and failed startup. The joint startup and Ctrl+C cleanup are additionally checked against the local applications without executing Oracle procedures.
