<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="README.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="112" alt="Gimbo Covery">

# Gimbo Covery

**Brings back deleted files: from hard disks, USB sticks, memory cards and Android phones.**

![Version](https://img.shields.io/github/v/release/Hiarni/Gimbo-Covery?label=Version&color=5b6cff)
![Windows](https://img.shields.io/badge/Windows-10%2F11-0078d4?logo=data:image/svg%2Bxml;base64,PHN2ZyB4bWxucz0naHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmcnIHZpZXdCb3g9JzAgMCAyNCAyNCcgZmlsbD0nd2hpdGUnPjxwYXRoIGQ9J00zIDNoMThhMSAxIDAgMCAxIDEgMXYxMmExIDEgMCAwIDEtMSAxaC03djJoM3YySDd2LTJoM3YtMkgzYTEgMSAwIDAgMS0xLTFWNGExIDEgMCAwIDEgMS0xem0xIDJ2MTBoMTZWNXonLz48L3N2Zz4%3D&logoColor=white)
![.NET](https://img.shields.io/badge/.NET_10-WPF-512bd4?logo=dotnet&logoColor=white)
![License](https://img.shields.io/badge/License-MIT-f5a623)

[**Download**](../../releases/latest) · [**All versions**](../../releases) · [**Changelog**](CHANGELOG.en.md)

<sub>Windows 10/11 (64-bit) · setup or portable ZIP · needs administrator rights · English and German</sub>

</div>

![Overview](docs/screenshots/en/uebersicht.png)

## Quick start

1. **Stop writing to the drive**, and don't install Gimbo Covery on it either.
2. Download the [setup or ZIP](../../releases/latest) and run it.
3. **Drives**: pick the drive, **Quick scan**, then a **Deep scan** if needed.
4. **Found**: mark files and **Recover …** onto a *different* drive.

> SmartScreen warning: *More info* → *Run anyway*. Admin rights are needed because Gimbo Covery reads drives directly.

## Features

| Area | What it does |
|---|---|
| **Overview** | Start page: the right way for each case, connected drives and the last scan |
| **Quick scan** | Deleted files with names and folders on NTFS, FAT12/16/32 and exFAT, plus recycle bin and older versions from shadow copies |
| **Deep scan** | For formatted or damaged drives: 50 file types (photos, RAW, videos, music, documents, archives), without original names; also whole disks with lost partitions |
| **Found** | Filter, search, preview and condition (Good, Partly overwritten, Overwritten) |
| **Recover** | Marked files or all shown, sorted by origin and in their old folders where known |
| **Phone** | Android via USB or Wi-Fi (Android 11 and later): recycle bin, thumbnails of deleted photos, WhatsApp and Telegram media |
| **Image** | Copy a dying drive into a file once and scan that instead; open existing images (`.img`, `.dd`, `.raw`, fixed `.vhd`) |
| **Notification area** | Card with the scan status and menu; optionally the scan continues there when the window is closed |
| **Notifications** | Message and sound when a scan, recovery or image is done |
| **Appearance** | Light, warm (linen and brown), dark or like Windows; sidebar with icons only or with labels |
| **Updates** | Signed and verified, automatic if you like; shows what is new beforehand; changelog built in |
| **Extras** | Back up settings to a file and restore them, screenshot of the page to the clipboard |

## What works, what doesn't

- **USB sticks, memory cards, hard disks:** best chances, as long as nothing was written over it.
- **Internal SSDs:** TRIM wipes deleted data shortly after. Recycle bin and shadow copies remain.
- **Android:** Without root only what is still visible. Better scan a memory card on the PC under *Drives*.
- **Overwritten** data is gone; the condition in the list shows this beforehand.

## You can rely on this

- Reads drives only and never recovers onto the scanned drive.
- Overwrites nothing when recovering and leaves no half files.
- Bad sectors are skipped instead of stopping the scan.
- Program parts and adb are kept protected under *Program Files*; adb only with a valid Google signature.
- No account, no telemetry. Connects only to GitHub (updates) and, on request, to Google (adb download).

## Screenshots

<table>
<tr>
<td width="50%"><img src="docs/screenshots/en/laufwerke.png" alt="Choose a drive"><br><sub><b>Choose a drive</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/funde.png" alt="Found files"><br><sub><b>Found files</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/en/funde-laeuft.png" alt="Scan running"><br><sub><b>Scan running</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/handy.png" alt="Phone"><br><sub><b>Phone</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/en/abbild.png" alt="Image"><br><sub><b>Image</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/einstellungen.png" alt="Settings"><br><sub><b>Settings</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/en/uebersicht-hell.png" alt="Light theme"><br><sub><b>Light theme</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/uebersicht-warm.png" alt="Warm theme, narrow sidebar"><br><sub><b>Warm theme, narrow sidebar</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/en/infobereich.png" width="50%" align="top" alt="Notification area"><img src="docs/screenshots/en/menue.png" width="38%" align="top" alt="Notification area menu"><br><sub><b>Notification area: card and menu</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/hinweis.png" alt="Notification"><br><sub><b>Notification</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/en/updates.png" alt="Updates and changelog"><br><sub><b>Updates and changelog</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/rueckfrage.png" alt="Asks before anything is lost"><br><sub><b>Asks before anything is lost</b></sub></td>
</tr>
</table>

<p align="center"><img src="docs/banner.png" width="760" alt="Gimbo Covery"></p>

## License

[MIT](LICENSE), without warranty, including none that files can be recovered. adb is not bundled but downloaded from Google on request (their terms apply). Only use on your own drives and devices or with permission.

## Building

```powershell
dotnet publish app/src/GimboCovery.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

.NET 10 SDK. Tests: `dotnet test app/tests/GimboCovery.Core.Tests`.

---

<div align="center"><sub>Made by <a href="https://github.com/Hiarni">Hiarni</a> · <a href="LICENSE">MIT License</a></sub></div>
