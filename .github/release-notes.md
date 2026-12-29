**DiskTidy** is a small, portable cleaner for your Windows system drive. It finds junk (caches, temp files, crash dumps) and shows which folders and files take up the most space.

### Download and run
1. Download **DiskTidy.exe** below. There's nothing to install.
2. Double-click it. Windows SmartScreen may warn you because the exe isn't code-signed: click **More info → Run anyway**.

Requires 64-bit Windows 10 or 11. The .NET Framework 4.x it needs is already built into Windows.
To check the download, compare its SHA-256 with `SHA256SUMS.txt`: `Get-FileHash DiskTidy.exe`.

### What changed since 1.0.0

**Safer cleaning**
- Linked folders are no longer followed, so files elsewhere are not deleted by accident.
- The Recycle Bin and Linux trash folders are no longer ticked by default.
- New empty folders in temp locations are left alone.

**No administrator mode**
- The "Run as administrator" button is gone. DiskTidy now only cleans folders that belong to you, so Windows temp files, Windows Update leftovers, system crash dumps and the hibernation file are no longer offered.

**Accessibility**
- The tabs are described to screen readers, and cards can be used from the keyboard.

**Other**
- The error log is now saved in your user folder.
