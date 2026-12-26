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
Todesmeldungen. An Discord gehen ausschließlich Accountname, Charaktername, Klasse, Level und ein
selbst hinterlegter poe.ninja-Link.

### poe.ninja-Link

Adresse des Charakters auf poe.ninja im Browser kopieren, dann im Tray-Menü unter
*poe.ninja-Link einfügen* den Charakter wählen. Discord zeigt anderen dann den Button
*Auf poe.ninja ansehen* (im eigenen Profil ist er nicht sichtbar). Außerdem steht *poe.ninja ↗* neben der
Klasse, und Zeilen und Bild sind anklickbar. Das Programm fragt poe.ninja nicht ab,
nach einem Ligawechsel muss der Link also neu eingefügt werden.

### Bug-Berichte

`/bug` im Spielchat legt eine Nummer in die Zwischenablage. Das Programm öffnet dann das Bug-Forum des
laufenden Spiels, und ein Browser-Skript füllt den neuen Beitrag mit Nummer, Screenshots und
Systeminformationen aus. Abgesendet wird er von Hand.

Einmalig einrichten:

1. [Tampermonkey](https://www.tampermonkey.net) installieren, in Chrome und Edge in den Details der
   Erweiterung *Nutzerskripts zulassen* einschalten.
2. Dort ein neues Skript anlegen, den Inhalt von `browser/poe-bug-post.user.js` einfügen und speichern.
3. Für Screenshots einen kostenlosen Schlüssel von <https://api.imgbb.com> in den Einstellungen eintragen.

Hochgeladen werden mit F8 aufgenommene Bilder, die höchstens 5 Minuten alt sind (maximal 4). Das geschieht
sofort nach `/bug`, also vor dem Absenden des Beitrags. Jeder mit dem Link kann sie sehen, auch sichtbaren Chat.
Die Links zum Löschen stehen in `%APPDATA%\now-exiling\uploads.txt`.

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
