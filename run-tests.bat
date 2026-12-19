@echo off
REM AquaTogether 1.0.0 - Automatizált tesztek futtatása
setlocal
cd /d "%~dp0"
dotnet "Release\Tests\AquaTogether.Tests.dll"
