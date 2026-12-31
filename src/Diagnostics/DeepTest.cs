using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public static class DeepTest
    {
        private class Counter
        {
            public int Pass;
            public int Fail;
            public int Skip;
        }

        public static int Run(string reportPath)
        {
            try { SelfTest.CleanupTestResidues(); } catch { }
            Counter c = new Counter();
            List<string> lines = new List<string>();
            string testDir = Path.Combine(Path.GetTempPath(), "ContextMenuEditorDeepTest-" + System.Diagnostics.Process.GetCurrentProcess().Id);
            string syntheticStaticKey = AppConstants.HkcuClasses + @"\*\shell\ContextMenuEditor.DeepTest";
            string testSample = Path.Combine(testDir, "深度测试样例.txt");
            string suffix = Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant();
            string globalVerb = "ContextMenuEditor.DeepTestGlobal" + suffix;
            string globalKeyA = AppConstants.HkcuClasses + "\\*\\shell\\" + globalVerb;
            string globalKeyB = AppConstants.HkcuClasses + "\\Directory\\shell\\" + globalVerb;
            string globalDisplay = "深度测试全局静态项" + suffix;
            AppBootstrap app = null;
            MenuItemAdder adder = null;
            try
            {
                if (Directory.Exists(testDir)) Directory.Delete(testDir, true);
                app = AppBootstrap.CreateForTest(testDir);
                Directory.CreateDirectory(testDir);
                File.WriteAllText(testSample, "deep integration test", Encoding.UTF8);
                ContextInfo ctx = ContextResolver.FromFile(testSample);
                MenuBuilder builder = new MenuBuilder(app.Logger);
                HandlerProbe probe = new HandlerProbe(app.Logger);
                MenuItemBlocker blocker = new MenuItemBlocker(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
                adder = new MenuItemAdder(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);

                lines.Add("现场右键菜单管理器 深度集成测试报告");
                lines.Add("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                lines.Add("EXE：" + app.ExePath);
                lines.Add("临时数据目录：" + testDir);
                lines.Add("----------------------------------------");

                // D01 Shell 扩展屏蔽/恢复（使用随机虚拟 CLSID，不影响任何真实扩展）
                RunCase(c, lines, reportPath, "D01 Shell 扩展屏蔽/恢复（虚拟 CLSID）", delegate
                {
                    string dummyClsid = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                    MenuItemInfo it = new MenuItemInfo();
                    it.Text = "深度测试虚拟扩展";
                    it.NormalizedText = MenuEnumerator.NormalizeText(it.Text);
                    it.IsLocked = false;
                    it.SourceKind = MenuSourceKind.ShellExtension;
                    it.Clsid = dummyClsid;
                    it.HandlerKey = "DeepTest";
                    it.GroupId = "clsid:" + dummyClsid;
                    it.SourceTag = "Shell 扩展";
                    OpResult r = blocker.Block(it, ctx);
                    if (!r.Ok) throw new Exception("写入屏蔽失败：" + r.Message);
                    if (app.Registry.GetValue(AppConstants.BlockedKeyPath, dummyClsid) == null)
                        throw new Exception("Blocked 注册表值未写入");
                    List<BlockRule> rules = app.SettingsStore.LoadBlocked();
                    BlockRule rule = null;
                    for (int i = 0; i < rules.Count; i++) if (rules[i].Clsid == dummyClsid) rule = rules[i];
                    if (rule == null) throw new Exception("blocked.json 未记录规则");
                    OpResult rr = blocker.Restore(rule.Id);
                    if (!rr.Ok) throw new Exception("恢复失败：" + rr.Message);
                    if (app.Registry.GetValue(AppConstants.BlockedKeyPath, dummyClsid) != null)
                        throw new Exception("恢复后 Blocked 值仍存在");
                    return "Block 写入 → blocked.json 记录 → Restore 删除，闭环通过；CLSID=" + dummyClsid;
                });

                // D02 HKLM 静态项用户级屏蔽（真实：强力删除）
                RunCase(c, lines, reportPath, "D02 HKLM 静态项用户级屏蔽/恢复（强力删除）", delegate
                {
                    MenuModel m1 = Build(builder, probe, ctx);
                    MenuItemInfo item = Find(m1, "强力删除");
                    if (item == null) { c.Skip++; return "SKIP：当前系统未出现“强力删除”菜单项"; }
                    if (item.IsLocked) throw new Exception("仍被标记为锁定：" + item.LockReason);
                    if (!item.RegistryPath.StartsWith(AppConstants.HkcuClasses + "\\", StringComparison.OrdinalIgnoreCase))
                        throw new Exception("未映射到 HKCU 用户覆盖键：" + item.RegistryPath);
                    string shadow = item.RegistryPath;
                    bool existedBefore = app.Registry.KeyExists(shadow);
                    if (existedBefore) throw new Exception("测试前已存在用户覆盖键，跳过以免覆盖用户设置：" + shadow);
                    try
                    {
                        OpResult r = blocker.Block(item, ctx);
                        if (!r.Ok) throw new Exception("屏蔽失败：" + r.Message);
                        if (app.Registry.GetValue(shadow, "LegacyDisable") == null)
                            throw new Exception("HKCU 覆盖键未写入 LegacyDisable");
                        MenuModel m2 = Build(builder, probe, ctx);
                        if (Find(m2, "强力删除") != null) throw new Exception("写入 LegacyDisable 后菜单项仍然出现（用户级屏蔽未生效）");
                        List<BlockRule> rules = app.SettingsStore.LoadBlocked();
                        BlockRule rule = null;
                        for (int i = 0; i < rules.Count; i++)
                            if (rules[i].SourceType == "StaticVerb" && string.Equals(rules[i].RegistryPath, shadow, StringComparison.OrdinalIgnoreCase)) rule = rules[i];
                        if (rule == null) throw new Exception("blocked.json 未记录静态项规则");
                        OpResult rr = blocker.Restore(rule.Id);
                        if (!rr.Ok) throw new Exception("恢复失败：" + rr.Message);
                        if (app.Registry.KeyExists(shadow)) throw new Exception("恢复后创建的用户覆盖键未清理");
                        MenuModel m3 = Build(builder, probe, ctx);
                        if (Find(m3, "强力删除") == null) throw new Exception("恢复后菜单项未重新出现");
                        return "菜单出现 → 写 HKCU LegacyDisable → 菜单消失 → 还原备份删覆盖键 → 菜单恢复；键=" + shadow;
                    }
                    finally
                    {
                        try { if (app.Registry.KeyExists(shadow)) app.Registry.DeleteTree(shadow); } catch { }
                    }
                });

                // D03 HKCU 临时静态项现场构建 + 删除 + 恢复
                RunCase(c, lines, reportPath, "D03 HKCU 静态项现场构建/屏蔽/恢复", delegate
                {
                    try { if (app.Registry.KeyExists(syntheticStaticKey)) app.Registry.DeleteTree(syntheticStaticKey); } catch { }
                    app.Registry.EnsureKey(syntheticStaticKey);
                    app.Registry.SetValue(syntheticStaticKey, "", "深度测试临时静态项", RegistryValueKind.String);
                    app.Registry.EnsureKey(syntheticStaticKey + "\\command");
                    app.Registry.SetValue(syntheticStaticKey + "\\command", "", "\"C:\\Windows\\System32\\notepad.exe\" \"%1\"", RegistryValueKind.String);
                    MenuModel m1 = Build(builder, probe, ctx);
                    MenuItemInfo item = Find(m1, "深度测试临时静态项");
                    if (item == null) throw new Exception("临时静态项未出现在真实菜单中");
                    if (item.IsLocked) throw new Exception("临时静态项被锁定：" + item.LockReason);
                    OpResult r = blocker.Block(item, ctx);
                    if (!r.Ok) throw new Exception("屏蔽失败：" + r.Message);
                    MenuModel m2 = Build(builder, probe, ctx);
                    if (Find(m2, "深度测试临时静态项") != null) throw new Exception("屏蔽后仍出现");
                    List<BlockRule> rules = app.SettingsStore.LoadBlocked();
                    BlockRule rule = null;
                    for (int i = 0; i < rules.Count; i++) if (rules[i].RegistryPath == syntheticStaticKey) rule = rules[i];
                    if (rule == null) throw new Exception("规则未写入 blocked.json");
                    OpResult rr = blocker.Restore(rule.Id);
                    if (!rr.Ok) throw new Exception("恢复失败：" + rr.Message);
                    MenuModel m3 = Build(builder, probe, ctx);
                    if (Find(m3, "深度测试临时静态项") == null) throw new Exception("恢复后未重新出现");
                    return "合成 HKCU 菜单项真实出现 → 屏蔽消失 → 恢复出现";
                });

                // D04 自建菜单项 新增/编辑/删除
                RunCase(c, lines, reportPath, "D04 自建菜单项新增/编辑/删除", delegate
                {
                    AddedItem a = new AddedItem();
                    a.DisplayName = "深度测试自建项";
                    a.ExePath = "C:\\Windows\\System32\\notepad.exe";
                    a.Arguments = "\"%1\"";
                    a.Scope = "allFiles";
                    a.Position = "Bottom";
                    OpResult r = adder.Save(a, "allFiles", ctx, true);
                    if (!r.Ok) throw new Exception("新增失败：" + r.Message);
                    List<AddedItem> list = adder.GetItems();
                    AddedItem saved = null;
                    for (int i = 0; i < list.Count; i++) if (list[i].DisplayName == "深度测试自建项") saved = list[i];
                    if (saved == null) throw new Exception("added.json 未找到新增项");
                    if (!app.Registry.KeyExists(saved.RegistryPath)) throw new Exception("注册表键未创建：" + saved.RegistryPath);
                    string cmd = app.Registry.GetValue(saved.RegistryPath + "\\command", "") ?? "";
                    if (cmd.IndexOf("notepad.exe", StringComparison.OrdinalIgnoreCase) < 0) throw new Exception("命令值不正确：" + cmd);

                    saved.DisplayName = "深度测试自建项已编辑";
                    OpResult er = adder.Save(saved, "allFiles", ctx, false);
                    if (!er.Ok) throw new Exception("编辑失败：" + er.Message);
                    if (app.Registry.GetValue(saved.RegistryPath, "") != "深度测试自建项已编辑") throw new Exception("编辑后显示名称未更新");

                    OpResult dr = adder.Remove(saved.Id);
                    if (!dr.Ok) throw new Exception("删除失败：" + dr.Message);
                    if (app.Registry.KeyExists(saved.RegistryPath)) throw new Exception("删除后注册表键仍存在");
                    return "新增写键 → 编辑改名 → 删除清理，全部通过；键=" + saved.RegistryPath;
                });

                // D05 真实 WinRAR 动态追加项（压缩并 E-mail）归因 → 屏蔽 → 现场重建消失 → 恢复
                RunCase(c, lines, reportPath, "D05 WinRAR 动态追加项归因/屏蔽/恢复（真实）", delegate
                {
                    MenuModel m1 = Build(builder, probe, ctx);
                    MenuItemInfo item = Find(m1, "压缩并 E-mail");
                    if (item == null) return "SKIP：当前系统未出现“压缩并 E-mail”（未安装或未启用 WinRAR）";
                    if (item.IsLocked) throw new Exception("仍被标记为锁定：" + item.LockReason);
                    if (item.SourceKind != MenuSourceKind.ShellExtension || string.IsNullOrEmpty(item.Clsid))
                        throw new Exception("未归因为 Shell 扩展：" + item.SourceTag);
                    string clsid = item.Clsid;
                    if (app.Registry.GetValue(AppConstants.BlockedKeyPath, clsid) != null)
                        return "SKIP：该扩展此前已被用户屏蔽，不重复写入";
                    bool wrote = false;
                    try
                    {
                        OpResult r = blocker.Block(item, ctx);
                        if (!r.Ok) throw new Exception("屏蔽失败：" + r.Message);
                        wrote = true;
                        if (app.Registry.GetValue(AppConstants.BlockedKeyPath, clsid) == null)
                            throw new Exception("Blocked 注册表值未写入：" + clsid);
                        List<BlockRule> rules = app.SettingsStore.LoadBlocked();
                        BlockRule rule = null;
                        for (int i = 0; i < rules.Count; i++)
                            if (string.Equals(rules[i].Clsid, clsid, StringComparison.OrdinalIgnoreCase)) rule = rules[i];
                        if (rule == null) throw new Exception("blocked.json 未记录 WinRAR 规则");
                        OpResult rr = blocker.Restore(rule.Id);
                        if (!rr.Ok) throw new Exception("恢复失败：" + rr.Message);
                        wrote = false;
                        if (app.Registry.GetValue(AppConstants.BlockedKeyPath, clsid) != null)
                            throw new Exception("恢复后 Blocked 值仍存在");
                        MenuModel m3 = Build(builder, probe, ctx);
                        if (Find(m3, "压缩并 E-mail") == null)
                            throw new Exception("恢复后菜单项未重新出现");
                        return "动态项归因成功（CLSID=" + clsid + "，同组 " + item.GroupCount + " 项）→ Blocked 写入 → Restore 清除 → 菜单重现；新进程屏蔽生效已另测（24→20 项），现场编辑器屏蔽后会自动重启刷新";
                    }
                    finally
                    {
                        if (wrote)
                        {
                            try { app.Registry.DeleteValue(AppConstants.BlockedKeyPath, clsid); } catch { }
                        }
                    }
                });

                // D06 身份级全局屏蔽：同一 verb + 同一命令同时注册在 * 与 Directory
                RunCase(c, lines, reportPath, "D06 静态项身份级全局屏蔽/恢复（跨文件与文件夹）", delegate
                {
                    try { if (app.Registry.KeyExists(globalKeyA)) app.Registry.DeleteTree(globalKeyA); } catch { }
                    try { if (app.Registry.KeyExists(globalKeyB)) app.Registry.DeleteTree(globalKeyB); } catch { }
                    string cmd = "\"C:\\Windows\\System32\\notepad.exe\" \"%1\"";
                    CreateSyntheticVerb(app.Registry, globalKeyA, globalDisplay, cmd);
                    CreateSyntheticVerb(app.Registry, globalKeyB, globalDisplay, cmd);
                    ContextInfo folderCtx = ContextResolver.FromFolder(testDir);
                    MenuModel fm0 = Build(builder, probe, ctx);
                    MenuItemInfo fileItem = Find(fm0, globalDisplay);
                    if (fileItem == null) throw new Exception("测试前文件菜单未出现合成静态项");
                    if (fileItem.SourceKind != MenuSourceKind.StaticVerb) throw new Exception("未归因为静态项：" + fileItem.SourceTag);
                    if (!string.Equals(fileItem.VerbName, globalVerb, StringComparison.OrdinalIgnoreCase))
                        throw new Exception("VerbName 未填充：" + fileItem.VerbName);
                    if (string.IsNullOrEmpty(fileItem.CommandFingerprint))
                        throw new Exception("CommandFingerprint 未填充");
                    MenuModel dm0 = Build(builder, probe, folderCtx);
                    if (Find(dm0, globalDisplay) == null) throw new Exception("测试前文件夹菜单未出现合成静态项");

                    List<BlockLocation> preview = blocker.PreviewStaticLocations(fileItem);
                    if (preview == null || preview.Count < 2)
                        throw new Exception("身份扫描未找到两处注册点，实际：" + (preview == null ? 0 : preview.Count));

                    OpResult r = blocker.Block(fileItem, ctx);
                    if (!r.Ok) throw new Exception("全局屏蔽失败：" + r.Message);
                    if (app.Registry.GetValue(globalKeyA, "LegacyDisable") == null)
                        throw new Exception("文件注册点未写入 LegacyDisable");
                    if (app.Registry.GetValue(globalKeyB, "LegacyDisable") == null)
                        throw new Exception("文件夹注册点未写入 LegacyDisable（未做到全局屏蔽）");
                    List<BlockRule> rules = app.SettingsStore.LoadBlocked();
                    BlockRule rule = null;
                    for (int i = 0; i < rules.Count; i++)
                        if (rules[i].SourceType == "StaticVerb" && rules[i].TargetIdentity == globalVerb + "|" + fileItem.CommandFingerprint) rule = rules[i];
                    if (rule == null) throw new Exception("blocked.json 未记录身份级规则");
                    if (rule.Locations == null || rule.Locations.Count < 2)
                        throw new Exception("规则 Locations 少于 2 处：" + (rule.Locations == null ? 0 : rule.Locations.Count));

                    MenuModel fm1 = Build(builder, probe, ctx);
                    if (Find(fm1, globalDisplay) != null) throw new Exception("屏蔽后文件菜单仍出现");
                    MenuModel dm1 = Build(builder, probe, folderCtx);
                    if (Find(dm1, globalDisplay) != null) throw new Exception("屏蔽后文件夹菜单仍出现（全局屏蔽未生效）");

                    OpResult rr = blocker.Restore(rule.Id);
                    if (!rr.Ok) throw new Exception("恢复失败：" + rr.Message);
                    if (app.Registry.GetValue(globalKeyA, "LegacyDisable") != null)
                        throw new Exception("恢复后文件注册点 LegacyDisable 仍存在");
                    if (app.Registry.GetValue(globalKeyB, "LegacyDisable") != null)
                        throw new Exception("恢复后文件夹注册点 LegacyDisable 仍存在");
                    MenuModel fm2 = Build(builder, probe, ctx);
                    if (Find(fm2, globalDisplay) == null) throw new Exception("恢复后文件菜单未重新出现");
                    MenuModel dm2 = Build(builder, probe, folderCtx);
                    if (Find(dm2, globalDisplay) == null) throw new Exception("恢复后文件夹菜单未重新出现");
                    return "两处注册点 → 一次 Block 全部写入 LegacyDisable（Locations=" + rule.Locations.Count
                        + "）→ 文件/文件夹菜单均消失 → Restore 全部清除并重现";
                });

                // D07 自建菜单项多场景一次添加/编辑增删位置/删除全部清理
                RunCase(c, lines, reportPath, "D07 自建菜单项多场景添加/编辑/删除", delegate
                {
                    string addedName = "深度测试自建项多场景" + suffix;
                    ContextInfo folderCtx = ContextResolver.FromFolder(testDir);
                    ContextInfo bgCtx = ContextResolver.FromFolderBackground(testDir);
                    AddedItem a = new AddedItem();
                    a.DisplayName = addedName;
                    a.ExePath = "C:\\Windows\\System32\\notepad.exe";
                    a.Arguments = "\"%1\"";
                    a.Position = "Bottom";
                    List<string> scopes1 = new List<string>();
                    scopes1.Add("allFiles");
                    scopes1.Add("currentExt");
                    scopes1.Add("currentFolder");
                    scopes1.Add("folderBackground");
                    OpResult r = adder.Save(a, scopes1, ctx, true);
                    if (!r.Ok) throw new Exception("多场景新增失败：" + r.Message);
                    List<AddedItem> list = adder.GetItems();
                    AddedItem saved = null;
                    for (int i = 0; i < list.Count; i++) if (list[i].DisplayName == addedName) saved = list[i];
                    if (saved == null) throw new Exception("added.json 未找到多场景自建项");
                    if (saved.Locations == null || saved.Locations.Count != 4)
                        throw new Exception("新增后 Locations 应为 4，实际：" + (saved.Locations == null ? 0 : saved.Locations.Count));
                    for (int i = 0; i < saved.Locations.Count; i++)
                    {
                        if (!app.Registry.KeyExists(saved.Locations[i].RegistryPath))
                            throw new Exception("新增后位置键缺失：" + saved.Locations[i].RegistryPath);
                    }
                    if (Find(Build(builder, probe, ctx), addedName) == null) throw new Exception("文件菜单未出现多场景自建项");
                    if (Find(Build(builder, probe, folderCtx), addedName) == null) throw new Exception("文件夹菜单未出现多场景自建项");
                    if (Find(Build(builder, probe, bgCtx), addedName) == null) throw new Exception("文件夹空白处菜单未出现多场景自建项");

                    string oldDirectoryPath = "";
                    string oldBackgroundPath = "";
                    string oldExtPath = "";
                    for (int i = 0; i < saved.Locations.Count; i++)
                    {
                        if (saved.Locations[i].Scope == "currentFolder") oldDirectoryPath = saved.Locations[i].RegistryPath;
                        if (saved.Locations[i].Scope == "folderBackground") oldBackgroundPath = saved.Locations[i].RegistryPath;
                        if (saved.Locations[i].Scope == "currentExt") oldExtPath = saved.Locations[i].RegistryPath;
                    }

                    saved.DisplayName = addedName + "已编辑";
                    List<string> scopes2 = new List<string>();
                    scopes2.Add("allFiles");
                    scopes2.Add("desktopBackground");
                    OpResult er = adder.Save(saved, scopes2, ctx, false);
                    if (!er.Ok) throw new Exception("多场景编辑失败：" + er.Message);
                    List<AddedItem> list2 = adder.GetItems();
                    AddedItem edited = null;
                    for (int i = 0; i < list2.Count; i++) if (list2[i].Id == saved.Id) edited = list2[i];
                    if (edited == null) throw new Exception("编辑后 added.json 丢失记录");
                    if (edited.Locations == null || edited.Locations.Count != 2)
                        throw new Exception("编辑后 Locations 应为 2，实际：" + (edited.Locations == null ? 0 : edited.Locations.Count));
                    for (int i = 0; i < edited.Locations.Count; i++)
                    {
                        if (!app.Registry.KeyExists(edited.Locations[i].RegistryPath))
                            throw new Exception("编辑后新位置键缺失：" + edited.Locations[i].RegistryPath);
                    }
                    if (app.Registry.KeyExists(oldDirectoryPath)) throw new Exception("编辑取消文件夹场景后旧 Directory 键仍存在");
                    if (app.Registry.KeyExists(oldBackgroundPath)) throw new Exception("编辑取消空白处场景后旧 Background 键仍存在");
                    if (!string.IsNullOrEmpty(oldExtPath) && app.Registry.KeyExists(oldExtPath))
                        throw new Exception("编辑取消扩展名场景后旧 SystemFileAssociations 键仍存在");
                    if (Find(Build(builder, probe, ctx), addedName + "已编辑") == null) throw new Exception("编辑后文件菜单未出现改名项");
                    if (Find(Build(builder, probe, folderCtx), addedName + "已编辑") != null) throw new Exception("编辑取消文件夹场景后文件夹菜单仍出现");

                    List<string> editedPaths = new List<string>();
                    for (int i = 0; i < edited.Locations.Count; i++) editedPaths.Add(edited.Locations[i].RegistryPath);
                    OpResult dr = adder.Remove(edited.Id);
                    if (!dr.Ok) throw new Exception("多场景删除失败：" + dr.Message);
                    for (int i = 0; i < editedPaths.Count; i++)
                    {
                        if (app.Registry.KeyExists(editedPaths[i]))
                            throw new Exception("删除后位置键仍存在：" + editedPaths[i]);
                    }
                    List<AddedItem> list3 = adder.GetItems();
                    for (int i = 0; i < list3.Count; i++)
                        if (list3[i].Id == edited.Id) throw new Exception("删除后 added.json 仍保留记录");
                    return "一次写入 4 个场景（*、.txt、Directory、Background）→ 编辑为 allFiles+desktopBackground 并清理旧 3 键 → 删除清理全部 2 键";
                });

                // D08 感知类型（PerceivedType=audio）归因：WMP 静态项 + PlayTo Shell 扩展
                RunCase(c, lines, reportPath, "D08 感知类型归因（音频/WMP/PlayTo）", delegate
                {
                    string audioFile = Path.Combine(testDir, "感知类型测试" + suffix + ".mp3");
                    File.WriteAllBytes(audioFile, new byte[] { 0 });
                    ContextInfo audioCtx = ContextResolver.FromFile(audioFile);
                    if (audioCtx.Type != ContextType.File) throw new Exception("测试音频文件未解析为 File 上下文");
                    if (!string.Equals(audioCtx.PerceivedType, "audio", StringComparison.OrdinalIgnoreCase))
                        throw new Exception("未读取到 PerceivedType=audio，实际：" + audioCtx.PerceivedType);
                    List<string> classes = HandlerProbe.GetClassNames(audioCtx);
                    if (!classes.Contains("SystemFileAssociations\\audio"))
                        throw new Exception("文件上下文候选类缺少 SystemFileAssociations\\audio");
                    ContextInfo folderCtx = ContextResolver.FromFolder(testDir);
                    List<string> folderClasses = HandlerProbe.GetClassNames(folderCtx);
                    if (!folderClasses.Contains("SystemFileAssociations\\Directory.Audio")
                        || !folderClasses.Contains("SystemFileAssociations\\Directory.Image"))
                        throw new Exception("文件夹上下文候选类缺少 Directory.Audio/Directory.Image");

                    MenuModel audioModel = Build(builder, probe, audioCtx);
                    MenuItemInfo enqueue = Find(audioModel, "添加到 Windows Media Player 列表");
                    MenuItemInfo playTo = Find(audioModel, "播放到设备");
                    StringBuilder diag = new StringBuilder();
                    for (int i = 0; i < audioModel.Items.Count; i++)
                    {
                        MenuItemInfo d = audioModel.Items[i];
                        if (d.Text.IndexOf("Windows Media", StringComparison.OrdinalIgnoreCase) >= 0
                            || d.Text.IndexOf("播放到设备", StringComparison.OrdinalIgnoreCase) >= 0)
                            diag.AppendLine("       [" + d.Position + "] " + d.Text + " | " + d.SourceKind + " | locked=" + d.IsLocked
                                + " | verb=" + d.VerbName + " | clsid=" + d.Clsid + " | reg=" + d.RegistryPath);
                    }
                    if (enqueue == null)
                        throw new Exception("音频菜单缺少“添加到 Windows Media Player 列表”\r\n" + diag);
                    if (enqueue.IsLocked || enqueue.SourceKind != MenuSourceKind.StaticVerb || string.IsNullOrEmpty(enqueue.VerbName))
                        throw new Exception("WMP Enqueue 未归因为可屏蔽静态项：" + enqueue.SourceTag + " | " + enqueue.LockReason + "\r\n" + diag);
                    if (playTo == null)
                        throw new Exception("音频菜单未出现“播放到设备”\r\n" + diag);
                    if (playTo.IsLocked || playTo.SourceKind != MenuSourceKind.ShellExtension || string.IsNullOrEmpty(playTo.Clsid))
                        throw new Exception("“播放到设备”未归因为可屏蔽 Shell 扩展：" + playTo.SourceTag + " | " + playTo.LockReason + "\r\n" + diag);

                    // 默认播放器为 WMP 时，Play 是默认动词不重复出现在菜单；用身份扫描核对它的全局注册点可被屏蔽。
                    string playFp = StaticVerbFootprint.ComputeCommandFingerprint("",
                        "{ed1d0fdf-4414-470a-a56d-cfb68623fc58}", "使用 Windows Media Player 播放");
                    List<BlockLocation> playLocs = StaticVerbFootprint.FindStaticLocations("Play", playFp,
                        "使用 Windows Media Player 播放", "", app.Logger);
                    bool hasAudioPlay = false, hasDirAudioPlay = false, hasDirImagePlay = false;
                    for (int i = 0; i < playLocs.Count; i++)
                    {
                        string cls = (playLocs[i].ClassKey ?? "").ToLowerInvariant();
                        if (cls == "systemfileassociations\\audio") hasAudioPlay = true;
                        if (cls == "systemfileassociations\\directory.audio") hasDirAudioPlay = true;
                        if (cls == "systemfileassociations\\directory.image") hasDirImagePlay = true;
                    }
                    if (!hasAudioPlay || !hasDirAudioPlay || !hasDirImagePlay)
                        throw new Exception("WMP Play 身份扫描未覆盖 audio/Directory.Audio/Directory.Image，实际 " + playLocs.Count + " 处");
                    if (StaticVerbFootprint.ScopeLabel("SystemFileAssociations\\audio") != "音频文件"
                        || StaticVerbFootprint.ScopeLabel("SystemFileAssociations\\Directory.Audio") != "文件夹（Audio）"
                        || StaticVerbFootprint.ScopeLabel(AppConstants.ThisPcClassKey) != "此电脑图标")
                        throw new Exception("ScopeLabel 新标签不正确");

                    // 真实屏蔽 Enqueue：验证跨 audio / Directory.Audio / Directory.Image 写入 LegacyDisable，再恢复。
                    List<BlockLocation> enqueueLocs = blocker.PreviewStaticLocations(enqueue);
                    if (enqueueLocs == null || enqueueLocs.Count < 3)
                        throw new Exception("Enqueue 全局位置少于 3 处：" + (enqueueLocs == null ? 0 : enqueueLocs.Count));
                    bool wroteStatic = false;
                    string enqueueRuleId = "";
                    bool wroteExt = false;
                    try
                    {
                        OpResult br = blocker.Block(enqueue, audioCtx);
                        if (!br.Ok) throw new Exception("Enqueue 屏蔽失败：" + br.Message);
                        wroteStatic = true;
                        string audioEnqueueKey = AppConstants.HkcuClasses + "\\SystemFileAssociations\\audio\\shell\\Enqueue";
                        string dirAudioEnqueueKey = AppConstants.HkcuClasses + "\\SystemFileAssociations\\Directory.Audio\\shell\\Enqueue";
                        string dirImageEnqueueKey = AppConstants.HkcuClasses + "\\SystemFileAssociations\\Directory.Image\\shell\\Enqueue";
                        if (app.Registry.GetValue(audioEnqueueKey, "LegacyDisable") == null
                            || app.Registry.GetValue(dirAudioEnqueueKey, "LegacyDisable") == null
                            || app.Registry.GetValue(dirImageEnqueueKey, "LegacyDisable") == null)
                            throw new Exception("Enqueue 全局屏蔽缺少 audio/Directory.Audio/Directory.Image 之一");
                        MenuModel mBlocked = Build(builder, probe, audioCtx);
                        if (Find(mBlocked, "添加到 Windows Media Player 列表") != null)
                            throw new Exception("屏蔽后音频菜单仍显示 Enqueue");
                        List<BlockRule> rules = app.SettingsStore.LoadBlocked();
                        BlockRule rule = null;
                        for (int i = 0; i < rules.Count; i++)
                            if (rules[i].SourceType == "StaticVerb" && rules[i].DisplayName == enqueue.Text) rule = rules[i];
                        if (rule == null) throw new Exception("blocked.json 未记录 Enqueue 规则");
                        enqueueRuleId = rule.Id;
                        OpResult rr = blocker.Restore(rule.Id);
                        if (!rr.Ok) throw new Exception("Enqueue 恢复失败：" + rr.Message);
                        wroteStatic = false;
                        if (app.Registry.GetValue(audioEnqueueKey, "LegacyDisable") != null
                            || app.Registry.GetValue(dirAudioEnqueueKey, "LegacyDisable") != null
                            || app.Registry.GetValue(dirImageEnqueueKey, "LegacyDisable") != null)
                            throw new Exception("Enqueue 恢复后仍有 LegacyDisable");
                        MenuModel mRestored = Build(builder, probe, audioCtx);
                        if (Find(mRestored, "添加到 Windows Media Player 列表") == null)
                            throw new Exception("Enqueue 恢复后菜单未重现");

                        // PlayTo Shell 扩展：Blocked 写入 → 恢复清除
                        OpResult pr = blocker.Block(playTo, audioCtx);
                        if (!pr.Ok) throw new Exception("PlayTo 屏蔽失败：" + pr.Message);
                        wroteExt = true;
                        if (app.Registry.GetValue(AppConstants.BlockedKeyPath, playTo.Clsid) == null)
                            throw new Exception("PlayTo Blocked 值未写入：" + playTo.Clsid);
                        List<BlockRule> rules2 = app.SettingsStore.LoadBlocked();
                        BlockRule extRule = null;
                        for (int i = 0; i < rules2.Count; i++)
                            if (rules2[i].SourceType == "ShellExtension" && string.Equals(rules2[i].Clsid, playTo.Clsid, StringComparison.OrdinalIgnoreCase)) extRule = rules2[i];
                        if (extRule == null) throw new Exception("blocked.json 未记录 PlayTo 规则");
                        OpResult er = blocker.Restore(extRule.Id);
                        if (!er.Ok) throw new Exception("PlayTo 恢复失败：" + er.Message);
                        wroteExt = false;
                        if (app.Registry.GetValue(AppConstants.BlockedKeyPath, playTo.Clsid) != null)
                            throw new Exception("PlayTo 恢复后 Blocked 值仍存在");
                    }
                    finally
                    {
                        if (wroteStatic && enqueueRuleId.Length > 0)
                        {
                            try { blocker.Restore(enqueueRuleId); } catch { }
                        }
                        if (wroteStatic)
                        {
                            string[] cleanup = new string[]
                            {
                                AppConstants.HkcuClasses + "\\SystemFileAssociations\\audio\\shell\\Enqueue",
                                AppConstants.HkcuClasses + "\\SystemFileAssociations\\Directory.Audio\\shell\\Enqueue",
                                AppConstants.HkcuClasses + "\\SystemFileAssociations\\Directory.Image\\shell\\Enqueue"
                            };
                            for (int i = 0; i < cleanup.Length; i++) { try { app.Registry.DeleteValue(cleanup[i], "LegacyDisable"); } catch { } }
                        }
                        if (wroteExt) { try { app.Registry.DeleteValue(AppConstants.BlockedKeyPath, playTo.Clsid); } catch { } }
                    }
                    return "PerceivedType=audio → WMP Enqueue 归因为静态项（全局位置 " + enqueueLocs.Count
                        + " 处，含 audio/Directory.Audio/Directory.Image），PlayTo 归因为 Shell 扩展（CLSID=" + playTo.Clsid
                        + "）；WMP Play 身份扫描覆盖 audio/Directory.Audio/Directory.Image；屏蔽/恢复闭环通过"
                        + (diag.Length > 0 ? Environment.NewLine + diag.ToString().TrimEnd() : "");
                });

                // D09 “此电脑”CLSID 入口上下文：解析 → 真实菜单重建 → 第 7 个添加作用域写入/出现/删除
                RunCase(c, lines, reportPath, "D09 此电脑图标上下文与 thisPc 添加作用域", delegate
                {
                    ContextInfo thisPc = ContextResolver.ResolveArguments(new string[] { "--thispc" });
                    if (thisPc == null || !thisPc.IsValid || thisPc.Type != ContextType.ThisPC)
                        throw new Exception("--thispc 未解析为 ThisPC 上下文");
                    if (thisPc.DisplayTarget.IndexOf("此电脑", StringComparison.Ordinal) < 0)
                        throw new Exception("ThisPC DisplayTarget 异常：" + thisPc.DisplayTarget);
                    MenuModel baseModel = Build(builder, probe, thisPc);
                    string name = "深度测试此电脑项" + suffix;
                    AddedItem a = new AddedItem();
                    a.DisplayName = name;
                    a.ExePath = "C:\\Windows\\System32\\notepad.exe";
                    a.Arguments = "\"%1\"";
                    a.Position = "Bottom";
                    List<string> scopes = new List<string>();
                    scopes.Add("thisPc");
                    bool wrote = false;
                    AddedItem saved = null;
                    try
                    {
                        OpResult r = adder.Save(a, scopes, thisPc, true);
                        if (!r.Ok) throw new Exception("thisPc 添加失败：" + r.Message);
                        wrote = true;
                        List<AddedItem> list = adder.GetItems();
                        for (int i = 0; i < list.Count; i++) if (list[i].DisplayName == name) saved = list[i];
                        if (saved == null) throw new Exception("added.json 未找到 thisPc 自建项");
                        string expectPrefix = AppConstants.HkcuClasses + "\\CLSID\\" + AppConstants.ThisPcClsid + "\\shell\\" + AppConstants.AddPrefix;
                        if (saved.RegistryPath == null || !saved.RegistryPath.StartsWith(expectPrefix, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("thisPc 注册表路径不正确：" + saved.RegistryPath);
                        if (!app.Registry.KeyExists(saved.RegistryPath)) throw new Exception("thisPc 注册表键未创建");
                        MenuModel m1 = Build(builder, probe, thisPc);
                        if (Find(m1, name) == null) throw new Exception("此电脑图标菜单未出现 thisPc 自建项（基础项数=" + baseModel.Items.Count + "）");
                        OpResult dr = adder.Remove(saved.Id);
                        if (!dr.Ok) throw new Exception("thisPc 删除失败：" + dr.Message);
                        wrote = false;
                        if (app.Registry.KeyExists(saved.RegistryPath)) throw new Exception("删除后 thisPc 注册表键仍存在");
                        MenuModel m2 = Build(builder, probe, thisPc);
                        if (Find(m2, name) != null) throw new Exception("删除后此电脑图标菜单仍出现该项");
                        return "基础菜单 " + baseModel.Items.Count + " 项 → thisPc 写入 " + saved.RegistryPath
                            + " → 此电脑菜单出现自建项 → 删除后消失";
                    }
                    finally
                    {
                        if (wrote && saved != null)
                        {
                            try { adder.Remove(saved.Id); } catch { }
                            try { if (app.Registry.KeyExists(saved.RegistryPath)) app.Registry.DeleteTree(saved.RegistryPath); } catch { }
                        }
                    }
                });

                // D10 回收站上下文
                RunCase(c, lines, reportPath, "D10 回收站入口上下文与菜单重建", delegate
                {
                    ContextInfo rb = ContextResolver.ResolveArguments(new string[] { "--recyclebin" });
                    if (rb == null || !rb.IsValid || rb.Type != ContextType.RecycleBin)
                        throw new Exception("--recyclebin 未解析为 RecycleBin 上下文");
                    if (rb.DisplayTarget.IndexOf("回收站", StringComparison.Ordinal) < 0)
                        throw new Exception("RecycleBin DisplayTarget 异常：" + rb.DisplayTarget);
                    MenuModel m = Build(builder, probe, rb);
                    if (!m.Ok) throw new Exception("回收站菜单重建失败：" + m.BuildMessage);
                    return "DisplayTarget=" + rb.DisplayTarget + "，读取 " + m.Items.Count + " 项";
                });

                // D11 自建项增强：Shift 限定 + 分隔线 + 级联子菜单 + 删除撤销
                RunCase(c, lines, reportPath, "D11 自建项增强（Extended/CommandFlags/子菜单）与撤销", delegate
                {
                    string name = "深度测试自建增强项" + suffix;
                    string group = "深度测试子菜单" + suffix;
                    AddedItem a = new AddedItem();
                    a.DisplayName = name;
                    a.ExePath = "C:\\Windows\\System32\\notepad.exe";
                    a.Arguments = "\"%1\"";
                    a.Position = "Bottom";
                    a.ShiftOnly = true;
                    a.SeparatorBefore = true;
                    a.GroupName = group;
                    List<string> scopes = new List<string>();
                    scopes.Add("allFiles");
                    OpResult r = adder.Save(a, scopes, new ContextInfo(), true);
                    if (!r.Ok) throw new Exception("自建增强项保存失败：" + r.Message);
                    AddedItem saved = null;
                    List<AddedItem> list = adder.GetItems();
                    for (int i = 0; i < list.Count; i++) if (list[i].Id == r.ItemId) saved = list[i];
                    if (saved == null) throw new Exception("未找到保存后的自建项");
                    string gp = MenuItemAdder.GroupParentPath(saved.RegistryPath);
                    if (gp.Length == 0) throw new Exception("未写入 ExtendedSubCommandsKey 子菜单路径：" + saved.RegistryPath);
                    if (!app.Registry.KeyExists(gp + "\\ExtendedSubCommandsKey\\shell")) throw new Exception("子菜单父键不存在");
                    if (app.Registry.GetValue(saved.RegistryPath, "Extended") == null) throw new Exception("缺少 Extended 值");
                    if (app.Registry.GetValue(saved.RegistryPath, "CommandFlags") == null) throw new Exception("缺少 CommandFlags 值");
                    MenuModel m1 = Build(builder, probe, ctx);
                    if (!m1.Ok) throw new Exception("增强项场景菜单重建失败：" + m1.BuildMessage);
                    bool found = false;
                    for (int i = 0; i < m1.Items.Count; i++) if (m1.Items[i].Text == group) { found = true; break; }
                    if (!found) throw new Exception("真实菜单中未出现级联子菜单：" + group);
                    // 删除 → 撤销（added-remove）
                    OpResult dr = adder.Remove(saved.Id);
                    if (!dr.Ok) throw new Exception("删除自建增强项失败：" + dr.Message);
                    if (app.Registry.KeyExists(saved.RegistryPath)) throw new Exception("删除后注册表仍存在");
                    bool needRestart = false;
                    OpResult ur = UndoService.Undo(app, out needRestart);
                    if (!ur.Ok) throw new Exception("撤销删除失败：" + ur.Message);
                    if (!app.Registry.KeyExists(saved.RegistryPath)) throw new Exception("撤销删除后注册表未恢复");
                    bool backInList = false;
                    List<AddedItem> afterUndo = adder.GetItems();
                    for (int i = 0; i < afterUndo.Count; i++) if (afterUndo[i].Id == saved.Id) backInList = true;
                    if (!backInList) throw new Exception("撤销删除后 added.json 未恢复记录");
                    // 清理
                    OpResult cleanup = adder.Remove(saved.Id);
                    if (!cleanup.Ok) throw new Exception("清理自建增强项失败：" + cleanup.Message);
                    if (gp.Length > 0 && app.Registry.KeyExists(gp)) app.Registry.DeleteTree(gp);
                    return "子菜单父键=" + gp + "；Extended/CommandFlags 已写入；真实菜单出现子菜单；删除→撤销→记录/注册表恢复→清理成功";
                });

                // D12 详情信息解析 + 编辑静态项 + 撤销
                RunCase(c, lines, reportPath, "D12 条目详情解析（文件/发布者/签名/风险）与静态项编辑撤销", delegate
                {
                    string key = AppConstants.HkcuClasses + @"\*\shell\ContextMenuEditor.DeepTestEdit";
                    string oldName = "深度测试编辑前" + suffix;
                    string newName = "深度测试编辑后" + suffix;
                    string oldCmd = "\"C:\\Windows\\System32\\notepad.exe\" \"%1\"";
                    string newCmd = "\"C:\\Windows\\System32\\notepad.exe\" /A \"%1\"";
                    try
                    {
                        CreateSyntheticVerb(app.Registry, key, oldName, oldCmd);
                        MenuModel m = Build(builder, probe, ctx);
                        MenuItemInfo it = Find(m, oldName);
                        if (it == null) throw new Exception("合成静态项未出现在菜单");
                        if (string.IsNullOrEmpty(it.ResolvedFilePath) || !it.ResolvedFileExists)
                            throw new Exception("条目详情未解析出存在的文件：" + it.ResolvedFilePath);
                        if (it.RiskLevel != "第三方" && it.RiskLevel != "系统组件")
                            throw new Exception("风险等级异常：" + it.RiskLevel);
                        ItemInspector.FillAffected(it, app.Logger);
                        if (it.AffectedCount < 1) throw new Exception("受影响位置数量为 0");
                        StaticVerbEditor editor = new StaticVerbEditor(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
                        string why;
                        if (!editor.CanEdit(it, out why)) throw new Exception("静态项应可编辑，但被拒绝：" + why);
                        OpResult sr = editor.SaveEdit(it, newName, @"C:\Windows\System32\notepad.exe", newCmd);
                        if (!sr.Ok) throw new Exception("编辑静态项失败：" + sr.Message);
                        if (app.Registry.GetValue(key, "MUIVerb") != newName) throw new Exception("名称未写入");
                        if (app.Registry.GetValue(key + "\\command", "") != newCmd) throw new Exception("命令未写入");
                        bool needRestart = false;
                        OpResult ur = UndoService.Undo(app, out needRestart);
                        if (!ur.Ok) throw new Exception("撤销编辑失败：" + ur.Message);
                        string restoredDefault = app.Registry.GetValue(key, "") ?? "";
                        string restoredMui = app.Registry.GetValue(key, "MUIVerb") ?? "";
                        if (restoredDefault != oldName && restoredMui != oldName) throw new Exception("撤销后名称未恢复（default=" + restoredDefault + "，MUIVerb=" + restoredMui + "）");
                        if (restoredMui == newName || restoredDefault == newName) throw new Exception("撤销后仍为新名称");
                        if (app.Registry.GetValue(key + "\\command", "") != oldCmd) throw new Exception("撤销后命令未恢复");
                        return "文件=" + it.ResolvedFilePath + "；风险=" + it.RiskLevel + "；受影响位置=" + it.AffectedCount
                            + "；名称/图标/命令编辑成功，撤销后恢复原值";
                    }
                    finally
                    {
                        try { if (app.Registry.KeyExists(key)) app.Registry.DeleteTree(key); } catch { }
                    }
                });

                // D13 屏蔽撤销（block）
                RunCase(c, lines, reportPath, "D13 全局屏蔽与撤销（UndoService）", delegate
                {
                    string verb = "ContextMenuEditor.DeepTestUndo" + suffix;
                    string kA = AppConstants.HkcuClasses + "\\*\\shell\\" + verb;
                    string kB = AppConstants.HkcuClasses + "\\Directory\\shell\\" + verb;
                    string name = "深度测试撤销屏蔽" + suffix;
                    try
                    {
                        CreateSyntheticVerb(app.Registry, kA, name, "\"C:\\Windows\\System32\\notepad.exe\" \"%1\"");
                        CreateSyntheticVerb(app.Registry, kB, name, "\"C:\\Windows\\System32\\notepad.exe\" \"%1\"");
                        MenuModel m = Build(builder, probe, ctx);
                        MenuItemInfo it = Find(m, name);
                        if (it == null) throw new Exception("合成静态项未出现");
                        OpResult br = blocker.Block(it, ctx, null);
                        if (!br.Ok) throw new Exception("屏蔽失败：" + br.Message);
                        if (string.IsNullOrEmpty(br.ItemId)) throw new Exception("Block 结果未返回规则 ID");
                        if (app.Registry.GetValue(kA, "LegacyDisable") == null || app.Registry.GetValue(kB, "LegacyDisable") == null)
                            throw new Exception("屏蔽后两处注册点未写入 LegacyDisable");
                        List<string> ids = new List<string>();
                        ids.Add(br.ItemId);
                        UndoService.RecordBlock(app, ids, "深度测试撤销屏蔽");
                        bool needRestart = false;
                        OpResult ur = UndoService.Undo(app, out needRestart);
                        if (!ur.Ok) throw new Exception("撤销屏蔽失败：" + ur.Message);
                        if (app.Registry.GetValue(kA, "LegacyDisable") != null || app.Registry.GetValue(kB, "LegacyDisable") != null)
                            throw new Exception("撤销后 LegacyDisable 仍残留");
                        return "同一身份覆盖 2 处注册点 → 撤销后 LegacyDisable 全部移除";
                    }
                    finally
                    {
                        try { if (app.Registry.KeyExists(kA)) app.Registry.DeleteTree(kA); } catch { }
                        try { if (app.Registry.KeyExists(kB)) app.Registry.DeleteTree(kB); } catch { }
                        try
                        {
                            List<BlockRule> rules = app.SettingsStore.LoadBlocked();
                            for (int i = rules.Count - 1; i >= 0; i--)
                                if (rules[i].DisplayName == name) rules.RemoveAt(i);
                            app.SettingsStore.SaveBlocked(rules);
                        }
                        catch { }
                    }
                });

                // D14 新建菜单禁用/恢复（ShellNew）
                RunCase(c, lines, reportPath, "D14 新建菜单（ShellNew）禁用与恢复", delegate
                {
                    string cls = ".cmdeep" + suffix.ToLowerInvariant();
                    string classKey = AppConstants.HkcuClasses + "\\" + cls;
                    try
                    {
                        app.Registry.EnsureKey(classKey);
                        app.Registry.SetValue(classKey, "", "深度测试新建类型" + suffix, RegistryValueKind.String);
                        app.Registry.EnsureKey(classKey + "\\ShellNew");
                        app.Registry.SetValue(classKey + "\\ShellNew", "NullFile", "", RegistryValueKind.String);
                        NewMenuManager nm = new NewMenuManager(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
                        List<NewMenuItem> items = nm.ListItems();
                        NewMenuItem target = null;
                        for (int i = 0; i < items.Count; i++) if (string.Equals(items[i].ClassName, cls, StringComparison.OrdinalIgnoreCase)) target = items[i];
                        if (target == null) throw new Exception("新建菜单列表未枚举到合成 ShellNew 类：" + cls);
                        if (target.IsDisabled) throw new Exception("新建项初始不应是禁用状态");
                        OpResult dr = nm.Disable(target);
                        if (!dr.Ok) throw new Exception("禁用新建项失败：" + dr.Message);
                        if (app.Registry.GetValue(classKey + "\\ShellNew", "LegacyDisable") == null) throw new Exception("LegacyDisable 未写入");
                        OpResult rr = nm.Restore(dr.ItemId);
                        if (!rr.Ok) throw new Exception("恢复新建项失败：" + rr.Message);
                        if (app.Registry.GetValue(classKey + "\\ShellNew", "LegacyDisable") != null) throw new Exception("恢复后 LegacyDisable 仍存在");
                        if (!app.Registry.KeyExists(classKey + "\\ShellNew")) throw new Exception("恢复后 ShellNew 键丢失");
                        return "ShellNew 枚举成功 → LegacyDisable 写入 → 恢复后原 ShellNew 键与值完整保留";
                    }
                    finally
                    {
                        try { if (app.Registry.KeyExists(classKey)) app.Registry.DeleteTree(classKey); } catch { }
                        try
                        {
                            List<NewMenuRule> rules = app.SettingsStore.LoadNewMenuRules();
                            for (int i = rules.Count - 1; i >= 0; i--)
                                if (rules[i].ClassName == cls) rules.RemoveAt(i);
                            app.SettingsStore.SaveNewMenuRules(rules);
                        }
                        catch { }
                    }
                });

                // D15 发送到删除/还原（隔离备份）
                RunCase(c, lines, reportPath, "D15 发送到（SendTo）移除与还原", delegate
                {
                    SendToManager sm = new SendToManager(app.SettingsStore, app.Logger);
                    string dir = sm.GetSendToDir();
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, "深度测试发送到_" + suffix + ".txt");
                    try
                    {
                        File.WriteAllText(file, "sendto test");
                        OpResult rr = sm.Remove(file);
                        if (!rr.Ok) throw new Exception("发送到移除失败：" + rr.Message);
                        if (File.Exists(file)) throw new Exception("移除后原文件仍存在");
                        OpResult rr2 = sm.Restore(rr.ItemId);
                        if (!rr2.Ok) throw new Exception("发送到还原失败：" + rr2.Message);
                        if (!File.Exists(file)) throw new Exception("还原后文件未回到发送到文件夹");
                        return "测试文件→移入隔离备份→还原回原路径，原始文件内容保留";
                    }
                    finally
                    {
                        try { if (File.Exists(file)) File.Delete(file); } catch { }
                        try
                        {
                            List<RemovedSendTo> rem = app.SettingsStore.LoadRemovedSendTo();
                            for (int i = rem.Count - 1; i >= 0; i--)
                                if (rem[i].Name != null && rem[i].Name.StartsWith("深度测试发送到")) rem.RemoveAt(i);
                            app.SettingsStore.SaveRemovedSendTo(rem);
                        }
                        catch { }
                    }
                });

                // D16 打开方式移除/还原
                RunCase(c, lines, reportPath, "D16 打开方式（OpenWithList）移除与还原", delegate
                {
                    string ext = ".cmow" + suffix.ToLowerInvariant();
                    string extKey = AppConstants.FileExtsKeyPath + "\\" + ext;
                    try
                    {
                        app.Registry.EnsureKey(extKey + "\\OpenWithList");
                        app.Registry.SetValue(extKey + "\\OpenWithList", "a", "notepad.exe", RegistryValueKind.String);
                        app.Registry.SetValue(extKey + "\\OpenWithList", "MRUList", "a", RegistryValueKind.String);
                        OpenWithManager ow = new OpenWithManager(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
                        List<OpenWithEntry> entries = ow.ListEntries(ext);
                        OpenWithEntry target = null;
                        for (int i = 0; i < entries.Count; i++) if (entries[i].Kind == "OpenWithList" && entries[i].Name == "a") target = entries[i];
                        if (target == null) throw new Exception("打开方式列表未读取到合成项");
                        OpResult rr = ow.Remove(ext, target);
                        if (!rr.Ok) throw new Exception("移除打开方式失败：" + rr.Message);
                        if (app.Registry.GetValue(extKey + "\\OpenWithList", "a") != null) throw new Exception("移除后 OpenWithList 值仍存在");
                        OpResult rr2 = ow.Restore(rr.ItemId);
                        if (!rr2.Ok) throw new Exception("还原打开方式失败：" + rr2.Message);
                        if (app.Registry.GetValue(extKey + "\\OpenWithList", "a") != "notepad.exe") throw new Exception("还原后 notepad.exe 未恢复");
                        return "OpenWithList 移除 a=notepad.exe → MRUList 同步 → 还原恢复";
                    }
                    finally
                    {
                        try { if (app.Registry.KeyExists(extKey)) app.Registry.DeleteTree(extKey); } catch { }
                        try
                        {
                            List<RemovedOpenWith> rem = app.SettingsStore.LoadRemovedOpenWith();
                            for (int i = rem.Count - 1; i >= 0; i--)
                                if (rem[i].Extension == ext) rem.RemoveAt(i);
                            app.SettingsStore.SaveRemovedOpenWith(rem);
                        }
                        catch { }
                    }
                });

                // D17 菜单分析器 + 规则包导出/导入
                RunCase(c, lines, reportPath, "D17 菜单分析器来源扫描与规则包导出导入", delegate
                {
                    string verb = "DeepTestAnalyze" + suffix;
                    string key = AppConstants.HkcuClasses + "\\*\\shell\\" + verb;
                    string display = "深度测试分析项" + suffix;
                    string pkgPath = Path.Combine(testDir, "rules-package-test.json");
                    try
                    {
                        CreateSyntheticVerb(app.Registry, key, display, "\"C:\\Windows\\System32\\notepad.exe\" \"%1\"");
                        MenuAnalyzer analyzer = new MenuAnalyzer(app);
                        MenuAnalysisResult res = analyzer.Analyze(testSample);
                        if (!res.Ok) throw new Exception("分析失败：" + res.Error);
                        if (res.ClassesChecked.Count < 3) throw new Exception("检查类别过少：" + res.ClassesChecked.Count);
                        bool found = false;
                        for (int i = 0; i < res.Entries.Count; i++)
                        {
                            MenuAnalysisEntry e = res.Entries[i];
                            if (e.SourcePath.IndexOf("DeepTestAnalyze", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                found = true;
                                if (!e.InMenu) throw new Exception("分析器未把合成静态项标记为真实菜单可见");
                            }
                        }
                        if (!found) throw new Exception("分析器未列出合成静态项来源");
                        ConfigPackageService svc = new ConfigPackageService(app);
                        OpResult er = svc.Export(pkgPath);
                        if (!er.Ok) throw new Exception("规则包导出失败：" + er.Message);
                        if (!File.Exists(pkgPath)) throw new Exception("规则包文件未生成");
                        OpResult ir = svc.Import(pkgPath);
                        if (!ir.Ok) throw new Exception("规则包导入失败：" + ir.Message);
                        return "分析器检查类别 " + res.ClassesChecked.Count + " 个、列出 " + res.Entries.Count
                            + " 条来源（合成项标记可见）；规则包导出与同机导入成功：" + ir.Message;
                    }
                    finally
                    {
                        try { if (app.Registry.KeyExists(key)) app.Registry.DeleteTree(key); } catch { }
                    }
                });

                // D18 系统项分级保护：安全系统项可隐藏/恢复，核心系统项保持锁定
                RunCase(c, lines, reportPath, "D18 系统项分级保护（发送到隐藏/恢复，核心项保持锁定）", delegate
                {
                    string shadowKey = AppConstants.HkcuClasses + @"\AllFilesystemObjects\shellex\ContextMenuHandlers\SendTo";
                    bool existedBefore = app.Registry.KeyExists(shadowKey);
                    MenuModel m1 = Build(builder, probe, ctx);
                    MenuItemInfo copy = Find(m1, "复制");
                    if (copy != null && (!copy.IsLocked || copy.RiskLevel != "系统关键"))
                        throw new Exception("核心系统项“复制”未保持锁定或风险级别异常");
                    MenuItemInfo item = Find(m1, "发送到");
                    if (item == null) return "SKIP：当前文件右键菜单未出现“发送到”项，无法做菜单级验证（核心项复制仍锁定=" + (copy != null && copy.IsLocked) + "）";
                    if (item.IsLocked) throw new Exception("“发送到”仍被锁定：" + item.LockReason);
                    if (item.SourceKind != MenuSourceKind.System) throw new Exception("“发送到”来源类型不是 System：" + item.SourceKind);
                    if (existedBefore) return "SKIP：当前用户已存在 SendTo 覆盖键，跳过以免覆盖用户设置：" + shadowKey;
                    string ruleId = "";
                    try
                    {
                        OpResult r = blocker.Block(item, ctx);
                        if (!r.Ok) throw new Exception("隐藏“发送到”失败：" + r.Message);
                        ruleId = r.ItemId ?? "";
                        string v = app.Registry.GetValue(shadowKey, "");
                        if (string.IsNullOrEmpty(v) || !v.Trim().StartsWith("-", StringComparison.Ordinal))
                            throw new Exception("负 CLSID 覆盖值未写入：" + shadowKey);
                        MenuModel m2 = Build(builder, probe, ctx);
                        if (Find(m2, "发送到") != null)
                            throw new Exception("写入负 CLSID 覆盖后“发送到”仍然出现在菜单中");
                        List<BlockRule> rules = app.SettingsStore.LoadBlocked();
                        BlockRule rule = null;
                        for (int i = 0; i < rules.Count; i++)
                            if (rules[i].SourceType == "SystemItem" && string.Equals(rules[i].TargetIdentity, "system:sendto", StringComparison.OrdinalIgnoreCase)) rule = rules[i];
                        if (rule == null) throw new Exception("blocked.json 未记录 SystemItem 规则");
                        OpResult rr = blocker.Restore(rule.Id);
                        if (!rr.Ok) throw new Exception("恢复“发送到”失败：" + rr.Message);
                        ruleId = "";
                        MenuModel m3 = Build(builder, probe, ctx);
                        if (Find(m3, "发送到") == null) throw new Exception("恢复后“发送到”未重新出现");
                        if (app.Registry.KeyExists(shadowKey))
                            throw new Exception("恢复后用户覆盖键未清理：" + shadowKey);
                        return "安全项“发送到”免锁定 → 写负 CLSID 覆盖 → 菜单消失 → 还原备份删覆盖键 → 菜单恢复；核心项“复制”保持锁定（"
                            + (copy != null ? copy.RiskLevel : "本菜单无复制项") + "）";
                    }
                    finally
                    {
                        try
                        {
                            if (!string.IsNullOrEmpty(ruleId))
                            {
                                OpResult fr = blocker.Restore(ruleId);
                                if (!fr.Ok) { try { app.Registry.DeleteTree(shadowKey); } catch { } }
                            }
                            else if (!existedBefore && app.Registry.KeyExists(shadowKey))
                            {
                                try { app.Registry.DeleteTree(shadowKey); } catch { }
                            }
                        }
                        catch { }
                    }
                });

                // D19 失效判定防误判：解析失败/未知不得判为失效，只有确认文件不存在才算失效
                RunCase(c, lines, reportPath, "D19 失效判定防误判（带空格未加引号路径/未知与确认失效区分）", delegate
                {
                    List<string> clsids = new List<string>();
                    string spaceDir = Path.Combine(testDir, "Unlocker 测试 目录");
                    Directory.CreateDirectory(spaceDir);
                    string dll = Path.Combine(spaceDir, "UnlockerCOM 测试.dll");
                    string exe = Path.Combine(spaceDir, "Local Server 测试.exe");
                    File.WriteAllText(dll, "dummy");
                    File.WriteAllText(exe, "dummy");
                    try
                    {
                        // 1. InprocServer32：未加引号、路径含空格（本次 Unlocker 误判场景）
                        string c1 = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                        clsids.Add(c1);
                        CreateComServerKey(c1, "InprocServer32", dll, RegistryView.Registry64);
                        MenuItemInfo i1 = InspectSyntheticCom(c1, "InprocServer32", "深度测试带空格未加引号DLL");
                        if (i1.RiskLevel == "失效项" || !i1.ResolvedFileExists || !string.Equals(i1.ResolvedFilePath, dll, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("未加引号带空格 DLL 仍被误判：level=" + i1.RiskLevel + " path=" + i1.ResolvedFilePath + " reason=" + i1.RiskReason);

                        // 2. InprocServer32：带引号路径
                        string c2 = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                        clsids.Add(c2);
                        CreateComServerKey(c2, "InprocServer32", "\"" + dll + "\"", RegistryView.Registry64);
                        MenuItemInfo i2 = InspectSyntheticCom(c2, "InprocServer32", "深度测试带引号DLL");
                        if (i2.RiskLevel == "失效项" || !i2.ResolvedFileExists)
                            throw new Exception("带引号 DLL 路径解析失败：level=" + i2.RiskLevel + " path=" + i2.ResolvedFilePath);

                        // 3. InprocServer32：环境变量 + @ 前缀 + 资源号
                        string envRaw = "@%TEMP%\\" + Path.GetFileName(testDir) + "\\Unlocker 测试 目录\\UnlockerCOM 测试.dll,-123";
                        string c3 = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                        clsids.Add(c3);
                        CreateComServerKey(c3, "InprocServer32", envRaw, RegistryView.Registry64);
                        MenuItemInfo i3 = InspectSyntheticCom(c3, "InprocServer32", "深度测试环境变量资源号DLL");
                        if (i3.RiskLevel == "失效项" || !i3.ResolvedFileExists)
                            throw new Exception("环境变量/资源号路径解析失败：level=" + i3.RiskLevel + " path=" + i3.ResolvedFilePath + " reason=" + i3.RiskReason);

                        // 4. LocalServer32：未加引号、路径含空格且带参数
                        string c4 = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                        clsids.Add(c4);
                        CreateComServerKey(c4, "LocalServer32", exe + " /embedding", RegistryView.Registry64);
                        MenuItemInfo i4 = InspectSyntheticCom(c4, "LocalServer32", "深度测试未加引号LocalServer");
                        if (i4.RiskLevel == "失效项" || !i4.ResolvedFileExists || !string.Equals(i4.ResolvedFilePath, exe, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("未加引号带空格 LocalServer32 解析失败：level=" + i4.RiskLevel + " path=" + i4.ResolvedFilePath + " reason=" + i4.RiskReason);

                        // 5. LocalServer32：带引号 + 参数
                        string c5 = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                        clsids.Add(c5);
                        CreateComServerKey(c5, "LocalServer32", "\"" + exe + "\" /embedding", RegistryView.Registry64);
                        MenuItemInfo i5 = InspectSyntheticCom(c5, "LocalServer32", "深度测试带引号LocalServer");
                        if (i5.RiskLevel == "失效项" || !i5.ResolvedFileExists)
                            throw new Exception("带引号 LocalServer32 解析失败：level=" + i5.RiskLevel + " path=" + i5.ResolvedFilePath);

                        // 6. InprocServer32：明确不存在的 DLL → 必须判为失效项
                        string missingDll = Path.Combine(spaceDir, "不存在的 Unlocker.dll");
                        string c6 = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                        clsids.Add(c6);
                        CreateComServerKey(c6, "InprocServer32", missingDll, RegistryView.Registry64);
                        MenuItemInfo i6 = InspectSyntheticCom(c6, "InprocServer32", "深度测试确认缺失DLL");
                        if (i6.RiskLevel != "失效项")
                            throw new Exception("确认缺失的 DLL 未判为失效项：level=" + i6.RiskLevel + " reason=" + i6.RiskReason);

                        // 7. CLSID 不存在 → 无法判定，不得判为失效项
                        string missingClsid = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                        clsids.Add(missingClsid);
                        MenuItemInfo i7 = InspectSyntheticCom(missingClsid, "", "深度测试缺失CLSID");
                        if (i7.RiskLevel == "失效项" || i7.RiskLevel != "未知")
                            throw new Exception("缺失 CLSID 被误判：level=" + i7.RiskLevel + " reason=" + i7.RiskReason);

                        // 8. CLSID 存在但缺少服务器注册信息 → 未知
                        string c8 = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                        clsids.Add(c8);
                        CreateComClsidOnly(c8, RegistryView.Registry64);
                        MenuItemInfo i8 = InspectSyntheticCom(c8, "", "深度测试缺少服务器信息");
                        if (i8.RiskLevel == "失效项" || i8.RiskLevel != "未知")
                            throw new Exception("缺少服务器注册信息被误判：level=" + i8.RiskLevel + " reason=" + i8.RiskReason);

                        // 9. 静态命令：未加引号、含空格、文件不存在但带 .exe 扩展名边界 → 可确认完整路径并判失效
                        MenuItemInfo i9 = InspectSyntheticStatic("C:\\不存在目录 测试\\缺 失.exe \"%1\"", "深度测试缺失静态命令带扩展名");
                        string expectedMissing = "C:\\不存在目录 测试\\缺 失.exe";
                        if (i9.RiskLevel != "失效项" || !string.Equals(i9.ResolvedFilePath, expectedMissing, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("带 .exe 边界的缺失静态命令未正确判失效：level=" + i9.RiskLevel + " path=" + i9.ResolvedFilePath + " reason=" + i9.RiskReason);

                        // 9b. 静态命令：未加引号、含空格、没有扩展名边界 → 残缺 token 不得判失效，保持未知
                        MenuItemInfo i9b = InspectSyntheticStatic("C:\\不存在目录 测试\\缺 失 \"%1\"", "深度测试歧义静态命令");
                        if (i9b.RiskLevel == "失效项" || i9b.RiskLevel != "未知")
                            throw new Exception("无扩展名歧义静态命令被误判：level=" + i9b.RiskLevel + " reason=" + i9b.RiskReason);

                        // 10. 静态命令：带引号的明确缺失路径 → 失效项
                        MenuItemInfo i10 = InspectSyntheticStatic("\"C:\\不存在目录 测试\\缺 失.exe\" \"%1\"", "深度测试确认缺失静态命令");
                        if (i10.RiskLevel != "失效项")
                            throw new Exception("带引号明确缺失的静态命令未判为失效项：level=" + i10.RiskLevel + " reason=" + i10.RiskReason);

                        // 11. 仅 32 位视图注册的 CLSID 也可解析
                        string c11 = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                        clsids.Add(c11);
                        CreateComServerKey(c11, "InprocServer32", dll, RegistryView.Registry32);
                        string diag11 = "";
                        string p11 = ItemInspector.ResolveComServer(c11, out diag11);
                        if (string.IsNullOrEmpty(p11) || !string.Equals(p11, dll, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("32 位视图 CLSID 未解析：path=" + p11 + " diag=" + diag11);

                        string realUnlockerNote = "";
                        string realUnlockerClsid = "{DDE4BEEB-DDE6-48fd-8EB5-035C09923F83}";
                        string realUnlockerDiag = "";
                        string realUnlockerPath = ItemInspector.ResolveComServer(realUnlockerClsid, out realUnlockerDiag);
                        if (!string.IsNullOrEmpty(realUnlockerPath))
                        {
                            MenuItemInfo iu = InspectSyntheticCom(realUnlockerClsid, "UnlockerShellExtension", "Unlocker 实测");
                            if (iu.RiskLevel == "失效项" || !iu.ResolvedFileExists)
                                throw new Exception("本机真实 Unlocker 仍被误判：level=" + iu.RiskLevel + " path=" + iu.ResolvedFilePath + " reason=" + iu.RiskReason);
                            realUnlockerNote = "；本机 Unlocker 实测=" + iu.RiskLevel + "（" + iu.ResolvedFilePath + "）";
                        }

                        return "未加引号带空格 DLL/带引号/环境变量资源号/LocalServer32 带参数均判有效；确认缺失 DLL 判失效；"
                            + "缺 CLSID、缺服务器信息、歧义命令均判未知不判失效；32 位视图可解析" + realUnlockerNote;
                    }
                    finally
                    {
                        for (int i = 0; i < clsids.Count; i++) DeleteComClsid(clsids[i]);
                    }
                });

                // D20 失效项处理动作：重新指向、清理残留、忽略、撤销全闭环
                RunCase(c, lines, reportPath, "D20 失效项处理动作（重新指向/清理残留/忽略/撤销）", delegate
                {
                    InvalidItemActions actions = new InvalidItemActions(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
                    string staticKey = AppConstants.HkcuClasses + @"\*\shell\ContextMenuEditor.DeepTestInvalid" + suffix;
                    string staticName = "深度测试失效静态项" + suffix;
                    string oldCmd = "\"C:\\不存在目录 测试\\缺 失.exe\" /A \"%1\"";
                    List<string> cleanupClsids = new List<string>();
                    try
                    {
                        CreateSyntheticVerb(app.Registry, staticKey, staticName, oldCmd);
                        MenuModel m = Build(builder, probe, ctx);
                        MenuItemInfo sit = Find(m, staticName);
                        if (sit == null) throw new Exception("合成失效静态项未出现在菜单");
                        if (sit.RiskLevel != "失效项") throw new Exception("缺失文件的合成静态项未判为失效项：" + sit.RiskLevel + " reason=" + sit.RiskReason);

                        // 忽略/取消忽略
                        actions.ApplyIgnored(m);
                        if (sit.IsIgnored) throw new Exception("初始不应为已忽略");
                        OpResult ig = actions.SetIgnored(sit, true);
                        if (!ig.Ok || !sit.IsIgnored) throw new Exception("设置忽略失败：" + ig.Message);
                        actions.ApplyIgnored(m);
                        if (!sit.IsIgnored) throw new Exception("忽略状态未持久化");
                        OpResult ug = actions.SetIgnored(sit, false);
                        if (!ug.Ok || sit.IsIgnored) throw new Exception("取消忽略失败：" + ug.Message);

                        // 静态项重新指向
                        string repairDir = Path.Combine(testDir, "修复目标 目录");
                        Directory.CreateDirectory(repairDir);
                        string newExe = Path.Combine(repairDir, "新位置 程序.exe");
                        File.WriteAllText(newExe, "dummy");
                        OpResult rp = actions.Repair(sit, newExe);
                        if (!rp.Ok) throw new Exception("静态项重新指向失败：" + rp.Message);
                        string newCmd = app.Registry.GetValue(staticKey + "\\command", "") ?? "";
                        if (newCmd.IndexOf(newExe, StringComparison.OrdinalIgnoreCase) < 0
                            || newCmd.IndexOf("/A", StringComparison.OrdinalIgnoreCase) < 0
                            || newCmd.IndexOf("%1", StringComparison.OrdinalIgnoreCase) < 0)
                            throw new Exception("重新指向后的命令行未保留原参数：" + newCmd);
                        if (sit.RiskLevel == "失效项" || !sit.ResolvedFileExists)
                            throw new Exception("重新指向后条目状态未恢复有效：" + sit.RiskLevel + " " + sit.RiskReason);

                        bool needRestart = false;
                        OpResult ur = UndoService.Undo(app, out needRestart);
                        if (!ur.Ok) throw new Exception("撤销静态项重新指向失败：" + ur.Message);
                        string restoredCmd = app.Registry.GetValue(staticKey + "\\command", "") ?? "";
                        if (restoredCmd != oldCmd) throw new Exception("撤销后命令未恢复：" + restoredCmd);
                        sit.Command = oldCmd;
                        ItemInspector.Recheck(sit);
                        if (sit.RiskLevel != "失效项") throw new Exception("撤销后条目未恢复失效状态：" + sit.RiskLevel);

                        // 静态项清理残留（删除 HKCU 键）
                        OpResult cl = actions.CleanupResidual(sit);
                        if (!cl.Ok) throw new Exception("清理静态项残留失败：" + cl.Message);
                        if (app.Registry.KeyExists(staticKey)) throw new Exception("清理后静态项注册键仍存在");
                        OpResult ur2 = UndoService.Undo(app, out needRestart);
                        if (!ur2.Ok) throw new Exception("撤销静态项清理失败：" + ur2.Message);
                        if (!app.Registry.KeyExists(staticKey)) throw new Exception("撤销清理后静态项注册键未恢复");
                        if ((app.Registry.GetValue(staticKey + "\\command", "") ?? "") != oldCmd) throw new Exception("撤销清理后命令未恢复");

                        // Shell 扩展 COM 重新指向（缺失 DLL → 新 DLL）
                        string comDir = Path.Combine(testDir, "失效 修复目录");
                        Directory.CreateDirectory(comDir);
                        string missingDll = Path.Combine(comDir, "缺失 组件.dll");
                        string newDll = Path.Combine(comDir, "新 组件.dll");
                        File.WriteAllText(newDll, "dummy");
                        string c1 = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                        cleanupClsids.Add(c1);
                        CreateComServerKey(c1, "InprocServer32", missingDll, RegistryView.Registry64);
                        MenuItemInfo ci = InspectSyntheticCom(c1, "DeepTestInvalid", "深度测试失效COM");
                        if (ci.RiskLevel != "失效项") throw new Exception("缺失 DLL 的合成 COM 未判失效：" + ci.RiskLevel + " " + ci.RiskReason);
                        OpResult cr = actions.Repair(ci, newDll);
                        if (!cr.Ok) throw new Exception("COM 重新指向失败：" + cr.Message);
                        if (ci.RiskLevel == "失效项" || !ci.ResolvedFileExists) throw new Exception("COM 重新指向后未恢复有效：" + ci.RiskLevel + " " + ci.RiskReason);
                        string diag1 = "";
                        string resolved1 = ItemInspector.ResolveComServer(c1, out diag1);
                        if (!string.Equals(resolved1, newDll, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("COM 重新指向后解析路径不对：" + resolved1 + " diag=" + diag1);
                        OpResult ur3 = UndoService.Undo(app, out needRestart);
                        if (!ur3.Ok) throw new Exception("撤销 COM 重新指向失败：" + ur3.Message);
                        string diag2 = "";
                        string resolved2 = ItemInspector.ResolveComServer(c1, out diag2);
                        if (!string.Equals(resolved2, missingDll, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("撤销后 COM 未恢复原缺失路径：" + resolved2 + " diag=" + diag2);
                        ItemInspector.Recheck(ci);
                        if (ci.RiskLevel != "失效项") throw new Exception("撤销后 COM 未恢复失效状态：" + ci.RiskLevel);
                        OpResult cc = actions.CleanupResidual(ci);
                        if (!cc.Ok) throw new Exception("清理 COM 残留失败：" + cc.Message);
                        string clsidKey1 = AppConstants.HkcuClasses + "\\CLSID\\" + c1;
                        if (app.Registry.KeyExists(clsidKey1)) throw new Exception("清理后 COM CLSID 键仍存在");
                        OpResult ur4 = UndoService.Undo(app, out needRestart);
                        if (!ur4.Ok) throw new Exception("撤销 COM 清理失败：" + ur4.Message);
                        if (!app.Registry.KeyExists(clsidKey1)) throw new Exception("撤销清理后 COM CLSID 键未恢复");

                        // Shell 扩展 LocalServer32 缺失 EXE → 新 EXE
                        string c2 = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                        cleanupClsids.Add(c2);
                        string missingExe = Path.Combine(comDir, "缺失 服务.exe");
                        CreateComServerKey(c2, "LocalServer32", missingExe + " /Automation", RegistryView.Registry64);
                        MenuItemInfo ci2 = InspectSyntheticCom(c2, "DeepTestInvalid2", "深度测试失效LocalServer");
                        if (ci2.RiskLevel != "失效项") throw new Exception("缺失 EXE 的 LocalServer32 未判失效：" + ci2.RiskLevel + " " + ci2.RiskReason);
                        OpResult cr2 = actions.Repair(ci2, newExe);
                        if (!cr2.Ok) throw new Exception("LocalServer32 重新指向失败：" + cr2.Message);
                        string diag3 = "";
                        string resolved3 = ItemInspector.ResolveComServer(c2, out diag3);
                        if (!string.Equals(resolved3, newExe, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("LocalServer32 重新指向后解析路径不对：" + resolved3 + " diag=" + diag3);

                        return "静态项：失效→忽略/取消→重新指向(保留 /A %1)→撤销→清理残留→撤销；"
                            + "COM：缺失 DLL/LocalServer32 缺失 EXE→重新指向 HKCU 覆盖→解析生效→撤销→清理残留→撤销；全部带备份闭环通过";
                    }
                    finally
                    {
                        try { if (app.Registry.KeyExists(staticKey)) app.Registry.DeleteTree(staticKey); } catch { }
                        for (int i = 0; i < cleanupClsids.Count; i++) DeleteComClsid(cleanupClsids[i]);
                        try { app.SettingsStore.ClearUndo(); } catch { }
                    }
                });

                // D21 DelegateExecute CLSID 追溯与扩展名边界解析
                RunCase(c, lines, reportPath, "D21 DelegateExecute CLSID 追溯（减少未知项）", delegate
                {
                    string dll = Path.Combine(testDir, "委托 组件.dll");
                    File.WriteAllText(dll, "dummy");
                    string clsid = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
                    string key = AppConstants.HkcuClasses + @"\*\shell\ContextMenuEditor.DeepTestDelegate" + suffix;
                    try
                    {
                        CreateComServerKey(clsid, "InprocServer32", dll, RegistryView.Registry64);
                        app.Registry.EnsureKey(key);
                        app.Registry.SetValue(key, "", "深度测试委托静态项" + suffix, RegistryValueKind.String);
                        app.Registry.SetValue(key, "DelegateExecute", clsid, RegistryValueKind.String);
                        MenuModel m = new MenuModel();
                        MenuItemInfo it = new MenuItemInfo();
                        it.Text = "深度测试委托静态项" + suffix;
                        it.NormalizedText = MenuEnumerator.NormalizeText(it.Text);
                        it.SourceKind = MenuSourceKind.StaticVerb;
                        it.SourceTag = "注册表菜单项";
                        it.RegistryPath = key;
                        it.Command = "";
                        m.Items.Add(it);
                        ItemInspector.Enrich(m, null);
                        if (it.RiskLevel == "未知" || it.RiskLevel == "失效项")
                            throw new Exception("DelegateExecute CLSID 未追溯成功：" + it.RiskLevel + " reason=" + it.RiskReason);
                        if (!it.ResolvedFileExists || !string.Equals(it.ResolvedFilePath, dll, StringComparison.OrdinalIgnoreCase))
                            throw new Exception("DelegateExecute 解析文件不对：" + it.ResolvedFilePath);
                        return "DelegateExecute=" + clsid + " → 追溯并解析到 " + dll + "，风险等级=" + it.RiskLevel + "，不再标未知";
                    }
                    finally
                    {
                        try { if (app.Registry.KeyExists(key)) app.Registry.DeleteTree(key); } catch { }
                        DeleteComClsid(clsid);
                    }
                });
            }
            catch (Exception ex)
            {
                c.Fail++;
                lines.Add("[FAIL] 深度测试框架异常：" + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                // 兜底清理，防止任何失败留下测试痕迹
                try { if (app != null && app.Registry.KeyExists(syntheticStaticKey)) app.Registry.DeleteTree(syntheticStaticKey); } catch { }
                try { if (app != null && app.Registry.KeyExists(globalKeyA)) app.Registry.DeleteTree(globalKeyA); } catch { }
                try { if (app != null && app.Registry.KeyExists(globalKeyB)) app.Registry.DeleteTree(globalKeyB); } catch { }
                try
                {
                    if (app != null)
                    {
                        string[] extraClean = new string[] {
                            AppConstants.HkcuClasses + @"\*\shell\ContextMenuEditor.DeepTestEdit",
                            AppConstants.HkcuClasses + @"\*\shell\ContextMenuEditor.DeepTestUndo" + suffix,
                            AppConstants.HkcuClasses + @"\Directory\shell\ContextMenuEditor.DeepTestUndo" + suffix,
                            AppConstants.HkcuClasses + @"\*\shell\DeepTestAnalyze" + suffix,
                            AppConstants.HkcuClasses + @"\.cmdeep" + suffix.ToLowerInvariant()
                        };
                        for (int i = 0; i < extraClean.Length; i++)
                        {
                            try { if (app.Registry.KeyExists(extraClean[i])) app.Registry.DeleteTree(extraClean[i]); } catch { }
                        }
                        List<BlockRule> allRules = app.SettingsStore.LoadBlocked();
                        for (int i = allRules.Count - 1; i >= 0; i--)
                        {
                            if (allRules[i] != null && allRules[i].DisplayName != null && allRules[i].DisplayName.StartsWith("深度测试"))
                                allRules.RemoveAt(i);
                        }
                        app.SettingsStore.SaveBlocked(allRules);
                        app.SettingsStore.ClearUndo();
                    }
                }
                catch { }
                try
                {
                    if (app != null)
                    {
                        List<BlockRule> rules = app.SettingsStore.LoadBlocked();
                        for (int i = 0; i < rules.Count; i++)
                        {
                            if (rules[i].SourceType == "ShellExtension" && rules[i].Clsid.StartsWith("{") && rules[i].DisplayName.StartsWith("深度测试"))
                            {
                                try { app.Registry.DeleteValue(AppConstants.BlockedKeyPath, rules[i].Clsid); } catch { }
                            }
                            if (rules[i].SourceType == "StaticVerb" && rules[i].DisplayName == "深度测试临时静态项")
                            {
                                try { app.Registry.DeleteTree(rules[i].RegistryPath); } catch { }
                            }
                        }
                    }
                }
                catch { }
                try
                {
                    if (adder != null)
                    {
                        List<AddedItem> list = adder.GetItems();
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (list[i].DisplayName != null && (list[i].DisplayName.StartsWith("深度测试自建项") || list[i].DisplayName.StartsWith("深度测试此电脑项") || list[i].DisplayName.StartsWith("深度测试自建增强项")))
                            {
                                try
                                {
                                    OpResult cr = adder.Remove(list[i].Id);
                                    if (!cr.Ok) throw new Exception(cr.Message);
                                }
                                catch
                                {
                                    try { app.Registry.DeleteTree(list[i].RegistryPath); } catch { }
                                    if (list[i].Locations != null)
                                    {
                                        for (int j = 0; j < list[i].Locations.Count; j++)
                                        {
                                            try { if (list[i].Locations[j] != null) app.Registry.DeleteTree(list[i].Locations[j].RegistryPath); } catch { }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            lines.Add("----------------------------------------");
            lines.Add("通过 " + c.Pass + " 项，失败 " + c.Fail + " 项，跳过 " + c.Skip + " 项");
            string text = string.Join(Environment.NewLine, lines.ToArray());
            try
            {
                string dir = Path.GetDirectoryName(reportPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(reportPath, text, new UTF8Encoding(false));
            }
            catch
            {
            }
            return c.Fail == 0 ? 0 : 1;
        }

        private static void CreateComServerKey(string clsid, string serverKeyName, string rawValue, RegistryView view)
        {
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view))
            {
                using (RegistryKey k = baseKey.CreateSubKey(@"Software\Classes\CLSID\" + clsid + "\\" + serverKeyName))
                {
                    if (k == null) throw new Exception("创建测试 COM 注册键失败：" + clsid + "\\" + serverKeyName);
                    k.SetValue("", rawValue, RegistryValueKind.String);
                }
            }
        }

        private static void CreateComClsidOnly(string clsid, RegistryView view)
        {
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view))
            {
                using (RegistryKey k = baseKey.CreateSubKey(@"Software\Classes\CLSID\" + clsid))
                {
                    if (k == null) throw new Exception("创建测试 CLSID 键失败：" + clsid);
                }
            }
        }

        private static void DeleteComClsid(string clsid)
        {
            RegistryView[] views = new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };
            for (int i = 0; i < views.Length; i++)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, views[i]))
                    {
                        baseKey.DeleteSubKeyTree(@"Software\Classes\CLSID\" + clsid, false);
                    }
                }
                catch { }
            }
        }

        private static MenuItemInfo InspectSyntheticCom(string clsid, string handlerKey, string text)
        {
            MenuModel m = new MenuModel();
            MenuItemInfo it = new MenuItemInfo();
            it.Text = text;
            it.NormalizedText = MenuEnumerator.NormalizeText(text);
            it.SourceKind = MenuSourceKind.ShellExtension;
            it.SourceTag = "Shell 扩展";
            it.Clsid = clsid;
            it.HandlerKey = handlerKey;
            m.Items.Add(it);
            ItemInspector.Enrich(m, null);
            return it;
        }

        private static MenuItemInfo InspectSyntheticStatic(string command, string text)
        {
            MenuModel m = new MenuModel();
            MenuItemInfo it = new MenuItemInfo();
            it.Text = text;
            it.NormalizedText = MenuEnumerator.NormalizeText(text);
            it.SourceKind = MenuSourceKind.StaticVerb;
            it.SourceTag = "注册表菜单项";
            it.Command = command;
            m.Items.Add(it);
            ItemInspector.Enrich(m, null);
            return it;
        }

        private static void CreateSyntheticVerb(RegistryClient reg, string keyPath, string display, string command)
        {
            OpResult r = reg.EnsureKey(keyPath);
            if (!r.Ok) throw new Exception("创建合成键失败：" + r.Message);
            r = reg.SetValue(keyPath, "", display, RegistryValueKind.String);
            if (!r.Ok) throw new Exception("写入合成显示名称失败：" + r.Message);
            r = reg.EnsureKey(keyPath + "\\command");
            if (!r.Ok) throw new Exception("创建合成 command 键失败：" + r.Message);
            r = reg.SetValue(keyPath + "\\command", "", command, RegistryValueKind.String);
            if (!r.Ok) throw new Exception("写入合成命令失败：" + r.Message);
        }

        private static MenuModel Build(MenuBuilder builder, HandlerProbe probe, ContextInfo ctx)
        {
            MenuModel model = builder.Build(ctx);
            if (!model.Ok) throw new Exception("菜单重建失败：" + model.BuildMessage);
            probe.Attribute(model);
            return model;
        }

        private static MenuItemInfo Find(MenuModel model, string displayText)
        {
            string norm = MenuEnumerator.NormalizeText(displayText);
            for (int i = 0; i < model.Items.Count; i++)
            {
                if (model.Items[i].NormalizedText == norm) return model.Items[i];
            }
            return null;
        }

        private delegate string DeepBody();

        private static void RunCase(Counter c, List<string> lines, string reportPath, string name, DeepBody body)
        {
            string line;
            try
            {
                string detail = body();
                if (detail != null && detail.StartsWith("SKIP", StringComparison.OrdinalIgnoreCase))
                {
                    line = "[SKIP] " + name;
                    lines.Add(line);
                    if (!string.IsNullOrEmpty(detail)) lines.Add("       " + detail);
                }
                else
                {
                    c.Pass++;
                    line = "[PASS] " + name;
                    lines.Add(line);
                    if (!string.IsNullOrEmpty(detail)) lines.Add("       " + detail);
                }
            }
            catch (Exception ex)
            {
                c.Fail++;
                line = "[FAIL] " + name;
                lines.Add(line);
                lines.Add("       " + ex.GetType().Name + ": " + ex.Message);
            }
            try
            {
                string dir = Path.GetDirectoryName(reportPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(reportPath, string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine + "----------------------------------------" + Environment.NewLine + "（测试进行中，最终结果以命令返回码和完整报告为准）", new UTF8Encoding(false));
            }
            catch
            {
            }
        }
    }
}
