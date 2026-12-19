@echo off
REM Builds everything in Release mode on Windows 11 (needs .NET 8 SDK: https://dotnet.microsoft.com/download/dotnet/8.0)
setlocal
cd /d "%~dp0"
echo === Tests (automated tests, standalone network) ===
dotnet run --project Tests -c Release || goto :fail
echo === Server (portable, needs .NET 8 Runtime) ===
dotnet publish Server -c Release -o Build\Server || goto :fail
dotnet publish TestClient -c Release -o Build\TestClient || goto :fail
echo === Launcher (WPF, needs .NET 8 SDK on Windows) ===
dotnet publish Launcher -c Release -r win-x64 --self-contained false -o Build\Launcher || goto :fail
echo === Tests (portable) ===
dotnet publish Tests -c Release -o Build\Tests || goto :fail
echo.
echo DONE. Start: Build\Launcher\AquaTogether.exe
echo Optional (for your own Subnautica + BepInEx 5 install):
echo   build-plugin.bat "C:\Path\To\Your\Subnautica"
exit /b 0
:fail
echo BUILD FAILED - see messages above and Documentation\TROUBLESHOOTING_HU.md
exit /b 1
