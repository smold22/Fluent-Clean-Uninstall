using BCU.WinUI.Localization;
using BCU.WinUI.Services;
using BCU.WinUI.Views.Dialogs;
using Microsoft.UI.Xaml;

namespace BCU.WinUI;

public partial class App : Application
{
    public static Window? MainWindow { get; private set; }
    public static AppState State { get; } = new();

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            e.Handled = true;
            try
            {
                var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "FCU", "crash.log");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}]\n{e.Exception}\n\n");
            }
            catch { /* logging must never crash the app */ }
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Must happen before any window/XAML is created: markup extensions read it immediately.
        LocalizationService.Apply(State.Settings.Current.Language);
        State.StatusText = LocalizationService.Get("L398C7D4F");
        var strings = new Microsoft.UI.Xaml.ResourceDictionary();
        LocalizationService.ApplyResources(strings);
        Resources.MergedDictionaries.Insert(0, strings);

        var arguments = args.Arguments ?? "";
        if (arguments.Contains("--scheduled", StringComparison.OrdinalIgnoreCase))
        {
            MainWindow = new MainWindow();
            _ = RunScheduledAsync(arguments.Contains("--shutdown", StringComparison.OrdinalIgnoreCase));
            return;
        }

        MainWindow = new MainWindow();
        ApplyWindowIcon();
        MainWindow.Activate();
        ApplyTheme(State.Settings.Current.Theme);
        ApplyBackdrop(State.Settings.Current.Backdrop);
        _ = ShowWelcomeIfNeededAsync();
    }

    private async Task RunScheduledAsync(bool shutdownAfter)
    {
        try
        {
            await ScheduledCleanService.RunAsync(shutdownAfter);
        }
        finally
        {
            try { MainWindow?.Close(); } catch { }
            Exit();
        }
    }

    public static async Task ShowWelcomeIfNeededAsync()
    {
        if (State.Settings.Current.WelcomeShown || MainWindow?.Content is not FrameworkElement root) return;

        var dialog = new WelcomeDialog { XamlRoot = root.XamlRoot };
        await dialog.ShowAsync();

        var settings = State.Settings.Current;
        settings.IncludeStoreApps = dialog.IncludeStoreApps;
        settings.MeasureInstallFolders = dialog.MeasureFolders;
        settings.WelcomeShown = true;
        State.SaveSettings();
    }

    public static void ApplyTheme(string theme)
    {
        try
        {
            var elementTheme = theme switch
            {
                "light" => ElementTheme.Light,
                "dark" => ElementTheme.Dark,
                _ => ElementTheme.Default
            };
            if (MainWindow?.Content is FrameworkElement root) root.RequestedTheme = elementTheme;

            if (MainWindow is not null)
            {
                var titleBarTheme = theme switch
                {
                    "light" => Microsoft.UI.Windowing.TitleBarTheme.Light,
                    "dark" => Microsoft.UI.Windowing.TitleBarTheme.Dark,
                    _ => Microsoft.UI.Windowing.TitleBarTheme.UseDefaultAppMode
                };
                MainWindow.AppWindow.TitleBar.PreferredTheme = titleBarTheme;
            }
        }
        catch { /* theme change is cosmetic */ }
    }

    /// <summary>Материал окна: Mica, Mica Alt или Acrylic — как в Fluent Cleaner.</summary>
    /// <summary>Иконка в строке заголовка окна — та же, что у исполняемого файла.</summary>
    private static void ApplyWindowIcon()
    {
        try
        {
            var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(icon)) MainWindow?.AppWindow.SetIcon(icon);
        }
        catch { /* some Windows builds ignore the window icon */ }
    }

    public static void ApplyBackdrop(string backdrop)
    {
        try
        {
            if (MainWindow is null) return;
            MainWindow.SystemBackdrop = backdrop switch
            {
                "acrylic" => new Microsoft.UI.Xaml.Media.DesktopAcrylicBackdrop(),
                "micaalt" => new Microsoft.UI.Xaml.Media.MicaBackdrop { Kind = Microsoft.UI.Composition.SystemBackdrops.MicaKind.BaseAlt },
                _ => new Microsoft.UI.Xaml.Media.MicaBackdrop()
            };
        }
        catch { /* unsupported Windows builds keep the default backdrop */ }
    }
}
