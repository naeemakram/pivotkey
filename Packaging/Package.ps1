<#
.SYNOPSIS
  Builds the MSIX package for the Microsoft Store from PivotKey.exe.

.DESCRIPTION
  1. Builds PivotKey.exe (Build.bat).
  2. Stages the exe, the logo images and AppxManifest.xml (Version = AppInfo.Version + ".0").
  3. Runs makepri (resources.pri, so the scale/targetsize logos resolve) and makeappx pack.
  4. Unless -Store is given, signs the .msix with a self-signed test certificate whose subject is the
     Partner Center publisher (created in Cert:\CurrentUser\My on first use, public part exported to out\).

  The Store signs the package itself on upload, so the -Store package is left unsigned.

  Tools: makeappx/makepri/signtool from the Windows SDK, or from the Microsoft.Windows.SDK.BuildTools NuGet
  package extracted under C:\Tools\WinSdkBuildTools (set $env:WINSDK_BIN to override).

.PARAMETER Store   Skip test signing (the package to upload to Partner Center).
.PARAMETER Trust   Only import out\PivotKey-Test.cer into LocalMachine\TrustedPeople (needs an elevated prompt).
#>
param([switch]$Store, [switch]$Trust)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$pkgDir = $PSScriptRoot
$out = Join-Path $pkgDir 'out'
$stage = Join-Path $out 'stage'
$cerPath = Join-Path $out 'PivotKey-Test.cer'

[xml]$manifestXml = Get-Content (Join-Path $pkgDir 'AppxManifest.xml') -Raw
$publisher = $manifestXml.Package.Identity.Publisher

if ($Trust) {
    if (-not (Test-Path $cerPath)) { throw "Run Package.bat first so $cerPath exists." }
    Import-Certificate -FilePath $cerPath -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null
    Write-Host "Trusted $cerPath (LocalMachine\TrustedPeople)."
    return
}

function Find-Tool($name) {
    $dirs = @()
    if ($env:WINSDK_BIN) { $dirs += $env:WINSDK_BIN }
    foreach ($base in @("${env:ProgramFiles(x86)}\Windows Kits\10\bin", 'C:\Tools\WinSdkBuildTools')) {
        if (Test-Path $base) {
            $dirs += Get-ChildItem $base -Recurse -Filter $name -ErrorAction SilentlyContinue |
                Where-Object { $_.DirectoryName -match '\\x64$' } |
                Sort-Object { [version]($_.VersionInfo.FileVersion -replace ' .*', '') } -Descending |
                ForEach-Object { $_.DirectoryName }
        }
    }
    foreach ($d in $dirs) { $p = Join-Path $d $name; if (Test-Path $p) { return $p } }
    throw "$name not found. Install the Windows SDK or extract Microsoft.Windows.SDK.BuildTools to C:\Tools\WinSdkBuildTools."
}
$makeappx = Find-Tool 'makeappx.exe'
$makepri = Find-Tool 'makepri.exe'
$signtool = Find-Tool 'signtool.exe'

# 1. Build the exe.
$buildLog = & (Join-Path $root 'Build.bat') nopause
$buildLog | Write-Host
if (($buildLog -join "`n") -notmatch 'Built PivotKey.exe') { throw 'Build failed (is PivotKey running? Exit it from the tray first).' }

$src = Get-Content (Join-Path $root 'PivotKey.cs') -Raw
if ($src -notmatch 'const string Version = "(\d+)\.(\d+)\.(\d+)"') { throw 'AppInfo.Version not found in PivotKey.cs.' }
$version = "$($Matches[1]).$($Matches[2]).$($Matches[3]).0"   # Store packages need the 4th part = 0.

# 2. Stage.
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $stage 'Images') | Out-Null
Copy-Item (Join-Path $root 'PivotKey.exe') $stage
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $stage 'LICENSE.txt')
Copy-Item (Join-Path $pkgDir 'Images\*.png') (Join-Path $stage 'Images')
$manifestXml.Package.Identity.Version = $version
$manifestXml.Save((Join-Path $stage 'AppxManifest.xml'))

# 3. Resources + pack.
$priConfig = Join-Path $out 'priconfig.xml'
& $makepri createconfig /cf $priConfig /dq en-US /pv 10.0.0 /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'makepri createconfig failed.' }
# The default config splits scale resources into resources.scale-*.pri (for bundles). One .msix needs them all in one.
[xml]$pc = Get-Content $priConfig -Raw
$packaging = $pc.SelectSingleNode('/resources/packaging')
if ($packaging) { [void]$packaging.ParentNode.RemoveChild($packaging); $pc.Save($priConfig) }
& $makepri new /pr $stage /cf $priConfig /mn (Join-Path $stage 'AppxManifest.xml') /of (Join-Path $stage 'resources.pri') /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'makepri new failed.' }

$suffix = if ($Store) { '' } else { '_test' }
$msix = Join-Path $out "PivotKey_$($version)_neutral$suffix.msix"
$packLog = & $makeappx pack /d $stage /p $msix /o
if ($LASTEXITCODE -ne 0) { $packLog | Write-Host; throw 'makeappx pack failed.' }
$packLog | Where-Object { $_ -match 'error|warning|succeeded' } | Write-Host

# 4. Test signing.
if (-not $Store) {
    $cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $publisher -and $_.HasPrivateKey } |
        Sort-Object NotAfter -Descending | Select-Object -First 1
    if (-not $cert) {
        $cert = New-SelfSignedCertificate -Type Custom -Subject $publisher -KeyUsage DigitalSignature `
            -FriendlyName 'PivotKey MSIX test signing' -CertStoreLocation Cert:\CurrentUser\My `
            -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') -NotAfter (Get-Date).AddYears(2)
        Write-Host "Created test certificate $($cert.Thumbprint)."
    }
    Export-Certificate -Cert $cert -FilePath $cerPath | Out-Null
    & $signtool sign /fd SHA256 /sha1 $cert.Thumbprint $msix
    if ($LASTEXITCODE -ne 0) { throw 'signtool sign failed.' }
}

Write-Host ''
Write-Host "Built $msix"
if (-not $Store) {
    Write-Host 'To install it: trust the test certificate once (Package.bat trust, as admin), then'
    Write-Host "  Add-AppxPackage `"$msix`""
}
