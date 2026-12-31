using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public static class StaticVerbFootprint
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int SHLoadIndirectString(string pszSource, StringBuilder pszOutBuf, int cchOutBuf, IntPtr ppvReserved);

        private static readonly string[] FixedClasses = new string[]
        {
            "*", "AllFilesystemObjects", "Directory", "Directory\\Background",
            "DesktopBackground", "Drive", "Folder", "Unknown", AppConstants.ThisPcClassKey,
            AppConstants.RecycleBinClassKey
        };

        private static readonly string[] FixedClassesWithShell = new string[]
        {
            "lnkfile", "piffile", "exefile", "txtfile"
        };

        public static string GetVerbNameFromPath(string registryPath)
        {
            string p = RegistryClient.NormalizePath(registryPath);
            string marker = "\\shell\\";
            int idx = p.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return "";
            string rest = p.Substring(idx + marker.Length).Trim('\\');
            int slash = rest.IndexOf('\\');
            if (slash > 0) rest = rest.Substring(0, slash);
            return rest;
        }

        public static string GetClassKeyFromPath(string registryPath)
        {
            string p = RegistryClient.NormalizePath(registryPath);
            string prefix = "HKEY_CURRENT_USER\\Software\\Classes\\";
            if (p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string rest = p.Substring(prefix.Length);
                int idx = rest.LastIndexOf("\\shell\\", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0) return rest.Substring(0, idx);
            }
            string hklm = "HKEY_LOCAL_MACHINE\\SOFTWARE\\Classes\\";
            if (p.StartsWith(hklm, StringComparison.OrdinalIgnoreCase))
            {
                string rest = p.Substring(hklm.Length);
                int idx = rest.LastIndexOf("\\shell\\", StringComparison.OrdinalIgnoreCase);
                if (idx >= 0) return rest.Substring(0, idx);
            }
            return "";
        }

        public static string ScopeLabel(string classKey)
        {
            if (string.IsNullOrEmpty(classKey)) return "其他右键场景";
            string c = classKey.Trim('\\');
            if (c.Equals("*", StringComparison.OrdinalIgnoreCase)) return "所有文件";
            if (c.Equals("AllFilesystemObjects", StringComparison.OrdinalIgnoreCase)) return "所有文件与文件夹对象";
            if (c.Equals("Directory", StringComparison.OrdinalIgnoreCase)) return "所有文件夹";
            if (c.Equals("Directory\\Background", StringComparison.OrdinalIgnoreCase)) return "文件夹空白处";
            if (c.Equals("DesktopBackground", StringComparison.OrdinalIgnoreCase)) return "桌面空白处";
            if (c.Equals("Drive", StringComparison.OrdinalIgnoreCase)) return "磁盘根目录";
            if (c.Equals("Folder", StringComparison.OrdinalIgnoreCase)) return "文件夹通用类";
            if (c.Equals(AppConstants.ThisPcClassKey, StringComparison.OrdinalIgnoreCase)) return "此电脑图标";
            if (c.Equals(AppConstants.RecycleBinClassKey, StringComparison.OrdinalIgnoreCase)) return "回收站";
            if (c.Equals("lnkfile", StringComparison.OrdinalIgnoreCase)) return "快捷方式（.lnk）";
            if (c.Equals("exefile", StringComparison.OrdinalIgnoreCase)) return "可执行程序（.exe）";
            if (c.StartsWith("SystemFileAssociations\\", StringComparison.OrdinalIgnoreCase))
            {
                string rest = c.Substring("SystemFileAssociations\\".Length);
                if (rest.Equals("audio", StringComparison.OrdinalIgnoreCase)) return "音频文件";
                if (rest.Equals("video", StringComparison.OrdinalIgnoreCase)) return "视频文件";
                if (rest.Equals("image", StringComparison.OrdinalIgnoreCase)) return "图片文件";
                if (rest.Equals("text", StringComparison.OrdinalIgnoreCase)) return "文本文件";
                if (rest.Equals("document", StringComparison.OrdinalIgnoreCase)) return "文档文件";
                if (rest.Equals("compressed", StringComparison.OrdinalIgnoreCase)) return "压缩文件";
                if (rest.StartsWith("Directory.", StringComparison.OrdinalIgnoreCase))
                    return "文件夹（" + rest.Substring("Directory.".Length) + "）";
                return rest + " 文件";
            }
            if (c.StartsWith(".", StringComparison.Ordinal)) return c + " 文件";
            return "ProgID " + c;
        }

        public static string ComputeCommandFingerprint(string command, string delegateExecute, string displayText)
        {
            if (!string.IsNullOrEmpty(delegateExecute))
                return "delegate:" + delegateExecute.Trim().ToLowerInvariant();
            string c = (command ?? "").Trim();
            if (c.Length == 0)
                return "text:" + MenuEnumerator.NormalizeText(displayText ?? "");
            string token;
            if (c.StartsWith("\"", StringComparison.Ordinal))
            {
                int end = c.IndexOf('"', 1);
                token = end > 1 ? c.Substring(1, end - 1) : c.Trim('"');
            }
            else
            {
                int space = c.IndexOfAny(new char[] { ' ', '\t' });
                token = space > 0 ? c.Substring(0, space) : c;
            }
            token = token.Trim().Trim('"');
            try { token = Environment.ExpandEnvironmentVariables(token); } catch { }
            token = token.Replace('/', '\\').TrimEnd('\\');
            string ext = "";
            try { ext = System.IO.Path.GetExtension(token) ?? ""; } catch { }
            if (token.Length > 0 && (ext.Length > 0 || token.IndexOf('\\') >= 0))
                return "cmd:" + token.ToLowerInvariant();
            string first = c;
            int sp = first.IndexOfAny(new char[] { ' ', '\t' });
            if (sp > 0) first = first.Substring(0, sp);
            return "raw:" + first.Trim('"').ToLowerInvariant();
        }

        public static List<BlockLocation> FindStaticLocations(MenuItemInfo item, DiagnosticsLogger logger)
        {
            if (item == null) return new List<BlockLocation>();
            string verb = item.VerbName;
            if (string.IsNullOrEmpty(verb)) verb = GetVerbNameFromPath(item.RegistryPath);
            string fp = item.CommandFingerprint;
            if (string.IsNullOrEmpty(fp)) fp = ComputeCommandFingerprint(item.Command, "", item.Text);
            return FindStaticLocations(verb, fp, item.Text, item.RegistryPath, logger);
        }

        public static List<BlockLocation> FindStaticLocations(string verbName, string commandFingerprint, string displayText, string fallbackPath, DiagnosticsLogger logger)
        {
            List<BlockLocation> result = new List<BlockLocation>();
            if (string.IsNullOrEmpty(verbName)) return result;
            string targetVerb = verbName.Trim();
            string targetFp = (commandFingerprint ?? "").Trim();
            string fallback = RegistryClient.NormalizePath(fallbackPath ?? "");
            Dictionary<string, BlockLocation> map = new Dictionary<string, BlockLocation>(StringComparer.OrdinalIgnoreCase);

            HashSet<string> candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < FixedClasses.Length; i++) candidates.Add(FixedClasses[i]);
            for (int i = 0; i < FixedClassesWithShell.Length; i++) candidates.Add(FixedClassesWithShell[i]);

            try
            {
                CollectCandidateClasses(Registry.CurrentUser, "Software\\Classes", candidates);
                CollectCandidateClasses(Registry.LocalMachine, "SOFTWARE\\Classes", candidates);
            }
            catch (Exception ex)
            {
                if (logger != null) logger.Warn("枚举静态菜单候选类失败：" + ex.Message);
            }

            List<string> sortedCandidates = new List<string>(candidates);
            sortedCandidates.Sort(delegate(string a, string b)
            {
                int ra = ClassPriority(a);
                int rb = ClassPriority(b);
                if (ra != rb) return ra.CompareTo(rb);
                return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
            });

            for (int i = 0; i < sortedCandidates.Count; i++)
            {
                string cls = sortedCandidates[i];
                try
                {
                    InspectHive(Registry.CurrentUser, "Software\\Classes\\" + cls + "\\shell", cls, true,
                        targetVerb, targetFp, displayText, fallback, map);
                    InspectHive(Registry.LocalMachine, "SOFTWARE\\Classes\\" + cls + "\\shell", cls, false,
                        targetVerb, targetFp, displayText, fallback, map);
                }
                catch
                {
                }
            }

            if (fallback.Length > 0)
            {
                string fbClass = GetClassKeyFromPath(fallback);
                BlockLocation exists;
                if (!map.TryGetValue(fallback, out exists))
                {
                    BlockLocation fb = new BlockLocation();
                    fb.RegistryPath = fallback;
                    fb.ClassKey = fbClass;
                    fb.Scope = ScopeLabel(fbClass);
                    fb.SourceHive = "HKCU";
                    fb.Applied = true;
                    map[fallback] = fb;
                }
            }

            result.AddRange(map.Values);
            result.Sort(delegate(BlockLocation a, BlockLocation b)
            {
                int ra = ClassPriority(a.ClassKey);
                int rb = ClassPriority(b.ClassKey);
                if (ra != rb) return ra.CompareTo(rb);
                return string.Compare(a.RegistryPath, b.RegistryPath, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        public static bool TryReadLegacyIdentity(string registryPath, out string verbName, out string commandFingerprint, out string displayText, out string command)
        {
            verbName = GetVerbNameFromPath(registryPath);
            commandFingerprint = "";
            displayText = "";
            command = "";
            if (verbName.Length == 0) return false;
            string cls = GetClassKeyFromPath(registryPath);
            if (cls.Length == 0) return false;

            ReadVerbMeta(Registry.CurrentUser, "Software\\Classes\\" + cls + "\\shell\\" + verbName, out displayText, out command, out commandFingerprint);
            if (string.IsNullOrEmpty(displayText) || string.IsNullOrEmpty(command))
            {
                string d2, c2, f2;
                ReadVerbMeta(Registry.LocalMachine, "SOFTWARE\\Classes\\" + cls + "\\shell\\" + verbName, out d2, out c2, out f2);
                if (string.IsNullOrEmpty(displayText)) displayText = d2;
                if (string.IsNullOrEmpty(command)) command = c2;
                if (string.IsNullOrEmpty(commandFingerprint)) commandFingerprint = f2;
            }
            return true;
        }

        private static void ReadVerbMeta(RegistryKey hive, string subPath, out string displayText, out string command, out string fingerprint)
        {
            displayText = "";
            command = "";
            fingerprint = "";
            try
            {
                using (RegistryKey vk = hive.OpenSubKey(subPath, false))
                {
                    if (vk == null) return;
                    object d = vk.GetValue("MUIVerb", null);
                    if (d == null) d = vk.GetValue("", null);
                    displayText = Convert.ToString(d ?? "").Trim();
                    if (displayText.StartsWith("@", StringComparison.Ordinal))
                        displayText = ResolveIndirectString(displayText);
                    string del = Convert.ToString(vk.GetValue("DelegateExecute", null) ?? "");
                    using (RegistryKey ck = vk.OpenSubKey("command", false))
                    {
                        if (ck != null)
                        {
                            command = Convert.ToString(ck.GetValue("", null) ?? "");
                            if (del.Length == 0) del = Convert.ToString(ck.GetValue("DelegateExecute", null) ?? "");
                        }
                    }
                    fingerprint = ComputeCommandFingerprint(command, del, displayText);
                }
            }
            catch
            {
            }
        }

        private static void CollectCandidateClasses(RegistryKey hive, string baseSub, HashSet<string> set)
        {
            try
            {
                using (RegistryKey baseKey = hive.OpenSubKey(baseSub, false))
                {
                    if (baseKey == null) return;
                    string[] names = baseKey.GetSubKeyNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        string name = names[i];
                        if (IsSystemContainer(name)) continue;
                        if (name.StartsWith(".", StringComparison.Ordinal))
                        {
                            set.Add(name);
                            continue;
                        }
                        if (name.Equals("SystemFileAssociations", StringComparison.OrdinalIgnoreCase)) continue;
                        if (HasShellSubKey(hive, baseSub + "\\" + name))
                            set.Add(name);
                    }
                }
                using (RegistryKey sfa = hive.OpenSubKey(baseSub + "\\SystemFileAssociations", false))
                {
                    if (sfa != null)
                    {
                        string[] exts = sfa.GetSubKeyNames();
                        for (int i = 0; i < exts.Length; i++)
                        {
                            string cls = "SystemFileAssociations\\" + exts[i];
                            if (HasShellSubKey(hive, baseSub + "\\" + cls)) set.Add(cls);
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static bool HasShellSubKey(RegistryKey hive, string classSubPath)
        {
            try
            {
                using (RegistryKey sh = hive.OpenSubKey(classSubPath + "\\shell", false))
                {
                    return sh != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool IsSystemContainer(string name)
        {
            string[] skip = new string[]
            {
                "CLSID", "Interface", "TypeLib", "AppID", "Extensions", "LocalSettings",
                "ActivatableClasses", "PackagedCom", "Media", "Component Categories",
                "WMID", "Wow6432Node", "Policies", "SystemFileAssociations", "VirtualStore",
                "HKEY_CURRENT_USER", "HKEY_LOCAL_MACHINE", "Installer", "MIME"
            };
            for (int i = 0; i < skip.Length; i++)
                if (name.Equals(skip[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static void InspectHive(RegistryKey hive, string shellSubPath, string classKey, bool isHkcu,
            string targetVerb, string targetFp, string targetDisplay, string fallbackPath, Dictionary<string, BlockLocation> map)
        {
            try
            {
                using (RegistryKey shell = hive.OpenSubKey(shellSubPath, false))
                {
                    if (shell == null) return;
                    using (RegistryKey vk = shell.OpenSubKey(targetVerb, false))
                    {
                        if (vk == null) return;
                        string writablePath = AppConstants.HkcuClasses + "\\" + classKey + "\\shell\\" + targetVerb;
                        if (vk.GetValue("LegacyDisable", null) != null
                            && !string.Equals(writablePath, fallbackPath, StringComparison.OrdinalIgnoreCase))
                            return;

                        string display = Convert.ToString(vk.GetValue("MUIVerb", null) ?? "");
                        if (display.Length == 0) display = Convert.ToString(vk.GetValue("", null) ?? "");
                        display = display.Trim();
                        if (display.StartsWith("@", StringComparison.Ordinal))
                        {
                            display = ResolveIndirectString(display);
                            if (display.Length == 0) return;
                        }
                        string norm = MenuEnumerator.NormalizeText(display);
                        if (norm.Length == 0) return;

                        string command = "";
                        string del = Convert.ToString(vk.GetValue("DelegateExecute", null) ?? "");
                        using (RegistryKey ck = vk.OpenSubKey("command", false))
                        {
                            if (ck != null)
                            {
                                command = Convert.ToString(ck.GetValue("", null) ?? "");
                                if (del.Length == 0) del = Convert.ToString(ck.GetValue("DelegateExecute", null) ?? "");
                            }
                        }
                        string fp = ComputeCommandFingerprint(command, del, display);
                        bool match;
                        if (!string.IsNullOrEmpty(targetFp))
                            match = string.Equals(fp, targetFp, StringComparison.OrdinalIgnoreCase);
                        else
                            match = norm == MenuEnumerator.NormalizeText(targetDisplay ?? "");
                        if (!match && !string.Equals(writablePath, fallbackPath, StringComparison.OrdinalIgnoreCase))
                            return;

                        BlockLocation loc;
                        if (map.TryGetValue(writablePath, out loc))
                        {
                            if (loc.SourceHive.IndexOf(isHkcu ? "HKLM" : "HKCU", StringComparison.OrdinalIgnoreCase) >= 0)
                                loc.SourceHive = "HKCU+HKLM";
                            return;
                        }
                        loc = new BlockLocation();
                        loc.RegistryPath = writablePath;
                        loc.ClassKey = classKey;
                        loc.Scope = ScopeLabel(classKey);
                        loc.SourceHive = isHkcu ? "HKCU" : "HKLM";
                        loc.Applied = true;
                        map[writablePath] = loc;
                    }
                }
            }
            catch
            {
            }
        }

        private static int ClassPriority(string classKey)
        {
            string c = (classKey ?? "").Trim('\\');
            if (c.Equals("*", StringComparison.OrdinalIgnoreCase)) return 0;
            if (c.Equals("AllFilesystemObjects", StringComparison.OrdinalIgnoreCase)) return 1;
            if (c.Equals("Directory", StringComparison.OrdinalIgnoreCase)) return 2;
            if (c.Equals("Directory\\Background", StringComparison.OrdinalIgnoreCase)) return 3;
            if (c.Equals("DesktopBackground", StringComparison.OrdinalIgnoreCase)) return 4;
            if (c.Equals("Drive", StringComparison.OrdinalIgnoreCase)) return 5;
            if (c.Equals("Folder", StringComparison.OrdinalIgnoreCase)) return 6;
            if (c.Equals("lnkfile", StringComparison.OrdinalIgnoreCase)) return 6;
            if (c.Equals("exefile", StringComparison.OrdinalIgnoreCase)) return 6;
            if (c.Equals(AppConstants.RecycleBinClassKey, StringComparison.OrdinalIgnoreCase)) return 6;
            if (c.StartsWith("SystemFileAssociations\\", StringComparison.OrdinalIgnoreCase)) return 7;
            if (c.StartsWith(".", StringComparison.Ordinal)) return 8;
            return 9;
        }

        public static string FormatScopeSummary(IList<BlockLocation> locations)
        {
            if (locations == null || locations.Count == 0) return "";
            List<string> scopes = new List<string>();
            for (int i = 0; i < locations.Count; i++)
            {
                string s = locations[i].Scope;
                if (string.IsNullOrEmpty(s)) s = ScopeLabel(locations[i].ClassKey);
                if (s.Length > 0 && !scopes.Contains(s)) scopes.Add(s);
            }
            return string.Join("、", scopes.ToArray());
        }

        private static string ResolveIndirectString(string source)
        {
            try
            {
                StringBuilder sb = new StringBuilder(512);
                int hr = SHLoadIndirectString(source, sb, sb.Capacity, IntPtr.Zero);
                if (hr == 0 && sb.Length > 0) return sb.ToString().Trim();
            }
            catch
            {
            }
            return "";
        }
    }
}
