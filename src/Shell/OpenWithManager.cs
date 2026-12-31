using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public class OpenWithEntry
    {
        public string Kind { get; set; }
        public string Name { get; set; }
        public string DisplayName { get; set; }
        public string Target { get; set; }
        public string ValueLetter { get; set; }
        public bool Removable { get; set; }
        public string SourceLabel { get; set; }
        public string SourcePath { get; set; }
        public string Explanation { get; set; }
        public string DuplicateNote { get; set; }
        public string OriginalValueData { get; set; }

        public OpenWithEntry()
        {
            Kind = "";
            Name = "";
            DisplayName = "";
            Target = "";
            ValueLetter = "";
            Removable = false;
            SourceLabel = "";
            SourcePath = "";
            Explanation = "";
            DuplicateNote = "";
            OriginalValueData = "";
        }
    }

    public class OpenWithManager
    {
        private readonly RegistryClient _registry;
        private readonly BackupStore _backup;
        private readonly SettingsStore _store;
        private readonly DiagnosticsLogger _logger;

        public OpenWithManager(RegistryClient registry, BackupStore backup, SettingsStore store, DiagnosticsLogger logger)
        {
            _registry = registry;
            _backup = backup;
            _store = store;
            _logger = logger;
        }

        public static bool IsValidExtension(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return false;
            string e = ext.Trim();
            if (!e.StartsWith(".", StringComparison.Ordinal) || e.Length < 2 || e.Length > 24) return false;
            for (int i = 1; i < e.Length; i++)
            {
                char c = e[i];
                if (!(char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-')) return false;
            }
            return true;
        }

        private string ExtKey(string ext)
        {
            return AppConstants.FileExtsKeyPath + "\\" + ext;
        }

        public List<OpenWithEntry> ListEntries(string ext)
        {
            List<OpenWithEntry> list = new List<OpenWithEntry>();
            if (!IsValidExtension(ext)) return list;
            string extKey = ExtKey(ext.Trim());
            string listKey = extKey + "\\OpenWithList";
            string progKey = extKey + "\\OpenWithProgids";

            string mru = "";
            try { mru = _registry.GetValue(listKey, "MRUList") ?? ""; } catch { }
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try { values = _registry.GetValues(listKey, false); } catch { }
            List<OpenWithEntry> listEntries = new List<OpenWithEntry>();
            foreach (KeyValuePair<string, string> kv in values)
            {
                if (string.Equals(kv.Key, "MRUList", StringComparison.OrdinalIgnoreCase)) continue;
                string exe = (kv.Value ?? "").Trim();
                if (exe.Length == 0) continue;
                OpenWithEntry e = new OpenWithEntry();
                e.Kind = "OpenWithList";
                e.Name = kv.Key;
                e.ValueLetter = kv.Key;
                e.DisplayName = System.IO.Path.GetFileNameWithoutExtension(exe);
                e.Removable = true;
                e.OriginalValueData = exe;
                e.SourceLabel = "打开方式候选列表";
                e.SourcePath = "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts\\" + ext.Trim() + "\\OpenWithList（值名 " + kv.Key + " = " + exe + "）";
                e.Explanation = "资源管理器右键“打开方式”可见的候选程序列表（OpenWithList）。同一个程序如果同时出现在 ProgID 候选和默认程序里，就会在这里看到多条同名项；它们来自不同注册表位置。";
                string cmd = ReadCommand(@"Applications\" + exe + @"\shell\open\command");
                if (cmd.Length == 0) cmd = exe;
                e.Target = ItemInspector.ResolveCommandFile(cmd);
                if (string.IsNullOrEmpty(e.Target)) e.Target = cmd;
                listEntries.Add(e);
            }
            listEntries.Sort(delegate(OpenWithEntry a, OpenWithEntry b)
            {
                int ia = mru.IndexOf(a.Name, StringComparison.OrdinalIgnoreCase);
                int ib = mru.IndexOf(b.Name, StringComparison.OrdinalIgnoreCase);
                if (ia < 0) ia = 999;
                if (ib < 0) ib = 999;
                if (ia != ib) return ia.CompareTo(ib);
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
            });
            list.AddRange(listEntries);

            Dictionary<string, string> progs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try { progs = _registry.GetValues(progKey, false); } catch { }
            foreach (KeyValuePair<string, string> kv in progs)
            {
                string prog = kv.Key;
                if (string.IsNullOrEmpty(prog)) continue;
                OpenWithEntry e = new OpenWithEntry();
                e.Kind = "ProgID";
                e.Name = prog;
                e.ValueLetter = "";
                e.DisplayName = GetProgIdDisplay(prog);
                string cmd = ReadCommand(prog + @"\shell\open\command");
                e.Target = string.IsNullOrEmpty(cmd) ? "" : ItemInspector.ResolveCommandFile(cmd);
                if (string.IsNullOrEmpty(e.Target)) e.Target = cmd;
                e.Removable = true;
                e.SourceLabel = "ProgID 注册候选";
                e.SourcePath = "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts\\" + ext.Trim() + "\\OpenWithProgids（值名 " + prog + "）";
                e.Explanation = "软件注册的 ProgID 候选（OpenWithProgids），供“打开方式”识别程序；它不等于默认程序，通常也不同于 OpenWithList 里的可执行文件候选记录。";
                e.OriginalValueData = prog;
                list.Add(e);
            }

            try
            {
                string userChoice = _registry.GetValue(extKey + "\\UserChoice", "ProgId") ?? "";
                if (!string.IsNullOrEmpty(userChoice))
                {
                    OpenWithEntry e = new OpenWithEntry();
                    e.Kind = "UserChoice";
                    e.Name = userChoice;
                    e.DisplayName = GetProgIdDisplay(userChoice);
                    string cmd = ReadCommand(userChoice + @"\shell\open\command");
                    e.Target = string.IsNullOrEmpty(cmd) ? "" : ItemInspector.ResolveCommandFile(cmd);
                    e.Removable = false;
                    e.SourceLabel = "当前默认程序";
                    e.SourcePath = "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FileExts\\" + ext.Trim() + "\\UserChoice（ProgId = " + userChoice + "）";
                    e.Explanation = "Windows 10 当前默认打开程序（UserChoice，带系统校验哈希），只读展示，不能在此列表直接移除；要改默认程序请在 Windows 设置/右键“打开方式→选择其他应用”里改。";
                    e.OriginalValueData = userChoice;
                    list.Add(e);
                }
            }
            catch { }

            // 标注同一程序在多来源中重复出现的情况，帮助用户理解为什么有多条同名“XXX 打开”
            for (int i = 0; i < list.Count; i++)
            {
                OpenWithEntry cur = list[i];
                string key = (cur.DisplayName ?? "").Trim().ToLowerInvariant();
                if (key.Length == 0) key = (cur.Name ?? "").Trim().ToLowerInvariant();
                List<int> same = new List<int>();
                for (int j = 0; j < list.Count; j++)
                {
                    OpenWithEntry other = list[j];
                    string k2 = (other.DisplayName ?? "").Trim().ToLowerInvariant();
                    if (k2.Length == 0) k2 = (other.Name ?? "").Trim().ToLowerInvariant();
                    if (k2 == key) same.Add(j);
                }
                if (same.Count > 1)
                {
                    StringBuilder labels = new StringBuilder();
                    for (int s = 0; s < same.Count; s++)
                    {
                        if (s > 0) labels.Append(" + ");
                        labels.Append(list[same[s]].SourceLabel);
                    }
                    cur.DuplicateNote = "同一程序在列表中出现了 " + same.Count + " 条，分别来自：" + labels.ToString()
                        + "。它们不是重复 Bug，而是 Windows 打开方式的三个不同来源；移除时只影响你选中的那一条来源。";
                }
                else
                {
                    cur.DuplicateNote = "该程序只出现 1 条（唯一来源：" + cur.SourceLabel + "）。";
                }
            }
            return list;
        }

        private string GetProgIdDisplay(string progId)
        {
            try
            {
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(progId, false))
                {
                    if (k != null)
                    {
                        string raw = Convert.ToString(k.GetValue("", null) ?? "");
                        string name = ShellText.Resolve(raw);
                        if (!string.IsNullOrWhiteSpace(name)) return name;
                    }
                }
            }
            catch { }
            return progId;
        }

        private string ReadCommand(string classSubKey)
        {
            try
            {
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(classSubKey, false))
                {
                    if (k == null) return "";
                    return Convert.ToString(k.GetValue("", null) ?? "");
                }
            }
            catch { return ""; }
        }

        public OpResult Remove(string ext, OpenWithEntry entry)
        {
            ext = (ext ?? "").Trim();
            if (!IsValidExtension(ext)) return OpResult.Fail("EXT_INVALID", "扩展名格式无效，应类似 .txt");
            if (entry == null || !entry.Removable) return OpResult.Fail("NOT_REMOVABLE", "该条为系统默认程序或不可移除项");
            string extKey = ExtKey(ext);
            if (!_registry.KeyExists(extKey)) return OpResult.Fail("EXT_KEY_MISSING", "当前用户下没有该扩展名的打开方式列表：" + ext);

            BackupRecord backup = _backup.CreateBackup("remove-openwith", new string[] { extKey },
                "移除打开方式：" + ext + " / " + entry.Kind + " / " + entry.DisplayName + "（" + entry.Name + "）");
            try
            {
                RemovedOpenWith rec = new RemovedOpenWith();
                rec.Id = "OPENWITH-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
                rec.Extension = ext;
                rec.Kind = entry.Kind;
                rec.Name = entry.Name;
                rec.ValueLetter = entry.ValueLetter ?? "";
                rec.BackupId = backup.BackupId;
                rec.RemovedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                if (entry.Kind == "OpenWithList")
                {
                    string listKey = extKey + "\\OpenWithList";
                    string prevMru = _registry.GetValue(listKey, "MRUList") ?? "";
                    rec.PreviousMru = prevMru;
                    rec.ValueData = _registry.GetValue(listKey, entry.Name) ?? "";
                    OpResult dr = _registry.DeleteValue(listKey, entry.Name);
                    if (!dr.Ok) { _backup.RestoreBackup(backup.BackupId, false); return dr; }
                    string newMru = "";
                    for (int i = 0; i < prevMru.Length; i++)
                    {
                        if (!string.Equals(prevMru.Substring(i, 1), entry.Name, StringComparison.OrdinalIgnoreCase))
                            newMru += prevMru[i];
                    }
                    if (newMru.Length > 0) _registry.SetValue(listKey, "MRUList", newMru, RegistryValueKind.String);
                    else _registry.DeleteValue(listKey, "MRUList");
                }
                else if (entry.Kind == "ProgID")
                {
                    string progKey = extKey + "\\OpenWithProgids";
                    OpResult dr = _registry.DeleteValue(progKey, entry.Name);
                    if (!dr.Ok) { _backup.RestoreBackup(backup.BackupId, false); return dr; }
                }
                else
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("NOT_REMOVABLE", "不支持移除的类型：" + entry.Kind);
                }
                List<RemovedOpenWith> removed = _store.LoadRemovedOpenWith();
                removed.Add(rec);
                _store.SaveRemovedOpenWith(removed);
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                _logger.Info("已移除打开方式：" + ext + " / " + entry.Kind + " / " + entry.Name + " | 备份=" + backup.BackupId);
                OpResult ok = OpResult.Success("OK", "已移除打开方式：" + entry.DisplayName + "（" + ext + "）");
                ok.Detail = backup.BackupId;
                ok.ItemId = rec.Id;
                return ok;
            }
            catch (Exception ex)
            {
                _backup.RestoreBackup(backup.BackupId, false);
                return OpResult.Fail("REMOVE_FAILED", "移除打开方式失败，已还原：" + ex.Message);
            }
        }

        public OpResult Restore(string id)
        {
            List<RemovedOpenWith> removed = _store.LoadRemovedOpenWith();
            RemovedOpenWith target = null;
            for (int i = 0; i < removed.Count; i++)
            {
                if (removed[i] != null && string.Equals(removed[i].Id, id, StringComparison.OrdinalIgnoreCase)) { target = removed[i]; break; }
            }
            if (target == null) return OpResult.Fail("NOT_FOUND", "找不到已移除记录");
            if (!IsValidExtension(target.Extension)) return OpResult.Fail("EXT_INVALID", "记录中的扩展名无效");
            try
            {
                string extKey = ExtKey(target.Extension);
                if (target.Kind == "OpenWithList")
                {
                    string listKey = extKey + "\\OpenWithList";
                    OpResult er = _registry.EnsureKey(listKey);
                    if (!er.Ok) return er;
                    string letter = target.ValueLetter ?? "";
                    if (letter.Length != 1 || _registry.GetValue(listKey, letter) != null)
                    {
                        letter = "";
                        for (char c = 'a'; c <= 'z'; c++)
                        {
                            if (_registry.GetValue(listKey, c.ToString()) == null) { letter = c.ToString(); break; }
                        }
                    }
                    if (letter.Length == 0) return OpResult.Fail("NO_LETTER", "OpenWithList 已满，无法还原");
                    string restoreValue = string.IsNullOrEmpty(target.ValueData) ? target.Name : target.ValueData;
                    OpResult sr = _registry.SetValue(listKey, letter, restoreValue, RegistryValueKind.String);
                    if (!sr.Ok) return sr;
                    string curMru = _registry.GetValue(listKey, "MRUList") ?? "";
                    string newMru = letter + curMru.Replace(letter, "");
                    _registry.SetValue(listKey, "MRUList", newMru, RegistryValueKind.String);
                }
                else if (target.Kind == "ProgID")
                {
                    string progKey = extKey + "\\OpenWithProgids";
                    OpResult er = _registry.EnsureKey(progKey);
                    if (!er.Ok) return er;
                    OpResult sr = _registry.SetValue(progKey, target.Name, "", RegistryValueKind.String);
                    if (!sr.Ok) return sr;
                }
                else return OpResult.Fail("UNSUPPORTED", "不支持的记录类型：" + target.Kind);
                removed.Remove(target);
                _store.SaveRemovedOpenWith(removed);
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                _logger.Info("已还原打开方式：" + target.Extension + " / " + target.Name);
                return OpResult.Success("OK", "已还原打开方式：" + target.Extension + " / " + target.Name);
            }
            catch (Exception ex)
            {
                return OpResult.Fail("RESTORE_FAILED", "还原打开方式失败：" + ex.Message);
            }
        }

        public List<RemovedOpenWith> ListRemoved()
        {
            return _store.LoadRemovedOpenWith();
        }
    }
}
