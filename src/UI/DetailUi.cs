using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    /// <summary>
    /// 列表页统一的位置定位工具：文件在资源管理器中选中，注册表在 regedit 中定位到键。
    /// </summary>
    public static class DetailUi
    {
        public static string NormalizeRegPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string p = path.Trim();
            if (p.StartsWith("HKCU:\\", StringComparison.OrdinalIgnoreCase)) p = "HKEY_CURRENT_USER\\" + p.Substring(5);
            else if (p.StartsWith("HKLM:\\", StringComparison.OrdinalIgnoreCase)) p = "HKEY_LOCAL_MACHINE\\" + p.Substring(5);
            else if (p.StartsWith("HKEY_CURRENT_USER", StringComparison.OrdinalIgnoreCase)) { }
            else if (p.StartsWith("HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase)) { }
            else if (p.StartsWith("HKCR\\", StringComparison.OrdinalIgnoreCase)) p = "HKEY_CLASSES_ROOT\\" + p.Substring(5);
            return p;
        }

        public static string ToRegeditLastKey(string normalizedPath)
        {
            if (string.IsNullOrEmpty(normalizedPath)) return "";
            string p = normalizedPath;
            if (p.StartsWith("HKEY_CURRENT_USER", StringComparison.OrdinalIgnoreCase))
                return "计算机\\HKEY_CURRENT_USER" + p.Substring("HKEY_CURRENT_USER".Length);
            if (p.StartsWith("HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase))
                return "计算机\\HKEY_LOCAL_MACHINE" + p.Substring("HKEY_LOCAL_MACHINE".Length);
            if (p.StartsWith("HKEY_CLASSES_ROOT", StringComparison.OrdinalIgnoreCase))
                return "计算机\\HKEY_CLASSES_ROOT" + p.Substring("HKEY_CLASSES_ROOT".Length);
            if (p.StartsWith("HKEY_USERS", StringComparison.OrdinalIgnoreCase))
                return "计算机\\HKEY_USERS" + p.Substring("HKEY_USERS".Length);
            return "计算机\\" + p;
        }

        /// <summary>在资源管理器中打开并选中文件（文件不存在时尝试打开父目录）。</summary>
        public static bool OpenFileLocation(IWin32Window owner, string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                MessageBox.Show(owner, "该条目没有可打开的文件路径。", AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            try
            {
                if (File.Exists(path))
                {
                    ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"");
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    return true;
                }
                if (Directory.Exists(path))
                {
                    ProcessStartInfo psi2 = new ProcessStartInfo("explorer.exe", "\"" + path + "\"");
                    psi2.UseShellExecute = true;
                    Process.Start(psi2);
                    return true;
                }
                string dir = "";
                try { dir = Path.GetDirectoryName(path); } catch { }
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    MessageBox.Show(owner, "目标文件不存在，已为你打开所在目录：\r\n" + path, AppConstants.ProductName,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    ProcessStartInfo psi3 = new ProcessStartInfo("explorer.exe", "\"" + dir + "\"");
                    psi3.UseShellExecute = true;
                    Process.Start(psi3);
                    return true;
                }
                MessageBox.Show(owner, "路径不存在：\r\n" + path, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, "打开文件位置失败：" + ex.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        /// <summary>在注册表编辑器中定位到指定键。</summary>
        public static bool OpenRegistryLocation(IWin32Window owner, string regPath)
        {
            string p = NormalizeRegPath(regPath);
            if (p.Length == 0)
            {
                MessageBox.Show(owner, "该条目没有注册表路径。", AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            try
            {
                string lastKey = ToRegeditLastKey(p);
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit"))
                {
                    if (k != null)
                    {
                        k.SetValue("LastKey", lastKey, RegistryValueKind.String);
                    }
                }
                Process.Start("regedit.exe");
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, "打开注册表位置失败：" + ex.Message + "\r\n\r\n注册表路径：\r\n" + p,
                    AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        public static bool CopyText(IWin32Window owner, string text, string okMessage)
        {
            try
            {
                if (string.IsNullOrEmpty(text)) return false;
                Clipboard.SetText(text);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, "复制失败：" + ex.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        public static string ExistsMark(string path)
        {
            if (string.IsNullOrEmpty(path)) return "（未填写）";
            if (File.Exists(path) || Directory.Exists(path)) return "[存在]";
            return "[不存在]";
        }

        public static ContextMenuStrip BuildStandardMenu(IWin32Window owner, Action openPrimary, Action updateDetail, Func<string> getCopyText, Action<string> setStatus)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("查看/刷新详情", null, delegate { if (updateDetail != null) updateDetail(); });
            menu.Items.Add("打开 / 定位位置", null, delegate { if (openPrimary != null) openPrimary(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("复制完整详情", null, delegate
            {
                string t = getCopyText == null ? "" : getCopyText();
                if (DetailUi.CopyText(owner, t, "已复制"))
                {
                    if (setStatus != null) setStatus("已复制完整详情到剪贴板");
                }
            });
            return menu;
        }
    }
}
