# Wimpeltal im Browser

Einzelspiel, Missionen und Tutorials laufen lokal mit WebAssembly und WebGL 2. Online-Partien brauchen zusätzlich den kleinen Dienst aus [Hosting](Hosting/README.md).

## Bauen und starten

Für den Release brauchst du PowerShell 7, das .NET-9-SDK, esbuild, Node.js und FFmpeg. Führe diese Befehle im Projektordner aus.

    dotnet workload install wasm-tools
    ./Publish-Web.ps1 -Aot
    python serve_web.py

Öffne [das lokale Spiel](http://127.0.0.1:8080/). Strg+C beendet den Server. Unter Windows startet auch `Wimpeltal im Browser starten.cmd` den fertigen Build mit Python ab 3.11.

## Veröffentlichen

- Kopiere den **gesamten Inhalt** von `publish/web` einschliesslich `lite/` auf den Webserver. Der Build ersetzt diesen Ordner bei jedem Lauf.
- Liefere `.wasm` als `application/wasm` aus. Bei Brotli und Gzip den ursprünglichen MIME-Typ beibehalten und `Content-Encoding` setzen. HTTP-Teilabrufe helfen bei unterbrochenen Downloads.
- Die Website läuft statisch. Für die [optionale Fehlerdiagnose](Hosting/README.md) ist ein separater Empfänger vorgesehen.
- Setze die Startsprache vor dem Build in `Wimpeltal.Web/wwwroot/game-config.json`, etwa `{"language":"fr"}`. Gültig sind `de`, `en`, `fr`, `it`, `es`, `nl` und `system`. Ein Link wie `?lang=it` gilt nur für diesen Aufruf. Danach haben persönliche Einstellungen Vorrang vor der Servervorgabe.

## Spielstände und Missionen

Spielstände und Missionsfortschritt liegen in IndexedDB. Bei Updates Browserprofil, Protokoll, Host und Port beibehalten. **Websitedaten beim Aktualisieren nicht löschen.**

Missionen 1–5 sind offen. Ein Sieg in Mission 5 schaltet Mission 6 frei, danach jeweils die nächste. Missionen 27–31 haben vier Gegner und Kartengrösse 4.

Ältere Spielstände bleiben lesbar. Bei gleichem Namen hat der Wimpeltal-Spielstand Vorrang. Alte Werkzeugwaren und Werkzeugwerkstätten entfallen beim Laden. Erst Speichern ändert den gespeicherten Stand.

## Bedienung

- **Neues Spiel** bietet bis zu fünf Spieler und Kartengrössen 3–6, auf schwachen Geräten 3–4. KI-Stärke und Vorräte gelten für den ausgewählten Spieler.
- **Gründung** – Einen Bauplatz antippen. Am Rand erscheint die Schätzung der Bodenschätze. Bei geeignetem Platz die Hauptburg über die Spielleiste oder mit 1 errichten.
- **Karte** – Mit einem Finger oder WASD verschieben, mit zwei Fingern zoomen. Ein kurzer Zweifingertipp zoomt ganz heraus. B schaltet Bauplätze um, M die Minikarte. Tippen oder Ziehen auf der Minikarte bewegt die Kamera.
- **Aktionen** – Lange drücken oder rechts klicken für die Zusatzaktion. In Missionen, Baumenü und Ritterverteilung horizontal wischen, um die Seite zu wechseln.
- **Spielmenü** – Rechts oben speichern, Einstellungen ändern oder beenden. Musik ist anfangs aus. Mit X oder Escape aus der Spielauswahl zurückkehren.

## Leistung und Diagnose

Der Release mit `-Aot` enthält die normale und die kleine Laufzeit. Pro Start lädt der Browser nur eine davon. Ohne `-Aot` entsteht die IL-Version; sie ersetzt ein Release in `publish\web` nicht (Regel unten beim Testgate). Für Vergleiche dienen `?lite=1` und `?lite=0`.

Kleine iPads und schwache Android-Geräte starten automatisch sparsam. Smartphones zeichnen bis zu 30 Bilder/s, schwache Geräte bis zu 20. Sparsam erlaubt normales Tempo, Ausgewogen bis 4× und Hoch bis 8×. Schwache Geräte bleiben bei normalem Tempo.

Stirbt eine sichtbare Seite ohne regulären Abschluss (vom Browser beendet, abgestürzt) oder bricht das Spiel mit einem WebAssembly- oder Speicherfehler ab, merkt sich das Gerät pro Spieladresse einen sicheren Start (`localStorage`, nicht nur der Tab). Der nächste Start lädt wie ein Neuversuch nach Grafikverlust die kleine Laufzeit und sparsame Bilder mit kleineren Texturatlanten und lässt die Birken weg; das gilt auch auf PCs. Gemessen in Chrome (IL-Build): grösster Atlas auf einem PC 4096×4364 normal, 1792×1779 im sicheren Start; auf einem Android-Handy mit 2 GB 2560×2493 und 54 MiB Atlanten im sparsamen Start, 1792×1779 und 42 MiB im sicheren Start. Ein Hinweis im Hauptmenü sagt das; in den Einstellungen setzt **Nächster Start normal** zurück. Nach drei Minuten sichtbarem Spiel ohne Abbruch startet das Gerät wieder normal; nach einem zweiten Abbruch derselben Version innerhalb von drei Tagen bleibt es beim sicheren Start, bis der Spieler zurücksetzt oder eine neue Version kommt (ein Abbruch nach mehr als drei Tagen zählt wieder als erster). Kein sicherer Start nach einem Netzfehler beim Laden, nach einem .NET-Fehler, wenn die Seite im Hintergrund verworfen wurde, bei einem Grafikverlust im Hintergrund (normal auf Handys), für einen zweiten oder duplizierten Tab, für eine entfernte Einbettung (iframe), bei langsamem Laden (die Startüberwachung von 90 s wartet, solange noch ein Download läuft) oder mit `?lite=0`. Ob eine Seite noch lebt, entscheidet eine Web-Sperre (`navigator.locks`) pro Seite: sie hält auch bei blockiertem oder gedrosseltem Hauptthread und fällt nur mit der Seite. Ohne Web Locks gilt der Herzschlag (15 s). Gezählt wird jeder Abbruch einmal, auch wenn die abgebrochene Seite offen bleibt. Die gespeicherte Grafikeinstellung bleibt unverändert.

Ein einzelner .NET-Fehler in einem Aufruf, der nur liest (Liste `READ_ONLY_ENTRIES` in `wimpeltal.js`: Tooltips, Berichte, Listen, Missionsinfo …), beendet die Partie nicht (Hinweis „Diese Aktion ist fehlgeschlagen“). Ein .NET-Fehler in einem Aufruf, der das Spiel ändern kann (Eingabe, Menüs, Laden, Speichern, Ergebnisseite …), ein Fehler im Bildaufbau, ein zweiter Fehler innerhalb einer Minute oder ein WebAssembly-Abbruch hält das Spiel an, weil der Spielstand halb geändert sein kann; danach wird kein automatischer Spielstand mehr geschrieben, damit „Fortsetzen“ beim letzten guten Stand bleibt. Geht der Grafikkontext im Spiel verloren, schreibt das Spiel sofort den automatischen Spielstand und bittet um Neuladen. Nach dem ersten manuellen Speichern bittet das Spiel den Browser einmal, den Speicher dauerhaft zu halten (`navigator.storage.persist()`). Auf iPad und iPhone hat eine Home-Bildschirm-App einen eigenen Speicher; die Einstellungen weisen darauf hin.

`?diagnose=1` zeigt Version und Ladephase und sendet je Fehler zwei kurze Berichte (Aufbau in `Hosting/README.md`). [Lokales Startprotokoll](http://127.0.0.1:8080/diagnose.html)

## Webpaket im Hintergrund vorbereiten

    ./Start-WebPreparation.ps1
    ./Publish-Web.ps1 -Aot

Der erste Befehl startet den Bau und die Prüfungen in einem eigenen Prozess und gibt PID und Protokolldateien aus. Für einen synchronen Aufruf `-Wait` ergänzen. Das vorbereitete Paket bleibt lokal unter `%LOCALAPPDATA%\Wimpeltal-Build`. Die aktuelle Webversion und das ZIP bleiben unverändert. Beide Befehle unterstützen `-Dotnet`, `-Esbuild`, `WIMPELTAL_DOTNET` und `WIMPELTAL_ESBUILD`.

Der zweite Befehl wartet auf eine laufende Vorbereitung und übernimmt ein passendes Paket samt Testbeleg nach Prüfung des Quellstands, der Werkzeuge und der Prüfsummen. Eine vergebene Versionsnummer bleibt geschützt. Bei abweichendem Stand wird neu gebaut. Mit `-CleanBuild` die Übersetzung erzwingen, mit `-AllTests` alle Freigabetests erneut ausführen. Der Schalter `-Prepare` an `Publish-Web.ps1` führt die Vorbereitung im selben Prozess aus.

Die unveränderten SDK-Ausgaben für Hauptversion, Lite und Tablet werden getrennt geprüft und lokal wiederverwendet. Änderungen an statischen Dateien benötigen nur die Hauptausgabe. Die beiden anderen Varianten liefern ausschliesslich ihre Laufzeiten. Bei einer reinen Patchnummernänderung wird die Versionsnummer beim Paketbau eingesetzt.

## Browser prüfen

Der Testlauf wählt automatisch bis zu acht Plätze nach Prozessorzahl und freiem Speicher. Mehrspielerpartien belegen mehrere Plätze, die Geschwindigkeitsmessung läuft allein. Für die Fehlersuche lässt sich die Zahl mit `Test-Web.ps1 -Jobs 1` oder `Publish-Web.ps1 -TestJobs 1` auf einen Platz begrenzen. Im Beleg stehen das gewählte Limit (`jobs`) und die Spitzenwerte für gleichzeitige Tests (`peakRows`) und belegte Plätze (`peakSlots`).

Benötigt PowerShell 7, Python (`py`) mit Playwright, Google Chrome sowie die Playwright-Browser Firefox und WebKit. Alle Tests laufen ohne Fenster, stumm, mit eigenen Profilen und eigenem Server auf 127.0.0.1. Echte Spielstände und Browserprofile werden nicht berührt.

    pwsh ./Test-Web.ps1 -Package publish/web            # Gate-Satz, wie beim Veröffentlichen
    pwsh ./Test-Web.ps1 -Package publish/web -Set full  # vollständige Matrix
    pwsh ./Test-Web.ps1 -Set source                     # Tests direkt gegen Wimpeltal.Web/wwwroot
    pwsh ./Test-Web.ps1 -Set source -Browser node      # ohne Browserstart
    pwsh ./Test-Web.ps1 -Package publish/web -Set full -Only multi_coop -Profile phones-3
    pwsh ./Test-Web.ps1 -List -Set full                 # Matrix nur anzeigen
    pwsh ./Test-Web.ps1 -Package publish/web -Only mobile_smoke -Browser firefox
    pwsh ./Test-Web.ps1 -Package publish/web -Set full -Only mobile_smoke -Browser chrome -Profile end-watch   # genau eine Zeile
    pwsh ./Test-Web.ps1 -Set source -Receiver <php.exe oder wimpeltal_reports.py>   # mit crash_reports

`-Profile` wählt Zeilen nach ihrem Profilnamen (Platzhalter wie `end-m5-*` erlaubt); zusammen mit `-Only` und `-Browser` trifft es genau eine Zeile. `-Receiver` nennt den Empfänger für `crash_reports` (Satz `source`); ohne ihn wird diese Zeile übersprungen. Spielstände und Ordner, die ein Test braucht, erzeugt der Lauf selbst (`{fixture:…}` in der Matrix: `fortress`, `format1`, `end`, `watch` aus der C#-Suite, `webpublish` als einfaches `dotnet publish` für `publish_guards`). Der Fall `previous` von `publish_guards` braucht esbuild: im Pfad oder als `$env:WIMPELTAL_ESBUILD = <esbuild.exe>`. `boot_recovery` und `graphics_recovery` prüfen den Start der kleinen Laufzeit und melden an einem Paket ohne `lite\` `SKIPPED`.

Zum Gate-Satz gehören seit 2.3.77 auch `report_order` (alle drei Browser) und `engine_fault` (Chrome). `crash_safety` läuft nur in Chrome und Firefox: Playwrights WebKit unter Windows bleibt bei einem zweiten Seitenaufruf während des Starts hängen.

Die Matrix steht fest in `Test-Web.ps1` (Skript, Browser, Profil, Sprache). Der Lauf schreibt `receipt.json` mit Paketversion, Inhaltshash (gleiche Definition wie `contentSha256` in `build.json`), Prüfung gegen `build.json`, Rechner- und Browserversionen sowie pro Test Ergebnis (`passed`, `failed`, `skipped`), Dauer und Protokolldatei. Im Gate-Satz zählt `skipped` als Fehler. Ohne `-Out` landen Belege und Protokolle unter `%TEMP%`.

`Publish-Web.ps1 -Aot` führt vor dem Austausch die C#-Tests und den Gate-Satz gegen das fertige Paket im Staging-Ordner aus (`-SkipTests` schaltet das ab, `-Test` erzwingt es ohne `-Aot`). Bei Rot bleibt das alte Paket unverändert; der Staging-Ordner wird in den Temp-Ordner verschoben (Pfad in der Warnung), damit kein `*.stage` in `publish` liegen bleibt. Jeder andere Fehler nach dem Anlegen entfernt ihn. Lässt sich der alte Paketordner nach dem Austausch nicht löschen (offene Datei), warnt das Skript mit dem Pfad und schreibt trotzdem Zip und Prüfsumme.

`publish\web` ist das Paket zum Hochladen. Ein Lauf ersetzt es nur durch ein mindestens gleichwertiges: ein Release (`-Aot` mit allen Werkzeugen, also mit `lite\`) mit bestandenem Testgate. Ein geringeres Paket (ohne `-Aot`, mit `-SkipTests`, mit `-AllowMissingTools`) darf nur ein `publish\web` ersetzen, das selbst kein Release ist (`build.json` mit `release: false`; ohne `build.json` gilt ein Ordner mit `lite\_framework` als Release). Sonst bricht das Skript vor dem Build ab; für Vergleiche `-Output <Ordner>` oder `-Target web-il`, zum bewussten Ersetzen `-Force`. `build.json` nennt in `tested`, ob das Testgate für genau diesen Inhalt bestanden wurde. Die Regeln prüft `Wimpeltal.Test/Web/publish_guards.py` mit einem Schein-Ordner unter `%TEMP%` (versteckte Parameter `-PublishRoot`, `-TestPrebuilt`, `-TestFault`, nur für diesen Test).

Einzelne Skripte nehmen einen Paketordner oder eine URL und die Browsernamen `chrome`, `firefox`, `webkit`. Ein unbekannter Name bricht mit Exit-Code 2 ab. Ein Browser, den ein Skript nicht unterstützt, wird mit `SKIPPED name: Grund` gemeldet (Exit-Code 77, wenn nichts übrig bleibt). Gemeinsame Hilfen liegen in `Wimpeltal.Test/Web/harness.py`: Konsolen- und Seitenfehler lassen einen Test scheitern (begründete Ausnahmen in `ALLOWED_CONSOLE`), und jeder Test öffnet das Spiel mit `?diagnose=1`, fängt Fehlerberichte an `crash-report.php` ab und scheitert, wenn einer gesendet wird.

    py -X utf8 Wimpeltal.Test/Web/browser_smoke.py publish/web "$env:TEMP/wimpeltal-browser-test" chrome
    py -X utf8 Wimpeltal.Test/Web/mobile_smoke.py publish/web "$env:TEMP/wimpeltal-mobile-test" firefox

`WIMPELTAL_TEST_WEAK=1` aktiviert das schwache Mobilprofil. `WIMPELTAL_TEST_LANGUAGE` legt die Sprache fest (Desktop- und Mobiltest; Französisch hat die längsten Texte). Speicherbudgets stehen in `tablet_start.py` (`BUDGETS`) und `performance.py` (`BUDGETS`, mit `--budget`). Weitere Details zu [Grafiken](WEB-ART.md). Beispielkonfigurationen für Caddy und nginx liegen in `Hosting/`.

WebKit unter Windows: Playwrights WebKit gibt wachsenden WebAssembly-Speicher nicht genullt zurück (Messung 2026-12-16: 10 von 10 Starts mit nicht leeren Seiten, auch mit 2.3.76; Chrome und Firefox 0 von 5). Ohne Abhilfe bricht 2.3.77 beim wiederholten Laden in etwa jedem vierten Durchlauf mit „Out of bounds memory access“ in der Startphase `textures` ab (7 von 26), mit geleerten Seiten nie (0 von 14). `harness.browser()` setzt deshalb für WebKit einen Haken um `WebAssembly.Memory.prototype.grow`, der nicht leere neue Seiten nullt und sie in `window.__dirtyGrows` zählt. `WIMPELTAL_WEBKIT_RAW=1` schaltet den Haken ab. Tests, die WebKit nicht über `harness.browser()` starten, haben ihn nicht.

Home-Bildschirm: `index.html` nennt `icon-180.png` als `apple-touch-icon` und `icon-48.png` als Tab-Icon, das Manifest `icon-192.png`, `icon-512.png` und `icon-maskable-512.png`. Erzeugt werden alle fünf mit `py Wimpeltal.Web\make-home-icon.py [Vorschau.png]` (Pillow, numpy); der Test `home_icon.mjs` (Satz `source`) prüft Grössen, Deckkraft und die Pflichtliste des Paketbaus.

## Offline spielen (ab 2.3.78)

Ablauf: Das Menü erscheint, vier Sekunden später fragt `offline.js` `game-config.json`, `offline.json` und `build.json` ab (immer am Browser-Cache vorbei), meldet `sw.js` für den Spielordner an und legt die gelisteten Dateien einzeln im Cache `wimpeltal-offline-<erste 16 Zeichen von contentSha256>` ab. Danach liest es `build.json` noch einmal: Hat sich der Inhalt geändert (Deploy währenddessen), wird das Abbild verworfen. Erst dann kommt die Marke `offline-complete`, ältere Abbilder werden gelöscht. Der Zustand steht als `data-offline` am `<html>`-Element und im Startprotokoll (`preparing`, `ready`, `stale`, `off`, `none`, `unavailable`, `full`, `paused`, `spared`, `failed`). Vor dem Ablegen prüft die Seite mit einem kleinen Eintrag, ob der Browser überhaupt etwas behält (`unavailable`, wenn nicht). `full` heisst: kein Platz auf dem Gerät; das halbe Abbild wird entfernt und eine Woche lang nicht neu versucht (`localStorage wimpeltal.offlinePause`, Zustand in dieser Zeit `paused`). Dieselbe Pause gilt, wenn das Ablegen dreimal in Folge aus einem anderen Grund scheitert (`wimpeltal.offlineFails`); ein Abruf, der nur am fehlenden Netz scheitert, zählt nicht. Als Worker des Spiels gilt nur eine Anmeldung genau für den Spielordner, nicht die einer Seite darüber. Fehlt `offline.json` (kurz während eines Deploys), bleibt alles, wie es ist (`none`).

Was abgelegt wird: alle Dateien des Pakets ausser `audio/`, den `.br`/`.gz`-Kopien und `sw.js`. Geräte, die dauerhaft auf der Lite-Laufzeit laufen, lassen `_framework/` weg (iPads legen daraus nur ihre eigene Laufzeit `_framework/tablet/` ab); alle anderen nehmen `lite/` mit, weil ein sicherer Start dorthin wechselt. Ein einmaliger sicherer Start oder `?lite=1` zählt nicht als Lite-Gerät. Die Marke hält fest, ob die volle Laufzeit dabei ist (`runtime`); fehlt sie, ergänzt der erste Start auf der vollen Laufzeit das Abbild. Scheitert das Ergänzen (kein Platz, Deploy währenddessen), bleibt das Lite-Abbild vollständig und benutzbar. Die Liste `offline.json` hat drei Gruppen: `common`, `runtime` (`_framework/`) und `lite`; `_framework/blazor.webassembly.js` steht in `common`, weil auch ein Lite-Start sie lädt. Rund 50 MB, zusätzlich zu Blazors eigenem Laufzeit-Cache.

`sw.js` greift nur für GET-Anfragen im Spielordner ein, nie für Teilabrufe, Medien und die Abrufe, mit denen die Seite das Abbild füllt (Kopf `X-Offline-Store`). Den Aufruf der Seite selbst leitet es ans Netz weiter. Antwortet der Server, lässt der Worker alle weiteren Anfragen dieses Starts unberührt: Sie laufen nicht einmal durch ihn hindurch, ein Besucher mit Netz bekommt also nie etwas aus dem Abbild. Schlägt der Seitenaufruf fehl, kommt die Seite aus einem vollständigen Abbild (Adresse ohne Abfrageteil `?v=`, `?art=`, `?lang=`; die Ordneradresse wird zu `index.html`), und danach kommt jede Datei dieses Starts zuerst aus demselben Abbild, auch wenn das Netz zwischendurch zurückkehrt; nur was dort fehlt, wird im Netz gesucht. Der Worker führt die Art des Starts je Seite (Kennung der Seite), damit zwei Tabs oder das im Büro eingebettete Spiel sich nicht gegenseitig umschalten, und bleibt beim Abbild, mit dem der Start begann. Für den zuletzt gestarteten steht sie zusätzlich als Notiz `offline-session` im Abbild, weil der Browser einen untätigen Worker jederzeit beendet und der nächste keine Liste mehr hat. Es ruft kein `clients.claim()`: Der erste Besuch läuft ganz ohne Worker. Grenze: Eine Verbindung, die hängt statt abzubrechen, löst den Start aus dem Abbild nicht aus.

Server: `sw.js`, `offline.json`, `build.json` und `game-config.json` müssen mit `Cache-Control: no-cache` kommen (bei Caddy ist das die Regel für alles ausser den Dateien mit Inhaltsnamen). Ein Rückbau auf ein Paket ohne `sw.js` meldet den Worker nicht ab; er bleibt harmlos (Netz zuerst) und liefert ohne Netz weiter das letzte Abbild. Notfall: `Hosting\sw-kill.js` als `sw.js` ausliefern und zusätzlich `"offline": false` setzen. Die Notfalldatei löscht die Abbilder und beantwortet nichts; abgemeldet wird der Worker durch die Seite, sobald sie `"offline": false` liest.

Tests: `offline_logic.mjs` (Satz `source`: Worker und Seitenmodul gegen einen nachgestellten Cache), `offline_start.py <Paketordner> <chrome|firefox|webkit>` (Satz `gate` in Chrome, `full` auch in Firefox und WebKit: Start und Spiel ohne Netz, Lite-Laufzeit, neues Paket, Notfalldatei, Abschalten, Einbettung, dazu ein Tablet-Profil, das dauerhaft auf der Lite-Laufzeit läuft, ohne volle Laufzeit ablegt und daraus ohne Netz starten und spielen muss). Der Testserver antwortet wie der echte (komprimierte Kopien, `no-cache`, `immutable` nur für Dateien mit Inhaltsnamen) und legt für „ohne Netz“ bei jeder Anfrage auf. Vor dem Start ohne Netz werden Blazors eigener Cache und in Chrome der Browser-Cache geleert; verlorene Anfragen der Seite (ausser Musik) machen den Test rot, und zur Gegenprobe muss derselbe Start ohne Abbild scheitern. Nicht prüfbar auf diesem Rechner: echtes Safari und die Home-Bildschirm-App auf iPhone und iPad (der WebKit-Testbrowser unter Windows ist kein Safari).

Android: `android_offline.py <Paketordner> [--keep]` fährt dasselbe in Chrome auf einem schwachen Android-Tablet im Emulator (Googles Android-SDK, Gerät `weak_tab` mit 2 Kernen und 2 GB; Orte über `ANDROID_SDK_ROOT`, `ANDROID_AVD_HOME`, `WIMPELTAL_AVD`): Start, Abbild ablegen (auf diesem Gerät nur Lite-Laufzeit), spielen, Start und Spiel ohne Netz, dazu kein Seitenabsturz und kein von Android beendeter Chrome-Prozess. Der Test startet den Emulator selbst und schliesst ihn wieder (`--keep` lässt ihn laufen). Er gehört zu keinem Satz, weil er das SDK und rund 3 GB Arbeitsspeicher braucht. Die Seite erreicht das Gerät über `adb reverse` als `http://localhost:<Port>/`; nur so ist sie ein sicherer Kontext, den Service Worker verlangen. Der Emulator läuft mit der Grafikkarte des Rechners (`-gpu host`): mit dem Software-Renderer `swiftshader` stürzte das Emulator-Programm selbst zweimal ab, während 2.3.77 lud (nach dem Seitenaufruf, vor dem Menü; 16.12.2026; `-gpu swangle` wählte ebenfalls swiftshader, andere Software-Modi sind nicht probiert, die Ursache ist nicht bekannt). Das Gerät ist also schwach in Speicher und Prozessor, nicht in der Grafik. Ein Paket ohne `offline.json` wird nur gestartet und gespielt (Vergleich mit älteren Ständen).
