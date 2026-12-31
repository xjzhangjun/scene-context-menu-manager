using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public class StaticVerbEditor
    {
        private readonly RegistryClient _registry;
        private readonly BackupStore _backup;
        private readonly SettingsStore _store;
        private readonly DiagnosticsLogger _logger;

        public StaticVerbEditor(RegistryClient registry, BackupStore backup, SettingsStore store, DiagnosticsLogger logger)
        {
            _registry = registry;
            _backup = backup;
            _store = store;
            _logger = logger;
        }

        public bool CanEdit(MenuItemInfo item, out string reason)
        {
            reason = "";
            if (item == null) { reason = "菜单项为空"; return false; }
            if (item.SourceKind != MenuSourceKind.StaticVerb)
            {
                reason = "只有注册表静态菜单项可以安全编辑名称、图标和命令；Shell 扩展/系统项请使用禁用或恢复功能";
                return false;
            }
            string path = RegistryClient.NormalizePath(item.RegistryPath ?? "");
            if (path.Length == 0 || !path.StartsWith(AppConstants.HkcuClasses + "\\", StringComparison.OrdinalIgnoreCase))
            {
                reason = "该静态项不在当前用户可写范围";
                return false;
            }
            if (!_registry.IsWriteAllowed(path))
            {
                reason = "注册表路径不在允许写入范围";
                return false;
            }
            if (HasDelegateExecute(path))
            {
                reason = "该静态项由 COM 委托执行（DelegateExecute），直接修改名称/命令不安全，仅支持禁用/恢复";
                return false;
            }
            if (string.IsNullOrEmpty(item.VerbName))
            {
                reason = "未识别菜单项 verb，无法编辑";
                return false;
            }
            if (string.IsNullOrEmpty(item.Command))
            {
                reason = "该静态项没有可编辑的 command 命令";
                return false;
            }
            return true;
        }

        private bool HasDelegateExecute(string hkcuPath)
        {
            try
            {
                if (_registry.GetValue(hkcuPath, "DelegateExecute") != null) return true;
                if (_registry.GetValue(hkcuPath + "\\command", "DelegateExecute") != null) return true;
            }
            catch { }
            // 可能是只存在于 HKLM 的项，检查 HKLM 对应键
            try
            {
                string classKey = StaticVerbFootprint.GetClassKeyFromPath(hkcuPath);
                string verb = StaticVerbFootprint.GetVerbNameFromPath(hkcuPath);
                if (classKey.Length > 0 && verb.Length > 0)
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Classes\\" + classKey + "\\shell\\" + verb, false))
                    {
                        if (k != null)
                        {
                            if (k.GetValue("DelegateExecute", null) != null) return true;
                            using (RegistryKey ck = k.OpenSubKey("command", false))
                            {
                                if (ck != null && ck.GetValue("DelegateExecute", null) != null) return true;
                            }
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public OpResult SaveEdit(MenuItemInfo item, string newName, string newIcon, string newCommand)
        {
            string reason;
            if (!CanEdit(item, out reason)) return OpResult.Fail("NOT_EDITABLE", reason);
            string name = (newName ?? "").Trim();
            if (name.Length == 0) return OpResult.Fail("NAME_EMPTY", "菜单显示名称不能为空");
            if (name.Length > 60) return OpResult.Fail("NAME_TOO_LONG", "菜单显示名称不能超过 60 个字符");
            string cmd = (newCommand ?? "").Trim();
            if (cmd.Length == 0) return OpResult.Fail("COMMAND_EMPTY", "命令行不能为空");
            if (cmd.Length > 1024) return OpResult.Fail("COMMAND_TOO_LONG", "命令行不能超过 1024 个字符");
            string icon = (newIcon ?? "").Trim().Trim('"');
            if (icon.Length > 0)
            {
                // 允许 "文件,索引" 形式；纯文件路径时校验文件存在
                string iconFile = icon;
                int comma = icon.LastIndexOf(',');
                if (comma > 0)
                {
                    int idx;
                    if (int.TryParse(icon.Substring(comma + 1).Trim(), out idx)) iconFile = icon.Substring(0, comma).Trim();
                }
                if (!iconFile.StartsWith("@", StringComparison.Ordinal) && !File.Exists(iconFile))
                    return OpResult.Fail("ICON_NOT_FOUND", "图标文件不存在：" + iconFile);
            }

            string path = RegistryClient.NormalizePath(item.RegistryPath);
            BackupRecord backup = _backup.CreateBackup("edit-static-verb", new string[] { path },
                "编辑静态菜单项 " + item.Text + "（" + item.VerbName + "）");
            try
            {
                MirrorHklmIfNeeded(item, path);
                OpResult r = _registry.EnsureKey(path);
                if (!r.Ok) return Rollback(backup, r);
                r = _registry.SetValue(path, "MUIVerb", name, RegistryValueKind.String);
                if (!r.Ok) return Rollback(backup, r);
                r = _registry.SetValue(path, "", name, RegistryValueKind.String);
                if (!r.Ok) return Rollback(backup, r);
                if (icon.Length > 0)
                {
                    string iconSpec = icon.IndexOf(',') >= 0 || icon.StartsWith("@", StringComparison.Ordinal)
                        ? icon : ("\"" + icon + "\",0");
                    r = _registry.SetValue(path, "Icon", iconSpec, RegistryValueKind.String);
                    if (!r.Ok) return Rollback(backup, r);
                }
                else
                {
                    r = _registry.DeleteValue(path, "Icon");
                    if (!r.Ok) return Rollback(backup, r);
                }
                string cmdKey = path + "\\command";
                r = _registry.EnsureKey(cmdKey);
                if (!r.Ok) return Rollback(backup, r);
                r = _registry.SetValue(cmdKey, "", cmd, RegistryValueKind.String);
                if (!r.Ok) return Rollback(backup, r);

                string verifyName = _registry.GetValue(path, "MUIVerb") ?? "";
                string verifyCmd = _registry.GetValue(cmdKey, "") ?? "";
                if (!string.Equals(verifyName, name, StringComparison.Ordinal)
                    || !string.Equals(verifyCmd, cmd, StringComparison.Ordinal))
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "写入后校验失败，已自动还原");
                }

                UndoRecord undo = new UndoRecord();
                undo.Id = "UNDO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
                undo.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                undo.Kind = "static-edit";
                undo.Description = "编辑静态菜单项「" + item.Text + "」";
                undo.BackupId = backup.BackupId;
                _store.SaveUndo(undo);
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                _logger.Info("已编辑静态菜单项：" + item.Text + " -> " + name + " | " + path + " | 备份=" + backup.BackupId);
                OpResult ok = OpResult.Success("OK", "已保存菜单项修改：" + name);
                ok.Detail = backup.BackupId;
                return ok;
            }
            catch (Exception ex)
            {
                _backup.RestoreBackup(backup.BackupId, false);
                return OpResult.Fail("EDIT_FAILED", "编辑失败，已自动还原：" + ex.Message);
            }
        }

        /// <summary>仅替换静态菜单项的 command 命令行（保留名称、图标等），用于失效项重新指向。</summary>
        public OpResult SaveCommandOnly(MenuItemInfo item, string newCommand)
        {
            string reason;
            if (!CanEdit(item, out reason)) return OpResult.Fail("NOT_EDITABLE", reason);
            string cmd = (newCommand ?? "").Trim();
            if (cmd.Length == 0) return OpResult.Fail("COMMAND_EMPTY", "命令行不能为空");
            if (cmd.Length > 1024) return OpResult.Fail("COMMAND_TOO_LONG", "命令行不能超过 1024 个字符");
            string path = RegistryClient.NormalizePath(item.RegistryPath);
            BackupRecord backup = _backup.CreateBackup("invalid-repair-static", new string[] { path },
                "重新指向静态菜单项 " + item.Text + "（" + item.VerbName + "）");
            try
            {
                MirrorHklmIfNeeded(item, path);
                string cmdKey = path + "\\command";
                OpResult r = _registry.EnsureKey(cmdKey);
                if (!r.Ok) return Rollback(backup, r);
                r = _registry.EnsureKey(path);
                if (!r.Ok) return Rollback(backup, r);
                r = _registry.SetValue(cmdKey, "", cmd, RegistryValueKind.String);
                if (!r.Ok) return Rollback(backup, r);
                string verifyCmd = _registry.GetValue(cmdKey, "") ?? "";
                if (!string.Equals(verifyCmd, cmd, StringComparison.Ordinal))
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "写入后校验失败，已自动还原");
                }
                UndoRecord undo = new UndoRecord();
                undo.Id = "UNDO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
                undo.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                undo.Kind = "invalid-repair";
                undo.Description = "重新指向静态菜单项「" + item.Text + "」";
                undo.BackupId = backup.BackupId;
                _store.SaveUndo(undo);
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                _logger.Info("已重新指向静态菜单项：" + item.Text + " | " + cmd + " | 备份=" + backup.BackupId);
                OpResult ok = OpResult.Success("OK", "已更新菜单项命令并保留原名称/图标");
                ok.Detail = backup.BackupId;
                return ok;
            }
            catch (Exception ex)
            {
                _backup.RestoreBackup(backup.BackupId, false);
                return OpResult.Fail("REPAIR_FAILED", "重新指向失败，已自动还原：" + ex.Message);
            }
        }

        private OpResult Rollback(BackupRecord backup, OpResult original)
        {
            _backup.RestoreBackup(backup.BackupId, false);
            return OpResult.Fail(original.Code, original.Message + "（已自动还原）");
        }

        private void MirrorHklmIfNeeded(MenuItemInfo item, string hkcuPath)
        {
            if (_registry.KeyExists(hkcuPath)) return;
            try
            {
                string classKey = StaticVerbFootprint.GetClassKeyFromPath(hkcuPath);
                string verb = StaticVerbFootprint.GetVerbNameFromPath(hkcuPath);
                if (classKey.Length == 0 || verb.Length == 0) return;
                using (RegistryKey src = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Classes\\" + classKey + "\\shell\\" + verb, false))
                {
                    if (src == null) return;
                    _registry.EnsureKey(hkcuPath);
                    string[] names = src.GetValueNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        try
                        {
                            object val = src.GetValue(names[i], null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                            RegistryValueKind kind = src.GetValueKind(names[i]);
                            if (kind == RegistryValueKind.Binary || kind == RegistryValueKind.None) continue;
                            _registry.SetValue(hkcuPath, names[i], Convert.ToString(val ?? ""), kind);
                        }
                        catch { }
                    }
                    using (RegistryKey srcCmd = src.OpenSubKey("command", false))
                    {
                        if (srcCmd != null)
                        {
                            string dstCmd = hkcuPath + "\\command";
                            _registry.EnsureKey(dstCmd);
                            string[] cn = srcCmd.GetValueNames();
                            for (int i = 0; i < cn.Length; i++)
                            {
                                try
                                {
                                    object val = srcCmd.GetValue(cn[i], null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                                    RegistryValueKind kind = srcCmd.GetValueKind(cn[i]);
                                    if (kind == RegistryValueKind.Binary || kind == RegistryValueKind.None) continue;
                                    _registry.SetValue(dstCmd, cn[i], Convert.ToString(val ?? ""), kind);
                                }
                                catch { }
                            }
                        }
                    }
                }
            }
            catch { }
        }
    }
}
