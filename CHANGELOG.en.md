<div align="center">

<img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1e9-1f1ea.svg" width="18" alt="DE"> <a href="CHANGELOG.md">Deutsch</a> &nbsp;·&nbsp; <img src="https://cdn.jsdelivr.net/gh/twitter/twemoji@14.0.2/assets/svg/1f1ec-1f1e7.svg" width="18" alt="GB"> <b>English</b>

<img src="docs/icon.png" width="72" alt="Gimbo Covery">

# Changelog

[Download](../../releases/latest) · [README](README.en.md)

</div>

## 1.4.0

- Additional “Warm” theme in linen and brown, next to light and dark

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Covery@main/docs/badges/fix-en-2.svg" alt="2 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Quick_scan-F59E0B?style=flat-square" alt="Quick scan"></picture> | For OneDrive files, “only partly on the drive” now appears only when part of the content is really missing, and then for heavily fragmented files too |
| <picture><img src="https://img.shields.io/badge/Interface-D946EF?style=flat-square" alt="Interface"></picture> | Switches take on the right colour immediately when the theme changes |

</details>

## 1.3.0

- New interface in the style of Gimbo Bench, light and dark, with its own overview page
- Sidebar with icons only or with labels, as you like
- Notification area: card with the scan status and a menu; optionally the scan continues there when the window is closed
- Notification and sound when a scan, recovery or image is done

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Covery@main/docs/badges/fix-en-22.svg" alt="22 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Recovery-EF4444?style=flat-square" alt="Recovery"></picture> | Protection against writing to the scanned drive also works behind links, SUBST drives and shares |
| <picture><img src="https://img.shields.io/badge/Recovery-EF4444?style=flat-square" alt="Recovery"></picture> | Mounted images as a target only after a prompt |
| <picture><img src="https://img.shields.io/badge/Recovery-EF4444?style=flat-square" alt="Recovery"></picture> | Unreadable parts in recovered files are reported |
| <picture><img src="https://img.shields.io/badge/Recovery-EF4444?style=flat-square" alt="Recovery"></picture> | Files ending in .part are no longer overwritten, long names keep their extension |
| <picture><img src="https://img.shields.io/badge/Found-EC4899?style=flat-square" alt="Found"></picture> | After a long scan or with marked files, unrecovered files only disappear after a prompt |
| <picture><img src="https://img.shields.io/badge/Deep_scan-8B5CF6?style=flat-square" alt="Deep scan"></picture> | PDFs are no longer cut off in the middle |
| <picture><img src="https://img.shields.io/badge/Deep_scan-8B5CF6?style=flat-square" alt="Deep scan"></picture> | Files without a detectable end no longer grow as large as the rest of the drive |
| <picture><img src="https://img.shields.io/badge/Deep_scan-8B5CF6?style=flat-square" alt="Deep scan"></picture> | Files behind partly overwritten videos and WAVs are no longer skipped |
| <picture><img src="https://img.shields.io/badge/Deep_scan-8B5CF6?style=flat-square" alt="Deep scan"></picture> | Photos behind overwritten archives, RAW images and databases are found |
| <picture><img src="https://img.shields.io/badge/Deep_scan-8B5CF6?style=flat-square" alt="Deep scan"></picture> | Adjacent videos stay separate, multi-page TIFFs are complete, damaged archives no longer stall the scan |
| <picture><img src="https://img.shields.io/badge/Deep_scan-8B5CF6?style=flat-square" alt="Deep scan"></picture> | Photos are checked much faster, cancelling works at once |
| <picture><img src="https://img.shields.io/badge/Quick_scan-F59E0B?style=flat-square" alt="Quick scan"></picture> | Heavily fragmented files on NTFS and deleted files on large FAT32 sticks are found correctly |
| <picture><img src="https://img.shields.io/badge/Quick_scan-F59E0B?style=flat-square" alt="Quick scan"></picture> | Online-only, partly downloaded and encrypted files are no longer rated good |
| <picture><img src="https://img.shields.io/badge/Quick_scan-F59E0B?style=flat-square" alt="Quick scan"></picture> | Shadow copies and a partly locked recycle bin no longer stop the scan |
| <picture><img src="https://img.shields.io/badge/Drives-3B82F6?style=flat-square" alt="Drives"></picture> | Opened images stay in the list on refresh |
| <picture><img src="https://img.shields.io/badge/Drives-3B82F6?style=flat-square" alt="Drives"></picture> | Cancelling works at once on damaged areas too |
| <picture><img src="https://img.shields.io/badge/Image-14B8A6?style=flat-square" alt="Image"></picture> | Free space is checked for whole disks too, network folders work as a target |
| <picture><img src="https://img.shields.io/badge/Phone-10B981?style=flat-square" alt="Phone"></picture> | A lost connection is reported instead of "0 files"; adb ends with the program |
| <picture><img src="https://img.shields.io/badge/Phone-10B981?style=flat-square" alt="Phone"></picture> | adb is only accepted with a valid Google signature |
| <picture><img src="https://img.shields.io/badge/Interface-D946EF?style=flat-square" alt="Interface"></picture> | Preview of damaged photos, "Mark all" and F5 behave correctly |
| <picture><img src="https://img.shields.io/badge/Updates-0EA5E9?style=flat-square" alt="Updates"></picture> | A lost download no longer blocks the program |
| <picture><img src="https://img.shields.io/badge/Setup-64748B?style=flat-square" alt="Setup"></picture> | "Launch" at the end of setup works, uninstalling cleans up completely |

</details>

## 1.2.2

- Safer with administrator rights: program parts and adb now only come from Program Files\Gimbo Covery (download adb once more)

<details>
<summary><picture><img align="absmiddle" src="https://cdn.jsdelivr.net/gh/Hiarni/Gimbo-Covery@main/docs/badges/fix-en-2.svg" alt="2 bug fixes – Show list"></picture></summary>

<br>

| Area | What is better now |
|:--|:--|
| <picture><img src="https://img.shields.io/badge/Drives-3B82F6?style=flat-square" alt="Drives"></picture> | An unplugged drive stops the scan, image and recovery instead of carrying on with zeros marked unreadable |
| <picture><img src="https://img.shields.io/badge/Image-14B8A6?style=flat-square" alt="Image"></picture> | A cancelled image is left as .part and no longer looks finished |

</details>

## 1.2.1

- Icon without the small G

## 1.2.0

- Changelog built in (Settings → General)
- Updates show what is new

## 1.1.0

- Updates are signed: only an update with a valid Gimbo signature is installed

## 1.0.0

- First version
- Quick scan with names on NTFS, FAT and exFAT, plus recycle bin and shadow copies
- Deep scan for almost 50 file types
- Android via USB or Wi-Fi
- Save a drive as an image and scan it
- Recover onto another drive without overwriting anything
