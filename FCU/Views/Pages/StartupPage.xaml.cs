using System.Diagnostics;
using BCU.WinUI.Models;
using BCU.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;

namespace BCU.WinUI.Views.Pages;

public sealed partial class StartupPage : Page
{
    private readonly StartupService _service = new();
    private List<StartupItem> _items = [];
    private string _sortColumn = "Name";
    private bool _sortDescending;

    public StartupPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    private void Refresh()
    {
        try
        {
            _items = _service.Load();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            Status.Text = $"Ошибка чтения автозагрузки: {ex.Message}";
        }
    }

    private void ApplyFilter()
    {
        var query = SearchBox.Text.Trim();
        var shown = string.IsNullOrEmpty(query)
            ? _items
            : _items.Where(x => x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                                x.Command.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        var ordered = _sortColumn switch
        {
            "Command" => shown.OrderBy(x => x.Command, StringComparer.OrdinalIgnoreCase),
            "Path" => shown.OrderBy(x => x.RegistryPath, StringComparer.OrdinalIgnoreCase),
            _ => shown.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
        };
        StartupList.ItemsSource = (_sortDescending ? ordered.Reverse() : ordered).ToList();
        Status.Text = $"Записей: {shown.Count} из {_items.Count} • включено: {_items.Count(x => x.IsEnabled)}";
    }

    /// <summary>Заголовки столбцов сортируют список так же, как на странице «Программы».</summary>
    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string column) return;
        if (_sortColumn == column) _sortDescending = !_sortDescending;
        else
        {
            _sortColumn = column;
            _sortDescending = false;
        }
        ApplyFilter();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();

    private void Search_Changed(object sender, RoutedEventArgs e) => ApplyFilter();

    private async void Enabled_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox box || box.DataContext is not StartupItem item) return;
        var error = _service.Toggle(item, box.IsChecked == true);
        if (error != null) await ShowMessage("Не удалось изменить запись", error, "Закрыть");
        Refresh();
    }

    private async void Enable_Click(object sender, RoutedEventArgs e) => await SetSelectedAsync(true);

    private async void Disable_Click(object sender, RoutedEventArgs e) => await SetSelectedAsync(false);

    private async Task SetSelectedAsync(bool enabled)
    {
        var selected = StartupList.SelectedItems.Cast<StartupItem>().ToList();
        if (selected.Count == 0)
        {
            await ShowMessage("Нет выбранных записей", "Выберите записи в списке.", "Понятно");
            return;
        }

        var errors = selected.Select(item => _service.Toggle(item, enabled)).Where(x => x != null).ToList();
        Refresh();
        if (errors.Count > 0)
            await ShowMessage("Часть записей не изменена", string.Join("\n", errors.Take(5)), "Закрыть");
        else
            Status.Text = $"Изменено записей: {selected.Count}";
    }

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        var selected = StartupList.SelectedItems.Cast<StartupItem>().ToList();
        if (selected.Count == 0)
        {
            await ShowMessage("Нет выбранных записей", "Выберите записи в списке.", "Понятно");
            return;
        }

        var confirm = new ContentDialog
        {
            Title = "Удалить записи автозагрузки?",
            Content = $"Будет удалено записей: {selected.Count}. Перед удалением рекомендуется создать резервную копию.",
            PrimaryButtonText = "Удалить",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        var errors = selected.Select(item => _service.Remove(item)).Where(x => x != null).ToList();
        Refresh();
        await ShowMessage("Готово",
            $"Удалено: {selected.Count - errors.Count} • Ошибок: {errors.Count}", "Понятно");
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var nameBox = new TextBox { Header = "Название", PlaceholderText = "Моя программа" };
        var commandBox = new TextBox { Header = "Команда", PlaceholderText = "C:\\Program Files\\App\\app.exe -autostart" };
        var scopeBox = new ComboBox { Header = "Область", SelectedIndex = 0 };
        scopeBox.Items.Add("Текущий пользователь");
        scopeBox.Items.Add("Все пользователи (администратор)");

        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(nameBox);
        panel.Children.Add(commandBox);
        panel.Children.Add(scopeBox);

        var dialog = new ContentDialog
        {
            Title = "Новая запись автозагрузки",
            Content = panel,
            PrimaryButtonText = "Добавить",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        var error = _service.Create(nameBox.Text, commandBox.Text, scopeBox.SelectedIndex == 1);
        Refresh();
        await ShowMessage(error == null ? "Запись добавлена" : "Ошибка",
            error ?? $"Добавлена запись «{nameBox.Text}».", "Понятно");
    }

    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        var item = StartupList.SelectedItems.Cast<StartupItem>().FirstOrDefault();
        if (item == null) return;

        try
        {
            if (item.IsRegistry)
            {
                var hive = item.RegistryHive == RegistryHive.CurrentUser ? "HKCU" : "HKLM";
                var key = $"{hive}\\{item.RegistryPath}";
                Process.Start(new ProcessStartInfo("regedit.exe", $@"/regedit64 ""{key}""")
                {
                    UseShellExecute = true
                });
            }
            else
            {
                var folder = Path.GetDirectoryName(item.FilePath);
                if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                    await Launcher.LaunchFolderPathAsync(folder);
            }
        }
        catch (Exception ex)
        {
            await ShowMessage("Ошибка", ex.Message, "Закрыть");
        }
    }

    private async void Run_Click(object sender, RoutedEventArgs e)
    {
        var item = StartupList.SelectedItems.Cast<StartupItem>().FirstOrDefault();
        if (item == null) return;
        var error = _service.Run(item);
        if (error != null) await ShowMessage("Не удалось запустить", error, "Закрыть");
    }

    private async void Backup_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = "автозагрузка-резерв"
        };
        picker.FileTypeChoices.Add("Текстовый файл", [".txt"]);
        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            var lines = _items.Select(x =>
                $"{(x.IsEnabled ? "1" : "0")}\t{x.Name}\t{x.Source}\t{x.Command}");
            await FileIO.WriteTextAsync(file, string.Join("\n", lines));
            Status.Text = $"Резервная копия сохранена: {file.Path}";
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage("Ошибка резервной копии", ex.Message, "Закрыть");
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = "автозагрузка"
        };
        picker.FileTypeChoices.Add("Текстовый файл", [".txt"]);
        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            var lines = _items.Select(x => $"{x.Name}\t{x.Source}\t{x.Command}");
            await FileIO.WriteTextAsync(file, string.Join("\n", lines));
            Status.Text = $"Экспортировано записей: {_items.Count}";
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage("Ошибка экспорта", ex.Message, "Закрыть");
        }
    }

    private static async Task ShowMessage(string title, string content, string closeText)
    {
        await new ContentDialog
        {
            Title = title,
            Content = content,
            CloseButtonText = closeText,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = App.MainWindow?.Content is FrameworkElement root ? root.XamlRoot : null
        }.ShowAsync();
    }
}
