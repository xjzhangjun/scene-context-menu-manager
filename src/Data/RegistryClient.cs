using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public class RegistryClient
    {
        private readonly DiagnosticsLogger _logger;

        public RegistryClient(DiagnosticsLogger logger)
        {
            _logger = logger;
        }

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string p = path.Trim().TrimEnd('\\');
            if (p.StartsWith("HKCU\\", StringComparison.OrdinalIgnoreCase))
                p = AppConstants.Hkcu + "\\" + p.Substring(5);
            return p;
        }

        private static string GetSubPath(string fullPath)
        {
            string p = NormalizePath(fullPath);
            if (!p.StartsWith(AppConstants.Hkcu + "\\", StringComparison.OrdinalIgnoreCase)
                && !p.Equals(AppConstants.Hkcu, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("只支持 HKEY_CURRENT_USER 路径：" + fullPath);
            }
            if (p.Length <= AppConstants.Hkcu.Length) return "";
            return p.Substring(AppConstants.Hkcu.Length + 1);
        }

        public bool IsWriteAllowed(string fullPath)
        {
            string p = NormalizePath(fullPath);
            string classesPrefix = AppConstants.HkcuClasses + "\\";
            string testPrefix = AppConstants.TestRootPath + "\\";
            if (p.Equals(AppConstants.TestRootPath, StringComparison.OrdinalIgnoreCase)
                || p.StartsWith(testPrefix, StringComparison.OrdinalIgnoreCase))
                return true;
            if (p.StartsWith(classesPrefix, StringComparison.OrdinalIgnoreCase))
                return true;
            if (p.Equals(AppConstants.BlockedKeyPath, StringComparison.OrdinalIgnoreCase))
                return true;
            if (p.Equals(AppConstants.FileExtsKeyPath, StringComparison.OrdinalIgnoreCase)
                || p.StartsWith(AppConstants.FileExtsKeyPath + "\\", StringComparison.OrdinalIgnoreCase))
                return true;
            if (p.Equals(SystemMenuPolicy.PolicyExplorerKeyPath, StringComparison.OrdinalIgnoreCase))
                return true;
            return false;
        }

        public bool KeyExists(string fullPath)
        {
            try
            {
                string sub = GetSubPath(fullPath);
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(sub, false))
                {
                    return key != null;
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("读取注册表键失败：" + fullPath + "；" + ex.Message);
                return false;
            }
        }

        public string GetValue(string fullPath, string valueName)
        {
            try
            {
                if (!KeyExists(fullPath)) return null;
                string sub = GetSubPath(fullPath);
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(sub, false))
                {
                    if (key == null) return null;
                    object v = key.GetValue(valueName ?? "", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    if (v == null) return null;
                    if (v is string) return (string)v;
                    if (v is string[]) return string.Join(";", (string[])v);
                    return Convert.ToString(v);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("读取注册表值失败：" + fullPath + " [" + valueName + "]；" + ex.Message);
                return null;
            }
        }

        public Dictionary<string, string> GetValues(string fullPath, bool expandStrings)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!KeyExists(fullPath)) return result;
                string sub = GetSubPath(fullPath);
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(sub, false))
                {
                    if (key == null) return result;
                    RegistryValueOptions opts = expandStrings
                        ? RegistryValueOptions.None
                        : RegistryValueOptions.DoNotExpandEnvironmentNames;
                    string[] names = key.GetValueNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        object v = key.GetValue(names[i], null, opts);
                        result[names[i]] = ConvertValueToString(v);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("枚举注册表值失败：" + fullPath + "；" + ex.Message);
            }
            return result;
        }

        private static string ConvertValueToString(object v)
        {
            if (v == null) return "";
            if (v is string) return (string)v;
            if (v is string[]) return string.Join(";", (string[])v);
            return Convert.ToString(v);
        }

        public string[] GetSubKeyNames(string fullPath)
        {
            try
            {
                if (!KeyExists(fullPath)) return new string[0];
                string sub = GetSubPath(fullPath);
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(sub, false))
                {
                    if (key == null) return new string[0];
                    return key.GetSubKeyNames();
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("枚举子键失败：" + fullPath + "；" + ex.Message);
                return new string[0];
            }
        }

        public OpResult EnsureKey(string fullPath)
        {
            if (!IsWriteAllowed(fullPath))
                return OpResult.Fail("REG_PATH_DENIED", "路径不在允许写入范围内：" + fullPath);
            try
            {
                string sub = GetSubPath(fullPath);
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(sub))
                {
                    if (key == null) return OpResult.Fail("REG_CREATE_FAILED", "无法创建注册表键：" + fullPath);
                }
                return OpResult.Success("OK", "已创建：" + fullPath);
            }
            catch (Exception ex)
            {
                _logger.Error("创建注册表键失败：" + fullPath, ex);
                return OpResult.Fail("REG_CREATE_FAILED", "创建注册表键失败：" + ex.Message);
            }
        }

        public OpResult SetValue(string fullPath, string valueName, string value, RegistryValueKind kind)
        {
            if (!IsWriteAllowed(fullPath))
                return OpResult.Fail("REG_PATH_DENIED", "路径不在允许写入范围内：" + fullPath);
            try
            {
                string sub = GetSubPath(fullPath);
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(sub))
                {
                    if (key == null) return OpResult.Fail("REG_CREATE_FAILED", "无法打开注册表键：" + fullPath);
                    object v = value ?? "";
                    if (kind == RegistryValueKind.DWord)
                    {
                        int num = 0;
                        int.TryParse(Convert.ToString(v), out num);
                        v = num;
                    }
                    else if (kind == RegistryValueKind.QWord)
                    {
                        long num = 0;
                        long.TryParse(Convert.ToString(v), out num);
                        v = num;
                    }
                    key.SetValue(valueName ?? "", v, kind);
                }
                return OpResult.Success("OK", "写入成功");
            }
            catch (Exception ex)
            {
                _logger.Error("写入注册表失败：" + fullPath + " [" + valueName + "]", ex);
                return OpResult.Fail("REG_WRITE_FAILED", "写入注册表失败：" + ex.Message);
            }
        }

        public OpResult DeleteValue(string fullPath, string valueName)
        {
            if (!IsWriteAllowed(fullPath))
                return OpResult.Fail("REG_PATH_DENIED", "路径不在允许写入范围内：" + fullPath);
            try
            {
                if (!KeyExists(fullPath)) return OpResult.Success("OK", "键不存在，无需删除");
                string sub = GetSubPath(fullPath);
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(sub, true))
                {
                    if (key == null) return OpResult.Success("OK", "键不存在，无需删除");
                    if (Array.IndexOf(key.GetValueNames(), valueName ?? "") >= 0)
                    {
                        key.DeleteValue(valueName ?? "", false);
                    }
                }
                return OpResult.Success("OK", "已删除值");
            }
            catch (Exception ex)
            {
                _logger.Error("删除注册表值失败：" + fullPath + " [" + valueName + "]", ex);
                return OpResult.Fail("REG_DELETE_FAILED", "删除注册表值失败：" + ex.Message);
            }
        }

        public OpResult DeleteTree(string fullPath)
        {
            if (!IsWriteAllowed(fullPath))
                return OpResult.Fail("REG_PATH_DENIED", "路径不在允许写入范围内：" + fullPath);
            try
            {
                string p = NormalizePath(fullPath);
                string sub = GetSubPath(p);
                if (sub.Length == 0) return OpResult.Fail("REG_PATH_DENIED", "禁止删除根键");
                int idx = sub.LastIndexOf('\\');
                if (idx < 0)
                {
                    using (RegistryKey root = Registry.CurrentUser.OpenSubKey("", true))
                    {
                        if (root != null) root.DeleteSubKeyTree(sub, false);
                    }
                }
                else
                {
                    string parent = sub.Substring(0, idx);
                    string leaf = sub.Substring(idx + 1);
                    using (RegistryKey parentKey = Registry.CurrentUser.OpenSubKey(parent, true))
                    {
                        if (parentKey != null) parentKey.DeleteSubKeyTree(leaf, false);
                    }
                }
                return OpResult.Success("OK", "已删除：" + fullPath);
            }
            catch (Exception ex)
            {
                _logger.Error("删除注册表键失败：" + fullPath, ex);
                return OpResult.Fail("REG_DELETE_FAILED", "删除注册表键失败：" + ex.Message);
            }
        }

        public RegKeySnapshot CaptureSnapshot(string fullPath)
        {
            RegKeySnapshot snap = new RegKeySnapshot();
            snap.Path = NormalizePath(fullPath);
            try
            {
                string sub = GetSubPath(snap.Path);
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(sub, false))
                {
                    if (key == null)
                    {
                        snap.Existed = false;
                        return snap;
                    }
                    snap.Existed = true;
                    CaptureValuesAndSubKeys(key, snap);
                }
            }
            catch (Exception ex)
            {
                _logger.Error("捕获注册表快照失败：" + fullPath, ex);
                snap.Existed = false;
            }
            return snap;
        }

        private void CaptureValuesAndSubKeys(RegistryKey key, RegKeySnapshot snap)
        {
            string[] names = key.GetValueNames();
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                RegValueSnapshot vs = new RegValueSnapshot();
                vs.Name = name;
                RegistryValueKind kind = RegistryValueKind.String;
                try
                {
                    kind = key.GetValueKind(name);
                    object v = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    vs.Kind = kind.ToString();
                    vs.Data = EncodeValue(v, kind);
                }
                catch
                {
                    vs.Kind = kind.ToString();
                    vs.Data = "";
                }
                snap.Values.Add(vs);
            }
            string[] subNames = key.GetSubKeyNames();
            for (int i = 0; i < subNames.Length; i++)
            {
                string childPath = snap.Path + "\\" + subNames[i];
                RegKeySnapshot child = new RegKeySnapshot();
                child.Path = childPath;
                child.Existed = true;
                using (RegistryKey childKey = key.OpenSubKey(subNames[i], false))
                {
                    if (childKey != null) CaptureValuesAndSubKeys(childKey, child);
                }
                snap.SubKeys.Add(child);
            }
        }

        private static string EncodeValue(object value, RegistryValueKind kind)
        {
            if (value == null) return "";
            switch (kind)
            {
                case RegistryValueKind.Binary:
                    return Convert.ToBase64String((byte[])value);
                case RegistryValueKind.MultiString:
                    return string.Join("\u001E", (string[])value);
                case RegistryValueKind.DWord:
                    return Convert.ToInt64(value).ToString();
                case RegistryValueKind.QWord:
                    return Convert.ToInt64(value).ToString();
                default:
                    return Convert.ToString(value);
            }
        }

        private static object DecodeValue(RegValueSnapshot vs)
        {
            if (vs == null) return "";
            RegistryValueKind kind = RegistryValueKind.String;
            try { kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), vs.Kind, true); }
            catch { kind = RegistryValueKind.String; }
            string data = vs.Data ?? "";
            switch (kind)
            {
                case RegistryValueKind.Binary:
                    return Convert.FromBase64String(data);
                case RegistryValueKind.MultiString:
                    return data.Length == 0 ? new string[0] : data.Split(new string[] { "\u001E" }, StringSplitOptions.None);
                case RegistryValueKind.DWord:
                    long dw;
                    if (long.TryParse(data, out dw)) return unchecked((int)dw);
                    return 0;
                case RegistryValueKind.QWord:
                    long qw;
                    if (long.TryParse(data, out qw)) return qw;
                    return 0L;
                default:
                    return data;
            }
        }

        private static RegistryValueKind ParseKind(string kindName)
        {
            try { return (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), kindName, true); }
            catch { return RegistryValueKind.String; }
        }

        public OpResult RestoreSnapshot(RegKeySnapshot snap)
        {
            if (snap == null) return OpResult.Fail("SNAPSHOT_NULL", "快照为空");
            if (!IsWriteAllowed(snap.Path))
                return OpResult.Fail("REG_PATH_DENIED", "路径不在允许写入范围内：" + snap.Path);
            try
            {
                if (!snap.Existed)
                {
                    return DeleteTree(snap.Path);
                }
                OpResult del = DeleteTree(snap.Path);
                if (!del.Ok && KeyExists(snap.Path)) return del;
                OpResult create = EnsureKey(snap.Path);
                if (!create.Ok) return create;
                string sub = GetSubPath(snap.Path);
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(sub, true))
                {
                    if (key == null) return OpResult.Fail("REG_OPEN_FAILED", "无法打开待恢复键：" + snap.Path);
                    for (int i = 0; i < snap.Values.Count; i++)
                    {
                        RegValueSnapshot vs = snap.Values[i];
                        RegistryValueKind kind = ParseKind(vs.Kind);
                        key.SetValue(vs.Name ?? "", DecodeValue(vs), kind);
                    }
                }
                for (int i = 0; i < snap.SubKeys.Count; i++)
                {
                    OpResult sr = RestoreSnapshot(snap.SubKeys[i]);
                    if (!sr.Ok) return sr;
                }
                return OpResult.Success("OK", "已恢复快照：" + snap.Path);
            }
            catch (Exception ex)
            {
                _logger.Error("恢复注册表快照失败：" + snap.Path, ex);
                return OpResult.Fail("REG_RESTORE_FAILED", "恢复注册表快照失败：" + ex.Message);
            }
        }

        public OpResult ExportRegFile(string fullPath, string filePath)
        {
            try
            {
                RegKeySnapshot snap = CaptureSnapshot(fullPath);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Windows Registry Editor Version 5.00");
                sb.AppendLine();
                if (!snap.Existed)
                {
                    sb.AppendLine("; 备份时该键不存在：" + snap.Path);
                }
                else
                {
                    AppendRegSnapshot(sb, snap);
                }
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(filePath, sb.ToString(), Encoding.Unicode);
                return OpResult.Success("OK", "已导出：" + filePath);
            }
            catch (Exception ex)
            {
                _logger.Error("导出 .reg 失败：" + fullPath, ex);
                return OpResult.Fail("REG_EXPORT_FAILED", "导出 .reg 失败：" + ex.Message);
            }
        }

        private static void AppendRegSnapshot(StringBuilder sb, RegKeySnapshot snap)
        {
            sb.AppendLine("[" + snap.Path + "]");
            for (int i = 0; i < snap.Values.Count; i++)
            {
                RegValueSnapshot vs = snap.Values[i];
                string name = string.IsNullOrEmpty(vs.Name) ? "@" : "\"" + EscapeRegString(vs.Name) + "\"";
                RegistryValueKind kind = ParseKind(vs.Kind);
                string data = vs.Data ?? "";
                if (kind == RegistryValueKind.DWord)
                {
                    long v = 0;
                    long.TryParse(data, out v);
                    sb.AppendLine(name + "=dword:" + ((uint)v).ToString("x8"));
                }
                else if (kind == RegistryValueKind.QWord)
                {
                    long v = 0;
                    long.TryParse(data, out v);
                    sb.AppendLine(name + "=hex(b):" + v.ToString("x16"));
                }
                else if (kind == RegistryValueKind.Binary)
                {
                    byte[] bytes = new byte[0];
                    try { bytes = Convert.FromBase64String(data); } catch { }
                    sb.AppendLine(name + "=hex:" + ToHexBytes(bytes));
                }
                else
                {
                    sb.AppendLine(name + "=\"" + EscapeRegString(data) + "\"");
                }
            }
            sb.AppendLine();
            for (int i = 0; i < snap.SubKeys.Count; i++)
            {
                AppendRegSnapshot(sb, snap.SubKeys[i]);
            }
        }

        private static string EscapeRegString(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string ToHexBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < bytes.Length; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append(bytes[i].ToString("x2"));
            }
            return sb.ToString();
        }
    }
}
