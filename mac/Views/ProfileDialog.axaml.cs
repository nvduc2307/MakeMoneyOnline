using Avalonia.Controls;
using Avalonia.Interactivity;
using ManageLoginMac.ViewModels;

namespace ManageLoginMac.Views;

public partial class ProfileDialog : Window
{
    public ProfileDialog()
    {
        InitializeComponent();
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ProfileDialogViewModel vm && vm.Validate())
            Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
