@echo off
REM AquaTogether 1.0.0 - Full build script
REM Builds all net8.0 projects and runs automated tests.
REM Plugin build requires Subnautica + BepInEx 5 (use build-plugin.bat separately).
setlocal enabledelayedexpansion
cd /d "%~dp0"

echo ============================================
echo  AquaTogether 1.0.0 Build System
echo  ============================================
echo.

REM Check for .NET 8 SDK
dotnet --list-sdks 2>nul | findstr "8.0." >nul
if %errorlevel% neq 0 (
    echo [ERROR] .NET 8 SDK not found. Install from: https://dotnet.microsoft.com/download/dotnet/8.0
    echo         Build cannot proceed without the SDK.
    goto :fail
)
echo [OK] .NET 8 SDK found

REM Check for .NET 8 Runtime
dotnet --list-runtimes 2>nul | findstr "Microsoft.NETCore.App 8" >nul
if %errorlevel% neq 0 (
    echo [WARN] .NET 8 Runtime not found. Server/TestClient/Tests may not run.
) else (
    echo [OK] .NET 8 Runtime found
)

echo.
echo === Step 1: Running automated tests ===
dotnet run --project Tests -c Release || goto :fail
echo [OK] All tests passed

echo.
echo === Step 2: Building Server ===
dotnet publish Server -c Release -o Release\Server || goto :fail
echo [OK] Server built: Release\Server

echo.
echo === Step 3: Building TestClient ===
dotnet publish TestClient -c Release -o Release\TestClient || goto :fail
echo [OK] TestClient built: Release\TestClient

echo.
echo === Step 4: Building Tests (portable) ===
dotnet publish Tests -c Release -o Release\Tests || goto :fail
echo [OK] Tests built: Release\Tests

echo.
echo === Step 5: Building Launcher (WPF) ===
dotnet publish Launcher -c Release -r win-x64 --self-contained true -o Release\Launcher || goto :fail
echo [OK] Launcher built: Release\Launcher

echo.
echo ============================================
echo  BUILD COMPLETE
echo ============================================
echo.
echo Output locations:
echo   Server:     Release\Server\
echo   TestClient: Release\TestClient\
echo   Tests:      Release\Tests\
echo   Launcher:   Release\Launcher\
echo.
echo To start: Release\Launcher\AquaTogether.exe
echo To run tests: dotnet Release\Tests\AquaTogether.Tests.dll
echo.
echo Optional plugin build (requires your own Subnautica + BepInEx 5):
echo   build-plugin.bat "C:\Path\To\Your\Subnautica"
echo.
goto :done

:fail
echo.
echo ============================================
echo  BUILD FAILED
echo ============================================
echo Check the error messages above.
echo See Documentation\TROUBLESHOOTING_HU.md for help.
echo.
goto :eof

:done
endlocal
exit /b 0
