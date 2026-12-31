using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ContextMenuEditor
{
    public class MenuRowControl : Control
    {
        private MenuItemInfo _item;
        private bool _hoverDelete;
        private bool _hoverRow;
        private bool _hoverCheck;
        private bool _checked;
        private bool _selected;
        private Rectangle _deleteRect;
        private Rectangle _checkRect;
        private readonly ToolTip _tip;

        public event EventHandler DeleteClicked;
        public event EventHandler CheckedChanged;
        public event EventHandler Selected;

        public MenuItemInfo Item { get { return _item; } }
        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
            }
        }
        public bool IsSelected
        {
            get { return _selected; }
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
            }
        }
        public bool Editable { get { return _item != null && !_item.IsLocked; } }

        public MenuRowControl(MenuItemInfo item)
        {
            _tip = new ToolTip();
            _tip.InitialDelay = 300;
            _tip.ReshowDelay = 100;
            _tip.AutoPopDelay = 12000;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 46;
            Width = 600;
            Margin = new Padding(0);
            BackColor = Color.White;
            Font = Theme.UiFont;
            SetItem(item);
        }

        public void SetItem(MenuItemInfo item)
        {
            _item = item;
            string tip = "";
            if (item != null)
            {
                tip = item.Text + "  ·  " + item.SourceTag + (string.IsNullOrEmpty(item.RiskLevel) ? "" : "  ·  " + item.RiskLevel);
                if (item.IsIgnored) tip += "（已标记忽略，不再作为失效项提示）";
                if (item.IsInferred) tip += "\r\n该扩展在真实菜单里动态追加的项（按命令号连续识别）";
                if (!string.IsNullOrEmpty(item.Clsid)) tip += "\r\nCLSID：" + item.Clsid;
                if (!string.IsNullOrEmpty(item.RegistryPath)) tip += "\r\n注册表：" + item.RegistryPath;
                if (!string.IsNullOrEmpty(item.ResolvedFilePath)) tip += "\r\n文件：" + item.ResolvedFilePath;
                if (!string.IsNullOrEmpty(item.LockReason)) tip += "\r\n" + item.LockReason;
                if (item.GroupCount > 1) tip += "\r\n同一来源共 " + item.GroupCount + " 项，删除时整组处理";
                tip += "\r\n单击行查看右侧详情";
                if (!item.IsLocked) tip += "；左侧勾选框用于批量禁用；右侧“删除 × / 删除组 ×”移除该菜单项（写入前自动备份，可撤销）";
            }
            _tip.SetToolTip(this, tip);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color rowBack = Color.White;
            if (_selected) rowBack = Color.FromArgb(232, 246, 238);
            else if (_checked) rowBack = Color.FromArgb(243, 251, 247);
            else if (_hoverRow) rowBack = Color.FromArgb(247, 252, 249);
            g.Clear(rowBack);
            if (_selected)
            {
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                    g.FillRectangle(b, 0, 6, 3, Height - 12);
            }
            using (Pen line = new Pen(Color.FromArgb(232, 244, 237), 1))
            {
                g.DrawLine(line, 10, Height - 1, Width - 10, Height - 1);
            }
            if (_item == null) return;

            // 勾选框
            _checkRect = new Rectangle(8, (Height - 18) / 2, 18, 18);
            if (!_item.IsLocked)
            {
                Rectangle box = new Rectangle(_checkRect.X + 1, _checkRect.Y + 1, 16, 16);
                using (GraphicsPath gp = RoundRect(box, 4))
                {
                    if (_checked)
                    {
                        using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, gp);
                        using (Pen p = new Pen(Color.White, 2f))
                        {
                            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                            g.DrawLines(p, new Point[] {
                                new Point(box.X + 4, box.Y + 8),
                                new Point(box.X + 7, box.Y + 11),
                                new Point(box.X + 12, box.Y + 5)
                            });
                        }
                    }
                    else
                    {
                        using (SolidBrush b = new SolidBrush(_hoverCheck ? Theme.AccentLight : Color.White)) g.FillPath(b, gp);
                        using (Pen p = new Pen(_hoverCheck ? Theme.Accent : Color.FromArgb(196, 210, 201), 1.2f)) g.DrawPath(p, gp);
                    }
                }
            }

            Color iconBack, iconFore;
            switch (_item.SourceKind)
            {
                case MenuSourceKind.ShellExtension:
                    iconBack = Theme.AccentLight; iconFore = Theme.Accent; break;
                case MenuSourceKind.StaticVerb:
                    iconBack = Theme.SuccessLight; iconFore = Theme.Success; break;
                case MenuSourceKind.System:
                    iconBack = Theme.SoftGray; iconFore = Theme.TextMuted; break;
                default:
                    iconBack = Theme.WarnLight; iconFore = Theme.Warn; break;
            }
            Rectangle iconRect = new Rectangle(34, (Height - 24) / 2, 24, 24);
            using (GraphicsPath gp = RoundRect(iconRect, 6))
            using (SolidBrush b = new SolidBrush(iconBack))
            {
                g.FillPath(b, gp);
            }
            DrawCategoryGlyph(g, iconRect, iconFore, _item);

            // 右侧按钮宽度
            int deleteW;
            if (!_item.IsLocked)
                deleteW = _item.GroupCount > 1 ? 82 : 66;
            else
                deleteW = 62;

            // 来源标签
            string tag = _item.SourceTag;
            if (string.IsNullOrEmpty(tag)) tag = _item.IsLocked ? "系统项" : "菜单项";
            if (_item.RiskLevel == "失效项") tag = tag + (_item.IsIgnored ? "·已忽略" : "·失效");
            Size tagSize = TextRenderer.MeasureText(g, tag, Theme.UiFontSmall);
            int tagW = tagSize.Width + 14;
            Color tagBack = Theme.SoftGray, tagFore = Theme.TextSecondary;
            if (_item.RiskLevel == "失效项" && _item.IsIgnored) { tagBack = Theme.SoftGray; tagFore = Theme.TextSecondary; }
            else if (_item.RiskLevel == "失效项") { tagBack = Theme.DangerLight; tagFore = Theme.Danger; }
            else if (_item.SourceKind == MenuSourceKind.ShellExtension) { tagBack = Theme.AccentLight; tagFore = Theme.AccentText; }
            else if (_item.SourceKind == MenuSourceKind.StaticVerb && !_item.IsLocked) { tagBack = Theme.SuccessLight; tagFore = Theme.Success; }
            else if (_item.SourceKind == MenuSourceKind.Unknown) { tagBack = Theme.WarnLight; tagFore = Theme.Warn; }
            Rectangle tagRect = new Rectangle(Width - 10 - deleteW - 8 - tagW, (Height - 21) / 2, tagW, 21);
            using (GraphicsPath gp = RoundRect(tagRect, 10))
            using (SolidBrush b = new SolidBrush(tagBack))
            {
                g.FillPath(b, gp);
            }
            TextRenderer.DrawText(g, tag, Theme.UiFontSmall, tagRect, tagFore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            // 标题
            int textX = 66;
            int textW = Math.Max(20, tagRect.Left - 8 - textX);
            Rectangle textRect = new Rectangle(textX, 0, textW, Height);
            Color textColor = _item.IsGrayed ? Theme.TextMuted : Theme.TextPrimary;
            if (_item.IsLocked && _item.SourceKind == MenuSourceKind.System) textColor = Theme.TextSecondary;
            TextRenderer.DrawText(g, _item.Text, Theme.UiFont, textRect, textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // 删除按钮 / 系统锁定标记
            _deleteRect = new Rectangle(Width - 10 - deleteW, (Height - 26) / 2, deleteW, 26);
            if (_item.IsLocked)
            {
                using (GraphicsPath gp = RoundRect(_deleteRect, 6))
                using (SolidBrush b = new SolidBrush(Theme.SoftGray))
                {
                    g.FillPath(b, gp);
                }
                string lockText = _item.SourceKind == MenuSourceKind.Unknown ? "未识别" : "系统项";
                TextRenderer.DrawText(g, lockText, Theme.UiFontSmall, _deleteRect, Theme.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            else
            {
                Color back = _hoverDelete ? Theme.Danger : Theme.DangerLight;
                Color fore = _hoverDelete ? Color.White : Theme.Danger;
                using (GraphicsPath gp = RoundRect(_deleteRect, 6))
                using (SolidBrush b = new SolidBrush(back))
                {
                    g.FillPath(b, gp);
                }
                string label = _item.GroupCount > 1 ? "删除组 ×" : "删除 ×";
                TextRenderer.DrawText(g, label, Theme.UiFontSmall, _deleteRect, fore,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        private static void DrawCategoryGlyph(Graphics g, Rectangle r, Color color, MenuItemInfo item)
        {
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            using (Pen pen = new Pen(color, 1.7f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                if (item.SourceKind == MenuSourceKind.System)
                {
                    g.DrawEllipse(pen, cx - 3.3f, cy - 3.3f, 6.6f, 6.6f);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4.0;
                        float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a);
                        g.DrawLine(pen, cx + cos * 5.5f, cy + sin * 5.5f, cx + cos * 7.4f, cy + sin * 7.4f);
                    }
                }
                else if (item.SourceKind == MenuSourceKind.ShellExtension)
                {
                    float sz = 5.2f;
                    using (SolidBrush b = new SolidBrush(color))
                    {
                        g.FillRectangle(b, cx - 7f, cy - 7f, sz, sz);
                        g.FillRectangle(b, cx + 1.6f, cy - 7f, sz, sz);
                        g.FillRectangle(b, cx - 7f, cy + 1.6f, sz, sz);
                        g.FillRectangle(b, cx + 1.6f, cy + 1.6f, sz, sz);
                    }
                }
                else if (item.SourceKind == MenuSourceKind.StaticVerb)
                {
                    g.DrawRectangle(pen, cx - 7.2f, cy - 6.4f, 14.4f, 12.8f);
                    g.DrawLine(pen, cx - 7f, cy - 2.5f, cx + 7f, cy - 2.5f);
                    g.DrawLine(pen, cx - 4f, cy + 1f, cx + 4f, cy + 1f);
                    g.DrawLine(pen, cx - 4f, cy + 3.8f, cx + 1.5f, cy + 3.8f);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(color))
                        g.FillEllipse(b, cx - 6.6f, cy - 6.6f, 13.2f, 13.2f);
                    using (Font f = new Font("Microsoft YaHei UI", 8f, FontStyle.Bold))
                        TextRenderer.DrawText(g, "?", f, new Rectangle(r.X, r.Y - 1, r.Width, r.Height), Color.White,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hoverDel = _item != null && !_item.IsLocked && _deleteRect.Contains(e.Location);
            bool hoverChk = _item != null && !_item.IsLocked && _checkRect.Contains(e.Location);
            bool changed = false;
            if (hoverDel != _hoverDelete || hoverChk != _hoverCheck || !_hoverRow)
            {
                _hoverDelete = hoverDel;
                _hoverCheck = hoverChk;
                _hoverRow = true;
                changed = true;
            }
            Cursor = (hoverDel || hoverChk) ? Cursors.Hand : Cursors.Default;
            if (changed) Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            bool need = _hoverDelete || _hoverCheck || _hoverRow;
            _hoverDelete = false;
            _hoverCheck = false;
            _hoverRow = false;
            Cursor = Cursors.Default;
            if (need) Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left || _item == null) return;
            if (!_item.IsLocked && _deleteRect.Contains(e.Location))
            {
                EventHandler dh = DeleteClicked;
                if (dh != null) dh(this, EventArgs.Empty);
                return;
            }
            if (!_item.IsLocked && _checkRect.Contains(e.Location))
            {
                _checked = !_checked;
                Invalidate();
                EventHandler ch = CheckedChanged;
                if (ch != null) ch(this, EventArgs.Empty);
                return;
            }
            EventHandler sh = Selected;
            if (sh != null) sh(this, EventArgs.Empty);
        }

        private static GraphicsPath RoundRect(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
