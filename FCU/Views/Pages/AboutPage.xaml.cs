using System.Diagnostics;
using BCU.WinUI.Localization;
using System.Reflection;
using System.Runtime.InteropServices;
using BCU.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BCU.WinUI.Views.Pages;

public sealed partial class AboutPage : Page
{
    private readonly string _version;
    private ReleaseInfo? _release;

    public AboutPage()
    {
        InitializeComponent();
        _version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "6.3";
        VersionText.Text = Loc.Format("L4CC75508", _version, RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant());
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        InstallUpdateButton.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = Loc.Get("LE321CF3E");
        ReleaseLink.Visibility = Visibility.Collapsed;
        SetupLink.Visibility = Visibility.Collapsed;
        DownloadLink.Visibility = Visibility.Collapsed;

        try
        {
            var release = await UpdateService.CheckAsync();
            _release = release;

            UpdateStatusText.Text = IsNewer(release.Tag, _version)
                ? Loc.Format("L00D764E9", release.Name, release.Tag, release.Published) +
                  Loc.Format("L2EC671EA", _version)
                : Loc.Format("LB4719482", release.Name, release.Tag, release.Published);

            ReleaseLink.NavigateUri = new Uri(release.HtmlUrl);
            ReleaseLink.Visibility = Visibility.Visible;

            if (release.SetupUrl is not null)
            {
                SetupLink.NavigateUri = new Uri(release.SetupUrl);
                SetupLink.Visibility = Visibility.Visible;
                if (IsNewer(release.Tag, _version)) InstallUpdateButton.Visibility = Visibility.Visible;
            }

            if (release.ArchiveUrl is not null)
            {
                DownloadLink.NavigateUri = new Uri(release.ArchiveUrl);
                DownloadLink.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = Loc.Format("LB3DE2047", ex.Message);
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
        }
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_release?.SetupUrl is null) return;

        CheckUpdateButton.IsEnabled = false;
        InstallUpdateButton.IsEnabled = false;
        SetupLink.IsEnabled = false;
        DownloadLink.IsEnabled = false;

        var progress = new Progress<double>(percent =>
            UpdateStatusText.Text = Loc.Format("LBB03A8DD", percent));

        try
        {
            var setupPath = await UpdateService.DownloadSetupAsync(_release.SetupUrl, progress);
            UpdateStatusText.Text = Loc.Get("LC0EC64E7");

            Process.Start(new ProcessStartInfo(setupPath)
            {
                Arguments = "/SILENT /NOCANCEL /NORESTART /CLOSEAPPLICATIONS",
                UseShellExecute = true
            });

            await Task.Delay(800);
            Application.Current.Exit();
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = Loc.Format("LE56292CA", ex.Message);
            CheckUpdateButton.IsEnabled = true;
            InstallUpdateButton.IsEnabled = true;
            SetupLink.IsEnabled = true;
            DownloadLink.IsEnabled = true;
        }
    }

    private static bool IsNewer(string tag, string current)
    {
        return Version.TryParse(tag.TrimStart('v', 'V'), out var releaseVersion) &&
               Version.TryParse(current, out var currentVersion) &&
               releaseVersion > currentVersion;
    }
}
