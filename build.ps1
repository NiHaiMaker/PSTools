# Windows PowerShell 5.1 / PowerShell 7
[CmdletBinding(DefaultParameterSetName = 'Build')]
param(
    [Parameter(ParameterSetName = 'Build')][ValidateNotNullOrEmpty()][string]$Tool,
    [Parameter(ParameterSetName = 'List')][switch]$List
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# 每个 <Id>-Windows 目录对应一个独立的工具。目录名同时决定 ZIP 中的根目录。
function Get-PSToolsCatalog([string]$SelectedId) {
    $dirs = Get-ChildItem -LiteralPath $PSScriptRoot -Directory -Filter '*-Windows' | Sort-Object Name
    $ids = @{}
    $entries = @{}
    foreach ($dir in $dirs) {
        $id = $dir.Name -replace '-Windows$', ''
        if ($SelectedId -and $SelectedId -ne $id) { continue }
        if ($id -notmatch '^[A-Za-z][A-Za-z0-9-]*$' -or $id -eq 'PSTools' -or $ids.ContainsKey($id)) {
            throw "Invalid or duplicate tool ID: $id"
        }
        $ids[$id] = $true
        if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unsupported tool link: $id" }
        $manifest = Get-Content -LiteralPath (Join-Path $dir.FullName 'tool.json') -Encoding UTF8 -Raw | ConvertFrom-Json
        if ([string]::IsNullOrWhiteSpace($manifest.name) -or $manifest.version -notmatch '^\d+\.\d+\.\d+$' -or
            $manifest.files -isnot [array] -or !$manifest.files.Count) {
            throw "Invalid tool.json in $id"
        }
        if ($manifest.panel -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$' -or
            $manifest.entry -notmatch '^[A-Za-z][A-Za-z0-9-]*\.exe$' -or $manifest.entry -eq 'PSTools.exe' -or
            [string]::IsNullOrWhiteSpace($manifest.description)) { throw "Invalid UI metadata for $id" }
        if ($entries.ContainsKey($manifest.entry)) { throw "Duplicate single-tool executable: $($manifest.entry)" }
        $entries[$manifest.entry] = $true
        $seen = @{}
        foreach ($file in $manifest.files) {
            # 只接受相对路径，拒绝重复文件、个人配置和素材。
            if ($file -isnot [string] -or !$file.Length -or $file -match '[\\:*?"<>|\x00-\x1f]|^/|//|/$|[ .](/|$)' -or
                $file -match '(^|/)(options|current|recent)\.txt$|\.(psd|psb|jsx|jsxbin|exe|dll|atn|zip|png|jpe?g|pdb)$' -or $seen.ContainsKey($file)) {
                throw "Invalid package entry in $id - $file"
            }
            $seen[$file] = $true
        }
        [pscustomobject]@{
            Id = $id
            Name = $manifest.name
            Version = $manifest.version
            Directory = $dir
            Files = $manifest.files
            Panel = $manifest.panel
            Description = $manifest.description
            Entry = $manifest.entry
            Order = [int]$manifest.order
        }
    }
}

$catalog = @(Get-PSToolsCatalog -SelectedId $Tool | Sort-Object Order,Id)
if (!$catalog.Count) { throw "No matching tools. Check the directory names or run .\build.ps1 -List." }
if ($List) { $catalog | Select-Object Id, Name, Version; return }
$package = if ($Tool) { $catalog[0].Id } else { 'PSTools' }

# 根脚本按清单生成强类型面板注册表。运行时不扫描或执行外部脚本。
function ConvertTo-CSharpString([string]$Value) {
    if ($Value -match '[\x00-\x1f\u0085\u2028\u2029]') { throw 'Control character in tool metadata.' }
    return '@"' + $Value.Replace('"','""') + '"'
}

$dist = Join-Path $PSScriptRoot 'dist'
$work = Join-Path $dist $package
[IO.Directory]::CreateDirectory($work) | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$reader = Join-Path $PSScriptRoot 'Shared\PsdReader.cs'
$test = Join-Path $work 'PsdReaderTests.exe'
& $csc /nologo /optimize+ /platform:x64 /target:exe "/out:$test" $reader "$PSScriptRoot\tests\PsdReaderTests.cs"
if ($LASTEXITCODE) { throw 'Could not compile PSD reader tests.' }
& $test
if ($LASTEXITCODE) { throw 'PSD reader tests failed.' }


$entries = [ordered]@{}
$sources = @($reader, (Join-Path $PSScriptRoot 'Shared\Shell.cs'))
$lines = @('internal static class Catalog { internal static readonly ToolSpec[] All = new ToolSpec[] {')
$panels = @{}
foreach ($module in $catalog) {
    $dir = $module.Directory
    if ($panels.ContainsKey($module.Panel)) { throw "Duplicate panel $($module.Panel)" }
    $panels[$module.Panel] = $true
    $metadata = @($module.Id, $module.Name, $module.Version, $module.Description) | ForEach-Object { ConvertTo-CSharpString $_ }
    $lines += "new ToolSpec($($metadata -join ', '), c => new $($module.Panel)(c)),"
    $sources += @(Get-ChildItem -LiteralPath "$($dir.FullName)\Source" -File -Filter '*.cs' | ForEach-Object FullName)

    Write-Host "Building $($module.Id) $($module.Version)"
    $out = Join-Path $dist $module.Id
    [IO.Directory]::CreateDirectory($out) | Out-Null
    $build = Join-Path $dir.FullName 'build.ps1'
    if (Test-Path -LiteralPath $build -PathType Leaf) {
        & $build -OutputDirectory $out
        if (!$?) { throw "Build failed: $($module.Id)" }
    }
    foreach ($file in $module.Files) {
        $path = $dir.FullName
        foreach ($part in $file.Split('/')) {
            $path = Join-Path $path $part
            if ([IO.File]::Exists($path) -or [IO.Directory]::Exists($path)) {
                if (([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint)) {
                    throw "Unsupported package link: $path"
                }
            }
        }
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing package file: $path" }
        $entries.Add("$($dir.Name)/$file", $path)
    }
}

$lines += '}; }'
$registry = Join-Path $work 'Catalog.cs'
$lines | Set-Content -LiteralPath $registry -Encoding UTF8
$name = if ($Tool) { $catalog[0].Entry } else { 'PSTools.exe' }
$exe = Join-Path $dist $name
& $csc /nologo /optimize+ /platform:x64 /target:winexe /codepage:65001 "/out:$exe" $registry @sources
if ($LASTEXITCODE) { throw "Could not compile $name" }
$entries.Add($name, $exe)

# 先完成全部构建和检查。临时 ZIP 写入成功后再替换同名包。
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $dist "$package-Windows-x64.zip"
$tmp = Join-Path $dist ([IO.Path]::GetRandomFileName())
try {
    $archive = [IO.Compression.ZipFile]::Open($tmp, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $entries.GetEnumerator()) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $entry.Value, $entry.Key) | Out-Null
        }
    } finally { $archive.Dispose() }
    Move-Item -LiteralPath $tmp -Destination $zip -Force
} finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp }
}
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $([IO.Path]::GetFileName($zip))" | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
Write-Host "$zip  SHA256 $hash"
