using System;
using System.Collections.Generic;

namespace ContextMenuEditor
{
    public class MenuItemBlocker
    {
        private readonly RegistryClient _registry;
        private readonly BackupStore _backup;
        private readonly SettingsStore _store;
        private readonly DiagnosticsLogger _logger;

        public MenuItemBlocker(RegistryClient registry, BackupStore backup, SettingsStore store, DiagnosticsLogger logger)
        {
            _registry = registry;
            _backup = backup;
            _store = store;
            _logger = logger;
        }

        public List<BlockRule> GetActiveRules()
        {
            List<BlockRule> all = _store.LoadBlocked();
            List<BlockRule> active = new List<BlockRule>();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].State == "active") active.Add(all[i]);
            }
            return active;
        }

        public List<BlockLocation> PreviewStaticLocations(MenuItemInfo item)
        {
            return StaticVerbFootprint.FindStaticLocations(item, _logger);
        }

        public OpResult UpgradeLegacyRules()
        {
            List<BlockRule> rules = _store.LoadBlocked();
            bool changed = false;
            int upgraded = 0;
            int addedLocations = 0;
            for (int i = 0; i < rules.Count; i++)
            {
                BlockRule r = rules[i];
                if (r == null || r.State != "active" || r.SourceType != "StaticVerb") continue;
                string verb, fp, display, command;
                if (!StaticVerbFootprint.TryReadLegacyIdentity(r.RegistryPath, out verb, out fp, out display, out command))
                    continue;

                if (r.Locations != null && r.Locations.Count > 0)
                {
                    bool metaChanged = false;
                    if (string.IsNullOrEmpty(r.VerbName)) { r.VerbName = verb; metaChanged = true; }
                    if (string.IsNullOrEmpty(r.CommandFingerprint)) { r.CommandFingerprint = fp; metaChanged = true; }
                    if (string.IsNullOrEmpty(r.TargetIdentity)) { r.TargetIdentity = verb + "|" + fp; metaChanged = true; }
                    if (r.BackupIds == null) { r.BackupIds = new List<string>(); metaChanged = true; }
                    if (!string.IsNullOrEmpty(r.BackupId) && !r.BackupIds.Contains(r.BackupId))
                    {
                        r.BackupIds.Add(r.BackupId);
                        metaChanged = true;
                    }
                    if (metaChanged) changed = true;
                    continue;
                }

                string fallback = RegistryClient.NormalizePath(r.RegistryPath);
                string useText = string.IsNullOrEmpty(display) ? r.DisplayName : display;
                List<BlockLocation> found = StaticVerbFootprint.FindStaticLocations(verb, fp, useText, fallback, _logger);
                List<BlockLocation> locs = new List<BlockLocation>();
                List<string> backupIds = new List<string>();
                if (!string.IsNullOrEmpty(r.BackupId)) backupIds.Add(r.BackupId);
                bool originalIncluded = false;

                for (int j = 0; j < found.Count; j++)
                {
                    BlockLocation loc = found[j];
                    string path = RegistryClient.NormalizePath(loc.RegistryPath);
                    if (string.IsNullOrEmpty(path) || !_registry.IsWriteAllowed(path)) continue;
                    loc.RegistryPath = path;
                    if (string.Equals(path, fallback, StringComparison.OrdinalIgnoreCase))
                    {
                        loc.Applied = true;
                        locs.Add(loc);
                        originalIncluded = true;
                        continue;
                    }
                    if (_registry.GetValue(path, "LegacyDisable") != null)
                    {
                        loc.Applied = false;
                        locs.Add(loc);
                        continue;
                    }
                    BackupRecord backup = _backup.CreateBackup("block-static-verb", new string[] { path },
                        "升级为全局屏蔽 " + verb + " @ " + loc.Scope);
                    OpResult wr = _registry.SetValue(path, "LegacyDisable", "", Microsoft.Win32.RegistryValueKind.String);
                    if (!wr.Ok)
                    {
                        _logger.Warn("升级全局屏蔽时写入失败：" + path + "；" + wr.Message);
                        continue;
                    }
                    if (_registry.GetValue(path, "LegacyDisable") == null)
                    {
                        _backup.RestoreBackup(backup.BackupId, false);
                        _logger.Warn("升级全局屏蔽时校验失败并已回滚：" + path);
                        continue;
                    }
                    loc.Applied = true;
                    locs.Add(loc);
                    backupIds.Add(backup.BackupId);
                    addedLocations++;
                }

                if (!originalIncluded)
                {
                    BlockLocation fb = new BlockLocation();
                    fb.RegistryPath = fallback;
                    fb.ClassKey = StaticVerbFootprint.GetClassKeyFromPath(fallback);
                    fb.Scope = StaticVerbFootprint.ScopeLabel(fb.ClassKey);
                    fb.SourceHive = "HKCU";
                    fb.Applied = true;
                    locs.Insert(0, fb);
                }

                r.Locations = locs;
                r.BackupIds = backupIds;
                r.VerbName = verb;
                r.CommandFingerprint = fp;
                r.TargetIdentity = verb + "|" + fp;
                string oldNote = r.Note ?? "";
                if (oldNote.IndexOf("身份级全局屏蔽", StringComparison.Ordinal) < 0)
                    r.Note = oldNote + "；已升级为身份级全局屏蔽（覆盖 " + locs.Count + " 处）";
                changed = true;
                upgraded++;
            }

            // 同一身份的历史规则合并为一条，确保覆盖全部注册点且列表不重复
            int mergedRules = 0;
            List<BlockRule> mergedList = new List<BlockRule>();
            Dictionary<string, BlockRule> byIdentity = new Dictionary<string, BlockRule>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rules.Count; i++)
            {
                BlockRule r = rules[i];
                if (r == null) continue;
                if (r.State != "active" || r.SourceType != "StaticVerb" || string.IsNullOrEmpty(r.TargetIdentity))
                {
                    mergedList.Add(r);
                    continue;
                }
                BlockRule canon;
                if (!byIdentity.TryGetValue(r.TargetIdentity, out canon))
                {
                    byIdentity[r.TargetIdentity] = r;
                    mergedList.Add(r);
                    continue;
                }
                if (canon.Locations == null) canon.Locations = new List<BlockLocation>();
                if (r.Locations != null)
                {
                    for (int j = 0; j < r.Locations.Count; j++)
                    {
                        BlockLocation loc = r.Locations[j];
                        if (loc == null) continue;
                        string path = RegistryClient.NormalizePath(loc.RegistryPath ?? "");
                        bool exists = false;
                        for (int k = 0; k < canon.Locations.Count; k++)
                        {
                            if (canon.Locations[k] != null && string.Equals(
                                RegistryClient.NormalizePath(canon.Locations[k].RegistryPath), path, StringComparison.OrdinalIgnoreCase))
                            {
                                exists = true;
                                if (loc.Applied && !canon.Locations[k].Applied) canon.Locations[k].Applied = true;
                                break;
                            }
                        }
                        if (!exists && path.Length > 0) canon.Locations.Add(loc);
                    }
                }
                if (canon.BackupIds == null) canon.BackupIds = new List<string>();
                if (!string.IsNullOrEmpty(r.BackupId) && !canon.BackupIds.Contains(r.BackupId))
                    canon.BackupIds.Add(r.BackupId);
                if (r.BackupIds != null)
                {
                    for (int j = 0; j < r.BackupIds.Count; j++)
                    {
                        if (!string.IsNullOrEmpty(r.BackupIds[j]) && !canon.BackupIds.Contains(r.BackupIds[j]))
                            canon.BackupIds.Add(r.BackupIds[j]);
                    }
                }
                if (string.IsNullOrEmpty(canon.BackupId) && !string.IsNullOrEmpty(r.BackupId)) canon.BackupId = r.BackupId;
                string oldNote = canon.Note ?? "";
                if (oldNote.IndexOf("已合并重复旧规则", StringComparison.Ordinal) < 0)
                    canon.Note = oldNote + "；已合并重复旧规则";
                mergedRules++;
                changed = true;
            }
            if (mergedRules > 0) rules = mergedList;

            if (changed) _store.SaveBlocked(rules);
            if (upgraded > 0 || mergedRules > 0)
            {
                _logger.Info("旧屏蔽规则升级完成：规则数=" + upgraded + " 新增注册点=" + addedLocations + " 合并重复规则=" + mergedRules);
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            }
            OpResult ok = OpResult.Success("OK", "升级完成");
            ok.Detail = upgraded.ToString() + "/" + addedLocations.ToString() + "/" + mergedRules.ToString();
            return ok;
        }

        public OpResult Block(MenuItemInfo item, ContextInfo context)
        {
            return Block(item, context, null);
        }

        public OpResult Block(MenuItemInfo item, ContextInfo context, IList<BlockLocation> presetLocations)
        {
            if (item == null) return OpResult.Fail("ARG_NULL", "菜单项为空");
            if (item.IsLocked)
                return OpResult.Fail("ITEM_LOCKED", string.IsNullOrEmpty(item.LockReason) ? "系统项或未归因项不可删除" : item.LockReason);

            if (item.SourceKind == MenuSourceKind.ShellExtension)
                return BlockExtension(item, context);
            if (item.SourceKind == MenuSourceKind.StaticVerb)
                return BlockStaticVerb(item, context, presetLocations);
            if (item.SourceKind == MenuSourceKind.System)
                return BlockSystemItem(item, context);
            return OpResult.Fail("UNSUPPORTED_SOURCE", "当前菜单项来源不支持自动删除");
        }

        private OpResult BlockSystemItem(MenuItemInfo item, ContextInfo context)
        {
            SystemMenuPolicyEntry pol = SystemMenuPolicy.Find(item.NormalizedText);
            if (pol == null)
                return OpResult.Fail("ITEM_LOCKED", "该 Windows 系统菜单项属于核心保护项，未开放隐藏：" + item.Text);
            List<BlockRule> rules = _store.LoadBlocked();
            string identity = "system:" + pol.KeyName;
            for (int i = 0; i < rules.Count; i++)
            {
                BlockRule r = rules[i];
                if (r != null && r.State == "active" && r.SourceType == "SystemItem"
                    && string.Equals(r.TargetIdentity, identity, StringComparison.OrdinalIgnoreCase))
                    return OpResult.Fail("ALREADY_BLOCKED", "该系统菜单项已被本工具隐藏");
            }

            string targetPath = SystemMenuPolicy.GetTargetRegistryPath(pol);
            if (!_registry.IsWriteAllowed(targetPath))
                return OpResult.Fail("REG_PATH_DENIED", "系统项隐藏目标路径不在允许写入范围：" + targetPath);

            string prevValue = "";
            if (pol.Mechanism == SystemMenuPolicy.MechanismBlockClsid)
            {
                if (_registry.GetValue(AppConstants.BlockedKeyPath, pol.Clsid) != null)
                    return OpResult.Fail("ALREADY_BLOCKED_BY_OTHER", "Shell Extensions\\Blocked 中已存在该 CLSID 的屏蔽值：" + pol.Clsid);
            }
            else if (pol.Mechanism == SystemMenuPolicy.MechanismPolicyDword)
            {
                string cur = _registry.GetValue(targetPath, pol.ValueName);
                if (cur == "1") return OpResult.Fail("ALREADY_BLOCKED_BY_OTHER", "当前用户策略值已经为 1：" + pol.ValueName);
                prevValue = cur == null ? "" : cur;
            }
            else if (pol.Mechanism == SystemMenuPolicy.MechanismNegateHandler)
            {
                string cur = _registry.GetValue(targetPath, "");
                if (!string.IsNullOrEmpty(cur) && cur.Trim().StartsWith("-", StringComparison.Ordinal))
                    return OpResult.Fail("ALREADY_BLOCKED_BY_OTHER", "当前用户已存在负 CLSID 覆盖值：" + targetPath);
            }

            BackupRecord backup = _backup.CreateBackup("block-system-item", new string[] { targetPath },
                "隐藏系统菜单项：" + pol.DisplayName + "（" + pol.Mechanism + "）");
            OpResult wr;
            if (pol.Mechanism == SystemMenuPolicy.MechanismNegateHandler)
            {
                wr = _registry.SetValue(targetPath, "", "-" + pol.Clsid, Microsoft.Win32.RegistryValueKind.String);
                if (!wr.Ok) return wr;
                string verify = _registry.GetValue(targetPath, "");
                if (!string.Equals((verify ?? "").Trim(), "-" + pol.Clsid, StringComparison.OrdinalIgnoreCase))
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "写入负 CLSID 覆盖值后校验失败，已回滚");
                }
            }
            else if (pol.Mechanism == SystemMenuPolicy.MechanismBlockClsid)
            {
                wr = _registry.SetValue(AppConstants.BlockedKeyPath, pol.Clsid, "", Microsoft.Win32.RegistryValueKind.String);
                if (!wr.Ok) return wr;
                if (_registry.GetValue(AppConstants.BlockedKeyPath, pol.Clsid) == null)
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "写入 Shell Extensions\\Blocked 后校验失败，已回滚");
                }
            }
            else if (pol.Mechanism == SystemMenuPolicy.MechanismPolicyDword)
            {
                wr = _registry.SetValue(targetPath, pol.ValueName, "1", Microsoft.Win32.RegistryValueKind.DWord);
                if (!wr.Ok) return wr;
                if (_registry.GetValue(targetPath, pol.ValueName) != "1")
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "写入策略值后校验失败，已回滚");
                }
            }
            else
            {
                _backup.RestoreBackup(backup.BackupId, false);
                return OpResult.Fail("UNSUPPORTED_SYSTEM_MECHANISM", "不支持的系统项隐藏方式：" + pol.Mechanism);
            }

            BlockRule rule = new BlockRule();
            rule.Id = "BLK-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            rule.DisplayName = string.IsNullOrEmpty(item.Text) ? pol.DisplayName : item.Text;
            rule.SourceType = "SystemItem";
            rule.Clsid = pol.Clsid ?? "";
            rule.HandlerKey = pol.HandlerSubKey ?? "";
            rule.RegistryPath = targetPath;
            rule.BlockedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            rule.State = "active";
            rule.TargetIdentity = identity;
            rule.VerbName = pol.KeyName;
            rule.CommandFingerprint = prevValue;
            rule.BackupId = backup.BackupId;
            rule.ContextText = context == null ? "" : context.DisplayTarget;
            rule.Note = "系统项分级保护：已隐藏【" + pol.DisplayName + "】；方式=" + SystemMenuPolicy.MechanismLabel(pol.Mechanism)
                + "；说明：" + pol.Note + "；副作用：" + pol.SideEffect + "；恢复时按记录原样还原。";
            rules = _store.LoadBlocked();
            rules.Add(rule);
            _store.SaveBlocked(rules);
            NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            _logger.Info("已隐藏系统菜单项：" + item.Text + " | 方式=" + pol.Mechanism + " | 目标=" + targetPath + " | 备份=" + backup.BackupId);
            OpResult ok = OpResult.Success("OK", "已隐藏系统菜单项：" + item.Text + "（仅当前用户可恢复）");
            ok.Detail = backup.BackupId;
            ok.ItemId = rule.Id;
            return ok;
        }

        private OpResult BlockExtension(MenuItemInfo item, ContextInfo context)
        {
            if (string.IsNullOrEmpty(item.Clsid)) return OpResult.Fail("CLSID_EMPTY", "缺少 Shell 扩展 CLSID");
            List<BlockRule> rules = _store.LoadBlocked();
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i].State == "active"
                    && string.Equals(rules[i].Clsid, item.Clsid, StringComparison.OrdinalIgnoreCase))
                    return OpResult.Fail("ALREADY_BLOCKED", "该 Shell 扩展已在屏蔽列表中");
            }

            BackupRecord backup = _backup.CreateBackup("block-extension",
                new string[] { AppConstants.BlockedKeyPath }, "屏蔽 Shell 扩展 " + item.Clsid);
            OpResult wr = _registry.SetValue(AppConstants.BlockedKeyPath, item.Clsid, "", Microsoft.Win32.RegistryValueKind.String);
            if (!wr.Ok) return wr;
            string verify = _registry.GetValue(AppConstants.BlockedKeyPath, item.Clsid);
            if (verify == null)
            {
                _backup.RestoreBackup(backup.BackupId, false);
                return OpResult.Fail("VERIFY_FAILED", "写入 Blocked 值后校验失败，已回滚");
            }

            BlockRule rule = new BlockRule();
            rule.Id = "BLK-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            rule.DisplayName = string.IsNullOrEmpty(item.Text) ? item.HandlerKey : item.Text;
            rule.SourceType = "ShellExtension";
            rule.Clsid = item.Clsid;
            rule.HandlerKey = item.HandlerKey ?? "";
            rule.RegistryPath = AppConstants.BlockedKeyPath;
            rule.BlockedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            rule.State = "active";
            rule.Note = "写入 HKCU Shell Extensions\\Blocked，CLSID=" + item.Clsid;
            rule.BackupId = backup.BackupId;
            rule.ContextText = context == null ? "" : context.DisplayTarget;
            rules.Add(rule);
            _store.SaveBlocked(rules);
            NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            _logger.Info("已永久屏蔽 Shell 扩展：" + item.Text + " | " + item.Clsid + " | 备份=" + backup.BackupId);
            OpResult ok = OpResult.Success("OK", "已永久屏蔽：" + item.Text);
            ok.Detail = backup.BackupId;
            ok.ItemId = rule.Id;
            return ok;
        }

        private OpResult BlockStaticVerb(MenuItemInfo item, ContextInfo context, IList<BlockLocation> presetLocations)
        {
            string fallback = RegistryClient.NormalizePath(item.RegistryPath ?? "");
            if (string.IsNullOrEmpty(fallback) || !fallback.StartsWith(AppConstants.HkcuClasses + "\\", StringComparison.OrdinalIgnoreCase))
                return OpResult.Fail("STATIC_NOT_WRITABLE", "静态菜单项不在当前用户可写范围内");
            if (!_registry.IsWriteAllowed(fallback))
                return OpResult.Fail("REG_PATH_DENIED", "注册表路径不在允许写入范围");

            string verb = item.VerbName;
            if (string.IsNullOrEmpty(verb)) verb = StaticVerbFootprint.GetVerbNameFromPath(fallback);
            string fp = item.CommandFingerprint;
            if (string.IsNullOrEmpty(fp)) fp = StaticVerbFootprint.ComputeCommandFingerprint(item.Command, "", item.Text);
            if (string.IsNullOrEmpty(verb))
                return OpResult.Fail("STATIC_IDENTITY_UNKNOWN", "无法识别该静态菜单项的身份");
            string identity = verb + "|" + fp;

            List<BlockRule> rules = _store.LoadBlocked();
            for (int i = 0; i < rules.Count; i++)
            {
                BlockRule r = rules[i];
                if (r == null || r.State != "active" || r.SourceType != "StaticVerb") continue;
                if (string.Equals(r.RegistryPath, fallback, StringComparison.OrdinalIgnoreCase))
                    return OpResult.Fail("ALREADY_BLOCKED", "该菜单项已全局屏蔽");
                if (!string.IsNullOrEmpty(r.TargetIdentity)
                    && string.Equals(r.TargetIdentity, identity, StringComparison.OrdinalIgnoreCase))
                    return OpResult.Fail("ALREADY_BLOCKED", "该菜单项身份已在全局屏蔽列表中");
                if (r.Locations != null)
                {
                    for (int j = 0; j < r.Locations.Count; j++)
                    {
                        if (r.Locations[j] != null && string.Equals(
                            RegistryClient.NormalizePath(r.Locations[j].RegistryPath), fallback, StringComparison.OrdinalIgnoreCase))
                            return OpResult.Fail("ALREADY_BLOCKED", "该菜单项注册点已在全局屏蔽列表中");
                    }
                }
            }

            List<BlockLocation> found = null;
            if (presetLocations != null && presetLocations.Count > 0)
            {
                found = new List<BlockLocation>();
                for (int i = 0; i < presetLocations.Count; i++)
                {
                    if (presetLocations[i] != null) found.Add(presetLocations[i]);
                }
            }
            else
            {
                found = StaticVerbFootprint.FindStaticLocations(verb, fp, item.Text, fallback, _logger);
            }

            List<BlockLocation> finalLocs = new List<BlockLocation>();
            List<string> backupIds = new List<string>();
            string primaryBackupId = "";
            bool fallbackHandled = false;

            for (int i = 0; i < found.Count; i++)
            {
                BlockLocation loc = found[i];
                string path = RegistryClient.NormalizePath(loc.RegistryPath ?? "");
                if (string.IsNullOrEmpty(path) || !_registry.IsWriteAllowed(path)) continue;
                bool dup = false;
                for (int j = 0; j < finalLocs.Count; j++)
                {
                    if (string.Equals(finalLocs[j].RegistryPath, path, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                }
                if (dup) continue;
                loc.RegistryPath = path;
                if (string.IsNullOrEmpty(loc.ClassKey)) loc.ClassKey = StaticVerbFootprint.GetClassKeyFromPath(path);
                if (string.IsNullOrEmpty(loc.Scope)) loc.Scope = StaticVerbFootprint.ScopeLabel(loc.ClassKey);
                bool isFallback = string.Equals(path, fallback, StringComparison.OrdinalIgnoreCase);
                if (isFallback) fallbackHandled = true;

                if (_registry.GetValue(path, "LegacyDisable") != null)
                {
                    loc.Applied = false;
                    finalLocs.Add(loc);
                    continue;
                }

                BackupRecord backup = _backup.CreateBackup("block-static-verb", new string[] { path },
                    "禁用静态菜单项 " + verb + " @ " + loc.Scope);
                OpResult wr = _registry.SetValue(path, "LegacyDisable", "", Microsoft.Win32.RegistryValueKind.String);
                if (!wr.Ok)
                {
                    if (isFallback) return wr;
                    _logger.Warn("写入注册点失败，已跳过：" + path + "；" + wr.Message);
                    continue;
                }
                if (_registry.GetValue(path, "LegacyDisable") == null)
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    if (isFallback) return OpResult.Fail("VERIFY_FAILED", "写入 LegacyDisable 后校验失败，已回滚");
                    _logger.Warn("写入注册点校验失败并已回滚：" + path);
                    continue;
                }
                loc.Applied = true;
                finalLocs.Add(loc);
                backupIds.Add(backup.BackupId);
                if (string.IsNullOrEmpty(primaryBackupId) || isFallback) primaryBackupId = backup.BackupId;
            }

            if (!fallbackHandled && finalLocs.Count == 0)
            {
                BlockLocation fb = new BlockLocation();
                fb.RegistryPath = fallback;
                fb.ClassKey = StaticVerbFootprint.GetClassKeyFromPath(fallback);
                fb.Scope = StaticVerbFootprint.ScopeLabel(fb.ClassKey);
                fb.SourceHive = "HKCU";
                fb.Applied = true;
                BackupRecord backup = _backup.CreateBackup("block-static-verb", new string[] { fallback },
                    "禁用静态菜单项 " + verb);
                OpResult wr = _registry.SetValue(fallback, "LegacyDisable", "", Microsoft.Win32.RegistryValueKind.String);
                if (!wr.Ok) return wr;
                if (_registry.GetValue(fallback, "LegacyDisable") == null)
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "写入 LegacyDisable 后校验失败，已回滚");
                }
                finalLocs.Add(fb);
                backupIds.Add(backup.BackupId);
                primaryBackupId = backup.BackupId;
            }
            if (finalLocs.Count == 0)
                return OpResult.Fail("NO_LOCATIONS", "未找到可写入的注册点，无法全局屏蔽");

            BlockRule rule = new BlockRule();
            rule.Id = "BLK-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            rule.DisplayName = item.Text;
            rule.SourceType = "StaticVerb";
            rule.RegistryPath = fallback;
            rule.BlockedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            rule.State = "active";
            rule.VerbName = verb;
            rule.CommandFingerprint = fp;
            rule.TargetIdentity = identity;
            rule.Locations = finalLocs;
            rule.BackupIds = backupIds;
            rule.BackupId = primaryBackupId;
            rule.ContextText = context == null ? "" : context.DisplayTarget;
            rule.Note = "身份级全局屏蔽：verb=" + verb + "；指纹=" + fp + "；覆盖 " + finalLocs.Count + " 处";
            rules.Add(rule);
            _store.SaveBlocked(rules);
            NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            string scopes = StaticVerbFootprint.FormatScopeSummary(finalLocs);
            _logger.Info("已全局禁用静态菜单项：" + item.Text + " | 身份=" + identity + " | 注册点=" + finalLocs.Count
                + " | 场景=" + scopes + " | 备份数=" + backupIds.Count);
            OpResult ok = OpResult.Success("OK", "已全局屏蔽：" + item.Text + "（覆盖 " + finalLocs.Count + " 个右键场景）");
            ok.Detail = primaryBackupId;
            ok.ItemId = rule.Id;
            return ok;
        }

        public OpResult Restore(string ruleId)
        {
            List<BlockRule> rules = _store.LoadBlocked();
            BlockRule target = null;
            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i].Id == ruleId) { target = rules[i]; break; }
            }
            if (target == null) return OpResult.Fail("RULE_NOT_FOUND", "找不到屏蔽记录：" + ruleId);

            if (target.SourceType == "ShellExtension")
            {
                BackupRecord backup = _backup.CreateBackup("restore-extension",
                    new string[] { AppConstants.BlockedKeyPath }, "恢复 Shell 扩展 " + target.Clsid);
                OpResult dr = _registry.DeleteValue(AppConstants.BlockedKeyPath, target.Clsid);
                if (!dr.Ok) return dr;
                if (_registry.GetValue(AppConstants.BlockedKeyPath, target.Clsid) != null)
                    return OpResult.Fail("VERIFY_FAILED", "删除 Blocked 值后校验仍存在");
            }
            else if (target.SourceType == "StaticVerb")
            {
                if (target.Locations != null && target.Locations.Count > 0)
                {
                    List<string> appliedPaths = new List<string>();
                    List<string> appliedBackupIds = new List<string>();
                    for (int i = 0; i < target.Locations.Count; i++)
                    {
                        BlockLocation loc = target.Locations[i];
                        if (loc == null || string.IsNullOrEmpty(loc.RegistryPath)) continue;
                        string path = RegistryClient.NormalizePath(loc.RegistryPath);
                        if (!_registry.IsWriteAllowed(path))
                            return OpResult.Fail("REG_PATH_DENIED", "路径不在允许写入范围：" + path);
                        if (loc.Applied)
                        {
                            appliedPaths.Add(path);
                        }
                    }
                    if (target.BackupIds != null)
                    {
                        for (int i = 0; i < target.BackupIds.Count; i++)
                        {
                            string bid = target.BackupIds[i];
                            if (!string.IsNullOrEmpty(bid) && !appliedBackupIds.Contains(bid)) appliedBackupIds.Add(bid);
                        }
                    }
                    if (!string.IsNullOrEmpty(target.BackupId) && !appliedBackupIds.Contains(target.BackupId))
                        appliedBackupIds.Add(target.BackupId);

                    if (appliedBackupIds.Count > 0)
                    {
                        for (int i = 0; i < appliedBackupIds.Count; i++)
                        {
                            OpResult rr = _backup.RestoreBackup(appliedBackupIds[i], false);
                            if (!rr.Ok) return rr;
                        }
                    }
                    else
                    {
                        for (int i = 0; i < appliedPaths.Count; i++)
                        {
                            OpResult dr = _registry.DeleteValue(appliedPaths[i], "LegacyDisable");
                            if (!dr.Ok) return dr;
                        }
                    }
                    for (int i = 0; i < appliedPaths.Count; i++)
                    {
                        if (_registry.GetValue(appliedPaths[i], "LegacyDisable") != null)
                            return OpResult.Fail("VERIFY_FAILED", "恢复后 LegacyDisable 仍存在：" + appliedPaths[i]);
                    }
                }
                else
                {
                    if (!_registry.IsWriteAllowed(target.RegistryPath))
                        return OpResult.Fail("REG_PATH_DENIED", "路径不在允许写入范围");
                    if (!string.IsNullOrEmpty(target.BackupId))
                    {
                        OpResult rr = _backup.RestoreBackup(target.BackupId, false);
                        if (!rr.Ok) return rr;
                        if (_registry.GetValue(target.RegistryPath, "LegacyDisable") != null)
                            return OpResult.Fail("VERIFY_FAILED", "还原备份后 LegacyDisable 仍存在");
                    }
                    else
                    {
                        BackupRecord backup = _backup.CreateBackup("restore-static-verb",
                            new string[] { target.RegistryPath }, "恢复静态菜单项 " + target.RegistryPath);
                        OpResult dr = _registry.DeleteValue(target.RegistryPath, "LegacyDisable");
                        if (!dr.Ok) return dr;
                        if (_registry.GetValue(target.RegistryPath, "LegacyDisable") != null)
                            return OpResult.Fail("VERIFY_FAILED", "删除 LegacyDisable 后校验仍存在");
                    }
                }
            }
            else if (target.SourceType == "SystemItem")
            {
                SystemMenuPolicyEntry pol = SystemMenuPolicy.FindByKey(target.VerbName);
                if (pol == null)
                {
                    if (!string.IsNullOrEmpty(target.BackupId))
                    {
                        OpResult rr = _backup.RestoreBackup(target.BackupId, false);
                        if (!rr.Ok) return rr;
                    }
                    else
                    {
                        return OpResult.Fail("RULE_BROKEN", "系统项规则缺少可还原的策略标识：" + target.DisplayName);
                    }
                }
                else if (pol.Mechanism == SystemMenuPolicy.MechanismBlockClsid)
                {
                    OpResult dr = _registry.DeleteValue(AppConstants.BlockedKeyPath, target.Clsid);
                    if (!dr.Ok) return dr;
                    if (_registry.GetValue(AppConstants.BlockedKeyPath, target.Clsid) != null)
                        return OpResult.Fail("VERIFY_FAILED", "删除系统扩展屏蔽值后校验仍存在");
                }
                else if (pol.Mechanism == SystemMenuPolicy.MechanismPolicyDword)
                {
                    string path = SystemMenuPolicy.PolicyExplorerKeyPath;
                    if (string.IsNullOrEmpty(target.CommandFingerprint))
                    {
                        OpResult dr = _registry.DeleteValue(path, pol.ValueName);
                        if (!dr.Ok) return dr;
                        if (_registry.GetValue(path, pol.ValueName) != null)
                            return OpResult.Fail("VERIFY_FAILED", "删除系统项策略值后校验仍存在");
                    }
                    else
                    {
                        OpResult sr = _registry.SetValue(path, pol.ValueName, target.CommandFingerprint, Microsoft.Win32.RegistryValueKind.DWord);
                        if (!sr.Ok) return sr;
                        if (_registry.GetValue(path, pol.ValueName) != target.CommandFingerprint)
                            return OpResult.Fail("VERIFY_FAILED", "还原系统项策略值后校验不一致");
                    }
                }
                else
                {
                    if (string.IsNullOrEmpty(target.BackupId))
                        return OpResult.Fail("UNDO_NO_BACKUP", "系统项隐藏记录缺少备份编号，无法还原");
                    OpResult rr = _backup.RestoreBackup(target.BackupId, false);
                    if (!rr.Ok) return rr;
                }
            }
            else
            {
                return OpResult.Fail("UNSUPPORTED_SOURCE", "不支持的屏蔽记录类型：" + target.SourceType);
            }

            rules.Remove(target);
            _store.SaveBlocked(rules);
            NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            _logger.Info("已恢复菜单项：" + target.DisplayName + " | 规则=" + target.Id
                + " | 注册点=" + (target.Locations == null ? 0 : target.Locations.Count));
            return OpResult.Success("OK", "已恢复：" + target.DisplayName);
        }
    }
}
