@echo off

:: ── Log file ──────────────────────────────────────────────────────
set "DT=%DATE:/=%"
set "DT=%DT:-=%"
set "DT=%DT%_%TIME::=%"
set "DT=%DT:.=%"
set "DT=%DT: =0%"
set "LOG=%~dp0build_%DT:~0,15%.log"

echo ===== OpenWithCleaner Build ===== > "%LOG%"
echo Started: %DATE% %TIME% >> "%LOG%"
echo. >> "%LOG%"

echo OpenWithCleaner Build
echo =====================
echo Log: %LOG%
echo.

echo [1/2] Rebuilding... >> "%LOG%"
echo [1/2] Rebuilding...
cd /d "%~dp0main"
dotnet build -c Release /t:Rebuild -p:DebugType=none >> "%LOG%" 2>&1
if %ERRORLEVEL% neq 0 (
    echo BUILD FAILED at build step >> "%LOG%"
    echo BUILD FAILED at build step
    type "%LOG%"
    echo Full log: %LOG%
    pause
    exit /b 1
)

echo [2/2] Publishing... >> "%LOG%"
echo [2/2] Publishing...
dotnet publish -c Release -o "%~dp0build" -p:DebugType=none >> "%LOG%" 2>&1
if %ERRORLEVEL% neq 0 (
    echo BUILD FAILED at publish step >> "%LOG%"
    echo BUILD FAILED at publish step
    type "%LOG%"
    echo Full log: %LOG%
    pause
    exit /b 1
)

mkdir "%~dp0build\lang" 2>nul
copy "%~dp0main\Lang\*.lang" "%~dp0build\lang\" >nul >> "%LOG%" 2>&1

if exist "%~dp0main\resource" (
    mkdir "%~dp0build\resource\QRcode" 2>nul
    xcopy /e /y /i /q "%~dp0main\resource\QRcode" "%~dp0build\resource\QRcode" >nul >> "%LOG%" 2>&1
    copy "%~dp0main\resource\icon.png" "%~dp0build\resource\icon.png" >nul 2>&1
)

echo. >> "%LOG%"
echo ===== BUILD SUCCESSFUL ===== >> "%LOG%"
echo Finished: %DATE% %TIME% >> "%LOG%"
echo.
echo ===== BUILD SUCCESSFUL =====
echo.
dir "%~dp0build\OpenWithCleaner.exe" >> "%LOG%" 2>&1
dir "%~dp0build\OpenWithCleaner.exe"
echo.
echo Full log: %LOG%
echo.
pause
