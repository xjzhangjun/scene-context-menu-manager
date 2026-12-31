using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public class SceneStatus
    {
        public SceneDef Scene { get; set; }
        public bool KeyExists { get; set; }
        public bool Complete { get; set; }
        public bool CommandMatches { get; set; }
        public string ExpectedCommand { get; set; }
        public string ActualCommand { get; set; }
        public string ActualPosition { get; set; }
        public string ActualVerb { get; set; }

        public SceneStatus()
        {
            Scene = new SceneDef();
            ExpectedCommand = "";
            ActualCommand = "";
            ActualPosition = "";
            ActualVerb = "";
        }
    }

    public class ShellVerbRegistrar
    {
        private readonly string _exePath;
        private readonly RegistryClient _registry;
        private readonly BackupStore _backup;
        private readonly SettingsStore _settingsStore;
        private readonly AppSettings _settings;
        private readonly DiagnosticsLogger _logger;

        public ShellVerbRegistrar(string exePath, RegistryClient registry, BackupStore backup,
            SettingsStore settingsStore, AppSettings settings, DiagnosticsLogger logger)
        {
            _exePath = exePath;
            _registry = registry;
            _backup = backup;
            _settingsStore = settingsStore;
            _settings = settings;
            _logger = logger;
        }

        public static List<SceneDef> GetScenes()
        {
            List<SceneDef> list = new List<SceneDef>();
            list.Add(MakeScene(AppConstants.SceneFiles, "所有文件（*）",
                AppConstants.HkcuClasses + @"\*\shell", " --edit \"%1\"", "默认覆盖所有文件类型，含以后新装的未知格式"));
            list.Add(MakeScene(AppConstants.SceneFolders, "文件夹",
                AppConstants.HkcuClasses + @"\Directory\shell", " --edit \"%1\"", "文件夹图标上右键"));
            list.Add(MakeScene(AppConstants.SceneFolderBackground, "文件夹空白处",
                AppConstants.HkcuClasses + @"\Directory\Background\shell", " --background \"%V\"", "打开文件夹后，在空白处右键"));
            list.Add(MakeScene(AppConstants.SceneDesktopBackground, "桌面空白处",
                AppConstants.DesktopBackgroundKey, " --desktop \"%V\"", "桌面空白处右键"));
            list.Add(MakeScene(AppConstants.SceneDrive, "磁盘根目录",
                AppConstants.HkcuClasses + @"\Drive\shell", " --drive \"%1\"", "C:\\、D:\\ 等磁盘图标上右键"));
            list.Add(MakeScene(AppConstants.SceneThisPc, "此电脑图标",
                AppConstants.ThisPcShellKey, " --thispc", "此电脑图标/导航树节点右键（不含内部空白处）"));
            list.Add(MakeScene(AppConstants.SceneLnk, "快捷方式（.lnk）",
                AppConstants.HkcuClasses + @"\lnkfile\shell", " --edit \"%1\"", "桌面/文件夹里的快捷方式图标右键"));
            list.Add(MakeScene(AppConstants.SceneExe, "可执行程序（.exe）",
                AppConstants.HkcuClasses + @"\exefile\shell", " --edit \"%1\"", "exe 程序文件图标上右键"));
            list.Add(MakeScene(AppConstants.SceneRecycleBin, "回收站图标",
                AppConstants.RecycleBinShellKey, " --recyclebin", "桌面回收站图标右键"));
            list.Add(MakeScene(AppConstants.SceneSendTo, "发送到子菜单项",
                "", " --sendto", "在“发送到”子菜单里加入“编辑菜单”快捷方式（发送到文件夹按名称排序，不保证最底部）"));
            return list;
        }

        public static string GetSendToLinkPath()
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
            if (string.IsNullOrEmpty(dir))
                dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Microsoft", "Windows", "SendTo");
            return Path.Combine(dir, "编辑菜单.lnk");
        }

        private static object CreateWshShortcut(string linkPath)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) throw new InvalidOperationException("系统未注册 WScript.Shell，无法创建发送到快捷方式");
            object wsh = Activator.CreateInstance(t);
            return t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, wsh, new object[] { linkPath });
        }

        private static void SetShortcutString(object shortcut, string name, string value)
        {
            if (shortcut == null) return;
            shortcut.GetType().InvokeMember(name, BindingFlags.SetProperty, null, shortcut, new object[] { value ?? "" });
        }

        private static string GetShortcutString(object shortcut, string name)
        {
            if (shortcut == null) return "";
            try
            {
                object v = shortcut.GetType().InvokeMember(name, BindingFlags.GetProperty, null, shortcut, null);
                return Convert.ToString(v ?? "");
            }
            catch
            {
                return "";
            }
        }

        private void EnsureSendToLink()
        {
            string link = GetSendToLinkPath();
            string dir = Path.GetDirectoryName(link);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(link))
            {
                string oldTarget = "";
                string oldArgs = "";
                try
                {
                    object oldSc = CreateWshShortcut(link);
                    oldTarget = GetShortcutString(oldSc, "TargetPath");
                    oldArgs = GetShortcutString(oldSc, "Arguments");
                }
                catch { }
                if (!string.Equals(oldTarget, _exePath, StringComparison.OrdinalIgnoreCase)
                    || oldArgs.IndexOf("--sendto", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    try
                    {
                        Directory.CreateDirectory(_backup.BackupDir);
                        string bak = Path.Combine(_backup.BackupDir, "sendto-link-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".lnk");
                        File.Copy(link, bak, true);
                    }
                    catch { }
                }
            }
            object sc = CreateWshShortcut(link);
            SetShortcutString(sc, "TargetPath", _exePath);
            SetShortcutString(sc, "Arguments", "--sendto");
            SetShortcutString(sc, "WorkingDirectory", Path.GetDirectoryName(_exePath) ?? "");
            SetShortcutString(sc, "Description", "编辑右键菜单（现场右键菜单管理器）");
            SetShortcutString(sc, "IconLocation", _exePath + ",0");
            sc.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
        }

        private void RemoveSendToLink()
        {
            string link = GetSendToLinkPath();
            if (!File.Exists(link)) return;
            try
            {
                object sc = CreateWshShortcut(link);
                string target = GetShortcutString(sc, "TargetPath");
                string args = GetShortcutString(sc, "Arguments");
                if (!string.Equals(target, _exePath, StringComparison.OrdinalIgnoreCase)
                    && args.IndexOf("--sendto", StringComparison.OrdinalIgnoreCase) < 0)
                    return;
                Directory.CreateDirectory(_backup.BackupDir);
                string bak = Path.Combine(_backup.BackupDir, "sendto-link-removed-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".lnk");
                File.Copy(link, bak, true);
                File.Delete(link);
            }
            catch (Exception ex)
            {
                _logger.Warn("删除发送到快捷方式失败：" + ex.Message);
            }
        }

        private bool CheckSendToLink(out string target, out string args)
        {
            target = "";
            args = "";
            string link = GetSendToLinkPath();
            if (!File.Exists(link)) return false;
            try
            {
                object sc = CreateWshShortcut(link);
                target = GetShortcutString(sc, "TargetPath");
                args = GetShortcutString(sc, "Arguments");
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static SceneDef MakeScene(string id, string title, string root, string args, string desc)
        {
            SceneDef s = new SceneDef();
            s.Id = id;
            s.Title = title;
            s.RegistryRoot = root;
            s.Arguments = args;
            s.Description = desc;
            return s;
        }

        public string ExpectedCommand(SceneDef scene)
        {
            return "\"" + _exePath + "\"" + scene.Arguments;
        }

        public SceneStatus CheckScene(SceneDef scene)
        {
            SceneStatus st = new SceneStatus();
            st.Scene = scene;
            st.ExpectedCommand = ExpectedCommand(scene);
            if (string.Equals(scene.Id, AppConstants.SceneSendTo, StringComparison.OrdinalIgnoreCase))
            {
                string target, args;
                st.KeyExists = CheckSendToLink(out target, out args);
                if (st.KeyExists)
                {
                    st.ActualVerb = "编辑菜单";
                    st.ActualPosition = "发送到文件夹（按名称排序）";
                    st.ActualCommand = "\"" + target + "\"" + (string.IsNullOrEmpty(args) ? "" : " " + args);
                }
                st.CommandMatches = st.KeyExists
                    && string.Equals(target, _exePath, StringComparison.OrdinalIgnoreCase)
                    && args.IndexOf("--sendto", StringComparison.OrdinalIgnoreCase) >= 0;
                st.Complete = st.KeyExists && st.CommandMatches;
                return st;
            }
            st.KeyExists = _registry.KeyExists(scene.EntryKeyPath);
            if (st.KeyExists)
            {
                st.ActualVerb = _registry.GetValue(scene.EntryKeyPath, "MUIVerb") ?? "";
                st.ActualPosition = _registry.GetValue(scene.EntryKeyPath, "Position") ?? "";
                st.ActualCommand = _registry.GetValue(scene.EntryKeyPath + "\\command", "") ?? "";
            }
            st.CommandMatches = string.Equals(st.ActualCommand.Trim(), st.ExpectedCommand.Trim(), StringComparison.OrdinalIgnoreCase);
            st.Complete = st.KeyExists
                && st.ActualVerb == AppConstants.EntryVerb
                && st.ActualPosition == "Bottom"
                && st.CommandMatches;
            return st;
        }

        public List<SceneStatus> GetAllStatuses()
        {
            List<SceneStatus> result = new List<SceneStatus>();
            List<SceneDef> scenes = GetScenes();
            for (int i = 0; i < scenes.Count; i++) result.Add(CheckScene(scenes[i]));
            return result;
        }

        public List<string> GetInstalledSceneIds()
        {
            List<string> ids = new List<string>();
            List<SceneStatus> statuses = GetAllStatuses();
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Complete) ids.Add(statuses[i].Scene.Id);
            }
            return ids;
        }

        public bool IsAnyInstalled()
        {
            return GetInstalledSceneIds().Count > 0;
        }

        public OpResult Install(IList<string> selectedSceneIds, string operation, string note)
        {
            List<SceneDef> scenes = GetScenes();
            List<SceneDef> targets = new List<SceneDef>();
            for (int i = 0; i < scenes.Count; i++)
            {
                if (selectedSceneIds == null || selectedSceneIds.Count == 0 || Contains(selectedSceneIds, scenes[i].Id))
                    targets.Add(scenes[i]);
            }
            if (targets.Count == 0) return OpResult.Fail("NO_SCENE", "未选择任何入口场景");

            List<string> keys = new List<string>();
            for (int i = 0; i < targets.Count; i++)
            {
                if (!string.Equals(targets[i].Id, AppConstants.SceneSendTo, StringComparison.OrdinalIgnoreCase))
                    keys.Add(targets[i].EntryKeyPath);
            }
            BackupRecord backup = _backup.CreateBackup(operation, keys, note);

            for (int i = 0; i < targets.Count; i++)
            {
                OpResult r = WriteScene(targets[i]);
                if (!r.Ok)
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail(r.Code, "写入入口失败，已回滚：" + r.Message);
                }
            }

            List<SceneStatus> statuses = GetAllStatuses();
            List<string> installed = new List<string>();
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Complete) installed.Add(statuses[i].Scene.Id);
            }
            for (int i = 0; i < targets.Count; i++)
            {
                SceneStatus st = FindStatus(statuses, targets[i].Id);
                if (st == null || !st.Complete)
                {
                    _backup.RestoreBackup(backup.BackupId, false);
                    return OpResult.Fail("VERIFY_FAILED", "写入后校验失败，已回滚：" + targets[i].Title);
                }
            }

            _settings.EnabledContexts = installed;
            _settings.ExePath = _exePath;
            if (string.IsNullOrEmpty(_settings.InstalledAt)) _settings.InstalledAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            _settingsStore.SaveSettings(_settings);
            NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            _logger.Info("入口安装完成：" + operation + " | 场景=" + targets.Count + " | 备份=" + backup.BackupId);

            OpResult ok = OpResult.Success("OK", "已写入 " + targets.Count + " 个右键入口");
            ok.Detail = backup.BackupId;
            return ok;
        }

        private SceneStatus FindStatus(List<SceneStatus> list, string id)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].Scene.Id == id) return list[i];
            return null;
        }

        private static bool Contains(IList<string> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], id, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private OpResult WriteScene(SceneDef scene)
        {
            if (string.Equals(scene.Id, AppConstants.SceneSendTo, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    EnsureSendToLink();
                    string target, args;
                    if (!CheckSendToLink(out target, out args)
                        || !string.Equals(target, _exePath, StringComparison.OrdinalIgnoreCase))
                        return OpResult.Fail("SENDTO_VERIFY_FAILED", "发送到快捷方式写入后校验失败");
                    return OpResult.Success("OK", "发送到入口写入成功");
                }
                catch (Exception ex)
                {
                    return OpResult.Fail("SENDTO_WRITE_FAILED", "写入发送到快捷方式失败：" + ex.Message);
                }
            }
            string key = scene.EntryKeyPath;
            OpResult r = _registry.EnsureKey(key);
            if (!r.Ok) return r;
            r = _registry.SetValue(key, "MUIVerb", AppConstants.EntryVerb, RegistryValueKind.String);
            if (!r.Ok) return r;
            r = _registry.SetValue(key, "Icon", "\"" + _exePath + "\",0", RegistryValueKind.String);
            if (!r.Ok) return r;
            r = _registry.SetValue(key, "Position", "Bottom", RegistryValueKind.String);
            if (!r.Ok) return r;
            string cmdKey = key + "\\command";
            r = _registry.EnsureKey(cmdKey);
            if (!r.Ok) return r;
            r = _registry.SetValue(cmdKey, "", ExpectedCommand(scene), RegistryValueKind.String);
            return r;
        }

        public OpResult CloseEntry()
        {
            List<SceneDef> scenes = GetScenes();
            List<string> keys = new List<string>();
            for (int i = 0; i < scenes.Count; i++)
            {
                if (!string.Equals(scenes[i].Id, AppConstants.SceneSendTo, StringComparison.OrdinalIgnoreCase))
                    keys.Add(scenes[i].EntryKeyPath);
            }
            BackupRecord backup = _backup.CreateBackup("close-entry", keys, "关闭右键入口（删除前备份）");

            List<string> failed = new List<string>();
            for (int i = 0; i < scenes.Count; i++)
            {
                if (string.Equals(scenes[i].Id, AppConstants.SceneSendTo, StringComparison.OrdinalIgnoreCase))
                {
                    RemoveSendToLink();
                    continue;
                }
                OpResult r = _registry.DeleteTree(scenes[i].EntryKeyPath);
                if (!r.Ok) failed.Add(scenes[i].Title + "：" + r.Message);
            }
            if (failed.Count > 0)
            {
                return OpResult.Fail("CLOSE_PARTIAL", "部分入口关闭失败：" + string.Join("；", failed.ToArray()));
            }
            _settings.EnabledContexts = new List<string>();
            _settingsStore.SaveSettings(_settings);
            NativeMethods.SHChangeNotify(NativeMethods.SHCNE_ASSOCCHANGED, NativeMethods.SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            _logger.Info("右键入口已关闭，备份=" + backup.BackupId);
            OpResult ok = OpResult.Success("OK", "已关闭全部右键入口");
            ok.Detail = backup.BackupId;
            return ok;
        }
    }
}
