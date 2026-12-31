using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuEditor
{
    public class EditStaticItemDialog : Form
    {
        private readonly MenuItemInfo _item;
        private TextBox _txtName;
        private TextBox _txtIcon;
        private TextBox _txtCommand;
        private Label _lblError;

        public string ItemName { get { return _txtName == null ? "" : _txtName.Text.Trim(); } }
        public string ItemIcon { get { return _txtIcon == null ? "" : _txtIcon.Text.Trim(); } }
        public string ItemCommand { get { return _txtCommand == null ? "" : _txtCommand.Text.Trim(); } }

        public EditStaticItemDialog(MenuItemInfo item)
        {
            _item = item;
            Text = "编辑静态菜单项 - " + AppConstants.ProductName;
            ClientSize = new Size(580, 470);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.PageBg;
            Font = Theme.UiFont;
            Icon = Theme.AppIcon;

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 66;
            header.BackColor = Theme.SidebarBg;
            Controls.Add(header);

            Label title = new Label();
            title.Text = "编辑名称 / 图标 / 命令";
            title.AutoSize = true;
            title.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            title.ForeColor = Color.White;
            title.BackColor = Color.Transparent;
            title.Location = new Point(20, 12);
            header.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "来源：" + item.RegistryPath;
            sub.AutoSize = false;
            sub.Location = new Point(22, 40);
            sub.Size = new Size(534, 20);
            sub.Font = Theme.UiFontSmall;
            sub.ForeColor = Theme.SidebarMuted;
            sub.BackColor = Color.Transparent;
            sub.AutoEllipsis = true;
            header.Controls.Add(sub);

            int y = 84;
            AddLabel("菜单显示名称", y);
            _txtName = UiHelpers.MakeTextBox(30);
            _txtName.Location = new Point(130, y - 3);
            _txtName.Size = new Size(420, 27);
            _txtName.MaxLength = 60;
            _txtName.Text = item.Text ?? "";
            Controls.Add(_txtName);
            y += 52;

            AddLabel("图标（可留空）", y);
            _txtIcon = UiHelpers.MakeTextBox(30);
            _txtIcon.Location = new Point(130, y - 3);
            _txtIcon.Size = new Size(330, 27);
            _txtIcon.Text = ReadIconValue(item.RegistryPath);
            Controls.Add(_txtIcon);
            Button browse = UiHelpers.MakeSecondaryButton("浏览…", 76, 28, delegate { BrowseIcon(); },
                "浏览并选择菜单项使用的图标文件（如 .ico、.png、.exe 或 .dll 中的图标资源），选中后自动回填到图标输入框。");
            browse.Location = new Point(468, y - 3);
            Controls.Add(browse);
            Label iconHint = UiHelpers.MakeLabel("可填图标文件路径，或 文件,索引；留空则使用程序默认图标", 8f, FontStyle.Regular, Theme.TextMuted);
            iconHint.AutoSize = true;
            iconHint.Location = new Point(132, y + 30);
            Controls.Add(iconHint);
            y += 64;

            AddLabel("命令行（command）", y);
            _txtCommand = UiHelpers.MakeTextBox(70);
            _txtCommand.Location = new Point(130, y - 3);
            _txtCommand.Size = new Size(420, 72);
            _txtCommand.Multiline = true;
            _txtCommand.ScrollBars = ScrollBars.Vertical;
            _txtCommand.Text = item.Command ?? "";
            Controls.Add(_txtCommand);
            y += 86;

            _lblError = new Label();
            _lblError.AutoSize = false;
            _lblError.Location = new Point(130, y);
            _lblError.Size = new Size(420, 36);
            _lblError.Font = Theme.UiFontSmall;
            _lblError.ForeColor = Theme.Danger;
            _lblError.BackColor = Color.Transparent;
            _lblError.Text = "";
            Controls.Add(_lblError);

            Button cancel = UiHelpers.MakeSecondaryButton("取消", 96, 36, delegate { DialogResult = DialogResult.Cancel; Close(); });
            cancel.Location = new Point(316, ClientSize.Height - 50);
            Controls.Add(cancel);
            Button save = UiHelpers.MakeButton("保存修改", 130, 36, Theme.Accent, Color.White, delegate { OnSave(); });
            save.Location = new Point(422, ClientSize.Height - 50);
            Controls.Add(save);
        }

        private void AddLabel(string text, int y)
        {
            Label l = UiHelpers.MakeLabel(text, 9f, FontStyle.Regular, Theme.TextPrimary);
            l.AutoSize = true;
            l.Location = new Point(20, y);
            Controls.Add(l);
        }

        private string ReadIconValue(string regPath)
        {
            if (string.IsNullOrEmpty(regPath)) return "";
            try
            {
                string sub = RegistryClient.NormalizePath(regPath);
                string prefix = AppConstants.Hkcu + "\\";
                if (!sub.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return "";
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(sub.Substring(prefix.Length), false))
                {
                    if (k == null) return "";
                    string v = Convert.ToString(k.GetValue("Icon", "") ?? "");
                    if (v.StartsWith("\"") && v.LastIndexOf('"') > 0)
                    {
                        int end = v.LastIndexOf('"');
                        return v.Substring(1, end - 1);
                    }
                    return v;
                }
            }
            catch { return ""; }
        }

        private void BrowseIcon()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择图标文件";
                ofd.Filter = "图标/程序文件 (*.ico;*.exe;*.dll)|*.ico;*.exe;*.dll|所有文件 (*.*)|*.*";
                if (ofd.ShowDialog(this) == DialogResult.OK) _txtIcon.Text = ofd.FileName;
            }
        }

        private void OnSave()
        {
            string name = _txtName.Text.Trim();
            string cmd = _txtCommand.Text.Trim();
            if (name.Length == 0) { _lblError.Text = "菜单显示名称不能为空。"; _txtName.Focus(); return; }
            if (cmd.Length == 0) { _lblError.Text = "命令行不能为空。"; _txtCommand.Focus(); return; }
            string icon = _txtIcon.Text.Trim().Trim('"');
            if (icon.Length > 0)
            {
                string iconFile = icon;
                int c = icon.LastIndexOf(',');
                int idx;
                if (c > 0 && int.TryParse(icon.Substring(c + 1).Trim(), out idx)) iconFile = icon.Substring(0, c).Trim();
                if (!iconFile.StartsWith("@", StringComparison.Ordinal) && !File.Exists(iconFile))
                {
                    _lblError.Text = "图标文件不存在：" + iconFile;
                    return;
                }
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
