using BCU.WinUI.Integration.Winapp2.Services;
using BCU.WinUI.Localization;
using BCU.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace BCU.WinUI.Views.Settings;

/// <summary>
/// Окно управления cookie браузеров: discovers stores through winsqlite3.dll,
/// показывает найденные домены и сохраняет выбранные для исключения из очистки.
/// </summary>
public sealed partial class CookieSettingsView : UserControl
{
    private readonly HashSet<string> _detected = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _kept = new(StringComparer.OrdinalIgnoreCase);
    private bool _loading;
    private bool _loadedOnce;

    public CookieSettingsView()
    {
        InitializeComponent();
        LoadFromSettings();
        Loaded += async (_, _) =>
        {
            if (_loadedOnce) return;
            _loadedOnce = true;
            await RefreshDomainsAsync();
        };
    }

    public void ReloadSettings()
    {
        LoadFromSettings();
        RefreshLists();
    }

    private void LoadFromSettings()
    {
        _kept.Clear();
        foreach (var domain in App.State.Settings.Current.CookieDomainsToKeep.Select(CookieService.NormalizeDomain))
            if (domain.Length > 0) _kept.Add(domain);
        RefreshLists();
    }

    private void SaveKeepList()
    {
        App.State.Settings.Current.CookieDomainsToKeep = _kept
            .OrderBy(domain => domain, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        App.State.SaveSettings();
    }

    private async Task RefreshDomainsAsync()
    {
        if (_loading) return;
        _loading = true;
        RefreshButton.IsEnabled = false;
        StatusText.Text = Loc.Get("LF998640D");

        try
        {
            var scan = await Task.Run(CookieService.ScanDomains);
            _detected.Clear();
            foreach (var domain in scan.Domains) _detected.Add(domain);
            RefreshLists();
            StatusText.Text = scan.StoresUnavailable > 0
                ? Loc.Format("L148B9E07", scan.Domains.Count, scan.StoresFound, scan.StoresUnavailable)
                : Loc.Format("L58A77CAE", scan.Domains.Count, scan.StoresFound);
        }
        finally
        {
            _loading = false;
            RefreshButton.IsEnabled = true;
        }
    }

    private void Keep_Click(object sender, RoutedEventArgs e)
    {
        foreach (var domain in AvailableList.SelectedItems.Cast<string>().ToArray())
        {
            var normalized = CookieService.NormalizeDomain(domain);
            if (normalized.Length > 0) _kept.Add(normalized);
        }
        SaveKeepList();
        RefreshLists();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        foreach (var domain in KeptList.SelectedItems.Cast<string>().ToArray())
            _kept.Remove(domain);
        SaveKeepList();
        RefreshLists();
    }

    private void AddGoogle_Click(object sender, RoutedEventArgs e) => AddPreset(CookiePresets.GoogleDomains);

    private void AddYandex_Click(object sender, RoutedEventArgs e) => AddPreset(CookiePresets.YandexDomains);

    private void AddPreset(IEnumerable<string> domains)
    {
        var added = 0;
        foreach (var domain in domains.Select(CookieService.NormalizeDomain))
            if (domain.Length > 0 && _kept.Add(domain)) added++;

        SaveKeepList();
        RefreshLists();
        StatusText.Text = Loc.Format("L853EC131", added);
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        var domains = AvailableList.SelectedItems.Cast<string>().ToArray();
        if (_loading || domains.Length == 0) return;

        var confirm = new ContentDialog
        {
            Title = Loc.Get("L427473BF"),
            Content = Loc.Format("LBF419F70", domains.Length),
            PrimaryButtonText = Loc.Get("L86EA33AE"),
            CloseButtonText = Loc.Get("L0EC753BE"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

        _loading = true;
        RefreshButton.IsEnabled = false;
        StatusText.Text = Loc.Get("LF998640D");
        var unavailable = 0;
        try { unavailable = await Task.Run(() => CookieService.DeleteDomains(domains, _kept)); }
        finally
        {
            _loading = false;
            RefreshButton.IsEnabled = true;
        }

        await RefreshDomainsAsync();
        if (unavailable > 0)
            StatusText.Text = Loc.Format("LFBC7F503", unavailable);
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(".txt");
        InitializePicker(picker);

        try
        {
            var file = await picker.PickSingleFileAsync();
            if (file is null) return;

            foreach (var line in File.ReadLines(file.Path))
            {
                var value = line.Trim();
                if (value.Length == 0 || value.StartsWith('#') || value.StartsWith(';') || value.StartsWith('['))
                    continue;

                var domain = CookieService.NormalizeDomain(value);
                if (domain.Length > 0) _kept.Add(domain);
            }
            SaveKeepList();
            RefreshLists();
            StatusText.Text = Loc.Format("L0B676FDD", _kept.Count);
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            StatusText.Text = ex.Message;
        }
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = "cookies"
        };
        picker.FileTypeChoices.Add(Loc.Get("L986096B5"), [".txt"]);
        InitializePicker(picker);

        try
        {
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;
            File.WriteAllLines(file.Path,
                _kept.OrderBy(domain => domain, StringComparer.CurrentCultureIgnoreCase));
            StatusText.Text = Loc.Format("L9FB13CFC", file.Path);
        }
        catch (Exception ex) when (ex.HResult != unchecked((int)0x800704C7))
        {
            StatusText.Text = ex.Message;
        }
    }

    private static void InitializePicker(object picker)
    {
        var window = App.MainWindow
            ?? throw new InvalidOperationException(Loc.Get("L0DAABEBD"));
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(window));
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshDomainsAsync();

    private void Search_TextChanged(object sender, TextChangedEventArgs e) => RefreshLists();

    private void Available_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e) => Keep_Click(sender, e);

    private void Kept_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e) => Remove_Click(sender, e);

    // Контекстное меню действует на строку под курсором, а не на устаревшее выделение.
    private void CookieList_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not ListView list || e.OriginalSource is not FrameworkElement element ||
            element.DataContext is not string domain) return;
        if (list.SelectedItems.Contains(domain)) return;
        list.SelectedItems.Clear();
        list.SelectedItem = domain;
    }

    private void AvailableMenu_Opening(object sender, object e)
    {
        var enabled = AvailableList.SelectedItems.Count > 0;
        KeepMenuItem.IsEnabled = DeleteMenuItem.IsEnabled = enabled;
    }

    private void KeptMenu_Opening(object sender, object e)
    {
        RemoveMenuItem.IsEnabled = KeptList.SelectedItems.Count > 0;
        ExportMenuItem.IsEnabled = _kept.Count > 0;
    }

    private void RefreshLists()
    {
        var availableFilter = AvailableSearch?.Text?.Trim() ?? "";
        var keptFilter = KeptSearch?.Text?.Trim() ?? "";

        AvailableList.ItemsSource = _detected
            .Where(domain => !_kept.Contains(domain) &&
                             (availableFilter.Length == 0 ||
                              domain.Contains(availableFilter, StringComparison.CurrentCultureIgnoreCase)))
            .OrderBy(domain => domain, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        KeptList.ItemsSource = _kept
            .Where(domain => keptFilter.Length == 0 ||
                             domain.Contains(keptFilter, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(domain => domain, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }
}
