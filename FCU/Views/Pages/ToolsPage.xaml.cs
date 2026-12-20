using BCU.WinUI.Services;
using BCU.WinUI.Localization;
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
        HintService.Bind(ToolsHint, "tools.hint");
    }

    private async void ExportJson_Click(object sender, RoutedEventArgs e) =>
        await ExportAsync(".json", Loc.Get("L16BE6D22"), "JSON", text => text);

    private async void ExportCsv_Click(object sender, RoutedEventArgs e) =>
        await ExportAsync(".csv", Loc.Get("L16BE6D22"), "CSV", text => text);

    private async Task ExportAsync(string extension, string baseName, string choice, Func<string, string> transform)
    {
        if (App.State.Apps.Count == 0)
        {
            Status.Text = Loc.Get("L7AB09EF1");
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
            Status.Text = Loc.Format("LA6F5EAE1", file.Path);
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            Status.Text = Loc.Format("L8C2A3EC2", ex.Message);
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (App.State.Apps.Count == 0)
        {
            Status.Text = Loc.Get("L79A07069");
            return;
        }

        var package = new DataPackage();
        package.SetText(string.Join("\n", App.State.Apps.Select(a => a.Name)));
        Clipboard.SetContent(package);
        Status.Text = Loc.Format("LB3A84D26", App.State.Apps.Count);
    }

    private async void ClipboardTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (App.State.Apps.Count == 0)
        {
            Status.Text = Loc.Get("L79A07069");
            return;
        }
        var selected = App.State.Apps.Where(a => a.IsSelected).ToList();
        var dialog = new ClipboardCopyDialog(selected.Count > 0 ? selected : App.State.Apps)
        {
            XamlRoot = XamlRoot
        };
        await dialog.ShowAsync();
        Status.Text = Loc.Get("L94A8E275");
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
            Title = Loc.Get("L41484A9D"),
            Content = Loc.Get("LB304F936"),
            PrimaryButtonText = Loc.Get("L98B2073E"),
            CloseButtonText = Loc.Get("L0EC753BE"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        var count = 0;
        foreach (var file in Directory.EnumerateFiles(folder, "*.log"))
        {
            try { File.Delete(file); count++; } catch { /* file in use */ }
        }
        Status.Text = Loc.Format("L9FB09620", count);
    }
}
