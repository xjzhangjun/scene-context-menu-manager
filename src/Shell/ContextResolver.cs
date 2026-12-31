using System;
using System.IO;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public static class ContextResolver
    {
        public static ContextInfo FromFile(string path)
        {
            ContextInfo c = new ContextInfo();
            if (string.IsNullOrEmpty(path))
            {
                c.IsValid = false;
                c.ErrorMessage = "未提供文件路径";
                return c;
            }
            path = path.Trim().Trim('"');
            if (File.Exists(path))
            {
                c.Type = ContextType.File;
                c.Path = Path.GetFullPath(path);
                c.Extension = Path.GetExtension(path).ToLowerInvariant();
                c.ProgId = GetProgId(c.Extension);
                c.PerceivedType = GetPerceivedType(c.Extension, c.ProgId);
                return c;
            }
            return FromFolder(path);
        }

        public static ContextInfo FromFolder(string path)
        {
            ContextInfo c = new ContextInfo();
            if (string.IsNullOrEmpty(path))
            {
                c.IsValid = false;
                c.ErrorMessage = "未提供文件夹路径";
                return c;
            }
            path = path.Trim().Trim('"');
            if (Directory.Exists(path))
            {
                c.Type = ContextType.Folder;
                c.Path = Path.GetFullPath(path);
                c.Extension = "";
                c.ProgId = "Directory";
                return c;
            }
            c.IsValid = false;
            c.ErrorMessage = "目标不存在：" + path;
            return c;
        }

        public static ContextInfo FromFolderBackground(string folder)
        {
            ContextInfo c = new ContextInfo();
            if (string.IsNullOrEmpty(folder))
            {
                c.IsValid = false;
                c.ErrorMessage = "未提供文件夹路径";
                return c;
            }
            folder = folder.Trim().Trim('"');
            if (Directory.Exists(folder))
            {
                c.Type = ContextType.FolderBackground;
                c.Path = Path.GetFullPath(folder);
                c.ProgId = "Directory\\Background";
                return c;
            }
            c.IsValid = false;
            c.ErrorMessage = "目标文件夹不存在：" + folder;
            return c;
        }

        public static ContextInfo FromDesktop(string desktopPath)
        {
            string desktop = desktopPath;
            if (string.IsNullOrEmpty(desktop))
            {
                desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            }
            desktop = desktop.Trim().Trim('"');
            if (!Directory.Exists(desktop))
            {
                desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            }
            ContextInfo c = new ContextInfo();
            c.Type = ContextType.DesktopBackground;
            c.Path = Path.GetFullPath(desktop);
            c.ProgId = "DesktopBackground";
            return c;
        }

        public static ContextInfo FromDrive(string drive)
        {
            ContextInfo c = new ContextInfo();
            if (string.IsNullOrEmpty(drive))
            {
                c.IsValid = false;
                c.ErrorMessage = "未提供磁盘路径";
                return c;
            }
            string d = drive.Trim().Trim('"');
            if (d.Length == 2 && d[1] == ':') d = d + "\\";
            if (Directory.Exists(d))
            {
                c.Type = ContextType.DriveRoot;
                c.Path = Path.GetFullPath(d);
                c.ProgId = "Drive";
                return c;
            }
            c.IsValid = false;
            c.ErrorMessage = "磁盘不存在：" + drive;
            return c;
        }

        public static ContextInfo FromThisPc()
        {
            ContextInfo c = new ContextInfo();
            c.Type = ContextType.ThisPC;
            c.Path = AppConstants.ThisPcPath;
            c.Extension = "";
            c.ProgId = AppConstants.ThisPcClassKey;
            c.PerceivedType = "";
            return c;
        }

        public static ContextInfo FromRecycleBin()
        {
            ContextInfo c = new ContextInfo();
            c.Type = ContextType.RecycleBin;
            c.Path = AppConstants.RecycleBinPath;
            c.Extension = "";
            c.ProgId = AppConstants.RecycleBinClassKey;
            c.PerceivedType = "";
            return c;
        }

        public static ContextInfo ResolveArguments(string[] args)
        {
            ContextInfo empty = new ContextInfo();
            empty.IsValid = false;
            empty.ErrorMessage = "未指定现场编辑参数";
            if (args == null || args.Length == 0) return empty;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (a.Equals("--thispc", StringComparison.OrdinalIgnoreCase))
                    return FromThisPc();
                if (a.Equals("--recyclebin", StringComparison.OrdinalIgnoreCase))
                    return FromRecycleBin();
                if (a.Equals("--edit", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    return FromFile(args[i + 1]);
                if (a.Equals("--background", StringComparison.OrdinalIgnoreCase))
                {
                    string p = i + 1 < args.Length ? args[i + 1] : "";
                    return FromFolderBackground(p);
                }
                if (a.Equals("--desktop", StringComparison.OrdinalIgnoreCase))
                {
                    string p = i + 1 < args.Length ? args[i + 1] : "";
                    return FromDesktop(p);
                }
                if (a.Equals("--drive", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    return FromDrive(args[i + 1]);
            }
            return empty;
        }

        public static string GetProgId(string extension)
        {
            if (string.IsNullOrEmpty(extension)) return "";
            try
            {
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(extension))
                {
                    if (k == null) return "";
                    object v = k.GetValue("");
                    string s = v as string;
                    return s ?? "";
                }
            }
            catch
            {
                return "";
            }
        }

        public static string GetPerceivedType(string extension, string progId)
        {
            string raw = ReadPerceivedType(extension);
            if (string.IsNullOrEmpty(raw) && !string.IsNullOrEmpty(progId))
                raw = ReadPerceivedType(progId);
            if (string.IsNullOrEmpty(raw)) return "";
            raw = raw.Trim().ToLowerInvariant();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')) sb.Append(ch);
            }
            return sb.ToString();
        }

        private static string ReadPerceivedType(string keyName)
        {
            if (string.IsNullOrEmpty(keyName)) return "";
            try
            {
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(keyName))
                {
                    if (k == null) return "";
                    object v = k.GetValue("PerceivedType");
                    return v as string ?? "";
                }
            }
            catch
            {
                return "";
            }
        }
    }
}
