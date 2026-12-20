using BCU.WinUI.Models;
using BCU.WinUI.Localization;
using BCU.WinUI.Services;
using BCU.WinUI.ViewModels;
using BCU.WinUI.Views.Dialogs;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.System;

namespace BCU.WinUI.Views.Pages;

public sealed partial class ApplicationsPage : Page
{
    public ApplicationsPageViewModel ViewModel { get; }

    private readonly UninstallService _uninstaller = new();

    public ApplicationsPage()
    {
        ViewModel = new ApplicationsPageViewModel();
        InitializeComponent();
        HintService.Bind(DetailsHint, "applications.detailsHint");
        Loaded += async (_, _) => await ViewModel.LoadAsync();
    }

    private void AppsList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.CurrentApp = AppsList.SelectedItem as InstalledApp;

    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button) ViewModel.Sort(button.Tag as string);
    }

    private async void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedCount == 0)
        {
            await ShowMessage(Loc.Get("LE9A9E0E9"), Loc.Get("L3DAF6820"), Loc.Get("LF127F2A1"));
            return;
        }

        if (App.State.Settings.Current.ConfirmUninstall)
        {
            var confirm = new ContentDialog
            {
                Title = Loc.Get("L9DAEB7E9"),
                Content = Loc.Format("LC7E587A5", ViewModel.SelectedCount) +
                          Loc.Format("LA67CC0F7", ViewModel.SelectedSizeText),
                PrimaryButtonText = Loc.Get("L86EA33AE"),
                CloseButtonText = Loc.Get("L0EC753BE"),
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };
            if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
        }

        // Snapshot before uninstalling: removed apps disappear from the list, but their
        // names are still needed to look for leftover files afterwards.
        var targets = ViewModel.Apps.Where(a => a.IsSelected).ToList();

        var progress = new UninstallProgressDialog { XamlRoot = XamlRoot };
        var showing = progress.ShowAsync();
        List<UninstallResult> results = [];
        try
        {
            results = await progress.RunAsync(report => ViewModel.UninstallSelectedAsync(report));
        }
        finally
        {
            var hasFailures = results.Count > 0 && results.Any(r => !r.Success);
            progress.Complete(hasFailures);
            // При ошибках оставляем окно открытым, чтобы пользователь мог прочитать журнал.
            if (!hasFailures)
            {
                await Task.Delay(700);
                try { progress.Hide(); } catch { /* already closed by the user */ }
            }
        }
        await showing;

        if (App.State.Settings.Current.SearchLeftoversAfterUninstall)
            await OfferLeftoverCleanupAsync(results, targets);

        // Сообщаем об ошибках после диалога остатков: модальное окно здесь
        // заблокировало бы автоматический поиск остатков до закрытия пользователем.
        var failures = results.Count(r => !r.Success);
        if (failures > 0)
        {
            var details = string.Join("\n", results.Where(r => !r.Success).Select(r => r.Message).Distinct().Take(5));
            var message = Loc.Format("LF2F49E0F", failures);
            if (!string.IsNullOrWhiteSpace(details))
                message += "\n\n" + details;
            await ShowMessage(Loc.Get("L8290129F"), message, Loc.Get("LF127F2A1"));
        }
    }

    private async Task OfferLeftoverCleanupAsync(
        IReadOnlyList<UninstallResult> results, IReadOnlyList<InstalledApp> targets)
    {
        var removedApps = targets
            .Where((app, index) => index < results.Count &&
                                   (results[index].Success || !JunkService.RegistryKeyStillExists(app)))
            .ToList();
        if (removedApps.Count == 0) return;

        var dialog = new LeftoversAfterUninstallDialog(removedApps) { XamlRoot = XamlRoot };
        await dialog.ShowAsync();
        if (!string.IsNullOrWhiteSpace(dialog.ResultMessage))
            await ShowMessage(Loc.Get("LFA1EC430"), dialog.ResultMessage, Loc.Get("LF127F2A1"));
    }

    private async void Wizard_Click(object sender, RoutedEventArgs e)
    {
        var targets = ViewModel.Apps.Where(a => a.IsSelected).ToList();
        if (targets.Count == 0) targets = ViewModel.Apps.ToList();
        if (targets.Count == 0)
        {
            await ShowMessage(Loc.Get("L7F0DE99F"), Loc.Get("L2092BC3F"), Loc.Get("LF127F2A1"));
            return;
        }

        var wizard = new UninstallWizardDialog(targets) { XamlRoot = XamlRoot };
        if (await wizard.ShowAsync() != ContentDialogResult.Primary || wizard.SelectedApps.Count == 0) return;

        foreach (var app in ViewModel.Apps) app.IsSelected = false;
        foreach (var app in wizard.SelectedApps)
        {
            var existing = ViewModel.Apps.FirstOrDefault(a => a.Id == app.Id);
            if (existing != null) existing.IsSelected = true;
        }
        ViewModel.NotifySelection();
        await Task.Yield();
        Uninstall_Click(sender, e);
    }

    private async void Properties_Click(object sender, RoutedEventArgs e)
    {
        var app = ViewModel.CurrentApp;
        if (app == null)
        {
            await ShowMessage(Loc.Get("L70BC23DE"), Loc.Get("LB3918AA0"), Loc.Get("LF127F2A1"));
            return;
        }

        var dialog = new AppPropertiesDialog(app) { XamlRoot = XamlRoot };
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            try { _uninstaller.Modify(app); }
            catch (Exception ex) { await ShowMessage(Loc.Get("L72AECD9A"), ex.Message, Loc.Get("L4AE50D30")); }
        }
        else if (result == ContentDialogResult.Secondary)
        {
            foreach (var item in ViewModel.Apps) item.IsSelected = false;
            app.IsSelected = true;
            ViewModel.NotifySelection();
            Uninstall_Click(sender, e);
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Loc.Get("L16BE6D22")
        };
        picker.FileTypeChoices.Add("JSON", [".json"]);
        picker.FileTypeChoices.Add("CSV", [".csv"]);
        try
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker,
                WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow));
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;

            var apps = ViewModel.Apps.Where(a => a.IsSelected).ToList();
            if (apps.Count == 0) apps = ViewModel.Apps.ToList();

            var text = file.FileType.Equals(".csv", StringComparison.OrdinalIgnoreCase)
                ? ToolsService.ToCsv(apps)
                : ToolsService.ToJson(apps);
            await FileIO.WriteTextAsync(file, text);
            await ShowMessage(Loc.Get("L32C7246A"), Loc.Format("L9A3B2932", file.Path), Loc.Get("LF127F2A1"));
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            await ShowMessage(Loc.Get("L15B42EDC"), ex.Message, Loc.Get("L4AE50D30"));
        }
    }

    private async void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var app = ViewModel.CurrentApp;
        if (app == null || !Directory.Exists(app.InstallLocation)) return;
        try { await Launcher.LaunchFolderPathAsync(app.InstallLocation); }
        catch (Exception ex) { await ShowMessage(Loc.Get("L72AECD9A"), ex.Message, Loc.Get("L4AE50D30")); }
    }

    private async void Modify_Click(object sender, RoutedEventArgs e)
    {
        var app = ViewModel.CurrentApp;
        if (app == null) return;
        try { _uninstaller.Modify(app); }
        catch (Exception ex) { await ShowMessage(Loc.Get("L72AECD9A"), ex.Message, Loc.Get("L4AE50D30")); }
    }

    private void Comment_LostFocus(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CurrentApp is { } app) ViewModel.SaveComment(app);
    }

    private static async Task ShowMessage(string title, string content, string closeText)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            CloseButtonText = closeText,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = App.MainWindow?.Content is FrameworkElement root ? root.XamlRoot : null
        };
        await dialog.ShowAsync();
    }
}


