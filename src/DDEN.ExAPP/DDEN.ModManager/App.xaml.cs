using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using DDEN.ModManager.Core;
using DDEN.ModManager.Theme;

namespace DDEN.ModManager;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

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
        WriteCrashLog("DispatcherUnhandled", e.Exception);
        MessageBox.Show(
            $"程序遇到未处理异常：\n{e.Exception.Message}\n\n详情已写入：{Path.Combine(ManagerPaths.DataRoot, "crash.log")}",
            "DDEN Mod Manager 错误",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            WriteCrashLog("AppDomainUnhandled", ex);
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
