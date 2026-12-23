# 在隔离目录中模拟两个工具，不修改实际发布目录。
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Windows.Forms
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('PSTools-test-' + [guid]::NewGuid().ToString('N'))
$entry = Join-Path $fixture 'build.ps1'
$full = Join-Path $fixture 'dist/PSTools.exe'
$single = Join-Path $fixture 'obj/standalone/Alpha.exe'

function Assert-Result($ok, $description) {
    if (!$ok) { throw "FAILED: $description" }
    Write-Host "PASS: $description"
}

function Set-ToolFiles([string]$id, [string[]]$files) {
    @{ name = $id; version = '1.0.0'; files = $files; order = 10; panel = "${id}Panel"; entry = "$id.exe"; description = "Tool $id" } | ConvertTo-Json |
        Set-Content -LiteralPath "$fixture/$id-Windows/tool.json" -Encoding UTF8
}

function Assert-OnlySuite {
    $outputs = @([IO.Directory]::GetFileSystemEntries((Join-Path $fixture 'dist')))
    Assert-Result ($outputs.Count -eq 1 -and $outputs[0] -eq $full -and [IO.File]::Exists($full)) 'dist contains only PSTools.exe'
}

function Test-Executable([string]$path, [string[]]$expected) {
    Assert-OnlySuite
    $name = [IO.Path]::GetFileName($path)
    # 从字节加载，不占用后续编译或清理时需要替换的文件。
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($path))
    $actual = @($assembly.GetManifestResourceNames() | Sort-Object)
    Assert-Result (($actual -join '|') -ceq (($expected | Sort-Object) -join '|')) "Exact resource names in $name"
    foreach ($key in $expected) {
        $stream = $assembly.GetManifestResourceStream($key)
        $buffer = [IO.MemoryStream]::new()
        try {
            $stream.CopyTo($buffer)
            $source = [IO.File]::ReadAllBytes((Join-Path $fixture $key))
            Assert-Result ([Convert]::ToBase64String($buffer.ToArray()) -ceq [Convert]::ToBase64String($source)) "Embedded bytes of $key"
        } finally {
            $buffer.Dispose()
            $stream.Dispose()
        }
    }
    Assert-Result ($null -ne $assembly.GetType('AlphaPanel')) "Alpha included in $name"
    Assert-Result (($null -ne $assembly.GetType('BetaPanel')) -eq ($path -eq $full)) "Beta only included in suite ($name)"
}

function Test-RejectedBuild([string]$message) {
    $caught = $null
    try { & $entry } catch { $caught = $_.Exception.Message }
    Assert-Result ($caught -like "*$message*") "Reject $message"
    Assert-OnlySuite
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
    Test-Executable $full @('Alpha-Windows/Guide.txt','Beta-Windows/Guide.txt','Beta-Windows/generated.txt')
    $baseline = (Get-FileHash -LiteralPath $full).Hash
    Set-Content -LiteralPath $hook -Value 'throw "Module test failure"'
    & $entry -Tool Alpha
    Test-Executable $single @('Alpha-Windows/Guide.txt')
    Assert-Result ((Get-FileHash -LiteralPath $full).Hash -eq $baseline) 'Single tool leaves suite untouched'
    Test-RejectedBuild 'Module test failure'
    Remove-Item -LiteralPath $hook
    Set-ToolFiles Beta @('missing.txt')
    Test-RejectedBuild 'Missing package file'
    foreach ($file in @('options.txt','presets.txt','current.txt','photo.psd','action.atn','Launch.jsx','preview.jsxbin','file.exe','recent.txt','../build.ps1','sub/../bad','C:/bad','./bad','GUIDE.txt')) {
        Set-ToolFiles Beta @('Guide.txt',$file)
        Test-RejectedBuild 'Invalid package entry'
    }
    & $entry -Tool Alpha
    Test-Executable $single @('Alpha-Windows/Guide.txt')
} finally {
    $resolved = (Resolve-Path -LiteralPath $fixture).Path
    if ($resolved -eq $fixture -and (Split-Path $resolved -Leaf) -match '^PSTools-test-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
