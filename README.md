<p align="center"><img src="docs/images/banner.jpg" alt="Now-Exiling"></p>

<p align="center">
  <a href="https://github.com/Trashbitgameboy/now-exiling/releases/latest"><b>Neueste Version herunterladen</b></a> (Windows)
</p>

Kleines Programm für den Windows-Infobereich. Es zeigt im Discord-Profil, mit welchem Charakter du gerade Path of Exile
oder Path of Exile 2 spielst, und hilft beim Crafting und bei Bug-Berichten.

- [Discord-Status](#discord-status) mit Charakter, Level, Gebiet und Toden
- [Crafting-Reihenfolge](#crafting-reihenfolge-path-of-exile-2) für Path of Exile 2, mit Einkaufsliste und Links zur Handelsseite
- [Bug-Berichte](#bug-berichte): `/bug` im Spiel bereitet den Forumbeitrag vor
- [Start mit Windows und automatische Updates](#einstellungen-und-updates)

## Einrichten

1. `NowExiling.exe` starten und den Accountnamen eintragen.
2. In Discord muss unter *Einstellungen → Aktivitätsprivatsphäre* das Teilen der Aktivität erlaubt sein.
3. Im Tray-Menü unter *Meine Charaktere* die eigenen Charaktere anhaken.

## Discord-Status

<img src="docs/images/discord-status.png" alt="Zwei Beispiele für den Status: Charakter, Level, Tode, Klasse und Gebiet">

*Nachgestelltes Beispiel, in Discord sieht es je nach Version etwas anders aus.*

Das Programm liest `logs\Client.txt` des laufenden Spiels. Ausgewertet werden nur Level-ups,
Todesmeldungen und Gebietswechsel. An Discord gehen ausschließlich Accountname, Charaktername, Klasse,
Level, Gebiet, Anzahl der Tode und ein selbst hinterlegter poe.ninja-Link. Gebiet und Tode lassen sich
in den Einstellungen abschalten.

Gezählt werden alle Tode, die noch im Log stehen, auch die vor der Installation. Tode vor dem ersten
Level-up eines Charakters fehlen, weil er da noch nicht bekannt ist.

Grenzen:

- Level-ups und Tode werden nur mit englischer Spielsprache erkannt.
- Direkt nach einem Charakterwechsel ist der neue Charakter erst nach einem Level-up oder Tod bekannt.
  Über *Ich spiele gerade* lässt er sich von Hand wählen.
- In den Logs stehen auch Gruppenmitglieder. Deshalb die eigenen Charaktere anhaken.

### poe.ninja-Link

Adresse des Charakters auf poe.ninja im Browser kopieren, dann im Tray-Menü unter
*poe.ninja-Link einfügen* den Charakter wählen. Discord zeigt anderen dann den Button
*Auf poe.ninja ansehen* (im eigenen Profil ist er nicht sichtbar). Außerdem steht *poe.ninja ↗* neben der
Klasse, und Zeilen und Bild sind anklickbar. Das Programm fragt poe.ninja nicht ab,
nach einem Ligawechsel muss der Link also neu eingefügt werden.

## Crafting-Reihenfolge (Path of Exile 2)

*Enthalten in Versionen nach v0.3.1.*

Im Tray-Menü *Crafting-Reihenfolge* öffnen. Das Fenster hat drei Schritte:

1. **Builds sammeln:** Path-of-Building-Codes kopieren, zum Beispiel bei Charakteren auf poe.ninja. Solange dieser Schritt offen ist,
   nimmt das Fenster kopierte Codes selbst auf (abschaltbar), sonst mit `Strg+V`. Oben lassen sich Ordner anlegen, etwa einer
   je Build-Idee. Jeder hat eigene Codes und Pläne, und beim Wechsel geht es dort weiter, wo er zuletzt stand.
2. **Item wählen:** Plätze wie im Inventar, je Platz mit der Item-Art, die die Builds dort tragen (auch zwei Großschwerter), daneben die häufigsten Präfixe und Suffixe aller Builds für das angeklickte Item. Tragen die Builds dort Verschiedenes, zeigt ein weiterer Klick auf den Platz das nächste Item. Ein Klick auf die Karte rechts öffnet den Crafting-Plan. Der Knopf darunter öffnet die offizielle Handelsseite mit einer passenden Suche: Es genügen 80 % der Werte, und Leben und Elementarwiderstände zählen als Summe. Der gleiche Knopf im Crafting-Plan sucht genau die gewählten Stufen.
3. **Crafting:** Die häufigsten Stats sind als Ziel eingetragen (je bis zu 3, auf Juwelen 2) und lassen sich ändern. Rechts stehen die
   Schritte mit Orbs, Greater oder Perfekter Essenz, Fracturing Orb, Omen, Katalysatoren und Knochen. Ein Klick auf einen Schritt zeigt,
   was bei einem Fehlversuch hilft.

<img src="docs/images/crafting-item-wahl.png" alt="Schritt 2: Ausrüstungsplätze wie im Inventar, rechts die häufigsten Stats der gewählten Rüstung">

<img src="docs/images/crafting-plan.png" alt="Schritt 3: links die gewünschten Stats, rechts der Stand des eigenen Items und die Schritte">

<img src="docs/images/crafting-einkaufsliste.png" alt="Einkaufsliste mit Preisen in Exalted Orbs" width="640">

*Beispiel mit erfundenen Builds.*

<details>
<summary><b>Alles Weitere zum Crafting</b>: eigene Items, Unikate, Preise, Grenzen und Quellen</summary>

Ohne Builds geht es auch: Item im Spiel mit `Strg+C` kopieren und im Fenster `Strg+V` drücken. Eine Suchliste von poe.ninja kann
das Programm nicht selbst laden, weil die Seite das anderen Programmen [nicht erlaubt](https://poe.ninja/docs/api). Stats, die
es nur auf Knochen gibt, zählen nicht mit. Unikate, die mindestens jeder fünfte Build trägt, erscheinen bei der Item-Wahl mit Namen
und Bild, aber ohne Plan. Die Bilder gehören Grinding Gear Games. Das Programm lädt sie bei Bedarf von [RePoE](https://repoe-fork.github.io/poe2/)
und behält sie in `%APPDATA%\now-exiling\uniques`.

Solange das Fenster offen ist, liest es jedes in Path of Exile 2 mit `Strg+C` kopierte Item: Es zeigt, welche Stats passen,
welche nur einen Platz belegen und welche weg müssen, und rechnet ab diesem Stand weiter. `Strg+Alt+C` ist genauer, weil dann
die Stufen dabeistehen. Der Text wird nur auf dem eigenen Rechner ausgewertet. Items mit anderer Basis ändern einen begonnenen Plan nicht.

Der Plan rechnet mit geblockten Stats: Ist eine Seite voll, spart er das Omen für die andere, und Fehltreffer auf freien
Plätzen gelten als Platzhalter. Pläne lassen sich mit Namen speichern (`%APPDATA%\now-exiling\crafting-plans.json`).

Die Einkaufsliste gilt für einen Durchlauf ohne Fehlversuch und nennt jeden Preis in Exalted und Chaos Orbs oder nur in einer Währung deiner Wahl, auch in Divine Orbs. Die Preise sind Durchschnittswerte der Währungsbörse aus den
[offenen Daten](https://www.pathofexile.com/developer/docs) von Grinding Gear Games. Dafür lädt das Programm höchstens einmal
je Stunde zwei Dateien von `web.poecdn.com`, sobald ein Plan zu sehen ist.

*Omen für Regal Orb und Alchemy* ist abgeschaltet, weil diese Omen wohl nicht mehr zu bekommen sind.

Die Reihenfolge folgt aus den Spielregeln. Chancen kennt sie nicht, denn die echten Gewichtungen stehen nicht
in den Spieldateien. Es geht nur mit englischer Spielsprache. Nicht dabei sind Flaschen, Charms, korrumpierte Essenzen und
Stats, die es nur auf Knochen gibt.

Die Symbole stammen von [game-icons.net](https://game-icons.net) (CC BY 3.0, Icons made by Lorc, Delapouite, Willdabeast,
Carl Olsen, Sbed und Lucas, einzeln in `assets/item-icons/LICENSE.txt`).

Die Stats stammen aus [RePoE](https://repoe-fork.github.io/poe2/) (Version 1.0.1), die Zuordnung der Essenzen von
[poe2db](https://poe2db.tw/us/Essence). Nach einem Patch `python3 tools/update-poe2-mods.py` ausführen und neu bauen.

</details>

## Corruption

*Enthalten in Versionen nach v0.3.1.*

Nur zum Spaß: Der Vaal Orb oben rechts in jedem Fenster (oder *Corruption* im Tray-Menü) lässt an den Rändern aller
Fenster des Programms rote Ranken wachsen, wie auf den Karten in Path of Exile 2. Texte und Knöpfe bleiben frei, noch ein Druck auf den Knopf
lässt sie wieder verschwinden. Das Programm merkt sich die Einstellung. Das Bild des Vaal Orb gehört Grinding Gear Games und wird wie die
Bilder der Unikate geladen, ohne Internet erscheint ein selbst gezeichneter Knopf wie hier:

![Crafting-Fenster und Einstellungen, von roten Ranken überwuchert](docs/images/corruption.png)

## Bug-Berichte

<img src="docs/images/bug-bericht.png" alt="Ablauf: /bug im Spiel eingeben, der Beitrag wird vorbereitet, du ergänzt ihn und sendest ihn ab">

`/bug` im Spielchat legt eine Nummer in die Zwischenablage. Das Programm öffnet dann das Bug-Forum des
laufenden Spiels, und ein Browser-Skript füllt den neuen Beitrag mit Nummer, Screenshots und
Systeminformationen aus. Abgesendet wird er von Hand. Für Path of Exile 2 öffnet sich
<https://pathofexile2.com/community/new-post>. Findet das Skript dort die Felder nicht, zeigt es den Text zum Kopieren an.

Mit einem hinterlegten ImgBB-Schlüssel werden mit F8 aufgenommene Bilder, die höchstens 5 Minuten alt sind (maximal 4), hochgeladen. Das geschieht
sofort nach `/bug`, also vor dem Absenden des Beitrags. Jeder mit dem Link kann sie sehen, auch sichtbaren Chat.
Die Links zum Löschen stehen in `%APPDATA%\now-exiling\uploads.txt`.

<details>
<summary><b>Einmalig einrichten</b></summary>

1. [Tampermonkey](https://www.tampermonkey.net) installieren, in Chrome und Edge in den Details der
   Erweiterung *Nutzerskripts zulassen* einschalten.
2. Dort ein neues Skript anlegen, den Inhalt von `browser/poe-bug-post.user.js` einfügen und speichern.
3. Für Screenshots einen kostenlosen Schlüssel von <https://api.imgbb.com> in den Einstellungen eintragen.

</details>

## Einstellungen und Updates

<img src="docs/images/einstellungen.png" alt="Einstellungen: Accountname, Gebiet, Tode, Start mit Windows, Updates, Bug-Berichte" width="340">

*Mit Windows starten* in den Einstellungen einschalten. Ist *Automatisch aktualisieren* an, sucht das
Programm beim Start und alle 6 Stunden auf GitHub nach einem neuen Release, prüft die Prüfsumme und
startet neu, sobald kein Spiel läuft.

Wird Discord geschlossen, beendet sich das Programm nach etwa 30 Sekunden selbst. Wurde es vor Discord
gestartet, wartet es, bis Discord läuft. Abschalten lässt sich das in den Einstellungen.

Einstellungen liegen in `%APPDATA%\now-exiling\settings.json`.

## Bauen

Benötigt das .NET 10 SDK.

```
dotnet test
dotnet publish src/NowExiling -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

Die Application ID ist fest eingebaut (`Settings.cs`). Die Bilder `assets/poe1.png` und `assets/poe2.png`
sind im Discord Developer Portal unter den Namen `poe1` und `poe2` hochzuladen. Automatische Updates funktionieren nur,
solange das Repository öffentlich ist.

Ein Release entsteht, wenn ein Tag wie `v0.3.0` gepusht wird; die Versionsnummer kommt aus dem Tag.

Die Schrift Cinzel steht unter der SIL Open Font License (`assets/Cinzel-LICENSE.txt`).

Dieses Projekt steht in keiner Verbindung zu Grinding Gear Games oder Discord.
