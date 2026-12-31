using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ContextMenuEditor
{
    public class SettingsStore
    {
        private readonly string _dataDir;
        private readonly DiagnosticsLogger _logger;
        private readonly JavaScriptSerializer _json;
        private readonly object _sync = new object();

        public string SettingsPath { get { return Path.Combine(_dataDir, "settings.json"); } }
        public string BlockedPath { get { return Path.Combine(_dataDir, "blocked.json"); } }
        public string AddedPath { get { return Path.Combine(_dataDir, "added.json"); } }
        public string UndoPath { get { return Path.Combine(_dataDir, "undo.json"); } }
        public string NewMenuBlockedPath { get { return Path.Combine(_dataDir, "newmenu_blocked.json"); } }
        public string SendToRemovedPath { get { return Path.Combine(_dataDir, "sendto_removed.json"); } }
        public string OpenWithRemovedPath { get { return Path.Combine(_dataDir, "openwith_removed.json"); } }
        public string IgnoredInvalidPath { get { return Path.Combine(_dataDir, "ignored_invalid.json"); } }
        public string DataDir { get { return _dataDir; } }

        public SettingsStore(string dataDir, DiagnosticsLogger logger)
        {
            _dataDir = dataDir;
            _logger = logger;
            _json = new JavaScriptSerializer();
            _json.MaxJsonLength = 8 * 1024 * 1024;
            Directory.CreateDirectory(_dataDir);
        }

        public AppSettings LoadSettings()
        {
            AppSettings s = ReadFile<AppSettings>(SettingsPath);
            if (s == null) s = new AppSettings();
            if (s.EnabledContexts == null) s.EnabledContexts = new List<string>();
            return s;
        }

        public void SaveSettings(AppSettings settings)
        {
            WriteFile<AppSettings>(SettingsPath, settings);
        }

        public List<BlockRule> LoadBlocked()
        {
            List<BlockRule> list = ReadFile<List<BlockRule>>(BlockedPath);
            if (list == null) list = new List<BlockRule>();
            return list;
        }

        public void SaveBlocked(List<BlockRule> rules)
        {
            WriteFile<List<BlockRule>>(BlockedPath, rules);
        }

        public List<string> LoadIgnoredInvalid()
        {
            List<string> list = ReadFile<List<string>>(IgnoredInvalidPath);
            if (list == null) list = new List<string>();
            return list;
        }

        public void SaveIgnoredInvalid(List<string> identities)
        {
            if (identities == null) identities = new List<string>();
            WriteFile<List<string>>(IgnoredInvalidPath, identities);
        }

        public List<AddedItem> LoadAdded()
        {
            List<AddedItem> list = ReadFile<List<AddedItem>>(AddedPath);
            if (list == null) list = new List<AddedItem>();
            return list;
        }

        public void SaveAdded(List<AddedItem> items)
        {
            WriteFile<List<AddedItem>>(AddedPath, items);
        }

        public UndoRecord LoadUndo()
        {
            UndoRecord rec = ReadFile<UndoRecord>(UndoPath);
            if (rec == null || string.IsNullOrEmpty(rec.Kind)) return null;
            return rec;
        }

        public void SaveUndo(UndoRecord rec)
        {
            if (rec == null) { ClearUndo(); return; }
            WriteFile<UndoRecord>(UndoPath, rec);
        }

        public void ClearUndo()
        {
            lock (_sync)
            {
                try { if (File.Exists(UndoPath)) File.Delete(UndoPath); } catch { }
            }
        }

        public List<NewMenuRule> LoadNewMenuRules()
        {
            List<NewMenuRule> list = ReadFile<List<NewMenuRule>>(NewMenuBlockedPath);
            if (list == null) list = new List<NewMenuRule>();
            return list;
        }

        public void SaveNewMenuRules(List<NewMenuRule> rules)
        {
            WriteFile<List<NewMenuRule>>(NewMenuBlockedPath, rules);
        }

        public List<RemovedSendTo> LoadRemovedSendTo()
        {
            List<RemovedSendTo> list = ReadFile<List<RemovedSendTo>>(SendToRemovedPath);
            if (list == null) list = new List<RemovedSendTo>();
            return list;
        }

        public void SaveRemovedSendTo(List<RemovedSendTo> list)
        {
            WriteFile<List<RemovedSendTo>>(SendToRemovedPath, list);
        }

        public List<RemovedOpenWith> LoadRemovedOpenWith()
        {
            List<RemovedOpenWith> list = ReadFile<List<RemovedOpenWith>>(OpenWithRemovedPath);
            if (list == null) list = new List<RemovedOpenWith>();
            return list;
        }

        public void SaveRemovedOpenWith(List<RemovedOpenWith> list)
        {
            WriteFile<List<RemovedOpenWith>>(OpenWithRemovedPath, list);
        }

        private T ReadFile<T>(string path) where T : class, new()
        {
            lock (_sync)
            {
                try
                {
                    if (!File.Exists(path)) return new T();
                    string text = File.ReadAllText(path, Encoding.UTF8);
                    if (string.IsNullOrEmpty(text.Trim())) return new T();
                    T value = _json.Deserialize<T>(text);
                    if (value == null) return new T();
                    return value;
                }
                catch (Exception ex)
                {
                    try
                    {
                        string corrupt = path + ".corrupt." + DateTime.Now.ToString("yyyyMMddHHmmss");
                        File.Copy(path, corrupt, true);
                        _logger.Warn("JSON 读取失败，已保留损坏副本：" + corrupt + "；原因：" + ex.Message);
                    }
                    catch
                    {
                    }
                    return new T();
                }
            }
        }

        private void WriteFile<T>(string path, T value)
        {
            lock (_sync)
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string json = _json.Serialize(value);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tmp, path, null);
                    }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        File.Delete(tmp);
                    }
                }
                else
                {
                    File.Move(tmp, path);
                }
            }
        }
    }
}
