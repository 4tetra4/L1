@echo off
setlocal
set "DST=%APPDATA%\Autodesk\ApplicationPlugins\TXToolkit.bundle"
if exist "%DST%" (
    rmdir /s /q "%DST%"
    echo Removed %DST%
) else (
    echo TX Toolkit is not installed at %DST%
)
pause
