using BCU.WinUI.Services;
using BCU.WinUI.Views.Dialogs;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;

namespace BCU.WinUI.Views.Pages;

public sealed partial class ToolsPage : Page
{
    public ToolsPage()
    {
        InitializeComponent();
    }

    private async void ExportJson_Click(object sender, RoutedEventArgs e) =>
        await ExportAsync(".json", "список-программ", "JSON", text => text);

    private async void ExportCsv_Click(object sender, RoutedEventArgs e) =>
        await ExportAsync(".csv", "список-программ", "CSV", text => text);

    private async Task ExportAsync(string extension, string baseName, string choice, Func<string, string> transform)
    {
        if (App.State.Apps.Count == 0)
        {
            Status.Text = "Список программ пуст — сначала обновите его на вкладке «Программы».";
            return;
        }

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = baseName
        };
        picker.FileTypeChoices.Add(choice, [extension]);

        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;

            var text = extension == ".csv"
                ? ToolsService.ToCsv(App.State.Apps)
                : ToolsService.ToJson(App.State.Apps);
            await FileIO.WriteTextAsync(file, transform(text));
            Status.Text = $"Сохранено: {file.Path}";
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            Status.Text = $"Ошибка: {ex.Message}";
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (App.State.Apps.Count == 0)
        {
            Status.Text = "Список программ пуст.";
            return;
        }

        var package = new DataPackage();
        package.SetText(string.Join("\n", App.State.Apps.Select(a => a.Name)));
        Clipboard.SetContent(package);
        Status.Text = $"Скопировано названий: {App.State.Apps.Count}";
    }

    private async void ClipboardTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (App.State.Apps.Count == 0)
        {
            Status.Text = "Список программ пуст.";
            return;
        }
        var selected = App.State.Apps.Where(a => a.IsSelected).ToList();
        var dialog = new ClipboardCopyDialog(selected.Count > 0 ? selected : App.State.Apps)
        {
            XamlRoot = XamlRoot
        };
        await dialog.ShowAsync();
        Status.Text = "Сведения скопированы в буфер обмена.";
    }

    private async void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        var folder = ToolsService.LogsFolder;
        Directory.CreateDirectory(folder);
        try { await Launcher.LaunchFolderPathAsync(folder); }
        catch (Exception ex) { Status.Text = ex.Message; }
    }

    private async void ClearLogs_Click(object sender, RoutedEventArgs e)
    {
        var folder = ToolsService.LogsFolder;
        if (!Directory.Exists(folder)) return;

        var confirm = new ContentDialog
        {
            Title = "Очистить логи?",
            Content = "Будут удалены файлы .log в папке приложения. Настройки не затрагиваются.",
            PrimaryButtonText = "Очистить",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        var count = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "*.log"))
        {
            try { File.Delete(file); count++; } catch { /* file in use */ }
        }
        Status.Text = $"Удалено файлов: {count}";
    }
}
