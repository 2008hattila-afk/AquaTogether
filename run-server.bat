@echo off
REM Starts the dedicated server without the launcher. Data/logs are created in .\ServerData
setlocal
cd /d "%~dp0"
if not exist ServerData mkdir ServerData
pushd ServerData
if exist "%~dp0Build\Server\AquaTogether.Server.dll" (
  dotnet "%~dp0Build\Server\AquaTogether.Server.dll" %*
) else (
  dotnet "%~dp0Server\bin\Release\net8.0\AquaTogether.Server.dll" %*
)
popd
