<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="README.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="112" alt="Gimbo Covery">

# Gimbo Covery

**Brings back deleted files: from hard disks, USB sticks, memory cards and Android phones.**

NTFS, FAT32 and exFAT with names · deep scan for almost 50 file types · recycle bin, shadow copies and drive image

[Download](../../releases/latest) · [Quick start](#quick-start) · [Features](#features) · [What works, what doesn't](#what-works-what-doesnt) · [Changelog](CHANGELOG.en.md)

<sub>Windows 10/11 (64-bit) · setup or portable ZIP · needs administrator rights · English and German</sub>

</div>

![Found files](docs/screenshots/en/funde.png)

## Quick start

1. **Stop writing to the drive right away.** Every new file can overwrite the deleted ones. So don't install Gimbo Covery on the affected drive.
2. **Setup** (recommended): run `Gimbo-Covery-Setup-….exe` from [Releases](../../releases/latest). **Portable**: unzip (preferably onto another drive) and run `Gimbo Covery.exe`.
3. Under **Drives** pick the drive and start a **Quick scan**. If it doesn't find everything, run a **Deep scan** afterwards.
4. Under **Found** mark files and click **Recover …**: always onto a *different* drive.

> If Windows shows a SmartScreen warning: *More info* → *Run anyway*. The administrator prompt is needed because Gimbo Covery reads drives directly.
> The SHA-256 checksums of both files are listed in the release notes. Since 1.1.0 they are also signed with the Gimbo key; Gimbo Covery installs only updates with a valid signature.

## Features

| Area | What it does |
|---|---|
| **Drives** | All disks with their partitions (MBR and GPT), including partitions without a letter. SSDs with TRIM are marked, because deleted data there is usually wiped already |
| **Quick scan** | Reads the directories directly: the MFT on NTFS, the deleted entries on FAT12/16/32 and exFAT. Found files keep their name, folder and date. Plus the Windows recycle bin (with original path) and older versions from shadow copies (restore points) |
| **Deep scan** | For formatted or damaged drives: scans free areas sector by sector for file starts and takes the length from the file structure. Photos (JPG, PNG, HEIC, AVIF, WebP, GIF, BMP, TIFF, PSD), RAW (CR2, CR3, NEF, ARW, DNG, ORF), videos (MP4, MOV, 3GP, M4V, AVI, MKV, WebM, MTS, WMV), music (MP3, M4A, FLAC, WAV, OGG, Opus, WMA, MIDI), documents (PDF, Word, Excel, PowerPoint, OpenDocument, EPUB, Outlook MSG) and archives (ZIP, 7z, RAR). There are no names here, files are called `Photo_000001.jpg` and so on |
| **Found** | Filter by kind (photos, videos, music, documents, archives), search by name and folder, “Good chances only”. The condition shows whether the data is still intact (Good, Partly overwritten, Overwritten). Preview for pictures and text |
| **Recover** | Copies the marked files into a target folder, sorted by origin (deleted, recycle bin, shadow copy, deep scan by kind, phone) with their old subfolders. Refuses to recover onto the scanned drive and never overwrites anything |
| **Phone** | Android via USB cable or wireless debugging (Android 11 and later). Finds the Android recycle bin (`.trashed` files, 30 days), vendor recycle bins, thumbnails of deleted photos and WhatsApp and Telegram media, on the phone and on the memory card. Gimbo downloads the required Android tools (adb, about 7 MB) from Google at the push of a button |
| **Image** | Copies a dying drive sector by sector into a file. Unreadable spots are skipped and counted. Gimbo then scans the image instead of the drive, which is read only once that way. Existing images (`.img`, `.dd`, `.raw`, fixed `.vhd`) can be opened too |
| **Updates** | Checks GitHub for a new version at start and every 6 hours: only on request, with a notice, or automatically when no scan is running and no finds are open (they would be lost on restart). Installs only after verifying the SHA-256 checksum and its signature with the Gimbo key. Shows what an update brings, and has the changelog of every version built in, readable offline |
| **Settings** | German or English, light or dark theme, both also like Windows. Hide empty finds. All settings can be backed up to a file and restored on another PC |

## What works, what doesn't

To be honest, so nobody gets false hopes:

- **USB sticks, memory cards, hard disks (HDD), camera cards:** recovery works best here, as long as nothing new was written over it.
- **Internal SSDs (NVMe too):** Windows reports deleted areas to the SSD via TRIM, which wipes them shortly after. Then no program can help. What remains: recycle bin and shadow copies.
- **Android phones:** Internal storage is encrypted and is wiped after deleting as well. Without root, neither an app nor a PC program can reach deleted areas. Gimbo Covery gets what is still visible (recycle bin, thumbnails, messenger media). Better take a **memory card** out and scan it on the PC under *Drives*: the deep scan works there too.
- **Overwritten files** are gone. The condition in the list shows this beforehand.

## You can rely on this

- **Read only:** Gimbo Covery opens drives for reading only and never writes to the scanned drive.
- **Target elsewhere:** It refuses to recover or image onto the same drive.
- **Nothing gets overwritten:** Files with the same name get “ (2)” appended.
- **No half files:** Each file is written as `.part` first and only gets its name once it is complete and as large as expected. If something breaks off (phone unplugged, crash, power cut), nothing half-done looks recovered.
- **Bad sectors** don't crash the scan: they are skipped and counted.
- **No account, no telemetry.**

## Screenshots

<table>
<tr>
<td width="50%"><img src="docs/screenshots/en/laufwerke.png" alt="Drives"><br><sub><b>Pick a drive</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/funde-laeuft.png" alt="Scan running"><br><sub><b>Scan running, files show up right away</b></sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/en/handy.png" alt="Phone"><br><sub><b>Android via USB or Wi-Fi</b></sub></td>
<td width="50%"><img src="docs/screenshots/en/abbild.png" alt="Image"><br><sub><b>Save a drive as an image</b></sub></td>
</tr>
<tr>
<td><img src="docs/screenshots/en/einstellungen.png" alt="Settings"><br><sub><b>Settings with built-in changelog</b></sub></td>
<td><img src="docs/screenshots/en/laufwerke-hell.png" alt="Light theme"><br><sub><b>Light theme</b></sub></td>
</tr>
</table>

<p align="center"><img src="docs/banner.png" width="760" alt="Gimbo Covery"></p>

## License and legal

- **License:** Gimbo Covery is released under the [MIT License](LICENSE). You may use, change and share it as long as the copyright notice stays. The software comes without warranty, including no warranty that files can be recovered.
- **Android tools:** adb is part of Google's Android SDK Platform-Tools. It is not bundled but downloaded directly from Google on request (their terms apply).
- **Privacy:** No telemetry, no account. The program only connects to GitHub (update check) and, on request, to Google (adb download).
- **Use:** Only use Gimbo Covery on drives and devices you own or are allowed to access.

## Building

```powershell
dotnet publish app/src/GimboCovery.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

Requires the .NET 10 SDK. Result: `publish\GimboCovery.exe` (the release renames it to `Gimbo Covery.exe`). Settings are stored in `%APPDATA%\GimboCovery`. Tests: `dotnet test app/tests/GimboCovery.Core.Tests`.

---

<div align="center"><sub>Made by <a href="https://github.com/Hiarni">Hiarni</a> · <a href="LICENSE">MIT License</a></sub></div>
