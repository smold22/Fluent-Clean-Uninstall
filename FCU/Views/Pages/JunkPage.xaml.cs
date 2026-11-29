using BCU.WinUI.Models;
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
            await ShowMessage("Нет выбранных объектов", "Отметьте объекты для удаления.", "Понятно");
            return;
        }

        var confirm = new ContentDialog
        {
            Title = "Удалить выбранные остатки?",
            Content = $"Будет удалено объектов: {ViewModel.SelectedCount} (≈ {ViewModel.SelectedSizeText}). Это действие нельзя отменить.",
            PrimaryButtonText = "Удалить",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        await ViewModel.CleanAsync();
        await ShowMessage("Очистка завершена", ViewModel.CleanResultMessage, "Понятно");
    }

    private async void Backup_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedCount == 0)
        {
            await ShowMessage("Нет выбранных объектов", "Отметьте объекты для резервной копии.", "Понятно");
            return;
        }

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = "резерв-остатков"
        };
        picker.FileTypeChoices.Add("ZIP-архив", [".zip"]);

        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;

            var result = await _service.BackupAsync(ViewModel.Items, file.Path);
            var text = result.Errors.Count == 0
                ? $"Скопировано файлов: {result.Count}.\nАрхив: {file.Path}"
                : $"Скопировано файлов: {result.Count}. Ошибок: {result.Errors.Count}.\n" +
                  string.Join("\n", result.Errors.Take(5));
            await ShowMessage("Резервная копия", text, "Понятно");
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage("Резервная копия не создана", ex.Message, "Закрыть");
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Items.Count == 0)
        {
            await ShowMessage("Экспорт", "Сначала выполните сканирование.", "Понятно");
            return;
        }

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = "остатки-программ"
        };
        picker.FileTypeChoices.Add("CSV", [".csv"]);

        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            await FileIO.WriteTextAsync(file, ToolsService.ToJunkCsv(ViewModel.Items));
            await ShowMessage("Экспорт завершён", $"Файл сохранён: {file.Path}", "Понятно");
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage("Ошибка экспорта", ex.Message, "Закрыть");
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
                await ShowMessage("Открыть", "Объект больше не существует.", "Понятно");
        }
        catch (Exception ex)
        {
            await ShowMessage("Ошибка", ex.Message, "Закрыть");
        }
    }

    private async void Details_Click(object sender, RoutedEventArgs e)
    {
        var item = ViewModel.CurrentItem;
        if (item == null)
        {
            await ShowMessage("Сведения", "Отметьте объект в списке.", "Понятно");
            return;
        }

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = item.Name, FontSize = 19, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = $"Путь: {item.Path}", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = $"Причина: {item.Reason}", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = $"Тип: {item.TypeText} • Размер: {item.SizeText}" });
        panel.Children.Add(new TextBlock { Text = $"Изменён: {item.ModifiedText}", Opacity = 0.75 });

        await new ContentDialog
        {
            Title = "Сведения об остатке",
            Content = panel,
            CloseButtonText = "Закрыть",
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
