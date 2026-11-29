using BCU.WinUI.Models;
using BCU.WinUI.Localization;
using BCU.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BCU.WinUI.Views.Dialogs;

/// <summary>
/// Shown right after a successful uninstall: scans for folders left by the removed apps
/// and removes only the items the user explicitly checks.
/// </summary>
public sealed partial class LeftoversAfterUninstallDialog : ContentDialog
{
    private readonly IReadOnlyCollection<InstalledApp> _apps;
    private readonly JunkService _service = new();
    private bool _loaded;

    public string ResultMessage { get; private set; } = "";

    private IEnumerable<JunkItem> AllItems =>
        LeftoversList.ItemsSource as IEnumerable<JunkItem> ?? [];

    public LeftoversAfterUninstallDialog(IReadOnlyCollection<InstalledApp> apps)
    {
        _apps = apps;
        InitializeComponent();
        Loaded += async (_, _) => await LoadAsync();
        PrimaryButtonClick += Primary_Click;
    }

    private async Task LoadAsync()
    {
        if (_loaded) return;
        _loaded = true;
        IsPrimaryButtonEnabled = false;
        StatusText.Text = Loc.Get("LEDBBAE7C");

        try
        {
            var items = await _service.FindLeftoversAsync(_apps);
            LeftoversList.ItemsSource = items;
            StatusText.Text = items.Count == 0
                ? Loc.Get("L3C98EB17")
                : Loc.Format("LE13B2A56", items.Count);
            IsPrimaryButtonEnabled = items.Count > 0;
        }
        catch (Exception ex)
        {
            StatusText.Text = Loc.Format("LFC81AF61", ex.Message);
        }
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in AllItems) item.IsSelected = true;
    }

    private void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in AllItems) item.IsSelected = false;
    }

    private async void Primary_Click(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (!_loaded)
        {
            args.Cancel = true;
            return;
        }

        var selected = AllItems.Where(x => x.IsSelected).ToList();
        if (selected.Count == 0)
        {
            args.Cancel = true;
            StatusText.Text = Loc.Get("LDC47FFF0");
            return;
        }

        var deferral = args.GetDeferral();
        var closeText = CloseButtonText;
        CloseButtonText = null;
        IsPrimaryButtonEnabled = false;
        StatusText.Text = Loc.Get("L4C4836A7");

        try
        {
            string? backupPath = null;
            if (BackupToggle.IsChecked == true)
            {
                var directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "FCU", "Backups");
                Directory.CreateDirectory(directory);
                backupPath = Path.Combine(directory, Loc.Format("L6008D83D", DateTime.Now));

                StatusText.Text = Loc.Get("LB09CAC4B");
                var backup = await _service.BackupAsync(selected, backupPath);
                if (backup.Errors.Count > 0)
                {
                    args.Cancel = true;
                    ResultMessage = Loc.Get("L124ABBE9") +
                                    string.Join("\n", backup.Errors.Take(3));
                    StatusText.Text = ResultMessage;
                    return;
                }
            }

            var result = await _service.CleanAsync(selected);
            var lines = new List<string> { Loc.Format("LCEB63DE2", result.Deleted) };
            if (backupPath is not null) lines.Add(Loc.Format("L8C17F308", backupPath));
            if (result.Errors.Count > 0)
                lines.Add(Loc.Format("LB7CB529E", result.Errors.Count) + string.Join("\n", result.Errors.Take(3)));
            ResultMessage = string.Join("\n", lines);
            StatusText.Text = ResultMessage;
        }
        catch (Exception ex)
        {
            args.Cancel = true;
            ResultMessage = Loc.Format("L3570A602", ex.Message);
            StatusText.Text = ResultMessage;
        }
        finally
        {
            CloseButtonText = closeText;
            deferral.Complete();
        }
    }
}
