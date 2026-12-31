using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace ContextMenuEditor
{
    public class SendToEntry
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public string EntryType { get; set; }
        public string Target { get; set; }
        public string Arguments { get; set; }
        public bool IsOurEntry { get; set; }

        public SendToEntry()
        {
            Name = "";
            FullPath = "";
            EntryType = "";
            Target = "";
            Arguments = "";
            IsOurEntry = false;
        }
    }

    public class SendToManager
    {
        private readonly SettingsStore _store;
        private readonly DiagnosticsLogger _logger;

        public SendToManager(SettingsStore store, DiagnosticsLogger logger)
        {
            _store = store;
            _logger = logger;
        }

        public string GetSendToDir()
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
            if (string.IsNullOrEmpty(dir))
                dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "SendTo");
            return dir;
        }

        private static object CreateShortcut(string path)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return null;
            object wsh = Activator.CreateInstance(t);
            return t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, wsh, new object[] { path });
        }

        private static string GetShortcutString(object sc, string name)
        {
            if (sc == null) return "";
            try { return Convert.ToString(sc.GetType().InvokeMember(name, BindingFlags.GetProperty, null, sc, null) ?? ""); }
            catch { return ""; }
        }

        public string OurExePath
        {
            get { return System.Windows.Forms.Application.ExecutablePath; }
        }

        public List<SendToEntry> ListEntries()
        {
            List<SendToEntry> list = new List<SendToEntry>();
            string dir = GetSendToDir();
            if (!Directory.Exists(dir)) return list;
            string[] files;
            try { files = Directory.GetFiles(dir); }
            catch { return list; }
            for (int i = 0; i < files.Length; i++)
            {
                string f = files[i];
                SendToEntry e = new SendToEntry();
                e.FullPath = f;
                e.Name = Path.GetFileNameWithoutExtension(f);
                e.EntryType = Path.GetExtension(f).ToLowerInvariant();
                if (e.EntryType == ".lnk")
                {
                    try
                    {
                        object sc = CreateShortcut(f);
                        e.Target = GetShortcutString(sc, "TargetPath");
                        e.Arguments = GetShortcutString(sc, "Arguments");
                        e.IsOurEntry = (e.Target.IndexOf("现场右键菜单管理器", StringComparison.OrdinalIgnoreCase) >= 0
                            || e.Target.IndexOf("右键菜单现场可视化管理器", StringComparison.OrdinalIgnoreCase) >= 0
                            || e.Target.IndexOf("可视化右键菜单管理", StringComparison.OrdinalIgnoreCase) >= 0
                            || e.Target.IndexOf("右键菜单管理器", StringComparison.OrdinalIgnoreCase) >= 0)
                            && e.Arguments.IndexOf("--sendto", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                    catch { }
                }
                else
                {
                    e.Target = f;
                }
                list.Add(e);
            }
            list.Sort(delegate(SendToEntry a, SendToEntry b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return list;
        }

        public OpResult Remove(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return OpResult.Fail("PATH_EMPTY", "路径为空");
            string dir = GetSendToDir();
            string full = Path.GetFullPath(fullPath);
            string baseDir = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            if (!full.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
                return OpResult.Fail("INVALID_PATH", "只能删除“发送到”文件夹里存在的快捷方式/文件");
            string fileName = Path.GetFileName(full);
            if (string.Equals(fileName, "编辑菜单.lnk", StringComparison.OrdinalIgnoreCase))
                return OpResult.Fail("OUR_ENTRY", "这是本工具的“编辑菜单”入口快捷方式，请在主窗口「入口设置」里关闭，不要在此删除。");

            try
            {
                string qdir = Path.Combine(_store.DataDir, "sendto_quarantine");
                Directory.CreateDirectory(qdir);
                string qname = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "_" + fileName;
                string qpath = Path.Combine(qdir, qname);
                File.Move(full, qpath);
                List<RemovedSendTo> removed = _store.LoadRemovedSendTo();
                RemovedSendTo rec = new RemovedSendTo();
                rec.Id = "SENDTO-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
                rec.Name = Path.GetFileNameWithoutExtension(fileName);
                rec.OriginalPath = full;
                rec.QuarantinePath = qpath;
                rec.RemovedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                removed.Add(rec);
                _store.SaveRemovedSendTo(removed);
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                _logger.Info("已删除发送到项：" + full + " -> " + qpath);
                OpResult ok = OpResult.Success("OK", "已从“发送到”移除：" + rec.Name + "（已移入隔离备份，可随时还原）");
                ok.ItemId = rec.Id;
                return ok;
            }
            catch (Exception ex)
            {
                _logger.Warn("删除发送到项失败：" + ex.Message);
                return OpResult.Fail("REMOVE_FAILED", "移除失败：" + ex.Message);
            }
        }

        public OpResult Restore(string id)
        {
            List<RemovedSendTo> removed = _store.LoadRemovedSendTo();
            RemovedSendTo target = null;
            for (int i = 0; i < removed.Count; i++)
            {
                if (removed[i] != null && string.Equals(removed[i].Id, id, StringComparison.OrdinalIgnoreCase)) { target = removed[i]; break; }
            }
            if (target == null) return OpResult.Fail("NOT_FOUND", "找不到已删除的发送到记录");
            if (!File.Exists(target.QuarantinePath))
                return OpResult.Fail("FILE_MISSING", "隔离备份文件不存在：" + target.QuarantinePath);
            try
            {
                string dir = Path.GetDirectoryName(target.OriginalPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string dest = target.OriginalPath;
                if (File.Exists(dest))
                {
                    string name = Path.GetFileNameWithoutExtension(dest);
                    string ext = Path.GetExtension(dest);
                    dest = Path.Combine(dir, name + "_还原_" + DateTime.Now.ToString("HHmmss") + ext);
                }
                File.Move(target.QuarantinePath, dest);
                removed.Remove(target);
                _store.SaveRemovedSendTo(removed);
                NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                _logger.Info("已还原发送到项：" + dest);
                return OpResult.Success("OK", "已还原发送到项：" + Path.GetFileNameWithoutExtension(dest));
            }
            catch (Exception ex)
            {
                return OpResult.Fail("RESTORE_FAILED", "还原失败：" + ex.Message);
            }
        }

        public List<RemovedSendTo> ListRemoved()
        {
            return _store.LoadRemovedSendTo();
        }
    }
}
