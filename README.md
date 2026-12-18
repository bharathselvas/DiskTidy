<div align="center">

<img src="docs/logo.png" alt="DiskTidy logo" width="112" height="112">

# DiskTidy

**Free up space on your Windows drive in a minute: clean the junk, then find what's really taking up room.**

[![Latest release](https://img.shields.io/github/v/release/bharathselvas/DiskTidy?label=download&color=2563eb)](https://github.com/bharathselvas/DiskTidy/releases/latest)
[![Build](https://img.shields.io/github/actions/workflow/status/bharathselvas/DiskTidy/release.yml?label=build)](https://github.com/bharathselvas/DiskTidy/actions/workflows/release.yml)
![Windows 10 | 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4?logo=windows)
![.NET Framework 4.x](https://img.shields.io/badge/.NET%20Framework-4.x-512bd4)
[![License: MIT](https://img.shields.io/badge/license-MIT-16a34a)](LICENSE)

[**Download DiskTidy.exe**](https://github.com/bharathselvas/DiskTidy/releases/latest) · [Features](#features) · [Safety](#is-it-safe) · [Shortcuts](#keyboard-shortcuts) · [Build](#build-from-source) · [FAQ](#faq)

</div>

---

DiskTidy is a tiny, portable disk cleaner and disk space analyzer for Windows. It does two things well:

- **Clean up junk:** it measures caches, temp files, crash dumps and update leftovers, labels each one as safe or worth a second look, and removes the ones you tick.
- **Find big files:** it scans the whole drive and shows your biggest folders and files, so you can see where the space went and decide what to remove.

It's a single ~90 KB `.exe` with no installer, no ads, no telemetry and no account. Nothing leaves your PC.

<p align="center">
  <img src="docs/screenshots/clean-up-junk.png" alt="DiskTidy Clean up junk page showing 329 MB of junk found, with Recycle Bin, temporary files, shader caches and browser caches" width="820">
</p>

## Download

1. Get **[DiskTidy.exe](https://github.com/bharathselvas/DiskTidy/releases/latest)** from the latest release.
2. Double-click it. There's nothing to install.
3. Windows SmartScreen may warn you because the app isn't code-signed. Click **More info → Run anyway**.

To check that your download is intact, compare `Get-FileHash DiskTidy.exe` with `SHA256SUMS.txt` on the release page.

**Requirements:** Windows 10 or 11 (64-bit). The .NET Framework 4.x it needs is already built into Windows.

## Features

### 🧹 Clean up junk

DiskTidy measures each category first and shows its size, so you can see what you'll get back before anything is deleted.

| Category | What it removes | Label |
|---|---|---|
| Recycle Bin | Files you already deleted | Safe to clean |
| Temporary files | App and installer leftovers older than 24 hours | Safe to clean |
| Linux trash folders | `.Trash-*` folders left by dual-boot Linux or WSL | Safe to clean |
| Graphics shader caches | NVIDIA, AMD, Intel and DirectX shader caches (they rebuild) | Safe to clean |
| Web browser caches | Chrome, Edge, Brave, Vivaldi and Firefox caches. Logins, history and bookmarks are kept | Safe to clean |
| Crash dumps & error reports | App crash dumps and Windows Error Reporting files | Safe to clean |
| Thumbnail cache | Explorer picture previews (they rebuild as you browse) | Safe to clean |
| Developer download caches | npm, pip and Yarn package caches | Safe to clean |
| Gradle & Android build caches | Gradle caches and downloaded Gradle versions | Check first |
| NuGet package cache | .NET packages, downloaded again on the next build | Check first |
| Windows temporary files | System temp files older than 24 hours | Needs admin |
| Windows Update leftovers | Installed update files and the Delivery Optimization cache | Needs admin |
| System crash dumps | Blue-screen and driver crash dumps | Needs admin |
| Hibernation file | Turns off Hibernate and Fast Startup to delete `hiberfil.sys` | Check first · Needs admin |

- **Safe to clean** items are ticked by default.
- **Check first** items are unticked, because cleaning them has a cost, such as a slower next build.
- **Needs admin** items unlock when you press **Run as administrator** at the top of the window.

Only categories that exist on your PC are listed.

### 🔍 Find big files

- Scans every folder on the system drive in parallel. This usually takes well under a minute.
- **Biggest folders:** sizes and share of the parent folder. Double-click a folder to drill into it, and press Backspace to go back up.
- **Largest files:** filter by *bigger than* 100 MB, 500 MB, 1 GB or 5 GB, and see each file's type, last modified date and folder.
- Tick files, then **Move to Recycle Bin** (you can undo) or **Delete permanently**.
- Files that belong to installed apps and games are shown in amber, with a warning to uninstall the app instead.
- Windows system files such as `pagefile.sys` and `hiberfil.sys` are never offered for deletion.

## Is it safe?

DiskTidy is built to be careful:

- Every cleanup shows a confirmation that lists exactly what will be removed and how much.
- Files that are in use are skipped, never forced.
- Temp folders only lose files older than 24 hours, so running installers aren't disturbed.
- Browser cleanup only touches cache folders. Your logins, cookies, history and bookmarks stay.
- It deletes nothing from the Windows folder in *Find big files* and nothing outside the listed folders in *Clean up junk*.
- It never connects to the internet. The full source is one readable file: [`DiskTidy.cs`](DiskTidy.cs).

## Keyboard shortcuts

| Keys | Action |
|---|---|
| <kbd>Ctrl</kbd>+<kbd>1</kbd> / <kbd>Ctrl</kbd>+<kbd>2</kbd> | Go to *Clean up junk* / *Find big files* |
| <kbd>Ctrl</kbd>+<kbd>Tab</kbd> | Switch between the two pages |
| <kbd>←</kbd> <kbd>→</kbd> on the tab bar | Switch pages with the keyboard |
| <kbd>Enter</kbd> / <kbd>Backspace</kbd> in the folder list | Open a folder / go up one level |
| <kbd>Ctrl</kbd>+<kbd>A</kbd> in the file list | Tick all files |
| <kbd>Delete</kbd> | Move the ticked files to the Recycle Bin |
| <kbd>Shift</kbd>+<kbd>Delete</kbd> | Delete the ticked files permanently |

## Build from source

You don't need Visual Studio or an SDK. DiskTidy is built with the C# compiler that ships with Windows.

```powershell
git clone https://github.com/bharathselvas/DiskTidy.git
cd DiskTidy
powershell -ExecutionPolicy Bypass -File build.ps1
```

`build.ps1` compiles the app, lets it draw its own icon (`app.ico`), then rebuilds with the icon embedded. Releases are built the same way by [GitHub Actions](.github/workflows/release.yml) whenever a `v*` tag is pushed.

**Command-line switches** (useful for development):

| Switch | What it does |
|---|---|
| `--make-icon <file.ico>` | Writes the app icon and exits |
| `--screenshot <file.png>` | Runs the junk scan, saves a screenshot of the window, and exits |
| `--screenshot-big <file.png>` | Runs the drive scan, saves a screenshot of *Find big files*, and exits |

### Project layout

| File | Purpose |
|---|---|
| `DiskTidy.cs` | The whole app: cleanup catalog, drive scanner and WinForms UI |
| `build.ps1` | Two-pass build with `csc.exe` |
| `app.manifest` | DPI awareness, long paths and visual styles |
| `app.ico` | The app icon, drawn by the app itself |

## FAQ

**Why do some items say "Needs admin"?**
System folders such as `C:\Windows\Temp` and Windows Update downloads can only be cleaned with administrator rights. Press **Run as administrator** in the top-right corner. DiskTidy restarts with those categories unlocked.

**I moved big files to the Recycle Bin, but my free space didn't change.**
Files in the Recycle Bin still take up space. Go to *Clean up junk* and empty the Recycle Bin to get the space back.

**How do I turn hibernation back on?**
Open an administrator command prompt and run `powercfg /h on`.

**Some files were skipped. Why?**
They were in use by a running app. Close your browsers and other apps, then press **Scan again** and clean once more.

**Does it work on drives other than C:?**
DiskTidy focuses on the Windows system drive, which is usually the one that fills up.

## Contributing

Bug reports and pull requests are welcome. Please [open an issue](https://github.com/bharathselvas/DiskTidy/issues) to describe the problem or idea first. Keep the code to C# 5 so it still builds with the compiler that ships with Windows.

## License

[MIT](LICENSE) © 2026 bharathselvas

---

<sub>**Keywords:** disk cleaner · disk space analyzer · free up disk space · Windows 11 cleaner · Windows 10 cleaner · junk file cleaner · temp file cleaner · cache cleaner · browser cache cleaner · shader cache cleaner · big file finder · large file finder · storage analyzer · WinDirStat alternative · CCleaner alternative · portable · open source · C# · WinForms · .NET Framework</sub>
