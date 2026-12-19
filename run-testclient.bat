@echo off
REM Usage: run-testclient.bat 127.0.0.1 11000 PlayerName [password]
setlocal
cd /d "%~dp0"
dotnet "%~dp0Build\TestClient\AquaTogether.TestClient.dll" %*
