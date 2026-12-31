using System;
using System.Runtime.InteropServices;
using System.Text;

namespace ContextMenuEditor
{
    public static class ShellText
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int SHLoadIndirectString(string pszSource, StringBuilder pszOutBuf, int cchOutBuf, IntPtr ppvReserved);

        public static string Resolve(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            try
            {
                if (s.StartsWith("@", StringComparison.Ordinal) && s.IndexOf(',') > 1)
                {
                    StringBuilder sb = new StringBuilder(512);
                    int hr = SHLoadIndirectString(s, sb, sb.Capacity, IntPtr.Zero);
                    if (hr == 0 && sb.Length > 0) return sb.ToString();
                    if (s.StartsWith("@", StringComparison.Ordinal)) s = s.Substring(1);
                }
            }
            catch { }
            return s;
        }
    }
}
