@echo off
chcp 65001 >nul
title OpenWithCleaner

:: ──────────────────────────────────────────────────────────────────
::  OpenWithCleaner Launcher
::  Checks for .NET Framework 4.8, then launches the real app.
::  No external dependencies — uses only built-in Windows components.
:: ──────────────────────────────────────────────────────────────────

set "APP_DIR=%~dp0"
set "APP_EXE=%APP_DIR%OpenWithCleaner.exe"

:: ── Step 1: Check .NET Framework 4.8 ──────────────────────────────

set "DOTNET_RELEASE="
for /f "skip=2 tokens=3" %%A in (
    'reg query "HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" /v Release 2^>nul'
) do set "DOTNET_RELEASE=%%A"

:: If value is empty or less than 528040 (.NET 4.8), prompt the user
if "%DOTNET_RELEASE%"=="" goto need_dotnet
if %DOTNET_RELEASE% LSS 528040 goto need_dotnet

:: ── Step 2: .NET 4.8 is available → launch the real app ──────────

start "" "%APP_EXE%"
exit /b 0

:: ── Dependency missing → show message ─────────────────────────────
:need_dotnet

mshta "javascript:var s=new ActiveXObject('WScript.Shell');s.Popup('Cannot start OpenWithCleaner.'+'\n\nThis tool requires Microsoft .NET Framework 4.8 or later.'+'\n\nYour current version: '+(isNaN(%DOTNET_RELEASE%)?'not detected':'.NET '+%DOTNET_RELEASE%)+'\n\nClick OK to open the download page.',0,'Missing Dependency',48);try{s.Run('https://dotnet.microsoft.com/download/dotnet-framework/net48');}catch(e){}window.close();"

exit /b 1
