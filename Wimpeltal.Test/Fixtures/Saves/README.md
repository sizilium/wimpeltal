# Referenzspielstände

Die ersten beiden Dateien enthalten eine KI-Partie mit fünf Spielern auf Kartengrösse 3 mit Seed `8667715887436237`. GZip dient nur der Ablage im Testprojekt.

* `format-0.save.gz` wurde mit Wimpeltal 2.3.41 nach 360 Spielsekunden gespeichert.
* `format-1.save.gz` entstand nach der Übernahme dieser Partie und weiteren 60 Spielsekunden. Die gespeicherte Militärwertung kann noch den historischen Zählfehler enthalten. Der Leser berechnet sie aus den vorhandenen Rittern.

Bei 0 → 1 übernimmt der Leser die alte Kartengrösse oder berechnet sie aus den beiden Dimensionswerten. Fehlt bei einem alten Spiel ohne Missionsdaten die Spielart, wird Einzelspiel gesetzt. Format 1 schreibt `save_format` im Spielkopf und `complete` im letzten Abschnitt `save_end 0`. Der ursprüngliche Datenstrom bleibt beim Laden unverändert. Bei fehlenden einzelnen KI-Blöcken oder falscher Zuordnung bricht das Laden ab. Historische Spiele ohne Missionsdaten und ohne KI-Aufträge erhalten für markierte KI-Spieler neue Auftragsstapel.

Binäre Amiga-Spielstände enthalten vier Spielerblöcke. Diese liest der Binärleser direkt ein. Markierte KI-Spieler erhalten beim Import eine Steuerung. `SavegameCompatibilityTests` baut einen solchen Stand mit einer Platzlücke auf und prüft die separate Konvertierung. Die Tests in `SaveFormatTests` laden jedes archivierte Format, simulieren weiter und prüfen die erneut geladene Partie.

* `format-2.save.gz` stammt aus dem Integrationstest für eine besetzte Fahne. Die Goldlieferung ist beim Speichern noch am zweiten Warenplatz. Der Test lädt während des Hinwegs und erneut im Moment der Übernahme.

Bei 1 → 2 bleibt eine bereits übernommene Ware beim Träger. Das optionale Feld `state.pickup_slot` zählt ab eins und kennzeichnet ausschliesslich eine laufende Abholung. Ohne das Feld gibt es keine solche Reservierung.

* `format-3.save.gz` enthält drei Geologen nach 469 Spielsekunden. Zwei haben gerade die erste zusätzliche Probe erreicht, der dritte ist bei Schritt 6.

Bei 2 → 3 bleiben die Schritte 0 bis 6 unverändert. Der bisherige Rückweg mit `survey.step = 7` wird beim Laden im Speicher auf 11 gesetzt. Damit bleiben auch abgebrochene Aufträge auf dem Heimweg. In Format 3 stehen 7 bis 10 für zusätzliche Proben.

* `format-4.save.gz` zeigt nach 284 Spielsekunden vier Gäste im Wirtshaus. Die Brauerei ist in Betrieb.

Bei 3 → 4 wird die virtuelle Lebensmittelgruppe in den Wareneingängen von 26 auf 27 verschoben. Nummer 26 bezeichnet ab Format 4 Bier. Bestehende Lager und Produktionsstatistiken erhalten leere Zusatzfelder. Ohne Besuch gibt es keinen Bonus.

Neue Missionen 1–10 in Format 4 kennzeichnen die zusätzlichen Ziele über `mission_goals`. Die Produktion steht in einzelnen Feldern `produced_*`. Besetzte Posten und vorhandene Gebäude werden beim Laden aus der Karte ermittelt. Ältere Missionen ohne Kennzeichnung behalten den klassischen Sieg und die bisherigen Texte.

## Neue Speicherformate ab 2.3.116

Im Abschnitt `[game 0]` benennt `save_format` die Version des Datenformats. Die optionale Angabe `game_version` nennt die Wimpeltal-Version, die zuletzt gespeichert hat. Ältere Spielstände dürfen dieses Feld weglassen. Nur `save_format` entscheidet, welche Migrationen laufen. Versionsnummern der Serverrevisionen, Profilabgleich und IndexedDB sind davon unabhängig.

### Ablauf bei einem neuen Feature

1. Prüfen, ob sich die Bedeutung bestehender Werte ändert oder neue Pflichtdaten entstehen. Für reine Darstellungsänderungen und zusätzliche optionale Metadaten bleibt das Format gleich.
2. Bei einer Formatänderung in `Wimpeltal.Core/SaveFormat.cs` eine Funktion mit den Parametern `ConfigFile file, string header` anlegen und am Ende von `Upgrades` eintragen. Der erste neue Eintrag nach Format 4 migriert ausschliesslich 4 → 5. Die Länge dieser Liste ergibt automatisch die aktuelle Formatnummer für alle Speicherwege.
3. Alte Werte innerhalb dieser Funktion anhand der bisherigen Bedeutung eindeutig umrechnen. Fehlende Daten mit sicheren, reproduzierbaren Werten ergänzen. Unauflösbare Widersprüche mit `InvalidDataException` ablehnen. Die Migration arbeitet nur im eingelesenen Dokument. Die Versionsnummer erhöht der Leser nach erfolgreichem Schritt. Die letzte Sektion muss `[save_end 0]` bleiben.
4. Schreib- und Leselogik des Features sowie die Abschlussprüfung in `Validate` aktualisieren. Neue Revisionen dürfen keine Waren erzeugen, Aufträge doppelt starten oder Spielzeit verändern. Bei einer laufenden Aktion jeweils direkt vor und nach dem Zustandswechsel speichern und mit einer durchgespielten Partie vergleichen.
5. Einen echten neuen Referenzstand ablegen, die Prüfsumme ergänzen und einen Testfall für das neue Format in `ArchivedGameResumesAndRoundTrips` sowie in `Wimpeltal.Test/Web/legacy_saves.py` hinzufügen. Historische Daten unverändert lassen. Zusätzlich beschädigte Daten, ein unbekanntes Folgeformat und eine erneute Speicherung nach der Migration testen.
6. Manuelle Spiele, Schnellspeichern, „Fortsetzen“, Browser-Neustart und Gerätewechsel prüfen. Falls ältere Programme das neue Format nicht mehr lesen können, vor Freigabe den Schutz vor Überschreiben auch beim Abgleich zwischen unterschiedlichen Programmversionen prüfen.

Ein Laden allein schreibt die Quelldatei nicht um. Wer nach einer echten Formatänderung auf eine ältere Programmversion zurückwechseln möchte, sollte das Original als separaten Spielstand behalten.

* `format-6.save.gz` enthält nach 173 Spielsekunden einen Träger mit Stein auf einer Brücke. Das Deck belegt keinen Wasserplatz. Bei 5 → 6 bleiben vorhandene Wege und Karten erhalten und die Liste der Brücken startet leer.
* `format-7.save.gz` zeigt nach 507 Spielsekunden einen Reserveschützen unterwegs zum Turm. Das Ziel der Hauptburg ist ein freier Schütze. Bei 6 → 7 beginnen Ziel, Reserve und Ausbildungszeit (`bow.reserve`) bei null. Kein Siedler ist als Verstärkung (`bow.reinforcement`) unterwegs. Bisherige Schützen und laufende Ausbildungen an Posten bleiben erhalten.

* `format-8.save.gz` hält in Mission 10 den Augenblick nach der ersten Eroberung von Solloks Posten auf Feld 3426 fest (617 Spielsekunden). Beim Laden von Format 7 sind keine verlorenen Posten, Grenzstreitigkeiten oder Briefe vorgemerkt. Die optionale Zeile `persona` enthält für die letzten beiden verlorenen Posten und den Grenzposten je die Position und die Spielsekunde. Anschliessend folgen Zeitpunkt, Anzahl und benutzte Konflikttexte pro Empfänger. Die beiden letzten Werte seit der zweiten Vorschau von Format 8 merken sich den Gruss und die Nachricht vom Wachposten. Null steht für noch nicht versandt, sonst stehen die Werte 1 bis 20 für die zehn Gesichter mit je zwei Texten. Der frühere Referenzstand mit neun Werten bleibt lesbar.

## Prüfsummen

`SaveFormatTests.ArchivedFixturesAreUnchangedAndCoverEveryFormat` prüft die SHA-256 jeder Datei (Liste `ArchivedFixtures` im Test) und verlangt für jedes Format von 0 bis `SaveFormat.Current` eine Referenz. Eine neue Referenz für Format N+1 wird dort mit ihrer Prüfsumme eingetragen; bestehende Einträge werden nie geändert. `ArchivedGameResumesAndRoundTrips` lädt jedes Format (auch 2), spielt weiter, speichert und lädt erneut. Im Browser lädt `Wimpeltal.Test/Web/legacy_saves.py` die Formate 0 bis 8 aus IndexedDB nach einem Neustart und setzt sie fort.

Beim Laden werden Meldungen unbekannter Typen und die Hinweis-Post für Einsteiger (Typen 23 bis 26) verworfen. Vor 2.3.77 galt das nur für Typ 5.

## Format 5

Seit 2.3.170 stehen Baufortschritt, Ausbildung, Brand, Munition und Feldpositionen optional am jeweiligen Militärgebäude. Ältere Stände beginnen ohne Anbau. Die Referenz enthält nach 355 Spielsekunden zwei Schützen in der Hauptburg der Testsiedlung.
* `format-9.save.gz` stammt aus `ArcherSupportsSecondDuelAfterLosingFirstKnight` in 2.3.206 nach 369 Spielsekunden. Zwei Ritter und ein Schütze ziehen gemeinsam los. Die Ritter teilen sich die Auftragskennung `assault_order`. Ältere Spielstände verwenden bei laufenden Angriffen die Kennung null und unterscheiden die Angreifer nach Spieler und Ziel.
* `format-10.save.gz` stammt aus `CustomVictoryLastPostSurvivesCastleLossAndReload` nach 281 Spielsekunden. Der Spieler hat seine Hauptburg verloren und hält noch den Wachturm auf (31, 24). Im freien Spiel steht `victory = 1` für alle Militärgebäude und `victory = 0` für die Hauptburg. Fehlt die Zeile, gelten die bisherigen Regeln.
* `format-12.save.gz` zeigt nach 300 Spielsekunden zwei KI-Reiche auf einer quadratischen Welt der Grösse 3 (48 x 80 Felder, 2.4.11). Die Zeile `map.square = 1` steht nur bei diesen Karten. Fehlt sie, gelten die bisherigen Seitenlängen. In älteren Formaten ist sie ungültig.
* `format-13.save.gz` stammt aus einer eigens erzeugten Partie auf der Welt «Inseln» (2.5.0). Nach 74 Spielsekunden ist ein Schiff mit neun Waren zwischen zwei Häfen unterwegs. Häfen, Werften und Schiffe stehen in der Zeile `sea`. In älteren Spielständen fehlt sie, dann gibt es keine.
