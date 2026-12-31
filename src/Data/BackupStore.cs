using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ContextMenuEditor
{
    public class BackupStore
    {
        private readonly string _backupDir;
        private readonly RegistryClient _registry;
        private readonly DiagnosticsLogger _logger;
        private readonly JavaScriptSerializer _json;

        public string BackupDir { get { return _backupDir; } }

        public BackupStore(string backupDir, RegistryClient registry, DiagnosticsLogger logger)
        {
            _backupDir = backupDir;
            _registry = registry;
            _logger = logger;
            _json = new JavaScriptSerializer();
            _json.MaxJsonLength = 16 * 1024 * 1024;
            Directory.CreateDirectory(_backupDir);
        }

        public BackupRecord CreateBackup(string operation, IList<string> keys, string note)
        {
            BackupRecord rec = new BackupRecord();
            rec.BackupId = "BKP-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            rec.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            rec.Operation = operation ?? "";
            rec.Note = note ?? "";

            string dir = Path.Combine(_backupDir, rec.BackupId);
            Directory.CreateDirectory(dir);

            List<string> uniqueKeys = new List<string>();
            if (keys != null)
            {
                for (int i = 0; i < keys.Count; i++)
                {
                    string k = RegistryClient.NormalizePath(keys[i]);
                    if (string.IsNullOrEmpty(k)) continue;
                    bool seen = false;
                    for (int j = 0; j < uniqueKeys.Count; j++)
                    {
                        if (string.Equals(uniqueKeys[j], k, StringComparison.OrdinalIgnoreCase)) { seen = true; break; }
                    }
                    if (!seen) uniqueKeys.Add(k);
                }
            }

            for (int i = 0; i < uniqueKeys.Count; i++)
            {
                string keyPath = uniqueKeys[i];
                rec.Keys.Add(keyPath);

                RegKeySnapshot snap = _registry.CaptureSnapshot(keyPath);
                string snapName = "snap_" + i.ToString("D2") + ".json";
                File.WriteAllText(Path.Combine(dir, snapName), _json.Serialize(snap), new UTF8Encoding(false));
                rec.SnapshotFiles.Add(snapName);

                string regName = "key_" + i.ToString("D2") + ".reg";
                OpResult er = _registry.ExportRegFile(keyPath, Path.Combine(dir, regName));
                if (er.Ok) rec.RegFiles.Add(regName);
            }

            File.WriteAllText(Path.Combine(dir, "manifest.json"), _json.Serialize(rec), new UTF8Encoding(false));
            _logger.Info("创建备份 " + rec.BackupId + " | 操作=" + rec.Operation + " | 键数=" + rec.Keys.Count);
            return rec;
        }

        public List<BackupRecord> ListBackups()
        {
            List<BackupRecord> list = new List<BackupRecord>();
            try
            {
                if (!Directory.Exists(_backupDir)) return list;
                string[] dirs = Directory.GetDirectories(_backupDir);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string manifest = Path.Combine(dirs[i], "manifest.json");
                    if (!File.Exists(manifest)) continue;
                    try
                    {
                        string text = File.ReadAllText(manifest, Encoding.UTF8);
                        BackupRecord rec = _json.Deserialize<BackupRecord>(text);
                        if (rec != null) list.Add(rec);
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn("读取备份清单失败：" + manifest + "；" + ex.Message);
                    }
                }
                list.Sort(delegate(BackupRecord a, BackupRecord b)
                {
                    return string.Compare(b.CreatedAt ?? "", a.CreatedAt ?? "", StringComparison.Ordinal);
                });
            }
            catch (Exception ex)
            {
                _logger.Error("枚举备份失败", ex);
            }
            return list;
        }

        public OpResult RestoreBackup(string backupId, bool createSafetyBackup)
        {
            try
            {
                if (string.IsNullOrEmpty(backupId)) return OpResult.Fail("BACKUP_ID_EMPTY", "未指定备份编号");
                string dir = Path.Combine(_backupDir, backupId);
                string manifest = Path.Combine(dir, "manifest.json");
                if (!File.Exists(manifest)) return OpResult.Fail("BACKUP_NOT_FOUND", "找不到备份：" + backupId);
                BackupRecord rec = _json.Deserialize<BackupRecord>(File.ReadAllText(manifest, Encoding.UTF8));
                if (rec == null) return OpResult.Fail("BACKUP_INVALID", "备份清单损坏：" + backupId);

                if (createSafetyBackup)
                {
                    CreateBackup("restore-safety", rec.Keys, "还原前自动备份（目标：" + backupId + "）");
                }

                for (int i = 0; i < rec.SnapshotFiles.Count; i++)
                {
                    string snapPath = Path.Combine(dir, rec.SnapshotFiles[i]);
                    if (!File.Exists(snapPath))
                        return OpResult.Fail("SNAPSHOT_MISSING", "缺少快照文件：" + rec.SnapshotFiles[i]);
                    RegKeySnapshot snap = _json.Deserialize<RegKeySnapshot>(File.ReadAllText(snapPath, Encoding.UTF8));
                    OpResult rr = _registry.RestoreSnapshot(snap);
                    if (!rr.Ok) return rr;
                }
                _logger.Info("还原备份完成：" + backupId);
                return OpResult.Success("OK", "已还原备份：" + backupId);
            }
            catch (Exception ex)
            {
                _logger.Error("还原备份失败：" + backupId, ex);
                return OpResult.Fail("BACKUP_RESTORE_FAILED", "还原备份失败：" + ex.Message);
            }
        }
    }
}
