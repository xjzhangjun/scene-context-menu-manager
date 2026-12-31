using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public class MenuItemAdder
    {
        private readonly RegistryClient _registry;
        private readonly BackupStore _backup;
        private readonly SettingsStore _store;
        private readonly DiagnosticsLogger _logger;

        public MenuItemAdder(RegistryClient registry, BackupStore backup, SettingsStore store, DiagnosticsLogger logger)
        {
            _registry = registry;
            _backup = backup;
            _store = store;
            _logger = logger;
        }

        public List<AddedItem> GetItems()
        {
            return _store.LoadAdded();
        }

        public static string ScopeDisplay(string scope)
        {
            switch (scope)
            {
                case "allFiles": return "所有文件 (*)";
                case "currentExt": return "当前文件扩展名";
                case "currentFolder": return "所有文件夹 (Directory)";
                case "folderBackground": return "文件夹空白处";
                case "desktopBackground": return "桌面空白处";
                case "driveRoot": return "所有磁盘根目录 (Drive)";
                case "thisPc": return "此电脑图标 (CLSID)";
                case "lnkFile": return "快捷方式 (.lnk)";
                case "exeFile": return "可执行程序 (.exe)";
                case "recycleBin": return "回收站图标 (CLSID)";
                default: return string.IsNullOrEmpty(scope) ? "所有文件 (*)" : scope;
            }
        }

        public static string BuildShellRoot(string scope, ContextInfo ctx)
        {
            if (scope == "currentExt")
            {
                if (ctx == null || ctx.Type != ContextType.File || string.IsNullOrEmpty(ctx.Extension))
                    return "";
                return AppConstants.HkcuClasses + "\\SystemFileAssociations\\" + ctx.Extension + "\\shell";
            }
            if (scope == "currentFolder") return AppConstants.HkcuClasses + "\\Directory\\shell";
            if (scope == "folderBackground") return AppConstants.HkcuClasses + "\\Directory\\Background\\shell";
            if (scope == "desktopBackground") return AppConstants.HkcuClasses + "\\DesktopBackground\\shell";
            if (scope == "driveRoot") return AppConstants.HkcuClasses + "\\Drive\\shell";
            if (scope == "thisPc") return AppConstants.HkcuClasses + "\\" + AppConstants.ThisPcClassKey + "\\shell";
            if (scope == "lnkFile") return AppConstants.HkcuClasses + "\\lnkfile\\shell";
            if (scope == "exeFile") return AppConstants.HkcuClasses + "\\exefile\\shell";
            if (scope == "recycleBin") return AppConstants.HkcuClasses + "\\" + AppConstants.RecycleBinClassKey + "\\shell";
            return AppConstants.HkcuClasses + "\\*\\shell";
        }

        public static string GroupVerbName(string groupName)
        {
            string g = (groupName ?? "").Trim();
            if (g.Length == 0) return "";
            uint hash = 2166136261u;
            for (int i = 0; i < g.Length; i++)
            {
                hash ^= g[i];
                hash *= 16777619u;
            }
            return "ContextMenuEditor.Group." + hash.ToString("X8");
        }

        public static string GroupParentPath(string itemPath)
        {
            if (string.IsNullOrEmpty(itemPath)) return "";
            string marker = "\\ExtendedSubCommandsKey\\shell\\";
            int idx = itemPath.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return "";
            return itemPath.Substring(0, idx);
        }

        public static string BuildItemPath(string scope, string id, ContextInfo ctx, string groupName)
        {
            string shellRoot = BuildShellRoot(scope, ctx);
            if (shellRoot.Length == 0) return "";
            string gv = GroupVerbName(groupName);
            if (gv.Length == 0)
                return shellRoot + "\\" + AppConstants.AddPrefix + id;
            return shellRoot + "\\" + gv + "\\ExtendedSubCommandsKey\\shell\\" + AppConstants.AddPrefix + id;
        }

        public static string LocationScopesDisplay(AddedItem item)
        {
            if (item == null) return "";
            List<string> parts = new List<string>();
            if (item.Locations != null && item.Locations.Count > 0)
            {
                for (int i = 0; i < item.Locations.Count; i++)
                {
                    AddedLocation loc = item.Locations[i];
                    if (loc == null) continue;
                    string d = ScopeDisplay(loc.Scope);
                    if (!parts.Contains(d)) parts.Add(d);
                }
            }
            else if (!string.IsNullOrEmpty(item.Scope))
            {
                parts.Add(ScopeDisplay(item.Scope));
            }
            return string.Join("、", parts.ToArray());
        }

        public string BuildRegistryPath(string scope, string id, ContextInfo ctx)
        {
            return BuildItemPath(scope, id, ctx, "");
        }

        public OpResult Save(AddedItem input, string scope, ContextInfo ctx, bool isNew)
        {
            List<string> scopes = new List<string>();
            if (!string.IsNullOrEmpty(scope)) scopes.Add(scope);
            return Save(input, scopes, ctx, isNew);
        }

        public OpResult Save(AddedItem input, IList<string> scopes, ContextInfo ctx, bool isNew)
        {
            if (input == null) return OpResult.Fail("ARG_NULL", "菜单项为空");
            string name = (input.DisplayName ?? "").Trim();
            if (name.Length == 0) return OpResult.Fail("NAME_EMPTY", "菜单显示名称不能为空");
            if (name.Length > 60) return OpResult.Fail("NAME_TOO_LONG", "菜单显示名称不能超过 60 个字符");
            string exe = (input.ExePath ?? "").Trim().Trim('"');
            if (exe.Length == 0) return OpResult.Fail("EXE_EMPTY", "请选择要调用的程序");
            if (!File.Exists(exe)) return OpResult.Fail("EXE_NOT_FOUND", "程序路径不存在：" + exe);
            if (!string.Equals(Path.GetExtension(exe), ".exe", StringComparison.OrdinalIgnoreCase))
                return OpResult.Fail("EXE_INVALID", "只允许选择 .exe 程序");
            string icon = (input.IconPath ?? "").Trim().Trim('"');
            if (icon.Length > 0 && !File.Exists(icon))
                return OpResult.Fail("ICON_NOT_FOUND", "图标文件不存在：" + icon);
            string args = input.Arguments ?? "";
            string position = input.Position == "Top" ? "Top" : "Bottom";
            string groupName = (input.GroupName ?? "").Trim();
            if (groupName.Length > 40) return OpResult.Fail("GROUP_TOO_LONG", "子菜单名称不能超过 40 个字符");

            List<string> useScopes = new List<string>();
            if (scopes != null)
            {
                for (int i = 0; i < scopes.Count; i++)
                {
                    string s = (scopes[i] ?? "").Trim();
                    if (s.Length == 0) continue;
                    if (!useScopes.Contains(s)) useScopes.Add(s);
                }
            }
            if (useScopes.Count == 0)
            {
                string fallbackScope = string.IsNullOrEmpty(input.Scope) ? "allFiles" : input.Scope;
                useScopes.Add(fallbackScope);
            }

            string id;
            string oldRegistryPath = "";
            List<AddedLocation> oldLocations = new List<AddedLocation>();
            if (isNew)
            {
                id = "ADD-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            }
            else
            {
                id = string.IsNullOrEmpty(input.Id) ? "" : input.Id;
                if (id.Length == 0) return OpResult.Fail("ID_EMPTY", "缺少菜单项编号");
                oldRegistryPath = input.RegistryPath ?? "";
                if (input.Locations != null && input.Locations.Count > 0)
                {
                    for (int i = 0; i < input.Locations.Count; i++)
                    {
                        AddedLocation loc = input.Locations[i];
                        if (loc == null || string.IsNullOrEmpty(loc.RegistryPath)) continue;
                        AddedLocation copy = new AddedLocation();
                        copy.Scope = loc.Scope ?? "";
                        copy.RegistryPath = RegistryClient.NormalizePath(loc.RegistryPath);
                        oldLocations.Add(copy);
                    }
                }
                else if (!string.IsNullOrEmpty(oldRegistryPath))
                {
                    AddedLocation old = new AddedLocation();
                    old.Scope = string.IsNullOrEmpty(input.Scope) ? "allFiles" : input.Scope;
                    old.RegistryPath = RegistryClient.NormalizePath(oldRegistryPath);
                    oldLocations.Add(old);
                }
            }

            List<AddedItem> itemsBefore = _store.LoadAdded();
            AddedItem previousAdded = null;
            if (!isNew)
            {
                for (int i = 0; i < itemsBefore.Count; i++)
                {
                    if (string.Equals(itemsBefore[i].Id, id, StringComparison.OrdinalIgnoreCase)) { previousAdded = itemsBefore[i]; break; }
                }
            }

            List<AddedLocation> newLocations = new List<AddedLocation>();
            List<string> newGroupParents = new List<string>();
            for (int i = 0; i < useScopes.Count; i++)
            {
                string scope = useScopes[i];
                string path = BuildItemPath(scope, id, ctx, groupName);
                if (string.IsNullOrEmpty(path))
                    return OpResult.Fail("SCOPE_INVALID", "当前对象不支持所选作用范围：" + ScopeDisplay(scope));
                bool dup = false;
                for (int j = 0; j < newLocations.Count; j++)
                {
                    if (string.Equals(newLocations[j].RegistryPath, path, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                }
                if (dup) continue;
                AddedLocation nl = new AddedLocation();
                nl.Scope = scope;
                nl.RegistryPath = path;
                newLocations.Add(nl);
                AddUnique(newGroupParents, GroupParentPath(path));
            }
            if (newLocations.Count == 0)
                return OpResult.Fail("NO_SCOPES", "请至少选择一个作用范围");

            List<string> backupKeys = new List<string>();
            for (int i = 0; i < newGroupParents.Count; i++) AddUnique(backupKeys, newGroupParents[i]);
            for (int i = 0; i < newLocations.Count; i++) AddUnique(backupKeys, newLocations[i].RegistryPath);
            for (int i = 0; i < oldLocations.Count; i++) AddUnique(backupKeys, oldLocations[i].RegistryPath);
            for (int i = 0; i < oldLocations.Count; i++) AddUnique(backupKeys, GroupParentPath(oldLocations[i].RegistryPath));
            if (!string.IsNullOrEmpty(oldRegistryPath))
            {
                AddUnique(backupKeys, oldRegistryPath);
                AddUnique(backupKeys, GroupParentPath(oldRegistryPath));
            }

            BackupRecord backup = _backup.CreateBackup(isNew ? "add-menu-item" : "edit-menu-item", backupKeys,
                (isNew ? "新增" : "编辑") + "菜单项：" + name + " -> " + newLocations.Count.ToString() + " 个位置");

            // 子菜单父键（ExtendedSubCommandsKey 级联菜单）
            for (int i = 0; i < newGroupParents.Count; i++)
            {
                string parent = newGroupParents[i];
                OpResult pr = WriteGroupParent(parent, groupName, position);
                if (!pr.Ok)
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return pr;
                }
                if (!_registry.KeyExists(parent))
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "子菜单父键写入后校验失败，已回滚：" + parent);
                }
            }

            for (int i = 0; i < newLocations.Count; i++)
            {
                OpResult wr = WriteItemKey(newLocations[i].RegistryPath, name, exe, args, icon, position,
                    input.ShiftOnly, input.SeparatorBefore);
                if (!wr.Ok)
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return wr;
                }
                if (!_registry.KeyExists(newLocations[i].RegistryPath))
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "写入后校验失败，已回滚：" + newLocations[i].RegistryPath);
                }
            }

            for (int i = 0; i < oldLocations.Count; i++)
            {
                string oldPath = oldLocations[i].RegistryPath;
                bool stillUsed = false;
                for (int j = 0; j < newLocations.Count; j++)
                {
                    if (string.Equals(newLocations[j].RegistryPath, oldPath, StringComparison.OrdinalIgnoreCase)) { stillUsed = true; break; }
                }
                if (stillUsed) continue;
                if (!_registry.IsWriteAllowed(oldPath))
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("OLD_PATH_DENIED", "旧注册表路径不在允许删除范围：" + oldPath);
                }
                if (_registry.KeyExists(oldPath))
                {
                    OpResult dr = _registry.DeleteTree(oldPath);
                    if (!dr.Ok)
                    {
                        _backup.RestoreBackup(backup.BackupId, false);
                        return OpResult.Fail(dr.Code, "旧菜单项删除失败，已回滚：" + dr.Message);
                    }
                    if (_registry.KeyExists(oldPath))
                    {
                        _backup.RestoreBackup(backup.BackupId, false);
                        return OpResult.Fail("VERIFY_FAILED", "旧菜单项删除后校验仍存在，已回滚");
                    }
                }
                string oldParent = GroupParentPath(oldPath);
                if (oldParent.Length > 0 && !ContainsString(newGroupParents, oldParent) && IsGroupParentEmpty(oldParent))
                {
                    try { _registry.DeleteTree(oldParent); } catch { }
                }
            }

            List<AddedItem> items = itemsBefore;
            AddedItem stored = new AddedItem();
            stored.Id = id;
            stored.DisplayName = name;
            stored.ExePath = exe;
            stored.Arguments = args;
            stored.IconPath = icon;
            stored.Scope = newLocations[0].Scope;
            stored.RegistryPath = newLocations[0].RegistryPath;
            stored.Position = position;
            stored.CreatedAt = isNew ? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") : (input.CreatedAt ?? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            stored.ContextText = input.ContextText ?? "";
            stored.Locations = newLocations;
            stored.ShiftOnly = input.ShiftOnly;
            stored.SeparatorBefore = input.SeparatorBefore;
            stored.GroupName = groupName;

            bool replaced = false;
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    items[i] = stored;
                    replaced = true;
                    break;
                }
            }
            if (!replaced) items.Add(stored);
            _store.SaveAdded(items);

            UndoRecord undo = new UndoRecord();
            undo.Id = "UNDO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            undo.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            undo.Kind = "added-save";
            undo.Description = (isNew ? "新增" : "编辑") + "自建菜单项「" + name + "」";
            undo.BackupId = backup.BackupId;
            undo.AddedId = id;
            undo.PreviousAdded = previousAdded;
            _store.SaveUndo(undo);

            NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            _logger.Info((isNew ? "已新增" : "已编辑") + "菜单项：" + name + " | 位置数=" + newLocations.Count
                + " | 场景=" + LocationScopesDisplay(stored) + " | 备份=" + backup.BackupId);

            OpResult ok = OpResult.Success("OK", (isNew ? "已添加：" : "已保存：") + name
                + "（覆盖 " + newLocations.Count.ToString() + " 个右键场景）");
            ok.Detail = backup.BackupId;
            ok.ItemId = id;
            return ok;
        }

        private static bool ContainsString(List<string> list, string value)
        {
            if (list == null || string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], value, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private bool IsGroupParentEmpty(string parent)
        {
            if (string.IsNullOrEmpty(parent)) return false;
            try
            {
                string leafShell = parent + "\\ExtendedSubCommandsKey\\shell";
                string[] subs = _registry.GetSubKeyNames(leafShell);
                return subs == null || subs.Length == 0;
            }
            catch { return false; }
        }

        private OpResult WriteGroupParent(string parentPath, string groupName, string position)
        {
            OpResult r = _registry.EnsureKey(parentPath);
            if (!r.Ok) return r;
            r = _registry.SetValue(parentPath, "", groupName, RegistryValueKind.String);
            if (!r.Ok) return r;
            r = _registry.SetValue(parentPath, "MUIVerb", groupName, RegistryValueKind.String);
            if (!r.Ok) return r;
            r = _registry.SetValue(parentPath, "Position", position, RegistryValueKind.String);
            if (!r.Ok) return r;
            r = _registry.EnsureKey(parentPath + "\\ExtendedSubCommandsKey\\shell");
            return r;
        }

        private static void AddUnique(List<string> list, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], value, StringComparison.OrdinalIgnoreCase)) return;
            list.Add(value);
        }

        private List<string> ResolveItemPaths(AddedItem item)
        {
            List<string> paths = new List<string>();
            if (item == null) return paths;
            if (item.Locations != null && item.Locations.Count > 0)
            {
                for (int i = 0; i < item.Locations.Count; i++)
                {
                    AddedLocation loc = item.Locations[i];
                    if (loc == null) continue;
                    string p = RegistryClient.NormalizePath(loc.RegistryPath ?? "");
                    AddUnique(paths, p);
                }
            }
            if (!string.IsNullOrEmpty(item.RegistryPath)) AddUnique(paths, RegistryClient.NormalizePath(item.RegistryPath));
            return paths;
        }

        private OpResult WriteItemKey(string keyPath, string name, string exe, string args, string icon, string position,
            bool shiftOnly, bool separatorBefore)
        {
            OpResult r = _registry.EnsureKey(keyPath);
            if (!r.Ok) return r;
            r = _registry.SetValue(keyPath, "", name, RegistryValueKind.String);
            if (!r.Ok) return r;
            string iconValue = icon.Length > 0 ? "\"" + icon + "\",0" : "\"" + exe + "\",0";
            r = _registry.SetValue(keyPath, "Icon", iconValue, RegistryValueKind.String);
            if (!r.Ok) return r;
            r = _registry.SetValue(keyPath, "Position", position, RegistryValueKind.String);
            if (!r.Ok) return r;
            if (shiftOnly)
            {
                r = _registry.SetValue(keyPath, "Extended", "", RegistryValueKind.String);
                if (!r.Ok) return r;
            }
            else
            {
                _registry.DeleteValue(keyPath, "Extended");
            }
            string cmdKey = keyPath + "\\command";
            r = _registry.EnsureKey(cmdKey);
            if (!r.Ok) return r;
            string command = "\"" + exe + "\"" + (string.IsNullOrEmpty(args) ? "" : " " + args);
            r = _registry.SetValue(cmdKey, "", command, RegistryValueKind.String);
            if (!r.Ok) return r;
            if (separatorBefore)
            {
                r = _registry.SetValue(keyPath, "CommandFlags", "32", RegistryValueKind.DWord);
                if (!r.Ok) return r;
            }
            else
            {
                _registry.DeleteValue(keyPath, "CommandFlags");
            }

            string verifyName = _registry.GetValue(keyPath, "") ?? "";
            if (!string.Equals(verifyName, name, StringComparison.Ordinal))
                return OpResult.Fail("VERIFY_FAILED", "写入菜单项后名称校验失败：" + keyPath);
            string verifyCmd = _registry.GetValue(cmdKey, "") ?? "";
            if (verifyCmd.IndexOf(exe, StringComparison.OrdinalIgnoreCase) < 0)
                return OpResult.Fail("VERIFY_FAILED", "写入菜单项后命令校验失败：" + keyPath);
            if (shiftOnly && _registry.GetValue(keyPath, "Extended") == null)
                return OpResult.Fail("VERIFY_FAILED", "写入 Shift 限定标记后校验失败：" + keyPath);
            if (separatorBefore && _registry.GetValue(keyPath, "CommandFlags") == null)
                return OpResult.Fail("VERIFY_FAILED", "写入分隔符标记后校验失败：" + keyPath);
            return OpResult.Success("OK", "菜单项写入成功");
        }

        public OpResult Remove(string id)
        {
            List<AddedItem> items = _store.LoadAdded();
            AddedItem target = null;
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].Id, id, StringComparison.OrdinalIgnoreCase)) { target = items[i]; break; }
            }
            if (target == null) return OpResult.Fail("ITEM_NOT_FOUND", "找不到自建菜单项：" + id);
            List<string> paths = ResolveItemPaths(target);
            if (paths.Count == 0) return OpResult.Fail("NO_PATHS", "该自建菜单项没有注册表位置");
            for (int i = 0; i < paths.Count; i++)
            {
                if (!_registry.IsWriteAllowed(paths[i]))
                    return OpResult.Fail("REG_PATH_DENIED", "路径不在允许删除范围：" + paths[i]);
            }

            List<string> backupKeys = new List<string>(paths);
            for (int i = 0; i < paths.Count; i++) AddUnique(backupKeys, GroupParentPath(paths[i]));
            BackupRecord backup = _backup.CreateBackup("remove-menu-item", backupKeys, "删除自建菜单项：" + target.DisplayName
                + "（" + paths.Count.ToString() + " 个位置）");
            for (int i = 0; i < paths.Count; i++)
            {
                OpResult dr = _registry.DeleteTree(paths[i]);
                if (!dr.Ok)
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail(dr.Code, "删除失败，已回滚：" + dr.Message);
                }
                if (_registry.KeyExists(paths[i]))
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "删除后校验仍存在，已回滚：" + paths[i]);
                }
            }
            for (int i = 0; i < paths.Count; i++)
            {
                string gp = GroupParentPath(paths[i]);
                if (gp.Length > 0 && IsGroupParentEmpty(gp))
                {
                    try { _registry.DeleteTree(gp); } catch { }
                }
            }
            items.Remove(target);
            _store.SaveAdded(items);

            UndoRecord undo = new UndoRecord();
            undo.Id = "UNDO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            undo.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            undo.Kind = "added-remove";
            undo.Description = "删除自建菜单项「" + target.DisplayName + "」";
            undo.BackupId = backup.BackupId;
            undo.AddedId = target.Id;
            undo.PreviousAdded = target;
            _store.SaveUndo(undo);

            NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            _logger.Info("已删除自建菜单项：" + target.DisplayName + " | 位置数=" + paths.Count + " | 备份=" + backup.BackupId);
            OpResult ok = OpResult.Success("OK", "已删除：" + target.DisplayName + "（清理 " + paths.Count.ToString() + " 个右键场景）");
            ok.Detail = backup.BackupId;
            ok.ItemId = target.Id;
            return ok;
        }
    }
}
