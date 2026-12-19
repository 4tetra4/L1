@echo off
setlocal
set "SRC=%~dp0TXToolkit.bundle"
set "DST=%APPDATA%\Autodesk\ApplicationPlugins\TXToolkit.bundle"
if not exist "%SRC%\PackageContents.xml" (
    echo ERROR: TXToolkit.bundle not found next to this script.
    pause
    exit /b 1
)
if not exist "%APPDATA%\Autodesk\ApplicationPlugins" mkdir "%APPDATA%\Autodesk\ApplicationPlugins"
if exist "%DST%" rmdir /s /q "%DST%"
xcopy /e /i /y /q "%SRC%" "%DST%" >nul
if errorlevel 1 (
    echo ERROR: Failed to copy TXToolkit.bundle. Close AutoCAD 2027 and try again.
    pause
    exit /b 1
)
echo Installed TX Toolkit (no admin rights required) to:
echo   %DST%
echo.
echo Start or restart AutoCAD 2027 to load the "TX Toolkit" ribbon tab automatically.
pause
