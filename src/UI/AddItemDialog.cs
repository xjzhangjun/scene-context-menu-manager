using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuEditor
{
    public class AddItemDialog : Form
    {
        private class ScopeOption
        {
            public string Value;
            public string Label;
            public string ShortLabel;
            public override string ToString() { return Label; }
        }

        private readonly AppBootstrap _app;
        private readonly ContextInfo _ctx;
        private readonly AddedItem _editing;
        private readonly bool _isEdit;
        private readonly MenuItemAdder _adder;
        private readonly List<ScopeOption> _scopes = new List<ScopeOption>();

        private TextBox _txtName;
        private TextBox _txtExe;
        private TextBox _txtArgs;
        private TextBox _txtIcon;
        private CheckedListBox _chkScopes;
        private ComboBox _cmbPosition;
        private TextBox _txtGroup;
        private CheckBox _chkShift;
        private CheckBox _chkSeparator;
        private Label _lblPreview;
        private Label _lblError;
        private bool _suppressScopePreview;

        public AddItemDialog(AppBootstrap app, ContextInfo ctx, AddedItem editing)
        {
            _app = app;
            _ctx = ctx ?? new ContextInfo();
            _editing = editing;
            _isEdit = editing != null;
            _adder = new MenuItemAdder(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
            BuildScopes();
            BuildUi();
            LoadValues();
        }

        private void BuildScopes()
        {
            _scopes.Add(NewScope("allFiles", "所有文件（*）— 覆盖所有文件与以后新装的格式", "所有文件"));
            _scopes.Add(NewScope("currentFolder", "所有文件夹（Directory）", "所有文件夹"));
            if (_ctx.Type == ContextType.File && !string.IsNullOrEmpty(_ctx.Extension))
                _scopes.Add(NewScope("currentExt", "仅 " + _ctx.Extension + " 文件（SystemFileAssociations）", _ctx.Extension + " 文件"));
            _scopes.Add(NewScope("folderBackground", "文件夹空白处（Directory\\Background）", "文件夹空白处"));
            _scopes.Add(NewScope("desktopBackground", "桌面空白处（DesktopBackground）", "桌面空白处"));
            _scopes.Add(NewScope("driveRoot", "所有磁盘根目录（Drive）", "磁盘根目录"));
            _scopes.Add(NewScope("thisPc", "此电脑图标（CLSID，导航树/桌面图标）", "此电脑图标"));
            _scopes.Add(NewScope("lnkFile", "快捷方式（.lnk）图标", "快捷方式 .lnk"));
            _scopes.Add(NewScope("exeFile", "可执行程序（.exe）图标", "可执行程序 .exe"));
            _scopes.Add(NewScope("recycleBin", "回收站图标（CLSID）", "回收站图标"));
        }

        private static ScopeOption NewScope(string value, string label, string shortLabel)
        {
            ScopeOption o = new ScopeOption();
            o.Value = value;
            o.Label = label;
            o.ShortLabel = shortLabel;
            return o;
        }

        private void BuildUi()
        {
            Text = _isEdit ? "编辑菜单项" : "添加菜单项";
            ClientSize = new Size(660, 840);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Icon = Theme.AppIcon;
            BackColor = Theme.PageBg;
            Font = Theme.UiFont;

            Panel accent = new Panel();
            accent.Location = new Point(0, 0);
            accent.Size = new Size(ClientSize.Width, 4);
            accent.BackColor = Theme.Accent;
            Controls.Add(accent);

            Label title = UiHelpers.MakeLabel(_isEdit ? "编辑自建菜单项" : "添加自建菜单项", 15f, FontStyle.Bold, Theme.TextPrimary);
            title.Location = new Point(24, 18);
            Controls.Add(title);

            Label sub = UiHelpers.MakeLabel("写入当前用户 HKCU，无需管理员权限；一次可覆盖多个右键场景，写入前自动备份。", 9f, FontStyle.Regular, Theme.TextSecondary);
            sub.Location = new Point(24, 52);
            Controls.Add(sub);

            int y = 92;
            AddFieldLabel("显示名称", y);
            _txtName = UiHelpers.MakeTextBox(460);
            _txtName.Location = new Point(140, y);
            _txtName.MaxLength = 60;
            Controls.Add(_txtName);
            y += 44;

            AddFieldLabel("程序路径（.exe）", y);
            _txtExe = UiHelpers.MakeTextBox(376);
            _txtExe.Location = new Point(140, y);
            Controls.Add(_txtExe);
            Button browExe = UiHelpers.MakeSecondaryButton("浏览…", 72, 27, delegate { BrowseExe(); },
                "浏览并选择要加入右键菜单的程序可执行文件（.exe），选中后自动回填到“程序路径”。");
            browExe.Location = new Point(528, y - 1);
            Controls.Add(browExe);
            y += 44;

            AddFieldLabel("启动参数", y);
            _txtArgs = UiHelpers.MakeTextBox(460);
            _txtArgs.Location = new Point(140, y);
            Controls.Add(_txtArgs);
            Label argHint = UiHelpers.MakeLabel("可选；默认 \"%1\"，%1 代表当前右键对象路径", 8.5f, FontStyle.Regular, Theme.TextMuted);
            argHint.Location = new Point(140, y + 28);
            Controls.Add(argHint);
            y += 58;

            AddFieldLabel("图标路径", y);
            _txtIcon = UiHelpers.MakeTextBox(376);
            _txtIcon.Location = new Point(140, y);
            Controls.Add(_txtIcon);
            Button browIcon = UiHelpers.MakeSecondaryButton("浏览…", 72, 27, delegate { BrowseIcon(); },
                "浏览并选择菜单项使用的图标文件（如 .ico、.png、.exe 或 .dll 中的图标资源），选中后自动回填到“图标路径”。");
            browIcon.Location = new Point(528, y - 1);
            Controls.Add(browIcon);
            Label iconHint = UiHelpers.MakeLabel("留空则使用程序自身图标", 8.5f, FontStyle.Regular, Theme.TextMuted);
            iconHint.Location = new Point(140, y + 28);
            Controls.Add(iconHint);
            y += 58;

            AddFieldLabel("作用范围", y);
            _chkScopes = new CheckedListBox();
            _chkScopes.Font = Theme.UiFont;
            _chkScopes.Location = new Point(140, y);
            _chkScopes.Size = new Size(460, 148);
            _chkScopes.CheckOnClick = true;
            _chkScopes.IntegralHeight = false;
            _chkScopes.BorderStyle = BorderStyle.FixedSingle;
            _chkScopes.BackColor = Color.White;
            _chkScopes.ForeColor = Theme.TextPrimary;
            for (int i = 0; i < _scopes.Count; i++) _chkScopes.Items.Add(_scopes[i]);
            _chkScopes.SelectedIndexChanged += delegate { ClearError(); };
            _chkScopes.ItemCheck += delegate
            {
                if (_suppressScopePreview || !IsHandleCreated) return;
                BeginInvoke(new MethodInvoker(delegate { UpdatePreview(); ClearError(); }));
            };
            Controls.Add(_chkScopes);
            Label scopeHint = UiHelpers.MakeLabel("可多选：勾选几个场景，就一次写入几个场景；取消勾选并保存会移除对应场景。", 8.5f, FontStyle.Regular, Theme.TextMuted);
            scopeHint.Location = new Point(140, y + 151);
            Controls.Add(scopeHint);
            y += 148 + 26;

            AddFieldLabel("菜单位置", y);
            _cmbPosition = new ComboBox();
            _cmbPosition.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbPosition.Font = Theme.UiFont;
            _cmbPosition.Location = new Point(140, y);
            _cmbPosition.Width = 220;
            _cmbPosition.Items.Add("菜单底部（Bottom，推荐）");
            _cmbPosition.Items.Add("菜单顶部（Top）");
            _cmbPosition.SelectedIndexChanged += delegate { UpdatePreview(); ClearError(); };
            Controls.Add(_cmbPosition);
            y += 38;

            AddFieldLabel("显示条件", y);
            _chkShift = new CheckBox();
            _chkShift.Text = "仅按住 Shift 时显示（Extended）";
            _chkShift.AutoSize = true;
            _chkShift.Font = Theme.UiFont;
            _chkShift.ForeColor = Theme.TextPrimary;
            _chkShift.BackColor = Color.Transparent;
            _chkShift.Location = new Point(140, y + 2);
            _chkShift.CheckedChanged += delegate { UpdatePreview(); ClearError(); };
            Controls.Add(_chkShift);
            y += 28;

            _chkSeparator = new CheckBox();
            _chkSeparator.Text = "在菜单项前加分隔线（CommandFlags=0x20，仅顶层有效）";
            _chkSeparator.AutoSize = true;
            _chkSeparator.Font = Theme.UiFont;
            _chkSeparator.ForeColor = Theme.TextPrimary;
            _chkSeparator.BackColor = Color.Transparent;
            _chkSeparator.Location = new Point(140, y + 2);
            _chkSeparator.CheckedChanged += delegate { UpdatePreview(); ClearError(); };
            Controls.Add(_chkSeparator);
            y += 32;

            AddFieldLabel("子菜单/分组", y);
            _txtGroup = UiHelpers.MakeTextBox(220);
            _txtGroup.Location = new Point(140, y);
            _txtGroup.MaxLength = 40;
            _txtGroup.TextChanged += delegate { UpdatePreview(); ClearError(); };
            Controls.Add(_txtGroup);
            Label groupHint = UiHelpers.MakeLabel("可选：填写后收进该名称的级联子菜单（ExtendedSubCommandsKey）", 8.5f, FontStyle.Regular, Theme.TextMuted);
            groupHint.Location = new Point(370, y + 4);
            Controls.Add(groupHint);
            y += 48;

            RoundedPanel preview = new RoundedPanel();
            preview.BackColor = Theme.AccentLight;
            preview.BorderColor = Theme.Border;
            preview.CornerRadius = 10;
            preview.Location = new Point(24, y);
            preview.Size = new Size(612, 78);
            Controls.Add(preview);
            _lblPreview = new Label();
            _lblPreview.AutoSize = false;
            _lblPreview.Location = new Point(14, 9);
            _lblPreview.Size = new Size(584, 60);
            _lblPreview.Font = Theme.UiFontSmall;
            _lblPreview.ForeColor = Theme.AccentText;
            _lblPreview.BackColor = Color.Transparent;
            preview.Controls.Add(_lblPreview);
            y += 92;

            _lblError = new Label();
            _lblError.AutoSize = false;
            _lblError.Location = new Point(24, y);
            _lblError.Size = new Size(612, 34);
            _lblError.Font = Theme.UiFontSmall;
            _lblError.ForeColor = Theme.Danger;
            _lblError.Text = "";
            Controls.Add(_lblError);

            Button cancel = UiHelpers.MakeSecondaryButton("取消", 96, 36, delegate { DialogResult = DialogResult.Cancel; Close(); });
            cancel.Location = new Point(396, ClientSize.Height - 50);
            Controls.Add(cancel);

            Button save = UiHelpers.MakeButton(_isEdit ? "保存修改" : "添加并生效", 140, 36, Theme.Accent, Color.White, delegate { Save(); });
            save.Location = new Point(504, ClientSize.Height - 50);
            Controls.Add(save);
        }

        private void AddFieldLabel(string text, int y)
        {
            Label l = UiHelpers.MakeLabel(text, 9.5f, FontStyle.Regular, Theme.TextPrimary);
            l.Location = new Point(24, y + 5);
            Controls.Add(l);
        }

        private void LoadValues()
        {
            _txtName.TextChanged += delegate { UpdatePreview(); ClearError(); };
            _txtExe.TextChanged += delegate { UpdatePreview(); ClearError(); };
            _txtArgs.TextChanged += delegate { UpdatePreview(); ClearError(); };
            _txtIcon.TextChanged += delegate { ClearError(); };

            if (_isEdit && _editing != null)
            {
                _txtName.Text = _editing.DisplayName ?? "";
                _txtExe.Text = _editing.ExePath ?? "";
                _txtArgs.Text = _editing.Arguments ?? "";
                _txtIcon.Text = _editing.IconPath ?? "";
                _txtGroup.Text = _editing.GroupName ?? "";
                _chkShift.Checked = _editing.ShiftOnly;
                _chkSeparator.Checked = _editing.SeparatorBefore;
            }
            else
            {
                _txtArgs.Text = "\"%1\"";
                _txtName.Text = "";
                _txtExe.Text = "";
                _txtIcon.Text = "";
                _txtGroup.Text = "";
                _chkShift.Checked = false;
                _chkSeparator.Checked = false;
            }

            List<string> checkedScopes = new List<string>();
            if (_isEdit && _editing != null)
            {
                if (_editing.Locations != null && _editing.Locations.Count > 0)
                {
                    for (int i = 0; i < _editing.Locations.Count; i++)
                    {
                        AddedLocation loc = _editing.Locations[i];
                        if (loc != null && !string.IsNullOrEmpty(loc.Scope) && !checkedScopes.Contains(loc.Scope))
                            checkedScopes.Add(loc.Scope);
                    }
                }
                else if (!string.IsNullOrEmpty(_editing.Scope))
                {
                    checkedScopes.Add(_editing.Scope);
                }
            }
            else
            {
                if (_ctx.Type == ContextType.FolderBackground) checkedScopes.Add("folderBackground");
                else if (_ctx.Type == ContextType.DesktopBackground) checkedScopes.Add("desktopBackground");
                else if (_ctx.Type == ContextType.DriveRoot) checkedScopes.Add("driveRoot");
                else if (_ctx.Type == ContextType.ThisPC) checkedScopes.Add("thisPc");
                else if (_ctx.Type == ContextType.RecycleBin) checkedScopes.Add("recycleBin");
                else if (_ctx.Type == ContextType.Folder) checkedScopes.Add("currentFolder");
                else checkedScopes.Add("allFiles");
            }

            bool anyMatched = false;
            _suppressScopePreview = true;
            try
            {
                for (int i = 0; i < _scopes.Count; i++)
                {
                    bool isChecked = checkedScopes.Contains(_scopes[i].Value);
                    _chkScopes.SetItemChecked(i, isChecked);
                    if (isChecked) anyMatched = true;
                }
                if (!anyMatched && _scopes.Count > 0) _chkScopes.SetItemChecked(0, true);
            }
            finally
            {
                _suppressScopePreview = false;
            }
            _cmbPosition.SelectedIndex = (_isEdit && _editing != null && _editing.Position == "Top") ? 1 : 0;
            UpdatePreview();
        }

        private List<ScopeOption> SelectedScopes
        {
            get
            {
                List<ScopeOption> list = new List<ScopeOption>();
                if (_chkScopes == null) return list;
                for (int i = 0; i < _chkScopes.CheckedItems.Count; i++)
                {
                    ScopeOption o = _chkScopes.CheckedItems[i] as ScopeOption;
                    if (o != null) list.Add(o);
                }
                return list;
            }
        }

        private void UpdatePreview()
        {
            string name = _txtName == null ? "" : _txtName.Text.Trim();
            if (name.Length == 0) name = "（未填写名称）";
            List<ScopeOption> selected = SelectedScopes;
            List<string> shorts = new List<string>();
            for (int i = 0; i < selected.Count; i++) shorts.Add(selected[i].ShortLabel);
            string scopeShort = shorts.Count == 0 ? "（未选择作用范围）" : string.Join("、", shorts.ToArray());
            string pos = (_cmbPosition != null && _cmbPosition.SelectedIndex == 1) ? "顶部" : "底部";
            string exe = _txtExe == null ? "" : _txtExe.Text.Trim();
            string args = _txtArgs == null ? "" : _txtArgs.Text.Trim();
            string cmd = exe.Length == 0 ? "（未选择程序）" : "\"" + exe + "\" " + args;
            string extra = "";
            if (_chkShift != null && _chkShift.Checked) extra += "；仅 Shift 显示";
            if (_chkSeparator != null && _chkSeparator.Checked) extra += "；项前分隔线";
            string group = _txtGroup == null ? "" : _txtGroup.Text.Trim();
            if (group.Length > 0) extra += "；收进子菜单「" + group + "」";
            _lblPreview.Text = "预览：将在 " + selected.Count.ToString() + " 个场景的右键菜单" + pos + "显示「" + name + "」"
                + (extra.Length > 0 ? "（" + extra.TrimStart('；') + "）" : "") + "\r\n场景：" + scopeShort + "\r\n执行：" + cmd;
        }

        private void ClearError()
        {
            if (_lblError != null) _lblError.Text = "";
        }

        private void BrowseExe()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择要调用的程序";
                dlg.Filter = "程序文件 (*.exe)|*.exe";
                dlg.CheckFileExists = true;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtExe.Text = dlg.FileName;
                    if (string.IsNullOrEmpty(_txtName.Text.Trim()))
                    {
                        string n = Path.GetFileNameWithoutExtension(dlg.FileName);
                        if (n.Length > 24) n = n.Substring(0, 24);
                        _txtName.Text = "用 " + n + " 打开";
                    }
                }
            }
        }

        private void BrowseIcon()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择图标文件";
                dlg.Filter = "图标或程序 (*.ico;*.exe;*.dll)|*.ico;*.exe;*.dll|所有文件 (*.*)|*.*";
                dlg.CheckFileExists = true;
                if (dlg.ShowDialog(this) == DialogResult.OK) _txtIcon.Text = dlg.FileName;
            }
        }

        private void Save()
        {
            List<ScopeOption> selected = SelectedScopes;
            if (selected.Count == 0)
            {
                _lblError.Text = "请至少勾选一个作用范围。";
                return;
            }
            AddedItem item = new AddedItem();
            if (_isEdit && _editing != null)
            {
                item.Id = _editing.Id;
                item.RegistryPath = _editing.RegistryPath;
                item.Scope = _editing.Scope;
                item.CreatedAt = _editing.CreatedAt;
                item.ContextText = _editing.ContextText;
                if (_editing.Locations != null && _editing.Locations.Count > 0)
                {
                    item.Locations = new List<AddedLocation>();
                    for (int i = 0; i < _editing.Locations.Count; i++)
                    {
                        AddedLocation loc = _editing.Locations[i];
                        if (loc == null) continue;
                        AddedLocation copy = new AddedLocation();
                        copy.Scope = loc.Scope;
                        copy.RegistryPath = loc.RegistryPath;
                        item.Locations.Add(copy);
                    }
                }
            }
            item.DisplayName = _txtName.Text.Trim();
            item.ExePath = _txtExe.Text.Trim();
            item.Arguments = _txtArgs.Text.Trim();
            item.IconPath = _txtIcon.Text.Trim();
            item.Position = _cmbPosition.SelectedIndex == 1 ? "Top" : "Bottom";
            item.ContextText = _ctx.DisplayTarget;
            item.ShiftOnly = _chkShift != null && _chkShift.Checked;
            item.SeparatorBefore = _chkSeparator != null && _chkSeparator.Checked;
            item.GroupName = _txtGroup == null ? "" : _txtGroup.Text.Trim();

            List<string> scopeValues = new List<string>();
            for (int i = 0; i < selected.Count; i++) scopeValues.Add(selected[i].Value);

            OpResult r = _adder.Save(item, scopeValues, _ctx, !_isEdit);
            if (!r.Ok)
            {
                _lblError.Text = r.Message;
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
