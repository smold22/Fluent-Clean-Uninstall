using System.Diagnostics;
using BCU.WinUI.Localization;
using BCU.WinUI.Models;
using BCU.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BCU.WinUI.Views.Dialogs;

/// <summary>WinUI replacement for BeginUninstallTaskWizard: related apps, process check, settings and confirmation.</summary>
public sealed partial class UninstallWizardDialog : ContentDialog
{
    private readonly List<InstalledApp> _targets;
    private readonly List<InstalledApp> _related = [];
    private int _step;

    public List<InstalledApp> SelectedApps { get; } = [];

    public UninstallWizardDialog(IEnumerable<InstalledApp> targets)
    {
        _targets = targets.Select(app => new InstalledApp
        {
            Id = app.Id, Source = app.Source, Name = app.Name, Publisher = app.Publisher,
            Version = app.Version, InstallDate = app.InstallDate, InstallLocation = app.InstallLocation,
            UninstallString = app.UninstallString, QuietUninstallString = app.QuietUninstallString,
            ModifyString = app.ModifyString, IconPath = app.IconPath, HelpLink = app.HelpLink,
            AboutLink = app.AboutLink, RegistryKeyName = app.RegistryKeyName, RegistryPath = app.RegistryPath,
            IsSystemComponent = app.IsSystemComponent, IsProtected = app.IsProtected, Is64Bit = app.Is64Bit,
            Kind = app.Kind, EstimatedSizeBytes = app.EstimatedSizeBytes, Comment = app.Comment,
            IsSelected = true
        }).ToList();

        InitializeComponent();

        TargetList.ItemsSource = _targets;
        BuildRelatedList();

        var settings = App.State.Settings.Current;
        SilentToggle.IsOn = settings.SilentUninstall;
        ConfirmToggle.IsOn = settings.ConfirmUninstall;
        ConcurrencyBox.Value = Math.Clamp(settings.MaxConcurrentUninstalls, 1, 8);

        PrimaryButtonClick += Primary_Click;
        SecondaryButtonClick += Secondary_Click;
        UpdateStep();
    }

    private void BuildRelatedList()
    {
        _related.Clear();
        var targetIds = _targets.Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var candidate in App.State.Apps)
        {
            if (targetIds.Contains(candidate.Id)) continue;
            var samePublisher = !string.IsNullOrWhiteSpace(candidate.Publisher) &&
                                _targets.Any(x => string.Equals(x.Publisher, candidate.Publisher, StringComparison.OrdinalIgnoreCase));
            var similarName = _targets.Any(x => SharesPrefix(x.Name, candidate.Name));
            if (!samePublisher && !similarName) continue;

            _related.Add(new InstalledApp
            {
                Id = candidate.Id, Source = candidate.Source, Name = candidate.Name,
                Publisher = candidate.Publisher, Version = candidate.Version,
                InstallDate = candidate.InstallDate, InstallLocation = candidate.InstallLocation,
                UninstallString = candidate.UninstallString, Kind = candidate.Kind,
                EstimatedSizeBytes = candidate.EstimatedSizeBytes, Comment = candidate.Comment
            });
            if (_related.Count >= 100) break;
        }

        RelatedList.ItemsSource = _related;
    }

    private static bool SharesPrefix(string left, string right)
    {
        var a = Normalize(left);
        var b = Normalize(right);
        return a.Length >= 6 && b.Length >= 6 && a[..6] == b[..6];
    }

    private static string Normalize(string value) =>
        new(value.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    private void CheckProcesses_Click(object sender, RoutedEventArgs e)
    {
        var names = _targets.Where(x => x.IsSelected).Select(x => Normalize(x.Name))
            .Where(x => x.Length >= 4).ToHashSet();
        var running = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var process in Process.GetProcesses())
            {
                var name = Normalize(process.ProcessName);
                if (names.Any(target => name.Contains(target) || target.Contains(name)))
                    running.Add(process.ProcessName);
            }
        }
        catch { /* some processes are not accessible */ }

        ProcessText.Text = running.Count == 0
            ? Loc.Get("LDC8D7ED5")
            : Loc.Format("L8BB300BB", string.Join(", ", running.Take(15)));
    }

    private void Primary_Click(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (_step < 3)
        {
            args.Cancel = true;
            _step++;
            UpdateStep();
            return;
        }

        SelectedApps.Clear();
        SelectedApps.AddRange(_targets.Where(x => x.IsSelected));
        SelectedApps.AddRange(_related.Where(x => x.IsSelected));

        var settings = App.State.Settings.Current;
        settings.SilentUninstall = SilentToggle.IsOn;
        settings.ConfirmUninstall = ConfirmToggle.IsOn;
        settings.MaxConcurrentUninstalls = (int)Math.Clamp(ConcurrencyBox.Value, 1, 8);
        App.State.SaveSettings();

        if (!string.IsNullOrWhiteSpace(NoteBox.Text))
            NotesService.SetAll(SelectedApps.Select(x => (x.Id, NoteBox.Text)));
    }

    private void Secondary_Click(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true;
        if (_step == 0) return;
        _step--;
        UpdateStep();
    }

    private void UpdateStep()
    {
        Step1.Visibility = _step == 0 ? Visibility.Visible : Visibility.Collapsed;
        Step2.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step3.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Step4.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;
        SecondaryButtonText = _step == 0 ? "" : Loc.Get("LF6DAB074");
        IsSecondaryButtonEnabled = _step > 0;
        PrimaryButtonText = _step == 3 ? Loc.Get("L527A5147") : Loc.Get("L9C714CF2");

        if (_step == 3)
        {
            var apps = _targets.Where(x => x.IsSelected).Concat(_related.Where(x => x.IsSelected)).ToList();
            var bytes = apps.Sum(x => x.EstimatedSizeBytes);
            var size = bytes <= 0 ? Loc.Get("LAF96A914")
                : bytes >= 1024L * 1024 * 1024
                    ? Loc.Format("LACA07FFB", bytes / (1024.0 * 1024 * 1024))
                    : Loc.Format("L63976663", bytes / (1024.0 * 1024));
            SummaryText.Text = Loc.Format("L06204B71", apps.Count) +
                               Loc.Format("L30E793FB", size) +
                               string.Join("\n", apps.Select(x => $"• {x.Name}"));
        }
    }
}
