@echo off
REM AquaTogether 1.0.0 - Szerver indítása
REM Használat: run-server.bat [--jelszo TITOK] [--max 4] [--port 11000] [--nev "Szerver neve"] [--vilag world1]
setlocal
cd /d "%~dp0"
if not exist Release\ServerData mkdir Release\ServerData
pushd Release\ServerData
dotnet "..\Server\AquaTogether.Server.dll" %*
popd
