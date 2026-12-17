<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <b>Deutsch</b> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <a href="README.en.md">English</a>

<img src="docs/icon.png" width="112" alt="Gimbo Covery">

# Gimbo Covery

**Holt gelöschte Dateien zurück: von Festplatten, USB-Sticks, Speicherkarten und Android-Handys.**

NTFS, FAT32 und exFAT mit Namen · Tiefensuche für fast 50 Dateitypen · Papierkorb, Schattenkopien und Laufwerksabbild

[Download](../../releases/latest) · [Schnellstart](#schnellstart) · [Funktionen](#funktionen) · [Was geht, was nicht](#was-geht-was-nicht) · [Änderungen](CHANGELOG.md)

<sub>Windows 10/11 (64 Bit) · Setup oder portable ZIP · braucht Administratorrechte · Deutsch und Englisch</sub>

</div>

![Funde](docs/screenshots/funde.png)

## Schnellstart

1. **Sofort aufhören, auf das Laufwerk zu schreiben.** Jede neue Datei kann die gelöschten überschreiben. Gimbo Covery also nicht auf dem betroffenen Laufwerk installieren.
2. **Setup** (empfohlen): `Gimbo-Covery-Setup-….exe` aus [Releases](../../releases/latest) ausführen. **Portabel**: die ZIP entpacken (am besten auf ein anderes Laufwerk) und `Gimbo Covery.exe` starten.
3. Unter **Laufwerke** das Laufwerk wählen und **Schnellsuche** starten. Findet sie nicht alles, danach die **Tiefensuche**.
4. Unter **Funde** markieren und **Retten …**: immer auf ein *anderes* Laufwerk.

> Zeigt Windows eine SmartScreen-Warnung: *Weitere Informationen* → *Trotzdem ausführen*. Die Abfrage nach Administratorrechten ist nötig, weil Gimbo Covery Laufwerke direkt liest.
> Die Prüfsummen (SHA-256) beider Dateien stehen in den Release-Notizen. Seit 1.1.0 sind sie zusätzlich mit dem Gimbo-Schlüssel signiert; Gimbo Covery installiert nur Updates mit gültiger Signatur.

## Funktionen

| Bereich | Was es tut |
|---|---|
| **Laufwerke** | Alle Datenträger mit ihren Partitionen (MBR und GPT), auch Partitionen ohne Buchstaben. SSDs mit TRIM sind markiert, weil dort Gelöschtes meist schon geleert ist |
| **Schnellsuche** | Liest die Verzeichnisse direkt: auf NTFS die MFT, auf FAT12/16/32 und exFAT die gelöschten Einträge. Gefundene Dateien behalten Namen, Ordner und Datum. Dazu der Windows-Papierkorb (mit Originalpfad) und ältere Fassungen aus Schattenkopien (Wiederherstellungspunkte) |
| **Tiefensuche** | Für formatierte oder beschädigte Laufwerke: durchsucht freie Bereiche Sektor für Sektor nach Dateianfängen und bestimmt die Länge aus der Dateistruktur. Fotos (JPG, PNG, HEIC, AVIF, WebP, GIF, BMP, TIFF, PSD), RAW (CR2, CR3, NEF, ARW, DNG, ORF), Videos (MP4, MOV, 3GP, M4V, AVI, MKV, WebM, MTS, WMV), Musik (MP3, M4A, FLAC, WAV, OGG, Opus, WMA, MIDI), Dokumente (PDF, Word, Excel, PowerPoint, OpenDocument, EPUB, Outlook-MSG) und Archive (ZIP, 7z, RAR). Namen gibt es hier nicht, die Dateien heißen `Foto_000001.jpg` usw. |
| **Funde** | Filter nach Art (Fotos, Videos, Musik, Dokumente, Archive), Suche nach Name und Ordner, „Nur gute Chancen“. Der Zustand zeigt, ob die Daten noch heil sind (Gut, Teils überschrieben, Überschrieben). Vorschau für Bilder und Text |
| **Retten** | Kopiert die markierten Funde in einen Zielordner, sortiert nach Herkunft (Gelöscht, Papierkorb, Schattenkopie, Tiefensuche nach Art, Handy) mit den alten Unterordnern. Weigert sich, auf das durchsuchte Laufwerk zu retten, und überschreibt nie etwas |
| **Handy** | Android über USB-Kabel oder WLAN-Debugging (ab Android 11). Findet den Android-Papierkorb (`.trashed`-Dateien, 30 Tage), Papierkörbe der Hersteller, Vorschaubilder gelöschter Fotos und Medien von WhatsApp und Telegram, im Handy und auf der Speicherkarte. Die nötigen Android-Werkzeuge (adb, etwa 7 MB) lädt Gimbo auf Knopfdruck von Google |
| **Abbild** | Kopiert ein sterbendes Laufwerk Sektor für Sektor in eine Datei. Unlesbare Stellen werden übersprungen und gezählt. Danach sucht Gimbo im Abbild statt auf dem Laufwerk, das so nur einmal gelesen wird. Auch fertige Abbilder (`.img`, `.dd`, `.raw`, feste `.vhd`) lassen sich öffnen |
| **Updates** | Sucht beim Start und alle 6 Stunden auf GitHub nach einer neuen Version: nur per Knopf, mit Hinweis oder automatisch, sobald keine Suche läuft und keine Funde offen sind (die gingen beim Neustart verloren). Installiert nur nach Prüfung der SHA-256-Prüfsumme und ihrer Signatur mit dem Gimbo-Schlüssel. Zeigt, was ein Update Neues bringt, und hat den Changelog aller Versionen eingebaut, auch ohne Internet lesbar |
| **Einstellungen** | Deutsch oder Englisch, helles oder dunkles Design, beides auch wie Windows. Leere Funde ausblenden. Alle Einstellungen lassen sich in eine Datei sichern und auf einem anderen PC wiederherstellen |

## Was geht, was nicht

Ehrlich gesagt, damit niemand falsche Hoffnungen hat:

- **USB-Sticks, Speicherkarten, Festplatten (HDD), Kamerakarten:** hier klappt die Rettung am besten, solange nichts Neues darübergeschrieben wurde.
- **Interne SSDs (auch NVMe):** Windows meldet gelöschte Bereiche per TRIM an die SSD, die sie kurz danach leert. Dann hilft kein Programm mehr. Was bleibt: Papierkorb und Schattenkopien.
- **Android-Handys:** Der interne Speicher ist verschlüsselt und wird nach dem Löschen ebenfalls geleert. Ohne Root kommt weder eine App noch ein PC-Programm an gelöschte Bereiche. Gimbo Covery holt, was noch sichtbar liegt (Papierkorb, Vorschaubilder, Messenger-Medien). Eine **Speicherkarte** lieber herausnehmen und am PC unter *Laufwerke* durchsuchen: dort klappt auch die Tiefensuche.
- **Überschriebene Dateien** sind weg. Der Zustand in der Liste zeigt das vorher an.

## Darauf ist Verlass

- **Nur lesen:** Gimbo Covery öffnet Laufwerke ausschließlich zum Lesen und schreibt nie auf das durchsuchte Laufwerk.
- **Ziel woanders:** Retten und Abbilder auf dasselbe Laufwerk lehnt es ab.
- **Nichts wird überschrieben:** Gleichnamige Dateien bekommen „ (2)“ angehängt.
- **Keine halben Dateien:** Jede Datei entsteht erst unter `.part` und bekommt ihren Namen, wenn sie vollständig und so groß wie erwartet ist. Bricht etwas ab (Handy abgesteckt, Absturz, Strom weg), sieht nichts Halbes wie gerettet aus.
- **Defekte Sektoren** bringen die Suche nicht zum Absturz: sie werden übersprungen und gezählt.
- **Kein Konto, keine Telemetrie.**

## Screenshots

<table>
<tr>
<td width="50%"><img src="docs/screenshots/laufwerke.png" alt="Laufwerke"><br><sub><b>Laufwerk wählen</b></sub></td>
<td width="50%"><img src="docs/screenshots/funde-laeuft.png" alt="Suche läuft"><br><sub><b>Suche läuft, Funde kommen sofort</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/handy.png" alt="Handy"><br><sub><b>Android über USB oder WLAN</b></sub></td>
<td width="50%"><img src="docs/screenshots/abbild.png" alt="Abbild"><br><sub><b>Laufwerk als Abbild sichern</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/einstellungen.png" alt="Einstellungen"><br><sub><b>Einstellungen mit eingebautem Changelog</b></sub></td>
<td><img src="docs/screenshots/laufwerke-hell.png" alt="Helles Design"><br><sub><b>Helles Design</b></sub></td>
</tr>
</table>

<p align="center"><img src="docs/banner.png" width="760" alt="Gimbo Covery"></p>

## Lizenz und Rechtliches

- **Lizenz:** Gimbo Covery steht unter der [MIT-Lizenz](LICENSE). Nutzen, ändern und weitergeben ist erlaubt, solange der Copyright-Hinweis erhalten bleibt. Die Software wird ohne Gewähr bereitgestellt, auch ohne Gewähr, dass sich Dateien retten lassen.
- **Android-Werkzeuge:** adb gehört zu den Android SDK Platform-Tools von Google und wird nicht mitgeliefert, sondern erst auf Knopfdruck direkt von Google geladen (es gelten deren Bedingungen).
- **Datenschutz:** Keine Telemetrie, kein Konto. Das Programm verbindet sich nur mit GitHub (Update-Prüfung) und auf Knopfdruck mit Google (adb laden).
- **Nutzung:** Verwende Gimbo Covery nur für Laufwerke und Geräte, die dir gehören oder für die du die Erlaubnis hast.

## Bauen

```powershell
dotnet publish app/src/GimboCovery.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

Benötigt das .NET 10 SDK. Ergebnis: `publish\GimboCovery.exe` (das Release benennt sie in `Gimbo Covery.exe` um). Einstellungen liegen unter `%APPDATA%\GimboCovery`. Tests: `dotnet test app/tests/GimboCovery.Core.Tests`.

---

<div align="center"><sub>Entwickelt von <a href="https://github.com/Hiarni">Hiarni</a> · <a href="LICENSE">MIT-Lizenz</a></sub></div>
