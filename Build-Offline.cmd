@echo off
setlocal
pushd "%~dp0"
set "ICARE_CONFIGURATION=Debug"
if /i "%~1"=="Release" set "ICARE_CONFIGURATION=Release"
if not "%~1"=="" if /i not "%~1"=="Debug" if /i not "%~1"=="Release" goto usage
set "ICARE_LOGDIR=%CD%\artifacts\build-diagnostics"
if not exist "%ICARE_LOGDIR%" mkdir "%ICARE_LOGDIR%"
echo Building ICare offline in %ICARE_CONFIGURATION%.
echo Build logs: %ICARE_LOGDIR%
where dotnet.exe >nul 2>&1
if errorlevel 1 goto sdkmissing
dotnet --version >"%ICARE_LOGDIR%\00-sdk.log" 2>&1
if errorlevel 1 goto sdkmissing
set /p ICARE_SDK=<"%ICARE_LOGDIR%\00-sdk.log"
if not "%ICARE_SDK:~0,3%"=="10." goto sdkmissing
if not exist "NuGet.Config" goto bundlemissing
if not exist "offline\packages-manifest.json" goto bundlemissing
echo Restoring exact versions from bundled local packages...
dotnet restore iCare.sln --configfile NuGet.Config --locked-mode --disable-parallel -p:Configuration=%ICARE_CONFIGURATION% >"%ICARE_LOGDIR%\01-restore.log" 2>&1
set "ICARE_STEP_CODE=%ERRORLEVEL%"
type "%ICARE_LOGDIR%\01-restore.log"
if not "%ICARE_STEP_CODE%"=="0" goto failed
call :build "src\ICare.Domain\ICare.Domain.csproj" "02-domain"
if errorlevel 1 goto failed
call :build "src\ICare.Application\ICare.Application.csproj" "03-application"
if errorlevel 1 goto failed
call :build "src\ICare.Infrastructure\ICare.Infrastructure.csproj" "04-infrastructure"
if errorlevel 1 goto failed
call :build "src\ICare.Api\ICare.Api.csproj" "05-api"
if errorlevel 1 goto failed
call :build "tests\ICare.Tests\ICare.Tests.csproj" "06-tests-build"
if errorlevel 1 goto failed
if not exist "src\ICare.Domain\obj\%ICARE_CONFIGURATION%\net10.0\ref\ICare.Domain.dll" goto refmissing
if not exist "src\ICare.Application\obj\%ICARE_CONFIGURATION%\net10.0\ref\ICare.Application.dll" goto refmissing
if not exist "src\ICare.Infrastructure\obj\%ICARE_CONFIGURATION%\net10.0\ref\ICare.Infrastructure.dll" goto refmissing
echo Running offline tests...
dotnet test tests\ICare.Tests\ICare.Tests.csproj -c %ICARE_CONFIGURATION% --no-build --no-restore >"%ICARE_LOGDIR%\07-tests.log" 2>&1
set "ICARE_STEP_CODE=%ERRORLEVEL%"
type "%ICARE_LOGDIR%\07-tests.log"
if not "%ICARE_STEP_CODE%"=="0" goto failed
echo.
echo SUCCESS: all projects built, reference assemblies verified, and tests passed.
echo Open iCare.sln and select %ICARE_CONFIGURATION% / Any CPU.
set "ICARE_EXIT_CODE=0"
goto finish

:build
echo Building %~1 ...
dotnet build "%~1" -c %ICARE_CONFIGURATION% --no-restore --disable-build-servers -m:1 -p:BuildProjectReferences=true >"%ICARE_LOGDIR%\%~2.log" 2>&1
set "ICARE_STEP_CODE=%ERRORLEVEL%"
type "%ICARE_LOGDIR%\%~2.log"
exit /b %ICARE_STEP_CODE%

:sdkmissing
echo Install a compatible .NET 10 SDK. This bundle was prepared with SDK 10.0.302.
if exist "%ICARE_LOGDIR%\00-sdk.log" type "%ICARE_LOGDIR%\00-sdk.log"
goto failed
:bundlemissing
echo The offline bundle is incomplete. Extract the complete transfer ZIP into a new folder.
goto failed
:refmissing
echo A reference assembly was not generated. Check for external output-path overrides.
goto failed
:usage
echo Usage: Build-Offline.cmd [Debug or Release] [--no-pause]
set "ICARE_EXIT_CODE=2"
goto finish
:failed
echo.
echo BUILD FAILED. The first failed project or restore stage is shown above.
echo Keep the files in artifacts\build-diagnostics for troubleshooting.
echo Stop ICare.Api and the Visual Studio debugger if an output file is locked.
set "ICARE_EXIT_CODE=1"
:finish
popd
if /i not "%~2"=="--no-pause" pause
exit /b %ICARE_EXIT_CODE%