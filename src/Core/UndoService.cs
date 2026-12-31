using System;
using System.Collections.Generic;

namespace ContextMenuEditor
{
    public static class UndoService
    {
        public static UndoRecord GetPending(AppBootstrap app)
        {
            if (app == null) return null;
            try { return app.SettingsStore.LoadUndo(); }
            catch { return null; }
        }

        public static void RecordBlock(AppBootstrap app, IList<string> ruleIds, string description)
        {
            if (app == null || ruleIds == null || ruleIds.Count == 0) return;
            UndoRecord rec = new UndoRecord();
            rec.Id = "UNDO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            rec.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            rec.Kind = "block";
            rec.Description = description ?? "禁用/删除菜单项";
            for (int i = 0; i < ruleIds.Count; i++)
            {
                if (!string.IsNullOrEmpty(ruleIds[i]) && !rec.RuleIds.Contains(ruleIds[i]))
                    rec.RuleIds.Add(ruleIds[i]);
            }
            app.SettingsStore.SaveUndo(rec);
        }

        public static OpResult Undo(AppBootstrap app, out bool needExplorerRestart)
        {
            needExplorerRestart = false;
            if (app == null) return OpResult.Fail("APP_NULL", "程序对象为空");
            UndoRecord rec = app.SettingsStore.LoadUndo();
            if (rec == null) return OpResult.Fail("NO_UNDO", "没有可撤销的最近操作");
            try
            {
                MenuItemBlocker blocker = new MenuItemBlocker(app.Registry, app.BackupStore, app.SettingsStore, app.Logger);
                if (rec.Kind == "block")
                {
                    if (rec.RuleIds == null || rec.RuleIds.Count == 0)
                        return OpResult.Fail("UNDO_EMPTY", "撤销记录中没有屏蔽项");
                    List<BlockRule> rules = app.SettingsStore.LoadBlocked();
                    for (int i = 0; i < rec.RuleIds.Count; i++)
                    {
                        string rid = rec.RuleIds[i];
                        BlockRule target = null;
                        for (int j = 0; j < rules.Count; j++)
                        {
                            if (rules[j] != null && rules[j].Id == rid) { target = rules[j]; break; }
                        }
                        if (target == null) continue;
                        if (target.SourceType == "ShellExtension" || target.SourceType == "SystemItem") needExplorerRestart = true;
                        OpResult r = blocker.Restore(rid);
                        if (!r.Ok) return OpResult.Fail("UNDO_FAILED", "撤销失败：" + target.DisplayName + "：" + r.Message);
                    }
                }
                else if (rec.Kind == "static-edit" || rec.Kind == "invalid-repair" || rec.Kind == "invalid-cleanup")
                {
                    if (string.IsNullOrEmpty(rec.BackupId)) return OpResult.Fail("UNDO_NO_BACKUP", "撤销记录缺少备份编号");
                    OpResult rr = app.BackupStore.RestoreBackup(rec.BackupId, false);
                    if (!rr.Ok) return rr;
                    if (rec.Kind == "invalid-repair" || rec.Kind == "invalid-cleanup") needExplorerRestart = true;
                }
                else if (rec.Kind == "added-save" || rec.Kind == "added-remove")
                {
                    List<AddedItem> items = app.SettingsStore.LoadAdded();
                    if (string.IsNullOrEmpty(rec.BackupId)) return OpResult.Fail("UNDO_NO_BACKUP", "撤销记录缺少备份编号");
                    OpResult rr = app.BackupStore.RestoreBackup(rec.BackupId, false);
                    if (!rr.Ok) return rr;
                    if (rec.PreviousAdded == null)
                    {
                        // 撤销“新增”：删除 added.json 中对应记录（注册表已由备份还原）
                        for (int i = items.Count - 1; i >= 0; i--)
                        {
                            if (string.Equals(items[i].Id, rec.AddedId, StringComparison.OrdinalIgnoreCase))
                                items.RemoveAt(i);
                        }
                    }
                    else
                    {
                        bool replaced = false;
                        for (int i = 0; i < items.Count; i++)
                        {
                            if (string.Equals(items[i].Id, rec.PreviousAdded.Id, StringComparison.OrdinalIgnoreCase))
                            {
                                items[i] = rec.PreviousAdded;
                                replaced = true;
                                break;
                            }
                        }
                        if (!replaced) items.Add(rec.PreviousAdded);
                    }
                    app.SettingsStore.SaveAdded(items);
                }
                else
                {
                    return OpResult.Fail("UNDO_UNSUPPORTED", "不支持的撤销类型：" + rec.Kind);
                }
                app.SettingsStore.ClearUndo();
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                app.Logger.Info("已撤销最近操作：" + rec.Description);
                return OpResult.Success("OK", "已撤销：" + rec.Description);
            }
            catch (Exception ex)
            {
                app.Logger.Error("撤销最近操作失败", ex);
                return OpResult.Fail("UNDO_FAILED", "撤销失败：" + ex.Message);
            }
        }
    }
}
