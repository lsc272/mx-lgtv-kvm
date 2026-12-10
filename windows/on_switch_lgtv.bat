@echo off
setlocal EnableExtensions

set "HOST=%CLEVERSWITCH_TARGET_HOST%"
if not "%HOST%"=="1" if not "%HOST%"=="2" exit /b 0

set "LOG=%~dp0on_switch_error.log"
set "OUTFILE=%TEMP%\cleverswitch_lgtv_%RANDOM%.tmp"

where lgtv >nul 2>&1
if errorlevel 1 (
    >>"%LOG%" echo [%date% %time%] ERROR: lgtv command not found in PATH
    exit /b 1
)

lgtv input %HOST% >"%OUTFILE%" 2>&1
if not errorlevel 1 goto :cleanup_ok

ping -n 2 127.0.0.1 >nul
lgtv input %HOST% >"%OUTFILE%" 2>&1
if not errorlevel 1 goto :cleanup_ok

>>"%LOG%" echo [%date% %time%] FAILED switching LG TV to HDMI %HOST% via lgtv after retry:
if exist "%OUTFILE%" (
    >>"%LOG%" type "%OUTFILE%"
    >>"%LOG%" echo.
) else (
    >>"%LOG%" echo (no output)
)
if exist "%OUTFILE%" del /f /q "%OUTFILE%" >nul 2>&1
exit /b 1

:cleanup_ok
if exist "%OUTFILE%" del /f /q "%OUTFILE%" >nul 2>&1
exit /b 0
