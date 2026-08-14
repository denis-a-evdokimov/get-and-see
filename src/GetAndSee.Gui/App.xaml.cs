using System.Windows;

namespace GetAndSee.Gui;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains("--worker", StringComparer.Ordinal))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int exitCode;
            try
            {
                exitCode = WorkerHost.RunAsync().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                exitCode = 1;
            }

            Shutdown(exitCode);
            return;
        }

        SettingsStore settings = SettingsStore.Load();
        Localization.Apply(settings.Language);
        ThemeManager.Apply();
        MainWindow window = new(new MainViewModel(settings));
        MainWindow = window;
        window.Show();
    }
}
