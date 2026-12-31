using System;
using System.Collections.Generic;

namespace ContextMenuEditor
{
    public class SystemMenuPolicyEntry
    {
        public string KeyName;
        public string DisplayName;
        public string Mechanism;      // NegateHandler | BlockClsid | PolicyDword
        public string Clsid;
        public string HandlerSubKey;  // HKCR/HKCU\Software\Classes 下的相对键路径
        public string ValueName;
        public string Note;
        public string SideEffect;
    }

    /// <summary>
    /// 系统项分级保护策略：
    /// 核心系统命令（打开/复制/粘贴/删除/属性等）继续锁定；
    /// 仅对可安全按当前用户隐藏的系统菜单项提供明确、可还原的隐藏方案。
    /// </summary>
    public static class SystemMenuPolicy
    {
        public const string MechanismNegateHandler = "NegateHandler";
        public const string MechanismBlockClsid = "BlockClsid";
        public const string MechanismPolicyDword = "PolicyDword";
        public const string PolicyExplorerKeyPath = "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer";

        private static readonly List<SystemMenuPolicyEntry> Entries = Build();

        private static List<SystemMenuPolicyEntry> Build()
        {
            List<SystemMenuPolicyEntry> list = new List<SystemMenuPolicyEntry>();

            SystemMenuPolicyEntry sendTo = new SystemMenuPolicyEntry();
            sendTo.KeyName = "sendto";
            sendTo.DisplayName = "发送到";
            sendTo.Mechanism = MechanismNegateHandler;
            sendTo.Clsid = "{7BA4C740-9E81-11CF-99D3-00AA004AE837}";
            sendTo.HandlerSubKey = @"AllFilesystemObjects\shellex\ContextMenuHandlers\SendTo";
            sendTo.Note = "在当前用户注册表写同名 handler 覆盖键，并把默认值设为负号 + 原 CLSID，让资源管理器跳过“发送到”处理器；不改 HKLM，不删 SendTo 文件夹。";
            sendTo.SideEffect = "只隐藏右键里的“发送到”整项（其下所有发送目标一起隐藏），SendTo 文件夹快捷方式不会被删除；恢复后原样显示。";
            list.Add(sendTo);

            SystemMenuPolicyEntry share = new SystemMenuPolicyEntry();
            share.KeyName = "share";
            share.DisplayName = "共享";
            share.Mechanism = MechanismBlockClsid;
            share.Clsid = "{e2bf9676-5f8f-435c-97eb-11607a5bedf7}";
            share.HandlerSubKey = @"*\shellex\ContextMenuHandlers\ModernSharing";
            share.Note = "把 Windows 现代共享扩展 CLSID 写入当前用户 Shell Extensions\\Blocked。";
            share.SideEffect = "只隐藏右键“共享”入口，不影响文件共享功能本身；若系统未启用现代共享，可能本来就不显示该项。";
            list.Add(share);

            SystemMenuPolicyEntry giveAccess = new SystemMenuPolicyEntry();
            giveAccess.KeyName = "giveaccess";
            giveAccess.DisplayName = "授予访问权限";
            giveAccess.Mechanism = MechanismBlockClsid;
            giveAccess.Clsid = "{F81E9010-6EA4-11CE-A7FF-00AA003CA9F6}";
            giveAccess.HandlerSubKey = @"*\shellex\ContextMenuHandlers\Sharing";
            giveAccess.Note = "把共享属性处理器 CLSID 写入当前用户 Shell Extensions\\Blocked。";
            giveAccess.SideEffect = "除隐藏右键“授予访问权限”外，文件夹/磁盘属性窗口中的“共享”选项卡也可能一起隐藏；恢复后恢复。";
            list.Add(giveAccess);

            SystemMenuPolicyEntry library = new SystemMenuPolicyEntry();
            library.KeyName = "library";
            library.DisplayName = "包含到库中";
            library.Mechanism = MechanismNegateHandler;
            library.Clsid = "{3dad6c5d-2167-4cae-9914-f99e41c12cfa}";
            library.HandlerSubKey = @"Folder\shellex\ContextMenuHandlers\Library Location";
            library.Note = "在当前用户注册表写同名 handler 覆盖键，并把默认值设为负号 + 原 CLSID，让资源管理器跳过库处理器。";
            library.SideEffect = "只隐藏文件夹右键“包含到库中”入口，不删除已有库；若当前系统/版本本来不显示该项，则无可见变化。";
            list.Add(library);

            SystemMenuPolicyEntry restore = new SystemMenuPolicyEntry();
            restore.KeyName = "restoreprev";
            restore.DisplayName = "还原以前的版本";
            restore.Mechanism = MechanismBlockClsid;
            restore.Clsid = "{596AB062-B4D2-4215-9F74-E9109B0A8153}";
            restore.HandlerSubKey = @"AllFilesystemObjects\shellex\ContextMenuHandlers\{596AB062-B4D2-4215-9F74-E9109B0A8153}";
            restore.Note = "把“以前的版本”属性页处理器 CLSID 写入当前用户 Shell Extensions\\Blocked。";
            restore.SideEffect = "只隐藏右键“还原以前的版本”入口，不影响卷影副本/系统还原点本身。";
            list.Add(restore);

            SystemMenuPolicyEntry customize = new SystemMenuPolicyEntry();
            customize.KeyName = "customizefolder";
            customize.DisplayName = "自定义此文件夹";
            customize.Mechanism = MechanismPolicyDword;
            customize.ValueName = "NoCustomizeThisFolder";
            customize.HandlerSubKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
            customize.Note = "写当前用户策略 NoCustomizeThisFolder=1，让资源管理器隐藏“自定义此文件夹”。";
            customize.SideEffect = "除隐藏右键“自定义此文件夹”外，文件夹/磁盘属性窗口中的“自定义”选项卡也会一起隐藏；恢复后恢复。";
            list.Add(customize);

            return list;
        }

        public static List<SystemMenuPolicyEntry> All()
        {
            return Entries;
        }

        public static SystemMenuPolicyEntry Find(string normalizedText)
        {
            if (string.IsNullOrEmpty(normalizedText)) return null;
            string t = normalizedText.Trim();
            for (int i = 0; i < Entries.Count; i++)
            {
                SystemMenuPolicyEntry e = Entries[i];
                string zh = MenuEnumerator.NormalizeText(e.DisplayName);
                if (t == zh || t == zh + "...") return e;
                if (e.KeyName == "sendto" && t == "sendto") return e;
                if (e.KeyName == "share" && t == "share") return e;
                if (e.KeyName == "giveaccess" && (t == "giveaccessto" || t == "giveaccessto...")) return e;
                if (e.KeyName == "library" && (t == "includeinlibrary" || t == "includeinlibrary...")) return e;
                if (e.KeyName == "restoreprev" && (t == "restorepreviousversions" || t == "restorepreviousversions...")) return e;
                if (e.KeyName == "customizefolder" && (t == "customizethisfolder" || t == "customizethisfolder...")) return e;
            }
            return null;
        }

        public static SystemMenuPolicyEntry FindByKey(string keyName)
        {
            if (string.IsNullOrEmpty(keyName)) return null;
            for (int i = 0; i < Entries.Count; i++)
            {
                if (string.Equals(Entries[i].KeyName, keyName, StringComparison.OrdinalIgnoreCase)) return Entries[i];
            }
            return null;
        }

        public static string GetTargetRegistryPath(SystemMenuPolicyEntry e)
        {
            if (e == null) return "";
            if (e.Mechanism == MechanismBlockClsid) return AppConstants.BlockedKeyPath;
            if (e.Mechanism == MechanismPolicyDword) return PolicyExplorerKeyPath;
            return AppConstants.HkcuClasses + "\\" + e.HandlerSubKey;
        }

        public static string MechanismLabel(string mechanism)
        {
            if (mechanism == MechanismNegateHandler) return "用户级同名 Handler 负 CLSID 覆盖";
            if (mechanism == MechanismBlockClsid) return "Shell Extensions\\Blocked 屏蔽 CLSID";
            if (mechanism == MechanismPolicyDword) return "当前用户策略值";
            return mechanism ?? "";
        }
    }
}
