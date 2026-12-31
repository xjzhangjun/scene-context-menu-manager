using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("现场右键菜单管理器")]
[assembly: AssemblyDescription("Windows 10 右键菜单现场编辑与管理工具")]
[assembly: AssemblyCompany("低调哥")]
[assembly: AssemblyProduct("现场右键菜单管理器")]
[assembly: AssemblyCopyright("© 2026 低调哥 保留所有权利")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace ContextMenuEditor
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args != null && args.Length > 0)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if (a.Equals("--selftest", StringComparison.OrdinalIgnoreCase))
                    {
                        string report = i + 1 < args.Length ? args[i + 1] : Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "data", "logs", "selftest.txt");
                        return SelfTest.Run(report);
                    }
                    if (a.Equals("--deeptest", StringComparison.OrdinalIgnoreCase))
                    {
                        string report = i + 1 < args.Length ? args[i + 1] : Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "data", "logs", "deeptest.txt");
                        return DeepTest.Run(report);
                    }
                }
            }

            AppBootstrap app = AppBootstrap.Create();
            try
            {
                if (args != null && args.Length > 0)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        if ((args[i] ?? "").Equals("--uishot", StringComparison.OrdinalIgnoreCase))
                        {
                            string dir = i + 1 < args.Length ? args[i + 1] : Path.Combine(app.DataDir, "shots");
                            bool ok = RunShots(app, dir);
                            return ok ? 0 : 1;
                        }
                        if ((args[i] ?? "").Equals("--sendto", StringComparison.OrdinalIgnoreCase))
                        {
                            using (SendToDialog dlg = new SendToDialog(app))
                            {
                                Application.Run(dlg);
                            }
                            return 0;
                        }
                    }
                    ContextInfo ctx = ContextResolver.ResolveArguments(args);
                    if (ctx != null && (ctx.Type == ContextType.File || ctx.Type == ContextType.Folder
                        || ctx.Type == ContextType.FolderBackground || ctx.Type == ContextType.DesktopBackground
                        || ctx.Type == ContextType.DriveRoot || ctx.Type == ContextType.ThisPC
                        || ctx.Type == ContextType.RecycleBin))
                    {
                        bool hasContextArg = false;
                        for (int i = 0; i < args.Length; i++)
                        {
                            string a = args[i] ?? "";
                            if (a.Equals("--thispc", StringComparison.OrdinalIgnoreCase)
                                || a.Equals("--recyclebin", StringComparison.OrdinalIgnoreCase))
                                hasContextArg = true;
                            if (args.Length >= 2 && (a.Equals("--edit", StringComparison.OrdinalIgnoreCase) || a.Equals("--background", StringComparison.OrdinalIgnoreCase)
                                || a.Equals("--desktop", StringComparison.OrdinalIgnoreCase) || a.Equals("--drive", StringComparison.OrdinalIgnoreCase)))
                                hasContextArg = true;
                        }
                        if (hasContextArg)
                        {
                            using (InlineEditorForm editor = new InlineEditorForm(app, ctx))
                            {
                                Application.Run(editor);
                            }
                            return 0;
                        }
                    }
                }
                using (SetupForm form = new SetupForm(app))
                {
                    Application.Run(form);
                }
                return 0;
            }
            catch (Exception ex)
            {
                app.Logger.Error("程序启动失败", ex);
                MessageBox.Show("程序发生异常：\r\n" + ex.Message, AppConstants.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static bool RunShots(AppBootstrap app, string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                using (SetupForm setup = new SetupForm(app))
                {
                    setup.Show();
                    Application.DoEvents();
                    Thread.Sleep(350);
                    Application.DoEvents();
                    CaptureControl(setup, Path.Combine(dir, "actual_setup.png"));
                    setup.Close();
                }

                string sample = Path.Combine(dir, "sample-for-editor.txt");
                if (!File.Exists(sample)) File.WriteAllText(sample, "right click editor screenshot sample");
                ContextInfo ctx = ContextResolver.FromFile(sample);
                using (InlineEditorForm editor = new InlineEditorForm(app, ctx))
                {
                    editor.Show();
                    DateTime start = DateTime.Now;
                    while (!editor.IsLoaded && (DateTime.Now - start).TotalSeconds < 20)
                    {
                        Application.DoEvents();
                        Thread.Sleep(100);
                    }
                    Application.DoEvents();
                    Thread.Sleep(200);
                    Application.DoEvents();
                    CaptureControl(editor, Path.Combine(dir, "actual_editor.png"));
                    editor.Close();
                }

                using (AddItemDialog dlg = new AddItemDialog(app, ctx, null))
                {
                    dlg.Show();
                    Application.DoEvents();
                    Thread.Sleep(200);
                    Application.DoEvents();
                    CaptureControl(dlg, Path.Combine(dir, "actual_add_dialog.png"));
                    dlg.Close();
                }

                MenuItemInfo invalidSample = new MenuItemInfo();
                invalidSample.Text = "失效示例（缺失组件）";
                invalidSample.SourceKind = MenuSourceKind.ShellExtension;
                invalidSample.SourceTag = "Shell 扩展";
                invalidSample.Clsid = "{00000000-0000-0000-0000-000000000001}";
                invalidSample.RegistryPath = "HKEY_CLASSES_ROOT\\*\\shellex\\ContextMenuHandlers\\SampleInvalid";
                invalidSample.ResolvedFilePath = "C:\\程序目录\\已卸载 软件\\缺失 组件.dll";
                invalidSample.ResolvedFileExists = false;
                invalidSample.RiskLevel = "失效项";
                invalidSample.RiskReason = "已确认来源文件不存在（可能软件已卸载或路径失效）：C:\\程序目录\\已卸载 软件\\缺失 组件.dll";
                using (InvalidItemActionsDialog dlg = new InvalidItemActionsDialog(app, ctx, invalidSample,
                    new InvalidItemActions(app.Registry, app.BackupStore, app.SettingsStore, app.Logger)))
                {
                    dlg.Show();
                    Application.DoEvents();
                    Thread.Sleep(200);
                    Application.DoEvents();
                    CaptureControl(dlg, Path.Combine(dir, "actual_invalid_dialog.png"));
                    dlg.Close();
                }

                using (AboutDialog dlg = new AboutDialog(app))
                {
                    dlg.Show();
                    Application.DoEvents();
                    Thread.Sleep(200);
                    Application.DoEvents();
                    CaptureControl(dlg, Path.Combine(dir, "actual_about.png"));
                    dlg.Close();
                }

                string audioSample = Path.Combine(dir, "sample-for-editor.mp3");                File.WriteAllBytes(audioSample, new byte[] { 0x49, 0x44, 0x33, 0x03, 0, 0, 0, 0, 0, 0 });
                CaptureEditorShot(app, ContextResolver.FromFile(audioSample), Path.Combine(dir, "actual_audio_editor.png"));
                CaptureEditorShot(app, ContextResolver.FromThisPc(), Path.Combine(dir, "actual_thispc_editor.png"));
                return true;
            }
            catch (Exception ex)
            {
                app.Logger.Error("生成界面截图失败", ex);
                return false;
            }
        }

        private static void CaptureEditorShot(AppBootstrap app, ContextInfo ctx, string path)
        {
            using (InlineEditorForm editor = new InlineEditorForm(app, ctx))
            {
                editor.Show();
                DateTime start = DateTime.Now;
                while (!editor.IsLoaded && (DateTime.Now - start).TotalSeconds < 20)
                {
                    Application.DoEvents();
                    Thread.Sleep(100);
                }
                Application.DoEvents();
                Thread.Sleep(200);
                Application.DoEvents();
                CaptureControl(editor, path);
                editor.Close();
            }
        }

        private static void CaptureControl(Form form, string path)
        {
            try
            {
                Bitmap bmp = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(path, ImageFormat.Png);
                bmp.Dispose();
            }
            catch
            {
            }
        }
    }
}
