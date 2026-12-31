using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace ContextMenuEditor
{
    public static class Theme
    {
        // 森林绿 + 薄荷白：主色用于按钮/强调，深绿用于侧栏与现场编辑头部
        public static readonly Color SidebarBg = Color.FromArgb(9, 56, 44);
        public static readonly Color SidebarHover = Color.FromArgb(17, 82, 64);
        public static readonly Color SidebarActive = Color.FromArgb(24, 118, 89);
        public static readonly Color SidebarText = Color.FromArgb(214, 238, 227);
        public static readonly Color SidebarMuted = Color.FromArgb(148, 190, 173);
        public static readonly Color PageBg = Color.FromArgb(242, 249, 245);
        public static readonly Color CardBg = Color.White;
        public static readonly Color Border = Color.FromArgb(209, 232, 220);
        public static readonly Color TextPrimary = Color.FromArgb(20, 56, 44);
        public static readonly Color TextSecondary = Color.FromArgb(84, 114, 101);
        public static readonly Color TextMuted = Color.FromArgb(140, 165, 153);
        public static readonly Color Accent = Color.FromArgb(15, 143, 102);
        public static readonly Color AccentHover = Color.FromArgb(12, 122, 87);
        public static readonly Color AccentDark = Color.FromArgb(9, 94, 69);
        public static readonly Color AccentLight = Color.FromArgb(228, 246, 237);
        public static readonly Color AccentText = Color.FromArgb(11, 108, 77);
        public static readonly Color Success = Color.FromArgb(18, 150, 96);
        public static readonly Color SuccessLight = Color.FromArgb(223, 246, 233);
        public static readonly Color Warn = Color.FromArgb(190, 122, 22);
        public static readonly Color WarnLight = Color.FromArgb(255, 243, 219);
        public static readonly Color Danger = Color.FromArgb(205, 68, 68);
        public static readonly Color DangerLight = Color.FromArgb(253, 235, 235);
        public static readonly Color SoftGray = Color.FromArgb(241, 246, 243);

        public static readonly Font UiFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
        public static readonly Font UiFontSmall = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
        public static readonly Font UiFontBold = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
        public static readonly Font TitleFont = new Font("Microsoft YaHei UI", 16f, FontStyle.Bold);
        public static readonly Font CardTitleFont = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold);
        public static readonly Font BrandFont = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);

        private static MemoryStream _iconStream;
        private static Icon _appIcon;
        private static Bitmap _appIconBitmap;
        private static bool _iconLoaded;

        public static Icon AppIcon
        {
            get
            {
                EnsureIcon();
                return _appIcon;
            }
        }

        public static Bitmap AppIconBitmap
        {
            get
            {
                EnsureIcon();
                return _appIconBitmap;
            }
        }

        private static void EnsureIcon()
        {
            if (_iconLoaded) return;
            _iconLoaded = true;
            Assembly asm = Assembly.GetExecutingAssembly();
            try
            {
                using (Stream s = asm.GetManifestResourceStream("cme_app.ico"))
                {
                    if (s != null)
                    {
                        byte[] bytes = new byte[s.Length];
                        s.Read(bytes, 0, bytes.Length);
                        _iconStream = new MemoryStream(bytes);
                        _appIcon = new Icon(_iconStream);
                    }
                }
            }
            catch
            {
            }
            if (_appIcon == null)
            {
                try { _appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            }
            if (_appIcon == null) _appIcon = SystemIcons.Application;

            try
            {
                using (Stream s = asm.GetManifestResourceStream("cme_app_icon.png"))
                {
                    if (s != null)
                    {
                        using (Image tmp = Image.FromStream(s))
                        {
                            _appIconBitmap = new Bitmap(tmp);
                        }
                    }
                }
            }
            catch
            {
            }
            if (_appIconBitmap == null)
            {
                try { _appIconBitmap = _appIcon.ToBitmap(); } catch { }
            }
        }
    }
}
