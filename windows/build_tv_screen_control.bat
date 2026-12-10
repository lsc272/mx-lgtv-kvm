@echo off
setlocal EnableExtensions

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "SRC=%~dp0tv_screen_control.cs"
set "OUT_DIR=%USERPROFILE%\.config\lgtvremote"
set "OUT_EXE=%OUT_DIR%\tv_screen_control.exe"

if not exist "%CSC%" (
    echo [ERROR] .NET Framework csc.exe not found at "%CSC%"
    exit /b 1
)

if not exist "%OUT_DIR%" mkdir "%OUT_DIR%"

"%CSC%" /nologo /optimize+ /target:exe /out:"%OUT_EXE%" "%SRC%"
if errorlevel 1 (
    echo [ERROR] Build failed.
    exit /b 1
)

echo [OK] Built: %OUT_EXE%
"%OUT_EXE%" status
