# Builds DiskTidy.exe and packs it into an MSIX for the Microsoft Store.
#   .\pack.ps1             -> out\DiskTidy_<ver>_x64.msix (unsigned; upload this to Partner Center)
#   .\pack.ps1 -TestSign   -> also signs it with a self-signed cert so you can install it locally
# Needs the Windows 10/11 SDK (for makeappx.exe / makepri.exe / signtool.exe).
param([switch]$TestSign)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Find-SdkTool($name) {
    $root = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
    $hit = Get-ChildItem $root -Recurse -Filter $name -ErrorAction SilentlyContinue |
        Where-Object { $_.DirectoryName -like '*\x64' } |
        Sort-Object { [version]($_.Directory.Parent.Name -replace '[^\d.]', '') } -Descending -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if (-not $hit) { throw "$name not found. Install the Windows SDK: https://developer.microsoft.com/windows/downloads/windows-sdk/" }
    $hit.FullName
}

# Fail early: a Store package with placeholder identity values is rejected at upload.
[xml]$m = Get-Content package\AppxManifest.xml
$ver = $m.Package.Identity.Version
$publisher = $m.Package.Identity.Publisher
if (-not $TestSign -and (Get-Content package\AppxManifest.xml -Raw) -match '(Name|Publisher)="[^"]*REPLACE|>REPLACE') {
    throw "package\AppxManifest.xml still has placeholder identity values. Fill them in from Partner Center (see STORE.md), or use -TestSign for a local test."
}

# 1. Build the exe.
& .\build.ps1

# 2. Lay out the package folder.
$pkg = Join-Path $PSScriptRoot 'out\pkg'
if (Test-Path $pkg) { Remove-Item $pkg -Recurse -Force }
New-Item -ItemType Directory -Force "$pkg\Assets" | Out-Null
Copy-Item DiskTidy.exe $pkg
Copy-Item package\AppxManifest.xml $pkg

# 3. Draw the Store/tile images with the app's own logo code.
function Png($file, $w, $h, $logo) {
    & .\DiskTidy.exe --make-png "$pkg\Assets\$file" $w $h $logo | Out-Null
    if ($LASTEXITCODE) { throw "Failed to make $file" }
}
Png 'StoreLogo.png'            50  50  50
Png 'Square44x44Logo.png'      44  44  44
Png 'Square150x150Logo.png'   150 150 100
Png 'Wide310x150Logo.png'     310 150 100
foreach ($s in 16, 24, 32, 48, 256) {
    Png "Square44x44Logo.targetsize-$s.png" $s $s $s
    Png "Square44x44Logo.targetsize-${s}_altform-unplated.png" $s $s $s
}

# 4. Index the images (resources.pri). Without it Windows ignores the targetsize/unplated icons.
$priConfig = Join-Path $PSScriptRoot 'out\priconfig.xml'   # outside the package folder on purpose
$makepri = Find-SdkTool 'makepri.exe'
& $makepri createconfig /cf $priConfig /dq en-US /o
if ($LASTEXITCODE) { throw "makepri createconfig failed" }
# Drop the <packaging> section so everything lands in one resources.pri.
[xml]$cfg = Get-Content $priConfig
$split = $cfg.resources.SelectSingleNode('packaging')
if ($split) { [void]$cfg.resources.RemoveChild($split); $cfg.Save($priConfig) }
& $makepri new /pr $pkg /cf $priConfig /mn "$pkg\AppxManifest.xml" /of "$pkg\resources.pri" /o
if ($LASTEXITCODE) { throw "makepri new failed" }

# 5. Pack.
$msix = Join-Path $PSScriptRoot "out\DiskTidy_${ver}_x64.msix"
if (Test-Path $msix) { Remove-Item $msix -Force }
& (Find-SdkTool 'makeappx.exe') pack /o /d $pkg /p $msix
if ($LASTEXITCODE) { throw "makeappx failed" }

# 6. Optional local test signing (never upload a test-signed package).
if ($TestSign) {
    $cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $publisher } | Select-Object -First 1
    if (-not $cert) {
        $cert = New-SelfSignedCertificate -Type Custom -Subject $publisher -KeyUsage DigitalSignature `
            -FriendlyName 'DiskTidy test signing' -CertStoreLocation Cert:\CurrentUser\My `
            -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
    }
    $cer = Join-Path $PSScriptRoot 'out\DiskTidy-test.cer'
    Export-Certificate -Cert $cert -FilePath $cer | Out-Null
    & (Find-SdkTool 'signtool.exe') sign /fd SHA256 /sha1 $cert.Thumbprint $msix
    if ($LASTEXITCODE) { throw "signtool failed" }
    Write-Host "Test-signed. To install, first trust the cert (admin PowerShell):"
    Write-Host "  Import-Certificate -FilePath '$cer' -CertStoreLocation Cert:\LocalMachine\TrustedPeople"
}
Write-Host "Package: $msix"
