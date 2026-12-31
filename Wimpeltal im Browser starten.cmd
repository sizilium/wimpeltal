@echo off
setlocal
cd /d "%~dp0"
set "url=http://127.0.0.1:8080/"
if not exist "publish\web\_framework\blazor.boot.json" (
    echo Der Web-Build fehlt. Siehe WEB.md.
    pause
    exit /b 1
)
powershell -NoProfile -Command "try { $null=Invoke-WebRequest -UseBasicParsing -Uri $env:url -TimeoutSec 2 } catch { if ($_.Exception.Response) { exit 2 }; exit 1 }; try { $r=Invoke-WebRequest -UseBasicParsing -Uri ($env:url+'_framework/blazor.boot.json') -TimeoutSec 2; if ($r.Content.Contains('Wimpeltal.Web')) { exit 0 } } catch {}; exit 2"
if errorlevel 2 goto occupied
if not errorlevel 1 goto browser
where python >nul 2>&1
if errorlevel 1 (
    echo Fuer den lokalen Start wird Python 3.11 oder neuer benoetigt. Siehe WEB.md.
    pause
    exit /b 1
)
start "Wimpeltal Webserver" /min python serve_web.py
powershell -NoProfile -Command "for ($i=0; $i -lt 20; $i++) { try { $r=Invoke-WebRequest -UseBasicParsing -Uri ($env:url+'_framework/blazor.boot.json') -TimeoutSec 1; if ($r.Content.Contains('Wimpeltal.Web')) { exit 0 } } catch {}; Start-Sleep -Milliseconds 250 }; exit 1"
if errorlevel 1 goto occupied
:browser
if exist "%ProgramFiles%\Mozilla Firefox\firefox.exe" (
    start "" "%ProgramFiles%\Mozilla Firefox\firefox.exe" "%url%"
) else (
    start "" "%url%"
)
exit /b 0
:occupied
echo Wimpeltal konnte auf Port 8080 nicht gestartet werden. Siehe WEB.md.
pause
exit /b 1
