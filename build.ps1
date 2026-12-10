param(
    [string]$SourceDirectory = $(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'drivers')) { Join-Path $PSScriptRoot 'drivers' } else { Join-Path $PSScriptRoot '..\..\USB串口驱动合集_32位64位' }),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist')
)
$ErrorActionPreference = 'Stop'
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$buildDirectory = Join-Path $PSScriptRoot '.build'
New-Item -ItemType Directory -Path $buildDirectory,$OutputDirectory -Force | Out-Null
$releaseMetadata = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'version.json') -Encoding UTF8 -Raw | ConvertFrom-Json
$releaseVersion = $releaseMetadata.version
if ($releaseVersion -notmatch '^\d+\.\d+\.\d+$') { throw 'version.json must contain a semantic version.' }
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Verify the original archived checksums before repackaging any vendor file.
$originalHashes = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $SourceDirectory 'SHA256校验.txt') -Encoding UTF8) {
    if ($line -match '^([0-9A-Fa-f]{64})  (.+)$') { $originalHashes[$Matches[2].Replace('\','/')] = $Matches[1] }
}
if ($originalHashes.Count -eq 0) { throw 'Original driver checksum manifest is empty.' }
$files = [Collections.Generic.List[object]]::new()
$catalog = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'driver-catalog.json') -Encoding UTF8 -Raw | ConvertFrom-Json
foreach ($directory in @($catalog.Folder | Select-Object -Unique)) {
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $SourceDirectory $directory) -Recurse -File | Sort-Object FullName) {
        $relative = $file.FullName.Substring($SourceDirectory.Length + 1).Replace('\','/')
        $actual = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        if (!$originalHashes.ContainsKey($relative) -or $originalHashes[$relative] -ne $actual) { throw "Original file verification failed: $relative" }
        if ($file.Extension -in '.cat','.exe') {
            $signature = Get-AuthenticodeSignature -LiteralPath $file.FullName
            if ($signature.Status -ne 'Valid') { throw "Invalid vendor signature: $relative ($($signature.Status))" }
        }
        $files.Add([pscustomobject]@{ Path = $file.FullName; Entry = $relative; Hash = $actual })
    }
}
# This response file is shipped inside Prolific's exact 4.5.0.0 InstallScript package.
$responseFile = Join-Path $PSScriptRoot 'prolific-4500.iss'
$files.Add([pscustomobject]@{ Path = $responseFile; Entry = '05_PL2303/setup.iss'; Hash = (Get-FileHash -LiteralPath $responseFile -Algorithm SHA256).Hash })
# Build exact hardware-ID matching from the original installation model entries.
foreach ($package in $catalog) {
    $ids = [Collections.Generic.List[string]]::new()
    if ($package.HardwareIds) {
        foreach ($id in $package.HardwareIds) { $ids.Add($id.Replace(([string][char]92 + [char]92), [string][char]92).ToUpperInvariant()) }
    }
    foreach ($entry in @($package.InstallFiles.PSObject.Properties.Value | ForEach-Object { $_ } | Select-Object -Unique)) {
        if ([IO.Path]::GetExtension($entry) -ine '.inf') { continue }
        $infText = [IO.File]::ReadAllText((Join-Path $SourceDirectory $entry))
        foreach ($match in [regex]::Matches($infText, '(?im)^(?![ \t]*[;\[])[^\r\n=]+=[^,\r\n]+,[ \t]*"?((?:USB|FTDIBUS|MF|USB2MCOM)\\[^,\s";]+)')) {
            $id = $match.Groups[1].Value.ToUpperInvariant()
            # Pure parallel-port models are outside this serial installer.
            if ($id -notlike '*_LPT_*' -and $id -notlike 'PCI\VEN_1C00&DEV_3050*') { $ids.Add($id) }
        }
    }
    # PCI bridge IDs use the PCI enumerator, while their ports use MF.
    if ($package.Id -eq 'wchpcie') {
        foreach ($entry in $package.InstallFiles.x64) {
            foreach ($match in [regex]::Matches([IO.File]::ReadAllText((Join-Path $SourceDirectory $entry)), '(?im)^(?![ \t]*[;\[])[^\r\n=]+=[^,\r\n]+,[ \t]*"?(PCI\\[^,\s";]+)')) {
                if ($match.Groups[1].Value -notlike 'PCI\VEN_1C00&DEV_3050*') { $ids.Add($match.Groups[1].Value.ToUpperInvariant()) }
            }
        }
    }
    $hardwareIds = @($ids | Sort-Object -Unique)
    if ($hardwareIds.Count -eq 0) { throw ('No model hardware IDs found: ' + $package.Id) }
    $package | Add-Member -MemberType NoteProperty -Name HardwareIds -Value $hardwareIds -Force
}
$catalogPath = Join-Path $buildDirectory 'catalog.json'
[IO.File]::WriteAllText($catalogPath, ($catalog | ForEach-Object { $_ } | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
$zipPath = Join-Path $buildDirectory 'payload.zip'
$zipStream = [IO.File]::Open($zipPath, [IO.FileMode]::Create, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
try {
    $zip = [IO.Compression.ZipArchive]::new($zipStream, [IO.Compression.ZipArchiveMode]::Create, $true)
    try {
        foreach ($file in $files) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.Path, $file.Entry, [IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    } finally { $zip.Dispose() }
} finally { $zipStream.Dispose() }
$utf8 = [Text.UTF8Encoding]::new($false)
$manifestPath = Join-Path $buildDirectory 'payload.sha256'
[IO.File]::WriteAllLines($manifestPath, [string[]]@($files | ForEach-Object { $_.Hash + '  ' + $_.Entry }), $utf8)

# Draw a small native USB icon; the generated ICO is embedded into the one EXE.
Add-Type -AssemblyName System.Drawing
$iconPath = Join-Path $buildDirectory 'app.ico'
$bitmap = [Drawing.Bitmap]::new(256,256)
$graphics = [Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
$shape = [Drawing.Drawing2D.GraphicsPath]::new()
foreach ($arc in @(@(12,12,56,56,180,90),@(188,12,56,56,270,90),@(188,188,56,56,0,90),@(12,188,56,56,90,90))) {
    $shape.AddArc([single]$arc[0],[single]$arc[1],[single]$arc[2],[single]$arc[3],[single]$arc[4],[single]$arc[5])
}
$shape.CloseFigure()
$blue = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(54,105,246))
$graphics.FillPath($blue,$shape)
$pen = [Drawing.Pen]::new([Drawing.Color]::White,13)
$pen.StartCap = [Drawing.Drawing2D.LineCap]::Round
$pen.EndCap = [Drawing.Drawing2D.LineCap]::Round
$graphics.DrawLine($pen,128,190,128,65)
$graphics.DrawLine($pen,128,143,85,116)
$graphics.DrawLine($pen,85,116,85,89)
$graphics.DrawLine($pen,128,119,172,95)
$graphics.DrawLine($pen,172,95,172,76)
$graphics.FillEllipse([Drawing.Brushes]::White,110,173,36,36)
$graphics.FillEllipse([Drawing.Brushes]::White,72,66,26,26)
$graphics.FillRectangle([Drawing.Brushes]::White,160,54,25,25)
$graphics.FillPolygon([Drawing.Brushes]::White,[Drawing.Point[]]@([Drawing.Point]::new(128,42),[Drawing.Point]::new(107,72),[Drawing.Point]::new(149,72)))
$png = [IO.MemoryStream]::new()
$bitmap.Save($png,[Drawing.Imaging.ImageFormat]::Png)
$iconFile = [IO.File]::Create($iconPath)
$writer = [IO.BinaryWriter]::new($iconFile)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]1)
    $writer.Write([byte]0); $writer.Write([byte]0); $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]$png.Length); $writer.Write([uint32]22)
    $writer.Write($png.ToArray())
} finally {
    $writer.Dispose(); $png.Dispose(); $pen.Dispose(); $blue.Dispose(); $shape.Dispose(); $graphics.Dispose(); $bitmap.Dispose()
}

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The .NET Framework 4.x C# compiler is required to build.' }
$outputExe = Join-Path $OutputDirectory 'USB串口驱动一键安装.exe'
$versionSource = Join-Path $buildDirectory 'Version.g.cs'
[IO.File]::WriteAllText($versionSource, ('[assembly: System.Reflection.AssemblyVersion("' + $releaseVersion + '.0")]' + [Environment]::NewLine + '[assembly: System.Reflection.AssemblyFileVersion("' + $releaseVersion + '.0")]' + [Environment]::NewLine + '[assembly: System.Reflection.AssemblyInformationalVersion("' + $releaseVersion + '")]'), $utf8)
$versionManifest = Join-Path $buildDirectory 'app.manifest'
[IO.File]::WriteAllText($versionManifest, [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'app.manifest')).Replace('version="1.0.0.0" name=', ('version="' + $releaseVersion + '.0" name=')), $utf8)
$compilerArguments = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/utf8output', '/codepage:65001', '/warnaserror+',
    ('/out:' + $outputExe),
    ('/win32manifest:' + $versionManifest),
    ('/win32icon:' + $iconPath),
    ('/resource:' + $iconPath + ',app.ico'),
    ('/resource:' + $zipPath + ',payload.zip'),
    ('/resource:' + $manifestPath + ',payload.sha256'),
    ('/resource:' + $catalogPath + ',catalog.json'),
    ('/resource:' + (Join-Path $PSScriptRoot 'version.json') + ',version.json'),
    ('/resource:' + (Join-Path $PSScriptRoot 'Installer.xaml') + ',Installer.xaml'),
    ('/resource:' + (Join-Path $PSScriptRoot 'UpdateWindow.xaml') + ',UpdateWindow.xaml'),
    ('/reference:' + (Join-Path $framework 'System.Net.Http.dll')),
    ('/reference:' + (Join-Path $framework 'System.IO.Compression.dll')),
    ('/reference:' + (Join-Path $framework 'WPF\WindowsBase.dll')),
    ('/reference:' + (Join-Path $framework 'System.Xaml.dll')),
    ('/reference:' + (Join-Path $framework 'System.Web.Extensions.dll')),
    ('/reference:' + (Join-Path $framework 'WPF\PresentationCore.dll')),
    ('/reference:' + (Join-Path $framework 'WPF\PresentationFramework.dll')),
    $versionSource
)
$compilerArguments += @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { $_.FullName })
& $compiler @compilerArguments
if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $LASTEXITCODE" }
$versionedExe = Join-Path $OutputDirectory ('USBSerialDriverSetup-v' + $releaseVersion + '.exe')
Copy-Item -LiteralPath $outputExe -Destination $versionedExe -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '使用说明.txt') -Destination (Join-Path $OutputDirectory '驱动安装使用说明.txt') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '使用说明.txt') -Destination (Join-Path $OutputDirectory 'USAGE.zh-CN.txt') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs\USAGE.en.md') -Destination (Join-Path $OutputDirectory 'USAGE.en.md') -Force
$packagedUsage = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'docs\USAGE.md')).Replace('../使用说明.txt', 'USAGE.zh-CN.txt')
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'USAGE.md'), $packagedUsage, $utf8)
Copy-Item -LiteralPath $manifestPath -Destination (Join-Path $OutputDirectory 'driver-files.sha256') -Force
$exeHash = (Get-FileHash -LiteralPath $outputExe -Algorithm SHA256).Hash
[IO.File]::WriteAllText((Join-Path $OutputDirectory '驱动安装包_SHA256.txt'), $exeHash + '  ' + [IO.Path]::GetFileName($outputExe) + [Environment]::NewLine, $utf8)
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'SHA256SUMS.txt'), $exeHash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($versionedExe) + [Environment]::NewLine, $utf8)
$releaseInfo = [ordered]@{
    version = $releaseVersion
    releaseDate = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'version.json') -Encoding UTF8 -Raw | ConvertFrom-Json).releaseDate
    fileName = [IO.Path]::GetFileName($versionedExe)
    sha256 = $exeHash.ToLowerInvariant()
    sizeBytes = (Get-Item -LiteralPath $versionedExe).Length
    sourceCommit = $env:GITHUB_SHA
    embeddedFiles = $files.Count
    originalVendorFiles = $files.Count - 1
    sourceChecks = @('original SHA256 manifest', 'vendor CAT and EXE Authenticode signatures')
    driverManifest = 'driver-files.sha256'
    verificationReport = 'verification-report.txt'
    channel = $releaseMetadata.channel
    packages = @($catalog | Select-Object Id,Brand,Name,Version)
    physicalDeviceInstallationTested = $false
}
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'release-info.json'), ($releaseInfo | ConvertTo-Json -Depth 5), $utf8)
[pscustomobject]@{ Version = $releaseVersion; EXE = $outputExe; SizeMB = [math]::Round((Get-Item -LiteralPath $outputExe).Length / 1MB,2); EmbeddedFiles = $files.Count; SHA256 = $exeHash } | Format-List
