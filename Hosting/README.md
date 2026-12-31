[Spielstände mit persönlichem Code synchronisieren · Python-Dienst und Einrichtung](Spielstaende.md)

# Optionale Fehlerberichte für Wimpeltal

Das Webpaket funktioniert weiterhin auf einem statischen Server. Auf dem Zielserver ist Python bereits vorhanden. Der Betreiber übernimmt die Portierung des Empfängers in einen kleinen Python-Dienst. Die folgenden Angaben beschreiben die geplante Anbindung.

## Python-Dienst auf dem Zielserver

Der Webclient sendet an `./crash-report.php` relativ zur Spieladresse. Der Webserver kann diesen Pfad intern an den Python-Dienst weiterleiten. Der Client folgt keinen HTTP-Weiterleitungen.

Die Prüfungen der [PHP-Referenz](crash-report.php) bleiben erhalten. Nur POST mit `application/json` zulassen, bei vorhandenem `Sec-Fetch-Site` ausschliesslich `same-origin` akzeptieren und die tatsächliche Anfragegrösse auf 512 Byte begrenzen. Genau die sieben vorgesehenen Felder mit denselben Typen, erlaubten Werten und Zahlenbereichen prüfen. Berichte ausserhalb des Webordners mit privaten Dateirechten speichern, parallele Schreibzugriffe sperren und bei 1 MiB rotieren. Die HTTP-Statuscodes der Referenz beibehalten.

## Alternative Einrichtung mit PHP 8

1. Auf dem Server neben dem öffentlichen Stammordner der Domain einen **privaten** Ordner `wimpeltal-reports` erstellen. Wenn die Domain aus `public_html` ausgeliefert wird, liegen `public_html` und `wimpeltal-reports` nebeneinander. Nur dem PHP-Benutzer Zugriff geben. Der Ordner darf auch über andere Domains nicht öffentlich erreichbar sein.
2. `crash-report.php` neben die veröffentlichte `index.html` kopieren, zum Beispiel nach `public_html/demos/wimpeltal/`. PHP muss den privaten Ordner beschreiben dürfen. Bei fehlendem Zugriff antwortet der Endpunkt mit HTTP 503. Keine Berichte im Webordner ablegen. Ein GET auf das Skript liefert 405. Bei erneutem Deployment mit Verzeichnisersetzung die PHP-Datei wieder mitkopieren.
3. Auf dem betroffenen Gerät die Spieladresse mit `?diagnose=1` aufrufen. Bei einem abrupten Abbruch dieselbe Adresse innerhalb von zwei Stunden **im selben Tab** neu laden. Für normale Aufrufe ohne diesen Parameter ist die Funktion aus.
4. Die Datei `wimpeltal-reports/reports.ndjson` über den privaten Dateimanager oder per SFTP lesen. Jede Zeile ist ein JSON-Objekt mit UTC-Eingangszeit. Ein erfolgreicher Bericht erhält HTTP 204. Ab 1 MiB wird die letzte Datei als `previous.ndjson` aufgehoben. Nach der Diagnose beide Dateien löschen und das PHP-Skript bei Bedarf entfernen.

Die Phase grenzt den Fehler ein. `bootstrap` und `runtime` betreffen Startskripte und WebAssembly, `art` und `sprites` die Bildaufbereitung, `storage` das Lesen der Spielstände, `textures` den Aufbau der Grafik, `menu` und `game` den laufenden Betrieb. `no-webgl2` bedeutet, dass sich kein WebGL-2-Kontext anlegen liess. `contextlost` meldet einen verlorenen Grafikkontext. `memory` kennzeichnet eine speicherbezogene Fehlermeldung. `interrupted` bedeutet lediglich, dass der Abschlussmarker fehlte. Ursachen können ein Prozessabbruch oder eine andere ungeplante Unterbrechung sein. Wenn iPadOS den Tab und seine Sitzungsdaten verwirft, bleibt unter Umständen kein Bericht.

Der Client schickt höchstens acht Meldungen (vier Paare, siehe unten) pro Aufruf mit Spielversion, Phase, Fehlerklasse, Plattform- und Browserfamilie, iOS-Hauptversion soweit erkennbar und einer Zahl in `line`. Keine Spielstände, Namen, URLs, Cookies oder vollständigen Fehlertexte. Der Webserver kann wie bei anderen Anfragen eigene Zugriffslogs führen. Der Empfänger ist öffentlich beschreibbar. Meldungen als unbestätigte Hinweise behandeln und bei Bedarf Anfragelimits beim Hoster setzen.

Der Test `py Wimpeltal.Test/Web/crash_reports.py php` startet einen lokalen PHP-Server mit einem temporären Ausgabeverzeichnis. Statt `php` kann auch der Pfad zum Python-Empfänger (`wimpeltal_reports.py`) angegeben werden; der Test startet ihn dann auf 127.0.0.1 hinter einem kleinen Vorschaltserver. Er verändert keine echten Berichte.

## Lokales Startprotokoll ab 2.3.53

Mit `?diagnose=1` schreibt der Browser zusätzlich ein lokales Protokoll. Im Ladebild auf **Startprotokoll** tippen oder im selben Browser unter derselben Spieladresse direkt `diagnose.html` öffnen. Diese Seite startet kein WebAssembly und benötigt kein WebGL. Sie zeigt höchstens drei Versuche der letzten zwei Stunden und kann den Text kopieren oder die lokalen Protokolle löschen. Die Zeitgrenze wird beim nächsten Diagnosezugriff überprüft. Bei gesperrtem oder gelöschtem Browserspeicher ist keine Wiederherstellung möglich.

Die Zeiten sind Millisekunden seit dem jeweiligen Aufruf. `load` markiert den Beginn, der Bildname mit Abmessungen die abgeschlossene Dekodierung. `rgba-sum` zählt die rechnerische Summe aller dekodierten Bildflächen, `atlas` die angeforderten Texturen der Spielatlanten. `wasm` ist die Grösse des linearen WebAssembly-Speichers, soweit verfügbar. Keiner dieser Werte misst den gesamten Arbeitsspeicher des Tabs. `graphics-retry` markiert den zweiten Start, `ready` das erreichte Menü. `report` nennt den HTTP-Status des Berichtsversands. Dieses Detailprotokoll bleibt auf dem Gerät. Der Server erhält weiterhin nur die sieben Felder des Fehlerberichts.

Ab 2.3.54 liefern auch `promise` und `engine` ohne Skriptzeile den letzten Prüfschritt. Im Menü bezeichnet `TT` die letzte Aktion. 00 steht für den Menüstart, 01 für Neues Spiel, 02 für Missionen, 03 für Laden, 04 für Tutorial, 05 für Einstellungen, 06 für Fortsetzen und 07 für Spiel starten. Eine bekannte Fehlerklasse wie `TypeError` steht nur im lokalen Protokoll. Weder die Fehlermeldung noch Spielstanddaten werden übertragen.

Bei `art / 402100` hat die Lite-Version den Ladeversuch für `birch.webp` begonnen. Der Eintrag allein belegt keinen Speichermangel. `retry` zeigt den zweiten Ladeversuch. Nach `birch.webp fallback forest` nutzt das Spiel den vorhandenen Laubbaum samt Fällanimation. Der HTTP-Status 204 bestätigt nur die Annahme des Fehlerberichts.

## Zusätzliche Diagnose bei einem Abbruch

Ab Version 2.3.52 zeigt ↶ beim Diagnosestart zusätzlich den letzten offenen Startpunkt derselben Version innerhalb von zwei Stunden, soweit lokaler Speicher verfügbar ist. Beim Erreichen des Menüs und beim regulären Verlassen wird der lokale Startpunkt gelöscht. Ein zweiter offener Diagnosetab kann ebenfalls diesen Hinweis auslösen. Der Hinweis allein erzeugt keinen Serverbericht. `401001` bei Version 2.3.50 bedeutet Lite, Sparsam, Warenbogen nach dem Dekodieren und vor der Bildaufbereitung. Die Prüfnummer beweist keine Absturzursache.

Mit `?diagnose=1` zeigt der Ladebildschirm ab 2.3.50 auch Version, Phase und Prüfnummer. Bei einem Hänger diese Zeile fotografieren. Nach einem abrupten Abbruch die Diagnoseadresse im selben Tab nochmals öffnen. Ein Bericht mit `interrupted` setzt dieselbe Spielversion und einen erhaltenen Sitzungsstand voraus, der weniger als zwei Stunden alt ist. Die UTC-Zeit bezeichnet den Eingang beim Server. Die gemeldete iOS-Hauptversion stammt aus der Browserkennung und kann von der installierten Version abweichen.

Ab 2.3.46 enthält `line` bei `interrupted` den letzten gespeicherten Zwischenstand als sechsstellige Zahl `PFTTMM`. Ab 2.3.50 gilt das auch für `startup` bei einem Zeitüberschreiten. Ab 2.3.53 enthält auch `contextlost` die Prüfnummer. Bei einem Grafikverlust während des Starts versuchen Mobilgeräte mit Sitzungsspeicher einmal automatisch mit reduzierten Texturen neu zu starten. Dies gilt nicht im laufenden Spiel oder mit `?lite=0`. Der Wert `401200` in der Phase `art` bei 2.3.52 markiert den Ladebeginn von `workers-directions.webp` im sparsamen Lite-Profil. Null bedeutet, dass keine Details vorliegen. Ab 2.3.77 tragen auch Skriptfehler den Prüfstand statt der Skriptzeile; Ursache und Datei stehen im zweiten Bericht. Der Empfänger benötigt keine weiteren Felder.

- P steht für Sparsam (1), Ausgewogen (2), Hoch (3) oder die kleine Laufzeit (4).
- F ist beim Vorspulen 1, beim automatischen Grafik-Neuversuch ab 2.3.53 während des Starts 2, sonst 0.
- TT ist in `art` der zuletzt bearbeitete Bildbogen nach fester Platznummer ab 1 (auch bei paralleler Verarbeitung), in `textures` die Anzahl begonnener Texturatlanten und in `game` die längste gemessene Framezeit im letzten Intervall in aufgerundeten 10-ms-Schritten.
- In `art` zeigt MM ab 2.3.49 bei der kleinen Laufzeit in der Zehnerstelle die Grafikstufe an (0 sparsam, 1 ausgewogen, 2 hoch). Die Einerstelle steht für den Beginn des Ladeversuchs (0), das dekodierte Bild (1), die ausgewerteten Bildausschnitte (2) oder die abgeschlossene Verarbeitung (3). Slot 22 steht für das Gelände, dort gibt es nur 0 und 3. Die Nummer 06 ist `menu-icons.webp`, nach den drei Gebäudebögen und zwei freien Plätzen. Bei einem kleinen iPad bedeutet etwa `400601`, dass das Menübild in der kleinen Laufzeit im Sparmodus dekodiert wurde. Bei 2.3.48 wird nur der Beginn protokolliert.
- Ab `textures` schätzt MM die seit `textures` angeforderten RGBA-Atlanten in aufgerundeten 8-MiB-Schritten. Andere Grafikpuffer, Browser- und Systemspeicher sind darin nicht enthalten.

TT und MM sind auf 99 begrenzt. Im Spiel wird der Zwischenstand ungefähr alle drei Sekunden und bei einem Wechsel des Vorspulmodus aktualisiert. Ein Abbruch benennt die zuletzt erreichte Phase und kann auch nach einem Neuladen erscheinen. Er beweist keinen Speichermangel.

## Zweiter Bericht ab 2.3.77

Jeder Fehler sendet zwei Zeilen mit denselben Feldern `version`, `phase`, `code`. Die erste trägt in `line` den Prüfstand wie oben (immer unter 500000). Die zweite trägt eine sechsstellige Zahl `DFCOMS` ab 500000. Der Client sendet die zweite Zeile erst, wenn die erste beantwortet oder gescheitert ist, daher stehen die beiden Zeilen einer Seite in `reports.ndjson` in dieser Reihenfolge. Ausnahme: verlässt die Seite in der Zwischenzeit (Neuladen, Schliessen, `pagehide`), sendet sie die wartende zweite Zeile sofort mit `keepalive`; dann können die beiden Zeilen in beliebiger Reihenfolge ankommen. Zeilen aus mehreren Tabs oder Geräten können sich immer mischen. Der Empfänger braucht dafür keine Änderung; der Zahlenbereich 0 bis 1000000 bleibt. Ein Bericht vom Typ `interrupted` nach einem Neuladen enthält beide Zeilen nur, wenn die abgebrochene Seite schon 2.3.77 war.

- D Gerät: 5 iPhone, 6 iPad (auch im Desktop-Modus), 7 Android-Handy, 8 Android-Tablet, 9 PC oder anderes Gerät (auch Touch-Laptops, Chromebooks).
- F Merkmale, addiert: 1 kleine Laufzeit (`lite`), 2 Seite war vor dem Fehler verdeckt (Hintergrund, anderer Tab), 4 sicherer Start nach einem Abbruch.
- C Fehlerart: 0 keine Angabe, 1 TypeError, 2 RangeError, ReferenceError, SyntaxError, EvalError oder URIError, 3 WebAssembly-Abbruch (RuntimeError, `unreachable`), 4 Speicher (Speicherzugriff ausserhalb, Speicher voll), 5 .NET-Ausnahme, 6 Netz oder Laden (`Failed to fetch`, `NetworkError`, `Load failed`), 7 andere DOMException oder benannte Fehlerklasse, 8 Laufzeit beendet (`ExitStatus`, `Aborted(`), 9 kein Fehlerobjekt.
- O Herkunft: 0 unbekannt, 1 `index.html`, 2 `wimpeltal.js`, 3 anderes Spielmodul, 4 Laufzeitskript in `_framework`, 5 `blazor.webassembly.js`, 6 WebAssembly-Code, 7 andere Herkunft (zum Beispiel Browsererweiterung).
- M WebAssembly-Speicher: 0 unbekannt, 1 unter 64 MiB, 2 unter 128, 3 unter 192, 4 unter 256, 5 unter 320, 6 unter 384, 7 unter 512, 8 unter 768, 9 ab 768 MiB. Gerätespeicher und Grafikspeicher sind nicht enthalten.
- S Sekunden seit Beginn der Phase: 0 unter 1, 1 unter 3, 2 unter 10, 3 unter 30, 4 unter 60, 5 unter 120, 6 unter 300, 7 unter 900, 8 unter 3600, 9 länger.

Beispiel: `640052` = 6 iPad, 4 sicherer Start nach einem Abbruch, 0 keine Fehlerklasse (etwa bei `contextlost`), 0 Herkunft unbekannt, 5 WebAssembly-Speicher 256 bis 320 MiB, 2 drei bis zehn Sekunden nach Beginn der Phase. Von Hand lesen: die Ziffern von links nach rechts in die Liste oben einsetzen.

Gesendet werden weiterhin nur die sieben Felder. Fehlertext, Stack, Dateipfade und Spielstände bleiben auf dem Gerät.
