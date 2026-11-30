using System.IO;
using System.Windows;
using System.Windows.Threading;
using CursorLook.Core;

namespace CursorLook.App;

public partial class App : Application
{
    private Mutex? _single;

    public static string BaseDir => AppContext.BaseDirectory;
    public static string SettingsPath => Path.Combine(BaseDir, "cursorlook.json");
    public static string LogPath => Path.Combine(BaseDir, "cursorlook.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        var settings = Settings.LoadOrDefault(SettingsPath);
        Loc.Set(Loc.Detect(settings.Language));

        _single = new Mutex(true, "CursorLook.SingleInstance", out bool created);
        if (!created)
        {
            MessageBox.Show(Loc.T("App_Running"), "CursorLook", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

#pragma warning disable WPF0001 // Fluent-тема в .NET 9 помечена как экспериментальная
        ThemeMode = ThemeMode.Dark;
#pragma warning restore WPF0001

        DispatcherUnhandledException += OnUiException;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log("Unhandled: " + a.ExceptionObject);

        base.OnStartup(e);

        if (!File.Exists(SettingsPath))
        {
            try { settings.Save(SettingsPath); }
            catch (Exception ex) { Log("save settings: " + ex.Message); }
        }
        var window = new MainWindow(settings);
        MainWindow = window;
        window.Show();
        if (e.Args.Any(a => a.Equals("--sim", StringComparison.OrdinalIgnoreCase)))
            window.OpenSimulator();
    }

    private void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log("UI: " + e.Exception);
        MessageBox.Show(e.Exception.Message + Loc.F("App_Details", LogPath), Loc.T("App_ErrorTitle"),
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    public static void Log(string msg)
    {
        try { File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {msg}{Environment.NewLine}"); }
        catch { /* лог не критичен */ }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _single?.Dispose();
        base.OnExit(e);
    }
}
