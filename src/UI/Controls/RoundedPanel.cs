using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ContextMenuEditor
{
    public class RoundedPanel : Panel
    {
        private int _cornerRadius = 12;

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = Math.Max(0, value); UpdateShape(); Invalidate(); }
        }

        public Color BorderColor { get; set; }
        public Color FillColor { get; set; }

        public RoundedPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BorderColor = Theme.Border;
            FillColor = Theme.CardBg;
            BackColor = Theme.CardBg;
            UpdateShape();
        }

        protected override void OnBackColorChanged(EventArgs e)
        {
            base.OnBackColorChanged(e);
            FillColor = BackColor;
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateShape();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateShape();
            Invalidate();
        }

        private void UpdateShape()
        {
            if (Width <= 0 || Height <= 0) return;
            try
            {
                using (GraphicsPath path = BuildPath(new Rectangle(0, 0, Width, Height), _cornerRadius))
                {
                    Region old = Region;
                    Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch
            {
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width, Height);
            using (GraphicsPath path = BuildPath(rect, _cornerRadius))
            using (SolidBrush fill = new SolidBrush(FillColor))
            {
                g.FillPath(fill, path);
            }
            if (BorderColor != Color.Transparent)
            {
                Rectangle inner = new Rectangle(0, 0, Width - 1, Height - 1);
                using (GraphicsPath borderPath = BuildPath(inner, Math.Max(0, _cornerRadius - 1)))
                using (Pen pen = new Pen(BorderColor, 1))
                {
                    g.DrawPath(pen, borderPath);
                }
            }
        }

        public static GraphicsPath BuildPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (rect.Width <= 0 || rect.Height <= 0) return path;
            int d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
            if (d <= 0)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
