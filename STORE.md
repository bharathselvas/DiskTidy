# Publishing DiskTidy to the Microsoft Store

DiskTidy ships as an MSIX package (the Store's app package format). The Store signs it, so you don't need a code-signing certificate.

| Step | Where |
|---|---|
| 1. Create the developer account | Any browser (Linux is fine) |
| 2. Reserve the name, copy your identity | Any browser |
| 3. Publish the privacy policy | Any browser |
| 4. Build, install and test | **Windows** |
| 5. Submit | Any browser |

## 1. Create the developer account (free)

Start **only** at https://storedeveloper.microsoft.com. Other entry points open the old flow.

1. **Get started for free**, then choose **Individual developer**. Choose Company instead if the app is part of a business: an Individual account can't be converted later.
2. Sign in with a **personal** Microsoft account (not a work or school one), or create one.
3. Verify your identity with a government-issued ID and a selfie. Have your phone ready, use good light and the original document.
4. Check the pre-filled profile. The publisher name you choose is shown publicly on the Store.
5. Click **Go to Partner Center dashboard** and pick the same Microsoft account. If "Apps & Games" is missing, wait 5 minutes and refresh.

Stuck during sign-up: storesupport@service.microsoft.com

## 2. Reserve the name and put your identity in the manifest

In Partner Center: **Apps and games** → **New product** → **MSIX or PWA app** → reserve "DiskTidy" (or the closest free name).

Then open your app → **Product management → Product identity** and copy these into `package/AppxManifest.xml`:

| Partner Center field | Manifest attribute |
|---|---|
| Package/Identity/Name | `<Identity Name="...">` |
| Package/Identity/Publisher | `<Identity Publisher="CN=...">` |
| Package/Properties/PublisherDisplayName | `<PublisherDisplayName>` |

If you reserved a different name, also change `DisplayName` (both places).

## 3. Publish the privacy policy

The Store requires a privacy policy URL for every packaged desktop app.

1. Put your contact email in `PRIVACY.md`.
2. Publish it at a public URL, for example a public GitHub Gist or a GitHub Pages page.
3. Open the URL in a private browser window to check it loads without signing in.

## 4. Build and test (on Windows)

You need Windows 10 2004 (build 19041) or later, and the [Windows SDK](https://developer.microsoft.com/windows/downloads/windows-sdk/). A real PC or a virtual machine both work.

```powershell
.\pack.ps1 -TestSign
# then, in an admin PowerShell (pack.ps1 prints this line):
Import-Certificate -FilePath .\out\DiskTidy-test.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

If PowerShell refuses to run the script, use `powershell -ExecutionPolicy Bypass -File .\pack.ps1 -TestSign`.

Double-click `out\DiskTidy_1.0.0.0_x64.msix` to install, then check:

- [ ] It starts from the Start menu. The taskbar icon has no coloured plate behind it.
- [ ] **Real deletion works.** Outside the app, create a file and an empty folder in `%TEMP%`. For the file, run `(Get-Item $env:TEMP\test.txt).LastWriteTime = (Get-Date).AddDays(-3)`. Also set the folder's `CreationTime` back 3 days. Clean "Temporary files", then confirm in Explorer that both are gone.
- [ ] A **new** empty folder in `%TEMP%` survives cleaning.
- [ ] A linked trash folder is left alone: in an admin prompt run `mklink /J C:\.Trash-test C:\path\to\dummy-files`. It must not be listed, and the dummy files must survive. Remove it afterwards with `rmdir C:\.Trash-test`.
- [ ] The Recycle Bin starts unticked.
- [ ] Both pages work with only the keyboard (Tab, arrows, Space, Enter), then with Narrator (Win+Ctrl+Enter).
- [ ] The **Windows App Certification Kit** (`appcertui.exe` in the SDK) passes on the .msix.
- [ ] It installs and runs on a second PC or a clean virtual machine.

Uninstall the test package afterwards (Settings → Apps).

## 5. Build the Store package and submit

```powershell
.\pack.ps1
```

This stops with an error while the manifest still has placeholders. Upload `out\DiskTidy_<version>_x64.msix` as it is (unsigned).

- **Pricing and availability**: Free, markets of your choice.
- **Properties**: category *Utilities & tools*, plus your privacy policy URL.
- **Age ratings**: complete the questionnaire.
- **Packages**: upload the .msix.
- **Submission options → Restricted capabilities**: only one.
  - `runFullTrust`: "Desktop WinForms app packaged with MSIX. It needs full trust to measure and clean cache and temporary files and to find large files the user chooses to delete."
- **Notes for certification**: "No sign-in or network access. Every deletion asks for confirmation first. The app does not request administrator rights."
- **Screenshots**: at least one, 1366x768 or larger. `.\DiskTidy.exe --screenshot C:\path\shot.png` (or `--screenshot-big`) saves one on a screen at least that large. Check it for private file or folder names before uploading.

Then **Submit to the Store**. Certification usually takes up to 3 business days.

### Listing description

> DiskTidy shows what is using space on your Windows drive and helps you clear it.
>
> **Clean up junk:** temporary files older than 24 hours, web browser caches (logins, history and bookmarks are kept), graphics shader caches, crash dumps and error reports, thumbnail cache, and developer caches (npm, pip, Yarn, Gradle, NuGet). The Recycle Bin and Linux trash folders are included only if you tick them.
>
> **Find big files:** see your largest folders and files, then recycle or delete the ones you choose.
>
> Every cleanup asks you to confirm first. DiskTidy works offline, collects no data and does not need administrator rights.

Cleaner apps get close review, so don't add speed or performance claims.

## Shipping updates

Raise `Version` in `package/AppxManifest.xml` and the two version lines at the top of `DiskTidy.cs` (the fourth number stays 0, e.g. 1.0.0.0 → 1.0.1.0), run `.\pack.ps1`, and make a new submission.
