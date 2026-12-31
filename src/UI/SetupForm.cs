using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public class SetupForm : Form
    {
        private readonly AppBootstrap _app;
        private readonly ShellVerbRegistrar _registrar;
        private readonly MenuItemAdder _adder;
        private readonly MenuItemBlocker _blocker;
        private readonly DiagnosticsService _diag;
        private readonly NewMenuManager _newMenu;
        private readonly SendToManager _sendTo;
        private readonly OpenWithManager _openWith;
        private readonly MenuAnalyzer _analyzer;

        private Panel _contentHost;
        private Panel[] _pages;
        private Button[] _navButtons;
        private Label _lblPageTitle;
        private Label _lblPageSub;
        private Label _lblBadge;
        private Label _lblStatus;
        private int _currentPage = -1;

        // 入口页
        private CheckBox[] _chkScenes;
        private Button _btnInstall;
        private Button _btnRepair;
        private Button _btnClose;
        private Label _lblEntryState;
        private Label _lblEntryDesc;
        private Label _lblEntryCount;
        private Label _lblExeInfo;

        // 已禁用页
        private ListView _lvDisabled;
        private Button _btnRestore;

        // 自建项页
        private ListView _lvAdded;
        private Button _btnAddEdit;
        private Button _btnEditItem;
        private Button _btnDeleteItem;

        // 备份页
        private ListView _lvBackup;
        private Button _btnRestoreBackup;

        // 诊断页
        private TextBox _txtDiag;
        private DiagReport _lastReport;

        // 新建菜单页
        private ListView _lvNewMenu;
        private Button _btnNewDisable;
        private Button _btnNewRestore;
        private TextBox _txtNewMenuDetail;

        // 发送到页
        private ListView _lvSendTo;
        private ListView _lvSendToRemoved;
        private TextBox _txtSendToDetail;
        private int _sendToActiveList = 0;

        // 打开方式页
        private TextBox _txtOpenWithExt;
        private ListView _lvOpenWith;
        private ListView _lvOpenWithRemoved;
        private TextBox _txtOpenWithDetail;
        private int _openWithActiveList = 0;

        // 已禁用 / 自建 / 备份页详情
        private TextBox _txtDisabledDetail;
        private TextBox _txtAddedDetail;
        private TextBox _txtBackupDetail;

        // 菜单分析器页
        private TextBox _txtAnalyzePath;
        private Label _lblAnalyzeSummary;
        private ListView _lvAnalyze;
        private TextBox _txtAnalyzeDetail;

        public SetupForm(AppBootstrap app)
        {
            _app = app;
            _registrar = new ShellVerbRegistrar(app.ExePath, app.Registry, app.BackupStore, app.SettingsStore, app.Settings, app.Logger);
            _adder = new MenuItemAdder(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
            _blocker = new MenuItemBlocker(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
            _diag = new DiagnosticsService(app, _registrar, _adder);
            _newMenu = new NewMenuManager(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
            _sendTo = new SendToManager(app.SettingsStore, app.Logger);
            _openWith = new OpenWithManager(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
            _analyzer = new MenuAnalyzer(app);
            _blocker.UpgradeLegacyRules();
            Icon = Theme.AppIcon;
            BuildUi();
            Shown += delegate { ShowPage(0); };
        }

        private void BuildUi()
        {
            Text = AppConstants.ProductName + " V" + AppConstants.Version;
            ClientSize = new Size(1040, 760);
            MinimumSize = new Size(980, 700);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.PageBg;
            Font = Theme.UiFont;

            // 左侧导航（显式坐标 + 锚点，避免 Dock 顺序造成重叠）
            Panel sidebar = new Panel();
            sidebar.Location = new Point(0, 0);
            sidebar.Size = new Size(204, ClientSize.Height);
            sidebar.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            sidebar.BackColor = Theme.SidebarBg;
            Controls.Add(sidebar);

            PictureBox brandPic = new PictureBox();
            brandPic.Size = new Size(38, 38);
            brandPic.Location = new Point(16, 18);
            brandPic.Image = Theme.AppIconBitmap;
            brandPic.SizeMode = PictureBoxSizeMode.Zoom;
            brandPic.BackColor = Color.Transparent;
            sidebar.Controls.Add(brandPic);

            Label brand = new Label();
            brand.Text = AppConstants.ProductName;
            brand.AutoSize = true;
            brand.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            brand.ForeColor = Color.White;
            brand.BackColor = Color.Transparent;
            brand.Location = new Point(62, 16);
            sidebar.Controls.Add(brand);

            Label brandSub = new Label();
            brandSub.Text = "Win10 现场编辑";
            brandSub.AutoSize = true;
            brandSub.Font = Theme.UiFontSmall;
            brandSub.ForeColor = Theme.SidebarMuted;
            brandSub.BackColor = Color.Transparent;
            brandSub.Location = new Point(63, 42);
            sidebar.Controls.Add(brandSub);

            string[] navTexts = new string[] { "入口设置", "新建菜单", "发送到", "打开方式", "已禁用项", "自建菜单项", "备份与还原", "菜单分析器", "诊断与日志" };
            _navButtons = new Button[navTexts.Length];
            for (int i = 0; i < navTexts.Length; i++)
            {
                int pageIndex = i;
                Button b = new Button();
                b.Text = "  " + navTexts[i];
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.BackColor = Theme.SidebarBg;
                b.ForeColor = Theme.SidebarText;
                b.Font = new Font("Microsoft YaHei UI", 10f, i == 0 ? FontStyle.Bold : FontStyle.Regular);
                b.Location = new Point(8, 102 + i * 42);
                b.Size = new Size(188, 38);
                b.Cursor = Cursors.Hand;
                b.TabStop = false;
                b.Click += delegate { ShowPage(pageIndex); };
                b.MouseEnter += delegate { if (_currentPage != pageIndex) b.BackColor = Theme.SidebarHover; };
                b.MouseLeave += delegate { if (_currentPage != pageIndex) b.BackColor = Theme.SidebarBg; };
                UiTips.Attach(b);
                _navButtons[i] = b;
                sidebar.Controls.Add(b);
            }

            Label sideFoot = new Label();
            sideFoot.Text = "V" + AppConstants.Version + "\r\n仅写 HKCU · 无服务 · 无托盘\r\n关闭窗口即退出进程";
            sideFoot.AutoSize = false;
            sideFoot.Size = new Size(184, 70);
            sideFoot.Location = new Point(18, 610);
            sideFoot.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            sideFoot.Font = Theme.UiFontSmall;
            sideFoot.ForeColor = Theme.SidebarMuted;
            sideFoot.BackColor = Color.Transparent;
            sidebar.Controls.Add(sideFoot);

            Button btnAbout = UiHelpers.MakeSecondaryButton("关于 / 出处", 174, 34, delegate { ShowAbout(); },
                "打开“关于 / 出处”窗口：查看软件名称、版本与构建日期、作者出处（低调哥 原创开发）、版权声明、反抄袭使用许可、源码位置、数据保存位置和运行方式，并可一键复制全部出处信息。");
            btnAbout.Location = new Point(16, 566);
            btnAbout.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            sidebar.Controls.Add(btnAbout);

            // 顶部标题栏
            Panel header = new Panel();
            header.Location = new Point(204, 0);
            header.Size = new Size(ClientSize.Width - 204, 84);
            header.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            header.BackColor = Theme.PageBg;
            header.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Border, 1)) e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
                using (SolidBrush sb = new SolidBrush(Theme.Accent))
                    e.Graphics.FillRectangle(sb, 24, 24, 4, 28);
            };
            Controls.Add(header);

            _lblPageTitle = new Label();
            _lblPageTitle.AutoSize = true;
            _lblPageTitle.Font = Theme.TitleFont;
            _lblPageTitle.ForeColor = Theme.TextPrimary;
            _lblPageTitle.BackColor = Color.Transparent;
            _lblPageTitle.Location = new Point(38, 18);
            header.Controls.Add(_lblPageTitle);

            _lblPageSub = new Label();
            _lblPageSub.AutoSize = false;
            _lblPageSub.Font = Theme.UiFontSmall;
            _lblPageSub.ForeColor = Theme.TextSecondary;
            _lblPageSub.BackColor = Color.Transparent;
            _lblPageSub.Location = new Point(40, 52);
            _lblPageSub.Size = new Size(620, 22);
            header.Controls.Add(_lblPageSub);

            _lblBadge = new Label();
            _lblBadge.AutoSize = false;
            _lblBadge.Size = new Size(126, 28);
            _lblBadge.TextAlign = ContentAlignment.MiddleCenter;
            _lblBadge.Font = Theme.UiFontBold;
            _lblBadge.Location = new Point(680, 26);
            _lblBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            header.Controls.Add(_lblBadge);

            // 底部状态栏
            Panel statusBar = new Panel();
            statusBar.Location = new Point(204, ClientSize.Height - 34);
            statusBar.Size = new Size(ClientSize.Width - 204, 34);
            statusBar.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            statusBar.BackColor = Color.White;
            statusBar.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Border, 1)) e.Graphics.DrawLine(pen, 0, 0, statusBar.Width, 0);
            };
            Controls.Add(statusBar);

            _lblStatus = new Label();
            _lblStatus.AutoSize = false;
            _lblStatus.Location = new Point(28, 8);
            _lblStatus.Size = new Size(760, 20);
            _lblStatus.Font = Theme.UiFontSmall;
            _lblStatus.ForeColor = Theme.TextSecondary;
            _lblStatus.BackColor = Color.Transparent;
            _lblStatus.Text = "就绪";
            statusBar.Controls.Add(_lblStatus);

            Label statusRight = new Label();
            statusRight.Text = "数据目录：" + _app.DataDir;
            statusRight.AutoSize = false;
            statusRight.TextAlign = ContentAlignment.MiddleRight;
            statusRight.Location = new Point(428, 8);
            statusRight.Size = new Size(392, 20);
            statusRight.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            statusRight.Font = Theme.UiFontSmall;
            statusRight.ForeColor = Theme.TextMuted;
            statusRight.BackColor = Color.Transparent;
            statusBar.Controls.Add(statusRight);

            _contentHost = new Panel();
            _contentHost.Location = new Point(204, 84);
            _contentHost.Size = new Size(ClientSize.Width - 204, ClientSize.Height - 118);
            _contentHost.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _contentHost.BackColor = Theme.PageBg;
            Controls.Add(_contentHost);

            _pages = new Panel[9];
            _pages[0] = BuildEntryPage();
            _pages[1] = BuildNewMenuPage();
            _pages[2] = BuildSendToPage();
            _pages[3] = BuildOpenWithPage();
            _pages[4] = BuildDisabledPage();
            _pages[5] = BuildAddedPage();
            _pages[6] = BuildBackupPage();
            _pages[7] = BuildAnalyzerPage();
            _pages[8] = BuildDiagnosticsPage();
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].Visible = false;
                _contentHost.Controls.Add(_pages[i]);
            }
        }

        private void SetStatus(string text)
        {
            _lblStatus.Text = text ?? "";
        }

        private void SetBadge(string text, Color back, Color fore)
        {
            _lblBadge.Text = text;
            _lblBadge.BackColor = back;
            _lblBadge.ForeColor = fore;
        }

        private void ShowPage(int index)
        {
            if (index < 0 || index >= _pages.Length) return;
            _currentPage = index;
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].Visible = (i == index);
                if (i == index)
                {
                    _pages[i].BringToFront();
                    _pages[i].AutoScrollPosition = new Point(0, 0);
                }
                Button b = _navButtons[i];
                b.BackColor = (i == index) ? Theme.SidebarActive : Theme.SidebarBg;
                b.ForeColor = (i == index) ? Color.White : Theme.SidebarText;
                b.Font = new Font("Microsoft YaHei UI", 10f, i == index ? FontStyle.Bold : FontStyle.Regular);
            }
            try
            {
                switch (index)
                {
                    case 0:
                        _lblPageTitle.Text = "入口设置";
                        _lblPageSub.Text = "在右键菜单最底部加入“编辑菜单”，点击才启动，不常驻、不占资源";
                        RefreshEntry();
                        break;
                    case 1:
                        _lblPageTitle.Text = "新建菜单";
                        _lblPageSub.Text = "管理右键“新建”子菜单里的模板项，可禁用不需要的新建类型并随时恢复";
                        SetBadge("ShellNew", Theme.AccentLight, Theme.Accent);
                        RefreshNewMenu();
                        break;
                    case 2:
                        _lblPageTitle.Text = "发送到";
                        _lblPageSub.Text = "管理右键“发送到”子菜单里的快捷方式；删除项会移入隔离备份，可还原";
                        SetBadge("可还原", Theme.SuccessLight, Theme.Success);
                        RefreshSendTo();
                        break;
                    case 3:
                        _lblPageTitle.Text = "打开方式";
                        _lblPageSub.Text = "按文件扩展名查看并移除“打开方式”列表中的候选程序（不卸载软件）";
                        SetBadge("按扩展名", Theme.WarnLight, Theme.Warn);
                        RefreshOpenWith();
                        break;
                    case 4:
                        _lblPageTitle.Text = "已禁用项";
                        _lblPageSub.Text = "查看永久屏蔽的 Shell 扩展和注册表菜单项，并可逐项恢复";
                        SetBadge("当前用户", Theme.AccentLight, Theme.Accent);
                        RefreshDisabled();
                        break;
                    case 5:
                        _lblPageTitle.Text = "自建菜单项";
                        _lblPageSub.Text = "现场添加的菜单项统一在这里管理，默认写到所有文件（*）";
                        SetBadge("可编辑", Theme.SuccessLight, Theme.Success);
                        RefreshAdded();
                        break;
                    case 6:
                        _lblPageTitle.Text = "备份与还原";
                        _lblPageSub.Text = "所有写入前都会自动备份；也可以导出/导入规则包用于换机迁移";
                        SetBadge("可回滚", Theme.WarnLight, Theme.Warn);
                        RefreshBackups();
                        break;
                    case 7:
                        _lblPageTitle.Text = "菜单分析器";
                        _lblPageSub.Text = "选文件：分析该文件右键菜单来源；选文件夹：分析文件夹图标和文件夹空白处右键菜单来源";
                        SetBadge("来源分析", Theme.AccentLight, Theme.Accent);
                        break;
                    case 8:
                        _lblPageTitle.Text = "诊断与日志";
                        _lblPageSub.Text = "检查入口、屏蔽记录、自建项、冲突检测与注册表是否一致，支持一键修复入口";
                        SetBadge("健康检查", Theme.SoftGray, Theme.TextSecondary);
                        RunDiagnostics();
                        break;
                }
            }
            catch (Exception ex)
            {
                _app.Logger.Error("刷新页面失败", ex);
                SetStatus("刷新页面失败：" + ex.Message);
            }
        }

        // ==================== 入口设置页 ====================
        private Panel BuildEntryPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.PageBg;
            page.AutoScroll = true;
            page.Size = new Size(836, 582);

            RoundedPanel card = new RoundedPanel();
            card.BackColor = Color.White;
            card.CornerRadius = 14;
            card.Location = new Point(24, 12);
            card.Size = new Size(784, 338);
            card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            page.Controls.Add(card);

            PictureBox iconPic = new PictureBox();
            iconPic.Location = new Point(24, 22);
            iconPic.Size = new Size(48, 48);
            iconPic.Image = Theme.AppIconBitmap;
            iconPic.SizeMode = PictureBoxSizeMode.Zoom;
            iconPic.BackColor = Color.Transparent;
            card.Controls.Add(iconPic);

            _lblEntryState = new Label();
            _lblEntryState.AutoSize = true;
            _lblEntryState.Font = Theme.CardTitleFont;
            _lblEntryState.ForeColor = Theme.TextPrimary;
            _lblEntryState.BackColor = Color.Transparent;
            _lblEntryState.Location = new Point(86, 24);
            card.Controls.Add(_lblEntryState);

            _lblEntryDesc = new Label();
            _lblEntryDesc.AutoSize = false;
            _lblEntryDesc.Location = new Point(87, 54);
            _lblEntryDesc.Size = new Size(670, 42);
            _lblEntryDesc.Font = Theme.UiFontSmall;
            _lblEntryDesc.ForeColor = Theme.TextSecondary;
            _lblEntryDesc.BackColor = Color.Transparent;
            card.Controls.Add(_lblEntryDesc);

            _btnInstall = UiHelpers.MakeButton("安装到右键菜单", 150, 40, Theme.Accent, Color.White, delegate { OnInstallClick(); },
                "按下方勾选的入口场景安装“编辑菜单”入口：写入对应的注册表项和“发送到”快捷方式，并把入口命令指向当前程序所在路径。安装前自动备份；已安装的类型会显示为“重新安装入口”，缺失部分会显示为“补装缺失入口”。");
            _btnInstall.Location = new Point(26, 110);
            card.Controls.Add(_btnInstall);

            _btnRepair = UiHelpers.MakeSecondaryButton("修复入口 / 重新指向", 168, 40, delegate { OnRepairClick(); },
                "对全部 10 类入口执行修复：重新写入并校验“编辑菜单”注册表项和“发送到”快捷方式，把入口命令重新指向当前程序所在路径。用于入口丢失、仍指向旧路径或右键不显示“编辑菜单”的情况；写入前自动备份，不会修改其他右键菜单项。");
            _btnRepair.Location = new Point(188, 110);
            card.Controls.Add(_btnRepair);

            _btnClose = UiHelpers.MakeSecondaryButton("关闭入口", 110, 40, delegate { OnCloseClick(); },
                "删除所有已安装位置的“编辑菜单”注册表项和“发送到”快捷方式（先自动备份并二次确认）。关闭后右键不再出现“编辑菜单”，但仍可随时在本窗口重新安装。");
            _btnClose.Location = new Point(368, 110);
            card.Controls.Add(_btnClose);

            _lblEntryCount = new Label();
            _lblEntryCount.AutoSize = true;
            _lblEntryCount.Font = Theme.UiFontBold;
            _lblEntryCount.ForeColor = Theme.TextPrimary;
            _lblEntryCount.BackColor = Color.Transparent;
            _lblEntryCount.Location = new Point(28, 168);
            card.Controls.Add(_lblEntryCount);

            _lblExeInfo = new Label();
            _lblExeInfo.AutoSize = false;
            _lblExeInfo.Location = new Point(28, 190);
            _lblExeInfo.Size = new Size(720, 140);
            _lblExeInfo.Font = Theme.UiFontSmall;
            _lblExeInfo.ForeColor = Theme.TextSecondary;
            _lblExeInfo.BackColor = Color.Transparent;
            card.Controls.Add(_lblExeInfo);

            RoundedPanel scenes = new RoundedPanel();
            scenes.BackColor = Color.White;
            scenes.CornerRadius = 14;
            scenes.Location = new Point(24, 358);
            List<SceneDef> defs = ShellVerbRegistrar.GetScenes();
            scenes.Size = new Size(784, 76 + defs.Count * 30 + 64);
            scenes.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            page.Controls.Add(scenes);

            Label scenesTitle = UiHelpers.MakeLabel("入口覆盖场景（安装时勾选）", 11f, FontStyle.Bold, Theme.TextPrimary);
            scenesTitle.Location = new Point(22, 16);
            scenes.Controls.Add(scenesTitle);

            _chkScenes = new CheckBox[defs.Count];
            for (int i = 0; i < defs.Count; i++)
            {
                CheckBox cb = new CheckBox();
                cb.Text = defs[i].Title + "  —  " + defs[i].Description;
                cb.AutoSize = false;
                cb.Size = new Size(742, 28);
                cb.Location = new Point(24, 47 + i * 30);
                cb.Font = Theme.UiFont;
                cb.ForeColor = Theme.TextPrimary;
                cb.BackColor = Color.Transparent;
                cb.Checked = true;
                cb.Tag = defs[i].Id;
                _chkScenes[i] = cb;
                scenes.Controls.Add(cb);
            }

            Label hint = new Label();
            hint.Text = "说明：入口固定写到当前用户 HKCU，不需要管理员权限；关闭程序后不保留任何进程、服务、托盘或开机启动。\r\n" +
                "所有写入前自动备份，可在「备份与还原」中回滚。";
            hint.AutoSize = false;
            hint.Location = new Point(24, 47 + defs.Count * 30 + 10);
            hint.Size = new Size(736, 48);
            hint.Font = Theme.UiFontSmall;
            hint.ForeColor = Theme.TextSecondary;
            hint.BackColor = Color.Transparent;
            scenes.Controls.Add(hint);

            return page;
        }

        private List<string> GetSelectedSceneIds()
        {
            List<string> ids = new List<string>();
            for (int i = 0; i < _chkScenes.Length; i++)
            {
                if (_chkScenes[i].Checked) ids.Add(_chkScenes[i].Tag as string);
            }
            return ids;
        }

        private void RefreshEntry()
        {
            List<SceneStatus> statuses = _registrar.GetAllStatuses();
            int complete = 0;
            int partial = 0;
            StringBuilder detail = new StringBuilder();
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Complete) complete++;
                else if (statuses[i].KeyExists) partial++;
                detail.AppendLine("· " + statuses[i].Scene.Title + "：" +
                    (statuses[i].Complete ? "已生效" : (statuses[i].KeyExists ? "需修复（命令不匹配或配置不完整）" : "未安装")));
            }

            if (complete == 0)
            {
                _lblEntryState.Text = "尚未安装右键入口";
                _lblEntryDesc.Text = "安装后，在 " + statuses.Count + " 类位置右键菜单的最底部会出现“编辑菜单”（“发送到”子菜单内按名称排序）。平时不运行任何程序，只有点击它才启动本工具，关闭窗口即退出。";
                _btnInstall.Text = "安装到右键菜单";
                _btnRepair.Enabled = false;
                _btnClose.Enabled = false;
                SetBadge("未安装", Theme.SoftGray, Theme.TextSecondary);
            }
            else if (complete == statuses.Count && partial == 0)
            {
                _lblEntryState.Text = "右键入口已安装并指向当前程序";
                _lblEntryDesc.Text = "“编辑菜单”已在 " + statuses.Count + " 类位置生效（“发送到”子菜单内为快捷方式按名称排序）。点击后会按当前对象真实 Shell 上下文重建同位置菜单，删除操作先备份。";
                _btnInstall.Text = "重新安装入口";
                _btnRepair.Enabled = true;
                _btnClose.Enabled = true;
                SetBadge("已安装", Theme.SuccessLight, Theme.Success);
            }
            else
            {
                _lblEntryState.Text = "入口不完整或指向旧路径";
                _lblEntryDesc.Text = "检测到部分入口缺失，或命令指向了旧位置/旧电脑路径。点击“修复入口 / 重新指向”可全部改写为当前 EXE。";
                _btnInstall.Text = "补装缺失入口";
                _btnRepair.Enabled = true;
                _btnClose.Enabled = true;
                SetBadge("需要修复", Theme.WarnLight, Theme.Warn);
            }

            _lblEntryCount.Text = "当前生效 " + complete + " / " + statuses.Count + " 个入口";
            _lblExeInfo.Text = "当前程序：" + _app.ExePath + "\r\n数据目录：" + _app.DataDir + "\r\n" + detail.ToString().Trim();

            for (int i = 0; i < statuses.Count && i < _chkScenes.Length; i++)
            {
                _chkScenes[i].Checked = statuses[i].Complete || complete == 0;
            }
        }

        private void ShowAbout()
        {
            using (AboutDialog dlg = new AboutDialog(_app))
            {
                dlg.ShowDialog(this);
            }
        }

        private void OnInstallClick()
        {
            List<string> ids = GetSelectedSceneIds();
            if (ids.Count == 0)
            {
                SetStatus("请至少勾选一个入口场景。");
                return;
            }
            Cursor = Cursors.WaitCursor;
            try
            {
                OpResult r = _registrar.Install(ids, "install-entry", "主窗口安装入口");
                SetStatus(r.Ok ? r.Message + (string.IsNullOrEmpty(r.Detail) ? "" : "；备份 " + r.Detail) : "安装失败：" + r.Message);
                if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            RefreshEntry();
        }

        private void OnRepairClick()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                OpResult r = _registrar.Install(null, "repair-entry", "修复全部入口并重新指向当前程序");
                SetStatus(r.Ok ? r.Message + "（全部 " + ShellVerbRegistrar.GetScenes().Count + " 类）" : "修复失败：" + r.Message);
                if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            RefreshEntry();
        }

        private void OnCloseClick()
        {
            DialogResult c = MessageBox.Show(this,
                "关闭入口会删除所有已安装位置的“编辑菜单”注册表项与发送到快捷方式（会先自动备份）。\r\n关闭后仍可在本窗口重新安装。继续吗？",
                AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (c != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            try
            {
                OpResult r = _registrar.CloseEntry();
                SetStatus(r.Ok ? r.Message + (string.IsNullOrEmpty(r.Detail) ? "" : "；备份 " + r.Detail) : "关闭失败：" + r.Message);
                if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            RefreshEntry();
        }

        // ==================== 通用列表详情区 ====================
        private static TextBox AddDetailArea(Panel page, string caption, int y, int height)
        {
            Label lbl = new Label();
            lbl.Text = caption + "（单击条目看详情；双击或右键可打开并定位文件/注册表）";
            lbl.AutoSize = false;
            lbl.Location = new Point(24, y);
            lbl.Size = new Size(784, 20);
            lbl.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            lbl.Font = Theme.UiFontSmall;
            lbl.ForeColor = Theme.TextSecondary;
            lbl.BackColor = Color.Transparent;
            page.Controls.Add(lbl);

            TextBox box = new TextBox();
            box.Multiline = true;
            box.ReadOnly = true;
            box.ScrollBars = ScrollBars.Vertical;
            box.Location = new Point(24, y + 22);
            box.Size = new Size(784, height - 22);
            box.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            box.BackColor = Color.White;
            box.ForeColor = Theme.TextPrimary;
            box.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            box.BorderStyle = BorderStyle.FixedSingle;
            box.Text = "";
            page.Controls.Add(box);
            return box;
        }

        private void SetDetailText(TextBox box, string text)
        {
            if (box != null) box.Text = (text ?? "").Replace("\n", "\r\n");
        }

        // ==================== 新建菜单页 ====================
        private Panel BuildNewMenuPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.PageBg;
            page.Size = new Size(836, 582);

            Button btnRefresh = UiHelpers.MakeSecondaryButton("刷新", 76, 34, delegate { RefreshNewMenu(); },
                "重新扫描当前用户的“新建”菜单项并刷新上方列表与详情（只读，不修改注册表）。");
            btnRefresh.Location = new Point(24, 8);
            page.Controls.Add(btnRefresh);

            _btnNewDisable = UiHelpers.MakeButton("禁用所选", 100, 34, Theme.Accent, Color.White, delegate { OnNewDisableClick(); });
            _btnNewDisable.Location = new Point(110, 8);
            page.Controls.Add(_btnNewDisable);

            _btnNewRestore = UiHelpers.MakeSecondaryButton("恢复所选", 100, 34, delegate { OnNewRestoreClick(); });
            _btnNewRestore.Location = new Point(220, 8);
            page.Controls.Add(_btnNewRestore);

            Label tip = new Label();
            tip.Text = "禁用原理：在 HKCU\\Software\\Classes\\<类型>\\ShellNew 写入 LegacyDisable，不改文件关联；恢复时按备份还原。";
            tip.AutoSize = false;
            tip.Size = new Size(420, 34);
            tip.TextAlign = ContentAlignment.MiddleLeft;
            tip.Font = Theme.UiFontSmall;
            tip.ForeColor = Theme.TextSecondary;
            tip.Location = new Point(336, 8);
            page.Controls.Add(tip);

            _lvNewMenu = new ListView();
            UiHelpers.StyleListView(_lvNewMenu);
            _lvNewMenu.ShowItemToolTips = true;
            _lvNewMenu.Location = new Point(24, 52);
            _lvNewMenu.Size = new Size(784, 286);
            _lvNewMenu.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lvNewMenu.Columns.Add("显示名称", 180);
            _lvNewMenu.Columns.Add("注册表类名", 130);
            _lvNewMenu.Columns.Add("模板类型", 200);
            _lvNewMenu.Columns.Add("来源", 90);
            _lvNewMenu.Columns.Add("状态", 150);
            _lvNewMenu.SelectedIndexChanged += delegate { UpdateNewMenuDetail(); };
            _lvNewMenu.DoubleClick += delegate { OpenNewMenuLocation(); };
            ContextMenuStrip menu = DetailUi.BuildStandardMenu(this,
                delegate { OpenNewMenuLocation(); },
                delegate { UpdateNewMenuDetail(); },
                delegate { return GetNewMenuDetailText(); },
                delegate(string s) { SetStatus(s); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("禁用所选", null, delegate { OnNewDisableClick(); });
            menu.Items.Add("恢复所选", null, delegate { OnNewRestoreClick(); });
            _lvNewMenu.ContextMenuStrip = menu;
            page.Controls.Add(_lvNewMenu);
            _txtNewMenuDetail = AddDetailArea(page, "详情", 352, 174);
            return page;
        }

        private NewMenuItem GetSelectedNewItem()
        {
            if (_lvNewMenu == null || _lvNewMenu.SelectedItems.Count == 0) return null;
            return _lvNewMenu.SelectedItems[0].Tag as NewMenuItem;
        }

        private string BuildNewMenuDetail(NewMenuItem it)
        {
            if (it == null) return "请选择一条新建菜单项查看详情。";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("显示名称：" + it.DisplayName);
            sb.AppendLine("注册表类名：" + it.ClassName);
            sb.AppendLine("模板类型：" + (string.IsNullOrEmpty(it.TemplateInfo) ? "（无）" : it.TemplateInfo));
            sb.AppendLine("来源：" + it.SourceHive);
            sb.AppendLine("状态：" + (it.IsDisabled ? ("已禁用" + (string.IsNullOrEmpty(it.Note) ? "" : "（" + it.Note + "）")) : "启用"));
            sb.AppendLine("本工具规则 ID：" + (string.IsNullOrEmpty(it.RuleId) ? "（无，非本工具禁用）" : it.RuleId));
            string hkcuPath = "HKEY_CURRENT_USER\\Software\\Classes\\" + it.ClassName + "\\ShellNew";
            string hklmPath = "HKEY_LOCAL_MACHINE\\SOFTWARE\\Classes\\" + it.ClassName + "\\ShellNew";
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + it.ClassName + @"\ShellNew", false))
                {
                    if (k != null)
                    {
                        sb.AppendLine("HKCU 注册表路径：" + hkcuPath + " [存在]");
                        sb.AppendLine("HKCU LegacyDisable：" + (k.GetValue("LegacyDisable", null) != null ? "存在" : "不存在"));
                        AppendShellNewValues(sb, k, "HKCU");
                    }
                    else sb.AppendLine("HKCU 注册表路径：" + hkcuPath + " [不存在]");
                }
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\" + it.ClassName + @"\ShellNew", false))
                {
                    if (k != null)
                    {
                        sb.AppendLine("HKLM 注册表路径：" + hklmPath + " [存在]");
                        AppendShellNewValues(sb, k, "HKLM");
                    }
                    else sb.AppendLine("HKLM 注册表路径：" + hklmPath + " [不存在]");
                }
            }
            catch { }
            sb.AppendLine("可写注册表路径（本工具禁用/恢复操作位置）：" + DetailUi.NormalizeRegPath(it.WritablePath));
            sb.AppendLine("双击/右键“打开位置”：按 HKCU → HKLM 顺序在 regedit 中定位实际 ShellNew 键。");
            return sb.ToString();
        }

        private static void AppendShellNewValues(StringBuilder sb, RegistryKey k, string hive)
        {
            string[] names = k.GetValueNames();
            for (int i = 0; i < names.Length; i++)
            {
                string n = names[i] ?? "";
                if (string.Equals(n, "LegacyDisable", StringComparison.OrdinalIgnoreCase)) continue;
                string v = "";
                try { v = Convert.ToString(k.GetValue(n, null) ?? ""); } catch { }
                sb.AppendLine("  " + hive + " 值 " + (n.Length == 0 ? "(默认)" : n) + " = " + v);
            }
        }

        private string GetNewMenuDetailText()
        {
            NewMenuItem it = GetSelectedNewItem();
            return it == null ? "" : BuildNewMenuDetail(it);
        }

        private void UpdateNewMenuDetail()
        {
            SetDetailText(_txtNewMenuDetail, BuildNewMenuDetail(GetSelectedNewItem()));
        }

        private void OpenNewMenuLocation()
        {
            NewMenuItem it = GetSelectedNewItem();
            if (it == null) { SetStatus("请先选择一个新建菜单项。"); return; }
            string hkcu = "HKEY_CURRENT_USER\\Software\\Classes\\" + it.ClassName + "\\ShellNew";
            string hklm = "HKEY_LOCAL_MACHINE\\SOFTWARE\\Classes\\" + it.ClassName + "\\ShellNew";
            bool userExists = false, machineExists = false;
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + it.ClassName + @"\ShellNew", false)) userExists = k != null; } catch { }
            try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\" + it.ClassName + @"\ShellNew", false)) machineExists = k != null; } catch { }
            string target = userExists ? hkcu : (machineExists ? hklm : DetailUi.NormalizeRegPath(it.WritablePath));
            if (DetailUi.OpenRegistryLocation(this, target)) SetStatus("已在注册表中定位：" + target);
        }

        private void RefreshNewMenu()
        {
            if (_lvNewMenu == null) return;
            List<NewMenuItem> items = _newMenu.ListItems();
            _lvNewMenu.BeginUpdate();
            _lvNewMenu.Items.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                NewMenuItem it = items[i];
                ListViewItem lvi = new ListViewItem(it.DisplayName);
                lvi.SubItems.Add(it.ClassName);
                lvi.SubItems.Add(it.TemplateInfo);
                lvi.SubItems.Add(it.SourceHive);
                lvi.SubItems.Add(it.IsDisabled ? ("已禁用" + (it.Note.Length > 0 ? "（" + it.Note + "）" : "")) : "启用");
                if (it.IsDisabled) lvi.ForeColor = Theme.TextMuted;
                lvi.ToolTipText = BuildNewMenuDetail(it);
                lvi.Tag = it;
                _lvNewMenu.Items.Add(lvi);
            }
            _lvNewMenu.EndUpdate();
            if (_lvNewMenu.Items.Count > 0) _lvNewMenu.Items[0].Selected = true;
            UpdateNewMenuDetail();
            SetStatus("新建菜单共 " + items.Count + " 项（其中已禁用 " + CountDisabledNew(items) + " 项）");
        }

        private static int CountDisabledNew(List<NewMenuItem> items)
        {
            int n = 0;
            for (int i = 0; i < items.Count; i++) if (items[i].IsDisabled) n++;
            return n;
        }

        private void OnNewDisableClick()
        {
            if (_lvNewMenu.SelectedItems.Count == 0) { SetStatus("请先选择一个新建菜单项。"); return; }
            NewMenuItem it = _lvNewMenu.SelectedItems[0].Tag as NewMenuItem;
            if (it == null) return;
            if (it.IsDisabled) { SetStatus("该新建菜单项已处于禁用状态。"); return; }
            DialogResult c = MessageBox.Show(this, "确定禁用“新建”菜单里的「" + it.DisplayName + "」（" + it.ClassName + "）吗？\r\n\r\n"
                + "将在 HKCU 写入 LegacyDisable 标记并先自动备份，不会删除文件关联；之后可在本页点击“恢复所选”还原。",
                AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (c != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            try
            {
                OpResult r = _newMenu.Disable(it);
                SetStatus(r.Ok ? r.Message : "禁用失败：" + r.Message);
                if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { Cursor = Cursors.Default; }
            RefreshNewMenu();
        }

        private void OnNewRestoreClick()
        {
            if (_lvNewMenu.SelectedItems.Count == 0) { SetStatus("请先选择一个新建菜单项。"); return; }
            NewMenuItem it = _lvNewMenu.SelectedItems[0].Tag as NewMenuItem;
            if (it == null) return;
            if (!it.IsDisabled) { SetStatus("该新建菜单项当前是启用状态，无需恢复。"); return; }
            if (string.IsNullOrEmpty(it.RuleId))
            {
                MessageBox.Show(this, "该禁用标记不是由本工具写入的（找不到本工具规则/备份），为避免误改其他工具设置，本页不自动恢复。",
                    AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult c = MessageBox.Show(this, "确定恢复“新建”菜单里的「" + it.DisplayName + "」吗？",
                AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (c != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            try
            {
                OpResult r = _newMenu.Restore(it.RuleId);
                SetStatus(r.Ok ? r.Message : "恢复失败：" + r.Message);
                if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { Cursor = Cursors.Default; }
            RefreshNewMenu();
        }

        // ==================== 发送到页 ====================
        private Panel BuildSendToPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.PageBg;
            page.Size = new Size(836, 582);

            Button btnRefresh = UiHelpers.MakeSecondaryButton("刷新", 70, 34, delegate { RefreshSendTo(); },
                "重新读取当前用户的“发送到”文件夹和已移除记录，刷新上下两个列表及详情（只读）。");
            btnRefresh.Location = new Point(24, 8);
            page.Controls.Add(btnRefresh);

            Button btnDelete = UiHelpers.MakeButton("删除所选", 96, 34, Theme.Accent, Color.White, delegate { OnSendToDeleteClick(); },
                "把上方“发送到”列表选中的快捷方式移入本程序的隔离备份目录（先确认，不删除源程序），之后可在下方“已移入隔离备份”中选中并还原。");
            btnDelete.Location = new Point(102, 8);
            page.Controls.Add(btnDelete);

            Button btnRestore = UiHelpers.MakeSecondaryButton("还原所选", 96, 34, delegate { OnSendToRestoreClick(); },
                "把下方“已移入隔离备份”列表中选中的快捷方式还原回当前用户的“发送到”文件夹，并刷新列表。");
            btnRestore.Location = new Point(206, 8);
            page.Controls.Add(btnRestore);

            Button btnAddEntry = UiHelpers.MakeSecondaryButton("添加/修复编辑入口", 142, 34, delegate { OnSendToInstallEntryClick(); },
                "只在“发送到”子菜单中写入或修复本工具的“编辑菜单”快捷方式，使它重新出现在“发送到”列表中；写入前自动备份。");
            btnAddEntry.Location = new Point(310, 8);
            page.Controls.Add(btnAddEntry);

            Button btnOpen = UiHelpers.MakeSecondaryButton("打开发送到文件夹", 142, 34, delegate { OpenFolder(_sendTo.GetSendToDir()); },
                "用资源管理器打开当前用户的“发送到”文件夹（%APPDATA%\\Microsoft\\Windows\\SendTo），可手动查看或添加快捷方式。");
            btnOpen.Location = new Point(460, 8);
            page.Controls.Add(btnOpen);

            Label tip = new Label();
            tip.Text = "删除只是把快捷方式移入本程序隔离备份目录，可随时还原；不会删除源程序。";
            tip.AutoSize = false;
            tip.Size = new Size(280, 34);
            tip.Font = Theme.UiFontSmall;
            tip.ForeColor = Theme.TextSecondary;
            tip.Location = new Point(606, 8);
            page.Controls.Add(tip);

            _lvSendTo = new ListView();
            UiHelpers.StyleListView(_lvSendTo);
            _lvSendTo.ShowItemToolTips = true;
            _lvSendTo.Location = new Point(24, 52);
            _lvSendTo.Size = new Size(784, 210);
            _lvSendTo.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lvSendTo.Columns.Add("名称", 170);
            _lvSendTo.Columns.Add("类型", 70);
            _lvSendTo.Columns.Add("目标", 380);
            _lvSendTo.Columns.Add("参数", 120);
            _lvSendTo.Enter += delegate { _sendToActiveList = 0; };
            _lvSendTo.SelectedIndexChanged += delegate { if (_sendToActiveList == 0) UpdateSendToDetail(); };
            _lvSendTo.DoubleClick += delegate { OpenSendToLocation(); };
            ContextMenuStrip menuCur = DetailUi.BuildStandardMenu(this,
                delegate { OpenSendToLocation(); },
                delegate { UpdateSendToDetail(); },
                delegate { return GetSendToDetailText(); },
                delegate(string s) { SetStatus(s); });
            menuCur.Items.Add(new ToolStripSeparator());
            menuCur.Items.Add("打开目标程序位置", null, delegate { OpenSendToTargetLocation(); });
            menuCur.Items.Add("从“发送到”移除所选", null, delegate { OnSendToDeleteClick(); });
            _lvSendTo.ContextMenuStrip = menuCur;
            page.Controls.Add(_lvSendTo);

            Label removedTitle = UiHelpers.MakeLabel("已移入隔离备份（可还原）", 9.5f, FontStyle.Bold, Theme.TextPrimary);
            removedTitle.AutoSize = true;
            removedTitle.Location = new Point(24, 270);
            page.Controls.Add(removedTitle);

            _lvSendToRemoved = new ListView();
            UiHelpers.StyleListView(_lvSendToRemoved);
            _lvSendToRemoved.ShowItemToolTips = true;
            _lvSendToRemoved.Location = new Point(24, 294);
            _lvSendToRemoved.Size = new Size(784, 108);
            _lvSendToRemoved.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lvSendToRemoved.Columns.Add("名称", 180);
            _lvSendToRemoved.Columns.Add("移除时间", 160);
            _lvSendToRemoved.Columns.Add("原位置", 420);
            _lvSendToRemoved.Enter += delegate { _sendToActiveList = 1; };
            _lvSendToRemoved.SelectedIndexChanged += delegate { if (_sendToActiveList == 1) UpdateSendToDetail(); };
            _lvSendToRemoved.DoubleClick += delegate { OpenSendToLocation(); };
            ContextMenuStrip menuRem = DetailUi.BuildStandardMenu(this,
                delegate { OpenSendToLocation(); },
                delegate { UpdateSendToDetail(); },
                delegate { return GetSendToDetailText(); },
                delegate(string s) { SetStatus(s); });
            menuRem.Items.Add(new ToolStripSeparator());
            menuRem.Items.Add("还原所选", null, delegate { OnSendToRestoreClick(); });
            _lvSendToRemoved.ContextMenuStrip = menuRem;
            page.Controls.Add(_lvSendToRemoved);

            _txtSendToDetail = AddDetailArea(page, "详情", 410, 140);
            return page;
        }

        private SendToEntry GetSelectedSendToEntry()
        {
            if (_lvSendTo == null || _lvSendTo.SelectedItems.Count == 0) return null;
            return _lvSendTo.SelectedItems[0].Tag as SendToEntry;
        }

        private RemovedSendTo GetSelectedRemovedSendTo()
        {
            if (_lvSendToRemoved == null || _lvSendToRemoved.SelectedItems.Count == 0) return null;
            return _lvSendToRemoved.SelectedItems[0].Tag as RemovedSendTo;
        }

        private static string BuildSendToEntryDetail(SendToEntry e)
        {
            if (e == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("名称：" + e.Name);
            sb.AppendLine("类型：" + e.EntryType);
            sb.AppendLine("是否本工具“编辑菜单”入口：" + (e.IsOurEntry ? "是" : "否"));
            sb.AppendLine("发送到快捷方式/文件完整路径：" + e.FullPath + " " + DetailUi.ExistsMark(e.FullPath));
            sb.AppendLine("目标程序路径：" + (string.IsNullOrEmpty(e.Target) ? "（无）" : e.Target) + (string.IsNullOrEmpty(e.Target) ? "" : (" " + DetailUi.ExistsMark(e.Target))));
            sb.AppendLine("启动参数：" + (string.IsNullOrEmpty(e.Arguments) ? "（无）" : e.Arguments));
            sb.AppendLine("删除说明：删除只会把这个快捷方式/文件移入本工具 data\\sendto_quarantine 隔离目录，不会删除源程序。");
            sb.AppendLine("双击/右键“打开 / 定位位置”：在资源管理器中选中该发送到快捷方式/文件。");
            return sb.ToString();
        }

        private static string BuildRemovedSendToDetail(RemovedSendTo r)
        {
            if (r == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("名称：" + r.Name);
            sb.AppendLine("移除时间：" + r.RemovedAt);
            sb.AppendLine("记录 ID：" + r.Id);
            sb.AppendLine("原位置完整路径：" + r.OriginalPath + " " + DetailUi.ExistsMark(r.OriginalPath));
            sb.AppendLine("隔离备份完整路径：" + r.QuarantinePath + " " + DetailUi.ExistsMark(r.QuarantinePath));
            sb.AppendLine("双击/右键“打开 / 定位位置”：优先定位隔离备份文件；若文件已不存在则打开原位置所在目录。");
            return sb.ToString();
        }

        private string GetSendToDetailText()
        {
            if (_sendToActiveList == 1 && GetSelectedRemovedSendTo() != null) return BuildRemovedSendToDetail(GetSelectedRemovedSendTo());
            if (GetSelectedSendToEntry() != null) return BuildSendToEntryDetail(GetSelectedSendToEntry());
            if (GetSelectedRemovedSendTo() != null) return BuildRemovedSendToDetail(GetSelectedRemovedSendTo());
            return "请选择一条发送到项查看详情。";
        }

        private void UpdateSendToDetail()
        {
            SetDetailText(_txtSendToDetail, GetSendToDetailText());
        }

        private void OpenSendToLocation()
        {
            if (_sendToActiveList == 1)
            {
                RemovedSendTo r = GetSelectedRemovedSendTo();
                if (r != null)
                {
                    string p = File.Exists(r.QuarantinePath) ? r.QuarantinePath : r.OriginalPath;
                    if (DetailUi.OpenFileLocation(this, p)) SetStatus("已在资源管理器中定位：" + p);
                    return;
                }
            }
            SendToEntry e = GetSelectedSendToEntry();
            if (e == null)
            {
                RemovedSendTo r = GetSelectedRemovedSendTo();
                if (r != null)
                {
                    string p = File.Exists(r.QuarantinePath) ? r.QuarantinePath : r.OriginalPath;
                    if (DetailUi.OpenFileLocation(this, p)) SetStatus("已在资源管理器中定位：" + p);
                    return;
                }
                SetStatus("请先选择一个发送到项。");
                return;
            }
            if (DetailUi.OpenFileLocation(this, e.FullPath)) SetStatus("已在资源管理器中定位：" + e.FullPath);
        }

        private void OpenSendToTargetLocation()
        {
            SendToEntry e = GetSelectedSendToEntry();
            if (e == null) { SetStatus("请先选择上方的发送到项目。"); return; }
            if (string.IsNullOrEmpty(e.Target)) { SetStatus("该条目没有目标程序路径。"); return; }
            if (DetailUi.OpenFileLocation(this, e.Target)) SetStatus("已在资源管理器中定位目标：" + e.Target);
        }

        private void RefreshSendTo()
        {
            if (_lvSendTo == null) return;
            List<SendToEntry> list = _sendTo.ListEntries();
            _lvSendTo.BeginUpdate();
            _lvSendTo.Items.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                SendToEntry e = list[i];
                ListViewItem lvi = new ListViewItem(e.Name + (e.IsOurEntry ? "（本工具入口）" : ""));
                lvi.SubItems.Add(e.EntryType);
                lvi.SubItems.Add(e.Target);
                lvi.SubItems.Add(e.Arguments);
                lvi.ToolTipText = BuildSendToEntryDetail(e);
                lvi.Tag = e;
                _lvSendTo.Items.Add(lvi);
            }
            _lvSendTo.EndUpdate();
            List<RemovedSendTo> removed = _sendTo.ListRemoved();
            _lvSendToRemoved.BeginUpdate();
            _lvSendToRemoved.Items.Clear();
            for (int i = removed.Count - 1; i >= 0; i--)
            {
                RemovedSendTo r = removed[i];
                ListViewItem lvi = new ListViewItem(r.Name);
                lvi.SubItems.Add(r.RemovedAt);
                lvi.SubItems.Add(r.OriginalPath);
                lvi.ToolTipText = BuildRemovedSendToDetail(r);
                lvi.Tag = r;
                _lvSendToRemoved.Items.Add(lvi);
            }
            _lvSendToRemoved.EndUpdate();
            if (_lvSendTo.Items.Count > 0) _lvSendTo.Items[0].Selected = true;
            if (_lvSendToRemoved.Items.Count > 0) _lvSendToRemoved.Items[0].Selected = true;
            _sendToActiveList = 0;
            UpdateSendToDetail();
            SetStatus("发送到当前 " + list.Count + " 项，隔离备份 " + removed.Count + " 项");
        }

        private void OnSendToDeleteClick()
        {
            if (_lvSendTo.SelectedItems.Count == 0) { SetStatus("请先选择一个发送到项。"); return; }
            SendToEntry e = _lvSendTo.SelectedItems[0].Tag as SendToEntry;
            if (e == null) return;
            if (e.IsOurEntry)
            {
                MessageBox.Show(this, "这是本工具的“编辑菜单”入口快捷方式，请在「入口设置」里关闭或取消勾选“发送到子菜单项”。",
                    AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!File.Exists(e.FullPath)) { SetStatus("文件已不存在，请刷新。"); RefreshSendTo(); return; }
            DialogResult c = MessageBox.Show(this, "确定从“发送到”菜单移除「" + e.Name + "」吗？\r\n\r\n" + e.FullPath
                + "\r\n\r\n快捷方式会移入本程序隔离备份目录，不删除源程序，可在下方列表随时还原。",
                AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (c != DialogResult.Yes) return;
            OpResult r = _sendTo.Remove(e.FullPath);
            SetStatus(r.Ok ? r.Message : "移除失败：" + r.Message);
            if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            RefreshSendTo();
        }

        private void OnSendToRestoreClick()
        {
            if (_lvSendToRemoved.SelectedItems.Count == 0) { SetStatus("请先在下方列表选择一条已移除记录。"); return; }
            RemovedSendTo rec = _lvSendToRemoved.SelectedItems[0].Tag as RemovedSendTo;
            if (rec == null) return;
            OpResult r = _sendTo.Restore(rec.Id);
            SetStatus(r.Ok ? r.Message : "还原失败：" + r.Message);
            if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            RefreshSendTo();
        }

        private void OnSendToInstallEntryClick()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                List<string> ids = new List<string>();
                ids.Add(AppConstants.SceneSendTo);
                OpResult r = _registrar.Install(ids, "install-sendto-entry", "添加/修复发送到编辑菜单入口");
                SetStatus(r.Ok ? r.Message : "写入失败：" + r.Message);
                if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { Cursor = Cursors.Default; }
            RefreshSendTo();
        }

        // ==================== 打开方式页 ====================
        private Panel BuildOpenWithPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.PageBg;
            page.Size = new Size(836, 582);

            Label lblExt = UiHelpers.MakeLabel("扩展名", 9f, FontStyle.Regular, Theme.TextPrimary);
            lblExt.AutoSize = true;
            lblExt.Location = new Point(24, 17);
            page.Controls.Add(lblExt);

            _txtOpenWithExt = new TextBox();
            _txtOpenWithExt.Location = new Point(78, 12);
            _txtOpenWithExt.Size = new Size(74, 26);
            _txtOpenWithExt.Font = Theme.UiFont;
            _txtOpenWithExt.Text = ".txt";
            _txtOpenWithExt.BorderStyle = BorderStyle.FixedSingle;
            page.Controls.Add(_txtOpenWithExt);

            Button btnLoad = UiHelpers.MakeButton("加载", 64, 34, Theme.Accent, Color.White, delegate { RefreshOpenWith(); },
                "按扩展名输入框中的内容加载该扩展名的“打开方式”候选、当前默认程序和已移除记录（只读，不修改注册表）。");
            btnLoad.Location = new Point(160, 8);
            page.Controls.Add(btnLoad);

            Button btnPick = UiHelpers.MakeSecondaryButton("选择文件…", 96, 34, delegate { PickOpenWithFile(); },
                "浏览并选择一个文件，自动读取它的扩展名填入输入框，并加载该扩展名的“打开方式”列表。");
            btnPick.Location = new Point(232, 8);
            page.Controls.Add(btnPick);

            Button btnRemove = UiHelpers.MakeSecondaryButton("移除所选", 96, 34, delegate { OnOpenWithRemoveClick(); },
                "从当前扩展名的“打开方式”候选列表中移除所选程序：只改当前用户候选列表，先确认并备份，不卸载软件；当前默认程序不能在这里移除。");
            btnRemove.Location = new Point(336, 8);
            page.Controls.Add(btnRemove);

            Button btnRestore = UiHelpers.MakeSecondaryButton("还原已移除", 104, 34, delegate { OnOpenWithRestoreClick(); },
                "把下方“已移除记录”中选中的“打开方式”候选还原回当前扩展名的候选列表。");
            btnRestore.Location = new Point(440, 8);
            page.Controls.Add(btnRestore);

            Label tip = new Label();
            tip.Text = "只从当前用户、当前扩展名的“打开方式”候选列表移除，不卸载软件；移除前自动备份。";
            tip.AutoSize = false;
            tip.Size = new Size(250, 34);
            tip.TextAlign = ContentAlignment.MiddleLeft;
            tip.Font = Theme.UiFontSmall;
            tip.ForeColor = Theme.TextSecondary;
            tip.Location = new Point(552, 8);
            page.Controls.Add(tip);

            _lvOpenWith = new ListView();
            UiHelpers.StyleListView(_lvOpenWith);
            _lvOpenWith.ShowItemToolTips = true;
            _lvOpenWith.Location = new Point(24, 52);
            _lvOpenWith.Size = new Size(784, 210);
            _lvOpenWith.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lvOpenWith.Columns.Add("来源/区别", 150);
            _lvOpenWith.Columns.Add("程序", 110);
            _lvOpenWith.Columns.Add("内部名/程序标识", 150);
            _lvOpenWith.Columns.Add("目标/命令", 260);
            _lvOpenWith.Columns.Add("重复/可移除", 104);
            _lvOpenWith.Enter += delegate { _openWithActiveList = 0; };
            _lvOpenWith.SelectedIndexChanged += delegate { if (_openWithActiveList == 0) UpdateOpenWithDetail(); };
            _lvOpenWith.DoubleClick += delegate { OpenOpenWithLocation(); };
            ContextMenuStrip menuCur = DetailUi.BuildStandardMenu(this,
                delegate { OpenOpenWithLocation(); },
                delegate { UpdateOpenWithDetail(); },
                delegate { return GetOpenWithDetailText(); },
                delegate(string s) { SetStatus(s); });
            menuCur.Items.Add(new ToolStripSeparator());
            menuCur.Items.Add("打开关联程序文件位置", null, delegate { OpenOpenWithTargetFile(); });
            menuCur.Items.Add("打开注册表位置", null, delegate { OpenOpenWithRegistry(); });
            menuCur.Items.Add("从“打开方式”移除所选", null, delegate { OnOpenWithRemoveClick(); });
            _lvOpenWith.ContextMenuStrip = menuCur;
            page.Controls.Add(_lvOpenWith);

            Label removedTitle = UiHelpers.MakeLabel("已移除记录（可还原）", 9.5f, FontStyle.Bold, Theme.TextPrimary);
            removedTitle.AutoSize = true;
            removedTitle.Location = new Point(24, 270);
            page.Controls.Add(removedTitle);

            _lvOpenWithRemoved = new ListView();
            UiHelpers.StyleListView(_lvOpenWithRemoved);
            _lvOpenWithRemoved.ShowItemToolTips = true;
            _lvOpenWithRemoved.Location = new Point(24, 294);
            _lvOpenWithRemoved.Size = new Size(784, 108);
            _lvOpenWithRemoved.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lvOpenWithRemoved.Columns.Add("扩展名", 80);
            _lvOpenWithRemoved.Columns.Add("类型", 110);
            _lvOpenWithRemoved.Columns.Add("名称/标识", 240);
            _lvOpenWithRemoved.Columns.Add("移除时间", 160);
            _lvOpenWithRemoved.Enter += delegate { _openWithActiveList = 1; };
            _lvOpenWithRemoved.SelectedIndexChanged += delegate { if (_openWithActiveList == 1) UpdateOpenWithDetail(); };
            _lvOpenWithRemoved.DoubleClick += delegate { OpenOpenWithLocation(); };
            ContextMenuStrip menuRem = DetailUi.BuildStandardMenu(this,
                delegate { OpenOpenWithLocation(); },
                delegate { UpdateOpenWithDetail(); },
                delegate { return GetOpenWithDetailText(); },
                delegate(string s) { SetStatus(s); });
            menuRem.Items.Add(new ToolStripSeparator());
            menuRem.Items.Add("还原已移除", null, delegate { OnOpenWithRestoreClick(); });
            _lvOpenWithRemoved.ContextMenuStrip = menuRem;
            page.Controls.Add(_lvOpenWithRemoved);

            _txtOpenWithDetail = AddDetailArea(page, "详情", 410, 140);
            return page;
        }

        private OpenWithEntry GetSelectedOpenWithEntry()
        {
            if (_lvOpenWith == null || _lvOpenWith.SelectedItems.Count == 0) return null;
            return _lvOpenWith.SelectedItems[0].Tag as OpenWithEntry;
        }

        private RemovedOpenWith GetSelectedRemovedOpenWith()
        {
            if (_lvOpenWithRemoved == null || _lvOpenWithRemoved.SelectedItems.Count == 0) return null;
            return _lvOpenWithRemoved.SelectedItems[0].Tag as RemovedOpenWith;
        }

        private string GetOpenWithExt()
        {
            string ext = (_txtOpenWithExt == null ? "" : _txtOpenWithExt.Text) ?? "";
            ext = ext.Trim().ToLowerInvariant();
            if (ext.Length > 0 && !ext.StartsWith(".")) ext = "." + ext;
            return ext;
        }

        private static string ResolveOpenWithTargetFile(string target)
        {
            if (string.IsNullOrEmpty(target)) return "";
            string t = target.Trim().Trim('"');
            try
            {
                if (File.Exists(t)) return t;
                string f = ItemInspector.ResolveCommandFile(t);
                if (!string.IsNullOrEmpty(f) && File.Exists(f)) return f;
            }
            catch { }
            return t;
        }

        private string GetOpenWithRegistryPath(string ext, string kind, string valueLetter)
        {
            if (string.IsNullOrEmpty(ext)) return "";
            string extKey = AppConstants.FileExtsKeyPath + "\\" + ext;
            if (kind == "OpenWithList") return extKey + "\\OpenWithList" + (string.IsNullOrEmpty(valueLetter) ? "" : "（值名：" + valueLetter + "）");
            if (kind == "ProgID") return extKey + "\\OpenWithProgids";
            if (kind == "UserChoice") return extKey + "\\UserChoice";
            return extKey;
        }

        private string BuildOpenWithEntryDetail(OpenWithEntry e, string ext)
        {
            if (e == null) return "";
            StringBuilder sb = new StringBuilder();
            string kindText = e.Kind == "OpenWithList" ? "打开方式列表（OpenWithList）" : (e.Kind == "ProgID" ? "ProgID 候选（OpenWithProgids）" : "当前默认程序（UserChoice）");
            string regPath = GetOpenWithRegistryPath(ext, e.Kind, e.ValueLetter);
            string targetFile = ResolveOpenWithTargetFile(e.Target);
            sb.AppendLine("扩展名：" + ext);
            sb.AppendLine("类型：" + kindText);
            sb.AppendLine("来源/区别：" + e.SourceLabel + " —— " + e.Explanation);
            sb.AppendLine("来源注册表完整路径：" + e.SourcePath);
            sb.AppendLine("原始记录值：" + (string.IsNullOrEmpty(e.OriginalValueData) ? "（无）" : e.OriginalValueData));
            sb.AppendLine("内部名/程序标识：" + e.Name);
            sb.AppendLine("列表值字母：" + (string.IsNullOrEmpty(e.ValueLetter) ? "（无）" : e.ValueLetter));
            sb.AppendLine("显示名称：" + e.DisplayName);
            sb.AppendLine("原始目标/命令：" + (string.IsNullOrEmpty(e.Target) ? "（无）" : e.Target));
            sb.AppendLine("解析出的程序完整路径：" + (string.IsNullOrEmpty(targetFile) ? "（未解析）" : (targetFile + " " + DetailUi.ExistsMark(targetFile))));
            sb.AppendLine("重复情况说明：" + (string.IsNullOrEmpty(e.DuplicateNote) ? "（未判定）" : e.DuplicateNote));
            sb.AppendLine("注册表完整路径：" + regPath);
            sb.AppendLine("是否可移除：" + (e.Removable ? "是" : "否（当前默认程序只读展示）"));
            sb.AppendLine("双击/右键“打开 / 定位位置”：优先打开程序文件位置；解析不到存在文件时在 regedit 定位注册表键。");
            return sb.ToString();
        }

        private string BuildRemovedOpenWithDetail(RemovedOpenWith r)
        {
            if (r == null) return "";
            StringBuilder sb = new StringBuilder();
            string regPath = GetOpenWithRegistryPath(r.Extension, r.Kind, r.ValueLetter);
            sb.AppendLine("扩展名：" + r.Extension);
            sb.AppendLine("类型：" + r.Kind);
            sb.AppendLine("名称/程序标识：" + r.Name);
            sb.AppendLine("列表值字母：" + (string.IsNullOrEmpty(r.ValueLetter) ? "（无）" : r.ValueLetter));
            sb.AppendLine("原值数据（ValueData）：" + (string.IsNullOrEmpty(r.ValueData) ? "（无）" : r.ValueData));
            sb.AppendLine("原 MRUList：" + (string.IsNullOrEmpty(r.PreviousMru) ? "（无）" : r.PreviousMru));
            sb.AppendLine("移除时间：" + r.RemovedAt);
            sb.AppendLine("记录 ID：" + r.Id);
            sb.AppendLine("注册表完整路径：" + regPath);
            sb.AppendLine("移除前备份编号：" + r.BackupId);
            sb.AppendLine("备份目录：" + Path.Combine(_app.BackupStore.BackupDir, r.BackupId ?? "") + " " + DetailUi.ExistsMark(Path.Combine(_app.BackupStore.BackupDir, r.BackupId ?? "")));
            sb.AppendLine("双击/右键“打开 / 定位位置”：优先定位原值程序文件；否则在 regedit 定位该扩展名注册表键。");
            return sb.ToString();
        }

        private string GetOpenWithDetailText()
        {
            string ext = GetOpenWithExt();
            if (_openWithActiveList == 1 && GetSelectedRemovedOpenWith() != null)
                return BuildRemovedOpenWithDetail(GetSelectedRemovedOpenWith());
            if (GetSelectedOpenWithEntry() != null)
                return BuildOpenWithEntryDetail(GetSelectedOpenWithEntry(), ext);
            if (GetSelectedRemovedOpenWith() != null)
                return BuildRemovedOpenWithDetail(GetSelectedRemovedOpenWith());
            return "请选择一条打开方式记录查看详情。";
        }

        private void UpdateOpenWithDetail()
        {
            SetDetailText(_txtOpenWithDetail, GetOpenWithDetailText());
        }

        private void OpenOpenWithTargetFile()
        {
            OpenWithEntry e = GetSelectedOpenWithEntry();
            if (e == null) { SetStatus("请先选择一条打开方式记录。"); return; }
            string file = ResolveOpenWithTargetFile(e.Target);
            if (string.IsNullOrEmpty(file) || (!File.Exists(file) && !Directory.Exists(file)))
            {
                MessageBox.Show(this, "未解析到存在的目标程序文件：\r\n" + (string.IsNullOrEmpty(e.Target) ? "（无目标）" : e.Target),
                    AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (DetailUi.OpenFileLocation(this, file)) SetStatus("已在资源管理器中定位程序：" + file);
        }

        private void OpenOpenWithRegistry()
        {
            if (_openWithActiveList == 1 && GetSelectedRemovedOpenWith() != null)
            {
                RemovedOpenWith r = GetSelectedRemovedOpenWith();
                string p = GetOpenWithRegistryPath(r.Extension, r.Kind, r.ValueLetter);
                p = p.IndexOf("（值名", StringComparison.Ordinal) > 0 ? p.Substring(0, p.IndexOf("（值名", StringComparison.Ordinal)) : p;
                if (DetailUi.OpenRegistryLocation(this, p)) SetStatus("已在注册表中定位：" + p);
                return;
            }
            OpenWithEntry e = GetSelectedOpenWithEntry();
            if (e == null) { SetStatus("请先选择一条打开方式记录。"); return; }
            string path = GetOpenWithRegistryPath(GetOpenWithExt(), e.Kind, e.ValueLetter);
            path = path.IndexOf("（值名", StringComparison.Ordinal) > 0 ? path.Substring(0, path.IndexOf("（值名", StringComparison.Ordinal)) : path;
            if (DetailUi.OpenRegistryLocation(this, path)) SetStatus("已在注册表中定位：" + path);
        }

        private void OpenOpenWithLocation()
        {
            if (_openWithActiveList == 1 && GetSelectedRemovedOpenWith() != null)
            {
                RemovedOpenWith r = GetSelectedRemovedOpenWith();
                if (!string.IsNullOrEmpty(r.ValueData))
                {
                    string f = ResolveOpenWithTargetFile(r.ValueData);
                    if (File.Exists(f) && DetailUi.OpenFileLocation(this, f)) { SetStatus("已在资源管理器中定位：" + f); return; }
                }
                OpenOpenWithRegistry();
                return;
            }
            OpenWithEntry e = GetSelectedOpenWithEntry();
            if (e == null)
            {
                RemovedOpenWith r = GetSelectedRemovedOpenWith();
                if (r != null) { OpenOpenWithLocation(); return; }
                SetStatus("请先选择一条打开方式记录。");
                return;
            }
            string file = ResolveOpenWithTargetFile(e.Target);
            if (!string.IsNullOrEmpty(file) && (File.Exists(file) || Directory.Exists(file)))
            {
                if (DetailUi.OpenFileLocation(this, file)) SetStatus("已在资源管理器中定位程序：" + file);
                return;
            }
            OpenOpenWithRegistry();
        }

        private void PickOpenWithFile()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择一个文件以读取它的扩展名";
                ofd.CheckFileExists = true;
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                string ext = Path.GetExtension(ofd.FileName);
                if (string.IsNullOrEmpty(ext)) { SetStatus("该文件没有扩展名。"); return; }
                _txtOpenWithExt.Text = ext.ToLowerInvariant();
                RefreshOpenWith();
            }
        }

        private void RefreshOpenWith()
        {
            if (_lvOpenWith == null) return;
            string ext = (_txtOpenWithExt.Text ?? "").Trim().ToLowerInvariant();
            if (!ext.StartsWith(".")) { ext = "." + ext; _txtOpenWithExt.Text = ext; }
            if (!OpenWithManager.IsValidExtension(ext))
            {
                _lvOpenWith.Items.Clear();
                SetStatus("扩展名格式无效，应类似 .txt 或 .mp4");
                return;
            }
            List<OpenWithEntry> list = _openWith.ListEntries(ext);
            _lvOpenWith.BeginUpdate();
            _lvOpenWith.Items.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                OpenWithEntry e = list[i];
                string source = string.IsNullOrEmpty(e.SourceLabel) ? (e.Kind == "OpenWithList" ? "打开方式候选列表" : (e.Kind == "ProgID" ? "ProgID 注册候选" : "当前默认程序")) : e.SourceLabel;
                ListViewItem lvi = new ListViewItem(source);
                lvi.SubItems.Add(e.DisplayName);
                lvi.SubItems.Add(e.Kind == "OpenWithList" ? (e.Kind + " · " + e.ValueLetter) : (e.Kind + " · " + e.Name));
                lvi.SubItems.Add(e.Target);
                string dupShort = (e.DuplicateNote ?? "").StartsWith("同一程序在列表中出现了 ", StringComparison.Ordinal)
                    ? ("多条·" + (e.Removable ? "可移除" : "只读"))
                    : ("唯一·" + (e.Removable ? "可移除" : "只读"));
                lvi.SubItems.Add(dupShort);
                if (!e.Removable) lvi.ForeColor = Theme.TextMuted;
                lvi.ToolTipText = BuildOpenWithEntryDetail(e, ext);
                lvi.Tag = e;
                _lvOpenWith.Items.Add(lvi);
            }
            _lvOpenWith.EndUpdate();

            List<RemovedOpenWith> removed = _openWith.ListRemoved();
            _lvOpenWithRemoved.BeginUpdate();
            _lvOpenWithRemoved.Items.Clear();
            for (int i = removed.Count - 1; i >= 0; i--)
            {
                RemovedOpenWith r = removed[i];
                ListViewItem lvi = new ListViewItem(r.Extension);
                lvi.SubItems.Add(r.Kind);
                lvi.SubItems.Add(r.Name + (string.IsNullOrEmpty(r.ValueLetter) ? "" : " (" + r.ValueLetter + ")"));
                lvi.SubItems.Add(r.RemovedAt);
                lvi.ToolTipText = BuildRemovedOpenWithDetail(r);
                lvi.Tag = r;
                _lvOpenWithRemoved.Items.Add(lvi);
            }
            _lvOpenWithRemoved.EndUpdate();
            if (_lvOpenWith.Items.Count > 0) _lvOpenWith.Items[0].Selected = true;
            if (_lvOpenWithRemoved.Items.Count > 0) _lvOpenWithRemoved.Items[0].Selected = true;
            _openWithActiveList = 0;
            UpdateOpenWithDetail();
            SetStatus("扩展名 " + ext + " 的打开方式候选共 " + list.Count + " 条，已移除记录 " + removed.Count + " 条");
        }

        private void OnOpenWithRemoveClick()
        {
            if (_lvOpenWith.SelectedItems.Count == 0) { SetStatus("请先选择一条打开方式。"); return; }
            OpenWithEntry e = _lvOpenWith.SelectedItems[0].Tag as OpenWithEntry;
            if (e == null) return;
            if (!e.Removable) { SetStatus("该项为当前默认程序信息，不能在这里移除。"); return; }
            string ext = (_txtOpenWithExt.Text ?? "").Trim().ToLowerInvariant();
            DialogResult c = MessageBox.Show(this, "确定从 " + ext + " 的“打开方式”列表移除「" + e.DisplayName + "」吗？\r\n\r\n"
                + "类型：" + e.Kind + "\r\n内部名：" + e.Name + "\r\n目标：" + e.Target
                + "\r\n\r\n仅移除当前用户的候选列表，不卸载软件，移除前会自动备份，可在下方还原。",
                AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (c != DialogResult.Yes) return;
            OpResult r = _openWith.Remove(ext, e);
            SetStatus(r.Ok ? r.Message : "移除失败：" + r.Message);
            if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            RefreshOpenWith();
        }

        private void OnOpenWithRestoreClick()
        {
            if (_lvOpenWithRemoved.SelectedItems.Count == 0) { SetStatus("请先在下方列表选择一条已移除记录。"); return; }
            RemovedOpenWith rec = _lvOpenWithRemoved.SelectedItems[0].Tag as RemovedOpenWith;
            if (rec == null) return;
            OpResult r = _openWith.Restore(rec.Id);
            SetStatus(r.Ok ? r.Message : "还原失败：" + r.Message);
            if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            RefreshOpenWith();
        }

        // ==================== 菜单分析器页 ====================
        private Panel BuildAnalyzerPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.PageBg;
            page.Size = new Size(836, 582);

            _txtAnalyzePath = new TextBox();
            _txtAnalyzePath.Location = new Point(24, 11);
            _txtAnalyzePath.Size = new Size(330, 26);
            _txtAnalyzePath.Font = Theme.UiFont;
            _txtAnalyzePath.BorderStyle = BorderStyle.FixedSingle;
            page.Controls.Add(_txtAnalyzePath);

            Button btnFile = UiHelpers.MakeSecondaryButton("选择文件…", 90, 34, delegate { PickAnalyzeFile(); },
                "选择要分析右键菜单来源的文件：自动填入路径并立即分析该文件的右键菜单各项来源。");
            btnFile.Location = new Point(360, 8);
            page.Controls.Add(btnFile);

            Button btnFolder = UiHelpers.MakeSecondaryButton("选择文件夹…", 104, 34, delegate { PickAnalyzeFolder(); },
                "选择要分析右键菜单来源的文件夹：自动填入路径并立即分析文件夹图标和文件夹空白处右键菜单的来源。");
            btnFolder.Location = new Point(456, 8);
            page.Controls.Add(btnFolder);

            Button btnRun = UiHelpers.MakeButton("开始分析", 96, 34, Theme.Accent, Color.White, delegate { RunAnalyze(); });
            btnRun.Location = new Point(566, 8);
            page.Controls.Add(btnRun);

            Button btnLoc = UiHelpers.MakeSecondaryButton("打开文件位置", 112, 34, delegate { OpenAnalyzeFileLocation(); },
                "在资源管理器中打开并选中当前分析结果对应的已存在文件；如果没有可定位的文件会提示。双击条目或右键也可打开文件/定位注册表。");
            btnLoc.Location = new Point(668, 8);
            page.Controls.Add(btnLoc);

            _lblAnalyzeSummary = new Label();
            _lblAnalyzeSummary.AutoSize = false;
            _lblAnalyzeSummary.Location = new Point(24, 48);
            _lblAnalyzeSummary.Size = new Size(780, 34);
            _lblAnalyzeSummary.Font = Theme.UiFontSmall;
            _lblAnalyzeSummary.ForeColor = Theme.TextSecondary;
            _lblAnalyzeSummary.BackColor = Color.Transparent;
            _lblAnalyzeSummary.Text = "选文件：分析该文件右键菜单来源；选文件夹：分析文件夹图标和文件夹空白处右键菜单来源。选择后点击“开始分析”。";
            page.Controls.Add(_lblAnalyzeSummary);

            _lvAnalyze = new ListView();
            UiHelpers.StyleListView(_lvAnalyze);
            _lvAnalyze.ShowItemToolTips = true;
            _lvAnalyze.Location = new Point(24, 86);
            _lvAnalyze.Size = new Size(784, 404);
            _lvAnalyze.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _lvAnalyze.Columns.Add("贡献类别 / 注册表位置", 210);
            _lvAnalyze.Columns.Add("菜单项", 130);
            _lvAnalyze.Columns.Add("状态", 140);
            _lvAnalyze.Columns.Add("真实菜单", 70);
            _lvAnalyze.Columns.Add("来源注册表路径", 250);
            _lvAnalyze.Columns.Add("文件", 240);
            _lvAnalyze.SelectedIndexChanged += delegate { UpdateAnalyzeDetail(); };
            _lvAnalyze.DoubleClick += delegate { OpenAnalyzeLocation(); };
            ContextMenuStrip analyzeMenu = DetailUi.BuildStandardMenu(this,
                delegate { OpenAnalyzeLocation(); },
                delegate { UpdateAnalyzeDetail(); },
                delegate { return GetAnalyzeDetailText(); },
                delegate(string s) { SetStatus(s); });
            analyzeMenu.Items.Add(new ToolStripSeparator());
            analyzeMenu.Items.Add("打开文件位置", null, delegate { OpenAnalyzeFileLocation(); });
            analyzeMenu.Items.Add("打开注册表位置", null, delegate { OpenAnalyzeRegistryLocation(); });
            _lvAnalyze.ContextMenuStrip = analyzeMenu;
            page.Controls.Add(_lvAnalyze);

            _txtAnalyzeDetail = new TextBox();
            _txtAnalyzeDetail.Multiline = true;
            _txtAnalyzeDetail.ReadOnly = true;
            _txtAnalyzeDetail.ScrollBars = ScrollBars.Vertical;
            _txtAnalyzeDetail.Location = new Point(24, 498);
            _txtAnalyzeDetail.Size = new Size(784, 76);
            _txtAnalyzeDetail.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _txtAnalyzeDetail.BackColor = Color.White;
            _txtAnalyzeDetail.ForeColor = Theme.TextPrimary;
            _txtAnalyzeDetail.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            _txtAnalyzeDetail.BorderStyle = BorderStyle.FixedSingle;
            page.Controls.Add(_txtAnalyzeDetail);
            return page;
        }

        private void PickAnalyzeFile()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "选择要分析右键来源的文件";
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                _txtAnalyzePath.Text = ofd.FileName;
                RunAnalyze();
            }
        }

        private void PickAnalyzeFolder()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择要分析右键来源的文件夹";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _txtAnalyzePath.Text = dlg.SelectedPath;
                RunAnalyze();
            }
        }

        private void RunAnalyze()
        {
            string path = (_txtAnalyzePath.Text ?? "").Trim().Trim('"');
            if (path.Length == 0) { SetStatus("请先选择或填写要分析的文件/文件夹路径。"); return; }
            Cursor = Cursors.WaitCursor;
            try
            {
                MenuAnalysisResult res = _analyzer.Analyze(path);
                _lvAnalyze.BeginUpdate();
                _lvAnalyze.Items.Clear();
                if (!res.Ok)
                {
                    _lvAnalyze.EndUpdate();
                    _lblAnalyzeSummary.Text = "分析失败：" + res.Error;
                    _txtAnalyzeDetail.Text = "";
                    SetStatus("分析失败：" + res.Error);
                    return;
                }
                int inMenu = 0, broken = 0;
                for (int i = 0; i < res.Entries.Count; i++)
                {
                    MenuAnalysisEntry e = res.Entries[i];
                    if (e.InMenu) inMenu++;
                    if (!string.IsNullOrEmpty(e.FilePath) && !e.FileExists) broken++;
                    ListViewItem lvi = new ListViewItem(e.Category);
                    lvi.SubItems.Add(e.Name);
                    lvi.SubItems.Add(e.State);
                    lvi.SubItems.Add(e.InMenu ? "是" : "否/未生效");
                    lvi.SubItems.Add(e.SourcePath);
                    lvi.SubItems.Add(string.IsNullOrEmpty(e.FilePath) ? "（未解析）" : (e.FilePath + (e.FileExists ? "" : "  [不存在]")));
                    if (e.State.StartsWith("已禁用") || e.State.StartsWith("已屏蔽")) lvi.ForeColor = Theme.TextMuted;
                    else if (!string.IsNullOrEmpty(e.FilePath) && !e.FileExists) lvi.ForeColor = Theme.Danger;
                    else if (!e.InMenu) lvi.ForeColor = Theme.TextSecondary;
                    lvi.ToolTipText = BuildAnalyzeEntryDetail(e);
                    lvi.Tag = e;
                    _lvAnalyze.Items.Add(lvi);
                }
                _lvAnalyze.EndUpdate();
                if (_lvAnalyze.Items.Count > 0) _lvAnalyze.Items[0].Selected = true;
                _lblAnalyzeSummary.Text = "已检查 " + res.ClassesChecked.Count + " 个注册类别（" + string.Join("；", res.ClassesChecked.ToArray())
                    + "），发现 " + res.Entries.Count + " 条贡献来源，其中真实菜单可见 " + inMenu + " 条"
                    + (broken > 0 ? "，失效文件 " + broken + " 条" : "") + "。";
                if (_lvAnalyze.Items.Count > 0) UpdateAnalyzeDetail();
                else _txtAnalyzeDetail.Text = res.Note;
                SetStatus("分析完成：共 " + res.Entries.Count + " 条来源");
            }
            catch (Exception ex)
            {
                _app.Logger.Error("菜单分析失败", ex);
                SetStatus("分析失败：" + ex.Message);
            }
            finally { Cursor = Cursors.Default; }
        }

        private static string BuildAnalyzeEntryDetail(MenuAnalysisEntry e)
        {
            if (e == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("类别：" + e.Category + " | 菜单项：" + e.Name + " | 状态：" + e.State + " | 真实菜单：" + (e.InMenu ? "可见" : "未匹配到"));
            sb.AppendLine("来源注册表路径：" + e.SourcePath);
            if (!string.IsNullOrEmpty(e.Clsid)) sb.AppendLine("CLSID：" + e.Clsid);
            sb.AppendLine("命令：" + (string.IsNullOrEmpty(e.Command) ? "（无）" : e.Command));
            sb.AppendLine("文件：" + (string.IsNullOrEmpty(e.FilePath) ? "（未解析）" : (e.FilePath + " " + DetailUi.ExistsMark(e.FilePath))));
            if (!string.IsNullOrEmpty(e.Note)) sb.AppendLine("备注：" + e.Note);
            sb.AppendLine("双击/右键“打开 / 定位位置”：文件存在时在资源管理器选中文件；否则在 regedit 定位来源注册表路径。");
            return sb.ToString();
        }

        private MenuAnalysisEntry GetSelectedAnalyzeEntry()
        {
            if (_lvAnalyze == null || _lvAnalyze.SelectedItems.Count == 0) return null;
            return _lvAnalyze.SelectedItems[0].Tag as MenuAnalysisEntry;
        }

        private string GetAnalyzeDetailText()
        {
            MenuAnalysisEntry e = GetSelectedAnalyzeEntry();
            return e == null ? "请选择一条分析结果查看详情。" : BuildAnalyzeEntryDetail(e);
        }

        private void UpdateAnalyzeDetail()
        {
            if (_lvAnalyze == null || _txtAnalyzeDetail == null) return;
            MenuAnalysisEntry e = GetSelectedAnalyzeEntry();
            if (e == null) return;
            _txtAnalyzeDetail.Text = BuildAnalyzeEntryDetail(e);
        }

        private void OpenAnalyzeRegistryLocation()
        {
            MenuAnalysisEntry e = GetSelectedAnalyzeEntry();
            if (e == null) { SetStatus("请先选择一条分析结果。"); return; }
            string p = (e.SourcePath ?? "").Trim();
            if (p.Length == 0) { SetStatus("该条目没有记录来源注册表路径。"); return; }
            if (DetailUi.OpenRegistryLocation(this, p)) SetStatus("已在注册表中定位：" + p);
        }

        private void OpenAnalyzeLocation()
        {
            MenuAnalysisEntry e = GetSelectedAnalyzeEntry();
            if (e == null) { SetStatus("请先选择一条分析结果。"); return; }
            if (!string.IsNullOrEmpty(e.FilePath) && (File.Exists(e.FilePath) || Directory.Exists(e.FilePath)))
            {
                if (DetailUi.OpenFileLocation(this, e.FilePath)) SetStatus("已在资源管理器中定位：" + e.FilePath);
                return;
            }
            OpenAnalyzeRegistryLocation();
        }

        private void OpenAnalyzeFileLocation()
        {
            if (_lvAnalyze.SelectedItems.Count == 0) { SetStatus("请先选择一条分析结果。"); return; }
            MenuAnalysisEntry e = _lvAnalyze.SelectedItems[0].Tag as MenuAnalysisEntry;
            if (e == null) return;
            if (string.IsNullOrEmpty(e.FilePath) || (!File.Exists(e.FilePath) && !Directory.Exists(e.FilePath)))
            {
                MessageBox.Show(this, "该条目没有可定位的存在文件：" + (string.IsNullOrEmpty(e.FilePath) ? "未解析到文件" : e.FilePath),
                    AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "/select,\"" + e.FilePath + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
                SetStatus("已在资源管理器中定位：" + e.FilePath);
            }
            catch (Exception ex)
            {
                SetStatus("打开文件位置失败：" + ex.Message);
            }
        }

        private void OnUndoLastClick()
        {
            UndoRecord rec = UndoService.GetPending(_app);
            if (rec == null)
            {
                MessageBox.Show(this, "没有可撤销的最近操作。", AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult c = MessageBox.Show(this, "确定撤销上次操作吗？\r\n\r\n" + rec.Description + "\r\n（时间：" + rec.CreatedAt + "）",
                AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (c != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            bool needRestart = false;
            OpResult r;
            try
            {
                r = UndoService.Undo(_app, out needRestart);
                if (r.Ok && needRestart)
                {
                    SetStatus("已恢复记录，正在重启资源管理器使右键立即生效…");
                    Application.DoEvents();
                    OpResult rr = ExplorerRestarter.Restart(_app.Logger);
                    if (!rr.Ok) MessageBox.Show(this, "已撤销，但自动重启资源管理器失败：\r\n" + rr.Message,
                        AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            finally { Cursor = Cursors.Default; }
            if (!r.Ok) MessageBox.Show(this, "撤销失败：" + r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            else SetStatus(r.Message);
            ShowPage(_currentPage);
        }

        // ==================== 已禁用项页 ====================
        private Panel BuildDisabledPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.PageBg;
            page.Size = new Size(836, 582);

            Button btnRefresh = UiHelpers.MakeSecondaryButton("刷新", 76, 34, delegate { RefreshDisabled(); },
                "重新读取本工具的已禁用规则并刷新列表与详情（只读）。");
            btnRefresh.Location = new Point(24, 8);
            page.Controls.Add(btnRefresh);

            _btnRestore = UiHelpers.MakeButton("恢复所选", 104, 34, Theme.Accent, Color.White, delegate { OnRestoreDisabledClick(); });
            _btnRestore.Location = new Point(110, 8);
            page.Controls.Add(_btnRestore);

            Button btnExport = UiHelpers.MakeSecondaryButton("导出清单", 96, 34, delegate { ExportBlocked(); });
            btnExport.Location = new Point(224, 8);
            page.Controls.Add(btnExport);

            Button btnUndo = UiHelpers.MakeSecondaryButton("撤销上次", 100, 34, delegate { OnUndoLastClick(); });
            btnUndo.Location = new Point(330, 8);
            page.Controls.Add(btnUndo);

            Label tip = new Label();
            tip.Text = "已屏蔽项保存在本地 blocked.json 并同步写入 HKCU；静态项按身份覆盖全部右键场景，恢复时一次性还原所有注册点。";
            tip.AutoSize = false;
            tip.Size = new Size(356, 34);
            tip.TextAlign = ContentAlignment.MiddleLeft;
            tip.Font = Theme.UiFontSmall;
            tip.ForeColor = Theme.TextSecondary;
            tip.Location = new Point(440, 8);
            page.Controls.Add(tip);

            _lvDisabled = new ListView();
            UiHelpers.StyleListView(_lvDisabled);
            _lvDisabled.ShowItemToolTips = true;
            _lvDisabled.Location = new Point(24, 52);
            _lvDisabled.Size = new Size(784, 360);
            _lvDisabled.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lvDisabled.Columns.Add("名称", 132);
            _lvDisabled.Columns.Add("来源", 96);
            _lvDisabled.Columns.Add("屏蔽时间", 168);
            _lvDisabled.Columns.Add("覆盖场景", 232);
            _lvDisabled.Columns.Add("说明", 132);
            _lvDisabled.SelectedIndexChanged += delegate { UpdateDisabledDetail(); };
            _lvDisabled.DoubleClick += delegate { OpenDisabledLocation(); };
            ContextMenuStrip menu = DetailUi.BuildStandardMenu(this,
                delegate { OpenDisabledLocation(); },
                delegate { UpdateDisabledDetail(); },
                delegate { return GetDisabledDetailText(); },
                delegate(string s) { SetStatus(s); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("恢复所选（解除禁用）", null, delegate { OnRestoreDisabledClick(); });
            _lvDisabled.ContextMenuStrip = menu;
            page.Controls.Add(_lvDisabled);

            _txtDisabledDetail = AddDetailArea(page, "详情", 418, 156);
            return page;
        }

        private BlockRule GetSelectedBlockRule()
        {
            if (_lvDisabled == null || _lvDisabled.SelectedItems.Count == 0) return null;
            return _lvDisabled.SelectedItems[0].Tag as BlockRule;
        }

        private static string BuildBlockRuleDetail(BlockRule r)
        {
            if (r == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("显示名称：" + r.DisplayName);
            string sourceLabel = r.SourceType == "ShellExtension" ? "Shell 扩展（COM 处理器）"
                : (r.SourceType == "SystemItem" ? "系统菜单项（分级保护·当前用户隐藏）" : "静态菜单项（注册表 verb）");
            sb.AppendLine("来源类型：" + sourceLabel);
            sb.AppendLine("规则 ID：" + r.Id);
            sb.AppendLine("状态：" + r.State + "    屏蔽时间：" + r.BlockedAt);
            sb.AppendLine("右键对象/上下文：" + (string.IsNullOrEmpty(r.ContextText) ? "（未记录）" : r.ContextText));
            sb.AppendLine("说明/备注：" + (string.IsNullOrEmpty(r.Note) ? "（无）" : r.Note));
            if (r.SourceType == "ShellExtension")
            {
                sb.AppendLine("CLSID：" + (string.IsNullOrEmpty(r.Clsid) ? "（无）" : r.Clsid));
                sb.AppendLine("处理器注册表键：" + (string.IsNullOrEmpty(r.HandlerKey) ? "（无）" : r.HandlerKey));
                sb.AppendLine("CLSID 注册表完整路径：HKEY_CLASSES_ROOT\\CLSID\\" + r.Clsid);
            }
            else if (r.SourceType == "SystemItem")
            {
                SystemMenuPolicyEntry pol = SystemMenuPolicy.FindByKey(r.VerbName);
                sb.AppendLine("系统项策略标识：" + (r.VerbName ?? "（无）"));
                sb.AppendLine("隐藏方式：" + (pol == null ? "（策略表未找到，按备份还原）" : SystemMenuPolicy.MechanismLabel(pol.Mechanism)));
                sb.AppendLine("隐藏机制键/CLSID：" + (string.IsNullOrEmpty(r.HandlerKey) ? "（无）" : r.HandlerKey)
                    + (string.IsNullOrEmpty(r.Clsid) ? "" : "    CLSID " + r.Clsid));
            }
            sb.AppendLine("主注册表路径：" + (string.IsNullOrEmpty(r.RegistryPath) ? "（无）" : r.RegistryPath));
            sb.AppendLine("VerbName：" + (string.IsNullOrEmpty(r.VerbName) ? "（无）" : r.VerbName));
            sb.AppendLine("身份标识 TargetIdentity：" + (string.IsNullOrEmpty(r.TargetIdentity) ? "（无）" : r.TargetIdentity));
            sb.AppendLine("命令指纹 CommandFingerprint：" + (string.IsNullOrEmpty(r.CommandFingerprint) ? "（无）" : r.CommandFingerprint));
            int locCount = r.Locations == null ? 0 : r.Locations.Count;
            sb.AppendLine("覆盖的注册表位置（共 " + locCount + " 处）：");
            if (locCount == 0) sb.AppendLine("  （旧规则未记录 Locations，仅记录了主路径）");
            for (int i = 0; i < locCount; i++)
            {
                BlockLocation loc = r.Locations[i];
                if (loc == null) continue;
                sb.AppendLine("  " + (i + 1).ToString() + ". [" + (loc.Scope ?? "") + "] " + loc.RegistryPath);
                sb.AppendLine("      类键：" + (loc.ClassKey ?? "") + "  根：" + (loc.SourceHive ?? "") + "  已写入屏蔽：" + (loc.Applied ? "是" : "否（原本已禁用）"));
            }
            sb.AppendLine("屏蔽前备份编号：" + (string.IsNullOrEmpty(r.BackupId) ? "（无）" : r.BackupId));
            if (r.BackupIds != null && r.BackupIds.Count > 0)
                sb.AppendLine("关联备份编号：" + string.Join("、", r.BackupIds.ToArray()));
            sb.AppendLine("双击/右键“打开 / 定位位置”：在 regedit 中定位第一个覆盖注册表路径；Shell 扩展则定位 CLSID 键。");
            return sb.ToString();
        }

        private string GetDisabledDetailText()
        {
            BlockRule r = GetSelectedBlockRule();
            return r == null ? "请选择一条已禁用项查看详情。" : BuildBlockRuleDetail(r);
        }

        private void UpdateDisabledDetail()
        {
            SetDetailText(_txtDisabledDetail, GetDisabledDetailText());
        }

        private void OpenDisabledLocation()
        {
            BlockRule r = GetSelectedBlockRule();
            if (r == null) { SetStatus("请先选择一条已禁用项。"); return; }
            string path = "";
            if (r.Locations != null && r.Locations.Count > 0 && r.Locations[0] != null) path = r.Locations[0].RegistryPath ?? "";
            if (string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(r.RegistryPath)) path = r.RegistryPath;
            if (string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(r.HandlerKey)) path = r.HandlerKey;
            if (string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(r.Clsid)) path = "HKEY_CLASSES_ROOT\\CLSID\\" + r.Clsid;
            if (!string.IsNullOrEmpty(path) && (path.StartsWith("HKEY_", StringComparison.OrdinalIgnoreCase) || path.StartsWith("HK", StringComparison.OrdinalIgnoreCase)))
            {
                if (DetailUi.OpenRegistryLocation(this, path)) SetStatus("已在注册表中定位：" + path);
                return;
            }
            if (!string.IsNullOrEmpty(r.BackupId))
            {
                string dir = Path.Combine(_app.BackupStore.BackupDir, r.BackupId);
                if (DetailUi.OpenFileLocation(this, dir)) SetStatus("已在资源管理器中定位备份目录：" + dir);
                return;
            }
            SetStatus("该规则没有可定位的注册表路径。");
        }

        private void RefreshDisabled()
        {
            if (_lvDisabled == null) return;
            _lvDisabled.BeginUpdate();
            _lvDisabled.Items.Clear();
            List<BlockRule> rules = _blocker.GetActiveRules();
            for (int i = 0; i < rules.Count; i++)
            {
                BlockRule r = rules[i];
                int locCount = (r.Locations == null) ? 0 : r.Locations.Count;
                string coverage = "全局（CLSID 屏蔽）";
                if (r.SourceType == "StaticVerb")
                {
                    if (locCount > 0)
                    {
                        List<string> scopeNames = new List<string>();
                        for (int j = 0; j < r.Locations.Count; j++)
                        {
                            BlockLocation loc = r.Locations[j];
                            if (loc == null) continue;
                            string sn = string.IsNullOrEmpty(loc.Scope)
                                ? StaticVerbFootprint.ScopeLabel(loc.ClassKey) : loc.Scope;
                            if (sn.Length > 0 && !scopeNames.Contains(sn)) scopeNames.Add(sn);
                        }
                        if (scopeNames.Count > 2)
                            coverage = scopeNames.Count.ToString() + " 个场景：" + scopeNames[0] + "、" + scopeNames[1] + " 等";
                        else
                            coverage = string.Join("、", scopeNames.ToArray()) + "（" + locCount.ToString() + " 处）";
                    }
                    else
                        coverage = "单点（旧规则）：" + StaticVerbFootprint.ScopeLabel(StaticVerbFootprint.GetClassKeyFromPath(r.RegistryPath));
                }
                string sourceTypeShort = r.SourceType == "ShellExtension" ? "Shell 扩展"
                    : (r.SourceType == "SystemItem" ? "系统项（可隐藏）" : "静态菜单项");
                string sourceCol = r.SourceType == "ShellExtension" ? "CLSID " + r.Clsid
                    : (r.SourceType == "SystemItem"
                        ? "策略=" + (r.VerbName ?? "") + (string.IsNullOrEmpty(r.Clsid) ? "" : "  CLSID " + r.Clsid)
                        : "verb=" + (r.VerbName ?? ""));
                if (r.SourceType == "SystemItem") coverage = "当前用户（系统项隐藏：" + (r.VerbName ?? "") + "）";
                ListViewItem lvi = new ListViewItem(r.DisplayName);
                lvi.SubItems.Add(sourceTypeShort);
                lvi.SubItems.Add(r.BlockedAt);
                lvi.SubItems.Add(coverage);
                lvi.SubItems.Add(sourceCol);
                List<string> tipLines = new List<string>();
                tipLines.Add("名称：" + r.DisplayName);
                tipLines.Add("来源：" + sourceTypeShort);
                tipLines.Add("右键对象：" + (r.ContextText ?? ""));
                if (r.SourceType == "ShellExtension")
                {
                    tipLines.Add("CLSID：" + r.Clsid);
                }
                else if (r.SourceType == "SystemItem")
                {
                    SystemMenuPolicyEntry polTip = SystemMenuPolicy.FindByKey(r.VerbName);
                    tipLines.Add("隐藏方式：" + (polTip == null ? "（策略表未找到）" : SystemMenuPolicy.MechanismLabel(polTip.Mechanism)));
                    tipLines.Add("目标注册表：" + (r.RegistryPath ?? ""));
                    if (polTip != null) tipLines.Add("副作用：" + polTip.SideEffect);
                    tipLines.Add("CLSID：" + (r.Clsid ?? ""));
                }
                else
                {
                    tipLines.Add("身份：" + (r.TargetIdentity ?? ""));
                    tipLines.Add("覆盖场景：" + coverage);
                    if (r.Locations != null)
                    {
                        for (int j = 0; j < r.Locations.Count; j++)
                        {
                            if (r.Locations[j] != null)
                                tipLines.Add("· " + r.Locations[j].Scope + "：" + r.Locations[j].RegistryPath
                                    + (r.Locations[j].Applied ? "" : "（原本已禁用）"));
                        }
                    }
                }
                lvi.ToolTipText = BuildBlockRuleDetail(r);
                lvi.Tag = r;
                _lvDisabled.Items.Add(lvi);
            }
            _lvDisabled.EndUpdate();
            if (_lvDisabled.Items.Count > 0) _lvDisabled.Items[0].Selected = true;
            UpdateDisabledDetail();
            SetStatus("已禁用项共 " + rules.Count + " 条");
        }

        private void OnRestoreDisabledClick()
        {
            if (_lvDisabled.SelectedItems.Count == 0)
            {
                SetStatus("请先选择一条已禁用项。");
                return;
            }
            BlockRule rule = _lvDisabled.SelectedItems[0].Tag as BlockRule;
            if (rule == null) return;
            string confirmText = "确定恢复「" + rule.DisplayName + "」吗？\r\n恢复后该菜单项会重新出现在对应右键菜单中。";
            if (rule.SourceType == "StaticVerb")
            {
                int n = rule.Locations == null ? 0 : rule.Locations.Count;
                if (n > 1)
                    confirmText += "\r\n\r\n将按同一菜单项身份一次性解除 " + n.ToString() + " 处注册点的屏蔽（"
                        + StaticVerbFootprint.FormatScopeSummary(rule.Locations) + "）。";
            }
            if (rule.SourceType == "ShellExtension")
                confirmText += "\r\n\r\n注意：恢复 Shell 扩展后本工具会自动重启一次 Windows 资源管理器（任务栏短暂闪烁、已打开的文件夹窗口会关闭），右键菜单才会立即恢复显示。";
            else if (rule.SourceType == "SystemItem")
                confirmText += "\r\n\r\n注意：这是通过分级保护隐藏的系统菜单项，恢复时会按原方式还原当前用户注册表，并自动重启一次 Windows 资源管理器使右键立即恢复显示。";
            DialogResult c = MessageBox.Show(this, confirmText,
                AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (c != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            try
            {
                OpResult r = _blocker.Restore(rule.Id);
                if (r.Ok && (rule.SourceType == "ShellExtension" || rule.SourceType == "SystemItem"))
                {
                    SetStatus("已恢复屏蔽记录，正在重启 Windows 资源管理器使右键立即生效…");
                    Application.DoEvents();
                    OpResult rr = ExplorerRestarter.Restart(_app.Logger);
                    if (!rr.Ok)
                    {
                        _app.Logger.Warn("恢复 Shell 扩展成功，但重启资源管理器失败：" + rr.Message);
                        MessageBox.Show(this, "屏蔽记录已恢复，但自动重启 Windows 资源管理器失败：\r\n" + rr.Message
                            + "\r\n\r\n请手动重启资源管理器、注销或重启电脑后，右键菜单才会恢复显示。",
                            AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        SetStatus("已恢复记录；自动重启资源管理器失败，需手动重启后生效");
                    }
                    else
                    {
                        _app.Logger.Info("恢复后已自动重启资源管理器：" + rule.DisplayName);
                        r.Message = "已恢复并重启资源管理器：" + rule.DisplayName;
                        SetStatus(r.Message);
                    }
                }
                else
                {
                    SetStatus(r.Ok ? r.Message : "恢复失败：" + r.Message);
                    if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            RefreshDisabled();
        }

        private void ExportBlocked()
        {
            List<BlockRule> rules = _blocker.GetActiveRules();
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出已禁用项清单";
                dlg.Filter = "JSON 清单 (*.json)|*.json";
                dlg.FileName = "右键已禁用项清单.json";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    File.WriteAllText(dlg.FileName, js.Serialize(rules), new UTF8Encoding(false));
                    SetStatus("已导出 " + rules.Count + " 条到：" + dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导出失败：" + ex.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        // ==================== 自建菜单项页 ====================
        private Panel BuildAddedPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.PageBg;
            page.Size = new Size(836, 582);

            Button btnRefresh = UiHelpers.MakeSecondaryButton("刷新", 76, 34, delegate { RefreshAdded(); },
                "重新读取本工具记录的自建菜单项并刷新列表与详情（只读）。");
            btnRefresh.Location = new Point(24, 8);
            page.Controls.Add(btnRefresh);

            _btnAddEdit = UiHelpers.MakeButton("新增菜单项", 110, 34, Theme.Accent, Color.White, delegate { OnAddItemClick(); });
            _btnAddEdit.Location = new Point(110, 8);
            page.Controls.Add(_btnAddEdit);

            _btnEditItem = UiHelpers.MakeSecondaryButton("编辑", 76, 34, delegate { OnEditItemClick(); });
            _btnEditItem.Location = new Point(230, 8);
            page.Controls.Add(_btnEditItem);

            _btnDeleteItem = UiHelpers.MakeSecondaryButton("删除", 76, 34, delegate { OnDeleteItemClick(); },
                "删除当前选中的自建菜单项，并清理它在所有已选右键场景中的注册表位置；删除前二次确认并自动备份，可在“备份与还原”页回滚。");
            _btnDeleteItem.Location = new Point(316, 8);
            page.Controls.Add(_btnDeleteItem);

            Button btnUndo = UiHelpers.MakeSecondaryButton("撤销上次", 100, 34, delegate { OnUndoLastClick(); });
            btnUndo.Location = new Point(400, 8);
            page.Controls.Add(btnUndo);

            Label tip = new Label();
            tip.Text = "自建项可一次覆盖多个场景；支持 Shift 限定、分隔线、子菜单。";
            tip.AutoSize = false;
            tip.Size = new Size(280, 34);
            tip.TextAlign = ContentAlignment.MiddleLeft;
            tip.Font = Theme.UiFontSmall;
            tip.ForeColor = Theme.TextSecondary;
            tip.Location = new Point(510, 8);
            page.Controls.Add(tip);

            _lvAdded = new ListView();
            UiHelpers.StyleListView(_lvAdded);
            _lvAdded.ShowItemToolTips = true;
            _lvAdded.Location = new Point(24, 52);
            _lvAdded.Size = new Size(784, 360);
            _lvAdded.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lvAdded.Columns.Add("显示名称", 145);
            _lvAdded.Columns.Add("程序", 215);
            _lvAdded.Columns.Add("作用范围", 220);
            _lvAdded.Columns.Add("位置", 60);
            _lvAdded.Columns.Add("创建时间", 130);
            _lvAdded.SelectedIndexChanged += delegate { UpdateAddedDetail(); };
            _lvAdded.DoubleClick += delegate { OpenAddedLocation(); };
            ContextMenuStrip menu = DetailUi.BuildStandardMenu(this,
                delegate { OpenAddedLocation(); },
                delegate { UpdateAddedDetail(); },
                delegate { return GetAddedDetailText(); },
                delegate(string s) { SetStatus(s); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("打开程序文件位置", null, delegate { OpenAddedExeLocation(); });
            menu.Items.Add("编辑所选", null, delegate { OnEditItemClick(); });
            menu.Items.Add("删除所选", null, delegate { OnDeleteItemClick(); });
            _lvAdded.ContextMenuStrip = menu;
            page.Controls.Add(_lvAdded);

            _txtAddedDetail = AddDetailArea(page, "详情", 418, 156);
            return page;
        }

        private AddedItem GetSelectedAddedItem()
        {
            if (_lvAdded == null || _lvAdded.SelectedItems.Count == 0) return null;
            return _lvAdded.SelectedItems[0].Tag as AddedItem;
        }

        private static string BuildAddedItemDetail(AddedItem a)
        {
            if (a == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("显示名称：" + a.DisplayName);
            sb.AppendLine("自建项 ID：" + a.Id);
            sb.AppendLine("程序完整路径 ExePath：" + (string.IsNullOrEmpty(a.ExePath) ? "（无）" : (a.ExePath + " " + DetailUi.ExistsMark(a.ExePath))));
            sb.AppendLine("启动参数 Arguments：" + (string.IsNullOrEmpty(a.Arguments) ? "（无）" : a.Arguments));
            sb.AppendLine("图标路径 IconPath：" + (string.IsNullOrEmpty(a.IconPath) ? "（沿用程序图标）" : (a.IconPath + " " + DetailUi.ExistsMark(a.IconPath))));
            sb.AppendLine("作用范围 Scope：" + a.Scope + " —— " + MenuItemAdder.LocationScopesDisplay(a));
            sb.AppendLine("菜单位置 Position：" + (a.Position == "Top" ? "顶部" : "底部"));
            sb.AppendLine("右键上下文：" + (string.IsNullOrEmpty(a.ContextText) ? "（未记录）" : a.ContextText));
            sb.AppendLine("仅按住 Shift 显示：" + (a.ShiftOnly ? "是" : "否"));
            sb.AppendLine("前面加分隔线：" + (a.SeparatorBefore ? "是" : "否"));
            sb.AppendLine("分组/子菜单名 GroupName：" + (string.IsNullOrEmpty(a.GroupName) ? "（无）" : a.GroupName));
            sb.AppendLine("主注册表路径：" + (string.IsNullOrEmpty(a.RegistryPath) ? "（无）" : a.RegistryPath));
            int locCount = a.Locations == null ? 0 : a.Locations.Count;
            sb.AppendLine("写入的注册表位置（共 " + locCount + " 处）：");
            if (locCount == 0) sb.AppendLine("  （未记录 Locations）");
            for (int i = 0; i < locCount; i++)
            {
                AddedLocation loc = a.Locations[i];
                if (loc == null) continue;
                sb.AppendLine("  " + (i + 1).ToString() + ". [" + (loc.Scope ?? "") + "] " + loc.RegistryPath);
            }
            sb.AppendLine("创建时间：" + a.CreatedAt);
            sb.AppendLine("双击/右键“打开 / 定位位置”：在 regedit 中定位第一条写入的注册表路径；右键“打开程序文件位置”可在资源管理器中选中程序 exe。");
            return sb.ToString();
        }

        private string GetAddedDetailText()
        {
            AddedItem a = GetSelectedAddedItem();
            return a == null ? "请选择一条自建菜单项查看详情。" : BuildAddedItemDetail(a);
        }

        private void UpdateAddedDetail()
        {
            SetDetailText(_txtAddedDetail, GetAddedDetailText());
        }

        private void OpenAddedLocation()
        {
            AddedItem a = GetSelectedAddedItem();
            if (a == null) { SetStatus("请先选择一条自建菜单项。"); return; }
            string path = "";
            if (a.Locations != null && a.Locations.Count > 0 && a.Locations[0] != null) path = a.Locations[0].RegistryPath ?? "";
            if (string.IsNullOrEmpty(path)) path = a.RegistryPath ?? "";
            if (string.IsNullOrEmpty(path)) { SetStatus("该自建项没有记录注册表路径。"); return; }
            if (DetailUi.OpenRegistryLocation(this, path)) SetStatus("已在注册表中定位：" + path);
        }

        private void OpenAddedExeLocation()
        {
            AddedItem a = GetSelectedAddedItem();
            if (a == null) { SetStatus("请先选择一条自建菜单项。"); return; }
            if (string.IsNullOrEmpty(a.ExePath)) { SetStatus("该自建项没有记录程序路径。"); return; }
            if (DetailUi.OpenFileLocation(this, a.ExePath)) SetStatus("已在资源管理器中定位程序：" + a.ExePath);
        }

        private void RefreshAdded()
        {
            if (_lvAdded == null) return;
            _lvAdded.BeginUpdate();
            _lvAdded.Items.Clear();
            List<AddedItem> items = _adder.GetItems();
            for (int i = 0; i < items.Count; i++)
            {
                AddedItem a = items[i];
                ListViewItem lvi = new ListViewItem(a.DisplayName);
                lvi.SubItems.Add(a.ExePath);
                lvi.SubItems.Add(MenuItemAdder.LocationScopesDisplay(a));
                lvi.SubItems.Add(a.Position == "Top" ? "顶部" : "底部");
                lvi.SubItems.Add(a.CreatedAt);
                lvi.ToolTipText = BuildAddedItemDetail(a);
                lvi.Tag = a;
                _lvAdded.Items.Add(lvi);
            }
            _lvAdded.EndUpdate();
            if (_lvAdded.Items.Count > 0) _lvAdded.Items[0].Selected = true;
            UpdateAddedDetail();
            SetStatus("自建菜单项共 " + items.Count + " 条");
        }

        private void OnAddItemClick()
        {
            ContextInfo ctx = new ContextInfo();
            ctx.Type = ContextType.File;
            using (AddItemDialog dlg = new AddItemDialog(_app, ctx, null))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    SetStatus("已新增自建菜单项。");
                    RefreshAdded();
                }
            }
        }

        private static string ExtractExtensionFromPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try
            {
                string marker = "SystemFileAssociations\\";
                int idx = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    string rest = path.Substring(idx + marker.Length);
                    int slash = rest.IndexOf('\\');
                    if (slash > 0) return rest.Substring(0, slash);
                }
            }
            catch
            {
            }
            return "";
        }

        private ContextInfo BuildContextForItem(AddedItem item)
        {
            ContextInfo ctx = new ContextInfo();
            ctx.Type = ContextType.File;
            string ext = "";
            if (item != null && item.Locations != null)
            {
                for (int i = 0; i < item.Locations.Count && ext.Length == 0; i++)
                {
                    AddedLocation loc = item.Locations[i];
                    if (loc != null && loc.Scope == "currentExt")
                        ext = ExtractExtensionFromPath(loc.RegistryPath);
                }
            }
            if (ext.Length == 0 && item != null && item.Scope == "currentExt")
                ext = ExtractExtensionFromPath(item.RegistryPath);
            if (ext.Length > 0) ctx.Extension = ext;
            return ctx;
        }

        private void OnEditItemClick()
        {
            if (_lvAdded.SelectedItems.Count == 0)
            {
                SetStatus("请先选择一个自建菜单项。");
                return;
            }
            AddedItem item = _lvAdded.SelectedItems[0].Tag as AddedItem;
            if (item == null) return;
            ContextInfo ctx = BuildContextForItem(item);
            using (AddItemDialog dlg = new AddItemDialog(_app, ctx, item))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    SetStatus("已保存修改。");
                    RefreshAdded();
                }
            }
        }

        private void OnDeleteItemClick()
        {
            if (_lvAdded.SelectedItems.Count == 0)
            {
                SetStatus("请先选择一个自建菜单项。");
                return;
            }
            AddedItem item = _lvAdded.SelectedItems[0].Tag as AddedItem;
            if (item == null) return;
            int locCount = (item.Locations == null || item.Locations.Count == 0) ? 1 : item.Locations.Count;
            string scopeText = MenuItemAdder.LocationScopesDisplay(item);
            DialogResult c = MessageBox.Show(this, "确定删除自建菜单项「" + item.DisplayName + "」吗？\r\n将同步清理它在 " + locCount.ToString()
                + " 个右键场景的全部位置：" + scopeText + "\r\n\r\n删除前会自动备份，可在「备份与还原」中回滚。",
                AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (c != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            try
            {
                OpResult r = _adder.Remove(item.Id);
                SetStatus(r.Ok ? r.Message : "删除失败：" + r.Message);
                if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            RefreshAdded();
        }

        // ==================== 备份页 ====================
        private Panel BuildBackupPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.PageBg;
            page.Size = new Size(836, 582);

            Button btnRefresh = UiHelpers.MakeSecondaryButton("刷新", 76, 34, delegate { RefreshBackups(); },
                "重新扫描备份目录并刷新备份列表和详情（只读）。");
            btnRefresh.Location = new Point(24, 8);
            page.Controls.Add(btnRefresh);

            Button btnCreate = UiHelpers.MakeButton("立即备份", 100, 34, Theme.Accent, Color.White, delegate { OnManualBackup(); });
            btnCreate.Location = new Point(110, 8);
            page.Controls.Add(btnCreate);

            _btnRestoreBackup = UiHelpers.MakeSecondaryButton("还原所选", 100, 34, delegate { OnRestoreBackupClick(); },
                "把选中的备份还原到当前用户注册表；还原前会自动再备份当前状态，还原后入口可能指向旧路径，可回“入口设置”点击修复入口。");
            _btnRestoreBackup.Location = new Point(220, 8);
            page.Controls.Add(_btnRestoreBackup);

            Button btnOpen = UiHelpers.MakeSecondaryButton("打开备份目录", 112, 34, delegate { OpenFolder(_app.BackupStore.BackupDir); });
            btnOpen.Location = new Point(330, 8);
            page.Controls.Add(btnOpen);

            Button btnPkgExport = UiHelpers.MakeSecondaryButton("导出规则包", 104, 34, delegate { OnExportPackage(); });
            btnPkgExport.Location = new Point(452, 8);
            page.Controls.Add(btnPkgExport);

            Button btnPkgImport = UiHelpers.MakeSecondaryButton("导入规则包", 104, 34, delegate { OnImportPackage(); });
            btnPkgImport.Location = new Point(566, 8);
            page.Controls.Add(btnPkgImport);

            _lvBackup = new ListView();
            UiHelpers.StyleListView(_lvBackup);
            _lvBackup.ShowItemToolTips = true;
            _lvBackup.Location = new Point(24, 52);
            _lvBackup.Size = new Size(784, 360);
            _lvBackup.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lvBackup.Columns.Add("备份编号", 210);
            _lvBackup.Columns.Add("时间", 145);
            _lvBackup.Columns.Add("操作", 150);
            _lvBackup.Columns.Add("键数", 55);
            _lvBackup.Columns.Add("说明", 230);
            _lvBackup.SelectedIndexChanged += delegate { UpdateBackupDetail(); };
            _lvBackup.DoubleClick += delegate { OpenBackupLocation(); };
            ContextMenuStrip menu = DetailUi.BuildStandardMenu(this,
                delegate { OpenBackupLocation(); },
                delegate { UpdateBackupDetail(); },
                delegate { return GetBackupDetailText(); },
                delegate(string s) { SetStatus(s); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("还原所选备份", null, delegate { OnRestoreBackupClick(); });
            _lvBackup.ContextMenuStrip = menu;
            page.Controls.Add(_lvBackup);

            _txtBackupDetail = AddDetailArea(page, "详情", 418, 156);
            return page;
        }

        private BackupRecord GetSelectedBackup()
        {
            if (_lvBackup == null || _lvBackup.SelectedItems.Count == 0) return null;
            return _lvBackup.SelectedItems[0].Tag as BackupRecord;
        }

        private string BuildBackupRecordDetail(BackupRecord r)
        {
            if (r == null) return "";
            StringBuilder sb = new StringBuilder();
            string dir = Path.Combine(_app.BackupStore.BackupDir, r.BackupId ?? "");
            sb.AppendLine("备份编号：" + r.BackupId);
            sb.AppendLine("备份时间：" + r.CreatedAt);
            sb.AppendLine("操作类型：" + r.Operation);
            sb.AppendLine("说明：" + (string.IsNullOrEmpty(r.Note) ? "（无）" : r.Note));
            sb.AppendLine("备份目录完整路径：" + dir + " " + DetailUi.ExistsMark(dir));
            int keyCount = r.Keys == null ? 0 : r.Keys.Count;
            sb.AppendLine("备份注册表键（共 " + keyCount + " 个）：");
            if (keyCount == 0) sb.AppendLine("  （无）");
            for (int i = 0; i < keyCount; i++) sb.AppendLine("  " + (i + 1).ToString() + ". " + r.Keys[i]);
            int regCount = r.RegFiles == null ? 0 : r.RegFiles.Count;
            sb.AppendLine("注册表导出 .reg 文件（共 " + regCount + " 个）：");
            if (regCount == 0) sb.AppendLine("  （无）");
            for (int i = 0; i < regCount; i++)
            {
                string f = r.RegFiles[i];
                if (!string.IsNullOrEmpty(f) && !Path.IsPathRooted(f)) f = Path.Combine(dir, f);
                sb.AppendLine("  " + (i + 1).ToString() + ". " + f + " " + (string.IsNullOrEmpty(f) ? "" : DetailUi.ExistsMark(f)));
            }
            int snapCount = r.SnapshotFiles == null ? 0 : r.SnapshotFiles.Count;
            sb.AppendLine("快照文件（共 " + snapCount + " 个）：");
            if (snapCount == 0) sb.AppendLine("  （无）");
            for (int i = 0; i < snapCount; i++)
            {
                string f = r.SnapshotFiles[i];
                if (!string.IsNullOrEmpty(f) && !Path.IsPathRooted(f)) f = Path.Combine(dir, f);
                sb.AppendLine("  " + (i + 1).ToString() + ". " + f + " " + (string.IsNullOrEmpty(f) ? "" : DetailUi.ExistsMark(f)));
            }
            sb.AppendLine("双击/右键“打开 / 定位位置”：在资源管理器中打开备份目录。");
            return sb.ToString();
        }

        private string GetBackupDetailText()
        {
            BackupRecord r = GetSelectedBackup();
            return r == null ? "请选择一份备份查看详情。" : BuildBackupRecordDetail(r);
        }

        private void UpdateBackupDetail()
        {
            SetDetailText(_txtBackupDetail, GetBackupDetailText());
        }

        private void OpenBackupLocation()
        {
            BackupRecord r = GetSelectedBackup();
            if (r == null) { SetStatus("请先选择一份备份。"); return; }
            string dir = Path.Combine(_app.BackupStore.BackupDir, r.BackupId ?? "");
            if (DetailUi.OpenFileLocation(this, dir)) SetStatus("已在资源管理器中打开备份目录：" + dir);
            else SetStatus("备份目录不存在：" + dir);
        }

        private void RefreshBackups()
        {
            if (_lvBackup == null) return;
            _lvBackup.BeginUpdate();
            _lvBackup.Items.Clear();
            List<BackupRecord> list = _app.BackupStore.ListBackups();
            for (int i = 0; i < list.Count; i++)
            {
                BackupRecord r = list[i];
                ListViewItem lvi = new ListViewItem(r.BackupId);
                lvi.SubItems.Add(r.CreatedAt);
                lvi.SubItems.Add(r.Operation);
                lvi.SubItems.Add((r.Keys == null ? 0 : r.Keys.Count).ToString());
                lvi.SubItems.Add(r.Note);
                lvi.ToolTipText = BuildBackupRecordDetail(r);
                lvi.Tag = r;
                _lvBackup.Items.Add(lvi);
            }
            _lvBackup.EndUpdate();
            if (_lvBackup.Items.Count > 0) _lvBackup.Items[0].Selected = true;
            UpdateBackupDetail();
            SetStatus("备份共 " + list.Count + " 份；目录：" + _app.BackupStore.BackupDir);
        }

        private void OnManualBackup()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                List<string> keys = new List<string>();
                List<SceneDef> scenes = ShellVerbRegistrar.GetScenes();
                for (int i = 0; i < scenes.Count; i++) keys.Add(scenes[i].EntryKeyPath);
                keys.Add(AppConstants.BlockedKeyPath);
                List<AddedItem> added = _adder.GetItems();
                for (int i = 0; i < added.Count; i++)
                {
                    if (_app.Registry.IsWriteAllowed(added[i].RegistryPath)) keys.Add(added[i].RegistryPath);
                }
                BackupRecord rec = _app.BackupStore.CreateBackup("manual", keys, "用户手动创建的全量备份");
                SetStatus("备份已创建：" + rec.BackupId + "（" + rec.Keys.Count + " 个键）");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "备份失败：" + ex.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            RefreshBackups();
        }

        private void OnRestoreBackupClick()
        {
            if (_lvBackup.SelectedItems.Count == 0)
            {
                SetStatus("请先选择一份备份。");
                return;
            }
            BackupRecord rec = _lvBackup.SelectedItems[0].Tag as BackupRecord;
            if (rec == null) return;
            DialogResult c = MessageBox.Show(this,
                "确定还原备份「" + rec.BackupId + "」吗？\r\n\r\n还原前会自动再备份当前状态。还原后入口可能指向旧路径，可回到「入口设置」点击修复入口。",
                AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (c != DialogResult.Yes) return;
            Cursor = Cursors.WaitCursor;
            try
            {
                OpResult r = _app.BackupStore.RestoreBackup(rec.BackupId, true);
                SetStatus(r.Ok ? r.Message : "还原失败：" + r.Message);
                if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            RefreshBackups();
        }

        private void OnExportPackage()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出规则包（已禁用规则 + 自建项 + 新建菜单禁用）";
                dlg.Filter = "右键规则包 (*.json)|*.json";
                dlg.FileName = "右键菜单规则包-" + DateTime.Now.ToString("yyyyMMdd") + ".json";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Cursor = Cursors.WaitCursor;
                try
                {
                    OpResult r = new ConfigPackageService(_app).Export(dlg.FileName);
                    SetStatus(r.Ok ? r.Message + " → " + dlg.FileName : "导出失败：" + r.Message);
                    if (!r.Ok) MessageBox.Show(this, r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    else MessageBox.Show(this, r.Message + "\r\n\r\n文件：" + dlg.FileName, AppConstants.ProductName,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                finally { Cursor = Cursors.Default; }
            }
        }

        private void OnImportPackage()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择要导入的右键规则包";
                dlg.Filter = "右键规则包 (*.json)|*.json|所有文件 (*.*)|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                DialogResult c = MessageBox.Show(this,
                    "导入规则包会向本机当前用户注册表写入：禁用规则（HKCU 静态项/Shell 扩展屏蔽）、自建菜单项、新建菜单禁用。\r\n\r\n"
                    + "写入前都会自动备份；目标程序在本机不存在的自建项会跳过。继续导入吗？",
                    AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (c != DialogResult.Yes) return;
                Cursor = Cursors.WaitCursor;
                try
                {
                    OpResult r = new ConfigPackageService(_app).Import(dlg.FileName);
                    SetStatus(r.Ok ? r.Message : "导入失败：" + r.Message);
                    string text = r.Ok ? r.Message + (string.IsNullOrEmpty(r.Detail) ? "" : "\r\n\r\n" + r.Detail) : r.Message;
                    MessageBox.Show(this, text, AppConstants.ProductName, MessageBoxButtons.OK,
                        r.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Error);
                }
                finally { Cursor = Cursors.Default; }
                RefreshBackups();
            }
        }

        private void OpenFolder(string path)
        {
            try
            {
                if (!Directory.Exists(path)) Directory.CreateDirectory(path);
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception ex)
            {
                SetStatus("打开目录失败：" + ex.Message);
            }
        }

        // ==================== 诊断页 ====================
        private Panel BuildDiagnosticsPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.PageBg;
            page.Size = new Size(836, 582);

            Button btnCheck = UiHelpers.MakeButton("重新检查", 100, 34, Theme.Accent, Color.White, delegate { RunDiagnostics(); });
            btnCheck.Location = new Point(24, 8);
            page.Controls.Add(btnCheck);

            Button btnRepair = UiHelpers.MakeSecondaryButton("一键修复入口", 126, 34, delegate { OnDiagRepairClick(); });
            btnRepair.Location = new Point(134, 8);
            page.Controls.Add(btnRepair);

            Button btnLog = UiHelpers.MakeSecondaryButton("打开日志目录", 112, 34, delegate { OpenFolder(Path.GetDirectoryName(_app.Logger.LogPath)); });
            btnLog.Location = new Point(270, 8);
            page.Controls.Add(btnLog);

            Button btnCopy = UiHelpers.MakeSecondaryButton("复制报告", 90, 34, delegate { CopyDiag(); });
            btnCopy.Location = new Point(392, 8);
            page.Controls.Add(btnCopy);

            _txtDiag = new TextBox();
            _txtDiag.Multiline = true;
            _txtDiag.ReadOnly = true;
            _txtDiag.ScrollBars = ScrollBars.Vertical;
            _txtDiag.BackColor = Color.White;
            _txtDiag.ForeColor = Theme.TextPrimary;
            _txtDiag.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            _txtDiag.BorderStyle = BorderStyle.FixedSingle;
            _txtDiag.Location = new Point(24, 52);
            _txtDiag.Size = new Size(784, 490);
            _txtDiag.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            page.Controls.Add(_txtDiag);
            return page;
        }

        private void RunDiagnostics()
        {
            try
            {
                _lastReport = _diag.Run();
                if (_txtDiag != null) _txtDiag.Text = _lastReport.ToText().Replace("\n", "\r\n");
                SetStatus(_lastReport.HasError ? "诊断完成：发现异常项，请查看报告。" : "诊断完成：未发现异常。");
            }
            catch (Exception ex)
            {
                _app.Logger.Error("诊断失败", ex);
                SetStatus("诊断失败：" + ex.Message);
            }
        }

        private void OnDiagRepairClick()
        {
            Cursor = Cursors.WaitCursor;
            try
            {
                OpResult r = _registrar.Install(null, "diag-repair", "诊断页一键修复全部入口");
                SetStatus(r.Ok ? "已修复全部入口。" : "修复失败：" + r.Message);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
            RunDiagnostics();
        }

        private void CopyDiag()
        {
            try
            {
                if (_txtDiag != null && _txtDiag.TextLength > 0)
                {
                    Clipboard.SetText(_txtDiag.Text);
                    SetStatus("诊断报告已复制到剪贴板。");
                }
            }
            catch (Exception ex)
            {
                SetStatus("复制失败：" + ex.Message);
            }
        }
    }
}
