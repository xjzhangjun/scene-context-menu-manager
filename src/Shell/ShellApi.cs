using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace ContextMenuEditor
{
    public static class ShellGuids
    {
        public static readonly Guid IID_IShellFolder = new Guid("000214E6-0000-0000-C000-000000000046");
        public static readonly Guid IID_IContextMenu = new Guid("000214E4-0000-0000-C000-000000000046");
        public static readonly Guid IID_IDataObject = new Guid("0000010E-0000-0000-C000-000000000046");
    }

    [ComImport]
    [Guid("000214E6-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellFolder
    {
        [PreserveSig]
        int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName,
            ref uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);

        [PreserveSig]
        int EnumObjects(IntPtr hwnd, uint grfFlags, out IntPtr ppenumIDList);

        [PreserveSig]
        int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);

        [PreserveSig]
        int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);

        [PreserveSig]
        int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);

        [PreserveSig]
        int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);

        [PreserveSig]
        int GetAttributesOf(uint cidl, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] apidl, ref uint rgfInOut);

        [PreserveSig]
        int GetUIObjectOf(IntPtr hwndOwner, uint cidl, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] apidl, ref Guid riid,
            IntPtr rgfReserved, out IntPtr ppv);

        [PreserveSig]
        int GetDisplayNameOf(IntPtr pidl, uint uFlags, IntPtr pName);

        [PreserveSig]
        int SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszName,
            uint uFlags, out IntPtr ppidlOut);
    }

    [ComImport]
    [Guid("000214E4-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IContextMenu
    {
        [PreserveSig]
        int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);

        [PreserveSig]
        int InvokeCommand(IntPtr pici);

        [PreserveSig]
        int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
    }

    [ComImport]
    [Guid("000214E8-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellExtInit
    {
        [PreserveSig]
        int Initialize(IntPtr pidlFolder, IntPtr pdtobj, IntPtr hkeyProgID);
    }

    public static class NativeMethods
    {
        public const uint MF_BYPOSITION = 0x00000400;
        public const uint MF_SEPARATOR = 0x00000800;
        public const uint MF_DISABLED = 0x00000002;
        public const uint MF_GRAYED = 0x00000001;
        public const uint CMF_NORMAL = 0x00000000;
        public const uint CMF_EXPLORE = 0x00000004;
        public const int SHCNE_ASSOCCHANGED = 0x08000000;
        public const uint SHCNF_IDLIST = 0x0000;

        [DllImport("ole32.dll")]
        public static extern int OleInitialize(IntPtr pvReserved);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl,
            uint sfgaoIn, out uint psfgaoOut);

        [DllImport("shell32.dll")]
        public static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IntPtr ppv, out IntPtr ppidlLast);

        [DllImport("shell32.dll")]
        public static extern int SHGetFolderLocation(IntPtr hwndOwner, int nFolder, IntPtr hToken, uint dwReserved, out IntPtr ppidl);

        [DllImport("shell32.dll")]
        public static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        [DllImport("user32.dll")]
        public static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll")]
        public static extern bool DestroyMenu(IntPtr hMenu);

        [DllImport("user32.dll")]
        public static extern int GetMenuItemCount(IntPtr hMenu);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetMenuStringW(IntPtr hMenu, uint uIDItem, StringBuilder lpString, int cchMax, uint uFlag);

        [DllImport("user32.dll")]
        public static extern IntPtr GetSubMenu(IntPtr hMenu, int nPos);

        [DllImport("user32.dll")]
        public static extern uint GetMenuItemID(IntPtr hMenu, int nPos);

        [DllImport("user32.dll")]
        public static extern uint GetMenuState(IntPtr hMenu, uint uId, uint uFlags);

        public static T FromUnknown<T>(IntPtr ptr) where T : class
        {
            if (ptr == IntPtr.Zero) return null;
            object obj = Marshal.GetObjectForIUnknown(ptr);
            Marshal.Release(ptr);
            return obj as T;
        }

        public static void SafeReleaseComObject(object obj)
        {
            if (obj == null) return;
            try
            {
                if (Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
            }
            catch
            {
            }
        }
    }

    public class RawMenuEntry
    {
        public int Position { get; set; }
        public string Text { get; set; }
        public string NormalizedText { get; set; }
        public bool IsSeparator { get; set; }
        public bool IsGrayed { get; set; }
        public bool HasSubMenu { get; set; }
        public uint CommandId { get; set; }
    }

    public static class MenuEnumerator
    {
        public static List<RawMenuEntry> ReadMenu(IntPtr hMenu)
        {
            List<RawMenuEntry> list = new List<RawMenuEntry>();
            if (hMenu == IntPtr.Zero) return list;
            int count = NativeMethods.GetMenuItemCount(hMenu);
            for (int i = 0; i < count; i++)
            {
                StringBuilder sb = new StringBuilder(512);
                int len = NativeMethods.GetMenuStringW(hMenu, (uint)i, sb, sb.Capacity, NativeMethods.MF_BYPOSITION);
                string text = len > 0 ? sb.ToString() : "";
                uint state = NativeMethods.GetMenuState(hMenu, (uint)i, NativeMethods.MF_BYPOSITION);
                bool sep = (state & NativeMethods.MF_SEPARATOR) != 0;
                IntPtr sub = NativeMethods.GetSubMenu(hMenu, i);
                uint cmd = NativeMethods.GetMenuItemID(hMenu, i);

                RawMenuEntry e = new RawMenuEntry();
                e.Position = i;
                e.Text = CleanDisplayText(text);
                e.NormalizedText = NormalizeText(text);
                e.IsSeparator = sep || (text.Length == 0 && sub == IntPtr.Zero);
                e.IsGrayed = (state & (NativeMethods.MF_GRAYED | NativeMethods.MF_DISABLED)) != 0;
                e.HasSubMenu = sub != IntPtr.Zero;
                e.CommandId = cmd;
                list.Add(e);
            }
            return list;
        }

        public static List<RawMenuEntry> ReadSubMenuByText(IntPtr hMenu, string topText)
        {
            List<RawMenuEntry> empty = new List<RawMenuEntry>();
            if (hMenu == IntPtr.Zero) return empty;
            string want = NormalizeText(topText);
            int count = NativeMethods.GetMenuItemCount(hMenu);
            for (int i = 0; i < count; i++)
            {
                StringBuilder sb = new StringBuilder(512);
                int len = NativeMethods.GetMenuStringW(hMenu, (uint)i, sb, sb.Capacity, NativeMethods.MF_BYPOSITION);
                string text = len > 0 ? sb.ToString() : "";
                if (NormalizeText(text) != want) continue;
                IntPtr sub = NativeMethods.GetSubMenu(hMenu, i);
                if (sub != IntPtr.Zero) return ReadMenu(sub);
            }
            return empty;
        }

        public static string CleanDisplayText(string text)
        {
            if (text == null) return "";
            string t = text.Replace("&&", "\u0001");
            t = t.Replace("&", "");
            t = t.Replace("\u0001", "&");
            t = t.Trim();
            while (t.EndsWith("...", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 3).TrimEnd();
            while (t.EndsWith("…", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 1).TrimEnd();
            return t;
        }

        public static string NormalizeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string t = CleanDisplayText(text);
            t = t.Replace(" ", "").Replace("\t", "").Replace("\u3000", "");
            // 去掉中文/英文助记键括号，如“打开(O)”“属性(P)”
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < t.Length; i++)
            {
                char c = t[i];
                if (c == '(' || c == '（')
                {
                    int close = t.IndexOfAny(new char[] { ')', '）' }, i + 1);
                    if (close > i && close - i <= 4)
                    {
                        i = close;
                        continue;
                    }
                }
                sb.Append(c);
            }
            return sb.ToString().ToLowerInvariant();
        }
    }
}
