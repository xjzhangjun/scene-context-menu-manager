using System;
using System.Drawing;
using System.Windows.Forms;

namespace ContextMenuEditor
{
    public static class UiHelpers
    {
        public static Button MakeButton(string text, int width, int height, Color backColor, Color foreColor, EventHandler onClick, string tip = null)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = width;
            b.Height = height;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = backColor;
            b.ForeColor = foreColor;
            b.Font = Theme.UiFontBold;
            b.Cursor = Cursors.Hand;
            b.TabStop = true;
            b.UseVisualStyleBackColor = false;
            b.Click += onClick;
            Color normal = backColor;
            Color hover = Mix(backColor, Color.Black, 0.12f);
            b.MouseEnter += delegate { if (b.Enabled) b.BackColor = hover; };
            b.MouseLeave += delegate { if (b.Enabled) b.BackColor = normal; };
            b.EnabledChanged += delegate { b.BackColor = b.Enabled ? normal : Color.FromArgb(190, 210, 201); };
            UiTips.Attach(b, tip);
            return b;
        }

        public static Button MakeSecondaryButton(string text, int width, int height, EventHandler onClick, string tip = null)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = width;
            b.Height = height;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = Theme.Border;
            b.FlatAppearance.MouseOverBackColor = Theme.AccentLight;
            b.FlatAppearance.MouseDownBackColor = Theme.AccentLight;
            b.BackColor = Color.White;
            b.ForeColor = Theme.TextPrimary;
            b.Font = Theme.UiFont;
            b.Cursor = Cursors.Hand;
            b.UseVisualStyleBackColor = false;
            b.Click += onClick;
            b.MouseEnter += delegate { if (b.Enabled) b.BackColor = Theme.AccentLight; };
            b.MouseLeave += delegate { if (b.Enabled) b.BackColor = Color.White; };
            UiTips.Attach(b, tip);
            return b;
        }

        public static Label MakeLabel(string text, float size, FontStyle style, Color color)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = new Font("Microsoft YaHei UI", size, style);
            l.ForeColor = color;
            l.BackColor = Color.Transparent;
            return l;
        }

        public static Label MakeBadge(string text, Color backColor, Color foreColor)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.BackColor = backColor;
            l.ForeColor = foreColor;
            l.Font = Theme.UiFontSmall;
            l.Padding = new Padding(8, 3, 8, 3);
            return l;
        }

        public static Panel MakeCard()
        {
            RoundedPanel p = new RoundedPanel();
            p.BackColor = Color.White;
            return p;
        }

        public static TextBox MakeTextBox(int width)
        {
            TextBox t = new TextBox();
            t.Width = width;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.Font = Theme.UiFont;
            t.BackColor = Color.White;
            t.ForeColor = Theme.TextPrimary;
            return t;
        }

        public static void StyleListView(ListView lv)
        {
            lv.View = View.Details;
            lv.FullRowSelect = true;
            lv.HideSelection = false;
            lv.GridLines = false;
            lv.BorderStyle = BorderStyle.FixedSingle;
            lv.BackColor = Color.White;
            lv.ForeColor = Theme.TextPrimary;
            lv.Font = Theme.UiFont;
            lv.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lv.MultiSelect = false;
            lv.OwnerDraw = true;
            lv.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 247, 240))) e.Graphics.FillRectangle(b, e.Bounds);
                using (Pen p = new Pen(Theme.Border, 1))
                {
                    e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                    e.Graphics.DrawLine(p, e.Bounds.Right - 1, e.Bounds.Top + 7, e.Bounds.Right - 1, e.Bounds.Bottom - 8);
                }
                Rectangle tr = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top, e.Bounds.Width - 14, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.UiFontBold, tr, Theme.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            lv.DrawItem += delegate(object sender, DrawListViewItemEventArgs e)
            {
                e.DrawDefault = false;
            };
            lv.DrawSubItem += delegate(object sender, DrawListViewSubItemEventArgs e)
            {
                bool selected = e.Item.Selected;
                Color back = selected ? Theme.AccentLight : (e.ItemIndex % 2 == 0 ? Color.White : Color.FromArgb(250, 253, 251));
                using (SolidBrush b = new SolidBrush(back)) e.Graphics.FillRectangle(b, e.Bounds);
                using (Pen p = new Pen(Color.FromArgb(236, 244, 239), 1))
                    e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                Rectangle tr = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 16), e.Bounds.Height);
                Color fore = selected ? Theme.AccentText : Theme.TextPrimary;
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, selected ? Theme.UiFontBold : Theme.UiFont, tr, fore,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
        }

        public static Color Mix(Color a, Color b, float ratio)
        {
            int r = (int)(a.R + (b.R - a.R) * ratio);
            int g = (int)(a.G + (b.G - a.G) * ratio);
            int bl = (int)(a.B + (b.B - a.B) * ratio);
            return Color.FromArgb(Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, g)), Math.Max(0, Math.Min(255, bl)));
        }
    }
}
