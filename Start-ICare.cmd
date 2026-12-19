@echo off
setlocal
set "ICARE_API_PROJECT=%~dp0src\ICare.Api\ICare.Api.csproj"
set "ICARE_WEB_DIRECTORY=%~dp0..\ICare.Web"
if not "%~1"=="" set "ICARE_WEB_DIRECTORY=%~f1"
if not exist "%ICARE_WEB_DIRECTORY%\tools\start-dev.mjs" goto missing
pushd "%ICARE_WEB_DIRECTORY%"
call npm.cmd start
set "ICARE_START_CODE=%ERRORLEVEL%"
popd
if not "%ICARE_START_CODE%"=="0" pause
exit /b %ICARE_START_CODE%
:missing
echo Cannot find the updated ICare.Web workspace at "%ICARE_WEB_DIRECTORY%".
echo Keep ICare and ICare.Web beside each other, or run Start-ICare.cmd "path-to-ICare.Web".
pause
exit /b 1
