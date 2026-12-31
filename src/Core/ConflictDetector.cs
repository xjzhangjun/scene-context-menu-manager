using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public static class ConflictDetector
    {
        public static List<DiagItem> Run(AppBootstrap app)
        {
            List<DiagItem> list = new List<DiagItem>();
            if (app == null) return list;
            try
            {
                List<BlockRule> rules = app.SettingsStore.LoadBlocked();
                HashSet<string> ourPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> ourClsid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < rules.Count; i++)
                {
                    BlockRule r = rules[i];
                    if (r == null || r.State != "active") continue;
                    if (r.SourceType == "ShellExtension" && !string.IsNullOrEmpty(r.Clsid)) ourClsid.Add(r.Clsid);
                    if (r.Locations != null)
                    {
                        for (int j = 0; j < r.Locations.Count; j++)
                        {
                            if (r.Locations[j] != null && !string.IsNullOrEmpty(r.Locations[j].RegistryPath))
                                ourPaths.Add(RegistryClient.NormalizePath(r.Locations[j].RegistryPath));
                        }
                    }
                    if (!string.IsNullOrEmpty(r.RegistryPath)) ourPaths.Add(RegistryClient.NormalizePath(r.RegistryPath));
                }

                // 1. 其他工具/手工写入的 LegacyDisable（不在本工具屏蔽记录内的）
                List<string> foreignDisable = new List<string>();
                HashSet<string> shellRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                shellRoots.Add(AppConstants.HkcuClasses + "\\*\\shell");
                shellRoots.Add(AppConstants.HkcuClasses + "\\AllFilesystemObjects\\shell");
                shellRoots.Add(AppConstants.HkcuClasses + "\\Directory\\shell");
                shellRoots.Add(AppConstants.HkcuClasses + "\\Directory\\Background\\shell");
                shellRoots.Add(AppConstants.HkcuClasses + "\\DesktopBackground\\shell");
                shellRoots.Add(AppConstants.HkcuClasses + "\\Drive\\shell");
                shellRoots.Add(AppConstants.HkcuClasses + "\\Folder\\shell");
                shellRoots.Add(AppConstants.HkcuClasses + "\\lnkfile\\shell");
                shellRoots.Add(AppConstants.HkcuClasses + "\\exefile\\shell");
                shellRoots.Add(AppConstants.HkcuClasses + "\\" + AppConstants.ThisPcClassKey + "\\shell");
                shellRoots.Add(AppConstants.HkcuClasses + "\\" + AppConstants.RecycleBinClassKey + "\\shell");
                try
                {
                    using (RegistryKey sfa = Registry.CurrentUser.OpenSubKey(@"Software\Classes\SystemFileAssociations", false))
                    {
                        if (sfa != null)
                        {
                            string[] names = sfa.GetSubKeyNames();
                            for (int i = 0; i < names.Length; i++)
                                shellRoots.Add(AppConstants.HkcuClasses + "\\SystemFileAssociations\\" + names[i] + "\\shell");
                        }
                    }
                }
                catch { }
                foreach (string rootPath in shellRoots) ScanForeignLegacy(app, rootPath, ourPaths, foreignDisable);
                if (foreignDisable.Count > 0)
                {
                    DiagItem d = new DiagItem();
                    d.Name = "右键冲突检测 - 其他工具写入的禁用标记";
                    d.Status = "WARN";
                    string detail = "发现 " + foreignDisable.Count + " 处不在本工具屏蔽记录内的 LegacyDisable（可能由其他右键工具或手工设置），本工具不会自动删除：";
                    for (int i = 0; i < foreignDisable.Count && i < 10; i++) detail += "\r\n    " + foreignDisable[i];
                    if (foreignDisable.Count > 10) detail += "\r\n    ……";
                    d.Detail = detail;
                    list.Add(d);
                }

                // 2. Blocked 值中其他工具写入的孤立项
                List<string> orphanClsid = new List<string>();
                Dictionary<string, string> blockedValues = app.Registry.GetValues(AppConstants.BlockedKeyPath, false);
                foreach (KeyValuePair<string, string> kv in blockedValues)
                {
                    Guid g;
                    if (!Guid.TryParse(kv.Key, out g)) continue;
                    string norm = "{" + g.ToString().ToUpperInvariant() + "}";
                    if (!ourClsid.Contains(norm)) orphanClsid.Add(norm);
                }
                if (orphanClsid.Count > 0)
                {
                    DiagItem d = new DiagItem();
                    d.Name = "右键冲突检测 - 其他工具屏蔽的 Shell 扩展";
                    d.Status = "WARN";
                    d.Detail = "Shell Extensions\\Blocked 中有 " + orphanClsid.Count + " 个不属于本工具的屏蔽值（其他右键工具或手工设置）："
                        + string.Join(", ", orphanClsid.ToArray());
                    list.Add(d);
                }

                // 3. 本工具规则与当前注册表不一致（被其他工具还原/覆盖）
                List<string> broken = new List<string>();
                for (int i = 0; i < rules.Count; i++)
                {
                    BlockRule r = rules[i];
                    if (r == null || r.State != "active") continue;
                    if (r.SourceType == "ShellExtension")
                    {
                        if (app.Registry.GetValue(AppConstants.BlockedKeyPath, r.Clsid) == null)
                            broken.Add(r.DisplayName + "（扩展 Blocked 值被移除）");
                    }
                    else if (r.SourceType == "StaticVerb")
                    {
                        int have = 0, total = 0;
                        if (r.Locations != null)
                        {
                            for (int j = 0; j < r.Locations.Count; j++)
                            {
                                if (r.Locations[j] == null || string.IsNullOrEmpty(r.Locations[j].RegistryPath)) continue;
                                total++;
                                if (app.Registry.GetValue(RegistryClient.NormalizePath(r.Locations[j].RegistryPath), "LegacyDisable") != null) have++;
                            }
                        }
                        if (total > 0 && have == 0) broken.Add(r.DisplayName + "（全部 LegacyDisable 被移除，可能被其他工具还原）");
                    }
                    else if (r.SourceType == "SystemItem")
                    {
                        SystemMenuPolicyEntry pol = SystemMenuPolicy.FindByKey(r.VerbName);
                        bool stillHidden = false;
                        if (pol != null)
                        {
                            if (pol.Mechanism == SystemMenuPolicy.MechanismBlockClsid)
                                stillHidden = app.Registry.GetValue(AppConstants.BlockedKeyPath, r.Clsid) != null;
                            else if (pol.Mechanism == SystemMenuPolicy.MechanismNegateHandler)
                            {
                                string v = app.Registry.GetValue(r.RegistryPath, "");
                                stillHidden = !string.IsNullOrEmpty(v) && v.Trim().StartsWith("-", StringComparison.Ordinal);
                            }
                            else if (pol.Mechanism == SystemMenuPolicy.MechanismPolicyDword)
                                stillHidden = app.Registry.GetValue(SystemMenuPolicy.PolicyExplorerKeyPath, pol.ValueName) == "1";
                        }
                        if (pol != null && !stillHidden)
                            broken.Add(r.DisplayName + "（系统项隐藏策略被移除，可能被其他工具还原）");
                    }
                }
                if (broken.Count > 0)
                {
                    DiagItem d = new DiagItem();
                    d.Name = "右键冲突检测 - 本工具屏蔽规则被覆盖";
                    d.Status = "WARN";
                    d.Detail = string.Join("\r\n    ", broken.ToArray());
                    list.Add(d);
                }

                // 4. 自建项与已有菜单项同名冲突
                List<AddedItem> added = app.SettingsStore.LoadAdded();
                for (int i = 0; i < added.Count; i++)
                {
                    AddedItem a = added[i];
                    if (a == null || string.IsNullOrEmpty(a.RegistryPath) || string.IsNullOrEmpty(a.DisplayName)) continue;
                    List<string> dupPaths = FindSameNameVerbs(a.RegistryPath, a.DisplayName);
                    if (dupPaths.Count > 0)
                    {
                        DiagItem d = new DiagItem();
                        d.Name = "右键冲突检测 - 自建项同名：" + a.DisplayName;
                        d.Status = "WARN";
                        d.Detail = "自建菜单项与以下已有菜单项同名，可能在同一个右键菜单中出现两个同名项：\r\n    "
                            + string.Join("\r\n    ", dupPaths.ToArray());
                        list.Add(d);
                    }
                }
            }
            catch (Exception ex)
            {
                DiagItem err = new DiagItem();
                err.Name = "右键冲突检测";
                err.Status = "WARN";
                err.Detail = "冲突检测执行异常：" + ex.Message;
                list.Add(err);
            }
            return list;
        }

        private static void ScanForeignLegacy(AppBootstrap app, string shellPath, HashSet<string> ourPaths, List<string> found)
        {
            try
            {
                string prefix = AppConstants.Hkcu + "\\";
                if (!shellPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return;
                string sub = shellPath.Substring(prefix.Length);
                using (RegistryKey sk = Registry.CurrentUser.OpenSubKey(sub, false))
                {
                    if (sk == null) return;
                    string[] verbs = sk.GetSubKeyNames();
                    for (int i = 0; i < verbs.Length; i++)
                    {
                        string v = verbs[i];
                        if (string.Equals(v, AppConstants.EntryKeyName, StringComparison.OrdinalIgnoreCase)) continue;
                        if (v.StartsWith("ContextMenuEditor.", StringComparison.OrdinalIgnoreCase)) continue;
                        string full = shellPath + "\\" + v;
                        string norm = RegistryClient.NormalizePath(full);
                        if (ourPaths.Contains(norm)) continue;
                        try
                        {
                            using (RegistryKey vk = sk.OpenSubKey(v, false))
                            {
                                if (vk == null) continue;
                                if (vk.GetValue("LegacyDisable", null) == null) continue;
                                string name = Convert.ToString(vk.GetValue("MUIVerb", null) ?? "");
                                if (name.Length == 0) name = Convert.ToString(vk.GetValue("", null) ?? "");
                                name = ShellText.Resolve(name);
                                if (name.Length > 20) name = name.Substring(0, 20) + "…";
                                found.Add(norm + (name.Length > 0 ? "  [" + name + "]" : ""));
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static List<string> FindSameNameVerbs(string addedRegPath, string displayName)
        {
            List<string> result = new List<string>();
            try
            {
                string norm = RegistryClient.NormalizePath(addedRegPath);
                string marker = "\\shell\\";
                int idx = norm.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return result;
                string shellRoot = norm.Substring(0, idx) + "\\shell";
                string classKey = shellRoot.Substring((AppConstants.HkcuClasses + "\\").Length);
                // classKey 形如 *\shell 或 SystemFileAssociations\.txt\shell
                classKey = classKey.Substring(0, classKey.Length - "\\shell".Length);
                CheckSameNameInKey(Registry.CurrentUser, "Software\\Classes\\" + classKey + "\\shell", "HKCU\\Software\\Classes\\" + classKey + "\\shell", displayName, result);
            }
            catch { }
            return result;
        }

        private static void CheckSameNameInKey(RegistryKey root, string sub, string displayPrefix, string name, List<string> result)
        {
            try
            {
                using (RegistryKey sk = root.OpenSubKey(sub, false))
                {
                    if (sk == null) return;
                    string[] verbs = sk.GetSubKeyNames();
                    for (int i = 0; i < verbs.Length; i++)
                    {
                        if (verbs[i].StartsWith("ContextMenuEditor.", StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.Equals(verbs[i], AppConstants.EntryKeyName, StringComparison.OrdinalIgnoreCase)) continue;
                        try
                        {
                            using (RegistryKey vk = sk.OpenSubKey(verbs[i], false))
                            {
                                if (vk == null) continue;
                                string n = Convert.ToString(vk.GetValue("MUIVerb", null) ?? "");
                                if (n.Length == 0) n = Convert.ToString(vk.GetValue("", null) ?? "");
                                n = ShellText.Resolve(n);
                                if (string.Equals(n.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase))
                                    result.Add(displayPrefix + "\\" + verbs[i]);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }
    }
}
