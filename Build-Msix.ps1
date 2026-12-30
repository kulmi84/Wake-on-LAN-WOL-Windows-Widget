<#
.SYNOPSIS
  Baut das Wake-on-LAN-Widget als MSIX-Layout bzw. -Paket.

.EXAMPLE
  .\Build-Msix.ps1 -Install
  Baut das Layout unter artifacts\layout-x64 und registriert es lokal (Entwicklermodus nötig).

.EXAMPLE
  .\Build-Msix.ps1 -IdentityName <Store-Name> -Publisher <CN=...> -PackageVersion 1.0.1.0
  Baut ein unsigniertes .msix unter artifacts\ für die Store-Einreichung.
#>
param(
    [string]$IdentityName = 'WakeOnLanWidget',
    [string]$Publisher = 'CN=WakeOnLanWidget-Dev',
    [string]$PublisherDisplayName = 'Marcin Kulmaczewski',
    [string]$DisplayName = 'Wake on LAN Widget',
    [version]$PackageVersion = '1.0.0.0',
    [ValidateSet('x64', 'arm64')][string]$Architecture = 'x64',
    [switch]$Install,
    [switch]$RefreshAssets,
    [string]$MakeAppx
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$assetFolder = Join-Path $root 'Assets'
Add-Type -AssemblyName System.Drawing

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $d = 2 * $r
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $path
}

# Power symbol on a blue rounded square, drawn directly at the target size with anti-aliasing.
function New-IconBitmap([int]$size) {
    $bitmap = [Drawing.Bitmap]::new($size, $size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $g.SmoothingMode = 'AntiAlias'
        $g.PixelOffsetMode = 'HighQuality'
        $g.Clear([Drawing.Color]::Transparent)
        $inset = [Math]::Max(0.5, $size * 0.04)
        $box = New-RoundedPath $inset $inset ($size - 2 * $inset) ($size - 2 * $inset) ($size * 0.22)
        $brush = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.PointF]::new(0, 0), [Drawing.PointF]::new($size, $size),
            [Drawing.Color]::FromArgb(0x3D, 0x8B, 0xF2), [Drawing.Color]::FromArgb(0x1A, 0x4F, 0xB5))
        $g.FillPath($brush, $box)
        $brush.Dispose(); $box.Dispose()
        $pen = [Drawing.Pen]::new([Drawing.Color]::White, [Math]::Max(1.5, $size * 0.085))
        $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $c = $size / 2; $r = $size * 0.24
        $g.DrawArc($pen, $c - $r, $c - $r + $size * 0.03, 2 * $r, 2 * $r, -55, 290)
        $g.DrawLine($pen, $c, $c - $r - $size * 0.04, $c, $c - $size * 0.02)
        $pen.Dispose()
    } finally { $g.Dispose() }
    $bitmap
}

function Save-Png($bitmap, [string]$path) { $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png); $bitmap.Dispose() }

# ICO with PNG frames (supported since Windows Vista).
function Save-Ico([int[]]$sizes, [string]$path) {
    $frames = foreach ($s in $sizes) {
        $stream = [IO.MemoryStream]::new()
        $bmp = New-IconBitmap $s; $bmp.Save($stream, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
        , @($s, $stream.ToArray())
    }
    $out = [IO.BinaryWriter]::new([IO.File]::Create($path))
    try {
        $out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]$frames.Count)
        $offset = 6 + 16 * $frames.Count
        foreach ($f in $frames) {
            $dim = if ($f[0] -ge 256) { 0 } else { $f[0] }
            $out.Write([byte]$dim); $out.Write([byte]$dim); $out.Write([byte]0); $out.Write([byte]0)
            $out.Write([uint16]1); $out.Write([uint16]32); $out.Write([uint32]$f[1].Length); $out.Write([uint32]$offset)
            $offset += $f[1].Length
        }
        foreach ($f in $frames) { $out.Write([byte[]]$f[1]) }
    } finally { $out.Dispose() }
}

if ($RefreshAssets -or -not (Test-Path (Join-Path $assetFolder 'Logo150.png'))) {
    [void][IO.Directory]::CreateDirectory($assetFolder)
    foreach ($size in 44, 50, 150) { Save-Png (New-IconBitmap $size) (Join-Path $assetFolder "Logo$size.png") }
    Save-Ico @(16, 20, 24, 32, 48, 64, 256) (Join-Path $assetFolder 'AppIcon.ico')
}

$artifacts = Join-Path $root 'artifacts'
$layout = Join-Path $artifacts "layout-$Architecture"
# A registered development layout is in use while the widget runs: stop only this layout's processes.
Get-Process WakeOnLanWidget -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($layout, [StringComparison]::OrdinalIgnoreCase) } |
    Stop-Process -Force
if (Test-Path $layout) { Remove-Item -LiteralPath $layout -Recurse -Force }
[void][IO.Directory]::CreateDirectory($layout)

& dotnet publish (Join-Path $root 'WakeOnLanWidget.csproj') -c Release -r "win-$Architecture" -o $layout | Out-Host
if ($LASTEXITCODE) { throw 'dotnet publish fehlgeschlagen.' }
if (-not (Test-Path (Join-Path $layout 'Microsoft.Windows.Widgets.winmd'))) { throw 'Microsoft.Windows.Widgets.winmd fehlt im Build.' }

# Picker screenshots (dark and light) come from the app itself, so they use the widget's own symbols.
$render = Start-Process -FilePath (Join-Path $layout 'WakeOnLanWidget.exe') -ArgumentList '--render-preview', "`"$assetFolder`"" -PassThru -Wait
if ($render.ExitCode) { throw 'Vorschaubilder konnten nicht erstellt werden.' }

$layoutAssets = Join-Path $layout 'Assets'
[void][IO.Directory]::CreateDirectory($layoutAssets)
Copy-Item (Join-Path $assetFolder '*.png') $layoutAssets -Exclude 'PickerPreview-*.png'
# Picker screenshots in both languages; Windows picks the one matching its display language.
foreach ($language in 'de-DE', 'en-US') {
    $previewFolder = Join-Path $artifacts "preview-$language"
    [void][IO.Directory]::CreateDirectory($previewFolder)
    $env:WOL_LANG = $language.Substring(0, 2)
    $render = Start-Process -FilePath (Join-Path $layout 'WakeOnLanWidget.exe') -ArgumentList '--render-preview', "`"$previewFolder`"" -PassThru -Wait
    if ($render.ExitCode) { throw 'Vorschaubilder konnten nicht erstellt werden.' }
    foreach ($theme in 'Dark', 'Light') {
        Copy-Item (Join-Path $previewFolder "PickerPreview-$theme.png") (Join-Path $layoutAssets "PickerPreview-$theme.language-$language.png")
    }
}
# The widget board opens the manifest's screenshot path as a plain file. Without a file of exactly
# that name it crashes when a widget is added, so the English images also go in unqualified.
foreach ($theme in 'Dark', 'Light') {
    Copy-Item (Join-Path $artifacts "preview-en-US\PickerPreview-$theme.png") (Join-Path $layoutAssets "PickerPreview-$theme.png")
}
Remove-Item Env:WOL_LANG
Copy-Item (Join-Path $root 'Package\Strings') $layout -Recurse
Copy-Item (Join-Path $root 'MDI-LICENSE.txt'), (Join-Path $root 'MDI-NOTICE.txt') $layout

# Windows registers a development package only with a higher version than the installed one;
# uninstalling instead would delete the saved devices, so the revision is raised automatically.
if ($Install) {
    $installed = Get-AppxPackage $IdentityName | Select-Object -First 1
    if ($installed -and [version]$installed.Version -ge $PackageVersion) {
        $current = [version]$installed.Version
        $PackageVersion = [version]::new($current.Major, $current.Minor, $current.Build, $current.Revision + 1)
    }
}

[xml]$manifest = Get-Content -LiteralPath (Join-Path $root 'Package\AppxManifest.xml') -Raw -Encoding UTF8
$manifest.Package.Identity.SetAttribute('Name', $IdentityName)
$manifest.Package.Identity.SetAttribute('Publisher', $Publisher)
$manifest.Package.Identity.SetAttribute('ProcessorArchitecture', $Architecture)
$manifest.Package.Identity.SetAttribute('Version', $PackageVersion.ToString(4))
$manifest.Package.Properties.PublisherDisplayName = $PublisherDisplayName
$manifest.Package.Properties.DisplayName = $DisplayName
$manifest.Package.Applications.Application.VisualElements.SetAttribute('DisplayName', $DisplayName)
$manifest.Save((Join-Path $layout 'AppxManifest.xml'))

# resources.pri: German and English texts (ms-resource:) and picker screenshots.
$sdkBin = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
$makePri = Get-ChildItem $sdkBin -Filter makepri.exe -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.Directory.Name -eq 'x64' } | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
if (-not $makePri) { throw 'MakePri.exe aus dem Windows SDK fehlt.' }
$priConfig = Join-Path $artifacts 'priconfig.xml'
$log = & $makePri createconfig /cf $priConfig /dq de-DE_en-US /pv 10.0.0 /o
if ($LASTEXITCODE) { throw ("priconfig fehlgeschlagen.`n" + ($log -join "`n")) }
$log = & $makePri new /pr $layout /cf $priConfig /mn (Join-Path $layout 'AppxManifest.xml') /of (Join-Path $layout 'resources.pri') /o
if ($LASTEXITCODE) { throw ("resources.pri fehlgeschlagen.`n" + ($log -join "`n")) }

if ($Install) {
    Add-AppxPackage -Register (Join-Path $layout 'AppxManifest.xml') -ForceApplicationShutdown -ForceUpdateFromAnyVersion
    Get-AppxPackage $IdentityName | Select-Object Name, Version, InstallLocation
    return
}

if (-not $MakeAppx) {
    $sdk = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
    $MakeAppx = Get-ChildItem $sdk -Filter makeappx.exe -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.Directory.Name -eq 'x64' } |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $MakeAppx) { throw 'MakeAppx.exe aus dem Windows SDK fehlt.' }
$package = Join-Path $artifacts "WakeOnLanWidget-$($PackageVersion.ToString(4))-$Architecture.msix"
$log = & $MakeAppx pack /d $layout /p $package /o
if ($LASTEXITCODE) { throw ("MSIX-Paketierung fehlgeschlagen.`n" + ($log -join "`n")) }
Get-Item -LiteralPath $package
