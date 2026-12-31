using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    /// <summary>
    /// 失效/残留菜单项的处理动作：重新指向、清理残留注册项、忽略/取消忽略、定位信息。
    /// 所有写入均在当前用户可写范围（HKCU\Software\Classes 等），写入前自动备份并可撤销。
    /// </summary>
    public class InvalidItemActions
    {
        private readonly RegistryClient _registry;
        private readonly BackupStore _backup;
        private readonly SettingsStore _store;
        private readonly StaticVerbEditor _staticEditor;
        private readonly DiagnosticsLogger _logger;

        public InvalidItemActions(RegistryClient registry, BackupStore backup, SettingsStore store, DiagnosticsLogger logger)
        {
            _registry = registry;
            _backup = backup;
            _store = store;
            _logger = logger;
            _staticEditor = new StaticVerbEditor(registry, backup, store, logger);
        }

        public static string IdentityOf(MenuItemInfo item)
        {
            if (item == null) return "";
            if (item.SourceKind == MenuSourceKind.ShellExtension && !string.IsNullOrEmpty(item.Clsid))
                return "clsid:" + item.Clsid.Trim().ToUpperInvariant();
            if (!string.IsNullOrEmpty(item.RegistryPath))
                return "reg:" + RegistryClient.NormalizePath(item.RegistryPath).ToLowerInvariant();
            if (!string.IsNullOrEmpty(item.Clsid))
                return "clsid:" + item.Clsid.Trim().ToUpperInvariant();
            return "text:" + (item.NormalizedText ?? item.Text ?? "").Trim().ToLowerInvariant();
        }

        public void ApplyIgnored(MenuModel model)
        {
            if (model == null || model.Items == null) return;
            List<string> ignored = _store.LoadIgnoredInvalid();
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ignored.Count; i++)
            {
                if (!string.IsNullOrEmpty(ignored[i])) set.Add(ignored[i]);
            }
            for (int i = 0; i < model.Items.Count; i++)
            {
                string id = IdentityOf(model.Items[i]);
                model.Items[i].IsIgnored = id.Length > 0 && set.Contains(id);
            }
        }

        public OpResult SetIgnored(MenuItemInfo item, bool ignored)
        {
            if (item == null) return OpResult.Fail("ITEM_NULL", "菜单项为空");
            string id = IdentityOf(item);
            if (id.Length == 0) return OpResult.Fail("IDENTITY_EMPTY", "无法确定该条目的稳定标识");
            List<string> list = _store.LoadIgnoredInvalid();
            bool exists = false;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (string.Equals(list[i], id, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    if (!ignored) list.RemoveAt(i);
                }
            }
            if (ignored && !exists) list.Add(id);
            _store.SaveIgnoredInvalid(list);
            item.IsIgnored = ignored;
            _logger.Info((ignored ? "已忽略失效项：" : "已取消忽略失效项：") + item.Text + " | " + id);
            return OpResult.Success("OK", ignored ? "已标记为忽略，不再作为失效项提示" : "已取消忽略标记");
        }

        private void RemoveIgnoredIdentity(MenuItemInfo item)
        {
            try
            {
                string id = IdentityOf(item);
                if (id.Length == 0) return;
                List<string> list = _store.LoadIgnoredInvalid();
                bool changed = false;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(list[i], id, StringComparison.OrdinalIgnoreCase))
                    {
                        list.RemoveAt(i);
                        changed = true;
                    }
                }
                if (changed) _store.SaveIgnoredInvalid(list);
                item.IsIgnored = false;
            }
            catch { }
        }

        public string RegistryLocationPath(MenuItemInfo item)
        {
            if (item == null) return "";
            if (item.SourceKind == MenuSourceKind.ShellExtension && !string.IsNullOrEmpty(item.Clsid))
                return "HKEY_CLASSES_ROOT\\CLSID\\" + item.Clsid;
            return item.RegistryPath ?? "";
        }

        public string FileLocationPath(MenuItemInfo item)
        {
            if (item == null) return "";
            return item.ResolvedFilePath ?? "";
        }

        public string RecheckSummary(MenuItemInfo item)
        {
            if (item == null) return "";
            ItemInspector.Recheck(item);
            return "风险等级：" + item.RiskLevel + "\r\n原因：" + item.RiskReason
                + "\r\n解析文件：" + (string.IsNullOrEmpty(item.ResolvedFilePath) ? "（无）" : item.ResolvedFilePath)
                + "\r\n文件存在：" + (item.ResolvedFileExists ? "是" : "否");
        }

        public OpResult Repair(MenuItemInfo item, string newFilePath)
        {
            if (item == null) return OpResult.Fail("ITEM_NULL", "菜单项为空");
            string file = (newFilePath ?? "").Trim().Trim('"');
            if (file.Length == 0) return OpResult.Fail("FILE_EMPTY", "请选择用于重新指向的文件");
            if (!File.Exists(file)) return OpResult.Fail("FILE_NOT_FOUND", "所选文件不存在：" + file);
            string ext = "";
            try { ext = (Path.GetExtension(file) ?? "").ToLowerInvariant(); } catch { }
            if (item.SourceKind == MenuSourceKind.ShellExtension)
                return RepairComServer(item, file, ext);
            if (item.SourceKind == MenuSourceKind.StaticVerb)
            {
                if (ext != ".exe" && ext != ".cmd" && ext != ".bat" && ext != ".com")
                    return OpResult.Fail("FILE_TYPE", "静态菜单项只能重新指向可执行文件（.exe/.cmd/.bat/.com）");
                return RepairStaticVerb(item, file);
            }
            return OpResult.Fail("NOT_SUPPORTED", "只有 Shell 扩展和注册表静态菜单项支持重新指向");
        }

        private OpResult RepairComServer(MenuItemInfo item, string file, string ext)
        {
            string clsid = (item.Clsid ?? "").Trim();
            if (clsid.Length == 0) return OpResult.Fail("CLSID_EMPTY", "缺少 CLSID，无法重新指向");
            string serverName;
            string value;
            if (ext == ".dll")
            {
                serverName = "InprocServer32";
                value = file;
            }
            else if (ext == ".exe")
            {
                serverName = "LocalServer32";
                value = "\"" + file + "\"";
            }
            else
            {
                return OpResult.Fail("FILE_TYPE", "Shell 扩展只能重新指向 .dll 或 .exe 文件");
            }
            string clsidKey = AppConstants.HkcuClasses + "\\CLSID\\" + clsid;
            string serverKey = clsidKey + "\\" + serverName;
            BackupRecord backup = _backup.CreateBackup("invalid-repair-com",
                new string[] { clsidKey }, "重新指向 Shell 扩展 " + clsid + " -> " + file);
            try
            {
                OpResult r = _registry.EnsureKey(clsidKey);
                if (!r.Ok) return Rollback(backup, r);
                r = _registry.EnsureKey(serverKey);
                if (!r.Ok) return Rollback(backup, r);
                r = _registry.SetValue(serverKey, "", value, RegistryValueKind.String);
                if (!r.Ok) return Rollback(backup, r);
                string verify = _registry.GetValue(serverKey, "") ?? "";
                if (!string.Equals(verify, value, StringComparison.Ordinal))
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "写入当前用户 COM 覆盖注册项后校验失败，已自动还原");
                }
                string diag = "";
                string resolved = ItemInspector.ResolveComServer(clsid, out diag);
                if (string.IsNullOrEmpty(resolved) || !string.Equals(Path.GetFullPath(resolved), Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase))
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "写入后重新解析未指向新文件，已自动还原。解析诊断：" + diag);
                }
                RemoveIgnoredIdentity(item);
                ItemInspector.Recheck(item);
                UndoRecord undo = new UndoRecord();
                undo.Id = "UNDO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
                undo.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                undo.Kind = "invalid-repair";
                undo.Description = "重新指向 Shell 扩展「" + item.Text + "」-> " + file;
                undo.BackupId = backup.BackupId;
                _store.SaveUndo(undo);
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                _logger.Info("已重新指向 Shell 扩展：" + clsid + " -> " + file + " | 备份=" + backup.BackupId);
                OpResult ok = OpResult.Success("OK", "已写入当前用户 COM 覆盖项并指向：" + file);
                ok.Detail = backup.BackupId;
                return ok;
            }
            catch (Exception ex)
            {
                _backup.RestoreBackup(backup.BackupId, false);
                return OpResult.Fail("REPAIR_FAILED", "重新指向失败，已自动还原：" + ex.Message);
            }
        }

        private OpResult RepairStaticVerb(MenuItemInfo item, string file)
        {
            string reason;
            if (!_staticEditor.CanEdit(item, out reason))
                return OpResult.Fail("NOT_EDITABLE", reason);
            string cmd = BuildRepairedCommand(item, file);
            OpResult r = _staticEditor.SaveCommandOnly(item, cmd);
            if (r.Ok)
            {
                item.Command = cmd;
                RemoveIgnoredIdentity(item);
                ItemInspector.Recheck(item);
            }
            return r;
        }

        private static string BuildRepairedCommand(MenuItemInfo item, string newFile)
        {
            string quoted = "\"" + newFile + "\"";
            string old = (item == null ? "" : (item.Command ?? "")).Trim();
            string rest = "";
            bool extracted = false;
            if (old.StartsWith("\"", StringComparison.Ordinal))
            {
                int end = old.IndexOf('"', 1);
                if (end > 1)
                {
                    rest = old.Substring(end + 1);
                    extracted = true;
                }
            }
            if (!extracted && item != null && !string.IsNullOrEmpty(item.ResolvedFilePath)
                && old.StartsWith(item.ResolvedFilePath, StringComparison.OrdinalIgnoreCase))
            {
                rest = old.Substring(item.ResolvedFilePath.Length);
                extracted = true;
            }
            if (!extracted && old.Length > 0)
            {
                string[] exts = new string[] { ".exe", ".dll", ".com", ".bat", ".cmd", ".scr", ".cpl" };
                for (int i = 0; i < exts.Length && !extracted; i++)
                {
                    int idx = old.IndexOf(exts[i], StringComparison.OrdinalIgnoreCase);
                    while (idx >= 0)
                    {
                        int end = idx + exts[i].Length;
                        if (end >= old.Length || old[end] == ' ' || old[end] == '\t' || old[end] == '"')
                        {
                            rest = old.Substring(end);
                            extracted = true;
                            break;
                        }
                        idx = old.IndexOf(exts[i], idx + 1, StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            if (!extracted) rest = " \"%1\"";
            return quoted + rest;
        }

        public OpResult CleanupResidual(MenuItemInfo item)
        {
            if (item == null) return OpResult.Fail("ITEM_NULL", "菜单项为空");
            if (item.RiskLevel != "失效项")
                return OpResult.Fail("NOT_INVALID", "只有已确认失效的条目才允许清理残留注册项");
            List<string> keys = new List<string>();
            if (item.SourceKind == MenuSourceKind.ShellExtension)
            {
                string clsid = (item.Clsid ?? "").Trim();
                if (clsid.Length == 0) return OpResult.Fail("CLSID_EMPTY", "缺少 CLSID，无法定位残留注册项");
                string clsidKey = AppConstants.HkcuClasses + "\\CLSID\\" + clsid;
                if (_registry.KeyExists(clsidKey)) keys.Add(clsidKey);
                FindHkcuHandlerKeysForClsid("Software\\Classes", clsid, keys, 0);
                // 条目自带的 Handler 键如果位于当前用户根下，也纳入清理
                string rp = RegistryClient.NormalizePath(item.RegistryPath ?? "");
                if (rp.StartsWith(AppConstants.HkcuClasses + "\\", StringComparison.OrdinalIgnoreCase)
                    && _registry.KeyExists(rp) && !ContainsPath(keys, rp))
                    keys.Add(rp);
            }
            else if (item.SourceKind == MenuSourceKind.StaticVerb)
            {
                string fallback = RegistryClient.NormalizePath(item.RegistryPath ?? "");
                if (fallback.StartsWith(AppConstants.HkcuClasses + "\\", StringComparison.OrdinalIgnoreCase)
                    && _registry.KeyExists(fallback)) AddUnique(keys, fallback);
                try
                {
                    List<BlockLocation> locs = StaticVerbFootprint.FindStaticLocations(item, _logger);
                    for (int i = 0; i < locs.Count; i++)
                    {
                        string p = RegistryClient.NormalizePath(locs[i].RegistryPath ?? "");
                        if (p.StartsWith(AppConstants.HkcuClasses + "\\", StringComparison.OrdinalIgnoreCase)
                            && _registry.KeyExists(p)) AddUnique(keys, p);
                    }
                }
                catch { }
            }
            else
            {
                return OpResult.Fail("NOT_SUPPORTED", "只有 Shell 扩展和注册表静态菜单项支持清理残留注册项");
            }
            if (keys.Count == 0)
                return OpResult.Fail("NO_WRITABLE_RESIDUAL", "未发现当前用户可清理的残留注册项（如果注册项位于 HKLM 系统范围，请使用“屏蔽/隐藏”隐藏该条目）");

            BackupRecord backup = _backup.CreateBackup("invalid-cleanup", keys,
                "清理失效项残留注册项：" + item.Text + "（" + keys.Count + " 处）");
            try
            {
                for (int i = 0; i < keys.Count; i++)
                {
                    OpResult dr = _registry.DeleteTree(keys[i]);
                    if (!dr.Ok)
                    {
                        _backup.RestoreBackup(backup.BackupId, false);
                        return OpResult.Fail("CLEANUP_FAILED", "删除残留注册项失败，已自动还原：" + dr.Message + "（" + keys[i] + "）");
                    }
                }
                for (int i = 0; i < keys.Count; i++)
                {
                    if (_registry.KeyExists(keys[i]))
                    {
                        _backup.RestoreBackup(backup.BackupId, false);
                        return OpResult.Fail("VERIFY_FAILED", "清理后校验发现注册项仍存在，已自动还原：" + keys[i]);
                    }
                }
                RemoveIgnoredIdentity(item);
                UndoRecord undo = new UndoRecord();
                undo.Id = "UNDO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
                undo.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                undo.Kind = "invalid-cleanup";
                undo.Description = "清理失效项残留注册项「" + item.Text + "」（" + keys.Count + " 处）";
                undo.BackupId = backup.BackupId;
                _store.SaveUndo(undo);
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                _logger.Info("已清理失效项残留注册项：" + item.Text + " | 键数=" + keys.Count + " | 备份=" + backup.BackupId);
                OpResult ok = OpResult.Success("OK", "已清理当前用户残留注册项 " + keys.Count + " 处，可撤销还原");
                ok.Detail = backup.BackupId;
                return ok;
            }
            catch (Exception ex)
            {
                _backup.RestoreBackup(backup.BackupId, false);
                return OpResult.Fail("CLEANUP_FAILED", "清理残留注册项失败，已自动还原：" + ex.Message);
            }
        }

        private OpResult Rollback(BackupRecord backup, OpResult original)
        {
            try { _backup.RestoreBackup(backup.BackupId, false); } catch { }
            return OpResult.Fail(original.Code, original.Message + "（已自动还原）");
        }

        private static bool ContainsPath(List<string> list, string path)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], path, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static void AddUnique(List<string> list, string path)
        {
            if (!ContainsPath(list, path)) list.Add(path);
        }

        private void FindHkcuHandlerKeysForClsid(string subPath, string clsid, List<string> keys, int depth)
        {
            if (depth > 7) return;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(subPath, false))
                {
                    if (k == null) return;
                    string[] names = k.GetSubKeyNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        string name = names[i];
                        string child = subPath + "\\" + name;
                        if (string.Equals(name, "ContextMenuHandlers", StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                using (RegistryKey hk = k.OpenSubKey(name, false))
                                {
                                    if (hk != null)
                                    {
                                        string[] hnames = hk.GetSubKeyNames();
                                        for (int j = 0; j < hnames.Length; j++)
                                        {
                                            try
                                            {
                                                using (RegistryKey h = hk.OpenSubKey(hnames[j], false))
                                                {
                                                    if (h == null) continue;
                                                    string val = Convert.ToString(h.GetValue("", null) ?? "");
                                                    if (ValueMatchesClsid(val, clsid))
                                                    {
                                                        string full = AppConstants.Hkcu + "\\" + child + "\\" + hnames[j];
                                                        AddUnique(keys, full);
                                                    }
                                                }
                                            }
                                            catch { }
                                        }
                                    }
                                }
                            }
                            catch { }
                            continue;
                        }
                        if (string.Equals(name, "CLSID", StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.Equals(name, "Interface", StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.Equals(name, "TypeLib", StringComparison.OrdinalIgnoreCase)) continue;
                        FindHkcuHandlerKeysForClsid(child, clsid, keys, depth + 1);
                    }
                }
            }
            catch { }
        }

        private static bool ValueMatchesClsid(string raw, string clsid)
        {
            if (string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(clsid)) return false;
            string v = raw.Trim();
            int semi = v.IndexOf(';');
            if (semi >= 0) v = v.Substring(0, semi).Trim();
            Guid g;
            if (!Guid.TryParse(v, out g)) return false;
            string norm = "{" + g.ToString().ToUpperInvariant() + "}";
            return string.Equals(norm, clsid.Trim().ToUpperInvariant(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
