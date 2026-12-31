@echo off
setlocal
set "gameDir=%~dp0publish\windows"
set "data=%~dp0Daten"
if not exist "%gameDir%\Wimpeltal.exe" (
    echo Der Windows-Build fehlt. Siehe WINDOWS.md.
    pause
    exit /b 1
)
if not exist "%data%\gfxheader" (
    echo Der Ordner Daten mit den Spieldateien fehlt.
    pause
    exit /b 1
)
start "" /d "%gameDir%" "%gameDir%\Wimpeltal.exe" -g "%data%" -r 2560x1440 -f %*
