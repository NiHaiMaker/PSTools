using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

public sealed partial class ExportPanel
{
    const string DefaultName = "默认";
    const int DefaultIndex = 0, FirstUserIndex = 1;
    const int NameLimit = 32;

    // The first ten values follow options.txt. A preset stores output mode and padding switch instead of directories.
    sealed class Preset
    {
        public readonly string Name;
        public readonly string[] Values;

        public Preset(string name, string[] values) { Name = name; Values = values; }
    }

    readonly List<Preset> presets = new List<Preset>();
    readonly Ui.Choice presetList = new Ui.Choice { Name = "PresetList", AccessibleName = "导出预设", DropDownWidth = 480 };
    readonly Button savePreset = new Ui.Action { Name = "SavePreset", Text = "保存预设…", ForeColor = Ui.Purple };
    readonly Button updatePreset = new Ui.Action { Name = "UpdatePreset", Text = "更新" };
    readonly Button renamePreset = new Ui.Action { Name = "RenamePreset", Text = "重命名" };
    readonly Button deletePreset = new Ui.Action { Name = "DeletePreset", Text = "删除", ForeColor = Color.Firebrick, Quiet = true };
    string PresetPath { get { return Path.Combine(Path.GetDirectoryName(settings), "presets.txt"); } }
    readonly Preset defaultPreset;
    Preset active;
    bool CanEditActive { get { return active != null && active != defaultPreset; } }
    bool syncing;

    string[] CaptureValues()
    {
        return new[] { width.Value.ToString(), ColorCode(), pad.Value.ToString(), skip.Checked ? "1" : "0",
            stroke.Checked ? "1" : "0", fixedCanvas.Checked ? "1" : "0", canvasWidth.Value.ToString(),
            canvasHeight.Value.ToString(), fit.SelectedIndex.ToString(), outputMode.SelectedIndex.ToString(),
            usePadding.Checked ? "1" : "0" };
    }

    static bool ValidName(string name)
    {
        return name.Length > 0 && name.Length <= NameLimit && !name.Any(Char.IsControl);
    }

    static bool ValidValues(string[] v)
    {
        int w, p, x, y, f;
        return v.Length == 11 && int.TryParse(v[0], out w) && w >= 1 && w <= 64 &&
            System.Text.RegularExpressions.Regex.IsMatch(v[1], @"\A[0-9A-F]{6}\z") &&
            int.TryParse(v[2], out p) && p >= 0 && p <= 128 &&
            new[] { v[3], v[4], v[5], v[10] }.All(s => s == "0" || s == "1") &&
            int.TryParse(v[6], out x) && x >= 1 && x <= 8192 && int.TryParse(v[7], out y) && y >= 1 && y <= 8192 &&
            int.TryParse(v[8], out f) && f >= 0 && f <= 2 && int.TryParse(v[9], out f) && f >= 0 && f <= 2 &&
            (v[5] == "0" || Math.Min(x, y) > 2*p);
    }

    void ApplyValues(string[] v)
    {
        width.Value = int.Parse(v[0]); hex.Text = "#" + v[1]; pad.Value = int.Parse(v[2]);
        skip.Checked = v[3] == "1"; stroke.Checked = v[4] == "1"; fixedCanvas.Checked = v[5] == "1";
        canvasWidth.Value = int.Parse(v[6]); canvasHeight.Value = int.Parse(v[7]);
        fit.SelectedIndex = int.Parse(v[8]); outputMode.SelectedIndex = int.Parse(v[9]);
        usePadding.Checked = v[10] == "1";
    }

    Panel BuildPresetBar()
    {
        var bar = new Panel { Name = "PresetBar", Dock = DockStyle.Top, Height = 49, Width = fields.Width };
        var label = Caption(bar, "导出预设", 1, 0, 78, 36);
        label.Font = new Font(Font, FontStyle.Bold);
        presetList.SetBounds(83, 0, bar.Width - 411, 36);
        presetList.Anchor |= AnchorStyles.Right;
        bar.Controls.Add(presetList);
        int x = bar.Width - 318;
        foreach (var button in new[] { savePreset, updatePreset, renamePreset, deletePreset }) {
            int w = button == savePreset ? 98 : button == renamePreset ? 80 : 58;
            button.SetBounds(x, 0, w, 36);
            button.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            bar.Controls.Add(button);
            x += w + 8;
        }
        fields.Controls.Add(bar);
        savePreset.Click += delegate { EditPreset(Edit.Save); };
        updatePreset.Click += delegate { EditPreset(Edit.Update); };
        renamePreset.Click += delegate { EditPreset(Edit.Rename); };
        deletePreset.Click += delegate { EditPreset(Edit.Delete); };
        return bar;
    }

    void LoadPresets(string lastName)
    {
        try {
            if (File.Exists(PresetPath)) {
                foreach (string line in File.ReadAllLines(PresetPath)) {
                    string[] parts = line.Split('\t');
                    string name = parts[0];
                    var values = parts.Skip(1).ToArray();
                    if (values.Length == 10) values = values.Concat(new[] { "1" }).ToArray();
                    if (!ValidName(name) || !ValidValues(values) || FindPreset(name) != null)
                        throw new InvalidDataException();
                    presets.Add(new Preset(name, values));
                }
            }
        } catch (Exception e) {
            if (!(e is IOException || e is UnauthorizedAccessException || e is InvalidDataException)) throw;
            presets.Clear();
            savePreset.Enabled = false;
            status.Text = "预设文件无法读取，已暂停保存以保留原文件。";
        }
        active = FindPreset(lastName) ?? defaultPreset;
        RefreshPresets();
        presetList.SelectedIndexChanged += SelectPreset;
        foreach (var n in new[] { width, pad, canvasWidth, canvasHeight }) n.ValueChanged += MarkChanges;
        foreach (var check in new[] { stroke, fixedCanvas, skip, usePadding }) check.CheckedChanged += MarkChanges;
        hex.TextChanged += MarkChanges;
        fit.SelectedIndexChanged += MarkChanges;
        outputMode.SelectedIndexChanged += MarkChanges;
    }

    Preset FindPreset(string name)
    {
        return presets.Find(p => String.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    // 旧版允许用户把个人预设命名为「默认」。仅区分显示名称，保留原文件和选中记录。
    string DisplayName(Preset preset)
    {
        if (preset == defaultPreset || preset.Name != DefaultName) return preset.Name;
        string label = "默认（个人）";
        for (int n = 2; FindPreset(label) != null; n++) label = "默认（个人 " + n + "）";
        return label;
    }

    void RefreshPresets()
    {
        syncing = true;
        presetList.BeginUpdate();
        try {
            presetList.Items.Clear();
            presetList.Items.Add(DefaultName);
            foreach (var p in presets) presetList.Items.Add(DisplayName(p));
        } finally { presetList.EndUpdate(); syncing = false; }
        MarkChanges(null, EventArgs.Empty);
    }

    void MarkChanges(object sender, EventArgs args)
    {
        if (syncing) return;
        bool changed = !active.Values.SequenceEqual(CaptureValues());
        syncing = true;
        try {
            // 编辑状态只在收起时显示。清空选中索引后可以再次选择原预设恢复参数。
            presetList.UnselectedText = changed ? DisplayName(active) + " · 已修改" : "";
            presetList.SelectedIndex = changed ? -1 :
                active == defaultPreset ? DefaultIndex : presets.IndexOf(active) + FirstUserIndex;
            updatePreset.Enabled = CanEditActive && changed;
            renamePreset.Enabled = deletePreset.Enabled = CanEditActive;
            savePreset.Text = CanEditActive ? "另存为…" : "保存预设…";
        } finally { syncing = false; }
    }

    void SelectPreset(object sender, EventArgs args)
    {
        int index = presetList.SelectedIndex;
        if (syncing || index < 0) return;
        active = index == DefaultIndex ? defaultPreset : presets[index - FirstUserIndex];
        syncing = true;
        try { ApplyValues(active.Values); }
        finally { syncing = false; }
        MarkChanges(null, EventArgs.Empty);
        ResetOutput(null, EventArgs.Empty);
        SaveOptions(false);
    }

    enum Edit { Save, Update, Rename, Delete }

    void EditPreset(Edit action)
    {
        if (context.Busy || (!CanEditActive && action != Edit.Save)) return;
        if (action == Edit.Save || action == Edit.Update) {
            if (!ValidColor()) { status.Text = "请填写六位颜色值，例如 #2463EB。"; hex.Focus(); return; }
            if (!ValidValues(CaptureValues())) { status.Text = "画布宽高都必须大于两倍透明留白。"; pad.Focus(); return; }
        }
        string name = AskPreset(action);
        if (name == null) return;
        var next = new List<Preset>(presets);
        Preset selected = defaultPreset;
        if (action == Edit.Delete) next.Remove(active);
        else {
            selected = new Preset(name, action == Edit.Rename ? active.Values : CaptureValues());
            if (action == Edit.Save) next.Add(selected);
            else next[next.IndexOf(active)] = selected;
        }
        try {
            if (!WritePresets(next)) {
                status.Text = "预设文件已在其他窗口更改，请重新打开工具后再保存。";
                return;
            }
        } catch (IOException) { status.Text = "未能保存预设，请检查文件是否被占用。"; return; }
        catch (UnauthorizedAccessException) { status.Text = "没有权限写入预设文件。"; return; }
        presets.Clear();
        presets.AddRange(next);
        active = selected;
        RefreshPresets();
        status.Text = action == Edit.Delete ? "已删除预设，当前参数保留。" :
            action == Edit.Rename ? "已重命名预设。" : "已保存预设「" + DisplayName(selected) + "」。";
        if (presetList.SelectedIndex >= FirstUserIndex) SaveOptions(false);
    }

    static string PresetLine(Preset p) { return p.Name + "\t" + String.Join("\t", p.Values); }

    bool WritePresets(List<Preset> next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(settings));
        string file = PresetPath, temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            File.WriteAllLines(temp, next.Select(PresetLine));
            if (File.Exists(file)) {
                var current = File.ReadAllLines(file).Select(delegate(string line) {
                    string[] parts = line.Split('\t');
                    if (parts.Length == 11) return line;
                    if (parts.Length == 10) return line + "\t1";
                    return line;
                });
                if (!current.SequenceEqual(presets.Select(PresetLine))) return false;
                File.Replace(temp, file, null);
            } else {
                if (presets.Count > 0) return false;
                File.Move(temp, file);
            }
            return true;
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    string AskPreset(Edit action)
    {
        bool naming = action == Edit.Save || action == Edit.Rename;
        string verb = action == Edit.Save ? "保存" : action == Edit.Update ? "更新" : action == Edit.Rename ? "重命名" : "删除";
        using (var dialog = new Form {
            Name = "PresetDialog", Text = verb + "预设", Font = Font, ForeColor = Ui.Ink, BackColor = Color.White,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new Size(454, naming ? 204 : 174)
        }) {
            TextBox input = null;
            var note = Caption(dialog, "", 19, naming ? 93 : 64, 416, 44);
            note.ForeColor = Ui.Muted;
            if (naming) {
                Caption(dialog, "预设名称", 19, 14, 414, 30).Font = new Font(Font, FontStyle.Bold);
                var field = Ui.Field();
                field.SetBounds(21, 50, 412, 38);
                field.Padding = new Padding(10, 9, 10, 6);
                input = new TextBox { Name = "PresetName", Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
                    AccessibleName = "预设名称", MaxLength = NameLimit, Text = action == Edit.Rename ? DisplayName(active) : "" };
                field.Controls.Add(input);
                dialog.Controls.Add(field);
                note.Text = action == Edit.Save ? "保存图像参数和输出方式。切换预设时保留当前输出目录。" :
                    "仅更改名称，已保存的参数保持不变。";
            } else {
                var title = Caption(dialog, verb + "「" + DisplayName(active) + "」？", 19, 10, 416, 56);
                title.Font = new Font(Font, FontStyle.Bold);
                note.Text = action == Edit.Update ? "用当前参数替换这套预设，其他预设保持不变。" :
                    "删除后仍可使用当前参数，已导出的图片会保留。";
            }
            int top = dialog.ClientSize.Height - 57;
            var cancel = new Ui.Action { Name = "PresetCancel", Text = "取消", Bounds = new Rectangle(231,top,94,36),
                DialogResult = DialogResult.Cancel };
            var confirm = new Ui.Action { Name = "PresetConfirm", Text = verb, Bounds = new Rectangle(337,top,96,36),
                Primary = action != Edit.Delete, ForeColor = action == Edit.Delete ? Color.Firebrick : Ui.Ink };
            string resultName = null;
            confirm.Click += delegate {
                string name = naming ? input.Text.Trim() : active.Name;
                if (naming) {
                    string error = null;
                    var existing = presets.Find(p => String.Equals(DisplayName(p), name, StringComparison.OrdinalIgnoreCase));
                    if (name.Length == 0) error = "请输入预设名称。";
                    else if (name == DefaultName) error = "「默认」是内置预设，请换一个名称。";
                    else if (!ValidName(name)) error = "名称最多 32 个字符，不能包含换行或制表符。";
                    else if (existing != null && (action != Edit.Rename || existing != active))
                        error = "已有同名预设，请换一个名称。";
                    if (error != null) {
                        note.Text = error;
                        note.ForeColor = Color.Firebrick;
                        input.Focus();
                        input.SelectAll();
                        return;
                    }
                }
                resultName = name;
                dialog.DialogResult = DialogResult.OK;
            };
            dialog.Controls.AddRange(new Control[] { cancel, confirm });
            dialog.CancelButton = cancel;
            dialog.AcceptButton = naming ? confirm : cancel;
            dialog.ActiveControl = naming ? (Control)input : cancel;
            if (naming) input.SelectAll();
            return dialog.ShowDialog(FindForm()) == DialogResult.OK ? resultName : null;
        }
    }
}
