using System.Diagnostics;
using BCU.WinUI.Localization;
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
        HintService.Bind(StartupHint, "startup.hint");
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
            Status.Text = Loc.Format("LD180CCE3", ex.Message);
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
        Status.Text = Loc.Format("LDEE965CF", shown.Count, _items.Count, _items.Count(x => x.IsEnabled));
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
        if (error != null) await ShowMessage(Loc.Get("LB17B5ABA"), error, Loc.Get("L4AE50D30"));
        Refresh();
    }

    private async void Enable_Click(object sender, RoutedEventArgs e) => await SetSelectedAsync(true);

    private async void Disable_Click(object sender, RoutedEventArgs e) => await SetSelectedAsync(false);

    private async Task SetSelectedAsync(bool enabled)
    {
        var selected = StartupList.SelectedItems.Cast<StartupItem>().ToList();
        if (selected.Count == 0)
        {
            await ShowMessage(Loc.Get("LFBBA1536"), Loc.Get("LD4E07B3C"), Loc.Get("LF127F2A1"));
            return;
        }

        var errors = selected.Select(item => _service.Toggle(item, enabled)).Where(x => x != null).ToList();
        Refresh();
        if (errors.Count > 0)
            await ShowMessage(Loc.Get("LFAF1F277"), string.Join("\n", errors.Take(5)), Loc.Get("L4AE50D30"));
        else
            Status.Text = Loc.Format("LFB9C2FF3", selected.Count);
    }

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        var selected = StartupList.SelectedItems.Cast<StartupItem>().ToList();
        if (selected.Count == 0)
        {
            await ShowMessage(Loc.Get("LFBBA1536"), Loc.Get("LD4E07B3C"), Loc.Get("LF127F2A1"));
            return;
        }

        var confirm = new ContentDialog
        {
            Title = Loc.Get("LBFFEBDB8"),
            Content = Loc.Format("LB5B8BAE4", selected.Count),
            PrimaryButtonText = Loc.Get("L86EA33AE"),
            CloseButtonText = Loc.Get("L0EC753BE"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        var errors = selected.Select(item => _service.Remove(item)).Where(x => x != null).ToList();
        Refresh();
        await ShowMessage(Loc.Get("L398C7D4F"),
            Loc.Format("LB7A9B4E3", selected.Count - errors.Count, errors.Count), Loc.Get("LF127F2A1"));
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var nameBox = new TextBox { Header = Loc.Get("L3DE49828"), PlaceholderText = Loc.Get("L7FE1D1E9") };
        var commandBox = new TextBox { Header = Loc.Get("L0FE2342C"), PlaceholderText = "C:\\Program Files\\App\\app.exe -autostart" };
        var scopeBox = new ComboBox { Header = Loc.Get("LECF9896F"), SelectedIndex = 0 };
        scopeBox.Items.Add(Loc.Get("L3D93B99A"));
        scopeBox.Items.Add(Loc.Get("L50B498D2"));

        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(nameBox);
        panel.Children.Add(commandBox);
        panel.Children.Add(scopeBox);

        var dialog = new ContentDialog
        {
            Title = Loc.Get("L1E9E3220"),
            Content = panel,
            PrimaryButtonText = Loc.Get("L559A87F7"),
            CloseButtonText = Loc.Get("L0EC753BE"),
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        var error = _service.Create(nameBox.Text, commandBox.Text, scopeBox.SelectedIndex == 1);
        Refresh();
        await ShowMessage(error == null ? Loc.Get("L3B975457") : Loc.Get("L72AECD9A"),
            error ?? Loc.Format("L8B186DCB", nameBox.Text), Loc.Get("LF127F2A1"));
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
            await ShowMessage(Loc.Get("L72AECD9A"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private async void Run_Click(object sender, RoutedEventArgs e)
    {
        var item = StartupList.SelectedItems.Cast<StartupItem>().FirstOrDefault();
        if (item == null) return;
        var error = _service.Run(item);
        if (error != null) await ShowMessage(Loc.Get("LA5775ABD"), error, Loc.Get("L4AE50D30"));
    }

    private async void Backup_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Loc.Get("LC4F11F80")
        };
        picker.FileTypeChoices.Add(Loc.Get("L6E4A3290"), [".txt"]);
        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            var lines = _items.Select(x =>
                $"{(x.IsEnabled ? "1" : "0")}\t{x.Name}\t{x.Source}\t{x.Command}");
            await FileIO.WriteTextAsync(file, string.Join("\n", lines));
            Status.Text = Loc.Format("L186AE970", file.Path);
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage(Loc.Get("L91C4A9D4"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Loc.Get("L8A9FB4BB")
        };
        picker.FileTypeChoices.Add(Loc.Get("L6E4A3290"), [".txt"]);
        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            var lines = _items.Select(x => $"{x.Name}\t{x.Source}\t{x.Command}");
            await FileIO.WriteTextAsync(file, string.Join("\n", lines));
            Status.Text = Loc.Format("L3441017E", _items.Count);
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage(Loc.Get("L3FA166D8"), ex.Message, Loc.Get("L4AE50D30"));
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
