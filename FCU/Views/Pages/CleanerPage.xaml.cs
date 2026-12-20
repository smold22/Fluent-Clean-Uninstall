using System.Diagnostics;
using BCU.WinUI.Localization;
using BCU.WinUI.Models;
using BCU.WinUI.Services;
using BCU.WinUI.ViewModels;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace BCU.WinUI.Views.Pages;

public sealed partial class CleanerPage : Page
{
    private static readonly Dictionary<int, string[]> BrowserProcesses = new()
    {
        [3006] = ["msedge"],
        [3026] = ["firefox"],
        [3027] = ["opera"],
        [3029] = ["chrome"],
        [3033] = ["vivaldi"],
        [3034] = ["brave"],
        [3035] = ["opera"]
    };

    public CleanerPageViewModel ViewModel { get; }

    public CleanerPage()
    {
        ViewModel = new CleanerPageViewModel();
        InitializeComponent();
        HintService.Bind(CleanerHint, "cleaner.hint");
        Loaded += CleanerPage_Loaded;
    }

    private async void CleanerPage_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= CleanerPage_Loaded;
        await ViewModel.LoadAsync();
    }

    private void Search_Changed(object sender, RoutedEventArgs e)
    {
        ViewModel.SearchText = SearchBox.Text;
    }

    private void EntryCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: CleanerEntryItem entry })
            ViewModel.CurrentEntry = entry;
        ViewModel.NotifySelection();
    }

    private void ResultSelection_Changed(object sender, RoutedEventArgs e)
    {
        ViewModel.NotifyResults();
    }

    private async void CategoryAnalyze_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: CleanerCategoryItem category }) return;
        foreach (var entry in category.Entries) entry.IsSelected = true;
        ViewModel.NotifySelection();
        await ViewModel.AnalyzeAsync(category.Entries.ToList());
    }

    private async void CategoryClean_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: CleanerCategoryItem category }) return;
        foreach (var entry in category.Entries) entry.IsSelected = true;
        ViewModel.NotifySelection();
        await ViewModel.AnalyzeAsync(category.Entries.ToList());
        await CleanWithConfirmation(null);
    }

    private async void EntryAnalyze_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: CleanerEntryItem entry }) return;
        ViewModel.CurrentEntry = entry;
        await ViewModel.AnalyzeEntryAsync(entry);
    }

    private async void EntryClean_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: CleanerEntryItem entry }) return;
        ViewModel.CurrentEntry = entry;
        await ViewModel.AnalyzeEntryAsync(entry);
        await CleanWithConfirmation(entry);
    }

    private async void EntrySource_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: CleanerEntryItem entry }) return;

        var code = new TextBox
        {
            Text = string.IsNullOrWhiteSpace(entry.RawText) ? Loc.Get("LC7A51524") : entry.RawText,
            IsReadOnly = true,
            TextWrapping = TextWrapping.NoWrap,
            AcceptsReturn = true
        };

        await new ContentDialog
        {
            Title = Loc.Format("L87104460", entry.Name),
            Content = new ScrollViewer { Content = code, Height = 420 },
            CloseButtonText = Loc.Get("L4AE50D30"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        }.ShowAsync();
    }

    private async void Clean_Click(object sender, RoutedEventArgs e)
    {
        await CleanWithConfirmation(null);
    }

    private async Task CleanWithConfirmation(CleanerEntryItem? only)
    {
        if (ViewModel.SelectedResultCount == 0)
        {
            await ShowMessage(Loc.Get("L18418BDA"), Loc.Get("L5A09EC7C"), Loc.Get("LF127F2A1"));
            return;
        }

        var running = RunningBrowsers(only);
        if (running.Count > 0 &&
            !await Confirm(Loc.Format("LE900AF86", string.Join(", ", running)),
                Loc.Get("L1C48D393"),
                Loc.Get("L3F75368A")))
            return;

        var warnings = ViewModel.GetWarnings(only);
        if (warnings.Count > 0)
        {
            var text = new TextBlock
            {
                Text = Loc.Get("LA1B84FBE") + string.Join("\n\n", warnings),
                TextWrapping = TextWrapping.Wrap
            };
            if (!await Confirm(Loc.Get("L0641AB0F"), text, Loc.Get("L3F75368A"))) return;
        }

        if (!await Confirm(Loc.Get("LE0764E5D"),
                Loc.Format("L198251E0", ViewModel.SelectedResultCount, ViewModel.SelectedResultSizeText),
                Loc.Get("L86EA33AE")))
            return;

        await ViewModel.CleanAsync(only);
        await ShowMessage(Loc.Get("L6AF73862"), ViewModel.CleanResultMessage, Loc.Get("LF127F2A1"));
    }

    private List<string> RunningBrowsers(CleanerEntryItem? only)
    {
        var entries = only is not null
            ? [only]
            : ViewModel.Results.Where(x => x.IsSelected).Select(x => x.Entry).Distinct();

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (entry.Entry.LangSecRef is int code && BrowserProcesses.TryGetValue(code, out var processes))
                foreach (var name in processes) names.Add(name);
        }

        return names.Where(name =>
        {
            try { return Process.GetProcessesByName(name).Length > 0; }
            catch { return false; }
        }).ToList();
    }

    private async Task<bool> Confirm(string title, object content, string primaryText)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = primaryText,
            CloseButtonText = Loc.Get("L0EC753BE"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private void ExcludeFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string path } || string.IsNullOrWhiteSpace(path)) return;
        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory)) return;
        ViewModel.AddGlobalExclusion($"FILE|{directory}|{Path.GetFileName(path)}");
    }

    private void ExcludeFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string path } || string.IsNullOrWhiteSpace(path)) return;
        var directory = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory)) return;
        ViewModel.AddGlobalExclusion($"PATH|{directory}");
    }

    private async void ResultRow_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is not Grid { DataContext: CleanerResultLine line }) return;

        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new TextBlock
        {
            Text = Loc.Format("L4FF8A218", line.EntryName),
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });

        var all = ViewModel.Results.Where(x => ReferenceEquals(x.Entry, line.Entry)).ToList();
        AddDetailGroup(panel, Loc.Get("LCDEA63F8"), all.Where(x => !x.IsRegistry).ToList());
        AddDetailGroup(panel, Loc.Get("LB543BD83"), all.Where(x => x.IsRegistry).ToList());

        var dialog = new ContentDialog
        {
            Title = Loc.Get("L25D02C97"),
            Content = new ScrollViewer { Content = panel, Height = 420 },
            PrimaryButtonText = Loc.Get("LC3B5F98B"),
            CloseButtonText = Loc.Get("L4AE50D30"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        foreach (var item in all) item.IsSelected = true;
        ViewModel.NotifyResults();
        await CleanWithConfirmation(line.Entry);
    }

    private static void AddDetailGroup(StackPanel panel, string title, IReadOnlyList<CleanerResultLine> lines)
    {
        panel.Children.Add(new TextBlock
        {
            Text = $"{title} ({lines.Count})",
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        foreach (var line in lines.Take(200))
        {
            panel.Children.Add(new TextBlock
            {
                Text = $"{line.Kind}: {line.Path}",
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            });
        }
        if (lines.Count > 200)
        {
            panel.Children.Add(new TextBlock
            {
                Text = Loc.Format("LAC167D75", lines.Count - 200),
                FontSize = 12,
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap
            });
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
