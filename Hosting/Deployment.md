# Wimpeltal auf dem Server aktualisieren

## Vor dem Wechsel

Beim Wechsel auf 2.3.174 zuerst das private Paket `Wimpeltal-Sync-2.3.174.zip` prüfen und den Profildienst aktualisieren. Danach das neue Webpaket aktivieren. Bei bestehenden Installationen die vorhandene Umgebungsdatei, den Dienstnamen und die Datenbank beibehalten. Steam wird neben einem eingerichteten SSO-Anbieter automatisch angeboten, sofern es nicht ausdrücklich deaktiviert wurde. Siehe [Anmeldeanbieter](Spielstaende.md).

Für die häufigeren Flüsse in neuen Online-Partien prüft `check_deploy.py` Regelwerk 34 und die Unterstützung für acht Reiche im Koop-Modus. Beim ersten Start ergänzt der Dienst in `rooms` und `mp_saves` das Feld `coop`. Vorhandene Partien behalten Spielmodus und Regelwerk.

Für neue Mehrspielerpartien mit 30 Minuten Arbeitsbonus ab der Rückkehr muss der Dienst Regelwerk 8 unterstützen. Ältere Partien behalten ihre bisherigen Regeln. Für individuelle Vorräte und KI-Stärken muss er `playerSettings: 1` melden. Die vier Module `save_sync.py`, `sso.py`, `rooms.py` und `friends.py` gemeinsam austauschen. Der Dienst ergänzt in der bestehenden SQLite-Datei die Tabellen für private Partien, separate Mehrspielersicherungen und Freundschaften. Bestehende Profile und Spielstände bleiben erhalten. Einstellungen liegen im vorhandenen Profilfortschritt. Für diesen Schritt ist keine Konvertierung der Datenbank nötig.

1. Nur die freigegebene Web-ZIP in ein neues, leeres Verzeichnis entpacken. Mit `sha256sum -c Wimpeltal-Web-2.3.174.zip.sha256` prüfen. Versionsnummer und `contentSha256` in `build.json` müssen mit dem bestandenen Prüfbeleg übereinstimmen. Bisherigen Ordner für die Rückkehr behalten.
2. Das zweite Archiv enthält den **privaten** Profildienst. Niemals in den Webordner entpacken. Bestehende Datenbank und Konfiguration beibehalten. Vor dem Update eine konsistente SQLite-Sicherung an einem privaten Ort anlegen, etwa mit `sqlite3 /var/lib/wimpeltal/saves.sqlite3 ".backup '/privater/pfad/vor-update.sqlite3'"`. Bei bestehenden Installationen zuerst den tatsächlichen Pfad prüfen.
3. Das Beispiel verwendet Linux, systemd und einen vorhandenen Dienstbenutzer `wimpeltal`. Den Dienstcode nach `/opt/wimpeltal/sync` legen. In `/opt/wimpeltal` eine virtuelle Umgebung mit `python3 -m venv venv` erstellen und `venv/bin/python -m pip install gunicorn -r sync/requirements-sso.txt` ausführen. Für reinen Codebetrieb genügt Gunicorn ohne die SSO-Abhängigkeiten.

## Dienst und Website

1. `sync.env.example` nach `/etc/wimpeltal/sync.env` kopieren, als root mit Modus 0600 schützen. Eigene HTTPS-Origin ohne Pfad und Spielpfad mit beiden Schrägstrichen setzen. Im Stammverzeichnis gilt `/`. Bei abweichender Datenbank auch die Schreibrechte der Unit anpassen. Die optionale Apple-Schlüsseldatei muss für den Dienst lesbar sein. Einrichtung der Anbieter siehe [Spielstände](Spielstaende.md).
2. `wimpeltal-sync.service` nach `/etc/systemd/system/` kopieren und mit `systemctl daemon-reload` sowie `systemctl enable --now wimpeltal-sync` laden. Bei bestehendem Dienst `systemctl restart wimpeltal-sync`. Lokal mit `curl -fsS 'http://127.0.0.1:8765/save-sync?providers'` prüfen. Die Antwort muss `"multiplayer": 1`, `"multiSeats": 4`, `"coopSeats": 8`, `"maxRuleset": 26`, `"friends": 1` und `"multiSaves": 1` enthalten. Für reinen Codebetrieb darf `available` leer sein.
3. Den passenden Proxy-Ausschnitt aus dem nginx- oder Caddy-Beispiel in die vorhandene Site übernehmen. Host und Pfad anpassen. Keine Zugriffsprotokolle mit Anmeldeparametern. Bestehende Fehlerberichte unter `./crash-report.php` unverändert lassen. Konfiguration vor dem Neuladen mit `nginx -t` bzw. `caddy validate` überprüfen.
4. Erst nach erfolgreichem Dienststart den öffentlichen Ordner atomar auf das neue Paket umstellen. Vorhandene versionierte Dateien für laufende Tabs erreichbar halten. Das Spiel benötigt den abschliessenden Schrägstrich.

## Profile und tägliche Bereinigung

Die Bereinigung greift bei Profilen ohne SSO nach acht Kalendermonaten und bei verknüpften Profilen nach zwei Kalenderjahren ohne Nutzung. Die kürzere Frist gilt ab der ersten fälligen Bereinigung auch für bestehende Profile. Vor dem Dienstwechsel die Datenbank sichern und die aktualisierte `privacy.html` berücksichtigen.

Beide Dateien `wimpeltal-cleanup@.service` und `wimpeltal-cleanup@.timer` nach `/etc/systemd/system/` kopieren. Vor dem Aktivieren Benutzer, Arbeitsverzeichnis, Python-Pfad und Schreibzugriff auf die richtige Datenbank mit dem laufenden Dienst abgleichen. Die Instanz entspricht dem Namen der Umgebungsdatei ohne Endung. Für `/etc/wimpeltal/live.env` gilt folgender Ablauf.

```sh
systemctl daemon-reload
systemctl enable --now wimpeltal-cleanup@live.timer
systemctl list-timers wimpeltal-cleanup@live.timer
```

Für `sync.env` stattdessen `@sync` verwenden. Der Timer bereinigt täglich auch ohne Verkehr. Zusätzlich prüft der Dienst selbst bei Anfragen einmal täglich und verarbeitet bei Rückstau bis zu acht Profile pro Minute. Details zu Ablauf und Sicherungen stehen in [Spielstände](Spielstaende.md).

## Kontrolle und Rückkehr

`python3 check_deploy.py https://spiel.example.org/demos/wimpeltal/ 2.3.174` prüft Version, Datenschutzerklärung, Musik-Bytebereiche, Mehrspieler- und Freundesfunktionen sowie Anbieter ohne Schreibzugriff. Für erwartete Anbieter deren Namen ergänzen, z. B. `google microsoft discord steam`. Den ausgegebenen Hash mit dem lokalen Beleg vergleichen. Anbieteranzeige beweist keine erfolgreiche Anmeldung. Für jeden freigeschalteten Anbieter mit einem Testprofil anmelden, wieder öffnen und ein zweites Gerät verbinden.

Mit vier verschiedenen Profilen einem Raum beitreten und mit einer Direktnachricht prüfen, dass die beiden übrigen Personen sie nicht empfangen. In einer zweiten Partie drei Menschen und eine KI auf Karte 4 starten. Danach „Koop gegen KI“ mit zwei, drei und vier Menschen prüfen. Die KI erhält jeweils gleich viele Plätze wie die Menschen. Bei drei Menschen gilt „Sehr gross“, bei vier „Riesig“. Die Vorräte und KI-Stärke auf dem letzten Platz ändern und die Partie speichern. Beim Laden die Gäste in anderer Reihenfolge beitreten lassen und die Platzzuordnung prüfen.

Für dasselbe Profil auf zwei Geräten Musiklautstärke und Sprache ändern und prüfen, dass nach dem Abgleich beide Werte auf beiden Geräten erhalten bleiben. Auf demselben Build zwei verschiedene Testprofile benennen, eines über die Suche finden, eine Freundschaftsanfrage senden und annehmen. Einen Raum eröffnen, das zweite Profil einladen, damit beitreten, Porträts prüfen und eine Partie starten. Auf beiden Seiten bauen, Chat und Wiederverbindung prüfen und die Partie bei unterbrochener Gastverbindung speichern. Nach Verlassen der Partie mit dem Gastgeberprofil laden. Prüfen, dass nur das ursprüngliche Gastprofil wieder beitreten kann und die Partie nach dem Start denselben Stand erreicht. Einzelheiten und Grenzen stehen in [Spielstände](Spielstaende.md#private-partien).

Bei Problemen zuerst den Webordner zurückschalten. Den kompatiblen neuen Dienst möglichst laufen lassen. Falls der Dienst selbst betroffen ist, Schreibzugriffe kurz sperren, aktuellen Datenbestand sichern und den alten Dienst samt Konfiguration wieder einsetzen. Eine alte Datenbankkopie nur nach separater Prüfung wiederherstellen, damit neue Spielstände erhalten bleiben.
