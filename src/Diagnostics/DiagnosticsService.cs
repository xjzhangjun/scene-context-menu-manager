using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ContextMenuEditor
{
    public class DiagnosticsService
    {
        private readonly AppBootstrap _app;
        private readonly ShellVerbRegistrar _registrar;
        private readonly MenuItemAdder _adder;

        public DiagnosticsService(AppBootstrap app, ShellVerbRegistrar registrar, MenuItemAdder adder)
        {
            _app = app;
            _registrar = registrar;
            _adder = adder;
        }

        public DiagReport Run()
        {
            DiagReport report = new DiagReport();
            report.GeneratedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

            // 1. 程序目录与数据目录
            DiagItem dataItem = new DiagItem();
            dataItem.Name = "数据目录可写";
            dataItem.Status = "OK";
            dataItem.Detail = _app.DataDir;
            try
            {
                string probe = Path.Combine(_app.DataDir, ".diag_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
            }
            catch (Exception ex)
            {
                dataItem.Status = "ERROR";
                dataItem.Detail = _app.DataDir + " | " + ex.Message;
                report.HasError = true;
            }
            report.Items.Add(dataItem);

            // 2. 程序路径
            DiagItem exeItem = new DiagItem();
            exeItem.Name = "当前 EXE";
            exeItem.Status = File.Exists(_app.ExePath) ? "OK" : "ERROR";
            exeItem.Detail = _app.ExePath;
            if (!File.Exists(_app.ExePath)) report.HasError = true;
            report.Items.Add(exeItem);

            // 3. 六类入口
            List<SceneStatus> statuses = _registrar.GetAllStatuses();
            for (int i = 0; i < statuses.Count; i++)
            {
                SceneStatus st = statuses[i];
                DiagItem it = new DiagItem();
                it.Name = "右键入口 - " + st.Scene.Title;
                if (st.Complete)
                {
                    it.Status = "OK";
                    it.Detail = "已写入并指向当前程序："
                        + (string.IsNullOrEmpty(st.Scene.EntryKeyPath) ? st.ActualCommand : st.Scene.EntryKeyPath);
                }
                else if (st.KeyExists)
                {
                    it.Status = "WARN";
                    it.Detail = "入口存在但配置不完整或指向旧路径。实际命令：" + st.ActualCommand;
                }
                else
                {
                    it.Status = "INFO";
                    it.Detail = "未安装（这是未执行“安装到右键菜单”时的正常状态）";
                }
                report.Items.Add(it);
            }

            // 4. 屏蔽记录与注册表一致性
            List<BlockRule> rules = _app.SettingsStore.LoadBlocked();
            int activeCount = 0;
            for (int i = 0; i < rules.Count; i++)
            {
                BlockRule r = rules[i];
                if (r == null || r.State != "active") continue;
                activeCount++;
                DiagItem it = new DiagItem();
                it.Name = "屏蔽项 - " + r.DisplayName;
                bool ok = false;
                if (r.SourceType == "ShellExtension")
                {
                    ok = _app.Registry.GetValue(AppConstants.BlockedKeyPath, r.Clsid) != null;
                    it.Detail = "CLSID=" + r.Clsid + " | " + (ok ? "Blocked 值存在" : "Blocked 值缺失");
                }
                else if (r.SourceType == "StaticVerb")
                {
                    List<string> paths = new List<string>();
                    if (r.Locations != null && r.Locations.Count > 0)
                    {
                        for (int j = 0; j < r.Locations.Count; j++)
                        {
                            if (r.Locations[j] != null && !string.IsNullOrEmpty(r.Locations[j].RegistryPath))
                                paths.Add(RegistryClient.NormalizePath(r.Locations[j].RegistryPath));
                        }
                    }
                    else if (!string.IsNullOrEmpty(r.RegistryPath))
                    {
                        paths.Add(RegistryClient.NormalizePath(r.RegistryPath));
                    }
                    int present = 0;
                    List<string> missing = new List<string>();
                    for (int j = 0; j < paths.Count; j++)
                    {
                        if (_app.Registry.GetValue(paths[j], "LegacyDisable") != null) present++;
                        else missing.Add(paths[j]);
                    }
                    ok = paths.Count > 0 && missing.Count == 0;
                    string scopeSummary = (r.Locations != null && r.Locations.Count > 0)
                        ? StaticVerbFootprint.FormatScopeSummary(r.Locations) : "旧单点规则";
                    it.Detail = "覆盖 " + paths.Count.ToString() + " 处（" + scopeSummary + "）：" + present.ToString()
                        + " 处存在" + (missing.Count > 0 ? "，" + missing.Count.ToString() + " 处缺失：" + string.Join("; ", missing.ToArray()) : "");
                }
                else if (r.SourceType == "SystemItem")
                {
                    SystemMenuPolicyEntry pol = SystemMenuPolicy.FindByKey(r.VerbName);
                    if (pol == null)
                    {
                        ok = false;
                        it.Detail = "系统项策略标识未识别：" + (r.VerbName ?? "");
                    }
                    else if (pol.Mechanism == SystemMenuPolicy.MechanismBlockClsid)
                    {
                        ok = _app.Registry.GetValue(AppConstants.BlockedKeyPath, r.Clsid) != null;
                        it.Detail = "方式=" + SystemMenuPolicy.MechanismLabel(pol.Mechanism) + " | CLSID=" + r.Clsid
                            + " | " + (ok ? "Blocked 值存在" : "Blocked 值缺失");
                    }
                    else if (pol.Mechanism == SystemMenuPolicy.MechanismNegateHandler)
                    {
                        string v = _app.Registry.GetValue(r.RegistryPath, "");
                        ok = !string.IsNullOrEmpty(v) && v.Trim().StartsWith("-", StringComparison.Ordinal);
                        it.Detail = "方式=" + SystemMenuPolicy.MechanismLabel(pol.Mechanism) + " | 键=" + r.RegistryPath
                            + " | 当前默认值=" + (v ?? "（空）") + (ok ? " | 负 CLSID 覆盖存在" : " | 负 CLSID 覆盖缺失");
                    }
                    else if (pol.Mechanism == SystemMenuPolicy.MechanismPolicyDword)
                    {
                        string v = _app.Registry.GetValue(SystemMenuPolicy.PolicyExplorerKeyPath, pol.ValueName);
                        ok = v == "1";
                        it.Detail = "方式=" + SystemMenuPolicy.MechanismLabel(pol.Mechanism) + " | " + pol.ValueName + "="
                            + (v ?? "（未设置）") + (ok ? " | 已生效" : " | 策略值缺失");
                    }
                    else
                    {
                        ok = false;
                        it.Detail = "未支持的系统项隐藏方式：" + pol.Mechanism;
                    }
                }
                it.Status = ok ? "OK" : "ERROR";
                if (!ok) report.HasError = true;
                report.Items.Add(it);
            }
            if (activeCount == 0)
            {
                DiagItem none = new DiagItem();
                none.Name = "屏蔽列表";
                none.Status = "OK";
                none.Detail = "当前没有已屏蔽项";
                report.Items.Add(none);
            }

            // 5. Blocked 注册表中存在但本地没有记录的值
            Dictionary<string, string> blockedValues = _app.Registry.GetValues(AppConstants.BlockedKeyPath, false);
            List<string> orphan = new List<string>();
            foreach (KeyValuePair<string, string> kv in blockedValues)
            {
                Guid g;
                if (!Guid.TryParse(kv.Key, out g)) continue;
                string norm = "{" + g.ToString().ToUpperInvariant() + "}";
                bool found = false;
                for (int i = 0; i < rules.Count; i++)
                {
                    if (rules[i].State == "active" && string.Equals(rules[i].Clsid, norm, StringComparison.OrdinalIgnoreCase))
                    {
                        found = true;
                        break;
                    }
                }
                if (!found) orphan.Add(norm);
            }
            if (orphan.Count > 0)
            {
                DiagItem orphanItem = new DiagItem();
                orphanItem.Name = "Blocked 注册表孤立值";
                orphanItem.Status = "WARN";
                orphanItem.Detail = "发现 " + orphan.Count + " 个其他工具或手工写入的屏蔽值（本程序不会自动删除）：" + string.Join(", ", orphan.ToArray());
                report.Items.Add(orphanItem);
            }

            // 6. 自建菜单项注册表一致性
            List<AddedItem> added = _adder.GetItems();
            for (int i = 0; i < added.Count; i++)
            {
                AddedItem a = added[i];
                List<string> paths = new List<string>();
                if (a.Locations != null && a.Locations.Count > 0)
                {
                    for (int j = 0; j < a.Locations.Count; j++)
                    {
                        if (a.Locations[j] != null && !string.IsNullOrEmpty(a.Locations[j].RegistryPath))
                            paths.Add(RegistryClient.NormalizePath(a.Locations[j].RegistryPath));
                    }
                }
                if (paths.Count == 0 && !string.IsNullOrEmpty(a.RegistryPath))
                    paths.Add(RegistryClient.NormalizePath(a.RegistryPath));
                int present = 0;
                List<string> missing = new List<string>();
                for (int j = 0; j < paths.Count; j++)
                {
                    if (_app.Registry.KeyExists(paths[j])) present++;
                    else missing.Add(paths[j]);
                }
                bool exists = paths.Count > 0 && missing.Count == 0;
                DiagItem it = new DiagItem();
                it.Name = "自建菜单项 - " + a.DisplayName;
                it.Status = exists ? "OK" : "ERROR";
                it.Detail = "覆盖 " + paths.Count.ToString() + " 处（" + MenuItemAdder.LocationScopesDisplay(a) + "）："
                    + present.ToString() + " 处键存在"
                    + (missing.Count > 0 ? "，" + missing.Count.ToString() + " 处缺失：" + string.Join("; ", missing.ToArray()) : "");
                if (!exists) report.HasError = true;
                report.Items.Add(it);
            }

            List<DiagItem> conflictItems = ConflictDetector.Run(_app);
            for (int i = 0; i < conflictItems.Count; i++) report.Items.Add(conflictItems[i]);

            // 7. 备份数量
            List<BackupRecord> backups = _app.BackupStore.ListBackups();
            DiagItem b = new DiagItem();
            b.Name = "备份";
            b.Status = "OK";
            b.Detail = "共 " + backups.Count + " 份备份，目录：" + _app.BackupStore.BackupDir;
            report.Items.Add(b);

            return report;
        }
    }
}
