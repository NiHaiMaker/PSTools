# 在隔离目录中模拟两个工具，不修改实际发布目录。
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('PSTools-test-' + [guid]::NewGuid().ToString('N'))
$entry = Join-Path $fixture 'build.ps1'
$full = Join-Path $fixture 'dist/PSTools-Windows-x64.zip'
$single = Join-Path $fixture 'dist/Alpha-Windows-x64.zip'

function Assert-Result($ok, $description) {
    if (!$ok) { throw "FAILED: $description" }
    Write-Host "PASS: $description"
}

function Set-ToolFiles([string]$id, [string[]]$files) {
    @{ name = $id; version = '1.0.0'; files = $files; order = 10; panel = "${id}Panel"; entry = "$id.exe"; description = "Tool $id" } | ConvertTo-Json |
        Set-Content -LiteralPath "$fixture/$id-Windows/tool.json" -Encoding UTF8
}

function Test-Package($path, $expected) {
    $archive = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        $actual = @($archive.Entries | ForEach-Object { $_.FullName })
        Assert-Result (($actual -join ',') -ceq ($expected -join ',')) "Exact ZIP entries for $([IO.Path]::GetFileName($path))"
    } finally { $archive.Dispose() }
    $hash = (Get-FileHash -LiteralPath $path).Hash
    Assert-Result ((Get-Content -LiteralPath "$path.sha256") -eq "$hash  $([IO.Path]::GetFileName($path))") 'Checksum and filename'
}

function Test-RejectedBuild([string]$message) {
    $caught = $null
    try { & $entry } catch { $caught = $_.Exception.Message }
    Assert-Result ($caught -like "*$message*") "Reject $message"
    Assert-Result ((Get-FileHash -LiteralPath $full).Hash -eq $baseline) 'Retain previous suite'
}

[IO.Directory]::CreateDirectory($fixture) | Out-Null
try {
    Copy-Item -LiteralPath "$PSScriptRoot/../build.ps1" -Destination $entry
    [IO.Directory]::CreateDirectory("$fixture/tests") | Out-Null
    Copy-Item -LiteralPath "$PSScriptRoot/../Shared" -Destination $fixture -Recurse
    Copy-Item -LiteralPath "$PSScriptRoot/PsdReaderTests.cs" -Destination "$fixture/tests"
    foreach ($id in @('Beta','Alpha')) {
        $dir = Join-Path $fixture "$id-Windows"
        [IO.Directory]::CreateDirectory("$dir/Source") | Out-Null
        Set-Content -LiteralPath "$dir/Source/Panel.cs" -Value "class ${id}Panel : System.Windows.Forms.UserControl { public ${id}Panel(ToolContext c) {} }" -Encoding UTF8
        Set-Content -LiteralPath "$dir/Guide.txt" -Value "// $id"
        Set-Content -LiteralPath "$dir/options.txt" -Value 'ignored'
    }
    Set-ToolFiles Alpha @('Guide.txt')
    Set-ToolFiles Beta @('Guide.txt','generated.txt')
    $hook = "$fixture/Beta-Windows/build.ps1"
    Set-Content -LiteralPath $hook -Value 'param($OutputDirectory) Set-Content -LiteralPath "$PSScriptRoot/generated.txt" -Value "built"'
    $ids = @(& $entry -List | ForEach-Object { $_.Id })
    Assert-Result (($ids -join ',') -ceq 'Alpha,Beta') 'Stable discovery order'
    & $entry
    Test-Package $full @('Alpha-Windows/Guide.txt','Beta-Windows/Guide.txt','Beta-Windows/generated.txt','PSTools.exe')
    $baseline = (Get-FileHash -LiteralPath $full).Hash
    Set-Content -LiteralPath $hook -Value 'throw "Module test failure"'
    & $entry -Tool Alpha
    Test-Package $single @('Alpha-Windows/Guide.txt','Alpha.exe')
    Assert-Result ((Get-FileHash -LiteralPath $full).Hash -eq $baseline) 'Single tool leaves suite untouched'
    Test-RejectedBuild 'Module test failure'
    Remove-Item -LiteralPath $hook
    Set-ToolFiles Beta @('missing.txt')
    Test-RejectedBuild 'Missing package file'
    foreach ($file in @('options.txt','current.txt','photo.psd','action.atn','Launch.jsx','preview.jsxbin','file.exe','recent.txt','../build.ps1','sub/../bad','C:/bad','./bad','GUIDE.txt')) {
        Set-ToolFiles Beta @('Guide.txt',$file)
        Test-RejectedBuild 'Invalid package entry'
    }
    & $entry -Tool Alpha
    Test-Package $single @('Alpha-Windows/Guide.txt','Alpha.exe')
} finally {
    $resolved = (Resolve-Path -LiteralPath $fixture).Path
    if ($resolved -eq $fixture -and (Split-Path $resolved -Leaf) -match '^PSTools-test-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
