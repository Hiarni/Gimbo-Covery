<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="README.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="112" alt="Gimbo Covery">

# Gimbo Covery

**Brings back deleted files: from hard disks, USB sticks, memory cards and Android phones.**

[Download](../../releases/latest) · [Quick start](#quick-start) · [Features](#features) · [What works, what doesn't](#what-works-what-doesnt) · [Changelog](CHANGELOG.en.md)

<sub>Windows 10/11 (64-bit) · setup or portable ZIP · needs administrator rights · English and German</sub>

</div>

![Found files](docs/screenshots/en/funde.png)

## Quick start

1. **Stop writing to the drive**, and don't install Gimbo Covery on it either.
2. Download the [setup or ZIP](../../releases/latest) and run it.
3. **Drives**: pick the drive, **Quick scan**, then a **Deep scan** if needed.
4. **Found**: mark files and **Recover …** onto a *different* drive.

> SmartScreen warning: *More info* → *Run anyway*. Admin rights are needed because Gimbo Covery reads drives directly.

## Features

| Area | What it does |
|---|---|
| **Quick scan** | Deleted files with names and folders on NTFS, FAT12/16/32 and exFAT, plus recycle bin and older versions from shadow copies |
| **Deep scan** | For formatted or damaged drives: almost 50 file types (photos, RAW, videos, music, documents, archives), without original names |
| **Found** | Filter, search, preview and condition (Good, Partly overwritten, Overwritten) |
| **Phone** | Android via USB or Wi-Fi: recycle bin, thumbnails of deleted photos, WhatsApp and Telegram media |
| **Image** | Copy a dying drive into a file once and scan that instead; open existing images (`.img`, `.dd`, `.raw`, `.vhd`) |
| **Updates** | Signed and verified, automatic if you like; changelog built in |

## What works, what doesn't

- **USB sticks, memory cards, hard disks:** best chances, as long as nothing was written over it.
- **Internal SSDs:** TRIM wipes deleted data shortly after. Recycle bin and shadow copies remain.
- **Android:** Without root only what is still visible. Better scan a memory card on the PC under *Drives*.
- **Overwritten** data is gone; the condition in the list shows this beforehand.

## You can rely on this

- Reads drives only and never recovers onto the scanned drive.
- Overwrites nothing and leaves no half files.
- Bad sectors are skipped instead of stopping the scan.
- No account, no telemetry. Connects only to GitHub (updates) and, on request, to Google (adb download).

## Screenshots

<table>
<tr>
<td width="50%"><img src="docs/screenshots/en/laufwerke.png" alt="Drives"><br><sub><b>Pick a drive</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/funde-laeuft.png" alt="Scan running"><br><sub><b>Scan running</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/en/handy.png" alt="Phone"><br><sub><b>Phone</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/abbild.png" alt="Image"><br><sub><b>Image</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/einstellungen.png" alt="Settings"><br><sub><b>Settings</b></sub></td>
<td><img src="docs/screenshots/en/laufwerke-hell.png" alt="Light theme"><br><sub><b>Light theme</b></sub></td>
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
