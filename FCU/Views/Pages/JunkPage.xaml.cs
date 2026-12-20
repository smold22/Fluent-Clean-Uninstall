using BCU.WinUI.Models;
using BCU.WinUI.Localization;
using BCU.WinUI.Services;
using BCU.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;

namespace BCU.WinUI.Views.Pages;

public sealed partial class JunkPage : Page
{
    public JunkPageViewModel ViewModel { get; }

    private readonly JunkService _service = new();

    public JunkPage()
    {
        ViewModel = new JunkPageViewModel();
        InitializeComponent();
        HintService.Bind(JunkHint, "junk.hint");
    }

    private void Selection_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox box && box.DataContext is JunkItem item)
            ViewModel.CurrentItem = item;
        ViewModel.NotifySelection();
    }

    private void RuleSelection_Changed(object sender, RoutedEventArgs e)
    {
        ViewModel.NotifyRuleSelection();
    }

    private async void Clean_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedCount == 0)
        {
            await ShowMessage(Loc.Get("L18418BDA"), Loc.Get("LFCF259F3"), Loc.Get("LF127F2A1"));
            return;
        }

        var confirm = new ContentDialog
        {
            Title = Loc.Get("L7B21365F"),
            Content = Loc.Format("L198251E0", ViewModel.SelectedCount, ViewModel.SelectedSizeText),
            PrimaryButtonText = Loc.Get("L86EA33AE"),
            CloseButtonText = Loc.Get("L0EC753BE"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        await ViewModel.CleanAsync();
        await ShowMessage(Loc.Get("L6AF73862"), ViewModel.CleanResultMessage, Loc.Get("LF127F2A1"));
    }

    private async void Backup_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedCount == 0)
        {
            await ShowMessage(Loc.Get("L18418BDA"), Loc.Get("LAA5A8FC1"), Loc.Get("LF127F2A1"));
            return;
        }

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Loc.Get("L45FE845A")
        };
        picker.FileTypeChoices.Add(Loc.Get("L69977EE7"), [".zip"]);

        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;

            var result = await _service.BackupAsync(ViewModel.Items, file.Path);
            var text = result.Errors.Count == 0
                ? Loc.Format("L56DBFE5E", result.Count, file.Path)
                : Loc.Format("LA1902260", result.Count, result.Errors.Count) +
                  string.Join("\n", result.Errors.Take(5));
            await ShowMessage(Loc.Get("L72F931BD"), text, Loc.Get("LF127F2A1"));
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage(Loc.Get("L587B733F"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Items.Count == 0)
        {
            await ShowMessage(Loc.Get("LDD5016C8"), Loc.Get("LEC2F6C2B"), Loc.Get("LF127F2A1"));
            return;
        }

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Loc.Get("L38A27416")
        };
        picker.FileTypeChoices.Add("CSV", [".csv"]);

        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            await FileIO.WriteTextAsync(file, ToolsService.ToJunkCsv(ViewModel.Items));
            await ShowMessage(Loc.Get("L32C7246A"), Loc.Format("L9A3B2932", file.Path), Loc.Get("LF127F2A1"));
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage(Loc.Get("L3FA166D8"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        var item = ViewModel.CurrentItem;
        if (item == null) return;

        try
        {
            if (Directory.Exists(item.Path))
                await Launcher.LaunchFolderPathAsync(item.Path);
            else if (File.Exists(item.Path))
                await Launcher.LaunchFileAsync(await StorageFile.GetFileFromPathAsync(item.Path));
            else
                await ShowMessage(Loc.Get("L1259571A"), Loc.Get("LF7C07D41"), Loc.Get("LF127F2A1"));
        }
        catch (Exception ex)
        {
            await ShowMessage(Loc.Get("L72AECD9A"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private async void Details_Click(object sender, RoutedEventArgs e)
    {
        var item = ViewModel.CurrentItem;
        if (item == null)
        {
            await ShowMessage(Loc.Get("L99BF044D"), Loc.Get("LEEBC028C"), Loc.Get("LF127F2A1"));
            return;
        }

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = item.Name, FontSize = 19, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = Loc.Format("L01D3D97E", item.Path), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = Loc.Format("LA2894EE4", item.Reason), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = Loc.Format("L3F454A01", item.TypeText, item.SizeText) });
        panel.Children.Add(new TextBlock { Text = Loc.Format("L6C99EA77", item.ModifiedText), Opacity = 0.75 });

        await new ContentDialog
        {
            Title = Loc.Get("L70491FB6"),
            Content = panel,
            CloseButtonText = Loc.Get("L4AE50D30"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        }.ShowAsync();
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
