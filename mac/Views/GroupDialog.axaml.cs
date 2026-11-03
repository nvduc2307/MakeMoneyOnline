using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ManageLoginMac.ViewModels;

namespace ManageLoginMac.Views;

public partial class GroupDialog : Window
{
    public GroupDialog()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            TxtGroupName.Focus();
            TxtGroupName.SelectAll();
        };
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is GroupDialogViewModel vm && vm.Validate())
            Close(true);
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void TxtGroupName_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Save_Click(sender, e);
    }
}
