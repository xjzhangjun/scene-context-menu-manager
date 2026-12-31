using System;
using System.IO;
using System.Reflection;

namespace ContextMenuEditor
{
    public class AppBootstrap
    {
        public string ExePath { get; private set; }
        public string BaseDir { get; private set; }
        public string DataDir { get; private set; }
        public string BackupDir { get; private set; }
        public string LogDir { get; private set; }
        public DiagnosticsLogger Logger { get; private set; }
        public SettingsStore SettingsStore { get; private set; }
        public RegistryClient Registry { get; private set; }
        public BackupStore BackupStore { get; private set; }
        public AppSettings Settings { get; private set; }

        public AppBootstrap(string exePath, string dataDirOverride)
        {
            ExePath = exePath;
            BaseDir = Path.GetDirectoryName(exePath);
            if (string.IsNullOrEmpty(BaseDir)) BaseDir = AppDomain.CurrentDomain.BaseDirectory;

            if (!string.IsNullOrEmpty(dataDirOverride))
            {
                DataDir = dataDirOverride;
            }
            else
            {
                string preferred = Path.Combine(BaseDir, "data");
                if (IsWritable(preferred))
                {
                    DataDir = preferred;
                }
                else
                {
                    DataDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "ContextMenuManager");
                }
            }

            Directory.CreateDirectory(DataDir);
            BackupDir = Path.Combine(DataDir, "backups");
            LogDir = Path.Combine(DataDir, "logs");
            Directory.CreateDirectory(BackupDir);
            Directory.CreateDirectory(LogDir);

            Logger = new DiagnosticsLogger(DataDir);
            Registry = new RegistryClient(Logger);
            SettingsStore = new SettingsStore(DataDir, Logger);
            BackupStore = new BackupStore(BackupDir, Registry, Logger);
            Settings = SettingsStore.LoadSettings();
            bool exePathChanged = !string.Equals(Settings.ExePath, ExePath, StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(Settings.ExePath) || exePathChanged)
            {
                Settings.ExePath = ExePath;
            }
            Settings.ProductVersion = AppConstants.Version;
            Settings.DataDirMode = DataDir.StartsWith(BaseDir, StringComparison.OrdinalIgnoreCase) ? "exe" : "localappdata";
            if (exePathChanged)
            {
                try { SettingsStore.SaveSettings(Settings); } catch { }
            }
        }

        public static AppBootstrap Create()
        {
            string exe = Assembly.GetExecutingAssembly().Location;
            return new AppBootstrap(exe, null);
        }

        public static AppBootstrap CreateForTest(string testDataDir)
        {
            string exe = Assembly.GetExecutingAssembly().Location;
            return new AppBootstrap(exe, testDataDir);
        }

        public void SaveSettings()
        {
            SettingsStore.SaveSettings(Settings);
        }

        private static bool IsWritable(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".write_test_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
