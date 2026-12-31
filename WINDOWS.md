# Windows-Entwicklung

Öffne `Wimpeltal.sln` oder führe die folgenden PowerShell-Befehle im Projektordner aus. Du brauchst das .NET-9-SDK.

```powershell
dotnet test Wimpeltal.sln -c Release
dotnet publish Wimpeltal/Wimpeltal.csproj -c Release --self-contained -r win-x64 -p:PublishSingleFile=true -o publish/windows
```

`Wimpeltal starten.cmd` öffnet den Build aus `publish/windows` im Vollbild mit 2560 × 1440 Pixeln. Eine andere Auflösung kannst du mit `-r 1920x1080` übergeben.

Die Windows-Version braucht die sechs extrahierten Amiga-Dateien des Originalspiels im Ordner `Daten`. Sie sind urheberrechtlich geschützt und nicht Teil dieses Repositorys. Für den Ton gehört `bass.dll` (x64) von [un4seen.com](https://www.un4seen.com/) nach `Wimpeltal/bass/win-x64`. Git ignoriert diesen Ordner. Für einen separaten lokalen Spielordner kannst du den Inhalt von `publish/windows` und den Ordner `Daten` zusammen kopieren und dort `Wimpeltal.exe` starten.

Neue Spielstände liegen in `%USERPROFILE%\Saved Games\Wimpeltal`, die Einstellungen in `%APPDATA%\Wimpeltal\user.cfg`. Ab Version 2.3.27 liest das Spiel auch das bisherige Profil. Beim Weiterspeichern wird der neue Ordner verwendet. Gleichnamige Spielstände im neuen Ordner haben Vorrang.
