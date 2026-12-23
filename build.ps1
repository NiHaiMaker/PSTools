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
        $seen = @{}
        foreach ($file in $manifest.files) {
            # 只接受相对路径，拒绝重复文件、个人配置和素材。
            if ($file -isnot [string] -or !$file.Length -or $file -match '[\\:*?"<>|\x00-\x1f]|^/|//|/$|[ .](/|$)' -or
                $file -match '(^|/)(options|current)\.txt$|\.(psd|psb|atn|zip|png|jpe?g|pdb)$' -or $seen.ContainsKey($file)) {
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
        }
    }
}

$catalog = @(Get-PSToolsCatalog -SelectedId $Tool)
if (!$catalog.Count) { throw "No matching tools. Check the directory names or run .\build.ps1 -List." }
if ($List) { $catalog | Select-Object Id, Name, Version; return }
$package = if ($Tool) { $catalog[0].Id } else { 'PSTools' }

$dist = Join-Path $PSScriptRoot 'dist'
$entries = [ordered]@{}
foreach ($module in $catalog) {
    $dir = $module.Directory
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
