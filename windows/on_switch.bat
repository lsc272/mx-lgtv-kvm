@echo off
setlocal EnableExtensions

set "HOST=%CLEVERSWITCH_TARGET_HOST%"
if not "%HOST%"=="1" if not "%HOST%"=="2" exit /b 0

set "LGTVCLI=C:\Program Files\LGTV Companion\LGTVcli.exe"
set "DEVICE=Device1"
set "LOG=%~dp0on_switch_error.log"
set "OUTFILE=%TEMP%\cleverswitch_lgtv_%RANDOM%.tmp"

if not exist "%LGTVCLI%" (
    >>"%LOG%" echo [%date% %time%] ERROR: LGTVcli.exe not found at "%LGTVCLI%"
    exit /b 1
)

call :try_switch
if not errorlevel 1 goto :cleanup_ok

ping -n 2 127.0.0.1 >nul
call :try_switch
if not errorlevel 1 goto :cleanup_ok

>>"%LOG%" echo [%date% %time%] FAILED switching LG TV (%DEVICE%) to HDMI %HOST% after retry:
if exist "%OUTFILE%" (
    >>"%LOG%" type "%OUTFILE%"
    >>"%LOG%" echo.
) else (
    >>"%LOG%" echo (no output)
)
if exist "%OUTFILE%" del /f /q "%OUTFILE%" >nul 2>&1
exit /b 1

:try_switch
"%LGTVCLI%" -sethdmi%HOST% %DEVICE% >"%OUTFILE%" 2>&1
if errorlevel 1 exit /b 1
findstr /C:"\"returnValue\":true" "%OUTFILE%" >nul 2>&1
exit /b %errorlevel%

:cleanup_ok
if exist "%OUTFILE%" del /f /q "%OUTFILE%" >nul 2>&1
exit /b 0
