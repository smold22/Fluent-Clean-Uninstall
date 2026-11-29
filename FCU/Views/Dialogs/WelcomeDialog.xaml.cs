using Microsoft.UI.Xaml;
using BCU.WinUI.Localization;
using Microsoft.UI.Xaml.Controls;

namespace BCU.WinUI.Views.Dialogs;

public sealed partial class WelcomeDialog : ContentDialog
{
    private bool _secondPage;

    public bool IncludeStoreApps => StoreOption.IsChecked == true;
    public bool MeasureFolders => SizeOption.IsChecked == true;

    public WelcomeDialog()
    {
        InitializeComponent();
        PrimaryButtonClick += (_, args) =>
        {
            if (_secondPage) return;
            args.Cancel = true; // keep dialog open while showing page two
            _secondPage = true;
            Page1.Visibility = Visibility.Collapsed;
            Page2.Visibility = Visibility.Visible;
            PrimaryButtonText = Loc.Get("L14EAA871");
        };
    }
}
