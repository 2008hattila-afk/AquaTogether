using System.Windows;
using System.Windows.Threading;
using AquaTogether.Launcher.Logic;

namespace AquaTogether.Launcher;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, a) =>
        {
            if (a.ExceptionObject is Exception ex) LauncherLog.WriteCrash(ex, "AppDomain.UnhandledException");
        };
        TaskScheduler.UnobservedTaskException += (_, a) =>
        {
            LauncherLog.WriteCrash(a.Exception, "UnobservedTaskException");
            a.SetObserved();
        };
        base.OnStartup(e);
    }

    private void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var path = LauncherLog.WriteCrash(e.Exception, "DispatcherUnhandledException");
        LauncherLog.Write("ERROR", e.Exception.ToString());
        MessageBox.Show(Loc.T("err.unhandled", path), Loc.T("err.title"), MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
