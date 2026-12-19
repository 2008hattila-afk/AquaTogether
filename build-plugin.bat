@echo off
REM AquaTogether 1.0.0 - Subnautica (2018) BepInEx 5 plugin fordítása
REM Használat: build-plugin.bat "C:\Program Files (x86)\Steam\steamapps\common\Subnautica"
setlocal enabledelayedexpansion
cd /d "%~dp0"

echo ============================================
echo  AquaTogether Plugin Build (v1.0.0)
echo  ============================================
echo.

if "%~1"=="" (
    if "%SUBNAUTICA_DIR%"=="" (
        echo Hasznalat: build-plugin.bat "C:\Utvonal\A\Subnauticahoz"
        echo Allird be a SUBNAUTICA_DIR környezeti valtozoval is.
        echo.
        echo Elotfeltetelek:
        echo   1. Sajat, legalis Subnautica (2018 / Legacy, Unity Mono) telepites
        echo   2. BepInEx 5 (Unity Mono x64) telepitse ebben a mappaban
        echo   3. .NET 8 SDK
        exit /b 2
    )
    set "GAME_DIR=%SUBNAUTICA_DIR%"
) else (
    set "GAME_DIR=%~1"
)

echo [INFO] Epiteshez hasznalt Subnautica: "%GAME_DIR%"

if not exist "%GAME_DIR%\Subnautica.exe" (
    echo [HIBA] Subnautica.exe nem talalhato: "%GAME_DIR%"
    goto :fail
)
if not exist "%GAME_DIR%\Subnautica_Data\Managed\Assembly-CSharp.dll" (
    echo [HIBA] Assembly-CSharp.dll nem talalhato
    echo         Ez IL2CPP buildek vagy serult telepiteset jelezhet
    goto :fail
)
if not exist "%GAME_DIR%\BepInEx\core\BepInEx.dll" (
    echo [HIBA] BepInEx.dll nem talalhato "%GAME_DIR%\BepInEx\core\"
    echo         Telepitse eloszor a BepInEx 5 (Unity Mono x64) keretrendszert
    goto :fail
)
if not exist "%GAME_DIR%\BepInEx\core\0Harmony.dll" (
    echo [HIBA] 0Harmony.dll nem talalhato "%GAME_DIR%\BepInEx\core\"
    goto :fail
)
echo [OK] Subnautica + BepInEx 5 detektalva

echo.
echo === Plugin epites ===
dotnet build "Plugin\AquaTogether.Plugin.csproj" -c Release -p:SubnauticaDir="%GAME_DIR%" -o "Build\Plugin" || goto :fail
echo.
echo [OK] Plugin elkészült: Build\Plugin\AquaTogether.Plugin.dll
echo.
echo A plugint telepitse ide:
echo   "%GAME_DIR%\BepInEx\plugins\AquaTogether\AquaTogether.Plugin.dll"
echo.
echo Vagy a Launcherrel: JATEK oldalon -> Plugintelepites (BepInEx).
echo.
goto :done

:fail
echo.
echo [HIBA] A plugin epites sikertelen.
echo Gyossd meg, hogy a Subnautica (2018) + BepInEx 5 (Unity Mono x64) telepitett van.
echo Lathato: Documentation\TROUBLESHOOTING_HU.md
echo.
exit /b 1

:done
endlocal
exit /b 0
