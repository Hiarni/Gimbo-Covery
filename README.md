<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <b>Deutsch</b> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <a href="README.en.md">English</a>

<img src="docs/icon.png" width="112" alt="Gimbo Covery">

# Gimbo Covery

**Holt gelöschte Dateien zurück: von Festplatten, USB-Sticks, Speicherkarten und Android-Handys.**

![Version](https://img.shields.io/github/v/release/Hiarni/Gimbo-Covery?label=Version&color=5b6cff)
![Windows](https://img.shields.io/badge/Windows-10%2F11-0078d4?logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0naHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmcnIHZpZXdCb3g9JzAgMCAyNCAyNCcgZmlsbD0nd2hpdGUnPjxwYXRoIGQ9J00zIDNoMThhMSAxIDAgMCAxIDEgMXYxMmExIDEgMCAwIDEtMSAxaC03djJoM3YySDd2LTJoM3YtMkgzYTEgMSAwIDAgMS0xLTFWNGExIDEgMCAwIDEgMS0xem0xIDJ2MTBoMTZWNXonLz48L3N2Zz4%3D&logoColor=white)
![.NET](https://img.shields.io/badge/.NET_10-WPF-512bd4?logo=dotnet&logoColor=white)
![Lizenz](https://img.shields.io/badge/Lizenz-MIT-f5a623)

[**Herunterladen**](../../releases/latest) · [**Alle Versionen**](../../releases) · [**Änderungen**](CHANGELOG.md)

<sub>Windows 10/11 (64 Bit) · Setup oder portable ZIP · braucht Administratorrechte · Deutsch und Englisch</sub>

</div>

![Übersicht](docs/screenshots/uebersicht.png)

## Schnellstart

1. **Nichts mehr auf das Laufwerk schreiben**, auch Gimbo Covery nicht dort installieren.
2. [Setup oder ZIP](../../releases/latest) laden und starten.
3. **Laufwerke**: Laufwerk wählen, **Schnellsuche**, bei Bedarf danach **Tiefensuche**.
4. **Funde**: markieren und **Retten …** auf ein *anderes* Laufwerk.

> SmartScreen-Warnung: *Weitere Informationen* → *Trotzdem ausführen*. Adminrechte sind nötig, weil Gimbo Covery Laufwerke direkt liest.

## Funktionen

| Bereich | Was es tut |
|---|---|
| **Übersicht** | Startseite: je nach Fall der passende Weg, angeschlossene Laufwerke und die letzte Suche |
| **Schnellsuche** | Gelöschte Dateien mit Namen und Ordnern auf NTFS, FAT12/16/32 und exFAT, dazu Papierkorb und ältere Fassungen aus Schattenkopien |
| **Tiefensuche** | Für formatierte oder beschädigte Laufwerke: 50 Dateitypen (Fotos, RAW, Videos, Musik, Dokumente, Archive), ohne Originalnamen; auch ganze Datenträger mit verlorenen Partitionen |
| **Funde** | Filter, Suche, Vorschau und Zustand (Gut, Teils überschrieben, Überschrieben) |
| **Retten** | Markierte oder alle angezeigten Funde, nach Herkunft und in den alten Ordnern, soweit bekannt |
| **Handy** | Android über USB oder WLAN (ab Android 11): Papierkorb, Vorschaubilder gelöschter Fotos, Medien von WhatsApp und Telegram |
| **Abbild** | Sterbendes Laufwerk einmal in eine Datei kopieren und dann dort suchen; fertige Abbilder (`.img`, `.dd`, `.raw`, feste `.vhd`) öffnen |
| **Infobereich** | Karte mit dem Stand der Suche und Menü; auf Wunsch läuft die Suche dort weiter, wenn das Fenster zu ist |
| **Benachrichtigungen** | Bescheid und Ton, wenn Suche, Retten oder Abbild fertig ist |
| **Aussehen** | Hell, warm (Leinen und Braun), dunkel oder wie Windows; Seitenleiste nur mit Symbolen oder mit Beschriftung |
| **Updates** | Signiert und geprüft, auf Wunsch automatisch; zeigt vorher, was neu ist; Changelog eingebaut |
| **Extras** | Einstellungen in eine Datei sichern und wiederherstellen, Bildschirmfoto der Seite in die Zwischenablage |

## Was geht, was nicht

- **USB-Sticks, Speicherkarten, Festplatten:** beste Chancen, solange nichts darübergeschrieben wurde.
- **Interne SSDs:** TRIM leert Gelöschtes kurz danach. Es bleiben Papierkorb und Schattenkopien.
- **Android:** Ohne Root nur, was noch sichtbar liegt. Eine Speicherkarte besser am PC unter *Laufwerke* durchsuchen.
- **Überschriebenes** ist weg; der Zustand in der Liste zeigt das vorher.

## Darauf ist Verlass

- Liest Laufwerke nur und rettet nie auf das durchsuchte Laufwerk.
- Überschreibt beim Retten nichts und hinterlässt keine halben Dateien.
- Defekte Sektoren werden übersprungen statt die Suche abzubrechen.
- Programmteile und adb liegen geschützt unter *Programme*; adb nur mit gültiger Google-Signatur.
- Kein Konto, keine Telemetrie. Verbindet sich nur mit GitHub (Updates) und auf Knopfdruck mit Google (adb laden).

## Screenshots

<table>
<tr>
<td width="50%"><img src="docs/screenshots/laufwerke.png" alt="Laufwerk wählen"><br><sub><b>Laufwerk wählen</b></sub></td>
<td width="50%"><img src="docs/screenshots/funde.png" alt="Funde"><br><sub><b>Funde</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/funde-laeuft.png" alt="Suche läuft"><br><sub><b>Suche läuft</b></sub></td>
<td width="50%"><img src="docs/screenshots/handy.png" alt="Handy"><br><sub><b>Handy</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/abbild.png" alt="Abbild"><br><sub><b>Abbild</b></sub></td>
<td width="50%"><img src="docs/screenshots/einstellungen.png" alt="Einstellungen"><br><sub><b>Einstellungen</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/uebersicht-hell.png" alt="Helles Design"><br><sub><b>Helles Design</b></sub></td>
<td width="50%"><img src="docs/screenshots/uebersicht-warm.png" alt="Warmes Design, schmale Seitenleiste"><br><sub><b>Warmes Design, schmale Seitenleiste</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/infobereich.png" width="50%" align="top" alt="Infobereich"><img src="docs/screenshots/menue.png" width="38%" align="top" alt="Menü im Infobereich"><br><sub><b>Infobereich: Karte und Menü</b></sub></td>
<td width="50%"><img src="docs/screenshots/hinweis.png" alt="Benachrichtigung"><br><sub><b>Benachrichtigung</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/updates.png" alt="Updates und Changelog"><br><sub><b>Updates und Changelog</b></sub></td>
<td width="50%"><img src="docs/screenshots/rueckfrage.png" alt="Rückfrage, bevor etwas verloren geht"><br><sub><b>Rückfrage, bevor etwas verloren geht</b></sub></td>
</tr>
</table>

<p align="center"><img src="docs/banner.png" width="760" alt="Gimbo Covery"></p>

## Lizenz

[MIT](LICENSE), ohne Gewähr, auch nicht dafür, dass sich Dateien retten lassen. adb wird nicht mitgeliefert, sondern auf Knopfdruck von Google geladen (deren Bedingungen gelten). Nur für eigene Laufwerke und Geräte oder mit Erlaubnis verwenden.

## Bauen

```powershell
dotnet publish app/src/GimboCovery.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

.NET 10 SDK. Tests: `dotnet test app/tests/GimboCovery.Core.Tests`.

---

<div align="center"><sub>Entwickelt von <a href="https://github.com/Hiarni">Hiarni</a> · <a href="LICENSE">MIT-Lizenz</a></sub></div>
