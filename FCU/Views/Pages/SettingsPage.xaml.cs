using BCU.WinUI.Integration.Winapp2.Services;
using BCU.WinUI.Localization;
using BCU.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;
using Wuxc = Microsoft.UI.Xaml.Controls;

namespace BCU.WinUI.Views.Pages;

public sealed partial class SettingsPage : Page
{
    private bool _loading = true;

    public AppSettings Settings => App.State.Settings.Current;

    public SettingsPage()
    {
        InitializeComponent();

        ConcurrencyBox.Value = Math.Clamp(Settings.MaxConcurrentUninstalls, 1, 8);
        Winapp2Toggle.IsOn = Settings.EnableWinapp2;
        Winapp3Toggle.IsOn = Settings.EnableWinapp3;
        ExclusionsBox.Text = string.Join('\n', Settings.Winapp2GlobalExclusions);
        CustomPathBox.Text = Settings.CustomWinapp2Path ?? "";
        PostCleanBox.Text = string.Join('\n', Settings.PostCleanCommands);
        SchedulerFrequency.SelectedIndex = Settings.ModernSchedulerFrequency switch
        {
            "Daily" => 1,
            "Weekly" => 2,
            "Logon" => 3,
            _ => 0
        };
        SchedulerTime.Time = Settings.ModernSchedulerTime;

        var history = Settings.Winapp2History.Take(10).ToList();
        HistoryList.ItemsSource = history;
        EmptyHistoryText.Visibility = history.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshHistorySummary();

        RefreshDatabaseStatus();
        _ = RefreshSchedulerAsync();
        _loading = false;
        Winapp2Toggle.Toggled += DatabaseSetting_Changed;
        Winapp3Toggle.Toggled += DatabaseSetting_Changed;
    }

    private void Setting_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.State.SaveSettings();
    }

    private void Concurrency_Changed(Wuxc.NumberBox sender, Wuxc.NumberBoxValueChangedEventArgs args)
    {
        if (_loading || !double.IsFinite(args.NewValue)) return;
        Settings.MaxConcurrentUninstalls = (int)Math.Clamp(args.NewValue, 1, 8);
        App.State.SaveSettings();
    }

    private void Exclusions_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Settings.Winapp2GlobalExclusions = ExclusionsBox.Text
            .Split('\n')
            .Select(x => x.Trim('\r', '\n', ' '))
            .Where(x => x.Length > 0)
            .ToList();
        App.State.SaveSettings();
    }

    private void DatabaseSetting_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Settings.EnableWinapp2 = Winapp2Toggle.IsOn;
        Settings.EnableWinapp3 = Winapp3Toggle.IsOn;
        DatabaseService.Invalidate(App.State);
        RefreshDatabaseStatus();
        DatabaseMessageText.Text = Loc.Get("L4D4A8799");
    }

    private void CustomPath_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Settings.CustomWinapp2Path = string.IsNullOrWhiteSpace(CustomPathBox.Text) ? null : CustomPathBox.Text;
        DatabaseService.Invalidate(App.State);
        RefreshDatabaseStatus();
    }

    private void RefreshDatabaseStatus()
    {
        Winapp2StatusText.Text = !Settings.EnableWinapp2
            ? Loc.Get("L9D30B977")
            : File.Exists(DatabaseService.UserWinapp2Path)
                ? Loc.Format("LC5FF436A", DatabaseService.Describe(DatabaseService.UserWinapp2Path))
                : Loc.Format("LE3B9C985", DatabaseService.Describe(DatabaseService.BundledWinapp2Path));

        Winapp3StatusText.Text = !Settings.EnableWinapp3
            ? Loc.Get("L9D30B977")
            : DatabaseService.Describe(DatabaseService.Winapp3Path);

        if (string.IsNullOrWhiteSpace(Settings.CustomWinapp2Path))
        {
            CustomPathStatusText.Text = Loc.Get("LED022DCA");
            return;
        }

        var path = DatabaseService.Expand(Settings.CustomWinapp2Path);
        CustomPathStatusText.Text = File.Exists(path)
            ? Loc.Format("L31D804B6", DatabaseService.Describe(path))
            : Loc.Get("L22BA18AD");
    }

    private async void DownloadWinapp2_Click(object sender, RoutedEventArgs e) =>
        await DownloadDatabaseAsync(
            DatabaseService.Winapp2Url,
            DatabaseService.UserWinapp2Path,
            DownloadWinapp2Button,
            "Winapp2.ini");

    private async void DownloadWinapp3_Click(object sender, RoutedEventArgs e) =>
        await DownloadDatabaseAsync(
            DatabaseService.Winapp3Url,
            DatabaseService.Winapp3Path,
            DownloadWinapp3Button,
            "Winapp3.ini");

    private async Task DownloadDatabaseAsync(string url, string destination, Button button, string title)
    {
        button.IsEnabled = false;
        DatabaseMessageText.Text = Loc.Format("L84B3B17A", title);
        try
        {
            var progress = new Progress<string>(message => DatabaseMessageText.Text = message);
            var result = await DatabaseService.DownloadAsync(url, destination, progress);
            if (title.StartsWith("Winapp3", StringComparison.OrdinalIgnoreCase))
                Winapp3Toggle.IsOn = true;
            else
                Winapp2Toggle.IsOn = true;
            RefreshDatabaseStatus();
            DatabaseMessageText.Text = result;
            await ShowMessage(title, result, Loc.Get("LF127F2A1"));
        }
        catch (Exception ex)
        {
            DatabaseMessageText.Text = Loc.Format("L8C55E73D", ex.Message);
            await ShowMessage(Loc.Get("LBADC6064"), ex.Message, Loc.Get("L4AE50D30"));
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private async void PickCustomPath_Click(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add(".ini");

        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;

            CustomPathBox.Text = file.Path;
            Settings.CustomWinapp2Path = file.Path;
            DatabaseService.Invalidate(App.State);
            RefreshDatabaseStatus();
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage(Loc.Get("L61E5CA82"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private async void OpenDatabaseFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var folder = Path.GetDirectoryName(DatabaseService.UserWinapp2Path)!;
            Directory.CreateDirectory(folder);
            await Launcher.LaunchFolderPathAsync(folder);
        }
        catch (Exception ex)
        {
            await ShowMessage(Loc.Get("L40B0437C"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private async void ResetWinapp2_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(DatabaseService.UserWinapp2Path))
        {
            DatabaseMessageText.Text = Loc.Get("LCB602057");
            return;
        }

        var confirm = new ContentDialog
        {
            Title = Loc.Get("L3083D603"),
            Content = Loc.Get("LF96606C2"),
            PrimaryButtonText = Loc.Get("LC7AAA967"),
            CloseButtonText = Loc.Get("L0EC753BE"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            File.Delete(DatabaseService.UserWinapp2Path);
            DatabaseService.Invalidate(App.State);
            RefreshDatabaseStatus();
            DatabaseMessageText.Text = Loc.Get("LDB8910A6");
        }
        catch (Exception ex)
        {
            await ShowMessage(Loc.Get("L6FD48812"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private async void OpenCustomFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(CustomEntryService.CustomDir);
            await Launcher.LaunchFolderPathAsync(CustomEntryService.CustomDir);
        }
        catch (Exception ex)
        {
            await ShowMessage(Loc.Get("L40B0437C"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private async void ShowProtectedPaths_Click(object sender, RoutedEventArgs e)
    {
        var text = new TextBox
        {
            Text = string.Join('\n', CleaningService.ProtectedPaths),
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
            MaxHeight = 260
        };
        await new ContentDialog
        {
            Title = Loc.Get("LC217B158"),
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock
                    {
                        Text = Loc.Get("L6B0BA304"),
                        TextWrapping = TextWrapping.Wrap
                    },
                    text
                }
            },
            CloseButtonText = Loc.Get("L4AE50D30"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        }.ShowAsync();
    }

    private async void OpenScheduler_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var opened = await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:task-scheduler"));
            if (opened) return;
        }
        catch { /* URI может не поддерживаться — открываем консоль напрямую */ }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("taskschd.msc")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            SchedulerStatusText.Text = Loc.Format("LDE34B65B", ex.Message);
        }
    }

    private void PostClean_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Settings.PostCleanCommands = PostCleanBox.Text
            .Split('\n')
            .Select(x => x.Trim('\r', '\n', ' '))
            .Where(x => x.Length > 0)
            .ToList();
        App.State.SaveSettings();
    }

    private async void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        var confirm = new ContentDialog
        {
            Title = Loc.Get("L45A13244"),
            Content = Loc.Get("LAFC828C4"),
            PrimaryButtonText = Loc.Get("L98B2073E"),
            CloseButtonText = Loc.Get("L0EC753BE"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        Settings.Winapp2History.Clear();
        App.State.SaveSettings();
        HistoryList.ItemsSource = new List<Winapp2HistoryRecord>();
        EmptyHistoryText.Visibility = Visibility.Visible;
        RefreshHistorySummary();
    }

    private void RefreshHistorySummary()
    {
        var history = Settings.Winapp2History;
        HistorySummaryText.Text = history.Count == 0
            ? Loc.Get("L7618E961")
            : Loc.Format("L248ECA28", history.Count, FormatBytes(history.Sum(x => x.Bytes)));
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return Loc.Get("L63B1FA39");
        if (bytes < 1024) return Loc.Format("L2330A84C", bytes);
        if (bytes < 1024L * 1024) return Loc.Format("LA3722AD4", bytes / 1024.0);
        if (bytes < 1024L * 1024 * 1024) return Loc.Format("L63976663", bytes / (1024.0 * 1024));
        return Loc.Format("LACA07FFB", bytes / (1024.0 * 1024 * 1024));
    }

    private void SchedulerTime_Changed(object sender, Wuxc.TimePickerValueChangedEventArgs args) =>
        Scheduler_Changed(sender, new RoutedEventArgs());

    private void Scheduler_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Settings.ModernSchedulerFrequency = SchedulerFrequency.SelectedIndex switch
        {
            1 => "Daily",
            2 => "Weekly",
            3 => "Logon",
            _ => "Off"
        };
        Settings.ModernSchedulerTime = SchedulerTime.Time;
        App.State.SaveSettings();
    }

    private async void InstallScheduler_Click(object sender, RoutedEventArgs e)
    {
        Scheduler_Changed(sender, e);
        if (Settings.ModernSchedulerFrequency == "Off")
        {
            SchedulerStatusText.Text = Loc.Get("L67EF67D4");
            return;
        }

        var (exit, output) = await SchedulerService.InstallAsync();
        SchedulerStatusText.Text = exit == 0
            ? Loc.Get("L2A35AC2B")
            : Loc.Format("L0C0FA9DF", output);
        await RefreshSchedulerAsync();
    }

    private async void RemoveScheduler_Click(object sender, RoutedEventArgs e)
    {
        var (exit, output) = await SchedulerService.RemoveAsync();
        SchedulerStatusText.Text = exit == 0
            ? Loc.Get("LE386554A")
            : Loc.Format("L4C98F67E", output);
        await RefreshSchedulerAsync();
    }

    private async Task RefreshSchedulerAsync()
    {
        var exists = await SchedulerService.ExistsAsync();
        SchedulerStatusText.Text = exists
            ? Loc.Get("LCC6AFC36")
            : Loc.Get("L8EDB70F9");
    }

    private async void ExportSettings_Click(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Loc.Get("L0EEB286B")
        };
        picker.FileTypeChoices.Add("JSON", [".json"]);

        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;
            await FileIO.WriteTextAsync(file, App.State.Settings.Export());
            await ShowMessage(Loc.Get("LAF2D9899"), Loc.Format("L9A3B2932", file.Path), Loc.Get("LF127F2A1"));
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage(Loc.Get("L3FA166D8"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private async void ImportSettings_Click(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add(".json");

        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;

            App.State.Settings.Import(await FileIO.ReadTextAsync(file));
            DatabaseService.Invalidate(App.State);
            App.ApplyTheme(Settings.Theme);
            AppearanceView.ReloadSettings();
            CookieView.ReloadSettings();
            await ShowMessage(Loc.Get("LC776EFA3"), Loc.Get("L5B332FC6"), Loc.Get("LF127F2A1"));
            Frame.Navigate(typeof(SettingsPage));
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage(Loc.Get("L97FE4F63"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private void SectionsNav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item || item.Tag is not string tag) return;

        var sections = new Dictionary<string, FrameworkElement>
        {
            ["appearance"] = AppearanceSection,
            ["scan"] = ScanSection,
            ["uninstall"] = UninstallSection,
            ["databases"] = DatabaseSection,
            ["rules"] = RulesSection,
            ["history"] = HistorySection,
            ["cookies"] = CookiesSection,
            ["tasks"] = TasksSection,
            ["scheduler"] = SchedulerSection,
            ["backup"] = BackupSection
        };

        foreach (var section in sections.Values)
            section.Visibility = Visibility.Collapsed;

        if (sections.TryGetValue(tag, out var selected))
            selected.Visibility = Visibility.Visible;
        ContentScroll.ChangeView(null, 0, null, false);
    }

    private async Task ShowMessage(string title, string content, string closeText)
    {
        await new ContentDialog
        {
            Title = title,
            Content = content,
            CloseButtonText = closeText,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        }.ShowAsync();
    }
}
