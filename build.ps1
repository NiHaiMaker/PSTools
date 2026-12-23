# Run from a 64-bit Windows installation with .NET Framework 4.8.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$tool = 'PsdItemExport-Windows'
$src = Join-Path $PSScriptRoot $tool
$dist = Join-Path $PSScriptRoot 'dist'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Missing .NET Framework x64 compiler.' }
[IO.Directory]::CreateDirectory($dist) | Out-Null

& $csc /nologo /optimize+ /platform:x64 /target:exe "/out:$dist\PsdReaderTests.exe" "$src\Source\PsdReader.cs" "$PSScriptRoot\tests\PsdReaderTests.cs"
if ($LASTEXITCODE) { throw 'Could not compile tests.' }
& "$dist\PsdReaderTests.exe"
if ($LASTEXITCODE) { throw 'PSD reader tests failed.' }

& "$src\Source\build.cmd"
if ($LASTEXITCODE) { throw 'Could not compile ItemExport.exe.' }

# Keep local settings, artwork and generated actions out of the distribution.
$files = @(
    '安装到Photoshop.jsx', '使用说明.txt', 'Launch.jsx', 'ItemExport.exe',
    'Source/build.cmd', 'Source/FastExport.cs', 'Source/PsdReader.cs'
)
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $dist 'PSTools-Windows-x64.zip'
$tmp = Join-Path $dist ([IO.Path]::GetRandomFileName())
try {
    $archive = [IO.Compression.ZipFile]::Open($tmp, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($relative in $files) {
            $path = Join-Path $src $relative
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $path, "$tool/$relative") | Out-Null
        }
    } finally { $archive.Dispose() }
    Move-Item -LiteralPath $tmp -Destination $zip -Force
} finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp }
}
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  PSTools-Windows-x64.zip" | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
Write-Host "$zip  SHA256 $hash"
