using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public class MenuAnalysisEntry
    {
        public string Category { get; set; }
        public string Name { get; set; }
        public string State { get; set; }
        public string SourcePath { get; set; }
        public string Clsid { get; set; }
        public string Command { get; set; }
        public string FilePath { get; set; }
        public bool FileExists { get; set; }
        public bool InMenu { get; set; }
        public string Note { get; set; }

        public MenuAnalysisEntry()
        {
            Category = "";
            Name = "";
            State = "";
            SourcePath = "";
            Clsid = "";
            Command = "";
            FilePath = "";
            FileExists = false;
            InMenu = false;
            Note = "";
        }
    }

    public class MenuAnalysisResult
    {
        public string Target { get; set; }
        public bool Ok { get; set; }
        public string Error { get; set; }
        public List<string> ClassesChecked { get; set; }
        public List<MenuAnalysisEntry> Entries { get; set; }
        public string Note { get; set; }

        public MenuAnalysisResult()
        {
            Target = "";
            Ok = false;
            Error = "";
            ClassesChecked = new List<string>();
            Entries = new List<MenuAnalysisEntry>();
            Note = "";
        }
    }

    public class MenuAnalyzer
    {
        private readonly AppBootstrap _app;

        public MenuAnalyzer(AppBootstrap app)
        {
            _app = app;
        }

        public MenuAnalysisResult Analyze(string path)
        {
            MenuAnalysisResult result = new MenuAnalysisResult();
            result.Target = path;
            if (string.IsNullOrEmpty(path))
            {
                result.Error = "请选择要分析的文件或文件夹";
                return result;
            }
            bool isFile = File.Exists(path);
            bool isDir = Directory.Exists(path);
            if (!isFile && !isDir)
            {
                result.Error = "路径不存在：" + path;
                return result;
            }
            ContextInfo primary = isFile ? ContextResolver.FromFile(path) : ContextResolver.FromFolder(path);
            if (primary == null || !primary.IsValid)
            {
                result.Error = "无法解析该对象的上下文：" + (primary == null ? "" : primary.ErrorMessage);
                return result;
            }

            HashSet<string> actualTexts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                MenuBuilder builder = new MenuBuilder(_app.Logger);
                MenuModel model = builder.Build(primary);
                if (model != null && model.Ok)
                {
                    for (int i = 0; i < model.Items.Count; i++) actualTexts.Add(Norm(model.Items[i].Text));
                }
                if (isDir)
                {
                    ContextInfo bg = ContextResolver.FromFolderBackground(path);
                    if (bg != null && bg.IsValid)
                    {
                        MenuModel bm = builder.Build(bg);
                        if (bm != null && bm.Ok)
                        {
                            for (int i = 0; i < bm.Items.Count; i++) actualTexts.Add(Norm(bm.Items[i].Text));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _app.Logger.Warn("菜单分析器读取真实菜单失败（继续只扫描注册表）：" + ex.Message);
            }

            List<string> classes = new List<string>();
            AddClass(classes, "*");
            AddClass(classes, "AllFilesystemObjects");
            if (isFile)
            {
                string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
                string progId = "";
                try { progId = ContextResolver.GetProgId(ext) ?? ""; } catch { }
                if (ext.Length > 0) AddClass(classes, ext);
                if (!string.IsNullOrEmpty(progId)) AddClass(classes, progId);
                if (ext.Length > 0) AddClass(classes, "SystemFileAssociations\\" + ext);
                if (!string.IsNullOrEmpty(progId))
                {
                    string perceived = "";
                    try { perceived = ContextResolver.GetPerceivedType(ext, progId) ?? ""; } catch { }
                    if (!string.IsNullOrEmpty(perceived)) AddClass(classes, "SystemFileAssociations\\" + perceived);
                }
                if (ext == ".lnk") AddClass(classes, "lnkfile");
                if (ext == ".exe") AddClass(classes, "exefile");
            }
            else
            {
                AddClass(classes, "Folder");
                AddClass(classes, "Directory");
                AddClass(classes, "Directory\\Background");
                AddClass(classes, "DesktopBackground");
                try
                {
                    string root = Path.GetPathRoot(path);
                    if (!string.IsNullOrEmpty(root) && string.Equals(Path.GetFullPath(path).TrimEnd('\\'), Path.GetFullPath(root).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        AddClass(classes, "Drive");
                }
                catch { }
            }
            if (primary.Type == ContextType.ThisPC) AddClass(classes, AppConstants.ThisPcClassKey);
            if (primary.Type == ContextType.RecycleBin) AddClass(classes, AppConstants.RecycleBinClassKey);

            List<BlockRule> rules = _app.SettingsStore.LoadBlocked();
            HashSet<string> ourBlockedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> ourBlockedClsid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i] == null || rules[i].State != "active") continue;
                if (rules[i].SourceType == "ShellExtension" && !string.IsNullOrEmpty(rules[i].Clsid))
                    ourBlockedClsid.Add(rules[i].Clsid);
                if (rules[i].Locations != null)
                {
                    for (int j = 0; j < rules[i].Locations.Count; j++)
                    {
                        if (rules[i].Locations[j] != null && !string.IsNullOrEmpty(rules[i].Locations[j].RegistryPath))
                            ourBlockedPaths.Add(RegistryClient.NormalizePath(rules[i].Locations[j].RegistryPath));
                    }
                }
            }
            HashSet<string> blockedValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Dictionary<string, string> bv = _app.Registry.GetValues(AppConstants.BlockedKeyPath, false);
                foreach (KeyValuePair<string, string> kv in bv) blockedValues.Add(kv.Key);
            }
            catch { }

            for (int i = 0; i < classes.Count; i++)
            {
                string cls = classes[i];
                result.ClassesChecked.Add(cls + "（" + ClassLabel(cls) + "）");
                ScanClass(result, true, cls, actualTexts, ourBlockedPaths, ourBlockedClsid, blockedValues);
                ScanClass(result, false, cls, actualTexts, ourBlockedPaths, ourBlockedClsid, blockedValues);
            }
            result.Ok = true;
            result.Note = "说明：系统内置项（打开、打印、属性、剪切/复制等）由 Windows 动态生成，不属于注册表静态项或 COM 扩展，不在此清单中；未出现在真实菜单但注册表仍存在的条目也会列出（状态为已禁用/已屏蔽）。";
            return result;
        }

        private static void AddClass(List<string> list, string cls)
        {
            if (string.IsNullOrEmpty(cls)) return;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], cls, StringComparison.OrdinalIgnoreCase)) return;
            list.Add(cls);
        }

        private static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "").Replace(" ", "").Trim().ToLowerInvariant();
        }

        private string ClassLabel(string cls)
        {
            if (cls == "*") return "所有文件";
            if (cls == "AllFilesystemObjects") return "所有文件系统对象";
            if (cls == "Directory") return "文件夹";
            if (cls == "Directory\\Background") return "文件夹空白处";
            if (cls == "DesktopBackground") return "桌面空白处";
            if (cls == "Folder") return "文件夹(Shell命名空间)";
            if (cls == "Drive") return "磁盘根目录";
            if (cls == "lnkfile") return "快捷方式 .lnk";
            if (cls == "exefile") return "可执行程序 .exe";
            if (cls.Equals(AppConstants.ThisPcClassKey, StringComparison.OrdinalIgnoreCase)) return "此电脑";
            if (cls.Equals(AppConstants.RecycleBinClassKey, StringComparison.OrdinalIgnoreCase)) return "回收站";
            if (cls.StartsWith("SystemFileAssociations\\", StringComparison.OrdinalIgnoreCase))
                return "按类型关联 " + cls.Substring("SystemFileAssociations\\".Length);
            if (cls.StartsWith(".", StringComparison.Ordinal)) return "扩展名类 " + cls;
            return "ProgID/其他类 " + cls;
        }

        private void ScanClass(MenuAnalysisResult result, bool userHive, string cls, HashSet<string> actualTexts,
            HashSet<string> ourBlockedPaths, HashSet<string> ourBlockedClsid, HashSet<string> blockedValues)
        {
            string hiveName = userHive ? "HKCU" : "HKLM";
            string regBase = userHive
                ? (AppConstants.Hkcu + "\\Software\\Classes\\" + cls)
                : ("HKEY_LOCAL_MACHINE\\SOFTWARE\\Classes\\" + cls);
            RegistryKey root = userHive ? Registry.CurrentUser : Registry.LocalMachine;
            string rootSub = (userHive ? "Software\\Classes\\" : "SOFTWARE\\Classes\\") + cls;
            try
            {
                using (RegistryKey ck = root.OpenSubKey(rootSub, false))
                {
                    if (ck == null) return;
                    using (RegistryKey shell = ck.OpenSubKey("shell", false))
                    {
                        if (shell != null)
                        {
                            string[] verbs = shell.GetSubKeyNames();
                            for (int i = 0; i < verbs.Length; i++)
                            {
                                string verb = verbs[i];
                                if (string.Equals(verb, AppConstants.EntryKeyName, StringComparison.OrdinalIgnoreCase)) continue;
                                if (verb.StartsWith("ContextMenuEditor.", StringComparison.OrdinalIgnoreCase)) continue;
                                ScanVerb(result, shell, regBase + "\\shell\\", verb, hiveName, cls, actualTexts, ourBlockedPaths);
                            }
                        }
                    }
                    using (RegistryKey handlers = ck.OpenSubKey("shellex\\ContextMenuHandlers", false))
                    {
                        if (handlers != null)
                        {
                            string[] names = handlers.GetSubKeyNames();
                            for (int i = 0; i < names.Length; i++)
                            {
                                string name = names[i];
                                string path = regBase + "\\shellex\\ContextMenuHandlers\\" + name;
                                string clsid = "";
                                try
                                {
                                    using (RegistryKey hk = handlers.OpenSubKey(name, false))
                                    {
                                        if (hk != null) clsid = Convert.ToString(hk.GetValue("", null) ?? "").Trim();
                                    }
                                }
                                catch { }
                                bool blocked = !string.IsNullOrEmpty(clsid) && (blockedValues.Contains(clsid) || ourBlockedClsid.Contains(clsid));
                                MenuAnalysisEntry e = new MenuAnalysisEntry();
                                e.Category = "COM扩展 · " + ClassLabel(cls) + " [" + hiveName + "]";
                                e.Name = name;
                                e.Clsid = clsid;
                                e.SourcePath = path;
                                e.State = blocked ? "已屏蔽（Blocked）" : "启用";
                                e.FilePath = ItemInspector.ResolveComServer(clsid);
                                e.FileExists = !string.IsNullOrEmpty(e.FilePath) && File.Exists(e.FilePath);
                                string n = Norm(name);
                                e.InMenu = actualTexts.Contains(n);
                                if (!e.InMenu && !string.IsNullOrEmpty(e.FilePath) && !string.IsNullOrEmpty(clsid))
                                    e.InMenu = actualTexts.Contains(Norm(Path.GetFileNameWithoutExtension(e.FilePath)));
                                if (blocked)
                                    e.Note = ourBlockedClsid.Contains(clsid) ? "本工具已屏蔽" : "检测到 Shell Extensions\\Blocked 禁写值（可能由其他工具写入）";
                                result.Entries.Add(e);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void ScanVerb(MenuAnalysisResult result, RegistryKey shell, string regBasePrefix, string verb, string hiveName,
            string cls, HashSet<string> actualTexts, HashSet<string> ourBlockedPaths)
        {
            try
            {
                using (RegistryKey vk = shell.OpenSubKey(verb, false))
                {
                    if (vk == null) return;
                    string rawName = Convert.ToString(vk.GetValue("MUIVerb", null) ?? "");
                    if (rawName.Length == 0) rawName = Convert.ToString(vk.GetValue("", null) ?? "");
                    string display = ShellText.Resolve(rawName);
                    if (string.IsNullOrWhiteSpace(display)) display = verb;
                    string cmd = "";
                    string delegateExec = Convert.ToString(vk.GetValue("DelegateExecute", null) ?? "");
                    using (RegistryKey ck = vk.OpenSubKey("command", false))
                    {
                        if (ck != null)
                        {
                            cmd = Convert.ToString(ck.GetValue("", null) ?? "");
                            if (delegateExec.Length == 0) delegateExec = Convert.ToString(ck.GetValue("DelegateExecute", null) ?? "");
                        }
                    }
                    bool legacy = vk.GetValue("LegacyDisable", null) != null;
                    string fullPath = regBasePrefix + verb;
                    MenuAnalysisEntry e = new MenuAnalysisEntry();
                    e.Category = "静态项 · " + ClassLabel(cls) + " [" + hiveName + "]";
                    e.Name = display;
                    e.Command = cmd;
                    e.SourcePath = fullPath;
                    e.State = legacy ? "已禁用（LegacyDisable）" : "启用";
                    if (legacy)
                        e.Note = ourBlockedPaths.Contains(RegistryClient.NormalizePath(fullPath)) ? "本工具已禁用" : "检测到 LegacyDisable（其他工具或手工禁用）";
                    if (delegateExec.Length > 0)
                    {
                        string del = delegateExec.Trim();
                        if (del.StartsWith("{", StringComparison.Ordinal) && del.EndsWith("}", StringComparison.Ordinal))
                        {
                            e.Clsid = del;
                            e.FilePath = ItemInspector.ResolveComServer(del);
                        }
                        if (string.IsNullOrEmpty(e.Note)) e.Note = "由 COM 委托执行（DelegateExecute）";
                    }
                    if (string.IsNullOrEmpty(e.FilePath) && !string.IsNullOrEmpty(cmd))
                        e.FilePath = ItemInspector.ResolveCommandFile(cmd);
                    e.FileExists = !string.IsNullOrEmpty(e.FilePath) && File.Exists(e.FilePath);
                    e.InMenu = !legacy && actualTexts.Contains(Norm(display));
                    result.Entries.Add(e);
                }
            }
            catch { }
        }
    }
}
