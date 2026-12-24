# 先构建全集，再用 powershell.exe -NoProfile -STA -File .\tests\Presets.Tests.ps1。
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') { throw 'Run with -STA.' }
Add-Type -AssemblyName System.Windows.Forms,System.Drawing

# 模态框使用独立消息循环，在同一 UI 线程填写和提交，不向桌面发送按键。
if (!('PSToolsTests.PresetProbe' -as [type])) {
    Add-Type -ReferencedAssemblies System.Windows.Forms,System.Drawing -TypeDefinition @'
using System;
using System.Windows.Forms;
namespace PSToolsTests {
    public static class PresetProbe {
        public static void Click(Button opener, string name, bool cancel, bool reject) {
            bool seen = false;
            Exception error = null;
            using (var timer = new Timer { Interval = 30 }) {
                timer.Tick += delegate {
                    foreach (Form dialog in Application.OpenForms) {
                        if (!dialog.Modal || !dialog.Visible) continue;
                        timer.Stop();
                        seen = true;
                        try {
                            if (dialog.Name != "PresetDialog") throw new Exception("Unexpected dialog: " + dialog.Name);
                            if (name.Length > 0) dialog.Controls.Find("PresetName", true)[0].Text = name;
                            var button = (Button)dialog.Controls.Find(cancel ? "PresetCancel" : "PresetConfirm", true)[0];
                            if (!button.CanSelect && !reject) throw new Exception("Unavailable: " + button.Name);
                            button.PerformClick();
                            bool stayed = dialog.Visible && dialog.DialogResult == DialogResult.None;
                            if (stayed != reject) throw new Exception("Unexpected validation result: " + name);
                        } catch (Exception ex) { error = ex; }
                        if (dialog.DialogResult == DialogResult.None) dialog.DialogResult = DialogResult.Cancel;
                        return;
                    }
                };
                timer.Start();
                opener.PerformClick();
            }
            if (error != null) throw error;
            if (!seen) throw new Exception("Missing dialog: " + opener.Name);
        }
    }
}
'@
}

function Get-Field([string]$id) { $window.Controls.Find($id, $true)[0] }
function Invoke-Action([string]$id, [string]$name = '', [switch]$cancel, [switch]$reject) {
    [PSToolsTests.PresetProbe]::Click((Get-Field $id), $name, $cancel.IsPresent, $reject.IsPresent)
}
function Assert-Preset($ok, [string]$description) {
    if (!$ok) { throw "FAILED: $description" }
    Write-Host "PASS: $description"
}
function Assert-Modified([string]$name, [string]$items) {
    Assert-Preset ($list.SelectedIndex -eq -1 -and $list.UnselectedText -ceq $name -and
        ($list.Items -join '|') -ceq $items) "Edits show only the preset name '$name' and keep the list limited to $items"
}
function Get-Parameters {
    @((Get-Field UseStroke).Checked, (Get-Field StrokeWidth).Value, (Get-Field StrokeColor).Text,
      (Get-Field PaddingWidth).Value, (Get-Field UseCanvas).Checked, (Get-Field CanvasWidth).Value,
      (Get-Field CanvasHeight).Value, (Get-Field CanvasFit).SelectedIndex, (Get-Field OutputMode).SelectedIndex, (Get-Field SkipBackground).Checked) -join '|'
}

$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$PSScriptRoot/../dist/PSTools.exe"))
$flags = [Reflection.BindingFlags]'NonPublic,Public,Instance'
$ctor = $assembly.GetType('ToolsWindow', $true).GetConstructor($flags, $null, [type[]]@([string],[string]), $null)
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('PSTools-presets-' + [guid]::NewGuid().ToString('N'))
$window = $null
$reopen = {
    if ($window) { $window.Dispose() }
    $window = $ctor.Invoke([object[]]@($null, $fixture.ToString()))
    $window.StartPosition = 'Manual'
    $window.Location = [Drawing.Point]::new(-30000, -30000)
    $window.ShowInTaskbar = $false
    $window.Opacity = 0
    $window.Show()
    $window.Size = $window.MinimumSize
    [Windows.Forms.Application]::DoEvents()
    $list = Get-Field PresetList
}
try {
    # 先检查全新启动，再模拟升级。全程不需要 PSD，也不触碰用户目录。
    $module = [IO.Directory]::CreateDirectory((Join-Path $fixture 'PsdItemExport'))
    $defaults = 'False|2|#000000|2|False|200|200|2|0|True'
    . $reopen
    Assert-Preset ($list.SelectedIndex -eq 0 -and ($list.Items -join '|') -ceq '默认' -and (Get-Parameters) -eq $defaults) 'Start with the built-in default only'
    Assert-Preset (!(Get-Field UpdatePreset).Enabled -and !(Get-Field RenamePreset).Enabled -and !(Get-Field DeletePreset).Enabled) 'Default cannot be overwritten, renamed or deleted'
    (Get-Field PaddingWidth).Value = 9
    Assert-Modified '默认' '默认'
    Assert-Preset ((Get-Field SavePreset).Enabled -and !(Get-Field UpdatePreset).Enabled) 'Changes to defaults allow saving a copy only'
    Invoke-Action SavePreset '默认' -Reject
    $list.SelectedIndex = 0
    Assert-Preset ((Get-Parameters) -eq $defaults) 'Reselect default to undo changes'

    $legacy = @('3','AABBCC','5','1','1','1','128','96','2',$fixture,'1',$fixture)
    [IO.File]::WriteAllLines((Join-Path $module.FullName 'options.txt'), [string[]]$legacy)
    . $reopen
    $first = Get-Parameters
    Assert-Preset ($first -eq 'True|3|#AABBCC|5|True|128|96|2|1|True') 'Keep existing settings'
    Assert-Modified '默认' '默认'
    [IO.File]::WriteAllLines((Join-Path $module.FullName 'options.txt'), [string[]]($legacy + '自定义'))
    . $reopen
    Assert-Preset ((Get-Parameters) -eq $first) 'Keep values from the legacy custom selection'
    Assert-Modified '默认' '默认'
    $bar = Get-Field PresetBar
    $last = Get-Field DeletePreset
    Assert-Preset ($bar.ClientRectangle.Contains($last.Bounds) -and $list.Right -lt (Get-Field SavePreset).Left) 'Preset controls fit at minimum size'
    Invoke-Action SavePreset '   ' -Reject
    Invoke-Action SavePreset '取消' -Cancel
    Assert-Preset (($list.Items -join '|') -ceq '默认') 'Blank and cancelled names create nothing'
    Invoke-Action SavePreset '图标 A'
    Assert-Preset ($list.SelectedIndex -eq 1 -and $list.Text -ceq '图标 A') 'Save and select a named preset without exporting'

    (Get-Field SkipBackground).Checked = $false
    (Get-Field UseStroke).Checked = $false
    (Get-Field StrokeWidth).Value = 8
    (Get-Field StrokeColor).Text = '#113355'
    (Get-Field PaddingWidth).Value = 12
    (Get-Field CanvasFit).SelectedIndex = 1
    (Get-Field CanvasWidth).Value = 512
    (Get-Field CanvasHeight).Value = 256
    (Get-Field UseCanvas).Checked = $false
    (Get-Field OutputMode).SelectedIndex = 0
    $second = Get-Parameters
    Assert-Modified '图标 A' '默认|图标 A'
    Invoke-Action SavePreset '图标 a' -Reject
    Invoke-Action SavePreset '图标 B'
    Assert-Preset (($list.Items -join '|') -ceq '默认|图标 A|图标 B' -and $list.Text -ceq '图标 B') 'Ignore case when rejecting duplicates'

    $panel = $list.Parent
    while ($panel.GetType().Name -ne 'ExportPanel') { $panel = $panel.Parent }
    $choose = $panel.GetType().GetMethod('ChooseOutput', $flags)
    $choose.Invoke($panel, @($module.FullName.ToString()))
    $list.SelectedItem = '默认'
    . $reopen
    Assert-Preset ($list.SelectedIndex -eq 0 -and (Get-Parameters) -eq $defaults -and (Get-Field OutputRoot).Tag -eq $module.FullName) 'Default persists without changing output path'
    $list.SelectedItem = '图标 A'
    Assert-Preset ((Get-Parameters) -eq $first -and (Get-Field OutputRoot).Tag -eq $module.FullName) 'Switch all settings without changing output path'
    . $reopen
    Assert-Preset ($list.Text -ceq '图标 A' -and (Get-Parameters) -eq $first) 'Restore the selected preset before any export'
    $list.SelectedItem = '图标 B'
    Assert-Preset ((Get-Parameters) -eq $second) 'Restore the second preset independently'
    (Get-Field PaddingWidth).Value = 14
    Invoke-Action UpdatePreset -Cancel
    $list.SelectedItem = '图标 B'
    Assert-Preset ((Get-Parameters) -eq $second) 'Cancelled update preserves saved values'
    (Get-Field PaddingWidth).Value = 15
    Invoke-Action UpdatePreset
    Invoke-Action RenamePreset '默认' -Reject
    Invoke-Action RenamePreset '图标 A' -Reject
    Invoke-Action RenamePreset '背包 物品'
    . $reopen
    Assert-Preset ($list.Text -ceq '背包 物品' -and (Get-Field PaddingWidth).Value -eq 15) 'Update and rename survive reopening'
    Invoke-Action DeletePreset -Cancel
    Assert-Preset (($list.Items -join '|') -ceq '默认|图标 A|背包 物品') 'Cancel deletion'
    $before = Get-Parameters
    Invoke-Action DeletePreset
    Assert-Preset ((Get-Parameters) -eq $before) 'Delete only the preset, retaining current values'
    Assert-Modified '默认' '默认|图标 A'
    . $reopen
    Assert-Modified '默认' '默认|图标 A'
    $file = Join-Path $module.FullName 'presets.txt'
    $stored = [IO.File]::ReadAllText($file)
    Assert-Preset (!$stored.Contains($fixture)) 'No output path in presets'
    [IO.File]::WriteAllText($file, $stored.Replace('图标 A','外部修改'))
    Invoke-Action SavePreset '新名称'
    Assert-Preset ([IO.File]::ReadAllText($file).Contains('外部修改') -and !$list.Items.Contains('新名称')) 'Preserve changes from another window'
    [IO.File]::WriteAllText($file, $stored.Replace('图标 A','默认'))
    . $reopen
    $list.SelectedItem = '默认（个人）'
    Assert-Preset ($list.SelectedIndex -eq 1 -and (Get-Field DeletePreset).Enabled -and (Get-Parameters) -eq $first) 'Legacy personal preset named default remains usable'
    $list.SelectedItem = '默认'
    . $reopen
    Assert-Preset ($list.SelectedIndex -eq 0 -and !(Get-Field DeletePreset).Enabled -and (Get-Parameters) -eq $defaults) 'Built-in default stays distinct from a legacy preset'

    # v2.5.0 的每行包含名称与十个参数，尚无透明留白开关。
    $oldRow = @('旧图标',3,'AABBCC',5,1,1,1,128,96,2,1) -join "`t"
    [IO.File]::WriteAllText($file, $oldRow)
    . $reopen
    $list.SelectedItem = '旧图标'
    Assert-Preset ((Get-Field UsePadding).Checked -and (Get-Parameters) -eq $first) 'Old preset enables its saved padding'
    Invoke-Action RenamePreset '升级图标'
    . $reopen
    Assert-Preset ($list.Text -ceq '升级图标' -and (Get-Field UsePadding).Checked -and (Get-Parameters) -eq $first) 'First write migrates a v2.5.0 preset without a false conflict'

    (Get-Field UsePadding).Checked = $false
    (Get-Field CanvasWidth).Value = 8
    Invoke-Action UpdatePreset
    . $reopen
    Assert-Preset ($list.Text -ceq '升级图标' -and !(Get-Field UsePadding).Checked -and
        (Get-Field PaddingWidth).Value -eq 5 -and (Get-Field CanvasWidth).Value -eq 8 -and
        (Get-Field UseCanvas).Checked) 'Disabled padding does not constrain a small fixed canvas on save or reopen'

    [IO.File]::WriteAllText($file, 'incomplete')
    . $reopen
    Assert-Preset (!(Get-Field SavePreset).Enabled -and ($list.Items -join '|') -ceq '默认' -and (Get-Field TrialExport).Enabled) 'A damaged preset file does not block default or export'
} finally {
    if ($window) { $window.Dispose() }
    $resolved = (Resolve-Path -LiteralPath $fixture).Path
    if ($resolved -eq $fixture -and (Split-Path $resolved -Leaf) -match '^PSTools-presets-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
