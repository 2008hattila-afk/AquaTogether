@echo off
REM AquaTogether 1.0.0 - Tesztkliens
REM Használat: run-testclient.bat 127.0.0.1 11000 JatekosNeve [jelszo]
setlocal
cd /d "%~dp0"
dotnet "Release\TestClient\AquaTogether.TestClient.dll" %*
