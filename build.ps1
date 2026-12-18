# Builds DiskTidy.exe with the C# compiler that ships with Windows. No SDK needed.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$common = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/win32manifest:app.manifest',
            '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
            '/r:Microsoft.VisualBasic.dll')

# Pass 1: build without an icon, then let the app draw its own icon file.
& $csc @common '/out:DiskTidy.exe' DiskTidy.cs
if ($LASTEXITCODE) { throw "Compile failed" }
& .\DiskTidy.exe --make-icon "$PSScriptRoot\app.ico" | Out-Null
Start-Sleep -Milliseconds 300

# Pass 2: rebuild with the icon embedded.
& $csc @common '/win32icon:app.ico' '/out:DiskTidy.exe' DiskTidy.cs
if ($LASTEXITCODE) { throw "Compile failed" }
Write-Host "Built $PSScriptRoot\DiskTidy.exe"
