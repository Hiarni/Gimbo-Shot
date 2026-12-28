<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <b>Deutsch</b> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <a href="README.en.md">English</a>

<img src="docs/icon.png" width="112" alt="Gimbo Shot">

# Gimbo Shot

**Bildschirm aufnehmen, bearbeiten, weitergeben.**

Bereich, Fenster oder ganzer Bildschirm mit einer Taste · mit Editor und Texterkennung · kostenlos, ohne Werbung und Hochladen

![Version](https://img.shields.io/github/v/release/Hiarni/Gimbo-Shot?label=Version&color=b5693f)
![Windows](https://img.shields.io/badge/Windows-10%2F11-0078d4?logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0naHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmcnIHZpZXdCb3g9JzAgMCAyNCAyNCcgZmlsbD0nd2hpdGUnPjxwYXRoIGQ9J00zIDNoMThhMSAxIDAgMCAxIDEgMXYxMmExIDEgMCAwIDEtMSAxaC03djJoM3YySDd2LTJoM3YtMkgzYTEgMSAwIDAgMS0xLTFWNGExIDEgMCAwIDEgMS0xem0xIDJ2MTBoMTZWNXonLz48L3N2Zz4%3D&logoColor=white)
![.NET](https://img.shields.io/badge/.NET_10-WPF-512bd4?logo=dotnet&logoColor=white)
![Lizenz](https://img.shields.io/badge/Lizenz-GPL--3.0-f5a623)

[**Herunterladen**](../../releases/latest) · [**Alle Versionen**](../../releases) · [**Änderungen**](CHANGELOG.md)

<sub>Windows 10/11 (64 Bit) · Deutsch und Englisch</sub>

</div>

<p align="center"><img src="docs/editor.png" width="900" alt="Editor mit Textmarker, Zählern, Pfeil, Sprechblase und verpixelter Nummer"></p>

## Schnellstart

1. [Setup](../../releases/latest) ausführen (ohne Adminrechte) oder die portable ZIP entpacken: eine einzige EXE.
2. **Druck** drücken und einen Bereich aufziehen.
3. In der kleinen Auswahl an der Maus entscheiden, wohin das Bild geht.

> SmartScreen-Warnung: *Weitere Informationen* → *Trotzdem ausführen*. Gimbo Shot hat kein gekauftes Zertifikat; Updates sind mit dem Gimbo-Schlüssel signiert.

> Die Druck-Taste kann nur ein Programm haben. Läuft noch Greenshot, ShareX oder das Snipping Tool, sagt Gimbo Shot Bescheid; unter *Einstellungen › Tasten* lässt sich alles ändern.

## Nur den Knopf, bitte

Drück beim Auswählen **E** und klick an, was du brauchst: Knopf, Eingabefeld, Symbol oder Bild. Gimbo Shot erkennt das Element, übernimmt die Rundung seiner Ecken und macht alles darum herum durchsichtig.

<p align="center"><img src="docs/elemente.png" width="900" alt="Links vier Knöpfe ausgewählt, rechts dieselben Knöpfe freigestellt auf durchsichtigem Grund"></p>

- **Mehrere auf einmal:** mit **Strg** anklicken, **Enter** ist fertig. Sie bleiben an ihrem Platz zueinander.
- **Alle gleichartigen:** **A** nimmt zum Beispiel alle Knöpfe derselben Art im Fenster dazu.
- **Abstände messen:** Ist ein Element gewählt, siehst du beim Zeigen auf ein anderes den Abstand in Pixeln.
- **Größer oder kleiner:** **Bild auf** nimmt die Gruppe darum herum, **Bild ab** das Teil darin.
- Geht in Programmen und auf Webseiten, die Windows ihre Bedienelemente nennen; sonst gilt das Fenster oder ein Teil davon.
- Freigestellt werden Rechtecke, runde Ecken, Pillen und Kreise. Speichere als PNG, JPG kennt keine Durchsichtigkeit.

## Alles in einem Bild

Der Chat ist länger als sein Fenster? Rechtsklick auf das Symbol im Infobereich, **Scrollend aufnehmen**, Fenster anklicken und die Maus ruhen lassen: Gimbo Shot scrollt bis zum Ende und setzt alles zu einem einzigen Bild zusammen.

<p align="center"><img src="docs/scrollen.png" width="620" alt="Links ein Chatfenster, rechts derselbe Chat vollständig in einem langen Bild"></p>

- **Früher aufhören:** **Esc** beendet das Scrollen, das Bild bis dahin bleibt.
- **Nur ein Teil:** Eine Liste oder Spalte im Fenster lässt sich einzeln wählen, mit **Bild ab** oder durch Aufziehen.
- **Mit Taste:** unter *Einstellungen › Tasten* festlegen.
- Feste Kopf- und Fußzeilen erscheinen nur einmal.
- Findet Gimbo Shot keinen Anschluss mehr, etwa bei laufenden Videos, hört es auf und sagt es dir.

## Vertrauliches schwärzen

**Strg + R** im Editor sucht E-Mail-Adressen, Telefonnummern, IBANs, Kartennummern und Netzwerkadressen. Alles Gefundene ist angehakt: Nimm den Haken weg, wo etwas sichtbar bleiben soll, und wähle Schwärzen oder Verpixeln. Die Suche läuft nur auf deinem PC.

<p align="center"><img src="docs/schwaerzen.png" width="900" alt="Links die Liste der gefundenen Angaben, rechts dieselbe Bestellung mit geschwärzten Kontaktdaten"></p>

> Die Erkennung kann etwas übersehen, Namen und Passwörter sucht sie nicht. Schau das Bild vor dem Teilen selbst durch.

## Zum Herzeigen

**Strg + B** im Editor legt das Bild auf einen Farbverlauf, mit runden Ecken und Schatten. Abstand und Rundung stellst du selbst ein.

<p align="center"><img src="docs/hintergrund.png" width="900" alt="Drei Aufnahmen auf Farbverläufen in Kupfer, Blau und Abendrot"></p>

## Tasten

| Taste | Nimmt auf |
|---|---|
| **Druck** | Bereich, Leertaste wechselt zu Fenstern und Elementen |
| **Umschalt + Druck** | Noch einmal den letzten Bereich |
| **Alt + Druck** | Aktives Fenster |
| **Strg + Druck** | Ganzer Bildschirm |

Beim Auswählen: Pfeiltasten rücken pixelweise, **Umschalt** hält ein Quadrat, **Bild auf/ab** wählt Teile eines Fensters, **M** schaltet die Lupe, **C** kopiert die Farbe unter der Maus, **Esc** bricht ab.

<p align="center"><img src="docs/aufnahme.png" width="900" alt="Bereich auswählen mit Maßen und Lupe"></p>

## Funktionen

| Bereich | Was es tut |
|---|---|
| **Aufnahme** | Mehrere Bildschirme, auch mit verschiedener Skalierung; Verzögerung, Mauszeiger, einzelne Elemente freistellen, runde Fensterecken durchsichtig |
| **Scrollend** | Lange Seiten und Chats in einem Bild: Fenster oder Teil anklicken, Gimbo Shot scrollt bis zum Ende, **Esc** hört früher auf |
| **Anheften** | Eine Aufnahme bleibt über allen Fenstern liegen; Mausrad ändert die Größe, mit **Strg** die Deckkraft, Doppelklick schließt |
| **Ziele** | Editor, Datei, Zwischenablage, Drucker, E-Mail und eigene Programme wie Paint.NET; jedes Mal fragen oder fest einstellen, auch mehrere zugleich |
| **Editor** | Rechteck, Ellipse, Linie, Pfeil, Freihand, Text, Sprechblase, Zähler, Textmarker, Lupe, Verpixeln, Weichzeichnen |
| **Bild ändern** | Hintergrund mit Farbverlauf, Zuschneiden (auch einfarbigen Rand von selbst), drehen, Größe, Schatten, abgerissener Rand, Rahmen, Graustufen, umkehren |
| **Weiterarbeiten** | Als Projekt speichern, dann bleiben alle Elemente beweglich |
| **Texterkennung** | Text aus einem Bereich in die Zwischenablage, mit der Erkennung von Windows |
| **QR-Codes** | Inhalt in die Zwischenablage, auch von Strichcodes; Links öffnen sich nur auf Klick |
| **Speichern** | PNG, JPG, BMP, GIF, TIF; Dateiname aus Datum, Fenstertitel und Zähler, auch in Unterordner |
| **Infobereich** | Linksklick: Aufnahme und letzte Bilder, Rechtsklick: Menü, Mittelklick: sofort ein Bereich |

<p align="center"><img src="docs/einstellungen.png" width="900" alt="Einstellungen, Karte im Infobereich und Auswahl nach der Aufnahme"></p>

Dunkel, Hell, Warm oder wie Windows:

<p align="center"><img src="docs/designs.png" width="900" alt="Einstellungen in Hell und Warm"></p>

## Datenschutz

Alles bleibt auf deinem PC. Ins Internet geht nur die Suche nach Updates bei GitHub. Verpixeltes ist im gespeicherten Bild wirklich weg, in einer Projektdatei (`.gimboshot`) steckt dagegen das Original. Das gilt auch für Geschwärztes.

Einstellungen liegen unter `%APPDATA%\Gimbo Shot`.

## Selbst bauen

```powershell
dotnet test tests/GimboShot.Tests -c Release
dotnet publish src/GimboShot -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Braucht das .NET-10-SDK, sonst nichts. Mit `GIMBO_SHOT_LIVE=1` laufen auch die Tests am echten Bildschirm, sie bewegen kurz die Maus.

## Lizenz

[GPL-3.0](LICENSE). Der Funktionsumfang orientiert sich an [Greenshot](https://getgreenshot.org); Code daraus ist nicht enthalten. QR-Codes liest [ZXing.Net](https://github.com/micjahn/ZXing.Net) (Apache 2.0).
