<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <b>Deutsch</b> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <a href="README.en.md">English</a>

<img src="docs/icon.png" width="112" alt="Gimbo Shot">

# Gimbo Shot

**Bildschirm aufnehmen, bearbeiten, weitergeben.**

Bild oder Video von Bereich, Fenster und Bildschirm · mit Editor, Texterkennung und Verlauf · kostenlos, ohne Werbung und Hochladen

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

> Die Druck-Taste übernimmt Gimbo Shot, auch wenn Windows damit sonst das Snipping Tool öffnet. Hält ein anderes Programm noch Tasten fest, sagt Gimbo Shot Bescheid; unter *Einstellungen › Tasten* lässt sich alles ändern.

## Als Video

Rechtsklick auf das Symbol im Infobereich, **Video aufnehmen**, Bereich aufziehen oder Fenster anklicken: Gimbo Shot zählt herunter und nimmt auf, auf Wunsch mit dem Ton vom PC und deinem Mikrofon.

<p align="center"><img src="docs/video-beispiel.gif" width="720" alt="Aufnahme als GIF: die Maus wandert zu einem Knopf und klickt"></p>

- **Pause und Fertig** stehen in einer kleinen Leiste. Auf dem Video ist sie nicht zu sehen.
- **Kürzen:** Anfang und Ende am Filmstreifen ziehen, oder mit **I** und **O** setzen.
- **Ausschneiden:** **X** nimmt ein Stück aus der Mitte heraus, auch mehrere. Die Ränder ziehst du im Filmstreifen.
- **Zoom auf Klicks:** **Z** fährt an jede Stelle heran, an der du geklickt hast, 1,5-, 2- oder 3-fach. Einzelne Stellen lässt du mit **Entf** weg. Das geht im Fenster gleich nach der Aufnahme, nicht bei älteren oder sofort gespeicherten Videos.
- **Zeichnen:** Mit dem Stift in der Leiste malst du während der Aufnahme auf den Bildschirm, frei, als Pfeil oder als Rahmen. Es kommt mit aufs Video.
- **Klicks zeigen:** Jeder Klick bekommt einen Kreis, auf Wunsch erscheinen auch Tastenkürzel wie **Strg + S** im Bild. Getippter Text nie.
- **Verpixeln:** **V** drücken und im Bild aufziehen, was niemand lesen soll. Mit *Ab hier* und *Bis hier* gilt es nur für diese Zeit.
- **MP4 oder GIF:** beim GIF stellst du Breite und Bilder pro Sekunde selbst ein.
- **Standbild:** **B** öffnet das gezeigte Bild im Editor.
- Nach einem Absturz oder Stromausfall bietet Gimbo Shot die Aufnahme beim nächsten Start wieder an.

<p align="center"><img src="docs/video.png" width="820" alt="Fertiges Video mit verpixelter Buchungsnummer, Filmstreifen mit zwei Griffen zum Kürzen und der Wahl zwischen MP4 und GIF"></p>

<p align="center"><img src="docs/schnitt.png" width="820" alt="Videofenster mit einem ausgeschnittenen Stück im Filmstreifen und Zoom auf zwei Klickstellen"></p>

<p align="center"><img src="docs/zeichnen.png" width="560" alt="Aufnahmeleiste mit Stift, Pfeil, Rahmen und drei Farben"></p>

> FFmpeg ist eingebaut, du musst nichts nachladen. Beim ersten Video wird es entpackt und belegt etwa 230 MB. Gibt es eine neuere Fassung, fragt Gimbo Shot, prüft sie vor dem Umstellen und behält die bisherige als Rückweg. Zu finden unter *Einstellungen › Updates und Info*.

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

**Vor dem Weitergeben gewarnt:** Ist auf einem Bild eine IBAN oder Kartennummer zu lesen, fragt Gimbo Shot nach, bevor es das Bild kopiert oder an die E-Mail hängt. Ein Klick schwärzt sie. Unter *Einstellungen › Danach* lässt sich das auf E-Mails beschränken oder abschalten. Beim Speichern, Hinausziehen und Öffnen in anderen Programmen fragt es nicht.

<p align="center"><img src="docs/warnung.png" width="480" alt="Meldung „IBAN auf dem Bild“ mit den Knöpfen Schwärzen, Trotzdem kopieren und Abbrechen"></p>

> Die Erkennung kann etwas übersehen, Namen und Passwörter sucht sie nicht. Schau das Bild vor dem Teilen selbst durch.

## Zum Herzeigen

**Strg + B** im Editor legt das Bild auf einen Farbverlauf, mit runden Ecken und Schatten. Abstand und Rundung stellst du selbst ein.

<p align="center"><img src="docs/hintergrund.png" width="900" alt="Drei Aufnahmen auf Farbverläufen in Kupfer, Blau und Abendrot"></p>

## Wiederfinden

Der **Verlauf** zeigt alle Aufnahmen und durchsucht auch den Text darauf. Du bestimmst, wie viele Tage und wie viele Einträge er behält, oder schaltest ihn ab. **F** macht eine Aufnahme zum Favoriten, den das Aufräumen nie löscht; oben filterst du nach Bildern, Videos und Favoriten. Gelöschtes liegt im Papierkorb, bis deine Frist um ist.

<p align="center"><img src="docs/verlauf.png" width="820" alt="Verlauf mit der Suche nach „Regenjacke“, gefunden im Text dreier Bilder"></p>

## Anleitung zum Mitklicken

**Anleitung aufzeichnen** starten und den Ablauf einmal vormachen: Jeder Klick wird ein Bild mit Markierung und einem passenden Satz. Danach ordnen, ergänzen, Vertrauliches abdecken und als PDF speichern.

<p align="center"><img src="docs/anleitung.png" width="760" alt="Anleitung mit zwei Schritten, die Klickstellen sind rot eingekreist"></p>

> Getipptes wird nicht mitgeschrieben. Auf den Bildern kann es aber zu sehen sein, schau sie vor dem Weitergeben durch.

## Was hat sich geändert?

**Vorher/Nachher** nimmt dieselbe Stelle zweimal auf und rahmt jede Änderung ein. Wahlweise nebeneinander oder mit Schieber.

<p align="center"><img src="docs/vergleich.png" width="760" alt="Vergleich zweier Aufnahmen, die geänderte Uhrzeit und der geänderte Preis sind rot eingerahmt"></p>

## Text im Bild markieren

Das Textwerkzeug im Editor macht Schrift auf einem Bild auswählbar wie in einem Dokument: mit der Maus darüberziehen, **Strg + C**, fertig.

<p align="center"><img src="docs/text.png" width="820" alt="Editor mit drei markierten Textzeilen auf einem Bild"></p>

## Tabelle aus dem Bild

Preisliste, Abrechnung oder Fahrplan nur als Bild? **Tabelle kopieren** in der Auswahl nach der Aufnahme oder im Editor hinter den drei Punkten, dann in die Tabellenkalkulation einfügen: Zeilen und Spalten bleiben erhalten.

<p align="center"><img src="docs/tabelle.png" width="900" alt="Links eine Preisliste als Bild, rechts dieselben Werte in den Zellen einer Tabellenkalkulation"></p>

> Prüf die Werte, die Erkennung kann sich verlesen.

## Tasten

| Taste | Nimmt auf |
|---|---|
| **Druck** | Bereich, Leertaste wechselt zu Fenstern und Elementen |
| **Umschalt + Druck** | Noch einmal den letzten Bereich |
| **Alt + Druck** | Aktives Fenster |
| **Strg + Druck** | Ganzer Bildschirm |

Video, Scrollen, Elemente, Texterkennung, QR-Code, Anleitung, Vergleich und Verlauf haben anfangs keine Taste. Du vergibst sie unter *Einstellungen › Tasten*.

Beim Auswählen: Pfeiltasten rücken pixelweise, mit **Strg** um zehn, **Umschalt** hält ein Quadrat, **Bild auf/ab** wählt Teile eines Fensters, **M** schaltet die Lupe, **C** kopiert die Farbe unter der Maus, **F** nimmt den ganzen Bildschirm, **Esc** bricht ab.

<p align="center"><img src="docs/aufnahme.png" width="900" alt="Bereich auswählen mit Maßen und Lupe"></p>

**G** schaltet auf eine feste Größe um: 16:9, 4:3, 1:1 oder genaue Pixel wie 1280 × 720. Bei genauen Pixeln hängt der Rahmen an der Maus, ein Klick nimmt auf. Welche Größen zur Wahl stehen, bestimmst du unter *Einstellungen › Aufnahme*.

<p align="center"><img src="docs/groesse.png" width="900" alt="Fester Rahmen mit 1280 × 720 Pixeln, oben die Leiste mit den Größen"></p>

## Funktionen

| Bereich | Was es tut |
|---|---|
| **Aufnahme** | Mehrere Bildschirme, auch mit verschiedener Skalierung und HDR; feste Größen, Verzögerung, Mauszeiger, einzelne Elemente freistellen, runde Fensterecken durchsichtig |
| **Video** | Bereich, Fenster oder Bildschirm mit 15, 30 oder 60 Bildern pro Sekunde, Ton vom PC und Mikrofon, Pause, Zeichnen, Klicks und Kürzel im Bild, Ausschneiden, Zoom auf Klicks, Verpixeln; über die Grafikkarte, wenn sie es kann |
| **Vorlagen** | Aufnahmeart, Effekt, Ordner und Ziel auf einer eigenen Taste |
| **Verlauf** | Suche nach Titel, Datum und Text im Bild; Favoriten und Filter; Fristen und Papierkorb einstellbar oder aus |
| **Scrollend** | Lange Seiten und Chats in einem Bild: Fenster oder Teil anklicken, Gimbo Shot scrollt bis zum Ende, **Esc** hört früher auf |
| **Anheften** | Eine Aufnahme bleibt über allen Fenstern liegen; Mausrad ändert die Größe, mit **Strg** die Deckkraft, Doppelklick schließt |
| **Ziele** | Editor, Datei, Zwischenablage, Anheften, Text, Tabelle, QR-Code, Drucker, E-Mail und eigene Programme wie Paint.NET; jedes Mal fragen oder fest einstellen, auch mehrere zugleich |
| **Editor** | Rechteck, Ellipse, Linie, Pfeil, Freihand, Text, Sprechblase, Zähler, Textmarker, Lupe, Verpixeln, Weichzeichnen; Hilfslinien rasten an Kanten und Mitten ein, **Alt** setzt sie aus |
| **Hinausziehen** | Bilder aus Editor, Verlauf und der Karte im Infobereich mit der Maus in Mail, Chat oder Ordner ziehen |
| **Bild ändern** | Hintergrund mit Farbverlauf, Zuschneiden (auch einfarbigen Rand von selbst), drehen, Größe, Schatten, abgerissener Rand, Rahmen, Graustufen, umkehren |
| **Weiterarbeiten** | Als Projekt speichern, dann bleiben alle Elemente beweglich |
| **Texterkennung** | Text aus einem Bereich in die Zwischenablage, mit der Erkennung von Windows |
| **Tabelle kopieren** | Zeilen und Spalten aus dem Bild in die Zwischenablage, zum Einfügen in eine Tabellenkalkulation |
| **QR-Codes** | Inhalt in die Zwischenablage, auch von Strichcodes; Links öffnen sich nur auf Klick |
| **Speichern** | PNG, JPG, WebP, BMP, GIF, TIF; Dateiname aus Datum, Fenstertitel und Zähler, auch in Unterordner |
| **Infobereich** | Linksklick: Aufnahme und letzte Bilder, Rechtsklick: Menü, Mittelklick: sofort ein Bereich |
| **Einstellungen** | Als Datei sichern und wieder laden, auch auf einem anderen PC; fremde Programme darin nur mit deinem Ja |
| **Warnung** | Fragt nach, bevor ein Bild mit IBAN oder Kartennummer kopiert oder per E-Mail verschickt wird |

<p align="center"><img src="docs/einstellungen.png" width="900" alt="Einstellungen, Karte im Infobereich und Auswahl nach der Aufnahme"></p>

Dunkel, Hell, Warm oder wie Windows:

<p align="center"><img src="docs/designs.png" width="900" alt="Einstellungen in Hell und Warm"></p>

## Datenschutz

Alles bleibt auf deinem PC. Ins Internet geht nur die Suche nach Updates von Gimbo Shot und FFmpeg bei GitHub. Verpixeltes ist im gespeicherten Bild oder Video wirklich weg, in einer Projektdatei (`.gimboshot`) steckt dagegen das Original. Das gilt auch für Geschwärztes.

Für die Suche liest Gimbo Shot den Text auf deinen Bildern und merkt ihn sich unverschlüsselt in `verlauf.json`. Das lässt sich unter *Einstellungen › Verlauf* abschalten, der gelesene Text wird dabei gelöscht.

Tastenkürzel im Video sind anfangs aus. Eingeschaltet achtet Gimbo Shot nur während der Aufnahme auf Tasten und zeigt nur Kürzel; gespeichert wird davon nichts. Die Klickstellen für den Zoom liegen bei der Aufnahme und verschwinden mit ihr.

Einstellungen, Verlauf und Papierkorb liegen unter `%APPDATA%\Gimbo Shot`, FFmpeg und laufende Videoaufnahmen unter `%LOCALAPPDATA%\Gimbo Shot`.

## Selbst bauen

```powershell
dotnet test tests/GimboShot.Tests -c Release
dotnet publish src/GimboShot -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Braucht das .NET-10-SDK. FFmpeg packt nur der Bau auf GitHub ein; deine eigene Fassung nimmt eines aus `FFMPEG_DIR` oder dem Suchpfad. Mit `GIMBO_SHOT_LIVE=1` laufen auch die Tests am echten Bildschirm, sie bewegen kurz die Maus.

## Lizenz

[GPL-3.0](LICENSE). Videos macht [FFmpeg](https://ffmpeg.org) (GPL-3.0), Ton [NAudio](https://github.com/naudio/NAudio) (MIT), QR-Codes liest [ZXing.Net](https://github.com/micjahn/ZXing.Net) (Apache 2.0). Einzelheiten: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
