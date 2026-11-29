using System.Text;
using BCU.WinUI.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace BCU.WinUI.Views.Dialogs;

public sealed partial class ClipboardCopyDialog : ContentDialog
{
    private readonly List<InstalledApp> _apps;

    public string Pattern { get; set; } = "{Name}\t{Version}\t{Publisher}";

    private static readonly (string Name, string Token)[] Tokens =
    [
        ("Название", "{Name}"),
        ("Издатель", "{Publisher}"),
        ("Версия", "{Version}"),
        ("Дата установки", "{Date}"),
        ("Размер", "{Size}"),
        ("Тип", "{Kind}"),
        ("Папка установки", "{Location}"),
        ("Команда удаления", "{Uninstall}")
    ];

    public ClipboardCopyDialog(IEnumerable<InstalledApp> apps)
    {
        _apps = apps.ToList();
        InitializeComponent();
        foreach (var token in Tokens) PatternBox.Items.Add(token.Name);
        PatternBox.SelectedIndex = 0;
        PatternText.Text = Pattern;
        Refresh();
        PrimaryButtonClick += (_, _) =>
        {
            var package = new DataPackage();
            package.SetText(ResultText.Text);
            Clipboard.SetContent(package);
        };
    }

    private void PatternBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PatternBox.SelectedIndex < 0 || PatternBox.SelectedIndex >= Tokens.Length) return;
        var token = Tokens[PatternBox.SelectedIndex].Token;
        var box = PatternText;
        var selectionStart = box.SelectionStart;
        box.Text = box.Text.Insert(selectionStart, token);
        box.SelectionStart = selectionStart + token.Length;
        Refresh();
    }

    private void Pattern_Changed(object sender, RoutedEventArgs e)
    {
        Pattern = PatternText.Text;
        Refresh();
    }

    private void Refresh()
    {
        var builder = new StringBuilder();
        foreach (var app in _apps)
        {
            var line = PatternText.Text
                .Replace("{Name}", app.Name)
                .Replace("{Publisher}", app.Publisher)
                .Replace("{Version}", app.Version)
                .Replace("{Date}", app.InstallDate)
                .Replace("{Size}", app.SizeText)
                .Replace("{Kind}", app.KindText)
                .Replace("{Location}", app.InstallLocation)
                .Replace("{Uninstall}", app.UninstallString);

            if (UnescapeBox.IsChecked == true)
                line = line.Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\r", "\r");

            builder.AppendLine(line);
        }
        ResultText.Text = builder.ToString();
        CountText.Text = $"Строк: {_apps.Count}";
    }
}
