using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace ContextMenuEditor
{
    public class MenuBuilder
    {
        private readonly DiagnosticsLogger _logger;

        public MenuBuilder(DiagnosticsLogger logger)
        {
            _logger = logger;
        }

        public MenuModel Build(ContextInfo context)
        {
            MenuModel model = new MenuModel();
            model.Context = context;
            if (context == null || !context.IsValid)
            {
                model.Ok = false;
                model.BuildMessage = context == null ? "上下文为空" : context.ErrorMessage;
                return model;
            }

            // 确保当前线程已初始化 OLE；命令行测试/无窗口流程中部分第三方 Shell 扩展
            // （例如火绒 HrShredShell.dll）在未初始化 OLE 时会访问冲突崩溃。
            try { NativeMethods.OleInitialize(IntPtr.Zero); } catch { }

            IntPtr absPidl = IntPtr.Zero;
            IntPtr parentUnk = IntPtr.Zero;
            IntPtr folderUnk = IntPtr.Zero;
            IntPtr cmUnk = IntPtr.Zero;
            IntPtr hMenu = IntPtr.Zero;
            IShellFolder parent = null;
            IShellFolder folder = null;
            IContextMenu cm = null;
            try
            {
                uint attrs;
                int hr = NativeMethods.SHParseDisplayName(context.Path, IntPtr.Zero, out absPidl, 0, out attrs);
                if (hr < 0 || absPidl == IntPtr.Zero)
                    throw new InvalidOperationException("SHParseDisplayName 失败，HRESULT=0x" + hr.ToString("X8"));

                IntPtr childPidl;
                Guid iidShell = ShellGuids.IID_IShellFolder;
                hr = NativeMethods.SHBindToParent(absPidl, ref iidShell, out parentUnk, out childPidl);
                if (hr < 0 || parentUnk == IntPtr.Zero)
                    throw new InvalidOperationException("SHBindToParent 失败，HRESULT=0x" + hr.ToString("X8"));

                parent = NativeMethods.FromUnknown<IShellFolder>(parentUnk);
                parentUnk = IntPtr.Zero;
                if (parent == null) throw new InvalidOperationException("无法获取 IShellFolder");

                if (context.Type == ContextType.FolderBackground || context.Type == ContextType.DesktopBackground)
                {
                    Guid iidFolder2 = ShellGuids.IID_IShellFolder;
                    hr = parent.BindToObject(childPidl, IntPtr.Zero, ref iidFolder2, out folderUnk);
                    if (hr < 0 || folderUnk == IntPtr.Zero)
                        throw new InvalidOperationException("BindToObject 失败，HRESULT=0x" + hr.ToString("X8"));
                    folder = NativeMethods.FromUnknown<IShellFolder>(folderUnk);
                    folderUnk = IntPtr.Zero;
                    if (folder == null) throw new InvalidOperationException("无法获取目标文件夹 IShellFolder");

                    Guid iidMenu = ShellGuids.IID_IContextMenu;
                    hr = folder.CreateViewObject(IntPtr.Zero, ref iidMenu, out cmUnk);
                    if (hr < 0 || cmUnk == IntPtr.Zero)
                        throw new InvalidOperationException("CreateViewObject 失败，HRESULT=0x" + hr.ToString("X8"));
                }
                else
                {
                    IntPtr[] pidls = new IntPtr[] { childPidl };
                    Guid iidMenu2 = ShellGuids.IID_IContextMenu;
                    hr = parent.GetUIObjectOf(IntPtr.Zero, 1, pidls, ref iidMenu2, IntPtr.Zero, out cmUnk);
                    if (hr < 0 || cmUnk == IntPtr.Zero)
                        throw new InvalidOperationException("GetUIObjectOf(IContextMenu) 失败，HRESULT=0x" + hr.ToString("X8"));
                }

                cm = NativeMethods.FromUnknown<IContextMenu>(cmUnk);
                cmUnk = IntPtr.Zero;
                if (cm == null) throw new InvalidOperationException("无法获取 IContextMenu");

                hMenu = NativeMethods.CreatePopupMenu();
                if (hMenu == IntPtr.Zero) throw new InvalidOperationException("CreatePopupMenu 失败");

                hr = cm.QueryContextMenu(hMenu, 0, 1, 0x7FFF, NativeMethods.CMF_NORMAL | NativeMethods.CMF_EXPLORE);
                if (hr < 0)
                    throw new InvalidOperationException("QueryContextMenu 失败，HRESULT=0x" + hr.ToString("X8"));

                List<RawMenuEntry> raw = MenuEnumerator.ReadMenu(hMenu);
                int blockIndex = 0;
                for (int i = 0; i < raw.Count; i++)
                {
                    RawMenuEntry e = raw[i];
                    if (e.IsSeparator) { blockIndex++; continue; }
                    MenuItemInfo item = new MenuItemInfo();
                    item.Position = model.Items.Count;
                    item.BlockIndex = blockIndex;
                    item.CommandId = e.CommandId;
                    item.Text = e.Text;
                    item.NormalizedText = e.NormalizedText;
                    item.IsGrayed = e.IsGrayed;
                    item.IconText = MakeIconText(e.Text);
                    item.IsSystem = true;
                    item.IsLocked = true;
                    item.LockReason = "未归因的菜单项";
                    item.SourceTag = "未归因";
                    model.Items.Add(item);
                }

                model.Ok = true;
                model.BuildMessage = model.Items.Count == 0 ? "未读取到菜单项" : "";
            }
            catch (Exception ex)
            {
                model.Ok = false;
                model.BuildMessage = ex.Message;
                _logger.Error("重建右键菜单失败：" + context.DisplayTarget, ex);
            }
            finally
            {
                if (hMenu != IntPtr.Zero) NativeMethods.DestroyMenu(hMenu);
                NativeMethods.SafeReleaseComObject(cm);
                NativeMethods.SafeReleaseComObject(folder);
                NativeMethods.SafeReleaseComObject(parent);
                if (cmUnk != IntPtr.Zero) Marshal.Release(cmUnk);
                if (folderUnk != IntPtr.Zero) Marshal.Release(folderUnk);
                if (parentUnk != IntPtr.Zero) Marshal.Release(parentUnk);
                if (absPidl != IntPtr.Zero) Marshal.FreeCoTaskMem(absPidl);
            }
            return model;
        }

        public static string MakeIconText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "项";
            string t = text.Trim();
            if (t.Length == 0) return "项";
            char c = t[0];
            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) return char.ToUpperInvariant(c).ToString();
            return t.Substring(0, 1);
        }
    }
}
