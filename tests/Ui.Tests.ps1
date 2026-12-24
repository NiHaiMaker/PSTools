# 先运行根目录 build.ps1，再用 powershell.exe -NoProfile -STA -File .\tests\Ui.Tests.ps1。
# 只验证工具切换和本地图层预览及临时试导出。
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') { throw 'Run this script with -STA.' }
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

function Assert-UiResult($ok, [string]$description) {
    if (!$ok) { throw "FAILED: $description" }
    Write-Host "PASS: $description"
}

function Assert-ExportLayout($window) {
    $preset = $window.Controls.Find('PresetList', $true)[0]
    Assert-UiResult ($preset.DropDownWidth -eq $preset.Width) "Preset dropdown matches the field width at $($window.Size)"
    $canvas = $window.Controls.Find('UseCanvas', $true)[0]
    $widthBox = $window.Controls.Find('CanvasWidthIncrease', $true)[0].Parent
    Assert-UiResult ($canvas.Right -lt $widthBox.Left -and $canvas.Top -eq $widthBox.Top) "Canvas switch clears the width field at $($window.Size)"
    $toggle = $window.Controls.Find('UsePadding', $true)[0]
    $box = $window.Controls.Find('PaddingWidthIncrease', $true)[0].Parent
    $fit = $window.Controls.Find('CanvasFit', $true)[0]
    Assert-UiResult ($toggle.Top -eq $box.Top -and $toggle.Bottom -eq $box.Bottom -and
        $box.Top -eq $fit.Top) "Padding switch, input and canvas fit align at $($window.Size)"
}

function Get-VisibleChild($parent, [type]$kind) {
    foreach ($control in $parent.Controls) {
        if (!$control.Visible) { continue }
        if ($control -is $kind) { return $control }
        $match = Get-VisibleChild $control $kind
        if ($null -ne $match) { return $match }
    }
}

function Select-UiTool($window, [string]$id) {
    $buttons = $window.Controls.Find($id, $true)
    Assert-UiResult ($buttons.Count -eq 1 -and $buttons[0].CanSelect) "Tool available: $id"
    $buttons[0].PerformClick()
    [Windows.Forms.Application]::DoEvents()
}

# 模态窗口有自己的消息循环。在 UI 线程用 C# 定时器处理，避免 PowerShell 回调重入。
if (!('PSToolsTests.ConflictProbe' -as [type])) {
    Add-Type -ReferencedAssemblies System.Windows.Forms,System.Drawing -TypeDefinition @'
using System;
using System.Windows.Forms;
namespace PSToolsTests {
    public sealed class ConflictProbe : IDisposable {
        readonly Timer timer = new Timer { Interval = 30 };
        public string Error;
        public bool Clicked;

        public ConflictProbe(Form owner, string action) {
            var deadline = DateTime.UtcNow.AddSeconds(40);
            timer.Tick += delegate {
                foreach (Form dialog in owner.OwnedForms) {
                    if (dialog.Name != "ExportConflict" || !dialog.Modal || !dialog.Visible) continue;
                    try {
                        if (String.IsNullOrEmpty(action)) throw new Exception("Unexpected conflict prompt");
                        if (DateTime.UtcNow > deadline) throw new Exception("Conflict dialog did not close");
                        if (Clicked) return;
                        var list = (ListBox)dialog.Controls["Conflicts"];
                        if (list.Items.Count != 1 || list.GetItemText(list.Items[0]) != "A.png")
                            throw new Exception("Expected only A.png in the conflict list");
                        var cancel = (Button)dialog.Controls["CancelExport"];
                        if (cancel == null || dialog.AcceptButton != cancel || dialog.CancelButton != cancel)
                            throw new Exception("Enter and Escape must cancel by default");
                        var button = (Button)dialog.Controls[action];
                        if (!button.CanSelect) throw new Exception("Unavailable action: " + action);
                        Clicked = true;
                        button.PerformClick();
                    } catch (Exception ex) {
                        Error = ex.Message;
                        dialog.DialogResult = DialogResult.Cancel;
                    }
                    return;
                }
            };
            timer.Start();
        }

        public void Dispose() { timer.Dispose(); }
    }
}
'@
}

function Invoke-Trial([string]$action = '') {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $probe = [PSToolsTests.ConflictProbe]::new($window, $action)
    try {
        $trial.PerformClick()
        while ((!$trial.Enabled -or !$choose.Enabled) -and $watch.Elapsed.TotalSeconds -lt 45) {
            [Windows.Forms.Application]::DoEvents()
            Start-Sleep -Milliseconds 10
        }
    } finally { $probe.Dispose() }
    if ($probe.Error) { throw $probe.Error }
    if ($action) { Assert-UiResult $probe.Clicked "Conflict prompt lists only A.png and allows $action" }
    Assert-UiResult ($trial.Enabled -and $choose.Enabled) 'Export releases the shared file selection'
}

function Get-FixtureContent([string]$file) {
    [Convert]::ToBase64String([IO.File]::ReadAllBytes($file))
}

function Get-FixtureSnapshot {
    (Get-ChildItem -LiteralPath $fixture -Recurse -Force | Sort-Object FullName | ForEach-Object {
        if ($_.PSIsContainer) { $_.FullName }
        else { $_.FullName + ':' + $_.LastWriteTimeUtc.Ticks + ':' + (Get-FixtureContent $_.FullName) }
    }) -join '|'
}

# 单图层 1 × 1 RGB 8 位 PSD，图层名 A。无需用户文件。
function New-SamplePsd([string]$file) {
    [byte[]]$data = @(
        56,66,80,83, 0,1, 0,0,0,0,0,0, 0,3, 0,0,0,1, 0,0,0,1, 0,8, 0,3,
        0,0,0,0, 0,0,0,0, 0,0,0,84, 0,0,0,76, 0,1,
        0,0,0,0, 0,0,0,0, 0,0,0,1, 0,0,0,1,
        0,3, 0,0,0,0,0,3, 0,1,0,0,0,3, 0,2,0,0,0,3,
        56,66,73,77,110,111,114,109, 255,0,0,0,
        0,0,0,12, 0,0,0,0, 0,0,0,0, 1,65,0,0,
        0,0,255, 0,0,64, 0,0,32, 0, 0,0,0,0, 0,0,255,64,32
    )
    [IO.File]::WriteAllBytes($file, $data)
}

$exe = Join-Path $PSScriptRoot '../dist/PSTools.exe'
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Build the full PSTools suite first.' }
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
$readHelp = $assembly.GetType('ToolsWindow', $true).GetMethod('ReadHelp', [Reflection.BindingFlags]'NonPublic,Static')
foreach ($id in 'PsdItemExport', 'LayerPreview') {
    $title = if ($id -eq 'PsdItemExport') { '物品快速导出' } else { '图层预览' }
    $helpText = $readHelp.Invoke($null, @($id))
    Assert-UiResult ($helpText.StartsWith($title) -and $helpText.Contains('PSD')) "Embedded UTF-8 help for $id"
}
$flags = [Reflection.BindingFlags]'NonPublic,Public,Instance'
$ctor = $assembly.GetType('ToolsWindow', $true).GetConstructor($flags, $null, [type[]]@([string],[string]), $null)
if (!$ctor) { throw 'Missing ToolsWindow(initial, dataRoot).' }
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('PSTools-ui-' + [guid]::NewGuid().ToString('N'))
$originalContext = [Threading.SynchronizationContext]::Current
$window = $null
[IO.Directory]::CreateDirectory($fixture) | Out-Null
try {
    $sample = Join-Path $fixture '示例 1.psd'
    New-SamplePsd $sample
    $window = $ctor.Invoke([object[]]@($null, $fixture.ToString()))
    $window.StartPosition = 'Manual'
    $window.Location = [Drawing.Point]::new(-30000, -30000)
    $window.ShowInTaskbar = $false
    $window.Opacity = 0
    # 此测试由 PowerShell 手工泵消息。让异步操作像 Application.Run 一样回到 STA 窗口线程。
    [Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Forms.WindowsFormsSynchronizationContext]::new())
    $window.Show()
    [Windows.Forms.Application]::DoEvents()

    Select-UiTool $window 'PsdItemExport'
    Assert-ExportLayout $window
    $versionLog = $window.Controls.Find('VersionLog', $true)[0]
    Assert-UiResult ($versionLog.Visible -and $versionLog.CanSelect) 'Version log entry is available'
    $appInfo = $assembly.GetType('AppInfo', $true)
    $version = $appInfo.GetField('Version').GetValue($null)
    Assert-UiResult ($version -ceq '0.0.1' -and $version -eq [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion -and
        $appInfo.GetField('ReleaseNotes').GetValue($null).StartsWith("PSTools v$version" + [Environment]::NewLine) -and
        $appInfo.GetField('UpdateChecksEnabled').GetValue($null)) 'Published EXE version matches the release notes and update checks are enabled'
    $number = Get-VisibleChild $window ([Windows.Forms.NumericUpDown])
    Assert-UiResult ($null -ne $number) 'Export parameters visible'
    $paddingSwitch = $window.Controls.Find('UsePadding', $true)[0]
    $paddingInput = $window.Controls.Find('PaddingWidth', $true)[0]
    Assert-UiResult (!$paddingSwitch.Checked -and !$paddingInput.Enabled) 'Padding is disabled in the built-in default'
    $paddingSwitch.Checked = $true
    [Windows.Forms.Application]::DoEvents()
    Assert-UiResult $paddingInput.Enabled 'Padding is an independently enabled feature'
    $strokeSwitch = $window.Controls.Find('UseStroke', $true)[0]
    $strokeSwitch.Checked = $true
    [Windows.Forms.Application]::DoEvents()
    $value = if ($number.Value -lt $number.Maximum) { $number.Value + 1 } else { $number.Value - 1 }
    $number.Value = $value

    $source = $window.Controls.Find('SourcePath', $true)[0]
    $choose = $window.Controls.Find('ChooseFile', $true)[0]
    $window.Size = $window.MinimumSize
    [Windows.Forms.Application]::DoEvents()
    $help = $window.Controls.Find('ToolHelp', $true)[0]
    Assert-UiResult ($help.CanSelect -and $help.Parent.ClientRectangle.Contains($help.Bounds) -and
        $help.AccessibleName -eq '物品快速导出使用说明') 'Export help is available at minimum size'
    Assert-UiResult ($choose.Visible -and $choose.Parent.ClientRectangle.Contains($choose.Bounds)) 'File button is in view at minimum width'
    Assert-UiResult ($choose.Left -gt $source.Parent.Right) 'File path does not cover the button'
    $inc = $window.Controls.Find('StrokeWidthIncrease', $true)[0]
    $dec = $window.Controls.Find('StrokeWidthDecrease', $true)[0]
    $inc.PerformClick()
    Assert-UiResult ($number.Value -eq $value + 1) 'Stroke increase button'
    $dec.PerformClick()
    Assert-UiResult ($number.Value -eq $value) 'Stroke decrease button'
    $window.Size = [Drawing.Size]::new(1460, 800)
    Assert-ExportLayout $window
    $window.Size = $window.MinimumSize
    [Windows.Forms.Application]::DoEvents()
    Assert-ExportLayout $window
    $all = $window.Controls.Find('ExportAll', $true)[0]
    $directory = $window.Controls.Find('OutputRoot', $true)[0].Parent.Parent
    Assert-UiResult ($all.Parent.ClientRectangle.Contains($all.Bounds) -and $all.Top -gt $directory.Bottom) 'Output and export actions fit after resizing'
    $data = [Windows.Forms.DataObject]::new()
    $data.SetData([Windows.Forms.DataFormats]::FileDrop, [string[]]@($sample))
    $drop = [Windows.Forms.DragEventArgs]::new($data, 0, 0, 0, 'Copy', 'Copy')
    [Windows.Forms.Control].GetMethod('OnDragDrop', $flags).Invoke($source, @($drop))
    Assert-UiResult ($source.Text -eq $sample) 'Shared path accepts dropped PSD'
    Assert-UiResult ([IO.File]::ReadAllText((Join-Path $fixture 'recent.txt')) -eq $sample) 'Isolated recent file'
    $shell = $assembly.GetType('ToolsWindow', $true)
    $pickerDirectory = $shell.GetMethod('GetSourcePickerDirectory', $flags).Invoke($window, $null)
    Assert-UiResult ($pickerDirectory -eq $fixture) 'PSD picker remembers the last source directory'

    Select-UiTool $window 'LayerPreview'
    Assert-UiResult ($help.AccessibleName -eq '图层预览使用说明') 'Help follows the selected tool'
    $list = Get-VisibleChild $window ([Windows.Forms.ListBox])
    Assert-UiResult ($null -ne $list -and !$number.Visible) 'Preview replaces export controls'
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($list.Items.Count -eq 0 -and $timer.Elapsed.TotalSeconds -lt 5) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 10
    }
    Assert-UiResult ($list.Items.Count -eq 1 -and $list.GetItemText($list.Items[0]) -eq 'A') 'Preview reads shared PSD'

    Select-UiTool $window 'PsdItemExport'
    $restored = Get-VisibleChild $window ([Windows.Forms.NumericUpDown])
    Assert-UiResult ($restored.Value -eq $value -and !$list.Visible) 'Export parameter survives switching'
    Assert-UiResult ($source.Visible -and $source.Text -eq $sample) 'Shared source remains visible'
    $trial = $window.Controls.Find('TrialExport', $true)[0]
    Assert-UiResult ($trial.CanSelect -and $trial.Parent.ClientRectangle.Contains($trial.Bounds)) 'Trial action is accessible at minimum size'
    $outputMode = $window.Controls.Find('OutputMode', $true)[0]
    Assert-UiResult ($outputMode.SelectedIndex -eq 0) 'Default mode writes directly to the selected directory'
    Assert-UiResult ($outputMode.Items.Contains('直接覆盖')) 'Direct overwrite mode is available'
    $original = Join-Path $fixture 'A.png'
    $sampleBytes = (Get-FixtureContent $sample)
    Invoke-Trial
    Assert-UiResult ([IO.File]::Exists($original) -and @(Get-ChildItem -LiteralPath $fixture -Recurse -Filter '*.png').Count -eq 1) 'First trial writes A.png beside the PSD'
    $originalBytes = (Get-FixtureContent $original)
    $unrelated = Join-Path $fixture 'unrelated.png'
    [IO.File]::Copy($original, $unrelated)
    $saved = [IO.File]::ReadAllLines((Join-Path $fixture 'PsdItemExport/options.txt'))
    Assert-UiResult ([int]$saved[0] -eq $value) 'Export parameters use isolated storage'

    # 原尺寸模式下，1 × 1 的不透明图层应独立占据偶数画布中心的一个像素。
    $window.Controls.Find('UseCanvas', $true)[0].Checked = $true
    $window.Controls.Find('UseStroke', $true)[0].Checked = $false
    $window.Controls.Find('CanvasWidth', $true)[0].Value = 24
    $window.Controls.Find('CanvasHeight', $true)[0].Value = 18
    $window.Controls.Find('CanvasFit', $true)[0].SelectedIndex = 2
    [Windows.Forms.Application]::DoEvents()
    $beforeCancel = Get-FixtureSnapshot
    Invoke-Trial 'CancelExport'
    Assert-UiResult ((Get-FixtureSnapshot) -ceq $beforeCancel) 'Cancel leaves all files and folders untouched'

    Invoke-Trial 'NewFolder'
    $second = @(Get-ChildItem -LiteralPath $fixture -Recurse -Filter 'A.png' |
        Where-Object { $_.FullName -ne $original })
    Assert-UiResult ($second.Count -eq 1 -and (Get-FixtureContent $original) -ceq $originalBytes) 'New folder keeps the previous PNG'
    Assert-UiResult ($outputMode.SelectedIndex -eq 0) 'One-time new folder keeps direct mode'
    $image = [Drawing.Bitmap]::new($second[0].FullName)
    try {
        Assert-UiResult ($image.Width -eq 24 -and $image.Height -eq 18) 'Custom canvas is 24 by 18'
        $visible = 0
        $centered = $false
        for ($y = 0; $y -lt $image.Height; $y++) {
            for ($x = 0; $x -lt $image.Width; $x++) {
                $pixel = $image.GetPixel($x, $y)
                if (!$pixel.A) { continue }
                $visible++
                $centered = ($x -in 11,12) -and ($y -in 8,9) -and ($pixel.A -eq 255)
            }
        }
        Assert-UiResult ($visible -eq 1 -and $centered) 'Original-size layer stays centered with transparent margins and no stroke'
    } finally { $image.Dispose() }

    $customBytes = (Get-FixtureContent $second[0].FullName)
    Invoke-Trial 'Overwrite'
    Assert-UiResult ($originalBytes -cne $customBytes -and (Get-FixtureContent $original) -ceq $customBytes) 'Overwrite replaces the exact original path'
    Assert-UiResult (@(Get-ChildItem -LiteralPath $fixture -Recurse -Filter 'A.png').Count -eq 2) 'Overwrite does not add another file'

    [IO.File]::Copy($unrelated, $original, $true)
    $outputMode.SelectedIndex = 2
    Invoke-Trial
    Assert-UiResult ((Get-FixtureContent $original) -ceq $customBytes -and
        (Get-FixtureContent $unrelated) -ceq $originalBytes) 'Direct overwrite replaces only matching PNGs without prompting'

    $outputMode.SelectedIndex = 1
    Invoke-Trial
    $copies = @(Get-ChildItem -LiteralPath $fixture -Recurse -Filter 'A.png')
    Assert-UiResult ($copies.Count -eq 3 -and @($copies | Where-Object { (Get-FixtureContent $_.FullName) -cne $customBytes }).Count -eq 0) 'Always-new mode creates a separate folder without prompting'
    Assert-UiResult ((Get-FixtureContent $sample) -ceq $sampleBytes -and
        (Get-FixtureContent $unrelated) -ceq $originalBytes) 'Original PSD and unrelated PNG remain intact'

    $updated = [IO.File]::ReadAllLines((Join-Path $fixture 'PsdItemExport/options.txt'))
    Assert-UiResult (($updated[0..3] -join '|') -ceq ($saved[0..3] -join '|')) 'Original four settings remain intact'
    $window.Dispose()
    $window = $ctor.Invoke([object[]]@($null, $fixture.ToString()))
    $window.StartPosition = 'Manual'
    $window.Location = [Drawing.Point]::new(-30000, -30000)
    $window.ShowInTaskbar = $false
    $window.Opacity = 0
    $window.Show()
    [Windows.Forms.Application]::DoEvents()
    Select-UiTool $window 'PsdItemExport'
    Assert-UiResult ($window.Controls.Find('OutputMode', $true)[0].SelectedIndex -eq 1) 'Always-new mode survives reopening'
    Assert-UiResult ($window.Controls.Find('UseCanvas', $true)[0].Checked -and
        !$window.Controls.Find('UseStroke', $true)[0].Checked) 'Canvas and stroke switches survive reopening'
    Assert-UiResult ($window.Controls.Find('CanvasWidth', $true)[0].Value -eq 24 -and
        $window.Controls.Find('CanvasHeight', $true)[0].Value -eq 18 -and
        $window.Controls.Find('CanvasFit', $true)[0].SelectedIndex -eq 2) 'Canvas dimensions and original-size mode survive reopening'

    # 通过目录选择器的确认入口测试，选完立即重开，中间不执行导出。
    $exportType = $assembly.GetType('ExportPanel', $true)
    $chooseOutput = $exportType.GetMethod('ChooseOutput', $flags)
    $getPickerPath = $exportType.GetMethod('GetPickerPath', $flags)
    $reopenExport = {
        $window.Dispose()
        $window = $ctor.Invoke([object[]]@($null, $fixture.ToString()))
        $window.StartPosition = 'Manual'
        $window.Location = [Drawing.Point]::new(-30000, -30000)
        $window.ShowInTaskbar = $false
        $window.Opacity = 0
        $window.Show()
        Select-UiTool $window 'PsdItemExport'
        $panel = Get-VisibleChild $window $exportType
        $output = $panel.Controls.Find('OutputRoot', $true)[0]
    }
    $firstDir = [IO.Directory]::CreateDirectory((Join-Path $fixture '导出 目录一'))
    $nextDir = [IO.Directory]::CreateDirectory((Join-Path $fixture '导出 目录二'))
    $panel = Get-VisibleChild $window $exportType
    $chooseOutput.Invoke($panel, @($firstDir.FullName.ToString()))
    . $reopenExport
    Assert-UiResult ($output.Text -eq $firstDir.FullName -and $getPickerPath.Invoke($panel, $null) -eq $firstDir.FullName) 'Remember folder before any export'
    $chooseOutput.Invoke($panel, @($nextDir.FullName.ToString()))
    Assert-UiResult ($output.Text -eq $nextDir.FullName -and $getPickerPath.Invoke($panel, $null) -eq $nextDir.FullName) 'Use the newest folder selection'
    $chooseOutput.Invoke($panel, @(''))
    Assert-UiResult ($output.Tag -eq '' -and $getPickerPath.Invoke($panel, $null) -eq $nextDir.FullName) 'Following PSD preserves last picker folder'
    . $reopenExport
    Assert-UiResult ($output.Tag -eq '' -and $getPickerPath.Invoke($panel, $null) -eq $nextDir.FullName) 'Follow PSD and picker history survive reopening'
    $nextDir.Delete()
    Assert-UiResult ($getPickerPath.Invoke($panel, $null) -eq $fixture) 'Missing picker folder falls back to the PSD directory'

} finally {
    if ($null -ne $window) { $window.Dispose() }
    [Threading.SynchronizationContext]::SetSynchronizationContext($originalContext)
    $resolved = (Resolve-Path -LiteralPath $fixture).Path
    if ($resolved -eq $fixture -and (Split-Path $resolved -Leaf) -match '^PSTools-ui-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
