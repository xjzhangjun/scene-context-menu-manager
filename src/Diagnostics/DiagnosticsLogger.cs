using System;
using System.IO;
using System.Text;

namespace ContextMenuEditor
{
    public class DiagnosticsLogger
    {
        private readonly object _sync = new object();
        private readonly string _logDir;
        private readonly string _logPath;

        public DiagnosticsLogger(string dataDir)
        {
            _logDir = Path.Combine(dataDir, "logs");
            Directory.CreateDirectory(_logDir);
            _logPath = Path.Combine(_logDir, "app.log");
        }

        public string LogPath { get { return _logPath; } }

        public void Info(string message) { Write("INFO", message); }
        public void Warn(string message) { Write("WARN", message); }
        public void Error(string message) { Write("ERROR", message); }

        public void Error(string message, Exception ex)
        {
            if (ex == null)
            {
                Write("ERROR", message);
                return;
            }
            Write("ERROR", message + " | " + ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace);
        }

        private void Write(string level, string message)
        {
            try
            {
                lock (_sync)
                {
                    Directory.CreateDirectory(_logDir);
                    RotateIfNeeded();
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + level + "] " + message + Environment.NewLine;
                    File.AppendAllText(_logPath, line, Encoding.UTF8);
                }
            }
            catch
            {
                // 日志写入失败不能影响主流程
            }
        }

        private void RotateIfNeeded()
        {
            try
            {
                if (!File.Exists(_logPath)) return;
                FileInfo fi = new FileInfo(_logPath);
                if (fi.Length < 1024 * 1024) return;
                string old = Path.Combine(_logDir, "app.old.log");
                if (File.Exists(old)) File.Delete(old);
                File.Move(_logPath, old);
            }
            catch
            {
            }
        }
    }
}
