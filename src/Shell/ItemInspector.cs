using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;

namespace ContextMenuEditor
{
    public static class ItemInspector
    {
        private class FileMeta
        {
            public bool Exists;
            public string Version;
            public string Company;
            public string Product;
            public string Signature;
            public bool IsWindows;
            public bool IsMicrosoft;
        }

        private static string _winDir = "";
        private static string WinDir
        {
            get
            {
                if (string.IsNullOrEmpty(_winDir))
                {
                    try { _winDir = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).TrimEnd('\\').ToLowerInvariant(); }
                    catch { _winDir = "c:\\windows"; }
                }
                return _winDir;
            }
        }

        public static void Enrich(MenuModel model, DiagnosticsLogger logger)
        {
            if (model == null || model.Items == null) return;
            Dictionary<string, FileMeta> cache = new Dictionary<string, FileMeta>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < model.Items.Count; i++)
            {
                MenuItemInfo it = model.Items[i];
                try
                {
                    InspectOne(it, cache);
                }
                catch (Exception ex)
                {
                    it.RiskLevel = "未知";
                    it.RiskReason = "解析条目信息失败：" + ex.Message;
                    if (logger != null) logger.Warn("解析菜单项信息失败：" + it.Text + "；" + ex.Message);
                }
            }
        }

        public static void Recheck(MenuItemInfo item)
        {
            if (item == null) return;
            Dictionary<string, FileMeta> cache = new Dictionary<string, FileMeta>(StringComparer.OrdinalIgnoreCase);
            try
            {
                InspectOne(item, cache);
            }
            catch (Exception ex)
            {
                item.RiskLevel = "未知";
                item.RiskReason = "重新检测失败：" + ex.Message;
            }
        }

        private static void InspectOne(MenuItemInfo it, Dictionary<string, FileMeta> cache)
        {
            it.ResolvedFilePath = "";
            it.ResolvedFileExists = false;
            it.FileVersion = "";
            it.Publisher = "";
            it.Signature = "";
            it.ConflictNote = "";
            it.RiskLevel = "未知";
            it.RiskReason = "";

            if (it.SourceKind == MenuSourceKind.System && !it.IsLocked)
            {
                SystemMenuPolicyEntry pol = SystemMenuPolicy.Find(it.NormalizedText);
                it.RiskLevel = "系统项·可隐藏";
                it.RiskReason = pol == null ? "可安全隐藏的系统菜单项（仅当前用户）"
                    : ("可安全隐藏（" + SystemMenuPolicy.MechanismLabel(pol.Mechanism) + "）。" + pol.Note + " 副作用：" + pol.SideEffect);
                return;
            }
            if (it.IsLocked && it.SourceKind == MenuSourceKind.System)
            {
                it.RiskLevel = "系统关键";
                it.RiskReason = "Windows 内置核心系统菜单项，分级保护保持默认";
                return;
            }

            // 冲突/其他工具标记检查
            if (!string.IsNullOrEmpty(it.RegistryPath) && it.SourceKind == MenuSourceKind.StaticVerb)
            {
                try
                {
                    RegistryKey hive = Registry.CurrentUser;
                    string sub = ToUserSubPath(it.RegistryPath);
                    if (!string.IsNullOrEmpty(sub))
                    {
                        using (RegistryKey k = hive.OpenSubKey(sub, false))
                        {
                            if (k != null && k.GetValue("LegacyDisable", null) != null)
                                it.ConflictNote = "注册点已存在 LegacyDisable（可能被其他工具或手工禁用）";
                        }
                    }
                }
                catch { }
            }
            if (!string.IsNullOrEmpty(it.Clsid) && it.SourceKind == MenuSourceKind.ShellExtension)
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                        @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked", false))
                    {
                        if (k != null && k.GetValue(it.Clsid, null) != null)
                            it.ConflictNote = "该 CLSID 在 Shell Extensions\\Blocked 中已被禁用（可能是其他工具写入）";
                    }
                }
                catch { }
            }

            string path = "";
            string resolutionNote = "";
            if (it.SourceKind == MenuSourceKind.ShellExtension)
            {
                if (string.IsNullOrEmpty(it.Clsid))
                {
                    it.RiskLevel = "未知";
                    it.RiskReason = "缺少 Shell 扩展 CLSID，无法判定是否失效";
                    return;
                }
                string diag = "";
                path = ResolveComServer(it.Clsid, out diag);
                if (string.IsNullOrEmpty(path))
                {
                    it.RiskLevel = "未知";
                    it.RiskReason = string.IsNullOrEmpty(diag) ? "无法解析 COM 服务器路径，无法判定是否失效" : diag;
                    return;
                }
                resolutionNote = diag;
            }
            else if (it.SourceKind == MenuSourceKind.StaticVerb)
            {
                string cmd = it.Command ?? "";
                if (string.IsNullOrEmpty(cmd))
                {
                    string del = ReadDelegateExecute(it);
                    if (!string.IsNullOrEmpty(del))
                    {
                        string delTrim = del.Trim();
                        string delPath = "";
                        if (delTrim.StartsWith("{", StringComparison.Ordinal) && delTrim.EndsWith("}", StringComparison.Ordinal))
                        {
                            string delDiag = "";
                            delPath = ResolveComServer(delTrim, out delDiag);
                            if (!string.IsNullOrEmpty(delPath)) resolutionNote = "由 COM 委托执行（DelegateExecute=" + delTrim + "）；" + delDiag;
                        }
                        if (string.IsNullOrEmpty(delPath))
                        {
                            it.RiskLevel = "未知";
                            it.RiskReason = "由系统委托执行（DelegateExecute=" + delTrim + "），未能在本机注册表中解析到来源文件";
                            return;
                        }
                        path = delPath;
                    }
                }
                if (string.IsNullOrEmpty(path))
                {
                    bool confident = false;
                    path = ResolveCommandFileEx(cmd, out confident);
                    if (string.IsNullOrEmpty(path))
                    {
                        it.RiskLevel = "未知";
                        it.RiskReason = "无法从命令行解析出可执行文件路径，无法判定是否失效：" + cmd;
                        return;
                    }
                    if (!confident)
                    {
                        it.RiskLevel = "未知";
                        it.RiskReason = "命令行路径无法可靠解析（不判为失效）：" + cmd;
                        return;
                    }
                    resolutionNote = "命令行原始值：" + cmd;
                }
            }
            else
            {
                it.RiskLevel = "未知";
                it.RiskReason = "未归因菜单项，无法解析来源文件，无法判定是否失效";
                return;
            }

            it.ResolvedFilePath = path;
            FileMeta meta = GetMeta(path, cache);
            it.ResolvedFileExists = meta.Exists;
            if (!meta.Exists)
            {
                it.RiskLevel = "失效项";
                it.RiskReason = "已确认来源文件不存在（可能软件已卸载或路径失效）：" + path
                    + (string.IsNullOrEmpty(resolutionNote) ? "" : "；" + resolutionNote);
                return;
            }
            it.FileVersion = meta.Version;
            it.Publisher = meta.Company;
            if (string.IsNullOrEmpty(it.Publisher)) it.Publisher = meta.Product;
            it.Signature = meta.Signature;
            if (meta.IsWindows || meta.IsMicrosoft)
            {
                it.RiskLevel = "系统组件";
                it.RiskReason = "来自 Windows 系统目录或 Microsoft 签名文件，删除前请确认";
            }
            else
            {
                it.RiskLevel = "第三方";
                it.RiskReason = "由第三方软件注册";
            }
        }

        private static string ToUserSubPath(string fullPath)
        {
            string p = RegistryClient.NormalizePath(fullPath);
            string prefix = AppConstants.Hkcu + "\\";
            if (p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return p.Substring(prefix.Length);
            return "";
        }

        private static string ReadDelegateExecute(MenuItemInfo it)
        {
            if (string.IsNullOrEmpty(it.RegistryPath)) return "";
            try
            {
                string sub = ToUserSubPath(it.RegistryPath);
                if (sub.Length == 0) return "";
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(sub, false))
                {
                    if (k != null)
                    {
                        string v = Convert.ToString(k.GetValue("DelegateExecute", null) ?? "");
                        if (v.Length > 0) return v;
                    }
                }
                using (RegistryKey ck = Registry.CurrentUser.OpenSubKey(sub + "\\command", false))
                {
                    if (ck != null) return Convert.ToString(ck.GetValue("DelegateExecute", null) ?? "");
                }
            }
            catch { }
            return "";
        }

        private static FileMeta GetMeta(string path, Dictionary<string, FileMeta> cache)
        {
            string key = (path ?? "").Trim().ToLowerInvariant();
            FileMeta m;
            if (cache.TryGetValue(key, out m)) return m;
            m = new FileMeta();
            try { m.Exists = File.Exists(path); } catch { m.Exists = false; }
            string fullLower = key;
            try { fullLower = Path.GetFullPath(path).ToLowerInvariant(); } catch { }
            m.IsWindows = fullLower.StartsWith(WinDir + "\\", StringComparison.OrdinalIgnoreCase);
            if (m.Exists)
            {
                try
                {
                    FileVersionInfo vi = FileVersionInfo.GetVersionInfo(path);
                    m.Version = (vi.FileVersion ?? "").Trim();
                    m.Company = (vi.CompanyName ?? "").Trim();
                    m.Product = (vi.ProductName ?? "").Trim();
                    if (m.Company.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0)
                        m.IsMicrosoft = true;
                }
                catch { }
                try
                {
                    X509Certificate cert = X509Certificate.CreateFromSignedFile(path);
                    if (cert != null)
                    {
                        m.Signature = "已签名 · " + (cert.Subject ?? "").Trim();
                        if ((cert.Subject ?? "").IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0)
                            m.IsMicrosoft = true;
                    }
                    else m.Signature = "未签名";
                }
                catch
                {
                    m.Signature = "未签名";
                }
            }
            cache[key] = m;
            return m;
        }

        public static string ResolveComServer(string clsid)
        {
            string diag;
            return ResolveComServer(clsid, out diag);
        }

        public static string ResolveComServer(string clsid, out string diagnostic)
        {
            diagnostic = "";
            if (string.IsNullOrEmpty(clsid))
            {
                diagnostic = "缺少 Shell 扩展 CLSID，无法判定是否失效";
                return "";
            }
            bool sawClsidKey = false;
            bool sawServerKey = false;
            bool sawNonEmptyRaw = false;
            bool sawUnreliableRaw = false;
            string readError = "";
            RegistryView[] views = Environment.Is64BitOperatingSystem
                ? new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 }
                : new RegistryView[] { RegistryView.Default };
            for (int i = 0; i < views.Length; i++)
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, views[i]))
                    {
                        using (RegistryKey ck = baseKey.OpenSubKey("CLSID\\" + clsid, false))
                        {
                            if (ck == null) continue;
                            sawClsidKey = true;
                            string[] names = new string[] { "InprocServer32", "LocalServer32" };
                            for (int j = 0; j < names.Length; j++)
                            {
                                using (RegistryKey sk = ck.OpenSubKey(names[j], false))
                                {
                                    if (sk == null) continue;
                                    sawServerKey = true;
                                    string raw = Convert.ToString(sk.GetValue("", null) ?? "").Trim();
                                    if (raw.Length == 0) continue;
                                    sawNonEmptyRaw = true;
                                    string parsed = "";
                                    if (string.Equals(names[j], "InprocServer32", StringComparison.OrdinalIgnoreCase))
                                    {
                                        // InprocServer32 是 DLL 模块路径，不是命令行，不能按空格拆词
                                        parsed = ResolveModulePath(raw);
                                    }
                                    else
                                    {
                                        bool confident = false;
                                        parsed = ResolveCommandFileEx(raw, out confident);
                                        if (!string.IsNullOrEmpty(parsed) && !confident)
                                        {
                                            sawUnreliableRaw = true;
                                            parsed = "";
                                        }
                                    }
                                    if (!string.IsNullOrEmpty(parsed))
                                    {
                                        diagnostic = names[j] + " 原始值：" + raw;
                                        return parsed;
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    readError = ex.Message;
                }
            }
            if (!string.IsNullOrEmpty(readError))
                diagnostic = "读取 CLSID 注册信息失败（无法判定是否失效）：" + readError;
            else if (!sawClsidKey)
                diagnostic = "未找到 CLSID 注册键（已检查 64/32 位视图），无法判定是否失效：" + clsid;
            else if (!sawServerKey)
                diagnostic = "CLSID 下缺少 InprocServer32 / LocalServer32 注册信息，无法判定是否失效";
            else if (sawUnreliableRaw)
                diagnostic = "COM 服务器命令行无法可靠解析为文件路径（不判为失效）";
            else if (sawNonEmptyRaw)
                diagnostic = "InprocServer32 / LocalServer32 值为空或无法解析，无法判定是否失效";
            else
                diagnostic = "InprocServer32 / LocalServer32 值为空，无法判定是否失效";
            return "";
        }

        public static string ResolveModulePath(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            if (s.StartsWith("@", StringComparison.Ordinal)) s = s.Substring(1).Trim();
            // 去掉末尾形如 ,-123 的资源索引（只有在逗号后是纯整数时才剥离）
            int comma = s.LastIndexOf(',');
            if (comma > 2)
            {
                string after = s.Substring(comma + 1).Trim();
                if (IsIntegerText(after)) s = s.Substring(0, comma).Trim();
            }
            if (s.StartsWith("\"", StringComparison.Ordinal))
            {
                int endQuote = s.IndexOf('"', 1);
                if (endQuote > 1) s = s.Substring(1, endQuote - 1).Trim();
                else s = s.Trim('"');
            }
            try { s = Environment.ExpandEnvironmentVariables(s); } catch { }
            if (s.StartsWith("\\??\\", StringComparison.Ordinal)) s = s.Substring(4);
            return s.Trim();
        }

        private static bool IsIntegerText(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            int start = 0;
            if (s[0] == '-' || s[0] == '+') start = 1;
            if (start >= s.Length) return false;
            for (int i = start; i < s.Length; i++)
            {
                if (s[i] < '0' || s[i] > '9') return false;
            }
            return true;
        }

        public static string ResolveCommandFile(string command)
        {
            bool confident = false;
            return ResolveCommandFileEx(command, out confident);
        }

        public static string ResolveCommandFileEx(string command, out bool confident)
        {
            confident = false;
            if (string.IsNullOrEmpty(command)) return "";
            string c = command.Trim();
            List<string> tokens = SplitCommand(c);
            if (tokens.Count == 0) return "";

            string firstRaw = NormalizeFileToken(tokens[0]);
            string firstBase = "";
            try { firstBase = Path.GetFileName(firstRaw).ToLowerInvariant(); } catch { }
            if ((firstBase == "rundll32.exe" || firstBase == "rundll32") && tokens.Count > 1)
            {
                string dll = TryExtractRundll32Dll(c, out confident);
                if (!string.IsNullOrEmpty(dll)) return dll;
            }

            // 先找“已存在的完整路径前缀”：能正确处理未加引号但含空格的路径 + 参数
            string existing = TryResolveExistingPrefix(c);
            if (!string.IsNullOrEmpty(existing))
            {
                confident = true;
                return existing;
            }

            // 以引号开头：引号内即明确路径（即使文件不存在，也属于可确认缺失）
            if (c.StartsWith("\"", StringComparison.Ordinal))
            {
                int endQuote = c.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    string quoted = NormalizeFileToken(c.Substring(1, endQuote - 1));
                    return ResolveFilePathToken(quoted, out confident);
                }
            }

            // 未加引号但没有引号歧义的缺失路径：按可执行扩展名边界截取完整路径
            // 例如 C:\缺失 目录\我的 程序.exe "%1" → 完整缺失路径 C:\缺失 目录\我的 程序.exe
            string boundary = TryResolveByExtensionBoundary(c);
            if (!string.IsNullOrEmpty(boundary))
            {
                confident = true;
                return boundary;
            }

            string exe = NormalizeFileToken(tokens[0]);
            if (string.IsNullOrEmpty(exe)) return "";
            if (exe.IndexOf('\\') < 0 && exe.IndexOf('/') < 0)
            {
                string found = FindBareExecutable(exe);
                if (!string.IsNullOrEmpty(found))
                {
                    confident = true;
                    return found;
                }
                // 裸命令名未找到：可能依赖 Explorer 的搜索路径，保守归为无法确认
                return exe;
            }
            if (tokens.Count == 1 || HasExecutableExtension(exe))
            {
                confident = true;
                return exe;
            }
            // 未加引号、路径含空格、文件又不存在且后面还有参数：首个 token 只是残缺路径，不能判失效
            return exe;
        }

        private static string TryResolveByExtensionBoundary(string command)
        {
            if (string.IsNullOrEmpty(command)) return "";
            string c = command.Trim();
            if (c.StartsWith("\"", StringComparison.Ordinal)) return "";
            string[] exts = new string[] { ".exe", ".dll", ".com", ".bat", ".cmd", ".scr", ".cpl", ".msi" };
            int bestEnd = -1;
            for (int i = 0; i < exts.Length; i++)
            {
                int from = 0;
                while (from < c.Length)
                {
                    int idx = c.IndexOf(exts[i], from, StringComparison.OrdinalIgnoreCase);
                    if (idx < 0) break;
                    int end = idx + exts[i].Length;
                    bool boundaryOk = end >= c.Length || c[end] == ' ' || c[end] == '\t' || c[end] == '"';
                    if (boundaryOk)
                    {
                        if (bestEnd < 0 || end < bestEnd) bestEnd = end;
                        break;
                    }
                    from = idx + 1;
                }
            }
            if (bestEnd <= 0) return "";
            string cand = NormalizeFileToken(c.Substring(0, bestEnd));
            if (cand.IndexOf('\\') < 0 && cand.IndexOf('/') < 0) return "";
            return cand;
        }

        private static string ResolveFilePathToken(string token, out bool confident)
        {
            confident = false;
            if (string.IsNullOrEmpty(token)) return "";
            if (token.IndexOf('\\') < 0 && token.IndexOf('/') < 0)
            {
                string found = FindBareExecutable(token);
                if (!string.IsNullOrEmpty(found))
                {
                    confident = true;
                    return found;
                }
                return token;
            }
            confident = true;
            return token;
        }

        private static string TryResolveExistingPrefix(string command)
        {
            string c = command.Trim();
            if (c.Length == 0) return "";
            if (c.StartsWith("\"", StringComparison.Ordinal))
            {
                int endQuote = c.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    string q = NormalizeFileToken(c.Substring(1, endQuote - 1));
                    if (IsExistingFile(q)) return q;
                }
            }
            string whole = NormalizeFileToken(c);
            if (IsExistingFile(whole)) return whole;
            for (int i = c.Length - 1; i >= 0; i--)
            {
                if (c[i] != ' ' && c[i] != '\t') continue;
                string prefix = c.Substring(0, i).Trim().TrimEnd('"');
                if (prefix.Length == 0) continue;
                string cand = NormalizeFileToken(prefix);
                if (IsExistingFile(cand)) return cand;
            }
            return "";
        }

        private static string TryExtractRundll32Dll(string command, out bool confident)
        {
            confident = false;
            string c = command.Trim();
            int idx = -1;
            if (c.StartsWith("\"", StringComparison.Ordinal))
            {
                int endQuote = c.IndexOf('"', 1);
                if (endQuote > 0) idx = endQuote + 1;
            }
            else
            {
                idx = c.IndexOfAny(new char[] { ' ', '\t' });
            }
            if (idx < 0 || idx >= c.Length) return "";
            string rest = c.Substring(idx).TrimStart();
            if (rest.Length == 0) return "";
            int dllPos = rest.IndexOf(".dll", StringComparison.OrdinalIgnoreCase);
            if (dllPos < 0)
            {
                List<string> tokens = SplitCommand(c);
                if (tokens.Count > 1)
                {
                    string fallback = NormalizeFileToken(tokens[1]);
                    if (!string.IsNullOrEmpty(fallback)) confident = false;
                    return fallback;
                }
                return "";
            }
            string rawDll = rest.Substring(0, dllPos + 4).Trim();
            if (rawDll.StartsWith("\"", StringComparison.Ordinal)) rawDll = rawDll.Substring(1);
            rawDll = rawDll.Trim().Trim('"');
            string dll = NormalizeFileToken(rawDll);
            if (string.IsNullOrEmpty(dll)) return "";
            if (IsExistingFile(dll))
            {
                confident = true;
                return dll;
            }
            if (dll.IndexOf('\\') >= 0 || dll.IndexOf('/') >= 0)
            {
                // 到 .dll 边界为止路径明确，即使不存在也可确认缺失
                confident = true;
                return dll;
            }
            string sys = FindBareExecutable(dll);
            if (!string.IsNullOrEmpty(sys))
            {
                confident = true;
                return sys;
            }
            return dll;
        }

        private static string FindBareExecutable(string exeName)
        {
            if (string.IsNullOrEmpty(exeName)) return "";
            try
            {
                string sys = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), exeName);
                if (File.Exists(sys)) return sys;
                string win = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), exeName);
                if (File.Exists(win)) return win;
                // App Paths 注册表（安装程序登记的完整路径）
                string[] appPathRoots = new string[] {
                    "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\App Paths",
                    "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\App Paths"
                };
                for (int a = 0; a < appPathRoots.Length; a++)
                {
                    try
                    {
                        using (RegistryKey ap = Registry.LocalMachine.OpenSubKey(appPathRoots[a], false))
                        {
                            if (ap != null)
                            {
                                using (RegistryKey ek = ap.OpenSubKey(exeName, false))
                                {
                                    if (ek != null)
                                    {
                                        string v = Convert.ToString(ek.GetValue("", null) ?? "").Trim().Trim('"');
                                        if (v.Length > 0 && File.Exists(v)) return v;
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                string[] dirs = pathEnv.Split(';');
                for (int i = 0; i < dirs.Length; i++)
                {
                    string d = dirs[i].Trim().Trim('"');
                    if (d.Length == 0) continue;
                    try
                    {
                        string dir = Environment.ExpandEnvironmentVariables(d);
                        string cand = Path.Combine(dir, exeName);
                        if (File.Exists(cand)) return Path.GetFullPath(cand);
                    }
                    catch { }
                }
            }
            catch { }
            return "";
        }

        private static bool HasExecutableExtension(string path)
        {
            string ext = "";
            try { ext = (Path.GetExtension(path) ?? "").ToLowerInvariant(); } catch { }
            string[] exts = new string[] { ".exe", ".dll", ".com", ".bat", ".cmd", ".scr", ".msi", ".cpl" };
            for (int i = 0; i < exts.Length; i++)
            {
                if (ext == exts[i]) return true;
            }
            return false;
        }

        private static bool IsExistingFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try { return File.Exists(path); } catch { return false; }
        }

        private static List<string> SplitCommand(string command)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(command)) return list;
            bool inQuote = false;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < command.Length; i++)
            {
                char ch = command[i];
                if (ch == '"') { inQuote = !inQuote; continue; }
                if (!inQuote && (ch == ' ' || ch == '\t'))
                {
                    if (sb.Length > 0) { list.Add(sb.ToString()); sb.Length = 0; }
                    continue;
                }
                sb.Append(ch);
            }
            if (sb.Length > 0) list.Add(sb.ToString());
            return list;
        }

        private static string NormalizeFileToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return "";
            string t = token.Trim().Trim('"');
            try { t = Environment.ExpandEnvironmentVariables(t); } catch { }
            // 去掉类似 shell32.dll,-123 的资源索引
            int comma = t.LastIndexOf(',');
            if (comma > 2)
            {
                string after = t.Substring(comma + 1).Trim();
                if (IsIntegerText(after)) t = t.Substring(0, comma);
            }
            return t.Trim();
        }

        public static void FillAffected(MenuItemInfo item, DiagnosticsLogger logger)
        {
            if (item == null || item.SourceKind != MenuSourceKind.StaticVerb) return;
            try
            {
                List<BlockLocation> locs = StaticVerbFootprint.FindStaticLocations(item, logger);
                item.AffectedCount = locs == null ? 0 : locs.Count;
                item.AffectedScopes = StaticVerbFootprint.FormatScopeSummary(locs);
            }
            catch
            {
                item.AffectedCount = 0;
                item.AffectedScopes = "";
            }
        }
    }
}
