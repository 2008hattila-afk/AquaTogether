@echo off
REM Builds the AquaTogether Subnautica (2018) BepInEx 5 plugin against YOUR OWN legal Subnautica installation.
REM Usage: build-plugin.bat "C:\Program Files (x86)\Steam\steamapps\common\Subnautica"
setlocal
cd /d "%~dp0"

if "%~1"=="" (
  if "%SUBNAUTICA_DIR%"=="" (
    echo Usage: build-plugin.bat "C:\Path\To\Your\Subnautica"
    echo Or set the SUBNAUTICA_DIR environment variable.
    echo Note: BepInEx 5 ^(Unity Mono x64^) must already be installed in that folder.
    exit /b 2
  )
  set "GAME_DIR=%SUBNAUTICA_DIR%"
) else (
  set "GAME_DIR=%~1"
)

echo === Building AquaTogether.Plugin against: "%GAME_DIR%" ===
dotnet build Plugin\AquaTogether.Plugin.csproj -c Release -p:SubnauticaDir="%GAME_DIR%" -o Build\Plugin || goto :fail
echo.
echo DONE. Output: Build\Plugin\AquaTogether.Plugin.dll
echo You can install it via the Launcher (PLAY -> Install plugin) or copy it to:
echo   "%GAME_DIR%\BepInEx\plugins\AquaTogether\AquaTogether.Plugin.dll"
exit /b 0
:fail
echo PLUGIN BUILD FAILED - check that Subnautica (2018) and BepInEx 5 are installed at "%GAME_DIR%".
exit /b 1
