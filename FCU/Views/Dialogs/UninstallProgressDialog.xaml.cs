using System.Collections.ObjectModel;
using BCU.WinUI.Services;
using Microsoft.UI.Xaml.Controls;

namespace BCU.WinUI.Views.Dialogs;

public sealed partial class UninstallProgressDialog : ContentDialog
{
    public ObservableCollection<string> Log { get; } = [];

    public UninstallProgressDialog()
    {
        InitializeComponent();
        PrimaryButtonClick += (_, _) => Hide();
    }

    /// <summary>Runs the supplied work while streaming messages into the dialog log.</summary>
    public async Task<List<UninstallResult>> RunAsync(
        Func<IProgress<string>, Task<List<UninstallResult>>> work)
    {
        var progress = new Progress<string>(message =>
        {
            Log.Add(message);
            LogList.ScrollIntoView(message);
        });

        return await work(progress);
    }

    /// <summary>Marks the work as finished and allows the user to close the dialog.</summary>
    public void Complete()
    {
        Bar.IsIndeterminate = false;
        Bar.Value = 100;
        IsPrimaryButtonEnabled = true;
    }
}
