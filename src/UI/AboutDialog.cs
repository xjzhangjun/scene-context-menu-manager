using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ContextMenuEditor
{
    /// <summary>关于 / 出处：软件名称、作者、版权、反抄袭许可、数据位置与运行方式。</summary>
    public class AboutDialog : Form
    {
        private readonly AppBootstrap _app;
        private TextBox _txtInfo;
        private Label _lblStatus;

        public string InfoText { get { return _txtInfo == null ? "" : _txtInfo.Text; } }

        public AboutDialog(AppBootstrap app)
        {
            _app = app;
            Icon = Theme.AppIcon;
            BuildUi();
            RefreshInfo();
        }

        private void BuildUi()
        {
            Text = "关于 / 出处 - " + AppConstants.ProductName;
            ClientSize = new Size(760, 600);
            MinimumSize = new Size(700, 540);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.PageBg;
            Font = Theme.UiFont;

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 78;
            header.BackColor = Theme.SidebarBg;
            Controls.Add(header);

            Label title = new Label();
            title.Text = AppConstants.ProductName;
            title.AutoSize = true;
            title.Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold);
            title.ForeColor = Color.White;
            title.BackColor = Color.Transparent;
            title.Location = new Point(20, 12);
            header.Controls.Add(title);

            Label sub = new Label();
            sub.Text = "Win10 右键菜单现场编辑与管理工具 · 关于 / 出处";
            sub.AutoSize = true;
            sub.Font = Theme.UiFontSmall;
            sub.ForeColor = Theme.SidebarMuted;
            sub.BackColor = Color.Transparent;
            sub.Location = new Point(22, 46);
            header.Controls.Add(sub);

            _txtInfo = new TextBox();
            _txtInfo.Multiline = true;
            _txtInfo.ReadOnly = true;
            _txtInfo.ScrollBars = ScrollBars.Vertical;
            _txtInfo.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            _txtInfo.BackColor = Color.FromArgb(250, 253, 251);
            _txtInfo.ForeColor = Theme.TextPrimary;
            _txtInfo.BorderStyle = BorderStyle.FixedSingle;
            _txtInfo.Location = new Point(18, 94);
            _txtInfo.Size = new Size(724, 438);
            _txtInfo.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _txtInfo.TabStop = false;
            Controls.Add(_txtInfo);

            _lblStatus = new Label();
            _lblStatus.AutoSize = false;
            _lblStatus.Location = new Point(20, 552);
            _lblStatus.Size = new Size(470, 24);
            _lblStatus.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            _lblStatus.Font = Theme.UiFontSmall;
            _lblStatus.ForeColor = Theme.TextSecondary;
            _lblStatus.BackColor = Color.Transparent;
            _lblStatus.Text = "出处与版权声明随程序一起保存，可点击右侧按钮复制全文。";
            Controls.Add(_lblStatus);

            Button btnCopy = UiHelpers.MakeSecondaryButton("复制出处信息", 126, 34, delegate { CopyInfo(); },
                "把“关于 / 出处”窗口中的全部内容复制到剪贴板，包含软件名称、版本、作者、版权声明、使用许可、数据位置与运行方式。");
            btnCopy.Location = new Point(508, 546);
            btnCopy.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            Controls.Add(btnCopy);

            Button btnClose = UiHelpers.MakeSecondaryButton("关闭", 92, 34, delegate { Close(); },
                "关闭“关于 / 出处”窗口，不会修改任何设置或注册表。");
            btnClose.Location = new Point(650, 546);
            btnClose.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            Controls.Add(btnClose);

            Shown += delegate { btnClose.Focus(); };
        }

        private void RefreshInfo()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("软件名称：" + AppConstants.ProductName);
            sb.AppendLine("版本：V" + AppConstants.Version + "（构建日期：" + AppConstants.BuildDate + "）");
            sb.AppendLine("出处：" + AppConstants.OriginText);
            sb.AppendLine("源码位置：程序所在目录 src\\");
            sb.AppendLine("版权声明：" + AppConstants.CopyrightNotice);
            sb.AppendLine("使用许可：" + AppConstants.LicenseNotice);
            sb.AppendLine();
            sb.AppendLine("数据说明：配置、备份和日志仅保存在本机程序目录 data\\ 下。");
            sb.AppendLine("运行方式：仅写当前用户 HKCU，无服务、无托盘，点击“编辑菜单”才启动，关闭窗口即退出。");
            sb.AppendLine("安全说明：所有修改注册表的操作都会先自动备份，可在“备份与还原”或“撤销上次”中恢复。");
            sb.AppendLine();
            if (_app != null)
            {
                sb.AppendLine("当前程序：" + (_app.ExePath ?? ""));
                sb.AppendLine("数据目录：" + (_app.DataDir ?? ""));
            }
            _txtInfo.Text = sb.ToString();
            _txtInfo.SelectionLength = 0;
        }

        private void CopyInfo()
        {
            try
            {
                if (_txtInfo.TextLength > 0)
                {
                    Clipboard.SetText(_txtInfo.Text);
                    _lblStatus.Text = "出处信息已复制到剪贴板。";
                }
            }
            catch (Exception ex)
            {
                _lblStatus.Text = "复制失败：" + ex.Message;
            }
        }
    }
}
