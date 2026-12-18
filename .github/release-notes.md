**DiskTidy** is a small, portable cleaner for your Windows system drive. It finds safe-to-delete junk (caches, temp files, crash dumps, update leftovers) and shows which folders and files take up the most space, so you can free up gigabytes in a minute.

### Download and run
1. Download **DiskTidy.exe** below. There's nothing to install.
2. Double-click it. Windows SmartScreen may warn you because the exe isn't code-signed: click **More info → Run anyway**.
3. Optional: press **Run as administrator** inside the app to also clean Windows Update leftovers, system temp files, system crash dumps and the hibernation file.

Requires Windows 10 or 11. The .NET Framework 4.x it needs is already built into Windows.
To check the download, compare its SHA-256 with `SHA256SUMS.txt`: `Get-FileHash DiskTidy.exe`.

### What's in this release
- **Clean up junk:** 14 cleanup categories with size estimates and "Safe to clean" / "Check first" labels.
- **Find big files:** a whole-drive scan with folder drill-down, a largest-files list, and Recycle Bin or permanent delete.

**Tab switching**
- Opening "Find big files" while the junk scan is running now shows a waiting message instead of an empty page.
- The tabs work with the keyboard: Tab to focus them, then the arrow keys, Ctrl+Tab, or Ctrl+1 / Ctrl+2.
- The window title now shows the drive letter.

**Reliability**
- If one cleanup category fails, the others still run and no card is left stuck on "Cleaning...".
- A failed drive scan now says so instead of showing "Scanning..." forever.
- Fixed font and process-handle leaks during repeated scans.
- The folder list stays sorted by size after you delete files.
- Ctrl+A in the file list no longer beeps.
- The drive usage bar now shows a sliver when the drive is almost empty.
