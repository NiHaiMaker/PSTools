# 先构建全集。只在本次创建的临时目录中生成合成 PSD 和导出结果。
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Drawing
$dist = Join-Path $PSScriptRoot '../dist'
$suite = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$dist/PSTools.exe"))
$export = $suite.GetType('FastExport', $true).GetMethod('Export')
$helpers = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$PSScriptRoot/../obj/PSTools/PsdReaderTests.exe"))
$writer = $helpers.GetType('PsdReaderTests', $true)
$fixture = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'PSTools-export-' + [guid]::NewGuid().ToString('N'))
$source = [IO.Path]::Combine($fixture,'测试文件.psd')
$dest = [IO.Path]::Combine($fixture,'输出')
$old = [IO.Path]::Combine($dest,'图层_2.png')
$new = [IO.Path]::Combine($dest,'新增.png')
$other = [IO.Path]::Combine($dest,'保留.png')

function Assert-Export($ok, [string]$message) {
    if (!$ok) { throw "FAILED: $message" }
    Write-Host "PASS: $message"
}

function New-ExportFixture {
    # 复用构建中已编译的测试辅助类。文件内自底向上排列，两个同名层用不同颜色验证次序。
    $layer = $writer.GetNestedType('Layer', [Reflection.BindingFlags]::NonPublic)
    $items = [Array]::CreateInstance($layer, 3)
    $names = @('新增','图层','图层')
    for ($i=0; $i -lt $items.Length; $i++) {
        $items[$i] = [Activator]::CreateInstance($layer, [object[]]@($names[$i]))
        $items[$i].Red[2] = 30 + $i
    }
    $writer.GetMethod('WritePsd', [Reflection.BindingFlags]'Static,NonPublic').Invoke($null, @($source,$items))
    [IO.File]::WriteAllText($old,'old')
    [IO.File]::WriteAllText($other,'other')
}

function Invoke-Export([bool]$createFolder, $confirm, [string]$folder=$dest) {
    $report = [Action[string]]{ param($status) }
    $export.Invoke($null, @($source,0,'',0,$false,$false,$report,0,0,0,$folder,$createFolder,$confirm))
}

function Assert-PngSet([string]$directory) {
    $expected = @{ '图层.png'=32; '图层_2.png'=31; '新增.png'=30 }
    foreach ($entry in $expected.GetEnumerator()) {
        $image = [Drawing.Bitmap]::new([IO.Path]::Combine($directory,$entry.Key))
        try {
            Assert-Export ($image.GetPixel(0,0).R -eq $entry.Value) "Layer mapped to $($entry.Key)"
        } finally { $image.Dispose() }
    }
}

[IO.Directory]::CreateDirectory($dest) | Out-Null
try {
    New-ExportFixture
    $plan = @{ choice=0; calls=0 }
    $callbackType = $export.GetParameters()[12].ParameterType
    $confirm = {
        param($directory,$files)
        $plan.calls++
        if ($directory -ne $dest -or ($files -join ',') -cne '图层_2.png') { throw 'Unexpected conflicts' }
        return $plan.choice
    } -as $callbackType
    $empty = [IO.Path]::Combine($fixture,'另一个目录')
    $rejected = $false
    try { $null = Invoke-Export $false $confirm $empty }
    catch { $rejected = $_.Exception.GetBaseException() -is [IO.DirectoryNotFoundException] }
    Assert-Export ($rejected -and ![IO.Directory]::Exists($empty)) 'Missing output root is rejected'
    [IO.Directory]::CreateDirectory($empty) | Out-Null
    Assert-Export ((Invoke-Export $false $confirm $empty) -eq $empty -and $plan.calls -eq 0) 'No conflict writes directly without prompt'
    Assert-PngSet $empty

    Assert-Export ($null -eq (Invoke-Export $false $null)) 'Conflict without approval cancels'
    Assert-Export ($null -eq (Invoke-Export $false $confirm)) 'Explicit cancel returns null'
    Assert-Export ($plan.calls -eq 1 -and [IO.Directory]::GetFileSystemEntries($dest).Length -eq 2 -and
        [IO.File]::ReadAllText($old) -ceq 'old') 'Cancel writes no layers or directories'

    $plan.choice = 2
    $alternate = Invoke-Export $false $confirm
    Assert-Export ($plan.calls -eq 2 -and [IO.Path]::GetDirectoryName($alternate) -eq $dest -and
        [IO.File]::ReadAllText($old) -ceq 'old' -and ![IO.File]::Exists($new)) 'Conflict redirect keeps original folder intact'
    Assert-PngSet $alternate
    $auto = Invoke-Export $true $confirm
    Assert-Export ($auto -ne $alternate -and [IO.Path]::GetDirectoryName($auto) -eq $dest -and
        $plan.calls -eq 2) 'Auto folder is unique and needs no confirmation'
    Assert-PngSet $auto

    $plan.choice = 1
    $direct = Invoke-Export $false $confirm
    Assert-Export ($direct -eq $dest -and $plan.calls -eq 3) 'Approved batch uses selected folder'
    Assert-PngSet $direct
    Assert-Export ([IO.File]::ReadAllText($other) -ceq 'other') 'Unrelated file is untouched'

    # 在确认回调里模拟另一个进程创建原先不存在的同名文件。
    [IO.File]::Delete($new)
    $race = {
        param($directory,$files)
        if ($files -contains '新增.png') { throw 'Late file was present before confirmation' }
        [IO.File]::WriteAllText($new,'late')
        return 1
    } -as $callbackType
    try { $null = Invoke-Export $false $race }
    catch { if ($_.Exception.GetBaseException() -isnot [IO.IOException]) { throw } }
    Assert-Export ([IO.File]::ReadAllText($new) -ceq 'late') 'Late collision is never overwritten'
    Assert-Export ([IO.Directory]::GetFiles($dest,'*.tmp').Length -eq 0) 'No temporary PNG left after collision'
} finally {
    if ((Resolve-Path -LiteralPath $fixture).Path -eq $fixture -and
        (Split-Path $fixture -Leaf) -match '^PSTools-export-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $fixture -Recurse -Force
    }
}
