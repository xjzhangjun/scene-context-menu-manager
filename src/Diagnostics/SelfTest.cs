using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public static class SelfTest
    {
        /// <summary>清理历史自动化测试崩溃可能遗留的 DeepTest 静态菜单项，避免污染用户真实右键菜单。</summary>
        public static int CleanupTestResidues()
        {
            int removed = 0;
            string[] shellRoots = new string[] {
                @"Software\Classes\*\shell",
                @"Software\Classes\Directory\shell",
                @"Software\Classes\Directory\Background\shell",
                @"Software\Classes\DesktopBackground\shell",
                @"Software\Classes\Drive\shell",
                @"Software\Classes\lnkfile\shell",
                @"Software\Classes\exefile\shell",
                @"Software\Classes\CLSID\{20D04FE0-3AEA-1069-A2D8-08002B30309D}\shell",
                @"Software\Classes\CLSID\{645FF040-5081-101B-9F08-00AA002F954E}\shell"
            };
            for (int r = 0; r < shellRoots.Length; r++)
            {
                try
                {
                    using (RegistryKey root = Registry.CurrentUser.OpenSubKey(shellRoots[r], true))
                    {
                        if (root == null) continue;
                        string[] names = root.GetSubKeyNames();
                        for (int i = 0; i < names.Length; i++)
                        {
                            string n = names[i] ?? "";
                            if (n.StartsWith("ContextMenuEditor.DeepTest", StringComparison.OrdinalIgnoreCase)
                                || n.StartsWith("DeepTest", StringComparison.OrdinalIgnoreCase))
                            {
                                try { root.DeleteSubKeyTree(n, false); removed++; } catch { }
                            }
                        }
                    }
                }
                catch { }
            }
            try
            {
                using (RegistryKey cls = Registry.CurrentUser.OpenSubKey(@"Software\Classes", true))
                {
                    if (cls != null)
                    {
                        string[] names = cls.GetSubKeyNames();
                        for (int i = 0; i < names.Length; i++)
                        {
                            string n = names[i] ?? "";
                            if (n.StartsWith(".cmdeep", StringComparison.OrdinalIgnoreCase))
                            {
                                try { cls.DeleteSubKeyTree(n, false); removed++; } catch { }
                            }
                        }
                    }
                }
            }
            catch { }
            return removed;
        }

        public static int Run(string reportPath)
        {
            List<string> lines = new List<string>();
            TestRun run = new TestRun();
            try { CleanupTestResidues(); } catch { }
            string testDir = Path.Combine(Path.GetTempPath(), "ContextMenuEditorSelfTest-" + System.Diagnostics.Process.GetCurrentProcess().Id);
            string testKey = AppConstants.TestRootPath + "\\selftest";
            AppBootstrap app = null;
            try
            {
                if (Directory.Exists(testDir)) Directory.Delete(testDir, true);
                app = AppBootstrap.CreateForTest(testDir);
                lines.Add("现场右键菜单管理器 自检报告");
                lines.Add("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                lines.Add("EXE：" + app.ExePath);
                lines.Add("测试数据目录：" + testDir);
                lines.Add("----------------------------------------");

                RunCase("T01 JSON 设置/屏蔽/自建项往返", reportPath, lines, run, delegate
                {
                    List<BlockRule> rules = new List<BlockRule>();
                    BlockRule r = new BlockRule();
                    r.Id = "BLK-TEST";
                    r.DisplayName = "测试项 中文";
                    r.Clsid = "{11111111-2222-3333-4444-555555555555}";
                    r.SourceType = "ShellExtension";
                    rules.Add(r);
                    app.SettingsStore.SaveBlocked(rules);
                    List<BlockRule> loaded = app.SettingsStore.LoadBlocked();
                    if (loaded.Count != 1 || loaded[0].DisplayName != "测试项 中文" || loaded[0].Clsid != r.Clsid)
                        throw new Exception("BlockRule JSON 往返不一致");

                    List<AddedItem> added = new List<AddedItem>();
                    AddedItem a = new AddedItem();
                    a.Id = "ADD-TEST";
                    a.DisplayName = "用测试工具打开";
                    a.ExePath = "C:\\Windows\\notepad.exe";
                    a.Arguments = "\"%1\"";
                    a.Scope = "allFiles";
                    added.Add(a);
                    app.SettingsStore.SaveAdded(added);
                    List<AddedItem> la = app.SettingsStore.LoadAdded();
                    if (la.Count != 1 || la[0].DisplayName != "用测试工具打开" || la[0].ExePath != a.ExePath)
                        throw new Exception("AddedItem JSON 往返不一致");
                    return "BlockRule / AddedItem 保存与读取一致";
                });

                RunCase("T02 注册表快照/恢复（含子键）", reportPath, lines, run, delegate
                {
                    app.Registry.DeleteTree(testKey);
                    app.Registry.EnsureKey(testKey);
                    app.Registry.SetValue(testKey, "", "before", RegistryValueKind.String);
                    app.Registry.SetValue(testKey, "Number", "7", RegistryValueKind.DWord);
                    app.Registry.EnsureKey(testKey + "\\child");
                    app.Registry.SetValue(testKey + "\\child", "Name", "childValue", RegistryValueKind.String);

                    RegKeySnapshot snap = app.Registry.CaptureSnapshot(testKey);
                    if (!snap.Existed || snap.Values.Count < 2 || snap.SubKeys.Count != 1)
                        throw new Exception("快照内容不完整");

                    app.Registry.SetValue(testKey, "", "after", RegistryValueKind.String);
                    app.Registry.DeleteValue(testKey + "\\child", "Name");
                    app.Registry.SetValue(testKey, "Extra", "shouldBeRemoved", RegistryValueKind.String);

                    OpResult rr = app.Registry.RestoreSnapshot(snap);
                    if (!rr.Ok) throw new Exception(rr.Message);
                    if (app.Registry.GetValue(testKey, "") != "before") throw new Exception("默认值未恢复");
                    if (app.Registry.GetValue(testKey, "Number") != "7") throw new Exception("DWORD 未恢复");
                    if (app.Registry.GetValue(testKey + "\\child", "Name") != "childValue") throw new Exception("子键值未恢复");
                    if (app.Registry.GetValue(testKey, "Extra") != null) throw new Exception("多余值未清除");
                    app.Registry.DeleteTree(testKey);
                    if (app.Registry.KeyExists(testKey)) throw new Exception("测试键清理失败");
                    return "值、DWORD、子键恢复正确，测试键已清理";
                });

                RunCase("T03 备份/还原（BackupStore + .reg 导出）", reportPath, lines, run, delegate
                {
                    app.Registry.DeleteTree(testKey);
                    app.Registry.EnsureKey(testKey);
                    app.Registry.SetValue(testKey, "Mode", "keep", RegistryValueKind.String);
                    BackupRecord rec = app.BackupStore.CreateBackup("selftest", new string[] { testKey }, "自检备份");
                    if (rec.SnapshotFiles.Count != 1 || rec.RegFiles.Count != 1)
                        throw new Exception("备份文件数量异常");
                    if (!File.Exists(Path.Combine(app.BackupStore.BackupDir, rec.BackupId, rec.RegFiles[0])))
                        throw new Exception(".reg 文件未生成");

                    app.Registry.DeleteTree(testKey);
                    if (app.Registry.KeyExists(testKey)) throw new Exception("删除测试键失败");
                    OpResult rr = app.BackupStore.RestoreBackup(rec.BackupId, false);
                    if (!rr.Ok) throw new Exception(rr.Message);
                    if (app.Registry.GetValue(testKey, "Mode") != "keep") throw new Exception("备份还原后值不正确");
                    app.Registry.DeleteTree(testKey);
                    return "备份编号=" + rec.BackupId + "，还原后 Mode=keep";
                });

                RunCase("T04 真实 Shell 菜单重建（临时 .txt 文件）", reportPath, lines, run, delegate
                {
                    Trace(reportPath, "T04-1 before create sample");
                    string sample = Path.Combine(testDir, "样例-右键测试.txt");
                    File.WriteAllText(sample, "context menu self test", Encoding.UTF8);
                    ContextInfo ctx = ContextResolver.FromFile(sample);
                    if (!ctx.IsValid || ctx.Type != ContextType.File) throw new Exception("上下文解析失败");
                    Trace(reportPath, "T04-2 before MenuBuilder.Build path=" + ctx.Path);
                    MenuBuilder builder = new MenuBuilder(app.Logger);
                    MenuModel model = builder.Build(ctx);
                    Trace(reportPath, "T04-3 after MenuBuilder.Build ok=" + model.Ok + " items=" + model.Items.Count + " msg=" + model.BuildMessage);
                    if (!model.Ok) throw new Exception("菜单重建失败：" + model.BuildMessage);
                    if (model.Items.Count == 0) throw new Exception("未读取到任何菜单项");
                    Trace(reportPath, "T04-4 before HandlerProbe.Attribute");
                    HandlerProbe probe = new HandlerProbe(app.Logger);
                    probe.Attribute(model);
                    Trace(reportPath, "T04-5 after HandlerProbe.Attribute");
                    int removable = 0;
                    int locked = 0;
                    bool ownEntryLeaked = false;
                    for (int i = 0; i < model.Items.Count; i++)
                    {
                        if (model.Items[i].IsLocked) locked++; else removable++;
                        if (string.Equals(model.Items[i].VerbName ?? "", AppConstants.EntryKeyName, StringComparison.OrdinalIgnoreCase))
                            ownEntryLeaked = true;
                    }
                    if (ownEntryLeaked) throw new Exception("本工具自己的“编辑菜单”入口仍出现在可管理菜单列表中");
                    StringBuilder detail = new StringBuilder();
                    detail.Append("读取 " + model.Items.Count + " 项，可删除 " + removable + " 项，锁定 " + locked + " 项；样例：");
                    int shown = 0;
                    for (int i = 0; i < model.Items.Count && shown < 8; i++)
                    {
                        MenuItemInfo it = model.Items[i];
                        detail.Append("[");
                        detail.Append(it.Text);
                        detail.Append("|");
                        detail.Append(it.SourceTag);
                        if (!string.IsNullOrEmpty(it.Clsid)) detail.Append("|" + it.Clsid);
                        detail.Append("] ");
                        shown++;
                    }
                    return detail.ToString();
                });

                RunCase("T05 十类入口定义与命令构造", reportPath, lines, run, delegate
                {
                    List<SceneDef> scenes = ShellVerbRegistrar.GetScenes();
                    if (scenes.Count != 10) throw new Exception("入口场景数量不是 10，实际=" + scenes.Count);
                    ShellVerbRegistrar reg = new ShellVerbRegistrar(app.ExePath, app.Registry, app.BackupStore,
                        app.SettingsStore, app.Settings, app.Logger);
                    HashSet<string> ids = new HashSet<string>();
                    for (int i = 0; i < scenes.Count; i++)
                    {
                        if (ids.Contains(scenes[i].Id)) throw new Exception("入口场景 ID 重复：" + scenes[i].Id);
                        ids.Add(scenes[i].Id);
                        string cmd = reg.ExpectedCommand(scenes[i]);
                        if (cmd.IndexOf(app.ExePath, StringComparison.OrdinalIgnoreCase) < 0)
                            throw new Exception("命令中未包含 EXE 路径：" + scenes[i].Id);
                    }
                    string[] need = new string[] { AppConstants.SceneFiles, AppConstants.SceneFolders, AppConstants.SceneFolderBackground,
                        AppConstants.SceneDesktopBackground, AppConstants.SceneDrive, AppConstants.SceneThisPc,
                        AppConstants.SceneLnk, AppConstants.SceneExe, AppConstants.SceneRecycleBin, AppConstants.SceneSendTo };
                    for (int i = 0; i < need.Length; i++)
                        if (!ids.Contains(need[i])) throw new Exception("缺少入口场景：" + need[i]);
                    return "files / folders / folderBackground / desktopBackground / drive / thisPc / lnk / exe / recycleBin / sendTo 共 10 类，命令构造正确";
                });

                RunCase("T06 自建菜单项路径与输入校验", reportPath, lines, run, delegate
                {
                    MenuItemAdder adder = new MenuItemAdder(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
                    string p1 = adder.BuildRegistryPath("allFiles", "ADD-X", new ContextInfo());
                    if (!p1.EndsWith("*\\shell\\ContextMenuEditor.Add.ADD-X", StringComparison.OrdinalIgnoreCase))
                        throw new Exception("allFiles 路径不正确：" + p1);
                    ContextInfo fileCtx = new ContextInfo();
                    fileCtx.Type = ContextType.File;
                    fileCtx.Extension = ".txt";
                    string p2 = adder.BuildRegistryPath("currentExt", "ADD-X", fileCtx);
                    if (p2.IndexOf("SystemFileAssociations\\.txt\\shell\\ContextMenuEditor.Add.ADD-X", StringComparison.OrdinalIgnoreCase) < 0)
                        throw new Exception("currentExt 路径不正确：" + p2);
                    string p3 = adder.BuildRegistryPath("currentFolder", "ADD-X", fileCtx);
                    if (p3.IndexOf("Directory\\shell\\ContextMenuEditor.Add.ADD-X", StringComparison.OrdinalIgnoreCase) < 0)
                        throw new Exception("currentFolder 路径不正确：" + p3);
                    string pThisPc = adder.BuildRegistryPath("thisPc", "ADD-X", new ContextInfo());
                    if (pThisPc.IndexOf("CLSID\\" + AppConstants.ThisPcClsid + "\\shell\\ContextMenuEditor.Add.ADD-X", StringComparison.OrdinalIgnoreCase) < 0)
                        throw new Exception("thisPc 路径不正确：" + pThisPc);

                    AddedItem bad = new AddedItem();
                    bad.DisplayName = "坏路径";
                    bad.ExePath = "C:\\不存在的目录\\not_exists.exe";
                    OpResult r = adder.Save(bad, "allFiles", new ContextInfo(), true);
                    if (r.Ok) throw new Exception("不存在的程序路径被错误接受");
                    return "allFiles/currentExt/currentFolder 路径规则正确；无效 EXE 被拒绝（" + r.Code + "）";
                });

                RunCase("T07 全部按钮均有详细悬停提示", reportPath, lines, run, delegate
                {
                    List<Form> forms = new List<Form>();
                    try
                    {
                        forms.Add(new SetupForm(app));
                        forms.Add(new AddItemDialog(app, new ContextInfo(), null));
                        MenuItemInfo sampleItem = new MenuItemInfo();
                        sampleItem.Text = "提示测试项";
                        sampleItem.RegistryPath = AppConstants.HkcuClasses + "\\*\\shell\\ContextMenuEditorTest.TipSample";
                        forms.Add(new EditStaticItemDialog(sampleItem));
                        forms.Add(new SendToDialog(app));
                        MenuItemInfo invalidItem = new MenuItemInfo();
                        invalidItem.Text = "失效提示测试项";
                        invalidItem.SourceKind = MenuSourceKind.ShellExtension;
                        invalidItem.RegistryPath = AppConstants.HkcuClasses + "\\*\\shellex\\ContextMenuHandlers\\TipSample";
                        invalidItem.RiskLevel = "失效项";
                        forms.Add(new InvalidItemActionsDialog(app, new ContextInfo(), invalidItem,
                            new InvalidItemActions(app.Registry, app.BackupStore, app.SettingsStore, app.Logger)));
                        forms.Add(new InlineEditorForm(app, new ContextInfo()));
                        forms.Add(new AboutDialog(app));

                        int buttonCount = 0;
                        List<string> missing = new List<string>();
                        for (int i = 0; i < forms.Count; i++)
                        {
                            List<Button> buttons = new List<Button>();
                            CollectButtons(forms[i], buttons);
                            for (int j = 0; j < buttons.Count; j++)
                            {
                                buttonCount++;
                                string tip = UiTips.TipOf(buttons[j]);
                                if (string.IsNullOrEmpty(tip) || tip.Trim().Length < 12 || tip.StartsWith("点击执行", StringComparison.Ordinal))
                                    missing.Add(forms[i].Text + " / " + buttons[j].Text + " => " + tip);
                            }
                        }
                        if (buttonCount < 40) throw new Exception("枚举到的按钮数量异常：" + buttonCount);
                        if (missing.Count > 0)
                            throw new Exception("以下 " + missing.Count + " 个按钮缺少详细提示：" + string.Join("；", missing.ToArray()));

                        SetupForm sf = (SetupForm)forms[0];
                        List<Button> sfButtons = new List<Button>();
                        CollectButtons(sf, sfButtons);
                        Button repairBtn = null, installBtn = null, aboutBtn = null;
                        for (int i = 0; i < sfButtons.Count; i++)
                        {
                            if (sfButtons[i].Text == "修复入口 / 重新指向") repairBtn = sfButtons[i];
                            if (sfButtons[i].Text == "安装到右键菜单" || sfButtons[i].Text == "重新安装入口" || sfButtons[i].Text == "补装缺失入口") installBtn = sfButtons[i];
                            if (sfButtons[i].Text == "关于 / 出处") aboutBtn = sfButtons[i];
                        }
                        if (aboutBtn == null || UiTips.TipOf(aboutBtn).IndexOf("低调哥", StringComparison.Ordinal) < 0)
                            throw new Exception("“关于 / 出处”按钮缺失或提示不准确");
                        if (installBtn == null || UiTips.TipOf(installBtn).IndexOf("入口", StringComparison.Ordinal) < 0)
                            throw new Exception("入口安装按钮提示不准确");
                        if (repairBtn == null || UiTips.TipOf(repairBtn).IndexOf("全部 10 类入口", StringComparison.Ordinal) < 0)
                            throw new Exception("“修复入口 / 重新指向”提示缺少详细说明");
                        return "主窗口/现场编辑器/6 个对话框共 " + buttonCount + " 个按钮全部带详细悬停提示；"
                            + "“安装/重新安装入口”提示已说明按勾选场景安装并指向当前程序，"
                            + "“修复入口 / 重新指向”提示已说明对全部 10 类入口重新写入、校验并重新指向当前程序，"
                            + "“关于 / 出处”提示包含作者低调哥";
                    }
                    finally
                    {
                        for (int i = 0; i < forms.Count; i++) { try { forms[i].Dispose(); } catch { } }
                    }
                });

                RunCase("T08 关于/出处与版权反抄袭声明", reportPath, lines, run, delegate
                {
                    using (AboutDialog dlg = new AboutDialog(app))
                    {
                        string aboutText = dlg.InfoText ?? "";
                        string[] must = new string[] {
                            "现场右键菜单管理器", "低调哥", "© 2026 低调哥 保留所有权利", "仅供个人学习与使用",
                            "不得抄袭", "复制", "修改", "二次分发", "转售", "去除署名", "src\\", "data\\"
                        };
                        for (int i = 0; i < must.Length; i++)
                            if (aboutText.IndexOf(must[i], StringComparison.Ordinal) < 0)
                                throw new Exception("关于/出处内容缺少：" + must[i]);
                    }
                    System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                    object[] titleAttrs = asm.GetCustomAttributes(typeof(System.Reflection.AssemblyTitleAttribute), false);
                    object[] companyAttrs = asm.GetCustomAttributes(typeof(System.Reflection.AssemblyCompanyAttribute), false);
                    object[] copyrightAttrs = asm.GetCustomAttributes(typeof(System.Reflection.AssemblyCopyrightAttribute), false);
                    if (titleAttrs.Length == 0 || ((System.Reflection.AssemblyTitleAttribute)titleAttrs[0]).Title != "现场右键菜单管理器")
                        throw new Exception("程序集标题不是新名称");
                    if (companyAttrs.Length == 0 || ((System.Reflection.AssemblyCompanyAttribute)companyAttrs[0]).Company != "低调哥")
                        throw new Exception("程序集作者不是低调哥");
                    if (copyrightAttrs.Length == 0 || ((System.Reflection.AssemblyCopyrightAttribute)copyrightAttrs[0]).Copyright.IndexOf("低调哥", StringComparison.Ordinal) < 0)
                        throw new Exception("程序集版权信息缺少低调哥");
                    return "关于窗口包含名称/版本/低调哥原创/版权/反抄袭许可（不得抄袭、复制、修改、二次分发、转售、去除署名）/源码与数据位置；EXE 元数据标题、作者、版权均已写入";
                });
            }
            catch (Exception ex)
            {
                lines.Add("[FAIL] 自检框架异常：" + ex.Message);
                run.Fail++;
            }
            finally
            {
                try
                {
                    if (app != null) app.Registry.DeleteTree(testKey);
                }
                catch
                {
                }
            }

            lines.Add("----------------------------------------");
            lines.Add("通过 " + run.Pass + " 项，失败 " + run.Fail + " 项");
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
            try
            {
                if (app != null) app.Logger.Info("自检完成：通过=" + run.Pass + " 失败=" + run.Fail);
            }
            catch
            {
            }
            return run.Fail == 0 ? 0 : 1;
        }

        private class TestRun
        {
            public int Pass;
            public int Fail;
        }

        private static void CollectButtons(Control parent, List<Button> result)
        {
            if (parent == null) return;
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control c = parent.Controls[i];
                Button b = c as Button;
                if (b != null) result.Add(b);
                if (c.Controls.Count > 0) CollectButtons(c, result);
            }
        }

        private delegate string TestBody();

        private static void Trace(string reportPath, string message)
        {
            try
            {
                File.AppendAllText(reportPath + ".trace", DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine, new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        private static void RunCase(string name, string reportPath, List<string> lines, TestRun run, TestBody body)
        {
            try
            {
                string detail = body();
                run.Pass++;
                lines.Add("[PASS] " + name);
                if (!string.IsNullOrEmpty(detail)) lines.Add("       " + detail);
            }
            catch (Exception ex)
            {
                run.Fail++;
                lines.Add("[FAIL] " + name);
                lines.Add("       " + ex.GetType().Name + ": " + ex.Message);
            }
            try
            {
                string dir = Path.GetDirectoryName(reportPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(reportPath, string.Join(Environment.NewLine, lines.ToArray()), new UTF8Encoding(false));
            }
            catch
            {
            }
        }
    }
}
