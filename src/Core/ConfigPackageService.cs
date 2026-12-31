using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ContextMenuEditor
{
    public class ConfigPackageService
    {
        private readonly AppBootstrap _app;
        private readonly JavaScriptSerializer _json;

        public ConfigPackageService(AppBootstrap app)
        {
            _app = app;
            _json = new JavaScriptSerializer();
            _json.MaxJsonLength = 16 * 1024 * 1024;
        }

        public OpResult Export(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return OpResult.Fail("PATH_EMPTY", "导出路径为空");
            try
            {
                ConfigPackage pkg = new ConfigPackage();
                pkg.ExportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                pkg.SourceMachine = Environment.MachineName;
                List<BlockRule> rules = _app.SettingsStore.LoadBlocked();
                for (int i = 0; i < rules.Count; i++)
                {
                    if (rules[i] != null && rules[i].State == "active") pkg.BlockedRules.Add(rules[i]);
                }
                pkg.AddedItems = _app.SettingsStore.LoadAdded();
                pkg.NewMenuRules = _app.SettingsStore.LoadNewMenuRules();
                string json = _json.Serialize(pkg);
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(filePath, json, new UTF8Encoding(false));
                _app.Logger.Info("已导出规则包：" + filePath + " | 禁用=" + pkg.BlockedRules.Count + " 自建=" + pkg.AddedItems.Count + " 新建禁用=" + pkg.NewMenuRules.Count);
                OpResult ok = OpResult.Success("OK", "已导出规则包：禁用规则 " + pkg.BlockedRules.Count + " 条、自建菜单项 "
                    + pkg.AddedItems.Count + " 条、新建菜单禁用 " + pkg.NewMenuRules.Count + " 条");
                ok.Detail = filePath;
                return ok;
            }
            catch (Exception ex)
            {
                return OpResult.Fail("EXPORT_FAILED", "导出规则包失败：" + ex.Message);
            }
        }

        public OpResult Import(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return OpResult.Fail("FILE_NOT_FOUND", "规则包文件不存在：" + filePath);
            try
            {
                string json = File.ReadAllText(filePath, Encoding.UTF8);
                ConfigPackage pkg = _json.Deserialize<ConfigPackage>(json);
                if (pkg == null) return OpResult.Fail("PARSE_FAILED", "规则包内容为空或格式不正确");
                int blockedOk = 0, blockedSkip = 0;
                int addedOk = 0, addedSkip = 0, addedFail = 0;
                int newOk = 0, newSkip = 0, newFail = 0;
                List<string> notes = new List<string>();

                MenuItemBlocker blocker = new MenuItemBlocker(_app.Registry, _app.BackupStore, _app.SettingsStore, _app.Logger);
                List<BlockRule> active = blocker.GetActiveRules();
                if (pkg.BlockedRules != null)
                {
                    for (int i = 0; i < pkg.BlockedRules.Count; i++)
                    {
                        BlockRule r = pkg.BlockedRules[i];
                        if (r == null || string.IsNullOrEmpty(r.SourceType)) continue;
                        if (FindSameRule(active, r) != null) { blockedSkip++; continue; }
                        MenuItemInfo item = new MenuItemInfo();
                        item.Text = string.IsNullOrEmpty(r.DisplayName) ? (r.VerbName ?? r.Clsid ?? "导入项") : r.DisplayName;
                        item.NormalizedText = MenuEnumerator.NormalizeText(item.Text);
                        if (r.SourceType == "ShellExtension") item.SourceKind = MenuSourceKind.ShellExtension;
                        else if (r.SourceType == "SystemItem") item.SourceKind = MenuSourceKind.System;
                        else item.SourceKind = MenuSourceKind.StaticVerb;
                        item.IsSystem = r.SourceType == "SystemItem";
                        item.Clsid = r.Clsid ?? "";
                        item.HandlerKey = r.HandlerKey ?? "";
                        item.RegistryPath = r.RegistryPath ?? "";
                        item.VerbName = r.VerbName ?? "";
                        item.CommandFingerprint = r.CommandFingerprint ?? "";
                        item.IsLocked = false;
                        ContextInfo dummy = new ContextInfo();
                        dummy.Type = ContextType.File;
                        dummy.Path = "C:\\";
                        OpResult br = blocker.Block(item, dummy, null);
                        if (br.Ok)
                        {
                            blockedOk++;
                            active = blocker.GetActiveRules();
                        }
                        else
                        {
                            blockedSkip++;
                            if (notes.Count < 12) notes.Add("禁用规则跳过[" + item.Text + "]：" + br.Message);
                        }
                    }
                }

                MenuItemAdder adder = new MenuItemAdder(_app.Registry, _app.BackupStore, _app.SettingsStore, _app.Logger);
                if (pkg.AddedItems != null)
                {
                    for (int i = 0; i < pkg.AddedItems.Count; i++)
                    {
                        AddedItem a = pkg.AddedItems[i];
                        if (a == null) continue;
                        if (string.IsNullOrEmpty(a.ExePath) || !File.Exists(a.ExePath))
                        {
                            addedSkip++;
                            if (notes.Count < 16) notes.Add("自建项跳过[" + (a.DisplayName ?? "") + "]：目标程序不存在 " + (a.ExePath ?? ""));
                            continue;
                        }
                        AddedItem input = new AddedItem();
                        input.DisplayName = a.DisplayName ?? "";
                        input.ExePath = a.ExePath;
                        input.Arguments = a.Arguments ?? "\"%1\"";
                        input.IconPath = (!string.IsNullOrEmpty(a.IconPath) && File.Exists(a.IconPath)) ? a.IconPath : "";
                        input.Position = a.Position ?? "Bottom";
                        input.ShiftOnly = a.ShiftOnly;
                        input.SeparatorBefore = a.SeparatorBefore;
                        input.GroupName = a.GroupName ?? "";
                        List<string> scopes = new List<string>();
                        ContextInfo ctx = new ContextInfo();
                        if (a.Locations != null && a.Locations.Count > 0)
                        {
                            for (int j = 0; j < a.Locations.Count; j++)
                            {
                                if (a.Locations[j] == null || string.IsNullOrEmpty(a.Locations[j].Scope)) continue;
                                string sc = a.Locations[j].Scope;
                                if (!scopes.Contains(sc)) scopes.Add(sc);
                                if (sc == "currentExt") ctx.Extension = ExtractExtFromPath(a.Locations[j].RegistryPath);
                            }
                        }
                        if (scopes.Count == 0 && !string.IsNullOrEmpty(a.Scope)) scopes.Add(a.Scope);
                        if (ctx.Extension.Length == 0) ctx.Extension = ".txt";
                        ctx.Type = scopes.Contains("currentExt") ? ContextType.File : ContextType.Folder;
                        ctx.Path = "C:\\";
                        if (scopes.Count == 0) { addedSkip++; continue; }
                        OpResult ar = adder.Save(input, scopes, ctx, true);
                        if (ar.Ok) addedOk++;
                        else
                        {
                            addedFail++;
                            if (notes.Count < 20) notes.Add("自建项失败[" + input.DisplayName + "]：" + ar.Message);
                        }
                    }
                }

                NewMenuManager nm = new NewMenuManager(_app.Registry, _app.BackupStore, _app.SettingsStore, _app.Logger);
                if (pkg.NewMenuRules != null)
                {
                    for (int i = 0; i < pkg.NewMenuRules.Count; i++)
                    {
                        NewMenuRule nr = pkg.NewMenuRules[i];
                        if (nr == null || string.IsNullOrEmpty(nr.ClassName)) continue;
                        List<NewMenuRule> existing = nm.GetRules();
                        bool exists = false;
                        for (int j = 0; j < existing.Count; j++)
                            if (string.Equals(existing[j].ClassName, nr.ClassName, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                        if (exists) { newSkip++; continue; }
                        OpResult rr = nm.DisableByClass(nr.ClassName, nr.DisplayName, nr.SourceHive);
                        if (rr.Ok) newOk++;
                        else { newFail++; if (notes.Count < 24) notes.Add("新建菜单跳过[" + nr.DisplayName + "]：" + rr.Message); }
                    }
                }

                string summary = "导入完成：禁用规则 成功 " + blockedOk + " / 已存在 " + blockedSkip
                    + "；自建项 成功 " + addedOk + " / 跳过 " + addedSkip + " / 失败 " + addedFail
                    + "；新建菜单禁用 成功 " + newOk + " / 已存在 " + newSkip + " / 失败 " + newFail;
                _app.Logger.Info("规则包导入：" + summary + (notes.Count > 0 ? " | " + string.Join("；", notes.ToArray()) : ""));
                OpResult ok = OpResult.Success("OK", summary);
                ok.Detail = notes.Count > 0 ? string.Join("\r\n", notes.ToArray()) : "";
                return ok;
            }
            catch (Exception ex)
            {
                return OpResult.Fail("IMPORT_FAILED", "导入规则包失败：" + ex.Message);
            }
        }

        private static BlockRule FindSameRule(List<BlockRule> active, BlockRule r)
        {
            for (int i = 0; i < active.Count; i++)
            {
                BlockRule a = active[i];
                if (a == null) continue;
                if (!string.Equals(a.SourceType, r.SourceType, StringComparison.OrdinalIgnoreCase)) continue;
                if (r.SourceType == "ShellExtension")
                {
                    if (string.Equals(a.Clsid, r.Clsid, StringComparison.OrdinalIgnoreCase)) return a;
                }
                else
                {
                    if (string.Equals(a.TargetIdentity, r.TargetIdentity, StringComparison.OrdinalIgnoreCase)) return a;
                    if (string.Equals(a.VerbName, r.VerbName, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(a.CommandFingerprint, r.CommandFingerprint, StringComparison.OrdinalIgnoreCase)) return a;
                }
            }
            return null;
        }

        private static string ExtractExtFromPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            const string marker = "\\SystemFileAssociations\\";
            int idx = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return "";
            string rest = path.Substring(idx + marker.Length);
            int slash = rest.IndexOf('\\');
            if (slash > 0) rest = rest.Substring(0, slash);
            return rest.StartsWith(".", StringComparison.Ordinal) ? rest : "";
        }
    }
}
