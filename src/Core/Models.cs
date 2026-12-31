using System;
using System.Collections.Generic;

namespace ContextMenuEditor
{
    public static class AppConstants
    {
        public const string ProductName = "现场右键菜单管理器";
        public const string AuthorName = "低调哥";
        public const string BuildDate = "2026-12-31";
        public const string OriginText = "低调哥 原创开发";
        public const string CopyrightNotice = "© 2026 低调哥 保留所有权利";
        public const string LicenseNotice = "仅供个人学习与使用；未经作者书面许可，不得抄袭、复制、修改、二次分发、转售、用于商业用途，或去除署名后冒充原创。";
        public const string Version = "1.0.0";
        public const string EntryKeyName = "EditContextMenu";
        public const string EntryVerb = "编辑菜单";
        public const string AddPrefix = "ContextMenuEditor.Add.";
        public const string Hkcu = "HKEY_CURRENT_USER";
        public const string BlockedKeyPath = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
        public const string HkcuClasses = @"HKEY_CURRENT_USER\Software\Classes";
        public const string TestRootPath = @"HKEY_CURRENT_USER\Software\ContextMenuEditorTest";
        public const string DesktopBackgroundKey = @"HKEY_CURRENT_USER\Software\Classes\DesktopBackground\shell";
        public const string ThisPcClsid = "{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
        public const string ThisPcClassKey = @"CLSID\{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
        public const string ThisPcShellKey = @"HKEY_CURRENT_USER\Software\Classes\CLSID\{20D04FE0-3AEA-1069-A2D8-08002B30309D}\shell";
        public const string ThisPcPath = "shell:::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
        public const string RecycleBinClsid = "{645FF040-5081-101B-9F08-00AA002F954E}";
        public const string RecycleBinClassKey = @"CLSID\{645FF040-5081-101B-9F08-00AA002F954E}";
        public const string RecycleBinShellKey = @"HKEY_CURRENT_USER\Software\Classes\CLSID\{645FF040-5081-101B-9F08-00AA002F954E}\shell";
        public const string RecycleBinPath = "shell:::{645FF040-5081-101B-9F08-00AA002F954E}";
        public const string FileExtsKeyPath = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";

        public const string SceneFiles = "files";
        public const string SceneFolders = "folders";
        public const string SceneFolderBackground = "folderBackground";
        public const string SceneDesktopBackground = "desktopBackground";
        public const string SceneDrive = "drive";
        public const string SceneThisPc = "thisPc";
        public const string SceneLnk = "lnk";
        public const string SceneExe = "exe";
        public const string SceneRecycleBin = "recycleBin";
        public const string SceneSendTo = "sendTo";
    }

    public enum ContextType
    {
        File,
        Folder,
        FolderBackground,
        DesktopBackground,
        DriveRoot,
        ThisPC,
        RecycleBin
    }

    public enum MenuSourceKind
    {
        System,
        ShellExtension,
        StaticVerb,
        Unknown
    }

    public class ContextInfo
    {
        public ContextType Type { get; set; }
        public string Path { get; set; }
        public string Extension { get; set; }
        public string ProgId { get; set; }
        public string PerceivedType { get; set; }
        public bool IsValid { get; set; }
        public string ErrorMessage { get; set; }

        public ContextInfo()
        {
            Path = "";
            Extension = "";
            ProgId = "";
            PerceivedType = "";
            IsValid = true;
            ErrorMessage = "";
        }

        public string TypeTitle
        {
            get
            {
                switch (Type)
                {
                    case ContextType.File: return "文件";
                    case ContextType.Folder: return "文件夹";
                    case ContextType.FolderBackground: return "文件夹空白处";
                    case ContextType.DesktopBackground: return "桌面空白处";
                    case ContextType.DriveRoot: return "磁盘根目录";
                    case ContextType.ThisPC: return "此电脑图标";
                    case ContextType.RecycleBin: return "回收站";
                    default: return "对象";
                }
            }
        }

        public string DisplayTarget
        {
            get
            {
                if (string.IsNullOrEmpty(Path)) return TypeTitle;
                if (Type == ContextType.FolderBackground || Type == ContextType.DesktopBackground)
                    return TypeTitle + " · " + Path;
                if (Type == ContextType.ThisPC) return TypeTitle + " · 此电脑";
                if (Type == ContextType.RecycleBin) return TypeTitle + " · 回收站";
                return TypeTitle + " · " + System.IO.Path.GetFileName(Path.TrimEnd('\\'));
            }
        }
    }

    public class MenuItemInfo
    {
        public int Position { get; set; }
        public string Text { get; set; }
        public string NormalizedText { get; set; }
        public bool IsSeparator { get; set; }
        public bool IsSystem { get; set; }
        public bool IsLocked { get; set; }
        public bool IsGrayed { get; set; }
        public MenuSourceKind SourceKind { get; set; }
        public string Clsid { get; set; }
        public string HandlerKey { get; set; }
        public string RegistryPath { get; set; }
        public string Command { get; set; }
        public string GroupId { get; set; }
        public int GroupCount { get; set; }
        public string IconText { get; set; }
        public string SourceTag { get; set; }
        public string LockReason { get; set; }
        public uint CommandId { get; set; }
        public int BlockIndex { get; set; }
        public bool IsInferred { get; set; }
        public string VerbName { get; set; }
        public string CommandFingerprint { get; set; }
        // P0 详情 / 风险 / 失效 / 冲突字段
        public string ResolvedFilePath { get; set; }
        public bool ResolvedFileExists { get; set; }
        public string FileVersion { get; set; }
        public string Publisher { get; set; }
        public string Signature { get; set; }
        public string RiskLevel { get; set; }
        public string RiskReason { get; set; }
        public string ConflictNote { get; set; }
        public bool IsIgnored { get; set; }
        public int AffectedCount { get; set; }
        public string AffectedScopes { get; set; }

        public MenuItemInfo()
        {
            Text = "";
            NormalizedText = "";
            Clsid = "";
            HandlerKey = "";
            RegistryPath = "";
            Command = "";
            GroupId = "";
            IconText = "项";
            SourceTag = "系统项";
            LockReason = "";
            GroupCount = 1;
            VerbName = "";
            CommandFingerprint = "";
            ResolvedFilePath = "";
            ResolvedFileExists = false;
            FileVersion = "";
            Publisher = "";
            Signature = "";
            RiskLevel = "未知";
            RiskReason = "";
            ConflictNote = "";
            IsIgnored = false;
            AffectedCount = 0;
            AffectedScopes = "";
        }
    }

    public class MenuModel
    {
        public ContextInfo Context { get; set; }
        public List<MenuItemInfo> Items { get; set; }
        public string BuildMessage { get; set; }
        public bool Ok { get; set; }

        public MenuModel()
        {
            Items = new List<MenuItemInfo>();
            BuildMessage = "";
            Ok = true;
        }
    }

    public class AppSettings
    {
        public int SchemaVersion { get; set; }
        public string ProductVersion { get; set; }
        public string ExePath { get; set; }
        public string InstalledAt { get; set; }
        public string DataDirMode { get; set; }
        public List<string> EnabledContexts { get; set; }

        public AppSettings()
        {
            SchemaVersion = 1;
            ProductVersion = AppConstants.Version;
            ExePath = "";
            InstalledAt = "";
            DataDirMode = "exe";
            EnabledContexts = new List<string>();
        }
    }

    public class BlockLocation
    {
        public string RegistryPath { get; set; }
        public string Scope { get; set; }
        public string ClassKey { get; set; }
        public string SourceHive { get; set; }
        public bool Applied { get; set; }

        public BlockLocation()
        {
            RegistryPath = "";
            Scope = "";
            ClassKey = "";
            SourceHive = "";
            Applied = true;
        }
    }

    public class BlockRule
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string SourceType { get; set; }
        public string Clsid { get; set; }
        public string HandlerKey { get; set; }
        public string RegistryPath { get; set; }
        public string BlockedAt { get; set; }
        public string State { get; set; }
        public string Note { get; set; }
        public string BackupId { get; set; }
        public string ContextText { get; set; }
        public string VerbName { get; set; }
        public string CommandFingerprint { get; set; }
        public string TargetIdentity { get; set; }
        public List<BlockLocation> Locations { get; set; }
        public List<string> BackupIds { get; set; }

        public BlockRule()
        {
            Id = "";
            DisplayName = "";
            SourceType = "";
            Clsid = "";
            HandlerKey = "";
            RegistryPath = "";
            BlockedAt = "";
            State = "active";
            Note = "";
            BackupId = "";
            ContextText = "";
            VerbName = "";
            CommandFingerprint = "";
            TargetIdentity = "";
            Locations = new List<BlockLocation>();
            BackupIds = new List<string>();
        }
    }

    public class AddedLocation
    {
        public string Scope { get; set; }
        public string RegistryPath { get; set; }

        public AddedLocation()
        {
            Scope = "";
            RegistryPath = "";
        }
    }

    public class AddedItem
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string ExePath { get; set; }
        public string Arguments { get; set; }
        public string IconPath { get; set; }
        public string Scope { get; set; }
        public string RegistryPath { get; set; }
        public string Position { get; set; }
        public string CreatedAt { get; set; }
        public string ContextText { get; set; }
        public List<AddedLocation> Locations { get; set; }
        public bool ShiftOnly { get; set; }
        public bool SeparatorBefore { get; set; }
        public string GroupName { get; set; }

        public AddedItem()
        {
            Id = "";
            DisplayName = "";
            ExePath = "";
            Arguments = "\"%1\"";
            IconPath = "";
            Scope = "allFiles";
            RegistryPath = "";
            Position = "Bottom";
            CreatedAt = "";
            ContextText = "";
            Locations = new List<AddedLocation>();
            ShiftOnly = false;
            SeparatorBefore = false;
            GroupName = "";
        }
    }

    public class RegValueSnapshot
    {
        public string Name { get; set; }
        public string Kind { get; set; }
        public string Data { get; set; }

        public RegValueSnapshot()
        {
            Name = "";
            Kind = "String";
            Data = "";
        }
    }

    public class RegKeySnapshot
    {
        public string Path { get; set; }
        public bool Existed { get; set; }
        public List<RegValueSnapshot> Values { get; set; }
        public List<RegKeySnapshot> SubKeys { get; set; }

        public RegKeySnapshot()
        {
            Path = "";
            Values = new List<RegValueSnapshot>();
            SubKeys = new List<RegKeySnapshot>();
        }
    }

    public class BackupRecord
    {
        public string BackupId { get; set; }
        public string CreatedAt { get; set; }
        public string Operation { get; set; }
        public string Note { get; set; }
        public List<string> Keys { get; set; }
        public List<string> RegFiles { get; set; }
        public List<string> SnapshotFiles { get; set; }

        public BackupRecord()
        {
            BackupId = "";
            CreatedAt = "";
            Operation = "";
            Note = "";
            Keys = new List<string>();
            RegFiles = new List<string>();
            SnapshotFiles = new List<string>();
        }
    }

    public class OpResult
    {
        public bool Ok { get; set; }
        public string Code { get; set; }
        public string Message { get; set; }
        public string Detail { get; set; }
        public string ItemId { get; set; }

        public OpResult()
        {
            Ok = false;
            Code = "";
            Message = "";
            Detail = "";
            ItemId = "";
        }

        public static OpResult Success(string code, string message)
        {
            OpResult r = new OpResult();
            r.Ok = true;
            r.Code = code;
            r.Message = message;
            return r;
        }

        public static OpResult Fail(string code, string message)
        {
            OpResult r = new OpResult();
            r.Ok = false;
            r.Code = code;
            r.Message = message;
            return r;
        }
    }

    public class SceneDef
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string RegistryRoot { get; set; }
        public string Arguments { get; set; }
        public string Description { get; set; }

        public SceneDef()
        {
            Id = "";
            Title = "";
            RegistryRoot = "";
            Arguments = "";
            Description = "";
        }

        public string EntryKeyPath
        {
            get { return RegistryRoot + "\\" + AppConstants.EntryKeyName; }
        }
    }

    public class UndoRecord
    {
        public string Id { get; set; }
        public string CreatedAt { get; set; }
        public string Kind { get; set; }
        public string Description { get; set; }
        public List<string> RuleIds { get; set; }
        public string BackupId { get; set; }
        public string AddedId { get; set; }
        public AddedItem PreviousAdded { get; set; }

        public UndoRecord()
        {
            Id = "";
            CreatedAt = "";
            Kind = "";
            Description = "";
            RuleIds = new List<string>();
            BackupId = "";
            AddedId = "";
            PreviousAdded = null;
        }
    }

    public class NewMenuRule
    {
        public string Id { get; set; }
        public string ClassName { get; set; }
        public string DisplayName { get; set; }
        public string WritablePath { get; set; }
        public string SourceHive { get; set; }
        public string BackupId { get; set; }
        public string BlockedAt { get; set; }

        public NewMenuRule()
        {
            Id = "";
            ClassName = "";
            DisplayName = "";
            WritablePath = "";
            SourceHive = "";
            BackupId = "";
            BlockedAt = "";
        }
    }

    public class RemovedSendTo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string OriginalPath { get; set; }
        public string QuarantinePath { get; set; }
        public string RemovedAt { get; set; }

        public RemovedSendTo()
        {
            Id = "";
            Name = "";
            OriginalPath = "";
            QuarantinePath = "";
            RemovedAt = "";
        }
    }

    public class RemovedOpenWith
    {
        public string Id { get; set; }
        public string Extension { get; set; }
        public string Kind { get; set; }
        public string Name { get; set; }
        public string ValueData { get; set; }
        public string ValueLetter { get; set; }
        public string PreviousMru { get; set; }
        public string BackupId { get; set; }
        public string RemovedAt { get; set; }

        public RemovedOpenWith()
        {
            Id = "";
            Extension = "";
            Kind = "";
            Name = "";
            ValueData = "";
            ValueLetter = "";
            PreviousMru = "";
            BackupId = "";
            RemovedAt = "";
        }
    }

    public class ConfigPackage
    {
        public int SchemaVersion { get; set; }
        public string ProductVersion { get; set; }
        public string ExportedAt { get; set; }
        public string SourceMachine { get; set; }
        public List<BlockRule> BlockedRules { get; set; }
        public List<AddedItem> AddedItems { get; set; }
        public List<NewMenuRule> NewMenuRules { get; set; }

        public ConfigPackage()
        {
            SchemaVersion = 1;
            ProductVersion = AppConstants.Version;
            ExportedAt = "";
            SourceMachine = "";
            BlockedRules = new List<BlockRule>();
            AddedItems = new List<AddedItem>();
            NewMenuRules = new List<NewMenuRule>();
        }
    }

    public class DiagItem
    {
        public string Name { get; set; }
        public string Status { get; set; }
        public string Detail { get; set; }

        public DiagItem()
        {
            Name = "";
            Status = "OK";
            Detail = "";
        }
    }

    public class DiagReport
    {
        public string GeneratedAt { get; set; }
        public List<DiagItem> Items { get; set; }
        public bool HasError { get; set; }

        public DiagReport()
        {
            GeneratedAt = "";
            Items = new List<DiagItem>();
            HasError = false;
        }

        public string ToText()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine("现场右键菜单管理器 诊断报告");
            sb.AppendLine("生成时间：" + GeneratedAt);
            sb.AppendLine("----------------------------------------");
            for (int i = 0; i < Items.Count; i++)
            {
                DiagItem it = Items[i];
                sb.AppendLine("[" + it.Status + "] " + it.Name);
                if (!string.IsNullOrEmpty(it.Detail)) sb.AppendLine("    " + it.Detail);
            }
            sb.AppendLine("----------------------------------------");
            sb.AppendLine(HasError ? "结论：存在异常项，请查看上方详情。" : "结论：未发现异常。");
            return sb.ToString();
        }
    }
}
