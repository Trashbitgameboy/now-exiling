# now-exiling

Kleines Windows-Tray-Programm, das im Discord-Profil anzeigt, mit welchem Account und Charakter
du gerade Path of Exile oder Path of Exile 2 spielst.

## Einrichten

1. `NowExiling.exe` starten und den Accountnamen eintragen.
2. In Discord muss unter *Einstellungen → Aktivitätsprivatsphäre* das Teilen der Aktivität erlaubt sein.
3. Im Tray-Menü unter *Meine Charaktere* die eigenen Charaktere anhaken.

Die Application ID ist fest eingebaut (`Settings.cs`). Die Bilder `assets/poe1.png` und `assets/poe2.png`
sind im Developer Portal unter den Namen `poe1` und `poe2` hochzuladen.

## So funktioniert es

Wird Discord geschlossen, beendet sich das Programm nach etwa 30 Sekunden selbst. Wurde es vor Discord
gestartet, wartet es, bis Discord läuft. Abschalten lässt sich das in den Einstellungen.

Das Programm liest `logs\Client.txt` des laufenden Spiels. Ausgewertet werden nur Level-ups und
Todesmeldungen. An Discord gehen ausschließlich Accountname, Charaktername, Klasse und Level.

Grenzen:

- Direkt nach einem Charakterwechsel ist der neue Charakter erst nach einem Level-up oder Tod bekannt.
  Über *Ich spiele gerade* lässt er sich von Hand wählen.
- In den Logs stehen auch Gruppenmitglieder. Deshalb die eigenen Charaktere anhaken.

Einstellungen liegen in `%APPDATA%\now-exiling\settings.json`.

## Bauen

Benötigt das .NET 10 SDK.

```
dotnet test
dotnet publish src/NowExiling -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

Dieses Projekt steht in keiner Verbindung zu Grinding Gear Games oder Discord.
