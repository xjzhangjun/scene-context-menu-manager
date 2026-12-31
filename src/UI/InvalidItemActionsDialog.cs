using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ContextMenuEditor
{
    public class InvalidItemActionsDialog : Form
    {
        private readonly AppBootstrap _app;
        private readonly ContextInfo _context;
        private readonly MenuItemInfo _item;
        private readonly InvalidItemActions _actions;
        private readonly MenuItemBlocker _blocker;

        private TextBox _txtInfo;
        private Label _lblStatus;
        private Button _btnRecheck;
        private Button _btnOpenReg;
        private Button _btnOpenFile;
        private Button _btnRepair;
        private Button _btnCleanup;
        private Button _btnBlock;
        private Button _btnIgnore;

        public bool Changed { get; private set; }
        public bool NeedExplorerRestart { get; private set; }

        public InvalidItemActionsDialog(AppBootstrap app, ContextInfo context, MenuItemInfo item, InvalidItemActions actions)
        {
            _app = app;
            _context = context ?? new ContextInfo();
            _item = item;
            _actions = actions;
            _blocker = new MenuItemBlocker(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
            BuildUi();
            RefreshInfo();
        }

        private void BuildUi()
        {
            Text = "失效项处理 - " + AppConstants.ProductName;
            ClientSize = new Size(760, 620);
            MinimumSize = new Size(700, 560);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.PageBg;
            Font = Theme.UiFont;
            Icon = Theme.AppIcon;

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 64;
            header.BackColor = Theme.SidebarBg;
            Controls.Add(header);

            Label title = new Label();
            title.Text = "失效项诊断与修复";
            title.AutoSize = true;
            title.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            title.ForeColor = Color.White;
            title.BackColor = Color.Transparent;
            title.Location = new Point(18, 12);
            header.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "所有写入仅作用于当前用户范围，写入前自动备份，可通过主窗口“撤销上次”还原。";
            sub.AutoSize = true;
            sub.Font = Theme.UiFontSmall;
            sub.ForeColor = Theme.SidebarMuted;
            sub.BackColor = Color.Transparent;
            sub.Location = new Point(20, 40);
            header.Controls.Add(sub);

            _txtInfo = new TextBox();
            _txtInfo.Multiline = true;
            _txtInfo.ReadOnly = true;
            _txtInfo.ScrollBars = ScrollBars.Vertical;
            _txtInfo.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
            _txtInfo.BackColor = Color.FromArgb(250, 253, 251);
            _txtInfo.ForeColor = Theme.TextPrimary;
            _txtInfo.BorderStyle = BorderStyle.FixedSingle;
            _txtInfo.Location = new Point(18, 78);
            _txtInfo.Size = new Size(724, 300);
            _txtInfo.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_txtInfo);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Location = new Point(18, 390);
            buttons.Size = new Size(724, 170);
            buttons.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            buttons.BackColor = Color.Transparent;
            buttons.WrapContents = true;
            buttons.Padding = new Padding(0);
            Controls.Add(buttons);

            _btnRecheck = MakeBtn("重新检测", 104, delegate { DoRecheck(); });
            buttons.Controls.Add(_btnRecheck);

            _btnOpenReg = MakeBtn("打开注册表位置", 130, delegate { DoOpenRegistry(); });
            buttons.Controls.Add(_btnOpenReg);

            _btnOpenFile = MakeBtn("打开文件/所在目录", 150, delegate { DoOpenFile(); });
            buttons.Controls.Add(_btnOpenFile);

            _btnRepair = MakeBtn("修复/重新指向…", 140, delegate { DoRepair(); });
            buttons.Controls.Add(_btnRepair);

            _btnCleanup = MakeBtn("清理残留注册项…", 150, delegate { DoCleanup(); });
            buttons.Controls.Add(_btnCleanup);

            _btnBlock = MakeBtn("屏蔽/隐藏此菜单项", 150, delegate { DoBlock(); });
            buttons.Controls.Add(_btnBlock);

            _btnIgnore = MakeBtn("忽略/取消忽略", 130, delegate { DoToggleIgnore(); });
            buttons.Controls.Add(_btnIgnore);

            _lblStatus = new Label();
            _lblStatus.AutoSize = false;
            _lblStatus.Location = new Point(20, 568);
            _lblStatus.Size = new Size(570, 36);
            _lblStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _lblStatus.Font = Theme.UiFontSmall;
            _lblStatus.ForeColor = Theme.TextSecondary;
            _lblStatus.Text = "请选择要执行的处理方式；不确定时建议先“重新检测”或“打开注册表位置”。";
            Controls.Add(_lblStatus);

            Button btnClose = UiHelpers.MakeSecondaryButton("关闭", 92, 34, delegate { Close(); });
            btnClose.Location = new Point(650, 566);
            btnClose.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            Controls.Add(btnClose);
        }

        private static Button MakeBtn(string text, int width, EventHandler onClick)
        {
            Button b = UiHelpers.MakeSecondaryButton(text, width, 32, onClick);
            b.Margin = new Padding(0, 0, 8, 8);
            return b;
        }

        private void RefreshInfo()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("名称：" + _item.Text);
            sb.AppendLine("来源：" + _item.SourceTag + "（" + _item.SourceKind + "）");
            sb.AppendLine("当前风险等级：" + _item.RiskLevel + (_item.IsIgnored ? "（已标记忽略）" : ""));
            sb.AppendLine("判定原因：" + (string.IsNullOrEmpty(_item.RiskReason) ? "（无）" : _item.RiskReason));
            sb.AppendLine("CLSID：" + (string.IsNullOrEmpty(_item.Clsid) ? "（无）" : _item.Clsid));
            sb.AppendLine("注册表路径：" + (string.IsNullOrEmpty(_item.RegistryPath) ? "（无）" : _item.RegistryPath));
            sb.AppendLine("命令行：" + (string.IsNullOrEmpty(_item.Command) ? "（无）" : _item.Command));
            sb.AppendLine("解析到的文件：" + (string.IsNullOrEmpty(_item.ResolvedFilePath) ? "（无）" : _item.ResolvedFilePath));
            sb.AppendLine("文件状态：" + (string.IsNullOrEmpty(_item.ResolvedFilePath) ? "未解析" : (_item.ResolvedFileExists ? "存在" : "不存在")));
            if (!string.IsNullOrEmpty(_item.FileVersion)) sb.AppendLine("文件版本：" + _item.FileVersion);
            if (!string.IsNullOrEmpty(_item.Publisher)) sb.AppendLine("发布者：" + _item.Publisher);
            if (!string.IsNullOrEmpty(_item.Signature)) sb.AppendLine("数字签名：" + _item.Signature);
            sb.AppendLine();
            sb.AppendLine("处理说明：");
            sb.AppendLine("· 修复/重新指向：静态菜单项替换命令中的可执行文件，保留原参数；Shell 扩展写入当前用户 HKCU 的 COM 覆盖项指向你选择的 .dll 或 .exe。");
            sb.AppendLine("· 清理残留注册项：仅删除已确认失效项在当前用户范围（HKCU\\Software\\Classes）内的残留键；系统级 HKLM 项请使用“屏蔽/隐藏”。");
            sb.AppendLine("· 忽略：本条不再计入“失效项”提示，但仍可随时取消忽略。");
            _txtInfo.Text = sb.ToString();

            _btnRepair.Enabled = _item.SourceKind == MenuSourceKind.ShellExtension || _item.SourceKind == MenuSourceKind.StaticVerb;
            _btnCleanup.Enabled = _item.RiskLevel == "失效项";
            _btnBlock.Enabled = !_item.IsLocked;
            _btnIgnore.Enabled = _item.RiskLevel == "失效项" || _item.IsIgnored;
            _btnIgnore.Text = _item.IsIgnored ? "取消忽略" : "忽略/标记不再提示";
            _btnOpenReg.Enabled = !string.IsNullOrEmpty(_actions.RegistryLocationPath(_item));
            _btnOpenFile.Enabled = !string.IsNullOrEmpty(_actions.FileLocationPath(_item));
        }

        private void DoRecheck()
        {
            string summary = _actions.RecheckSummary(_item);
            Changed = true;
            RefreshInfo();
            _lblStatus.Text = "已重新检测：" + _item.RiskLevel;
            _app.Logger.Info("手动重新检测：" + _item.Text + " -> " + _item.RiskLevel + "；" + _item.RiskReason);
        }

        private void DoOpenRegistry()
        {
            string p = _actions.RegistryLocationPath(_item);
            if (DetailUi.OpenRegistryLocation(this, p))
                _lblStatus.Text = "已打开注册表编辑器并定位到：" + p;
        }

        private void DoOpenFile()
        {
            string p = _actions.FileLocationPath(_item);
            if (string.IsNullOrEmpty(p))
            {
                MessageBox.Show(this, "当前条目尚未解析到文件路径，可先点击“重新检测”或“打开注册表位置”查看原始注册信息。",
                    AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (DetailUi.OpenFileLocation(this, p))
                _lblStatus.Text = "已打开文件位置/所在目录：" + p;
        }

        private void DoRepair()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择用于重新指向的文件";
                dlg.CheckFileExists = true;
                dlg.CheckPathExists = true;
                dlg.Filter = (_item.SourceKind == MenuSourceKind.ShellExtension)
                    ? "程序或组件 (*.dll;*.exe)|*.dll;*.exe|所有文件 (*.*)|*.*"
                    : "可执行文件 (*.exe;*.cmd;*.bat;*.com)|*.exe;*.cmd;*.bat;*.com|所有文件 (*.*)|*.*";
                string initialDir = "";
                try
                {
                    if (!string.IsNullOrEmpty(_item.ResolvedFilePath)) initialDir = Path.GetDirectoryName(_item.ResolvedFilePath);
                }
                catch { }
                if (!string.IsNullOrEmpty(initialDir) && Directory.Exists(initialDir)) dlg.InitialDirectory = initialDir;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string file = dlg.FileName;
                string confirm = "确定将「" + _item.Text + "」重新指向下面的文件吗？\r\n\r\n" + file
                    + "\r\n\r\n写入前会自动备份，写入后可点击主窗口的“撤销上次”恢复。继续吗？";
                if (MessageBox.Show(this, confirm, AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                OpResult r = _actions.Repair(_item, file);
                if (!r.Ok)
                {
                    MessageBox.Show(this, "重新指向失败：\r\n" + r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    _lblStatus.Text = "重新指向失败：" + r.Message;
                    return;
                }
                Changed = true;
                if (_item.SourceKind == MenuSourceKind.ShellExtension) NeedExplorerRestart = true;
                RefreshInfo();
                _lblStatus.Text = r.Message;
                MessageBox.Show(this, r.Message + "\r\n" + (_item.SourceKind == MenuSourceKind.ShellExtension
                    ? "关闭本窗口后将自动重启资源管理器使更改生效。" : "静态菜单项命令已更新。")
                    + "\r\n备份编号：" + (r.Detail ?? ""), AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void DoCleanup()
        {
            string confirm = "确定清理「" + _item.Text + "」的当前用户残留注册项吗？\r\n\r\n"
                + "只会删除 HKCU\\Software\\Classes 下可写的残留键，删除前会自动备份，可通过“撤销上次”还原。\r\n"
                + "如果注册项位于 HKLM 系统范围，请改用“屏蔽/隐藏此菜单项”。继续吗？";
            if (MessageBox.Show(this, confirm, AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            OpResult r = _actions.CleanupResidual(_item);
            if (!r.Ok)
            {
                MessageBox.Show(this, "清理残留注册项失败：\r\n" + r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                _lblStatus.Text = "清理失败：" + r.Message;
                return;
            }
            Changed = true;
            if (_item.SourceKind == MenuSourceKind.ShellExtension) NeedExplorerRestart = true;
            _lblStatus.Text = r.Message;
            MessageBox.Show(this, r.Message + "\r\n备份编号：" + (r.Detail ?? ""), AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void DoBlock()
        {
            if (_item.IsLocked) return;
            string confirm = "确定屏蔽/隐藏「" + _item.Text + "」吗？\r\n\r\n写入 HKCU 屏蔽项，可随时在“已禁用项”或主窗口“撤销上次”恢复；不会删除任何文件。继续吗？";
            if (MessageBox.Show(this, confirm, AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            OpResult r = _blocker.Block(_item, _context);
            if (!r.Ok)
            {
                MessageBox.Show(this, "屏蔽失败：\r\n" + r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                _lblStatus.Text = "屏蔽失败：" + r.Message;
                return;
            }
            string ruleId = r.ItemId ?? "";
            if (!string.IsNullOrEmpty(ruleId))
            {
                List<string> ids = new List<string>();
                ids.Add(ruleId);
                UndoService.RecordBlock(_app, ids, "屏蔽/隐藏「" + _item.Text + "」");
            }
            Changed = true;
            if (_item.SourceKind == MenuSourceKind.ShellExtension || _item.SourceKind == MenuSourceKind.System)
                NeedExplorerRestart = true;
            _lblStatus.Text = r.Message;
            MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }

        private void DoToggleIgnore()
        {
            OpResult r = _actions.SetIgnored(_item, !_item.IsIgnored);
            if (!r.Ok)
            {
                _lblStatus.Text = "操作失败：" + r.Message;
                return;
            }
            Changed = true;
            RefreshInfo();
            _lblStatus.Text = r.Message;
        }
    }
}
