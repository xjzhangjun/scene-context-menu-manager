using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public class NewMenuItem
    {
        public string ClassName { get; set; }
        public string DisplayName { get; set; }
        public string TemplateInfo { get; set; }
        public string SourceHive { get; set; }
        public string WritablePath { get; set; }
        public bool IsDisabled { get; set; }
        public string RuleId { get; set; }
        public string Note { get; set; }

        public NewMenuItem()
        {
            ClassName = "";
            DisplayName = "";
            TemplateInfo = "";
            SourceHive = "";
            WritablePath = "";
            IsDisabled = false;
            RuleId = "";
            Note = "";
        }
    }

    public class NewMenuManager
    {
        private readonly RegistryClient _registry;
        private readonly BackupStore _backup;
        private readonly SettingsStore _store;
        private readonly DiagnosticsLogger _logger;

        public NewMenuManager(RegistryClient registry, BackupStore backup, SettingsStore store, DiagnosticsLogger logger)
        {
            _registry = registry;
            _backup = backup;
            _store = store;
            _logger = logger;
        }

        public List<NewMenuRule> GetRules()
        {
            return _store.LoadNewMenuRules();
        }

        public List<NewMenuItem> ListItems()
        {
            List<NewMenuItem> items = new List<NewMenuItem>();
            List<NewMenuRule> rules = _store.LoadNewMenuRules();
            HashSet<string> classes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Classes", false))
                {
                    if (k != null)
                    {
                        string[] names = k.GetSubKeyNames();
                        for (int i = 0; i < names.Length; i++) classes.Add(names[i]);
                    }
                }
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes", false))
                {
                    if (k != null)
                    {
                        string[] names = k.GetSubKeyNames();
                        for (int i = 0; i < names.Length; i++) classes.Add(names[i]);
                    }
                }
            }
            catch { }

            foreach (string cls in classes)
            {
                if (string.IsNullOrEmpty(cls)) continue;
                string hkcuShellNew = AppConstants.HkcuClasses + "\\" + cls + "\\ShellNew";
                bool hasUser = false, hasMachine = false;
                try { hasUser = _registry.KeyExists(hkcuShellNew); } catch { }
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\" + cls + @"\ShellNew", false))
                        hasMachine = k != null;
                }
                catch { }
                if (!hasUser && !hasMachine) continue;

                NewMenuItem item = new NewMenuItem();
                item.ClassName = cls;
                item.WritablePath = hkcuShellNew;
                item.SourceHive = hasUser && hasMachine ? "HKCU + HKLM" : (hasUser ? "HKCU" : "HKLM");
                item.DisplayName = GetDisplayName(cls);
                item.TemplateInfo = GetTemplateInfo(cls, hasUser, hasMachine);
                bool legacy = false;
                try { legacy = _registry.GetValue(hkcuShellNew, "LegacyDisable") != null; } catch { }
                NewMenuRule rule = FindRule(rules, cls);
                item.IsDisabled = legacy || rule != null;
                item.RuleId = rule == null ? "" : rule.Id;
                if (rule != null && !legacy) item.Note = "规则存在但 LegacyDisable 缺失（可能已被其他工具还原）";
                else if (rule != null) item.Note = "本工具已禁用";
                else if (legacy) item.Note = "检测到其他工具/手工写入的 LegacyDisable";
                items.Add(item);
            }
            items.Sort(delegate(NewMenuItem a, NewMenuItem b)
            {
                int c = string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
                if (c != 0) return c;
                return string.Compare(a.ClassName, b.ClassName, StringComparison.OrdinalIgnoreCase);
            });
            return items;
        }

        private static NewMenuRule FindRule(List<NewMenuRule> rules, string cls)
        {
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i] != null && string.Equals(rules[i].ClassName, cls, StringComparison.OrdinalIgnoreCase))
                    return rules[i];
            }
            return null;
        }

        private string GetDisplayName(string cls)
        {
            try
            {
                string raw = "";
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + cls, false))
                {
                    if (k != null) raw = Convert.ToString(k.GetValue("", null) ?? "");
                }
                if (raw.Length == 0)
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\" + cls, false))
                    {
                        if (k != null) raw = Convert.ToString(k.GetValue("", null) ?? "");
                    }
                }
                string name = ShellText.Resolve(raw);
                // 若类默认值只是 ProgID，再解析 ProgID 的显示名称
                if (name.Length > 0 && !raw.StartsWith("@", StringComparison.Ordinal) && !name.Contains(" ") && !name.StartsWith(".", StringComparison.Ordinal))
                {
                    try
                    {
                        using (RegistryKey pk = Registry.ClassesRoot.OpenSubKey(name, false))
                        {
                            if (pk != null)
                            {
                                string pn = ShellText.Resolve(Convert.ToString(pk.GetValue("", null) ?? ""));
                                if (pn.Length > 0 && !string.Equals(pn, name, StringComparison.OrdinalIgnoreCase)) name = pn;
                            }
                        }
                    }
                    catch { }
                }
                if (string.IsNullOrWhiteSpace(name)) name = cls;
                return name;
            }
            catch { return cls; }
        }

        private string GetTemplateInfo(string cls, bool hasUser, bool hasMachine)
        {
            string[] names = new string[] { "MenuText", "NullFile", "Directory", "FileName", "Data", "Command" };
            for (int hive = 0; hive < 2; hive++)
            {
                if (hive == 0 && !hasUser) continue;
                if (hive == 1 && !hasMachine) continue;
                try
                {
                    RegistryKey root = hive == 0 ? Registry.CurrentUser : Registry.LocalMachine;
                    string sub = hive == 0 ? (@"Software\Classes\" + cls + @"\ShellNew")
                        : (@"SOFTWARE\Classes\" + cls + @"\ShellNew");
                    using (RegistryKey k = root.OpenSubKey(sub, false))
                    {
                        if (k == null) continue;
                        if (k.GetValue("NullFile", null) != null) return "空白文件（NullFile）";
                        if (k.GetValue("Directory", null) != null) return "文件夹（Directory）";
                        string fn = Convert.ToString(k.GetValue("FileName", "") ?? "");
                        if (fn.Length > 0) return "模板文件：" + fn;
                        string cmd = Convert.ToString(k.GetValue("Command", "") ?? "");
                        if (cmd.Length > 0) return "命令：" + cmd;
                        if (k.GetValue("Data", null) != null) return "二进制数据（Data）";
                    }
                }
                catch { }
            }
            return "系统模板";
        }

        public OpResult Disable(NewMenuItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.ClassName)) return OpResult.Fail("ARG_NULL", "新建菜单项为空");
            if (string.IsNullOrEmpty(item.WritablePath)) return OpResult.Fail("PATH_EMPTY", "缺少可写注册表路径");
            List<NewMenuRule> rules = _store.LoadNewMenuRules();
            NewMenuRule existing = FindRule(rules, item.ClassName);
            if (existing != null) return OpResult.Fail("ALREADY_DISABLED", "该新建菜单项已经由本工具禁用：" + item.DisplayName);
            if (!_registry.IsWriteAllowed(item.WritablePath))
                return OpResult.Fail("REG_PATH_DENIED", "路径不在允许写入范围：" + item.WritablePath);

            BackupRecord backup = _backup.CreateBackup("disable-new-menu", new string[] { item.WritablePath },
                "禁用「新建」菜单项：" + item.DisplayName + " (" + item.ClassName + ")");
            OpResult r = _registry.EnsureKey(item.WritablePath);
            if (!r.Ok) return r;
            r = _registry.SetValue(item.WritablePath, "LegacyDisable", "", RegistryValueKind.String);
            if (!r.Ok)
            {
                _backup.RestoreBackup(backup.BackupId, false);
                return r;
            }
            if (_registry.GetValue(item.WritablePath, "LegacyDisable") == null)
            {
                _backup.RestoreBackup(backup.BackupId, false);
                return OpResult.Fail("VERIFY_FAILED", "写入 LegacyDisable 后校验失败，已还原");
            }
            NewMenuRule rule = new NewMenuRule();
            rule.Id = "NEW-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            rule.ClassName = item.ClassName;
            rule.DisplayName = item.DisplayName;
            rule.WritablePath = item.WritablePath;
            rule.SourceHive = item.SourceHive;
            rule.BackupId = backup.BackupId;
            rule.BlockedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            rules.Add(rule);
            _store.SaveNewMenuRules(rules);
            NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            _logger.Info("已禁用新建菜单项：" + item.DisplayName + " (" + item.ClassName + ") | 备份=" + backup.BackupId);
            OpResult ok = OpResult.Success("OK", "已禁用新建菜单项：" + item.DisplayName);
            ok.Detail = backup.BackupId;
            ok.ItemId = rule.Id;
            return ok;
        }

        public OpResult DisableByClass(string cls, string displayName, string sourceHive)
        {
            NewMenuItem it = new NewMenuItem();
            it.ClassName = cls;
            it.DisplayName = string.IsNullOrEmpty(displayName) ? cls : displayName;
            it.WritablePath = AppConstants.HkcuClasses + "\\" + cls + "\\ShellNew";
            it.SourceHive = sourceHive ?? "";
            return Disable(it);
        }

        public OpResult Restore(string ruleId)
        {
            List<NewMenuRule> rules = _store.LoadNewMenuRules();
            NewMenuRule target = null;
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i] != null && string.Equals(rules[i].Id, ruleId, StringComparison.OrdinalIgnoreCase)) { target = rules[i]; break; }
            }
            if (target == null) return OpResult.Fail("RULE_NOT_FOUND", "找不到新建菜单禁用记录：" + ruleId);
            if (!string.IsNullOrEmpty(target.BackupId))
            {
                OpResult rr = _backup.RestoreBackup(target.BackupId, false);
                if (!rr.Ok) return OpResult.Fail("RESTORE_FAILED", "恢复备份失败：" + rr.Message);
            }
            else
            {
                _registry.DeleteValue(target.WritablePath, "LegacyDisable");
            }
            rules.Remove(target);
            _store.SaveNewMenuRules(rules);
            NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            _logger.Info("已恢复新建菜单项：" + target.DisplayName + " (" + target.ClassName + ")");
            return OpResult.Success("OK", "已恢复新建菜单项：" + target.DisplayName);
        }
    }
}
