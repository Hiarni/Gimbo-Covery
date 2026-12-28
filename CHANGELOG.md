<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <b>Deutsch</b> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <a href="CHANGELOG.en.md">English</a>

<img src="docs/icon.png" width="72" alt="Gimbo Covery">

# Änderungen

[Download](../../releases/latest) · [README](README.md)

</div>

## 1.4.0

- Zusätzliches Design „Warm“ in Leinen und Braun, neben Hell und Dunkel

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Covery@main/docs/badges/fix-de-2.svg" alt="2 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Schnellsuche-F59E0B?style=flat-square" alt="Schnellsuche"></picture> | Bei OneDrive-Dateien erscheint „nur teilweise auf dem Laufwerk“ nur noch, wenn wirklich ein Teil fehlt, und dann auch bei stark zersplitterten Dateien |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-D946EF?style=flat-square" alt="Oberfläche"></picture> | Schalter nehmen beim Wechsel des Designs sofort die richtige Farbe an |

</details>

## 1.3.0

- Neue Oberfläche im Stil von Gimbo Bench, hell und dunkel, mit eigener Übersichtsseite
- Seitenleiste nach Wahl nur mit Symbolen oder mit Beschriftung
- Infobereich: Karte mit dem Stand der Suche und Menü; auf Wunsch läuft die Suche dort weiter, wenn das Fenster zu ist
- Benachrichtigung und Ton, wenn Suche, Retten oder Abbild fertig ist

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Covery@main/docs/badges/fix-de-22.svg" alt="22 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Retten-EF4444?style=flat-square" alt="Retten"></picture> | Schutz vor dem Schreiben auf das durchsuchte Laufwerk gilt auch hinter Verknüpfungen, SUBST-Laufwerken und Freigaben |
| <picture><img src="https://img.shields.io/badge/Retten-EF4444?style=flat-square" alt="Retten"></picture> | Eingehängte Abbilder als Ziel nur nach Rückfrage |
| <picture><img src="https://img.shields.io/badge/Retten-EF4444?style=flat-square" alt="Retten"></picture> | Unlesbare Stellen in geretteten Dateien werden gemeldet |
| <picture><img src="https://img.shields.io/badge/Retten-EF4444?style=flat-square" alt="Retten"></picture> | Dateien mit der Endung .part werden nicht mehr überschrieben, lange Namen behalten ihre Endung |
| <picture><img src="https://img.shields.io/badge/Funde-EC4899?style=flat-square" alt="Funde"></picture> | Ungerettete Funde verschwinden nach langer Suche oder mit Markierungen nur noch nach Rückfrage |
| <picture><img src="https://img.shields.io/badge/Tiefensuche-8B5CF6?style=flat-square" alt="Tiefensuche"></picture> | PDFs werden nicht mehr mitten in der Datei abgeschnitten |
| <picture><img src="https://img.shields.io/badge/Tiefensuche-8B5CF6?style=flat-square" alt="Tiefensuche"></picture> | Dateien ohne auffindbares Ende werden nicht mehr so groß wie der Rest des Laufwerks |
| <picture><img src="https://img.shields.io/badge/Tiefensuche-8B5CF6?style=flat-square" alt="Tiefensuche"></picture> | Dateien hinter teils überschriebenen Videos und WAVs werden nicht mehr übersprungen |
| <picture><img src="https://img.shields.io/badge/Tiefensuche-8B5CF6?style=flat-square" alt="Tiefensuche"></picture> | Fotos hinter überschriebenen Archiven, RAW-Bildern und Datenbanken werden gefunden |
| <picture><img src="https://img.shields.io/badge/Tiefensuche-8B5CF6?style=flat-square" alt="Tiefensuche"></picture> | Aneinandergrenzende Videos bleiben getrennt, mehrseitige TIFFs sind vollständig, beschädigte Archive halten die Suche nicht mehr auf |
| <picture><img src="https://img.shields.io/badge/Tiefensuche-8B5CF6?style=flat-square" alt="Tiefensuche"></picture> | Fotos werden viel schneller geprüft, Abbrechen wirkt sofort |
| <picture><img src="https://img.shields.io/badge/Schnellsuche-F59E0B?style=flat-square" alt="Schnellsuche"></picture> | Stark zersplitterte Dateien auf NTFS und gelöschte Dateien auf großen FAT32-Sticks werden richtig gefunden |
| <picture><img src="https://img.shields.io/badge/Schnellsuche-F59E0B?style=flat-square" alt="Schnellsuche"></picture> | Nur online gespeicherte, teilweise geladene und verschlüsselte Dateien gelten nicht mehr als gut |
| <picture><img src="https://img.shields.io/badge/Schnellsuche-F59E0B?style=flat-square" alt="Schnellsuche"></picture> | Schattenkopien und ein teils gesperrter Papierkorb brechen die Suche nicht mehr ab |
| <picture><img src="https://img.shields.io/badge/Laufwerke-3B82F6?style=flat-square" alt="Laufwerke"></picture> | Geöffnete Abbilder bleiben beim Aktualisieren in der Liste |
| <picture><img src="https://img.shields.io/badge/Laufwerke-3B82F6?style=flat-square" alt="Laufwerke"></picture> | Abbrechen wirkt auch auf defekten Bereichen sofort |
| <picture><img src="https://img.shields.io/badge/Abbild-14B8A6?style=flat-square" alt="Abbild"></picture> | Platz am Ziel wird auch bei ganzen Datenträgern geprüft, Netzordner gehen als Ziel |
| <picture><img src="https://img.shields.io/badge/Handy-10B981?style=flat-square" alt="Handy"></picture> | Eine abgerissene Verbindung wird gemeldet statt „0 Dateien“; adb endet mit dem Programm |
| <picture><img src="https://img.shields.io/badge/Handy-10B981?style=flat-square" alt="Handy"></picture> | adb wird nur mit gültiger Google-Signatur übernommen |
| <picture><img src="https://img.shields.io/badge/Oberfl%C3%A4che-D946EF?style=flat-square" alt="Oberfläche"></picture> | Vorschau beschädigter Fotos, „Alle markieren“ und F5 verhalten sich richtig |
| <picture><img src="https://img.shields.io/badge/Updates-0EA5E9?style=flat-square" alt="Updates"></picture> | Ein abgerissener Download blockiert das Programm nicht mehr |
| <picture><img src="https://img.shields.io/badge/Setup-64748B?style=flat-square" alt="Setup"></picture> | „Starten“ am Ende des Setups klappt, die Deinstallation räumt ganz auf |

</details>

## 1.2.2

- Sicherer mit Adminrechten: Programmteile und adb kommen nur noch aus Programme\Gimbo Covery (adb einmal neu laden)

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Covery@main/docs/badges/fix-de-2.svg" alt="2 Fehlerbehebungen – Liste anzeigen"></picture></summary>

<br>

| Bereich | Was jetzt besser ist |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Laufwerke-3B82F6?style=flat-square" alt="Laufwerke"></picture> | Ein abgezogenes Laufwerk bricht Suche, Abbild und Retten ab, statt mit Nullen als unlesbar weiterzulaufen |
| <picture><img src="https://img.shields.io/badge/Abbild-14B8A6?style=flat-square" alt="Abbild"></picture> | Ein abgebrochenes Abbild liegt als .part da und sieht nicht mehr fertig aus |

</details>

## 1.2.1

- Symbol ohne das kleine G

## 1.2.0

- Changelog im Programm (Einstellungen → Allgemein)
- Beim Update steht, was neu ist

## 1.1.0

- Updates sind signiert: installiert wird nur ein Update mit gültiger Gimbo-Signatur

## 1.0.0

- Erste Version
- Schnellsuche mit Namen auf NTFS, FAT und exFAT, dazu Papierkorb und Schattenkopien
- Tiefensuche für fast 50 Dateitypen
- Android über USB oder WLAN
- Laufwerk als Abbild sichern und durchsuchen
- Retten auf ein anderes Laufwerk, ohne etwas zu überschreiben
