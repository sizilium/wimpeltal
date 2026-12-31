# Spielstände zwischen Browsern und Web-Apps synchronisieren

Im Hauptmenü oben rechts das Profil öffnen. Das lokale Profil mit Name und Porträt bleibt auf diesem Gerät aktiv. Für freiwilligen Serverabgleich **8-stelligen Code erstellen** wählen oder einen eingerichteten Anmeldedienst verwenden. Auf dem zweiten Gerät im Profil den achtstelligen Code eingeben und **Verbinden** wählen. Er gilt einmal für fünf Minuten. Für weitere Geräte jeweils **Code für ein weiteres Gerät** wählen. Für die Home-Bildschirm-App zuerst die Installation abschliessen, dann den Code in Safari erzeugen.

Unter **Weitere Optionen** lassen sich der persönliche Wiederherstellungscode mit 24 Zeichen anzeigen und das Profil nach dem Abgleich abmelden. Vorher einen Zugang sichern. Nach der Abmeldung startet ein eigenes leeres lokales Profil. Lokale Daten werden dabei nicht sicher vom Datenträger gelöscht. Für getrennte Benutzer auf einem gemeinsam genutzten Gerät empfehlen sich separate Browserprofile. Wer einen gültigen Code hat, kann Spielstände lesen, ändern und löschen.

Alle benannten Spielstände und Schnellspeicherungen des aktiven Profils werden mit den Serverdaten zusammengeführt. Auch „Fortsetzen“ wird synchronisiert. Spielername, Profilbild, freigeschaltete und gewonnene Missionen, Bestzeiten und Wimpel werden ebenfalls abgeglichen. Seit 2.3.131 werden auch Musik, Soundeffekte, beide Lautstärken, Grafikwahl, Vollbildwunsch, Sprache, Nachrichtenfilter und die drei Schalter für Bau- und Kamerasteuerung im Profil abgeglichen. Die tatsächliche Darstellung hängt weiterhin von der Geräteunterstützung und der automatischen Leistungsanpassung ab. Die automatische Sicherung erfolgt nach etwa zehn Sekunden, danach bei verbundenen Geräten alle 30 Sekunden und beim Verlassen des Tabs. Hintergrundübertragungen können vom Betriebssystem unterbrochen werden. Beim nächsten Start wird der Abgleich nachgeholt. Bei einem bestätigten Spielende entfällt die zugehörige Fortsetzen-Sicherung auch auf dem Server. Bei Konflikten bleibt die lokale Sicherung als „Resume (…)“ unter Spiel laden erhalten. Der Abgleich erfolgt beim Start, nach dem Speichern und Löschen, bei der Rückkehr ins Hauptmenü, nach Wiederherstellung der Verbindung und im sichtbaren Hauptmenü minütlich. Neue Downloads werden während einer Partie zurückgestellt. Offline normal weiterspielen und speichern. Vor dem Gerätewechsel online ins Hauptmenü zurückkehren und etwaige Fehlermeldungen im Profil beachten. Bei abweichenden parallelen Änderungen bleibt die lokale Fassung unter einem zusätzlichen Namen erhalten. Das Löschen eines synchronisierten Spielstands wird auf die anderen Geräte übertragen. Abmelden entfernt den lokalen Zugang, widerruft keinen Code und löscht keine Serverdaten.

## Bestehende Installationen aktualisieren

Zunächst die alte SQLite-Datei mit der SQLite-Backupfunktion sichern. Beim Wechsel von 2.3.111 auf 2.3.116 den bisherigen Datenbankpfad beibehalten, den Python-Dienst aktualisieren und neu starten. Die Tabelle `progress` wird beim ersten Zugriff ergänzt. Bestehende Spielercodes, Geräte, Speicherplätze und Löschmarken bleiben erhalten. Anschliessend das Webpaket aktualisieren. Alte Clients erhalten dieselbe Antwort wie zuvor. Mit einem älteren Dienst zeigt die neue Webversion einen ausstehenden Profilabgleich an und synchronisiert weiterhin die bisherigen Spielstände.

Auf jedem bisher verwendeten Gerät einmal die neue Version mit dem vorhandenen Code öffnen. Der höchste Freischaltstand bleibt erhalten. Pro Mission zählen jeder nachgewiesene Sieg, die kürzeste Bestzeit und die höchste Wimpelzahl. Eine Freischaltung allein ergibt keinen Sieg. Hat ein Gerät bereits ein Profilbild hochgeladen, übernimmt ein neu verbundenes Gerät dieses Bild. Danach wird eine neue Auswahl automatisch übertragen. Bei gleichzeitig abweichender Auswahl bleibt die zuerst auf dem Server gespeicherte Änderung erhalten. Für das Bild wird nur die Nummer des gewählten Porträts übertragen.

Neue Spielstände enthalten ab 2.3.116 neben der bisherigen Formatnummer die optionale Angabe `game_version`. Ab Format 4 sind Bier, Wirtshaus und Brauerei enthalten. Die aktuelle Engine liest auch die Formate 0 bis 3. Vor dem Laden neuer Spielstände alle Spielgeräte aktualisieren. Der Dienst speichert die Bytes unverändert. Datenmigrationen übernimmt die Spiel-Engine beim Laden. Die Revisionsnummer `rev` auf dem Server dient nur der Prüfung gleichzeitiger Änderungen.

## Optionale Anmeldung ab 2.3.120

Die vier Module `save_sync.py`, `sso.py`, `rooms.py` und `friends.py` zusammen installieren. Ohne Anbieter bleibt die Codefunktion verfügbar. Für Anmeldedienste in der Dienstumgebung `python -m pip install -r requirements-sso.txt` ausführen. Pro Anbieter eine eigene Webanwendung registrieren. Für das Beispiel unten `WIMPELTAL_GAME_PATH=/demos/wimpeltal/` setzen, bei Installation im Stammverzeichnis gilt standardmässig `/`. Die exakte Rücksprungadresse ist z. B. `https://spiel.example.org/demos/wimpeltal/save-sync?provider=google`. Für Discord und Apple nur den letzten Wert ersetzen. Bei Microsoft den Plattformtyp Web für Organisationskonten und persönliche Konten verwenden. Die Rücksprungadresse lautet hier ohne Abfrageparameter `https://spiel.example.org/demos/wimpeltal/save-sync`. Der Dienst ordnet die Antwort über den gespeicherten Anmeldevorgang zu. Anmeldedaten ausschliesslich in der privaten Dienstumgebung hinterlegen.

| Anbieter | Rücksprungwert | Umgebungsvariablen |
|---|---|---|
| Google | google | WIMPELTAL_GOOGLE_CLIENT_ID und WIMPELTAL_GOOGLE_CLIENT_SECRET |
| Microsoft | microsoft | WIMPELTAL_MICROSOFT_CLIENT_ID und WIMPELTAL_MICROSOFT_CLIENT_SECRET |
| Discord | discord | WIMPELTAL_DISCORD_CLIENT_ID und WIMPELTAL_DISCORD_CLIENT_SECRET |
| Apple | apple | WIMPELTAL_APPLE_CLIENT_ID (Services ID), WIMPELTAL_APPLE_TEAM_ID, WIMPELTAL_APPLE_KEY_ID und WIMPELTAL_APPLE_PRIVATE_KEY_FILE (privater Pfad zur .p8-Datei) |
| Steam | steam | OpenID 2.0 ohne API-Schlüssel. Mit einem anderen eingerichteten SSO-Anbieter automatisch aktiv. Für Steam allein `WIMPELTAL_STEAM_ENABLED=1` setzen, zum Abschalten `WIMPELTAL_STEAM_ENABLED=0`. |

Für Steam muss der Dienst die öffentliche Spieladresse aus Ursprung und `WIMPELTAL_GAME_PATH` bilden können. GET-Parameter `openid.*` unverändert an `save-sync` weiterreichen und ausgehendes HTTPS zu `steamcommunity.com` zulassen. Die SteamID erst nach Bestätigung durch Steam zuordnen. Nur die gehashte Kennung speichern.

Nach Neustart zeigt `GET ./save-sync?providers` die aktivierten Anbieter. Rücksprünge per GET und bei Apple per POST zulassen. Keine Abfrageparameter protokollieren. Die Datenbank speichert die Kontozuordnung über Anbieter und Kennung. Die Anmeldung im verbundenen Profil verknüpft ein Konto, ein bereits anderweitig verknüpftes Konto wird abgelehnt. Zur Kontrolle vom zweiten Gerät anmelden und Namen, Porträt und Spielstände prüfen.

## Betrieb

Die Python-Dateien [save_sync.py](save_sync.py), [sso.py](sso.py), [rooms.py](rooms.py) und [friends.py](friends.py) liegen getrennt vom öffentlichen Webpaket. Im lokalen Entwicklungsserver `py -E serve_web.py` läuft der Dienst unter `http://localhost:8080/save-sync`. Er speichert in `~/.wimpeltal-preview/saves.sqlite3`. Die Vorschau lauscht nur auf dem lokalen Rechner.

Für die Website die WSGI-Anwendung separat unter derselben HTTPS-Origin wie Wimpeltal betreiben. Keine öffentliche Dateifreigabe des Python-Verzeichnisses oder der Datenbank. Beispiel für eine private Linux-Installation mit Gunicorn und nginx, aus dem Verzeichnis mit save_sync.py als eigener Dienstbenutzer gestartet

```sh
umask 077
export WIMPELTAL_SYNC_DB=/var/lib/wimpeltal/saves.sqlite3
export WIMPELTAL_ORIGIN=https://spiel.example.org
gunicorn --bind 127.0.0.1:8765 --workers 2 --timeout 60 save_sync:application
```

Die Origin enthält nur Schema, Host und ggf. Port. Der Pfad der Location muss relativ zur index.html genau `./save-sync` sein. Bei einem vorgeschalteten Proxy die tatsächliche Client-IP aus einer ausschliesslich vom eigenen Proxy gesetzten Quelle bereitstellen. Das Beispiel verwendet einen lokalen, privat gebundenen Backend-Port.

```nginx
location = /demos/wimpeltal/save-sync {
    client_max_body_size 43m;
    proxy_set_header X-Wimpeltal-Peer $remote_addr;
    proxy_set_header Authorization $http_authorization;
    proxy_pass http://127.0.0.1:8765;
    proxy_cache off;
    access_log off;
}
```

Für genau diese Proxykonfiguration `WIMPELTAL_TRUST_LOCAL_PROXY=1` setzen. Der Dienst akzeptiert den vom Proxy überschriebenen Header nur von Loopback. Sonst wird die direkte Gegenstelle verwendet. Keine Codes, Anfragen, Antworten oder Authorization-Header protokollieren. Die vorhandene Fehlerdiagnose bleibt separat. TLS am Proxy terminieren, Zugriff und gesamte Speicherbelegung begrenzen, private Datenbank einschliesslich Backups schützen und Löschfristen festlegen. Die Datenbank enthält Spielstandnamen, Zeitangaben, lesbare Spielstände, Porträtnummer und Missionsfortschritt. Zugangscodes werden dort nur als Hash gespeichert. Eine lokale Browserkopie des persönlichen Codes ermöglicht den automatischen Abgleich.

Falsche Codeeingaben führen je IP zu Wartezeiten von 1, 2, 4, 8 Sekunden bis höchstens 300 Sekunden. Ein gültiger Login oder 15 Minuten nach Ablauf der letzten Sperre setzt die Folge zurück. Abgewiesene Versuche während einer Sperre verlängern sie nicht. Der Status enthält die Restzeit und den HTTP-Header `Retry-After`. Bereits verbundene Geräte können weiter speichern. Die Limits pro Profil sind 32 MiB pro Datei, insgesamt 128 MiB, 512 aktive Spielstände und 8192 verschiedene Dateinamen einschliesslich Löschmarken. Pro Gegenstelle sind 12 neue Profile pro Stunde und 600 Anfragen pro Minute vorgesehen. Dateien und Löschmarken bleiben bis zur Löschung durch Spieler bzw. Betreiber erhalten.

## Einstellungen im Profil

Der Dienst ergänzt pro Feld in `progress.settings` den Wert und eine eigene Revision. Ändern zwei Geräte unterschiedliche Felder, bleiben beide Änderungen erhalten. Bearbeiten sie denselben Wert auf demselben Stand, gilt die zuerst bestätigte Änderung. Die Geräte übernehmen sie beim nächsten Abgleich. Vorhandene Serverwerte haben Vorrang vor neu importierten lokalen Vorgaben. Ältere Clients ohne Einstellungsfelder können sie nicht löschen. Bei einem älteren Dienst bleiben die Änderungen bis zur Aktualisierung lokal erhalten.

## Freunde und Einladungen

Ab 2.3.129 gehört `friends.py` zum privaten Dienst. Der Dienst ergänzt beim ersten Start die Tabellen `directory`, `contacts` und `invites`. Auch bereits verbundene Profile mit Spielernamen sind damit auffindbar. Vor dem Wechsel über diese Sichtbarkeit informieren und die aktualisierte Datenschutzerklärung bereitstellen. Beim Zurücksetzen des Dienstes auch die neuen Tabellen bei einer manuellen Profillöschung berücksichtigen. SQLite-Fremdschlüssel dazu mit `PRAGMA foreign_keys=ON` einschalten.

Die Suche im Profil zeigt ab drei Zeichen höchstens zwölf passende Namen, Porträts und zufällige öffentliche Kennungen. Wer seinen Namen leert, verschwindet nach dem Abgleich aus der Suche. Bestehende Kontakte bleiben erhalten. Zum Anfragen selbst einen Namen wählen. Beide Seiten können eine Freundschaft entfernen. Bei Ablehnung ist eine erneute Anfrage in derselben Richtung 24 Stunden gesperrt. Pro Profil sind 20 Anfragen pro Stunde und 100 Kontakte einschliesslich offener Anfragen möglich.

Im freien Warteraum kann der Gastgeber Freunde einladen. Die andere Person erhält beim Annehmen den Raumcode für den regulären Beitritt. Die Einladung reserviert keinen Platz. Übrige Einladungen verfallen, sobald der Raum voll ist oder das Spiel beginnt. Gerätecodes bleiben geheim. Die API verwendet `op=friends` am selben Endpunkt wie der Abgleich. `GET ./save-sync?providers` liefert zusätzlich `friends: 1`.

### Freundeschat und Onlinestatus

Bei `directChat: 1` meldet das sichtbare Spiel oder Menü mit `op=friends`, `action=list` und `presence=true` die Anwesenheit des verbundenen Profils. In `friend_presence` steht die Ablaufzeit, 35 Sekunden nach der letzten Meldung. Nur bestätigte Freunde erhalten den Status. Die Suche und offene Anfragen zeigen ihn nicht.

`messages`, `message` und `read` verwenden die öffentliche Kennung des bestätigten Freundes. Der Freundeschat ist vom Raumchat und den Spielständen getrennt. Er übermittelt keine Partie oder Kartenposition. Die Tabelle `direct_chats` verknüpft das Gespräch mit der Freundschaft und hält die letzte laufende Nummer fest. In `direct_messages` bleiben pro Gespräch höchstens die letzten 100 Nachrichten in Klartext mit Lesestatus für jeweils bis zu 24 Stunden abrufbar. Beim Verdrängen entfallen Text und Lesestatus sofort. Die zufällige Sendekennung bleibt mit Nummer, Richtung und Ablaufzeit bis zum Ablauf für die Erkennung von Wiederholungen erhalten.

Die nächste gültige POST-Anfrage oder die tägliche Bereinigung entfernt abgelaufene Einträge. Das Löschen der Freundschaft oder eines der Profile löscht das Gespräch samt Nummerierung und Nachrichten über die SQLite-Fremdschlüssel.

## Private Partien ab 2.3.138

Im Modus „Jeder gegen jeden“ wählt der Gastgeber im Warteraum zwei bis vier Menschen, bis zu zwei KI-Gegner auf den verbleibenden Plätzen und die Kartengrösse 3, 4 oder 5. Standard bleibt die Zweierpartie auf Karte 3. Das Spiel startet erst, wenn alle vorgesehenen Menschen beigetreten und online sind. Gäste können einen Warteraum verlassen. In einer laufenden Partie beendet ausdrückliches Verlassen die Partie für alle, auch nach dem Verlust einer Burg. Wer weiter zusieht, bleibt verbunden.

Der Server meldet `multiSeats: 4`. Neue Clients senden dieses Feld ebenfalls. `configure` setzt `humans`, `ai` und `mapSize` vor Spielbeginn. `lobbyRevision` schützt die Auswahl und den Start vor parallelen Änderungen. Bei gesicherten Partien sind Konfiguration und Sitzreihenfolge fest. Alte Sicherungen behalten das Regelwerk 1. Erweiterte Konfigurationen verwenden das Regelwerk 2. Die zusätzlichen Spalten legt der Dienst beim Start an.

Ab 2.3.139 meldet der Dienst zusätzlich `playerSettings: 1`. Vor dem Start wählt der Gastgeber ein Porträt und setzt die Vorräte (10–50, Standard 30) und bei KI-Plätzen die Stärke (0–100, Standard 75). Gäste können die Werte ansehen. Beim Laden sind sie fest. `supplies` enthält alle Plätze, Menschen zuerst, `skills` nur die KI-Plätze. Beide verwenden intern ganze Zahlen von 0 bis 40. Abweichende Einstellungen werden in `player_setup` mit Regelwerk 3 gespeichert. Ältere Sicherungen behalten ihre Standardwerte und ihr Regelwerk.

### Koop gegen KI ab 2.3.166

Im Warteraum wählt der Gastgeber „Koop gegen KI“. Die Zahl der KI entspricht der Zahl der Menschen. Bei zwei Menschen stehen „Gross“ und „Sehr gross“ zur Wahl. Bei drei Menschen ist „Sehr gross“ vorgegeben, bei vier „Riesig“. Alle Reiche behalten ihre eigenen Vorräte und Gebäude. Der Gastgeber stellt die Werte für jedes Reich einzeln ein. Ein Händler kann zwischen zwei verbündeten menschlichen Reichen bis zu sechs Waren je Lieferung verschicken.

Im Reiter „Grundbau“ errichtet jeder Handelspartner einen Händler für drei Bretter und einen Stein. Im fertigen Gebäude den Empfänger wählen und pro Einheit einmal die gewünschte Ware antippen. Ein Tipp auf einen belegten Packplatz entfernt diese Einheit. „Einmal senden“ erteilt einen Einzelauftrag. Mit „Dauerauftrag“ wiederholt der Händler dieselbe Lieferung, bis sie gestoppt wird. Bei mehreren Handelsposten desselben Spielers steht die Nummer des Postens auch im eigenen Gebäudefenster.

Ab Regelwerk 12 holen Träger die Waren aus angeschlossenen Lagern. Für jeden Handelsposten gibt es einen Esel. Während er reist, können die Träger die nächste Sendung vorbereiten. Eine priorisierte Baustelle behält die noch fehlenden Bretter und Steine im eigenen Wegenetz. Der Händler lässt ihr einen Platz in der Versandwarteschlange und fordert seltener Ware an. Daueraufträge schützen zusätzlich die Bretterreserve der Hauptburg. Fehlt Nachschub, wartet der Auftrag. Ein Stopp gibt bereits angelieferte Waren zurück. Abgereiste Sendungen kommen noch an.

Die Strecke zwischen den Fahnen der beiden Handelsposten braucht einen begehbaren Landweg, aber keine gemeinsame Strasse. Ein ankommender Esel nimmt eine vollständige Gegenlieferung mit, wenn der Empfänger sie für genau diesen Heimatposten beauftragt hat und sie dort schon bereitsteht. Die KI nutzt dieselben Waren und Wege. Bei Regelwerk 11 bleiben die sofortige Abreise ohne Träger und die Beschränkung auf menschliche Händler erhalten.

Ab 2.3.168 geben überzählige Landträger bei leeren Fahnen ihren Platz früher frei. Ein Träger bleibt für die Strecke zuständig. Neue Online-Partien verwenden dafür Regelwerk 13. Bestehende Partien und Sicherungen bis Regelwerk 12 behalten die bisherige Wartezeit.

Bei einem Wechsel von drei oder vier auf zwei Menschen im Koop wählt die Lobby wieder „Gross“. Der Gastgeber kann anschliessend „Sehr gross“ wählen. Änderungen an Vorräten oder KI-Stärke behalten diese Wahl bei.

Der Dienst meldet über `save-sync?providers` zusätzlich `"coopSeats": 8`. Für den klassischen Modus bleibt `"multiSeats": 4` erhalten. Seit 2.3.171 sendet der Webclient `"maxRuleset": 30`. Nur Räume ab Regelwerk 11 erlauben `"coop": true` beim Anlegen oder Konfigurieren. Bei einem Moduswechsel passt der Dienst fehlende Angaben zu KI und Kartengrösse an. Widersprüchliche Angaben weist er ab. Die Lobbyrevision umfasst den Spielmodus. Ab Regelwerk 14 können vier Menschen gemeinsam gegen vier KI auf Karte 7 spielen. Das gilt auch beim Wechsel aus einem voll besetzten klassischen Raum. Bei älteren Regelwerken bleiben höchstens drei Personen pro Team möglich. Die Startplätze und der Spielverlauf älterer Partien bleiben unverändert.

Der Dienst ergänzt das Feld `coop` beim Start in `rooms` und `mp_saves`. Für bestehende Partien ist es aus. Beim Laden bleiben Modus, Plätze und Regelwerk fest. Der Bauauftrag für den Händler (Typ 29) und der Handelsauftrag 26 gelten nur im Koop-Modus. Ab Regelwerk 12 gibt es zusätzlich den Dauerauftrag 27 und den Stopp 28 mit Nummer und Position des eigenen Handelspostens. Der Handelsauftrag enthält Nummer und Kartenposition von Start- und Zielgebäude sowie ein bis sechs Warennummern. Jede Seite prüft bei der Ausführung Besitz, Bündnis, Warenbestand und Weg. Dieselben Aufträge stellen den Verlauf nach einer Unterbrechung wieder her.

Neue Partien mit 2.3.171 verwenden Regelwerk 30. Bei der Wiederaufnahme bleibt die gespeicherte Regelversion erhalten. Bogenschützen gibt es online ab Regel 15. Ab Regel 23 erhalten Schützentürme Bauarbeiter und Material unabhängig voneinander. Ab Regel 24 können Spieler Anbauten priorisieren und Bogen und Pfeilbündel im Transportmenü einordnen. Ab Regel 25 nutzen Bauern mit Arbeitsbonus zusätzliche Saatplätze. Ab Regel 26 zählt Schützenhilfe erst beim Abschuss aus dem Stand. Bauern mit Wirtshausbonus verteilen ihre Felder unregelmässiger.

Ab Regel 28 stehen Brücken und zufällige Flüsse zur Verfügung. Ab Regel 29 plant die KI Brücken samt Zufahrten und prüft mögliche Abkürzungen. Ab Regel 30 gelten der neue Fischbestand, schnellerer Bootsverkehr mit bis zu zwei Booten pro Strecke und die an Ritter angepasste Bewegung und Nahkampfreichweite der Schützen. Für neue Partien mit diesen Regeln den Dienst vor dem Webclient aktualisieren. Frühere Mehrspielerstände behalten ihre damalige Simulation.

### Ältere Regelwerke

Ab 2.3.165 meldet der Webclient `maxRuleset: 10`. Bei freien Fusswegen werden auch Wasserstrecken zwischen zwei begehbaren Uferpunkten gemieden. Gespeicherte Online-Partien mit Regelwerk 1 bis 9 behalten ihre bisherige Wegsuche. Den Dienst zuerst aktualisieren.

Ab Regelwerk 9 kehren überzählige Träger an vollen Fahnen um, Fahrgäste gelangen nach Verlust der Fähre ans Ufer, und ein Angriff zieht mit den noch vorhandenen Rittern los.

Ab 2.3.151 meldet der Webclient `maxRuleset: 8`. Ab Regelwerk 8 beginnen die 30 Spielminuten Arbeitsbonus erst nach dem Rückweg vom Wirtshaus. Bei älteren Mehrspielerpartien bleiben die bisherigen 20 Minuten ab Ende des Aufenthalts erhalten. Den Profildienst vor dem Webpaket aktualisieren.

Ab 2.3.148 meldet der Webclient `maxRuleset: 7`. Regelwerk 7 verbessert die Verteidigung der KI, insbesondere an der Hauptburg. Laufende Partien und bestehende Sicherungen behalten ihr bisheriges Regelwerk auch beim erneuten Speichern.

Ab 2.3.147 meldet der Webclient `maxRuleset: 6`. Neue Räume verwenden Regelwerk 6 mit Arena-Strategie der KI, längerer Ausbildung höherer Ränge und neuer Ranggewichtung im Kampf. Ältere Räume und Sicherungen behalten die bisherigen Trainingszeiten und Kampfgewichte.

In 2.3.146 meldet der Webclient bei Mehrspieleranfragen `maxRuleset: 5`. Neue Räume verwenden damit Regelwerk 5 mit zwei Bier je Korn, acht Minuten je Bier und Posten, angepasster Kornverteilung der KI und etwa 47 % zusätzlicher Kampfkraft je Rang statt bisher 45 %. Gastgeber mit `maxRuleset: 4` erstellen weiterhin Räume mit Regelwerk 4. Die strategische KI gilt ab Regelwerk 4. Regelwerke 1 bis 3 sowie Replaydateien ohne Angabe verwenden die frühere KI. Der Dienst liefert `ruleset` im Raumzustand und behält es beim Laden und erneuten Speichern bei. Clients können neuere Regelwerke weder laden noch betreten. Den Dienst vor dem Webpaket aktualisieren.

Der Gruppenchat erreicht alle Menschen. Ab drei Menschen bietet das Chatfenster zusätzlich einzelne Empfänger an. Das Feld `to` enthält die Sitznummer, beginnend bei null. Der Server liefert Direktnachrichten ausschliesslich an Absender und Empfänger aus. Sie liegen wie der Gruppenchat im Klartext auf dem Server. Pro Gespräch und im Gruppenchat bleiben jeweils bis zu 40 Nachrichten erhalten. Eine Antwort enthält die letzten 40 für das jeweilige Profil sichtbaren Nachrichten.

Alle Mitspielenden benötigen jeweils ein eigenes verbundenes Profil und dieselbe Spielversion. Nur den achtstelligen Raumcode mit den eingeladenen Personen teilen. Geräte- und Wiederherstellungscodes geheim halten. Ein Profil kann jeweils einem Raum angehören. Mit demselben Profil lässt sich die Partie nach einer Unterbrechung auch auf einem anderen Gerät wieder aufnehmen.

Der bestehende HTTPS-Endpunkt `./save-sync` nimmt die authentifizierten Aktionen über POST mit `op=multi` an. Unter `GET ./save-sync?providers` signalisiert `multiplayer: 1` die Unterstützung. Alle Worker verwenden dieselbe lokale SQLite-Datei. Eine Transaktion ordnet die Aktionen aller Beteiligten. Alle Browser berechnen die Spielwelt aus demselben Startwert und den bestätigten Befehlen. Der Dienst gibt 50 Schritte pro Sekunde vor und vergleicht die gemeldeten Prüfsummen für denselben Schritt. Er führt die Simulation selbst nicht aus. Das Verfahren eignet sich für private Partien unter Bekannten.

Nach fünf Sekunden ohne Rückmeldung einer Seite pausiert die Spielzeit. Nach 30 Minuten Inaktivität läuft der Raum ab. Verlässt jemand die Partie ausdrücklich oder weichen die Prüfsummen voneinander ab, bleibt der geschlossene Raum höchstens zwei Minuten abrufbar. Der nächste POST nach Ablauf löscht die Raumdaten samt Chat, Befehlen und Prüfsummen. Eine Nachricht darf höchstens 240 Zeichen umfassen. Pro Profil sind zehn Nachrichten in zehn Sekunden möglich. Das Befehlsprotokoll ist auf 32 768 Befehle und 16 MiB pro Partie begrenzt. Vier Geräte am gleichen Anschluss benötigen bei 320 ms Abfrageintervall gemeinsam rund 750 Abfragen pro Minute. Für diese Abfragen gelten eigene Grenzen von 420 je Profil und 2400 je Anschluss pro Minute.

## Mehrspieler-Spielstände ab 2.3.130

Der Gastgeber kann eine laufende Partie auf dem Server sichern, auch wenn die Verbindung des Gasts ausfällt. Die Spielzeit pausiert nach fünf Sekunden ohne Rückmeldung. Eine Sicherung benötigt eine Verbindung zum Dienst. Bei unterbrochener Verbindung des Gastgebers kann der Client nach Wiederverbindung den zuletzt bestätigten Zeitpunkt übermitteln, solange der Raum noch besteht. Unbestätigte lokale Aktionen sind nicht enthalten. Nach dem Schliessen bleibt höchstens das zweiminütige Zeitfenster des Raums. Abweichende Prüfsummen sperren die Sicherung.

Pro Gastgeber sind 32 Sicherungen mit insgesamt 128 MiB Befehlsdaten möglich. Nur der Gastgeber kann sie auflisten, laden und löschen. Sie bleiben unabhängig vom Ablauf des Raums erhalten. Einzelspieler-Spielstände, Fortsetzen und Chat bleiben getrennt. Beim Laden erhält der Gastgeber einen neuen Warteraum für die ursprünglichen Profile. Besteht eine Freundschaft, versucht der Dienst eine Einladung innerhalb der üblichen Schutzgrenzen. Alternativ den neuen Raumcode mitteilen. Erst beim gemeinsamen Start berechnen alle Geräte den gespeicherten Verlauf erneut. Das Löschen der Sicherung beendet keine bereits geladene Partie.

Die Tabellen `mp_saves` und `mp_events` liegen in der privaten SQLite-Datei. `mp_restored` hält die Gastreservierung, `mp_deleted` verhindert bis zum Ablauf des Ursprungsraums, dass eine verspätete Wiederholung eine gelöschte Sicherung neu anlegt. Die API meldet `multiSaves: 1`. Unter `op=multi` dienen `saves`, `save`, `load` und `delete` der Verwaltung. Bei einer Wiederholung nach verlorener Antwort dieselbe Sicherungs-ID senden. Ein Release darf dieselbe Regelversion `RULESET` in `rooms.py` nur bei identischem deterministischem Verlauf verwenden. Vor Änderungen an Kartenerzeugung, Simulation oder Befehlen gespeicherte Partien erneut durchspielen. Bei Inkompatibilität die Regelversion erhöhen und einen Migrationspfad vorsehen. Der Dienst lehnt fremde Regelversionen ab.

## Prüfung im Repository

```powershell
py -E -X utf8 -m unittest Hosting.test_save_sync Hosting.test_sso Hosting.test_rooms Hosting.test_friends Hosting.test_multisaves Hosting.test_parties Hosting.test_party_stress
py -E -X utf8 Wimpeltal.Test/Web/multi_four.py publish/web "$env:TEMP/wimpeltal-four" chrome firefox
py -E -X utf8 Wimpeltal.Test/Web/sync_merge.py
py -E -X utf8 Wimpeltal.Test/Web/sync_resume.py
py -E -X utf8 Wimpeltal.Test/Web/sync_profile.py
$env:WIMPELTAL_SYNC_TEST='1'
py -E -X utf8 Wimpeltal.Test/Web/mobile_smoke.py publish/web "$env:TEMP/wimpeltal-sync" chrome firefox
Remove-Item Env:WIMPELTAL_SYNC_TEST
```

Die Tests verwenden temporäre Datenbanken und eigene Browserprofile.

## Inaktivität und Übernahme ab 2.3.145

- Ab der letzten authentifizierten Nutzung gelten für reine Code-Profile acht Kalendermonate und für Profile mit mindestens einer gespeicherten SSO-Verknüpfung zwei Kalenderjahre. Die Frist endet am gleichen Kalendertag zur selben UTC-Uhrzeit. Fehlt der Tag im Zielmonat, gilt dessen letzter Tag. Bei letzter Nutzung am 30. Juni endet die Frist ohne SSO am 28. oder 29. Februar des Folgejahres. Eine tatsächliche Anmeldung, Synchronisierung oder Nutzung über ein verbundenes Gerät erneuert die Frist. Fremde Suchanfragen und Einladungen tun das nicht. Bei der ersten Migration zählt für vorhandene Profile der Zeitpunkt der Migration.
- Der tägliche Lauf entfernt Profil, Zugänge, Kopplungen, Fortschritt, Spielstände und Freundschaften. Mehrspielerstände setzen genau die ursprünglichen Profile voraus. Auch gemeinsame Sicherungen mit einem gelöschten Teilnehmer entfallen, ebenso abgelaufene Räume. Lokale Browserdaten und externe Sicherungen haben eigene Lebenszyklen. Bei einer Wiederherstellung der Datenbank vor der Freigabe die Bereinigung mit der Dienstumgebung über `python save_sync.py --cleanup` ausführen.
- Wer ein Code-Profil mit einem neuen SSO-Konto verknüpft, behält dasselbe Profil. Bei bestehendem Zielkonto die Übernahme innerhalb von fünf Minuten bestätigen. Alternativ im SSO-Profil unter „Weitere Optionen“ das alte Code-Profil mit dessen Einmal- oder Wiederherstellungscode übernehmen. Name, Avatar und Einstellungen des Zielprofils haben Vorrang. Fehlende Werte, Missionserfolge und bestätigte Kontakte werden ergänzt. Gleichnamige unterschiedliche Spielstände werden nummeriert. Ein zweiter Fortsetzen-Stand wird unter „Spiel laden“ erhalten.
- Vorher alle Geräte synchronisieren und das alte Profil aus laufenden Partien nehmen. Falls beide Profile verschiedene Plätze in derselben Mehrspielersicherung belegen, ist die Zusammenführung gesperrt. Zwei SSO-Profile werden nie zusammengeführt. Die alten Gerätezugänge verfallen nach erfolgreicher Übernahme. Dort erneut über SSO anmelden. Zugangsdaten niemals per Chat oder Support übermitteln.
