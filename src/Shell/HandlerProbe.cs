using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public class HandlerProbe
    {
        private readonly DiagnosticsLogger _logger;
        private static readonly HashSet<string> SystemLabels = BuildSystemLabels();

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int SHLoadIndirectString(string pszSource, StringBuilder pszOutBuf, int cchOutBuf, IntPtr ppvReserved);

        public HandlerProbe(DiagnosticsLogger logger)
        {
            _logger = logger;
        }

        private static HashSet<string> BuildSystemLabels()
        {
            string[] raw = new string[]
            {
                "打开", "打开(O)", "打开方式", "打印", "编辑", "新建", "查看", "排序方式", "分组依据",
                "刷新", "粘贴", "粘贴快捷方式", "撤销", "剪切", "复制", "复制文件地址", "复制文件路径",
                "创建快捷方式", "删除", "重命名", "属性", "发送到", "还原以前的版本", "授予访问权限",
                "固定到快速访问", "固定到“开始”屏幕", "取消固定", "包含到库中", "共享", "放映幻灯片",
                "旋转", "设为桌面背景", "个性化", "显示设置", "新建文件夹", "在终端中打开",
                "在此处打开 PowerShell 窗口", "格式化", "扫描磁盘", "磁盘清理", "在新窗口中打开",
                "在新标签页中打开", "打开桌面", "显示更多选项", "自定义此文件夹", "添加网络位置",
                "Open", "Open with", "Print", "Edit", "New", "View", "Sort by", "Group by", "Refresh",
                "Paste", "Paste shortcut", "Undo", "Cut", "Copy", "Copy as path", "Create shortcut",
                "Delete", "Rename", "Properties", "Send to", "Restore previous versions", "Give access to",
                "Pin to Quick access", "Pin to Start", "Unpin from Start", "Include in library", "Share",
                "Slideshow", "Rotate right", "Rotate left", "Set as desktop background", "Personalize",
                "Display settings", "New folder", "Open in Terminal", "Format", "Scan", "Disk Cleanup"
            };
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < raw.Length; i++)
            {
                string n = MenuEnumerator.NormalizeText(raw[i]);
                if (!string.IsNullOrEmpty(n)) set.Add(n);
            }
            return set;
        }

        public void Attribute(MenuModel model)
        {
            if (model == null || !model.Ok || model.Context == null) return;
            Stopwatch sw = Stopwatch.StartNew();
            List<StaticVerbSource> staticVerbs = CollectStaticVerbs(model.Context);
            List<ExtSource> exts = CollectShellExtensions(model.Context);
            ProbeEnvironment env = null;
            Dictionary<string, HashSet<string>> produced = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                // 回收站是虚拟命名空间：部分 AllFilesystemObjects 第三方扩展（如火绒 HrShredShell.dll）
                // 在手工实例化并传入虚拟项目数据对象时会崩溃。回收站只做静态项归因，不实例化扩展探测。
                if (exts.Count > 0 && model.Context.Type != ContextType.RecycleBin)
                {
                    env = new ProbeEnvironment(model.Context);
                    for (int i = 0; i < exts.Count; i++)
                    {
                        ExtSource src = exts[i];
                        if (produced.ContainsKey(src.Clsid)) continue;
                        HashSet<string> texts = ProbeOne(env, src.Clsid, _logger);
                        produced[src.Clsid] = texts;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("探测 Shell 扩展失败（不影响主菜单显示）：" + ex.Message);
            }
            finally
            {
                if (env != null) env.Dispose();
            }

            for (int i = 0; i < model.Items.Count; i++)
            {
                MenuItemInfo item = model.Items[i];
                item.IsSystem = false;
                item.IsLocked = true;
                item.SourceKind = MenuSourceKind.Unknown;
                item.Clsid = "";
                item.HandlerKey = "";
                item.RegistryPath = "";
                item.Command = "";
                item.VerbName = "";
                item.CommandFingerprint = "";
                item.GroupId = "";
                item.GroupCount = 1;
                item.SourceTag = "未归因";
                item.LockReason = "未找到来源（可能是系统或第三方动态生成）";

                SystemMenuPolicyEntry safeSys = SystemMenuPolicy.Find(item.NormalizedText);
                if (safeSys != null)
                {
                    item.IsSystem = true;
                    item.IsLocked = false;
                    item.SourceKind = MenuSourceKind.System;
                    item.Clsid = safeSys.Clsid ?? "";
                    item.HandlerKey = safeSys.HandlerSubKey ?? "";
                    item.RegistryPath = SystemMenuPolicy.GetTargetRegistryPath(safeSys);
                    item.SourceTag = "系统项·可隐藏";
                    item.LockReason = "";
                    continue;
                }

                if (SystemLabels.Contains(item.NormalizedText))
                {
                    item.IsSystem = true;
                    item.IsLocked = true;
                    item.SourceKind = MenuSourceKind.System;
                    item.SourceTag = "系统项";
                    item.LockReason = "Windows 核心系统菜单项，保持系统默认（分级保护）";
                    continue;
                }

                ExtMatch extMatch = FindExtensionMatch(item, exts, produced);
                if (extMatch != null)
                {
                    item.IsSystem = false;
                    item.IsLocked = false;
                    item.SourceKind = MenuSourceKind.ShellExtension;
                    item.Clsid = extMatch.Source.Clsid;
                    item.HandlerKey = extMatch.Source.HandlerKey;
                    item.RegistryPath = "HKEY_CLASSES_ROOT\\" + extMatch.Source.RegistryClass + "\\shellex\\ContextMenuHandlers\\" + extMatch.Source.HandlerKey;
                    item.GroupId = "clsid:" + extMatch.Source.Clsid.ToUpperInvariant();
                    item.SourceTag = "Shell 扩展";
                    item.LockReason = "";
                    continue;
                }

                StaticVerbSource sv = FindStaticMatch(item, staticVerbs);
                if (sv != null)
                {
                    item.IsSystem = false;
                    item.IsLocked = false;
                    item.SourceKind = MenuSourceKind.StaticVerb;
                    item.RegistryPath = sv.RegistryPath;
                    item.Command = sv.Command;
                    item.VerbName = sv.VerbName;
                    item.CommandFingerprint = sv.CommandFingerprint;
                    item.GroupId = "static:" + sv.RegistryPath.ToLowerInvariant();
                    item.SourceTag = sv.FromHklm ? "注册表菜单项（HKLM）" : "注册表菜单项";
                    item.LockReason = "";
                }
            }

            // 排除本工具自己的“编辑菜单”入口：它由“入口设置”统一管理，不应作为可删除菜单项展示给用户。
            for (int i = model.Items.Count - 1; i >= 0; i--)
            {
                if (IsOwnEntry(model.Items[i])) model.Items.RemoveAt(i);
            }
            for (int i = 0; i < model.Items.Count; i++) model.Items[i].Position = i;

            // 同一 Shell 扩展在真实菜单里可能按对象动态追加菜单项（直接探测拿不全）。
            // Shell 会为同一扩展分配连续的命令 ID，因此同一分隔块内、与已归因扩展项位置相邻且命令号连续的未知项，归入该扩展。
            for (int pass = 0; pass < model.Items.Count; pass++)
            {
                bool changed = false;
                for (int i = 0; i < model.Items.Count; i++)
                {
                    MenuItemInfo item = model.Items[i];
                    if (item.IsLocked == false || item.SourceKind != MenuSourceKind.Unknown || item.IsSystem) continue;
                    if (item.CommandId == 0 || item.CommandId == uint.MaxValue) continue;
                    MenuItemInfo neighbor = null;
                    if (i > 0 && model.Items[i - 1].BlockIndex == item.BlockIndex) neighbor = model.Items[i - 1];
                    else if (i + 1 < model.Items.Count && model.Items[i + 1].BlockIndex == item.BlockIndex) neighbor = model.Items[i + 1];
                    if (neighbor == null || neighbor.IsLocked || neighbor.SourceKind != MenuSourceKind.ShellExtension
                        || string.IsNullOrEmpty(neighbor.Clsid) || neighbor.CommandId == 0 || neighbor.CommandId == uint.MaxValue)
                        continue;
                    long diff = (long)item.CommandId - (long)neighbor.CommandId;
                    if (diff != 1 && diff != -1) continue;

                    item.IsSystem = false;
                    item.IsLocked = false;
                    item.SourceKind = MenuSourceKind.ShellExtension;
                    item.Clsid = neighbor.Clsid;
                    item.HandlerKey = neighbor.HandlerKey;
                    item.RegistryPath = neighbor.RegistryPath;
                    item.GroupId = "clsid:" + neighbor.Clsid.ToUpperInvariant();
                    item.SourceTag = "Shell 扩展";
                    item.LockReason = "";
                    item.IsInferred = true;
                    changed = true;
                }
                if (!changed) break;
            }

            // 计算同组数量（同一 CLSID 产生的多条菜单）
            Dictionary<string, int> groupCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < model.Items.Count; i++)
            {
                MenuItemInfo it = model.Items[i];
                if (it.IsLocked || string.IsNullOrEmpty(it.GroupId)) continue;
                int c;
                groupCounts.TryGetValue(it.GroupId, out c);
                groupCounts[it.GroupId] = c + 1;
            }
            for (int i = 0; i < model.Items.Count; i++)
            {
                MenuItemInfo it = model.Items[i];
                if (!string.IsNullOrEmpty(it.GroupId))
                {
                    int c;
                    if (groupCounts.TryGetValue(it.GroupId, out c)) it.GroupCount = c;
                }
            }

            ItemInspector.Enrich(model, _logger);
            sw.Stop();
            _logger.Info("归因完成：" + model.Context.DisplayTarget + " | 菜单项=" + model.Items.Count
                + " | 静态源=" + staticVerbs.Count + " | 扩展CLSID=" + exts.Count
                + " | 耗时=" + sw.ElapsedMilliseconds + "ms");
        }

        private static bool IsOwnEntry(MenuItemInfo item)
        {
            if (item == null || item.SourceKind != MenuSourceKind.StaticVerb) return false;
            if (string.Equals(item.VerbName ?? "", AppConstants.EntryKeyName, StringComparison.OrdinalIgnoreCase)) return true;
            string path = item.RegistryPath ?? "";
            return path.EndsWith("\\shell\\" + AppConstants.EntryKeyName, StringComparison.OrdinalIgnoreCase);
        }

        private class ExtMatch
        {
            public ExtSource Source;
        }

        private ExtMatch FindExtensionMatch(MenuItemInfo item, List<ExtSource> exts, Dictionary<string, HashSet<string>> produced)
        {
            for (int i = 0; i < exts.Count; i++)
            {
                HashSet<string> texts;
                if (!produced.TryGetValue(exts[i].Clsid, out texts)) continue;
                if (texts.Contains(item.NormalizedText))
                {
                    ExtMatch m = new ExtMatch();
                    m.Source = exts[i];
                    return m;
                }
            }
            return null;
        }

        private StaticVerbSource FindStaticMatch(MenuItemInfo item, List<StaticVerbSource> statics)
        {
            for (int i = 0; i < statics.Count; i++)
            {
                if (statics[i].Writable && statics[i].NormalizedText == item.NormalizedText)
                    return statics[i];
            }
            for (int i = 0; i < statics.Count; i++)
            {
                if (statics[i].NormalizedText == item.NormalizedText)
                    return statics[i];
            }
            return null;
        }

        public static List<string> GetClassNames(ContextInfo ctx)
        {
            List<string> classes = new List<string>();
            switch (ctx.Type)
            {
                case ContextType.File:
                    classes.Add("*");
                    if (!string.IsNullOrEmpty(ctx.Extension)) classes.Add("SystemFileAssociations\\" + ctx.Extension);
                    if (!string.IsNullOrEmpty(ctx.PerceivedType)) classes.Add("SystemFileAssociations\\" + ctx.PerceivedType);
                    if (!string.IsNullOrEmpty(ctx.ProgId) && !classes.Contains(ctx.ProgId)) classes.Add(ctx.ProgId);
                    classes.Add("AllFilesystemObjects");
                    break;
                case ContextType.Folder:
                    classes.Add("Directory");
                    classes.Add("Folder");
                    classes.Add("AllFilesystemObjects");
                    classes.Add("SystemFileAssociations\\Directory.Audio");
                    classes.Add("SystemFileAssociations\\Directory.Image");
                    classes.Add("SystemFileAssociations\\Directory.Video");
                    break;
                case ContextType.FolderBackground:
                    classes.Add("Directory\\Background");
                    classes.Add("AllFilesystemObjects");
                    break;
                case ContextType.DesktopBackground:
                    classes.Add("DesktopBackground");
                    classes.Add("Directory\\Background");
                    break;
                case ContextType.DriveRoot:
                    classes.Add("Drive");
                    classes.Add("Folder");
                    break;
                case ContextType.ThisPC:
                    classes.Add(AppConstants.ThisPcClassKey);
                    break;
                case ContextType.RecycleBin:
                    classes.Add(AppConstants.RecycleBinClassKey);
                    classes.Add("AllFilesystemObjects");
                    break;
            }
            return classes;
        }

        private class StaticVerbSource
        {
            public string DisplayText;
            public string NormalizedText;
            public string RegistryPath;
            public string Command;
            public string VerbName;
            public string CommandFingerprint;
            public bool Writable;
            public bool FromHklm;
        }

        private class ExtSource
        {
            public string Clsid;
            public string HandlerKey;
            public string RegistryClass;
        }

        private static List<StaticVerbSource> CollectStaticVerbs(ContextInfo ctx)
        {
            List<StaticVerbSource> list = new List<StaticVerbSource>();
            List<string> classes = GetClassNames(ctx);
            for (int i = 0; i < classes.Count; i++)
            {
                CollectStaticFromHive(Registry.CurrentUser, "Software\\Classes\\" + classes[i] + "\\shell",
                    "HKEY_CURRENT_USER\\Software\\Classes\\" + classes[i] + "\\shell", true, list);
                CollectStaticFromHive(Registry.LocalMachine, "SOFTWARE\\Classes\\" + classes[i] + "\\shell",
                    "HKEY_LOCAL_MACHINE\\SOFTWARE\\Classes\\" + classes[i] + "\\shell", false, list);
            }
            return list;
        }

        private static void CollectStaticFromHive(RegistryKey hive, string subPath, string fullRoot, bool writable, List<StaticVerbSource> list)
        {
            try
            {
                string shadowFullRoot = fullRoot;
                if (!writable)
                {
                    string prefix = "SOFTWARE\\Classes\\";
                    if (subPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        string classShell = subPath.Substring(prefix.Length);
                        shadowFullRoot = "HKEY_CURRENT_USER\\Software\\Classes\\" + classShell;
                    }
                }

                using (RegistryKey shell = hive.OpenSubKey(subPath, false))
                {
                    if (shell == null) return;
                    string[] verbs = shell.GetSubKeyNames();
                    for (int i = 0; i < verbs.Length; i++)
                    {
                        string verb = verbs[i];
                        using (RegistryKey vk = shell.OpenSubKey(verb, false))
                        {
                            if (vk == null) continue;
                            if (vk.GetValue("LegacyDisable", null) != null) continue;
                            string display = vk.GetValue("MUIVerb", null) as string;
                            if (string.IsNullOrEmpty(display)) display = vk.GetValue("", null) as string;
                            if (string.IsNullOrEmpty(display)) continue;
                            display = display.Trim();
                            if (display.StartsWith("@", StringComparison.Ordinal))
                            {
                                display = ResolveIndirectString(display);
                                if (string.IsNullOrEmpty(display)) continue;
                            }
                            string norm = MenuEnumerator.NormalizeText(display);
                            if (string.IsNullOrEmpty(norm)) continue;
                            string cmd = "";
                            string del = (vk.GetValue("DelegateExecute", null) as string) ?? "";
                            using (RegistryKey ck = vk.OpenSubKey("command", false))
                            {
                                if (ck != null)
                                {
                                    cmd = (ck.GetValue("", null) as string) ?? "";
                                    if (string.IsNullOrEmpty(del)) del = (ck.GetValue("DelegateExecute", null) as string) ?? "";
                                }
                            }
                            StaticVerbSource s = new StaticVerbSource();
                            s.DisplayText = display;
                            s.NormalizedText = norm;
                            s.RegistryPath = shadowFullRoot + "\\" + verb;
                            s.Command = cmd;
                            s.VerbName = verb;
                            s.CommandFingerprint = StaticVerbFootprint.ComputeCommandFingerprint(cmd, del, display);
                            s.Writable = true;
                            s.FromHklm = !writable;
                            bool dup = false;
                            for (int j = 0; j < list.Count; j++)
                            {
                                if (string.Equals(list[j].RegistryPath, s.RegistryPath, StringComparison.OrdinalIgnoreCase)
                                    && list[j].NormalizedText == s.NormalizedText)
                                {
                                    dup = true;
                                    break;
                                }
                            }
                            if (!dup) list.Add(s);
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static string ResolveIndirectString(string source)
        {
            try
            {
                StringBuilder sb = new StringBuilder(512);
                int hr = SHLoadIndirectString(source, sb, sb.Capacity, IntPtr.Zero);
                if (hr == 0 && sb.Length > 0) return sb.ToString().Trim();
            }
            catch
            {
            }
            return "";
        }

        private static List<ExtSource> CollectShellExtensions(ContextInfo ctx)
        {
            List<ExtSource> result = new List<ExtSource>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> classes = GetClassNames(ctx);
            for (int i = 0; i < classes.Count; i++)
            {
                string cls = classes[i];
                try
                {
                    using (RegistryKey handlers = Registry.ClassesRoot.OpenSubKey(cls + "\\shellex\\ContextMenuHandlers", false))
                    {
                        if (handlers == null) continue;
                        string[] names = handlers.GetSubKeyNames();
                        for (int j = 0; j < names.Length; j++)
                        {
                            string keyName = names[j];
                            using (RegistryKey hk = handlers.OpenSubKey(keyName, false))
                            {
                                if (hk == null) continue;
                                string val = hk.GetValue("", null) as string;
                                if (string.IsNullOrEmpty(val)) continue;
                                string clsid = val.Trim();
                                int semi = clsid.IndexOf(';');
                                if (semi >= 0) clsid = clsid.Substring(0, semi).Trim();
                                Guid g;
                                if (!Guid.TryParse(clsid, out g)) continue;
                                string normClsid = "{" + g.ToString().ToUpperInvariant() + "}";
                                if (seen.Contains(normClsid)) continue;
                                seen.Add(normClsid);
                                ExtSource src = new ExtSource();
                                src.Clsid = normClsid;
                                src.HandlerKey = keyName;
                                src.RegistryClass = cls;
                                result.Add(src);
                            }
                        }
                    }
                }
                catch
                {
                }
            }
            return result;
        }

        private static HashSet<string> ProbeOne(ProbeEnvironment env, string clsid, DiagnosticsLogger logger)
        {
            HashSet<string> texts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IntPtr[] dataCandidates = env.DataObjectPtr != IntPtr.Zero
                ? new IntPtr[] { env.DataObjectPtr, IntPtr.Zero }
                : new IntPtr[] { IntPtr.Zero };

            for (int attempt = 0; attempt < dataCandidates.Length; attempt++)
            {
                IntPtr hMenu = IntPtr.Zero;
                object obj = null;
                try
                {
                    Type t = Type.GetTypeFromCLSID(new Guid(clsid));
                    if (t == null) return texts;
                    obj = Activator.CreateInstance(t);
                    if (obj == null) return texts;

                    IShellExtInit init = obj as IShellExtInit;
                    if (init != null)
                    {
                        int ihr = init.Initialize(env.FolderPidl, dataCandidates[attempt], IntPtr.Zero);
                        if (ihr < 0) continue;
                    }

                    IContextMenu cm = obj as IContextMenu;
                    if (cm == null) continue;
                    hMenu = NativeMethods.CreatePopupMenu();
                    if (hMenu == IntPtr.Zero) continue;
                    int hr = cm.QueryContextMenu(hMenu, 0, 1, 0x7FFF, NativeMethods.CMF_NORMAL | NativeMethods.CMF_EXPLORE);
                    if (hr < 0) continue;

                    List<RawMenuEntry> raw = MenuEnumerator.ReadMenu(hMenu);
                    for (int i = 0; i < raw.Count; i++)
                    {
                        if (raw[i].IsSeparator) continue;
                        if (!string.IsNullOrEmpty(raw[i].NormalizedText)) texts.Add(raw[i].NormalizedText);
                    }
                    if (texts.Count > 0 || attempt == dataCandidates.Length - 1) return texts;
                }
                catch (Exception ex)
                {
                    if (attempt == dataCandidates.Length - 1)
                    {
                        logger.Warn("探测扩展 " + clsid + " 失败：" + ex.GetType().Name + ": " + ex.Message);
                    }
                }
                finally
                {
                    if (hMenu != IntPtr.Zero) NativeMethods.DestroyMenu(hMenu);
                    NativeMethods.SafeReleaseComObject(obj);
                }
            }
            return texts;
        }

        private class ProbeEnvironment : IDisposable
        {
            public IntPtr FolderPidl = IntPtr.Zero;
            public IntPtr DataObjectPtr = IntPtr.Zero;
            private IntPtr _absPidl = IntPtr.Zero;
            private IntPtr _folderPidlOwned = IntPtr.Zero;
            private IntPtr _parentUnk = IntPtr.Zero;
            private IShellFolder _parent;
            private IntPtr _tempUnk = IntPtr.Zero;

            public ProbeEnvironment(ContextInfo ctx)
            {
                uint attrs;
                int hr = NativeMethods.SHParseDisplayName(ctx.Path, IntPtr.Zero, out _absPidl, 0, out attrs);
                if (hr < 0 || _absPidl == IntPtr.Zero)
                    throw new InvalidOperationException("SHParseDisplayName 失败");

                IntPtr childPidl;
                Guid iidShell = ShellGuids.IID_IShellFolder;
                hr = NativeMethods.SHBindToParent(_absPidl, ref iidShell, out _parentUnk, out childPidl);
                if (hr < 0 || _parentUnk == IntPtr.Zero)
                    throw new InvalidOperationException("SHBindToParent 失败");
                _parent = NativeMethods.FromUnknown<IShellFolder>(_parentUnk);
                _parentUnk = IntPtr.Zero;
                if (_parent == null) throw new InvalidOperationException("无法获取父 IShellFolder");

                if (ctx.Type == ContextType.FolderBackground || ctx.Type == ContextType.DesktopBackground)
                {
                    FolderPidl = _absPidl;
                    IntPtr[] pidls = new IntPtr[] { childPidl };
                    Guid iidData = ShellGuids.IID_IDataObject;
                    hr = _parent.GetUIObjectOf(IntPtr.Zero, 1, pidls, ref iidData, IntPtr.Zero, out DataObjectPtr);
                }
                else if (ctx.Type == ContextType.ThisPC || ctx.Type == ContextType.RecycleBin)
                {
                    // “此电脑”/回收站是桌面命名空间下的虚拟文件夹；IShellExtInit 需要的是
                    // 所在父文件夹（桌面）的绝对 PIDL，而不是项目自身 PIDL。
                    // 传错 PIDL 会让部分第三方扩展（如火绒 HrShredShell.dll）在初始化时崩溃。
                    IntPtr desktopPidl = IntPtr.Zero;
                    hr = NativeMethods.SHGetFolderLocation(IntPtr.Zero, 0, IntPtr.Zero, 0, out desktopPidl);
                    if (hr >= 0 && desktopPidl != IntPtr.Zero)
                    {
                        _folderPidlOwned = desktopPidl;
                        FolderPidl = desktopPidl;
                    }
                    else
                    {
                        FolderPidl = _absPidl;
                    }
                    IntPtr[] pidls = new IntPtr[] { childPidl };
                    Guid iidData = ShellGuids.IID_IDataObject;
                    hr = _parent.GetUIObjectOf(IntPtr.Zero, 1, pidls, ref iidData, IntPtr.Zero, out DataObjectPtr);
                    if (hr < 0) DataObjectPtr = IntPtr.Zero;
                }
                else
                {
                    string folderPath = ctx.Type == ContextType.DriveRoot
                        ? ctx.Path
                        : Path.GetDirectoryName(ctx.Path.TrimEnd('\\'));
                    if (string.IsNullOrEmpty(folderPath)) folderPath = ctx.Path;
                    hr = NativeMethods.SHParseDisplayName(folderPath, IntPtr.Zero, out _folderPidlOwned, 0, out attrs);
                    if (hr >= 0 && _folderPidlOwned != IntPtr.Zero) FolderPidl = _folderPidlOwned;
                    else FolderPidl = _absPidl;

                    IntPtr[] pidls = new IntPtr[] { childPidl };
                    Guid iidData2 = ShellGuids.IID_IDataObject;
                    hr = _parent.GetUIObjectOf(IntPtr.Zero, 1, pidls, ref iidData2, IntPtr.Zero, out DataObjectPtr);
                    if (hr < 0) DataObjectPtr = IntPtr.Zero;
                }
            }

            public void Dispose()
            {
                if (DataObjectPtr != IntPtr.Zero)
                {
                    try { Marshal.Release(DataObjectPtr); } catch { }
                    DataObjectPtr = IntPtr.Zero;
                }
                NativeMethods.SafeReleaseComObject(_parent);
                _parent = null;
                if (_parentUnk != IntPtr.Zero) { try { Marshal.Release(_parentUnk); } catch { } _parentUnk = IntPtr.Zero; }
                if (_tempUnk != IntPtr.Zero) { try { Marshal.Release(_tempUnk); } catch { } _tempUnk = IntPtr.Zero; }
                if (_folderPidlOwned != IntPtr.Zero) { try { Marshal.FreeCoTaskMem(_folderPidlOwned); } catch { } _folderPidlOwned = IntPtr.Zero; }
                if (_absPidl != IntPtr.Zero) { try { Marshal.FreeCoTaskMem(_absPidl); } catch { } _absPidl = IntPtr.Zero; }
            }
        }
    }
}
