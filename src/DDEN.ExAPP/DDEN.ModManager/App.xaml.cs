using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using DDEN.ModManager.Core;
using DDEN.ModManager.Theme;

namespace DDEN.ModManager;

public partial class App : Application
{
    private int _handlingCrash;

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            var settings = SettingsStore.Load();
            ThemeManager.ApplyTheme(settings.Theme, Resources);
            ThemeManager.ApplyScale(settings.UiScalePercent, Resources);
        }
        catch (Exception ex)
        {
            WriteCrashLog("StartupTheme", ex);
        }

        base.OnStartup(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (Interlocked.Exchange(ref _handlingCrash, 1) != 0)
            return;

        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        try
        {
            WriteCrashLog("DispatcherUnhandled", e.Exception);
            try { (MainWindow as MainWindow)?.StopBackgroundWorkForCrash(); } catch { }

            string msg = $"程序遇到未处理异常：\n{e.Exception.Message}\n\n详情已写入：{Path.Combine(ManagerPaths.DataRoot, "crash.log")}";
            var dialogThread = new Thread(() =>
            {
                try
                {
                    MessageBox.Show(msg, "DDEN Mod Manager 错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                catch { }
            });
            dialogThread.SetApartmentState(ApartmentState.STA);
            dialogThread.IsBackground = true;
            dialogThread.Start();
            dialogThread.Join();
        }
        finally
        {
            Environment.Exit(1);
        }
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            WriteCrashLog("AppDomainUnhandled", ex);
        if (e.IsTerminating && Interlocked.Exchange(ref _handlingCrash, 1) == 0)
            Environment.Exit(1);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteCrashLog("UnobservedTask", e.Exception);
        e.SetObserved();
    }

    private static void WriteCrashLog(string tag, Exception ex)
    {
        try
        {
            ManagerPaths.EnsureDataRoot();
            string path = Path.Combine(ManagerPaths.DataRoot, "crash.log");
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{tag}] {ex}\r\n\r\n");
        }
        catch { }
    }
}
