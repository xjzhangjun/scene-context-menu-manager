using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ContextMenuEditor
{
    public class InlineEditorForm : Form
    {
        private readonly AppBootstrap _app;
        private readonly ContextInfo _context;
        private readonly MenuBuilder _builder;
        private readonly HandlerProbe _probe;
        private readonly MenuItemBlocker _blocker;
        private readonly StaticVerbEditor _staticEditor;
        private readonly InvalidItemActions _invalidActions;

        private FlowLayoutPanel _rowFlow;
        private Panel _detailPanel;
        private Label _lblTitle;
        private Label _lblTarget;
        private Label _lblSummary;
        private Label _lblStatus;
        private Label _detailTitle;
        private Label _detailSub;
        private TextBox _detailText;
        private FlowLayoutPanel _detailButtons;
        private TextBox _txtSearch;
        private ComboBox _cmbFilter;
        private Button _btnAdd;
        private Button _btnDone;
        private Button _btnUndo;
        private Button _btnBatch;
        private Button _btnCheckAll;
        private Button _btnClearCheck;
        private Button _btnOpenLoc;
        private Button _btnCopyReg;
        private Button _btnCopyCmd;
        private Button _btnEdit;
        private Button _btnInvalidAction;
        private Button _btnCopyAll;
        private MenuModel _model;
        private MenuItemInfo _selectedItem;

        public InlineEditorForm(AppBootstrap app, ContextInfo context)
        {
            _app = app;
            _context = context ?? new ContextInfo();
            _builder = new MenuBuilder(app.Logger);
            _probe = new HandlerProbe(app.Logger);
            _blocker = new MenuItemBlocker(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
            _staticEditor = new StaticVerbEditor(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
            _invalidActions = new InvalidItemActions(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
            _blocker.UpgradeLegacyRules();
            Icon = Theme.AppIcon;
            BuildUi();
            Shown += delegate { LoadMenu(); };
        }

        public MenuModel ItemModel { get { return _model; } }
        public bool IsLoaded { get { return _model != null; } }

        private void BuildUi()
        {
            Text = "现场编辑菜单 - " + AppConstants.ProductName;
            ClientSize = new Size(1100, 800);
            MinimumSize = new Size(920, 620);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.PageBg;
            Font = Theme.UiFont;

            Panel header = new Panel();
            header.Location = new Point(0, 0);
            header.Size = new Size(ClientSize.Width, 76);
            header.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            header.BackColor = Theme.SidebarBg;
            Controls.Add(header);

            _lblTitle = new Label();
            _lblTitle.Text = "现场编辑模式";
            _lblTitle.AutoSize = true;
            _lblTitle.Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold);
            _lblTitle.ForeColor = Color.White;
            _lblTitle.BackColor = Color.Transparent;
            _lblTitle.Location = new Point(22, 14);
            header.Controls.Add(_lblTitle);

            _lblTarget = new Label();
            _lblTarget.AutoSize = false;
            _lblTarget.Location = new Point(23, 46);
            _lblTarget.Size = new Size(1040, 22);
            _lblTarget.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lblTarget.Font = Theme.UiFontSmall;
            _lblTarget.ForeColor = Theme.SidebarMuted;
            _lblTarget.BackColor = Color.Transparent;
            _lblTarget.Text = "对象：" + _context.DisplayTarget + "  ·  关闭窗口即退出，不驻留后台";
            header.Controls.Add(_lblTarget);

            Panel tip = new Panel();
            tip.Location = new Point(0, 76);
            tip.Size = new Size(ClientSize.Width, 64);
            tip.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            tip.BackColor = Theme.AccentLight;
            Controls.Add(tip);

            _lblSummary = new Label();
            _lblSummary.AutoSize = false;
            _lblSummary.Location = new Point(20, 8);
            _lblSummary.Size = new Size(1060, 48);
            _lblSummary.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lblSummary.Font = Theme.UiFontSmall;
            _lblSummary.ForeColor = Theme.AccentText;
            _lblSummary.BackColor = Color.Transparent;
            _lblSummary.Text = "正在读取当前对象的真实右键菜单…";
            tip.Controls.Add(_lblSummary);

            // 工具栏
            Panel toolbar = new Panel();
            toolbar.Location = new Point(0, 140);
            toolbar.Size = new Size(ClientSize.Width, 48);
            toolbar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            toolbar.BackColor = Color.White;
            toolbar.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(Theme.Border, 1)) pe.Graphics.DrawLine(p, 0, toolbar.Height - 1, toolbar.Width, toolbar.Height - 1);
            };
            Controls.Add(toolbar);

            Label lSearch = UiHelpers.MakeLabel("搜索", 8.5f, FontStyle.Regular, Theme.TextSecondary);
            lSearch.AutoSize = true;
            lSearch.Location = new Point(14, 15);
            toolbar.Controls.Add(lSearch);

            _txtSearch = new TextBox();
            _txtSearch.Location = new Point(48, 11);
            _txtSearch.Size = new Size(170, 26);
            _txtSearch.Font = Theme.UiFont;
            _txtSearch.BorderStyle = BorderStyle.FixedSingle;
            _txtSearch.TextChanged += delegate { ApplyFilter(); };
            toolbar.Controls.Add(_txtSearch);

            _cmbFilter = new ComboBox();
            _cmbFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbFilter.Location = new Point(228, 11);
            _cmbFilter.Size = new Size(122, 26);
            _cmbFilter.Font = Theme.UiFont;
            _cmbFilter.Items.AddRange(new object[] { "全部", "可删除", "系统关键", "系统项·可隐藏", "系统组件", "第三方", "失效项", "已忽略", "未知", "已勾选" });
            _cmbFilter.SelectedIndex = 0;
            _cmbFilter.SelectedIndexChanged += delegate { ApplyFilter(); };
            toolbar.Controls.Add(_cmbFilter);

            _btnCheckAll = UiHelpers.MakeSecondaryButton("全选可删", 88, 30, delegate { SetAllChecked(true); });
            _btnCheckAll.Location = new Point(360, 9);
            toolbar.Controls.Add(_btnCheckAll);

            _btnClearCheck = UiHelpers.MakeSecondaryButton("清空勾选", 88, 30, delegate { SetAllChecked(false); });
            _btnClearCheck.Location = new Point(454, 9);
            toolbar.Controls.Add(_btnClearCheck);

            _btnBatch = UiHelpers.MakeButton("批量禁用 (0)", 130, 30, Theme.Accent, Color.White, delegate { BatchDisable(); });
            _btnBatch.Location = new Point(548, 9);
            toolbar.Controls.Add(_btnBatch);

            _rowFlow = new FlowLayoutPanel();
            _rowFlow.Location = new Point(10, 194);
            _rowFlow.Size = new Size(660, ClientSize.Height - 258);
            _rowFlow.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            _rowFlow.FlowDirection = FlowDirection.TopDown;
            _rowFlow.WrapContents = false;
            _rowFlow.AutoScroll = true;
            _rowFlow.BackColor = Color.White;
            _rowFlow.Padding = new Padding(6, 6, 6, 6);
            _rowFlow.Resize += delegate { UpdateRowWidths(); };
            Controls.Add(_rowFlow);

            // 右侧详情面板
            _detailPanel = new Panel();
            _detailPanel.Location = new Point(680, 194);
            _detailPanel.Size = new Size(ClientSize.Width - 690, ClientSize.Height - 258);
            _detailPanel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _detailPanel.BackColor = Color.White;
            _detailPanel.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(Theme.Border, 1)) pe.Graphics.DrawRectangle(p, 0, 0, _detailPanel.Width - 1, _detailPanel.Height - 1);
            };
            Controls.Add(_detailPanel);

            _detailTitle = new Label();
            _detailTitle.AutoSize = false;
            _detailTitle.Location = new Point(14, 12);
            _detailTitle.Size = new Size(360, 26);
            _detailTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _detailTitle.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
            _detailTitle.ForeColor = Theme.TextPrimary;
            _detailTitle.BackColor = Color.Transparent;
            _detailTitle.Text = "条目详情";
            _detailPanel.Controls.Add(_detailTitle);

            _detailSub = new Label();
            _detailSub.AutoSize = false;
            _detailSub.Location = new Point(14, 38);
            _detailSub.Size = new Size(360, 20);
            _detailSub.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _detailSub.Font = Theme.UiFontSmall;
            _detailSub.ForeColor = Theme.TextSecondary;
            _detailSub.BackColor = Color.Transparent;
            _detailSub.Text = "点击左侧任意菜单项查看来源、发布者、签名与文件位置";
            _detailPanel.Controls.Add(_detailSub);

            _detailText = new TextBox();
            _detailText.Location = new Point(14, 64);
            _detailText.Size = new Size(366, 388);
            _detailText.Multiline = true;
            _detailText.ReadOnly = true;
            _detailText.ScrollBars = ScrollBars.Vertical;
            _detailText.BackColor = Color.FromArgb(250, 253, 251);
            _detailText.ForeColor = Theme.TextPrimary;
            _detailText.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
            _detailText.BorderStyle = BorderStyle.FixedSingle;
            _detailPanel.Controls.Add(_detailText);

            _detailButtons = new FlowLayoutPanel();
            _detailButtons.Location = new Point(12, 458);
            _detailButtons.Size = new Size(372, 76);
            _detailButtons.BackColor = Color.Transparent;
            _detailButtons.WrapContents = true;
            _detailButtons.Padding = new Padding(0);
            _detailPanel.Controls.Add(_detailButtons);

            _btnOpenLoc = UiHelpers.MakeButton("打开文件位置", 112, 32, Theme.Accent, Color.White, delegate { OpenFileLocation(); });
            _btnOpenLoc.Margin = new Padding(0, 0, 6, 6);
            _detailButtons.Controls.Add(_btnOpenLoc);

            _btnCopyReg = UiHelpers.MakeSecondaryButton("复制注册表路径", 124, 32, delegate { CopyText("注册表路径", CurrentRegPath()); });
            _btnCopyReg.Margin = new Padding(0, 0, 6, 6);
            _detailButtons.Controls.Add(_btnCopyReg);

            _btnCopyCmd = UiHelpers.MakeSecondaryButton("复制命令", 86, 32, delegate { CopyText("命令", _selectedItem == null ? "" : _selectedItem.Command); });
            _btnCopyCmd.Margin = new Padding(0, 0, 6, 6);
            _detailButtons.Controls.Add(_btnCopyCmd);

            _btnEdit = UiHelpers.MakeSecondaryButton("编辑名称/图标/命令", 160, 32, delegate { EditSelected(); });
            _btnEdit.Margin = new Padding(0, 0, 6, 6);
            _detailButtons.Controls.Add(_btnEdit);

            _btnInvalidAction = UiHelpers.MakeSecondaryButton("诊断与修复…", 118, 32, delegate { OpenInvalidActions(); });
            _btnInvalidAction.Margin = new Padding(0, 0, 6, 6);
            _detailButtons.Controls.Add(_btnInvalidAction);

            _btnCopyAll = UiHelpers.MakeSecondaryButton("复制全部详情", 118, 32, delegate { CopyText("条目详情", _detailText.Text); });
            _btnCopyAll.Margin = new Padding(0, 0, 0, 6);
            _detailButtons.Controls.Add(_btnCopyAll);

            _detailPanel.Resize += delegate { LayoutDetailPanel(); };
            LayoutDetailPanel();

            Panel bottom = new Panel();
            bottom.Location = new Point(0, ClientSize.Height - 58);
            bottom.Size = new Size(ClientSize.Width, 58);
            bottom.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            bottom.BackColor = Color.White;
            bottom.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Border, 1)) e.Graphics.DrawLine(pen, 0, 0, bottom.Width, 0);
            };
            Controls.Add(bottom);

            _lblStatus = new Label();
            _lblStatus.AutoSize = false;
            _lblStatus.Location = new Point(18, 12);
            _lblStatus.Size = new Size(700, 36);
            _lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _lblStatus.Font = Theme.UiFontSmall;
            _lblStatus.ForeColor = Theme.TextSecondary;
            _lblStatus.BackColor = Color.Transparent;
            _lblStatus.Text = "准备就绪";
            bottom.Controls.Add(_lblStatus);

            _btnUndo = UiHelpers.MakeSecondaryButton("撤销上次", 104, 34, delegate { UndoLast(); });
            _btnUndo.Location = new Point(748, 12);
            _btnUndo.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bottom.Controls.Add(_btnUndo);

            _btnAdd = UiHelpers.MakeButton("＋ 添加菜单项", 136, 34, Theme.Accent, Color.White, delegate { AddItem(); });
            _btnAdd.Location = new Point(862, 12);
            _btnAdd.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bottom.Controls.Add(_btnAdd);

            _btnDone = UiHelpers.MakeSecondaryButton("完成", 86, 34, delegate { Close(); });
            _btnDone.Location = new Point(1004, 12);
            _btnDone.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            bottom.Controls.Add(_btnDone);
        }

        /// <summary>
        /// 详情面板底部按钮按实际换行行数计算高度，避免宽度变化或多排按钮被面板下沿裁切。
        /// </summary>
        private void LayoutDetailPanel()
        {
            if (_detailPanel == null || _detailText == null || _detailButtons == null) return;
            int pw = _detailPanel.ClientSize.Width;
            int ph = _detailPanel.ClientSize.Height;
            if (pw < 80 || ph < 120) return;

            int btnWidth = Math.Max(80, pw - 24);
            int rowW = 0;
            int rowH = 0;
            int totalH = 0;
            for (int i = 0; i < _detailButtons.Controls.Count; i++)
            {
                Control c = _detailButtons.Controls[i];
                if (c == null) continue;
                int cw = c.Margin.Left + c.Width + c.Margin.Right;
                int ch = c.Margin.Top + c.Height + c.Margin.Bottom;
                if (rowW > 0 && rowW + cw > btnWidth)
                {
                    totalH += rowH;
                    rowW = 0;
                    rowH = 0;
                }
                rowW += cw;
                if (ch > rowH) rowH = ch;
            }
            totalH += rowH;
            if (totalH < 38) totalH = 38;

            int textTop = 64;
            int minTextH = 60;
            int btnTop = ph - totalH - 8;
            if (btnTop < textTop + minTextH + 6)
            {
                btnTop = textTop + minTextH + 6;
                totalH = Math.Max(38, ph - btnTop - 8);
            }
            _detailButtons.SetBounds(12, btnTop, btnWidth, totalH);
            int textH = btnTop - 6 - textTop;
            if (textH < 40) textH = 40;
            _detailText.SetBounds(14, textTop, Math.Max(80, pw - 28), textH);
        }

        private string CurrentRegPath()
        {
            return _selectedItem == null ? "" : (_selectedItem.RegistryPath ?? "");
        }

        private void SetBusy(bool busy, string status)
        {
            _btnAdd.Enabled = !busy;
            _btnDone.Enabled = !busy;
            _btnUndo.Enabled = !busy && UndoService.GetPending(_app) != null;
            _btnBatch.Enabled = !busy;
            _btnCheckAll.Enabled = !busy;
            _btnClearCheck.Enabled = !busy;
            _txtSearch.Enabled = !busy;
            _cmbFilter.Enabled = !busy;
            if (!string.IsNullOrEmpty(status)) _lblStatus.Text = status;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
            Application.DoEvents();
        }

        public void LoadMenu()
        {
            SetBusy(true, "正在重建当前右键菜单并归因，请稍候…");
            try
            {
                if (!_context.IsValid)
                {
                    ShowMessage("无法打开现场编辑：\r\n" + _context.ErrorMessage, true);
                    return;
                }
                _lblTarget.Text = "对象：" + _context.DisplayTarget + "  ·  关闭窗口即退出，不驻留后台";
                MenuModel model = _builder.Build(_context);
                if (!model.Ok)
                {
                    ShowMessage("读取当前右键菜单失败：\r\n" + model.BuildMessage
                        + "\r\n\r\n可以尝试：关闭本窗口后重试；或确认目标仍然存在。", true);
                    return;
                }
                _probe.Attribute(model);
                _invalidActions.ApplyIgnored(model);
                _model = model;
                RenderRows();
                int removable = 0, broken = 0, ignored = 0;
                for (int i = 0; i < model.Items.Count; i++)
                {
                    if (!model.Items[i].IsLocked) removable++;
                    if (model.Items[i].RiskLevel == "失效项" && !model.Items[i].IsIgnored) broken++;
                    if (model.Items[i].IsIgnored) ignored++;
                }
                _lblSummary.Text = "共读取 " + model.Items.Count + " 项，其中可删除 " + removable + " 项"
                    + (broken > 0 ? "，检测到失效/残留项 " + broken + " 项" : "")
                    + (ignored > 0 ? "，已忽略 " + ignored + " 项" : "") + "。"
                    + "点击任意行可在右侧查看来源、文件位置、发布者与签名；失效/未知项可点击「诊断与修复…」进行重检、重新指向、清理残留或忽略。";
                _lblStatus.Text = "读取完成；关闭窗口后本程序立即退出。";
            }
            catch (Exception ex)
            {
                _app.Logger.Error("现场编辑加载失败", ex);
                ShowMessage("现场编辑加载异常：\r\n" + ex.Message, true);
            }
            finally
            {
                SetBusy(false, null);
                UpdateUndoButton();
            }
        }

        private void UpdateUndoButton()
        {
            UndoRecord rec = UndoService.GetPending(_app);
            if (rec == null)
            {
                _btnUndo.Text = "撤销上次";
                _btnUndo.Enabled = false;
            }
            else
            {
                _btnUndo.Text = "撤销上次";
                _btnUndo.Enabled = true;
            }
        }

        private void ShowMessage(string text, bool error)
        {
            _rowFlow.SuspendLayout();
            while (_rowFlow.Controls.Count > 0)
            {
                Control c = _rowFlow.Controls[0];
                _rowFlow.Controls.RemoveAt(0);
                c.Dispose();
            }
            Label lbl = new Label();
            lbl.AutoSize = false;
            lbl.Text = text;
            lbl.Font = Theme.UiFont;
            lbl.ForeColor = error ? Theme.Danger : Theme.TextSecondary;
            lbl.BackColor = Color.Transparent;
            lbl.Padding = new Padding(16);
            lbl.Size = new Size(630, 160);
            _rowFlow.Controls.Add(lbl);
            _rowFlow.ResumeLayout();
            _lblStatus.Text = error ? "发生错误，详见上方提示。" : "完成";
            if (_detailText != null) _detailText.Text = "";
        }

        private void RenderRows()
        {
            _rowFlow.SuspendLayout();
            while (_rowFlow.Controls.Count > 0)
            {
                Control c = _rowFlow.Controls[0];
                _rowFlow.Controls.RemoveAt(0);
                c.Dispose();
            }
            _selectedItem = null;
            if (_model == null || _model.Items.Count == 0)
            {
                Label empty = new Label();
                empty.Text = "当前上下文没有读取到任何菜单项。";
                empty.AutoSize = false;
                empty.Size = new Size(630, 80);
                empty.TextAlign = ContentAlignment.MiddleCenter;
                empty.ForeColor = Theme.TextSecondary;
                _rowFlow.Controls.Add(empty);
                _detailTitle.Text = "条目详情";
                _detailSub.Text = "当前没有菜单项";
                _detailText.Text = "";
                _btnOpenLoc.Enabled = false;
                _btnEdit.Enabled = false;
                if (_btnInvalidAction != null) _btnInvalidAction.Enabled = false;
            }
            else
            {
                MenuRowControl first = null;
                for (int i = 0; i < _model.Items.Count; i++)
                {
                    MenuRowControl row = new MenuRowControl(_model.Items[i]);
                    row.DeleteClicked += delegate(object sender, EventArgs e) { OnDeleteClicked((MenuRowControl)sender); };
                    row.CheckedChanged += delegate { UpdateBatchButton(); };
                    row.Selected += delegate(object sender, EventArgs e) { SelectRow((MenuRowControl)sender); };
                    _rowFlow.Controls.Add(row);
                    if (first == null) first = row;
                }
                if (first != null) SelectRow(first);
            }
            _rowFlow.ResumeLayout();
            UpdateRowWidths();
            ApplyFilter();
            UpdateBatchButton();
        }

        private void UpdateRowWidths()
        {
            if (_rowFlow == null) return;
            int w = _rowFlow.ClientSize.Width - _rowFlow.Padding.Horizontal - 18;
            if (w < 300) w = 300;
            for (int i = 0; i < _rowFlow.Controls.Count; i++)
            {
                Control c = _rowFlow.Controls[i];
                if (c is MenuRowControl)
                {
                    c.Width = w;
                    c.Height = 46;
                }
            }
        }

        private void SelectRow(MenuRowControl row)
        {
            MenuItemInfo item = row == null ? null : row.Item;
            _selectedItem = item;
            for (int i = 0; i < _rowFlow.Controls.Count; i++)
            {
                MenuRowControl r = _rowFlow.Controls[i] as MenuRowControl;
                if (r != null) r.IsSelected = (r == row);
            }
            ShowDetail(item);
        }

        private void ShowDetail(MenuItemInfo item)
        {
            if (item == null)
            {
                _detailTitle.Text = "条目详情";
                _detailSub.Text = "点击左侧任意菜单项查看详情";
                _detailText.Text = "";
                _btnOpenLoc.Enabled = false;
                _btnEdit.Enabled = false;
                if (_btnInvalidAction != null) _btnInvalidAction.Enabled = false;
                return;
            }
            if (item.SourceKind == MenuSourceKind.StaticVerb && item.AffectedCount == 0)
                ItemInspector.FillAffected(item, _app.Logger);

            _detailTitle.Text = item.Text;
            _detailSub.Text = item.SourceTag + " · " + (string.IsNullOrEmpty(item.RiskLevel) ? "未知" : item.RiskLevel)
                + " · " + (item.IsLocked ? "系统保护/不可删除" : "可禁用/删除");
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine("【基本信息】");
            sb.AppendLine("名称：" + item.Text);
            sb.AppendLine("来源类别：" + item.SourceKind + "（" + item.SourceTag + "）");
            sb.AppendLine("风险等级：" + (string.IsNullOrEmpty(item.RiskLevel) ? "未知" : item.RiskLevel)
                + (string.IsNullOrEmpty(item.RiskReason) ? "" : " —— " + item.RiskReason));
            if (item.IsIgnored) sb.AppendLine("忽略标记：已标记忽略（不再作为失效项提示，可点击「诊断与修复…」取消忽略）");
            sb.AppendLine("锁定状态：" + (item.IsLocked ? ("是（" + item.LockReason + "）") : "否"));
            sb.AppendLine();
            sb.AppendLine("【来源与位置】");
            sb.AppendLine("注册表路径：" + (string.IsNullOrEmpty(item.RegistryPath) ? "（无，动态生成/未归因）" : item.RegistryPath));
            sb.AppendLine("CLSID：" + (string.IsNullOrEmpty(item.Clsid) ? "（无）" : item.Clsid));
            if (item.SourceKind == MenuSourceKind.StaticVerb)
            {
                sb.AppendLine("Verb 名称：" + (string.IsNullOrEmpty(item.VerbName) ? "（无）" : item.VerbName));
                sb.AppendLine("受影响位置：" + item.AffectedCount + " 处"
                    + (string.IsNullOrEmpty(item.AffectedScopes) ? "" : "（" + item.AffectedScopes + "）"));
            }
            sb.AppendLine("命令/命令行：" + (string.IsNullOrEmpty(item.Command) ? "（无）" : item.Command));
            sb.AppendLine();
            sb.AppendLine("【文件信息】");
            sb.AppendLine("解析到的文件：" + (string.IsNullOrEmpty(item.ResolvedFilePath) ? "（未解析到具体文件）" : item.ResolvedFilePath));
            string fileStatus;
            if (string.IsNullOrEmpty(item.ResolvedFilePath)) fileStatus = "未知（未可靠解析到来源文件，不代表失效）";
            else if (item.ResolvedFileExists) fileStatus = "存在";
            else if (item.RiskLevel == "失效项") fileStatus = "不存在（已确认失效/残留项）";
            else fileStatus = "不存在（尚未确认失效）";
            sb.AppendLine("文件状态：" + fileStatus);
            sb.AppendLine("文件版本：" + (string.IsNullOrWhiteSpace(item.FileVersion) ? "（无）" : item.FileVersion));
            sb.AppendLine("发布者/公司：" + (string.IsNullOrWhiteSpace(item.Publisher) ? "（无）" : item.Publisher));
            sb.AppendLine("数字签名：" + (string.IsNullOrWhiteSpace(item.Signature) ? "（无签名信息）" : item.Signature));
            if (!string.IsNullOrEmpty(item.ConflictNote))
            {
                sb.AppendLine();
                sb.AppendLine("【冲突/其他工具标记】");
                sb.AppendLine(item.ConflictNote);
            }
            if (item.IsInferred)
            {
                sb.AppendLine();
                sb.AppendLine("【说明】");
                sb.AppendLine("该扩展在真实菜单里动态追加的项（按命令号连续识别）。");
            }
            _detailText.Text = sb.ToString();

            string reason;
            bool canEdit = _staticEditor.CanEdit(item, out reason);
            _btnEdit.Enabled = canEdit;
            _btnInvalidAction.Enabled = item.RiskLevel == "失效项" || item.RiskLevel == "未知" || item.IsIgnored;
            _btnOpenLoc.Enabled = !string.IsNullOrEmpty(item.ResolvedFilePath);
            _btnCopyReg.Enabled = !string.IsNullOrEmpty(CurrentRegPath());
            _btnCopyCmd.Enabled = !string.IsNullOrEmpty(item.Command);
        }

        private void ApplyFilter()
        {
            if (_rowFlow == null) return;
            string q = _txtSearch == null ? "" : (_txtSearch.Text ?? "").Trim();
            string filter = _cmbFilter == null || _cmbFilter.SelectedItem == null ? "全部" : _cmbFilter.SelectedItem.ToString();
            _rowFlow.SuspendLayout();
            for (int i = 0; i < _rowFlow.Controls.Count; i++)
            {
                MenuRowControl row = _rowFlow.Controls[i] as MenuRowControl;
                if (row == null) continue;
                MenuItemInfo it = row.Item;
                bool match = true;
                if (q.Length > 0)
                {
                    string hay = ((it.Text ?? "") + " " + (it.SourceTag ?? "") + " " + (it.RegistryPath ?? "")
                        + " " + (it.Clsid ?? "") + " " + (it.ResolvedFilePath ?? "") + " " + (it.Command ?? "")).ToLowerInvariant();
                    match = hay.IndexOf(q.ToLowerInvariant(), StringComparison.OrdinalIgnoreCase) >= 0;
                }
                if (match)
                {
                    if (filter == "可删除") match = !it.IsLocked;
                    else if (filter == "系统关键") match = it.RiskLevel == "系统关键";
                    else if (filter == "系统项·可隐藏") match = it.RiskLevel == "系统项·可隐藏";
                    else if (filter == "系统组件") match = it.RiskLevel == "系统组件";
                    else if (filter == "第三方") match = it.RiskLevel == "第三方";
                    else if (filter == "失效项") match = it.RiskLevel == "失效项" && !it.IsIgnored;
                    else if (filter == "已忽略") match = it.IsIgnored;
                    else if (filter == "未知") match = string.IsNullOrEmpty(it.RiskLevel) || it.RiskLevel == "未知";
                    else if (filter == "已勾选") match = row.Checked;
                }
                row.Visible = match;
            }
            _rowFlow.ResumeLayout(true);
            UpdateBatchButton();
        }

        private List<MenuRowControl> CheckedRows()
        {
            List<MenuRowControl> list = new List<MenuRowControl>();
            for (int i = 0; i < _rowFlow.Controls.Count; i++)
            {
                MenuRowControl r = _rowFlow.Controls[i] as MenuRowControl;
                if (r != null && r.Checked && r.Editable) list.Add(r);
            }
            return list;
        }

        private void UpdateBatchButton()
        {
            int n = CheckedRows().Count;
            if (_btnBatch != null) _btnBatch.Text = "批量禁用 (" + n + ")";
        }

        private void SetAllChecked(bool value)
        {
            _rowFlow.SuspendLayout();
            for (int i = 0; i < _rowFlow.Controls.Count; i++)
            {
                MenuRowControl r = _rowFlow.Controls[i] as MenuRowControl;
                if (r == null || !r.Editable) continue;
                if (!value || r.Visible) r.Checked = value;
            }
            _rowFlow.ResumeLayout();
            UpdateBatchButton();
            if (_cmbFilter.SelectedItem != null && _cmbFilter.SelectedItem.ToString() == "已勾选") ApplyFilter();
        }

        private void OnDeleteClicked(MenuRowControl row)
        {
            if (row == null || row.Item == null) return;
            MenuItemInfo item = row.Item;
            if (item.IsLocked)
            {
                MessageBox.Show(this, string.IsNullOrEmpty(item.LockReason) ? "该菜单项已锁定，不能删除。" : item.LockReason,
                    AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<MenuItemInfo> group = new List<MenuItemInfo>();
            if (item.GroupCount > 1 && !string.IsNullOrEmpty(item.GroupId))
            {
                for (int i = 0; i < _model.Items.Count; i++)
                {
                    MenuItemInfo it = _model.Items[i];
                    if (!it.IsLocked && string.Equals(it.GroupId, item.GroupId, StringComparison.OrdinalIgnoreCase))
                        group.Add(it);
                }
            }
            if (group.Count == 0) group.Add(item);

            List<BlockLocation> staticLocations = null;
            string text = "确定要永久删除「" + item.Text + "」吗？\r\n\r\n来源：" + item.SourceTag;
            if (!string.IsNullOrEmpty(item.RiskLevel)) text += "\r\n风险：" + item.RiskLevel;
            if (!string.IsNullOrEmpty(item.ResolvedFilePath)) text += "\r\n文件：" + item.ResolvedFilePath;
            if (!string.IsNullOrEmpty(item.Clsid)) text += "\r\nCLSID：" + item.Clsid;
            if (!string.IsNullOrEmpty(item.RegistryPath)) text += "\r\n注册表：" + item.RegistryPath;
            if (item.SourceKind == MenuSourceKind.StaticVerb)
            {
                staticLocations = _blocker.PreviewStaticLocations(item);
                List<string> scopeLines = new List<string>();
                if (staticLocations != null)
                {
                    for (int i = 0; i < staticLocations.Count; i++)
                    {
                        BlockLocation loc = staticLocations[i];
                        string line = "· " + loc.Scope + "  →  " + loc.RegistryPath;
                        if (!scopeLines.Contains(line)) scopeLines.Add(line);
                    }
                }
                text += "\r\n\r\n全局屏蔽：将按同一菜单项身份（verb + 命令目标）一次性屏蔽当前用户所有右键场景中的 "
                    + (staticLocations == null ? 0 : staticLocations.Count) + " 处注册点：\r\n";
                for (int i = 0; i < scopeLines.Count && i < 8; i++) text += scopeLines[i] + "\r\n";
                if (scopeLines.Count > 8) text += "· ……\r\n";
            }
            if (group.Count > 1)
            {
                text += "\r\n注意：同一扩展/来源在当前菜单生成了 " + group.Count + " 项，将整组一起屏蔽：\r\n";
                for (int i = 0; i < group.Count && i < 8; i++) text += "· " + group[i].Text + "\r\n";
                if (group.Count > 8) text += "· ……\r\n";
            }
            if (item.SourceKind == MenuSourceKind.System)
            {
                SystemMenuPolicyEntry pol = SystemMenuPolicy.Find(item.NormalizedText);
                if (pol != null)
                {
                    text += "\r\n\r\n系统项分级保护：该项属于可安全隐藏的系统菜单项（仅当前用户），将采用「"
                        + SystemMenuPolicy.MechanismLabel(pol.Mechanism) + "」隐藏。\r\n" + pol.Note
                        + "\r\n副作用：" + pol.SideEffect
                        + "\r\n保存后本工具会自动重启一次资源管理器使右键立即生效；可随时在“已禁用项”或「撤销上次」恢复。";
                }
            }
            else if (item.SourceKind == MenuSourceKind.ShellExtension)
                text += "\r\n\r\n重要：Windows 资源管理器会缓存已加载的扩展。保存后本工具会自动重启一次资源管理器（任务栏短暂闪烁、已打开的文件夹窗口会关闭，不影响其它程序），右键菜单才会立即生效。";
            text += "\r\n删除前会自动创建备份，并可直接点击「撤销上次」恢复。继续吗？";

            DialogResult confirm = MessageBox.Show(this, text, AppConstants.ProductName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes) return;

            BlockItemList(group, item, staticLocations, false, text);
        }

        private void BatchDisable()
        {
            List<MenuRowControl> checkedRows = CheckedRows();
            if (checkedRows.Count == 0)
            {
                MessageBox.Show(this, "请先勾选要禁用的菜单项（每行最左侧的小方框），再点击批量禁用。",
                    AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            List<MenuItemInfo> items = new List<MenuItemInfo>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasExtension = false;
            List<string> preview = new List<string>();
            for (int i = 0; i < checkedRows.Count; i++)
            {
                MenuItemInfo it = checkedRows[i].Item;
                if (it == null || it.IsLocked) continue;
                string key = it.GroupId ?? "";
                if (it.GroupCount > 1 && key.Length > 0)
                {
                    if (!seen.Contains(key))
                    {
                        seen.Add(key);
                        for (int j = 0; j < _model.Items.Count; j++)
                        {
                            MenuItemInfo g = _model.Items[j];
                            if (!g.IsLocked && string.Equals(g.GroupId, key, StringComparison.OrdinalIgnoreCase))
                            {
                                items.Add(g);
                                if (g.SourceKind == MenuSourceKind.ShellExtension || g.SourceKind == MenuSourceKind.System) hasExtension = true;
                                if (preview.Count < 10) preview.Add(g.Text);
                            }
                        }
                    }
                }
                else
                {
                    string id = "ID:" + it.Position + ":" + it.Text;
                    if (seen.Contains(id)) continue;
                    seen.Add(id);
                    items.Add(it);
                    if (it.SourceKind == MenuSourceKind.ShellExtension || it.SourceKind == MenuSourceKind.System) hasExtension = true;
                    if (preview.Count < 10) preview.Add(it.Text);
                }
            }
            if (items.Count == 0)
            {
                MessageBox.Show(this, "所选条目中没有可禁用的菜单项。", AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string text = "确定要批量禁用所选 " + checkedRows.Count + " 项吗？实际涉及 " + items.Count + " 个菜单项/扩展：\r\n";
            for (int i = 0; i < preview.Count; i++) text += "· " + preview[i] + "\r\n";
            if (preview.Count >= 10) text += "· ……\r\n";
            if (hasExtension)
                text += "\r\n其中包含 Shell 扩展或系统菜单项：保存后会自动重启一次 Windows 资源管理器使右键立即生效。";
            text += "\r\n删除前会自动备份，完成后可直接点击「撤销上次」恢复全部所选。继续吗？";
            DialogResult confirm = MessageBox.Show(this, text, AppConstants.ProductName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes) return;
            BlockItemList(items, null, null, true, text);
        }

        private void BlockItemList(List<MenuItemInfo> items, MenuItemInfo single, IList<BlockLocation> presetLocations, bool batch, string confirmText)
        {
            SetBusy(true, batch ? "正在批量写入屏蔽并备份…" : "正在写入屏蔽并备份…");
            bool blockedExtension = false;
            List<string> errors = new List<string>();
            List<string> ruleIds = new List<string>();
            string lastBackup = "";
            bool isSingle = !batch && single != null;
            try
            {
                HashSet<string> handledGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < items.Count; i++)
                {
                    MenuItemInfo it = items[i];
                    string gid = it.GroupId ?? "";
                    if (gid.Length > 0 && handledGroups.Contains(gid)) continue;
                    IList<BlockLocation> locs = (isSingle && it == single && it.SourceKind == MenuSourceKind.StaticVerb)
                        ? presetLocations : null;
                    OpResult r = _blocker.Block(it, _context, locs);
                    if (!r.Ok)
                    {
                        errors.Add(it.Text + "：" + r.Message);
                    }
                    else
                    {
                        if (gid.Length > 0) handledGroups.Add(gid);
                        lastBackup = r.Detail ?? "";
                        if (!string.IsNullOrEmpty(r.ItemId)) ruleIds.Add(r.ItemId);
                        if (it.SourceKind == MenuSourceKind.ShellExtension || it.SourceKind == MenuSourceKind.System) blockedExtension = true;
                    }
                }
                if (ruleIds.Count > 0)
                {
                    string desc = batch ? ("批量禁用 " + ruleIds.Count + " 个菜单项/扩展")
                        : ("禁用/删除「" + (single != null ? single.Text : items[0].Text) + "」");
                    UndoService.RecordBlock(_app, ruleIds, desc);
                }
                if (errors.Count > 0)
                {
                    MessageBox.Show(this, "部分操作失败：\r\n" + string.Join("\r\n", errors.ToArray()),
                        AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                _lblStatus.Text = errors.Count == 0
                    ? (batch ? ("已批量禁用 " + ruleIds.Count + " 项") : ("已屏蔽：" + (single != null ? single.Text : "")))
                        + (string.IsNullOrEmpty(lastBackup) ? "" : "（备份 " + lastBackup + "）")
                    : "部分操作失败，请查看提示。";
            }
            catch (Exception ex)
            {
                _app.Logger.Error("现场删除失败", ex);
                MessageBox.Show(this, "删除失败：" + ex.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false, null);
            }
            if (blockedExtension)
            {
                SetBusy(true, "屏蔽已写入，正在重启 Windows 资源管理器使右键立即生效…");
                OpResult rr = ExplorerRestarter.Restart(_app.Logger);
                SetBusy(false, null);
                if (!rr.Ok)
                {
                    _app.Logger.Warn("屏蔽写入成功，但重启资源管理器失败：" + rr.Message);
                    MessageBox.Show(this, "屏蔽记录已写入，但自动重启 Windows 资源管理器失败：\r\n" + rr.Message
                        + "\r\n\r\n请手动重启资源管理器、注销或重启电脑后，右键菜单才会真正消失。",
                        AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    _app.Logger.Info("屏蔽后已自动重启资源管理器并刷新现场编辑窗口：" + (single != null ? single.Text : "批量操作"));
                }
                RestartEditor();
                return;
            }
            LoadMenu();
        }

        private void UndoLast()
        {
            UndoRecord rec = UndoService.GetPending(_app);
            if (rec == null)
            {
                MessageBox.Show(this, "没有可撤销的最近操作。", AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult confirm = MessageBox.Show(this, "确定要撤销上次操作吗？\r\n\r\n" + rec.Description + "\r\n（时间：" + rec.CreatedAt + "）",
                AppConstants.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;
            SetBusy(true, "正在撤销上次操作并恢复备份…");
            bool needRestart = false;
            OpResult r = UndoService.Undo(_app, out needRestart);
            if (!r.Ok)
            {
                SetBusy(false, null);
                MessageBox.Show(this, "撤销失败：\r\n" + r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (needRestart)
            {
                SetBusy(true, "已恢复备份，正在重启资源管理器…");
                OpResult rr = ExplorerRestarter.Restart(_app.Logger);
                SetBusy(false, null);
                if (!rr.Ok) MessageBox.Show(this, "撤销已写入，但自动重启资源管理器失败：\r\n" + rr.Message,
                    AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                RestartEditor();
                return;
            }
            SetBusy(false, null);
            LoadMenu();
            _lblStatus.Text = r.Message;
        }

        private void OpenFileLocation()
        {
            if (_selectedItem == null || string.IsNullOrEmpty(_selectedItem.ResolvedFilePath)) return;
            string path = _selectedItem.ResolvedFilePath;
            if (DetailUi.OpenFileLocation(this, path))
                _lblStatus.Text = "已打开文件位置/所在目录：" + path;
        }

        private void OpenInvalidActions()
        {
            if (_selectedItem == null) return;
            bool changed = false;
            bool restart = false;
            using (InvalidItemActionsDialog dlg = new InvalidItemActionsDialog(_app, _context, _selectedItem, _invalidActions))
            {
                dlg.ShowDialog(this);
                changed = dlg.Changed;
                restart = dlg.NeedExplorerRestart;
            }
            if (restart)
            {
                SetBusy(true, "处理已写入，正在重启 Windows 资源管理器使更改立即生效…");
                OpResult rr = ExplorerRestarter.Restart(_app.Logger);
                SetBusy(false, null);
                if (!rr.Ok)
                {
                    _app.Logger.Warn("失效项处理已写入，但重启资源管理器失败：" + rr.Message);
                    MessageBox.Show(this, "处理记录已写入，但自动重启 Windows 资源管理器失败：\r\n" + rr.Message
                        + "\r\n\r\n请手动重启资源管理器、注销或重启电脑后生效。",
                        AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                RestartEditor();
                return;
            }
            if (changed)
            {
                LoadMenu();
                _lblStatus.Text = "已刷新条目状态。";
            }
        }

        private void CopyText(string label, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                _lblStatus.Text = "没有可复制的" + label + "。";
                return;
            }
            try
            {
                Clipboard.SetText(text);
                _lblStatus.Text = "已复制" + label + "到剪贴板。";
            }
            catch (Exception ex)
            {
                _lblStatus.Text = "复制失败：" + ex.Message;
            }
        }

        private void EditSelected()
        {
            if (_selectedItem == null) return;
            string reason;
            if (!_staticEditor.CanEdit(_selectedItem, out reason))
            {
                MessageBox.Show(this, reason, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (EditStaticItemDialog dlg = new EditStaticItemDialog(_selectedItem))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                OpResult r = _staticEditor.SaveEdit(_selectedItem, dlg.ItemName, dlg.ItemIcon, dlg.ItemCommand);
                if (!r.Ok)
                {
                    MessageBox.Show(this, "保存失败：\r\n" + r.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                MessageBox.Show(this, r.Message + "\r\n可直接点击「撤销上次」恢复修改前的设置。",
                    AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                LoadMenu();
            }
        }

        private void RestartEditor()
        {
            try
            {
                string arg;
                string quoted = "\"" + (_context.Path ?? "") + "\"";
                switch (_context.Type)
                {
                    case ContextType.FolderBackground: arg = "--background " + quoted; break;
                    case ContextType.DesktopBackground: arg = "--desktop " + quoted; break;
                    case ContextType.DriveRoot: arg = "--drive " + quoted; break;
                    case ContextType.ThisPC: arg = "--thispc"; break;
                    case ContextType.RecycleBin: arg = "--recyclebin"; break;
                    default: arg = "--edit " + quoted; break;
                }
                ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath, arg);
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetDirectoryName(Application.ExecutablePath) ?? "";
                Process.Start(psi);
                Close();
            }
            catch (Exception ex)
            {
                _app.Logger.Warn("现场编辑自动重启失败：" + ex.Message);
                SetStatus_Public("已写入屏蔽；请关闭本窗口后重新右键打开“编辑菜单”查看结果。");
            }
        }

        private void SetStatus_Public(string text)
        {
            if (_lblStatus != null) _lblStatus.Text = text;
        }

        private void AddItem()
        {
            using (AddItemDialog dlg = new AddItemDialog(_app, _context, null))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _lblStatus.Text = "已添加自建菜单项，正在重新读取菜单…";
                    LoadMenu();
                }
            }
        }
    }
}
