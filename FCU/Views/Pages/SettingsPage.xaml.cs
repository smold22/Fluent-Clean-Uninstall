using BCU.WinUI.Integration.Winapp2.Services;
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
        DatabaseMessageText.Text = "Набор правил будет перечитан при открытии страниц «Очистка» и «Очистка остатков».";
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
            ? "Отключено"
            : File.Exists(DatabaseService.UserWinapp2Path)
                ? $"Локальная копия: {DatabaseService.Describe(DatabaseService.UserWinapp2Path)}"
                : $"Встроенная копия: {DatabaseService.Describe(DatabaseService.BundledWinapp2Path)}";

        Winapp3StatusText.Text = !Settings.EnableWinapp3
            ? "Отключено"
            : DatabaseService.Describe(DatabaseService.Winapp3Path);

        if (string.IsNullOrWhiteSpace(Settings.CustomWinapp2Path))
        {
            CustomPathStatusText.Text = "Не задан — используется только основная база.";
            return;
        }

        var path = DatabaseService.Expand(Settings.CustomWinapp2Path);
        CustomPathStatusText.Text = File.Exists(path)
            ? $"Файл найден: {DatabaseService.Describe(path)}"
            : "Файл не найден — будет проигнорирован.";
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
        DatabaseMessageText.Text = $"Загрузка {title}…";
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
            await ShowMessage(title, result, "Понятно");
        }
        catch (Exception ex)
        {
            DatabaseMessageText.Text = $"Ошибка загрузки: {ex.Message}";
            await ShowMessage("Ошибка загрузки", ex.Message, "Закрыть");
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
            await ShowMessage("Выбор файла", ex.Message, "Закрыть");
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
            await ShowMessage("Не удалось открыть папку", ex.Message, "Закрыть");
        }
    }

    private async void ResetWinapp2_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(DatabaseService.UserWinapp2Path))
        {
            DatabaseMessageText.Text = "Локальная копия не создана — используется встроенная база.";
            return;
        }

        var confirm = new ContentDialog
        {
            Title = "Вернуть встроенную базу?",
            Content = "Загруженная копия Winapp2.ini будет удалена. Встроенная база останется доступной.",
            PrimaryButtonText = "Вернуть",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            File.Delete(DatabaseService.UserWinapp2Path);
            DatabaseService.Invalidate(App.State);
            RefreshDatabaseStatus();
            DatabaseMessageText.Text = "Используется встроенная копия Winapp2.ini.";
        }
        catch (Exception ex)
        {
            await ShowMessage("Не удалось удалить копию", ex.Message, "Закрыть");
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
            await ShowMessage("Не удалось открыть папку", ex.Message, "Закрыть");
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
            Title = "Защищённые пути",
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock
                    {
                        Text = "Эти пути всегда пропускаются, независимо от правил базы данных. В них хранятся данные расширений браузера, без которых некоторые приложения (менеджеры паролей, блокировщики рекламы) работают некорректно.",
                        TextWrapping = TextWrapping.Wrap
                    },
                    text
                }
            },
            CloseButtonText = "Закрыть",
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
            SchedulerStatusText.Text = $"Не удалось открыть планировщик: {ex.Message}";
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
            Title = "Очистить историю?",
            Content = "Все записи истории очистки будут удалены.",
            PrimaryButtonText = "Очистить",
            CloseButtonText = "Отмена",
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
            ? "записей о запусках пока нет"
            : $"{history.Count} запусков · всего освобождено {FormatBytes(history.Sum(x => x.Bytes))}";
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 Б";
        if (bytes < 1024) return $"{bytes} Б";
        if (bytes < 1024L * 1024) return $"{bytes / 1024.0:F1} КБ";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):F1} МБ";
        return $"{bytes / (1024.0 * 1024 * 1024):F2} ГБ";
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
            SchedulerStatusText.Text = "Выберите частоту: ежедневно, еженедельно или при входе.";
            return;
        }

        var (exit, output) = await SchedulerService.InstallAsync();
        SchedulerStatusText.Text = exit == 0
            ? "Задача создана или обновлена."
            : $"Ошибка создания задачи: {output}";
        await RefreshSchedulerAsync();
    }

    private async void RemoveScheduler_Click(object sender, RoutedEventArgs e)
    {
        var (exit, output) = await SchedulerService.RemoveAsync();
        SchedulerStatusText.Text = exit == 0
            ? "Задача удалена."
            : $"Ошибка удаления задачи: {output}";
        await RefreshSchedulerAsync();
    }

    private async Task RefreshSchedulerAsync()
    {
        var exists = await SchedulerService.ExistsAsync();
        SchedulerStatusText.Text = exists
            ? "Задача планировщика установлена."
            : "Задача планировщика не установлена.";
    }

    private async void ExportSettings_Click(object sender, RoutedEventArgs e)
    {
        var picker = new Windows.Storage.Pickers.FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = "настройки-fcu"
        };
        picker.FileTypeChoices.Add("JSON", [".json"]);

        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;
            await FileIO.WriteTextAsync(file, App.State.Settings.Export());
            await ShowMessage("Экспорт настроек", $"Файл сохранён: {file.Path}", "Понятно");
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage("Ошибка экспорта", ex.Message, "Закрыть");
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
            await ShowMessage("Импорт настроек", "Настройки применены. Страница будет обновлена.", "Понятно");
            Frame.Navigate(typeof(SettingsPage));
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage("Ошибка импорта", ex.Message, "Закрыть");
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
