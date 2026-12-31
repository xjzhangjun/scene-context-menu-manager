using System;
using System.Diagnostics;
using System.Threading;

namespace ContextMenuEditor
{
    /// <summary>
    /// Windows 资源管理器会缓存已加载的 Shell 扩展 DLL；HKCU\...\Shell Extensions\Blocked
    /// 只阻止新进程加载，已运行的 explorer.exe 不会自动卸载扩展。屏蔽或恢复 Shell 扩展后
    /// 重启一次 explorer.exe，可立即重新读取屏蔽名单并刷新经典右键菜单。
    /// </summary>
    public static class ExplorerRestarter
    {
        public static OpResult Restart(DiagnosticsLogger logger)
        {
            try
            {
                Process[] old = Process.GetProcessesByName("explorer");
                if (old == null || old.Length == 0)
                {
                    if (logger != null) logger.Info("未发现运行中的 explorer.exe，无需重启资源管理器");
                    return OpResult.Success("NO_EXPLORER", "资源管理器当前未运行，无需重启");
                }

                DateTime t0 = DateTime.Now;
                int killed = 0;
                for (int i = 0; i < old.Length; i++)
                {
                    try
                    {
                        if (!old[i].HasExited)
                        {
                            old[i].Kill();
                            old[i].WaitForExit(3000);
                            killed++;
                        }
                    }
                    catch (Exception ex)
                    {
                        if (logger != null) logger.Warn("结束 explorer.exe 失败：" + ex.Message);
                    }
                    finally
                    {
                        try { old[i].Dispose(); } catch { }
                    }
                }
                if (killed == 0)
                    return OpResult.Fail("EXPLORER_KILL_FAILED", "无法结束正在运行的资源管理器，请手动重启资源管理器或重启电脑");

                // Win10 通常会在一秒内自动拉起 explorer.exe；若没有则主动启动。
                bool appeared = false;
                for (int i = 0; i < 30; i++)
                {
                    Thread.Sleep(150);
                    Process[] now = Process.GetProcessesByName("explorer");
                    for (int j = 0; j < now.Length; j++)
                    {
                        try
                        {
                            if (now[j].StartTime >= t0.AddSeconds(-1)) appeared = true;
                        }
                        catch { }
                        try { now[j].Dispose(); } catch { }
                    }
                    if (appeared) break;
                }
                if (!appeared)
                {
                    ProcessStartInfo psi = new ProcessStartInfo("explorer.exe");
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    Thread.Sleep(1800);
                }
                else
                {
                    Thread.Sleep(900);
                }
                if (logger != null) logger.Info("已重启 Windows 资源管理器，使 Shell 扩展屏蔽/恢复立即生效");
                return OpResult.Success("OK", "Windows 资源管理器已重启");
            }
            catch (Exception ex)
            {
                if (logger != null) logger.Warn("重启 Windows 资源管理器失败：" + ex.Message);
                return OpResult.Fail("EXPLORER_RESTART_FAILED", "重启资源管理器失败：" + ex.Message + "。请手动重启资源管理器或重启电脑后生效。");
            }
        }
    }
}
