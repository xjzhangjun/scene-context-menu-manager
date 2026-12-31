using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ContextMenuEditor
{
    public class SendToDialog : Form
    {
        private readonly AppBootstrap _app;
        private readonly SendToManager _manager;
        private ListView _lvCurrent;
        private ListView _lvRemoved;
        private Label _lblStatus;
        private TextBox _txtDetail;
        private int _activeList = 0;

        public SendToDialog(AppBootstrap app)
        {
            _app = app;
            _manager = new SendToManager(app.SettingsStore, app.Logger);
            Text = "发送到菜单管理 - " + AppConstants.ProductName;
            ClientSize = new Size(860, 760);
            MinimumSize = new Size(760, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.PageBg;
            Font = Theme.UiFont;
            Icon = Theme.AppIcon;

            Panel header = new Panel();
            header.Location = new Point(0, 0);
            header.Size = new Size(ClientSize.Width, 72);
            header.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            header.BackColor = Theme.SidebarBg;
            Controls.Add(header);

            Label title = new Label();
            title.Text = "发送到菜单管理";
            title.AutoSize = true;
            title.Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold);
            title.ForeColor = Color.White;
            title.BackColor = Color.Transparent;
            title.Location = new Point(22, 12);
            header.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "管理右键 → 发送到 子菜单里的快捷方式；删除项移入隔离备份可还原，关闭本窗口即退出进程";
            sub.AutoSize = false;
            sub.Location = new Point(23, 44);
            sub.Size = new Size(810, 20);
            sub.Font = Theme.UiFontSmall;
            sub.ForeColor = Theme.SidebarMuted;
            sub.BackColor = Color.Transparent;
            header.Controls.Add(sub);

            Label l1 = UiHelpers.MakeLabel("当前“发送到”项目", 10f, FontStyle.Bold, Theme.TextPrimary);
            l1.AutoSize = true;
            l1.Location = new Point(20, 86);
            Controls.Add(l1);

            _lvCurrent = new ListView();
            UiHelpers.StyleListView(_lvCurrent);
            _lvCurrent.ShowItemToolTips = true;
            _lvCurrent.Location = new Point(20, 110);
            _lvCurrent.Size = new Size(ClientSize.Width - 40, 170);
            _lvCurrent.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lvCurrent.Columns.Add("名称", 180);
            _lvCurrent.Columns.Add("类型", 60);
            _lvCurrent.Columns.Add("目标", 350);
            _lvCurrent.Columns.Add("参数", 150);
            _lvCurrent.Enter += delegate { _activeList = 0; };
            _lvCurrent.SelectedIndexChanged += delegate { if (_activeList == 0) UpdateDetail(); };
            _lvCurrent.DoubleClick += delegate { OpenLocation(); };
            ContextMenuStrip curMenu = DetailUi.BuildStandardMenu(this,
                delegate { OpenLocation(); },
                delegate { UpdateDetail(); },
                delegate { return GetDetailText(); },
                delegate(string s) { _lblStatus.Text = s; });
            curMenu.Items.Add(new ToolStripSeparator());
            curMenu.Items.Add("打开目标程序位置", null, delegate { OpenTargetLocation(); });
            curMenu.Items.Add("删除所选（移入备份）", null, delegate { DeleteSelected(); });
            _lvCurrent.ContextMenuStrip = curMenu;
            Controls.Add(_lvCurrent);

            Button btnDelete = UiHelpers.MakeButton("删除所选（移入备份）", 172, 34, Theme.Accent, Color.White, delegate { DeleteSelected(); },
                "把上方列表中选中的“发送到”快捷方式移入本程序的隔离备份目录（先确认，不删除源程序）；之后可在下方已移入列表中选中并还原。");
            btnDelete.Location = new Point(20, 288);
            Controls.Add(btnDelete);

            Button btnRefresh = UiHelpers.MakeSecondaryButton("刷新", 80, 34, delegate { RefreshLists(); },
                "重新读取当前用户的“发送到”文件夹和已移除记录，刷新上下两个列表及详情（只读）。");
            btnRefresh.Location = new Point(202, 288);
            Controls.Add(btnRefresh);

            Button btnOpen = UiHelpers.MakeSecondaryButton("打开“发送到”文件夹", 164, 34, delegate { OpenFolder(); },
                "用资源管理器打开当前用户的“发送到”文件夹（%APPDATA%\\Microsoft\\Windows\\SendTo），可手动查看或添加快捷方式。");
            btnOpen.Location = new Point(292, 288);
            Controls.Add(btnOpen);

            Label l2 = UiHelpers.MakeLabel("已移入隔离备份（选择后点击还原）", 10f, FontStyle.Bold, Theme.TextPrimary);
            l2.AutoSize = true;
            l2.Location = new Point(20, 330);
            Controls.Add(l2);

            _lvRemoved = new ListView();
            UiHelpers.StyleListView(_lvRemoved);
            _lvRemoved.ShowItemToolTips = true;
            _lvRemoved.Location = new Point(20, 354);
            _lvRemoved.Size = new Size(ClientSize.Width - 40, 110);
            _lvRemoved.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lvRemoved.Columns.Add("名称", 180);
            _lvRemoved.Columns.Add("移除时间", 160);
            _lvRemoved.Columns.Add("原位置", 430);
            _lvRemoved.Enter += delegate { _activeList = 1; };
            _lvRemoved.SelectedIndexChanged += delegate { if (_activeList == 1) UpdateDetail(); };
            _lvRemoved.DoubleClick += delegate { OpenLocation(); };
            ContextMenuStrip remMenu = DetailUi.BuildStandardMenu(this,
                delegate { OpenLocation(); },
                delegate { UpdateDetail(); },
                delegate { return GetDetailText(); },
                delegate(string s) { _lblStatus.Text = s; });
            remMenu.Items.Add(new ToolStripSeparator());
            remMenu.Items.Add("还原所选", null, delegate { RestoreSelected(); });
            _lvRemoved.ContextMenuStrip = remMenu;
            Controls.Add(_lvRemoved);

            Label detailLabel = UiHelpers.MakeLabel("详情", 9.5f, FontStyle.Bold, Theme.TextPrimary);
            detailLabel.AutoSize = true;
            detailLabel.Location = new Point(20, 472);
            Controls.Add(detailLabel);

            _txtDetail = new TextBox();
            _txtDetail.Multiline = true;
            _txtDetail.ReadOnly = true;
            _txtDetail.ScrollBars = ScrollBars.Vertical;
            _txtDetail.Location = new Point(20, 494);
            _txtDetail.Size = new Size(ClientSize.Width - 40, 180);
            _txtDetail.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _txtDetail.BackColor = Color.White;
            _txtDetail.ForeColor = Theme.TextPrimary;
            _txtDetail.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            _txtDetail.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(_txtDetail);

            Button btnRestore = UiHelpers.MakeSecondaryButton("还原所选", 100, 32, delegate { RestoreSelected(); },
                "把下方“已移入隔离备份”列表中选中的快捷方式还原回当前用户的“发送到”文件夹，并刷新列表。");
            btnRestore.Location = new Point(20, ClientSize.Height - 48);
            btnRestore.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            Controls.Add(btnRestore);

            _lblStatus = new Label();
            _lblStatus.AutoSize = false;
            _lblStatus.Location = new Point(136, ClientSize.Height - 44);
            _lblStatus.Size = new Size(ClientSize.Width - 160, 26);
            _lblStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _lblStatus.Font = Theme.UiFontSmall;
            _lblStatus.ForeColor = Theme.TextSecondary;
            _lblStatus.BackColor = Color.Transparent;
            _lblStatus.Text = "就绪";
            Controls.Add(_lblStatus);

            Shown += delegate { RefreshLists(); };
        }

        private void RefreshLists()
        {
            List<SendToEntry> list = _manager.ListEntries();
            _lvCurrent.BeginUpdate();
            _lvCurrent.Items.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                SendToEntry e = list[i];
                ListViewItem lvi = new ListViewItem(e.Name + (e.IsOurEntry ? "（本工具入口）" : ""));
                lvi.SubItems.Add(e.EntryType);
                lvi.SubItems.Add(e.Target);
                lvi.SubItems.Add(e.Arguments);
                lvi.ToolTipText = BuildCurrentDetail(e);
                lvi.Tag = e;
                _lvCurrent.Items.Add(lvi);
            }
            _lvCurrent.EndUpdate();

            List<RemovedSendTo> removed = _manager.ListRemoved();
            _lvRemoved.BeginUpdate();
            _lvRemoved.Items.Clear();
            for (int i = removed.Count - 1; i >= 0; i--)
            {
                RemovedSendTo r = removed[i];
                ListViewItem lvi = new ListViewItem(r.Name);
                lvi.SubItems.Add(r.RemovedAt);
                lvi.SubItems.Add(r.OriginalPath);
                lvi.ToolTipText = BuildRemovedDetail(r);
                lvi.Tag = r;
                _lvRemoved.Items.Add(lvi);
            }
            _lvRemoved.EndUpdate();
            if (_lvCurrent.Items.Count > 0) _lvCurrent.Items[0].Selected = true;
            if (_lvRemoved.Items.Count > 0) _lvRemoved.Items[0].Selected = true;
            _activeList = 0;
            UpdateDetail();
            _lblStatus.Text = "当前 " + list.Count + " 项，隔离备份 " + removed.Count + " 项";
        }

        private static string BuildCurrentDetail(SendToEntry e)
        {
            if (e == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("名称：" + e.Name);
            sb.AppendLine("类型：" + e.EntryType);
            sb.AppendLine("是否本工具“编辑菜单”入口：" + (e.IsOurEntry ? "是" : "否"));
            sb.AppendLine("发送到快捷方式/文件完整路径：" + e.FullPath + " " + DetailUi.ExistsMark(e.FullPath));
            sb.AppendLine("目标程序完整路径：" + (string.IsNullOrEmpty(e.Target) ? "（无）" : (e.Target + " " + DetailUi.ExistsMark(e.Target))));
            sb.AppendLine("启动参数：" + (string.IsNullOrEmpty(e.Arguments) ? "（无）" : e.Arguments));
            sb.AppendLine("双击/右键“打开 / 定位位置”：在资源管理器中选中该快捷方式/文件。");
            return sb.ToString();
        }

        private static string BuildRemovedDetail(RemovedSendTo r)
        {
            if (r == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("名称：" + r.Name);
            sb.AppendLine("移除时间：" + r.RemovedAt);
            sb.AppendLine("记录 ID：" + r.Id);
            sb.AppendLine("原位置完整路径：" + r.OriginalPath + " " + DetailUi.ExistsMark(r.OriginalPath));
            sb.AppendLine("隔离备份完整路径：" + r.QuarantinePath + " " + DetailUi.ExistsMark(r.QuarantinePath));
            sb.AppendLine("双击/右键“打开 / 定位位置”：优先定位隔离备份文件；若不存在则打开原位置所在目录。");
            return sb.ToString();
        }

        private string GetDetailText()
        {
            if (_activeList == 1)
            {
                RemovedSendTo r = _lvRemoved.SelectedItems.Count > 0 ? _lvRemoved.SelectedItems[0].Tag as RemovedSendTo : null;
                return r == null ? "请选择一条已移除记录查看详情。" : BuildRemovedDetail(r);
            }
            SendToEntry e = _lvCurrent.SelectedItems.Count > 0 ? _lvCurrent.SelectedItems[0].Tag as SendToEntry : null;
            return e == null ? "请选择一条发送到项目查看详情。" : BuildCurrentDetail(e);
        }

        private void UpdateDetail()
        {
            if (_txtDetail != null) _txtDetail.Text = GetDetailText();
        }

        private void OpenLocation()
        {
            if (_activeList == 1)
            {
                RemovedSendTo r = _lvRemoved.SelectedItems.Count > 0 ? _lvRemoved.SelectedItems[0].Tag as RemovedSendTo : null;
                if (r == null) { _lblStatus.Text = "请先选择一条已移除记录。"; return; }
                string p = File.Exists(r.QuarantinePath) ? r.QuarantinePath : r.OriginalPath;
                if (DetailUi.OpenFileLocation(this, p)) _lblStatus.Text = "已在资源管理器中定位：" + p;
                return;
            }
            SendToEntry e = _lvCurrent.SelectedItems.Count > 0 ? _lvCurrent.SelectedItems[0].Tag as SendToEntry : null;
            if (e == null) { _lblStatus.Text = "请先选择一条发送到项目。"; return; }
            if (DetailUi.OpenFileLocation(this, e.FullPath)) _lblStatus.Text = "已在资源管理器中定位：" + e.FullPath;
        }

        private void OpenTargetLocation()
        {
            SendToEntry e = _lvCurrent.SelectedItems.Count > 0 ? _lvCurrent.SelectedItems[0].Tag as SendToEntry : null;
            if (e == null) { _lblStatus.Text = "请先选择一条发送到项目。"; return; }
            if (string.IsNullOrEmpty(e.Target)) { _lblStatus.Text = "该条目没有记录目标程序路径。"; return; }
            if (DetailUi.OpenFileLocation(this, e.Target)) _lblStatus.Text = "已在资源管理器中定位目标：" + e.Target;
        }

        private void DeleteSelected()
        {
            if (_lvCurrent.SelectedItems.Count == 0) { _lblStatus.Text = "请先选择要删除的发送到项。"; return; }
            SendToEntry e = _lvCurrent.SelectedItems[0].Tag as SendToEntry;
            if (e == null) return;
            if (e.IsOurEntry)
            {
                MessageBox.Show(this, "这是本工具的“编辑菜单”入口快捷方式，请在主窗口「入口设置」或「发送到」页管理，不要在这里删除。",
                    AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult c = MessageBox.Show(this, "确定从“发送到”菜单移除「" + e.Name + "」吗？\r\n\r\n" + e.FullPath
                + "\r\n\r\n会移入本程序隔离备份目录，不删除源程序，可在下方列表还原。",
                AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (c != DialogResult.Yes) return;
            OpResult r = _manager.Remove(e.FullPath);
            _lblStatus.Text = r.Message;
            if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            RefreshLists();
        }

        private void RestoreSelected()
        {
            if (_lvRemoved.SelectedItems.Count == 0) { _lblStatus.Text = "请先在下方选择一条已移除记录。"; return; }
            RemovedSendTo rec = _lvRemoved.SelectedItems[0].Tag as RemovedSendTo;
            if (rec == null) return;
            OpResult r = _manager.Restore(rec.Id);
            _lblStatus.Text = r.Message;
            if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            RefreshLists();
        }

        private void OpenFolder()
        {
            try
            {
                string dir = _manager.GetSendToDir();
                if (Directory.Exists(dir)) System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception ex)
            {
                _lblStatus.Text = "打开文件夹失败：" + ex.Message;
            }
        }
    }
}
