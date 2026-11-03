using Avalonia.Controls;
using Avalonia.Interactivity;
using ManageLoginMac.ViewModels;

namespace ManageLoginMac.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private async void CopyCode_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || !vm.TwoFactor.HasCode) return;

        try
        {
            if (Clipboard != null)
                await Clipboard.SetTextAsync(vm.TwoFactor.Code);
            vm.Success("Đã sao chép mã OTP");
        }
        catch
        {
            vm.Error("Không thể sao chép mã OTP");
        }
    }
}
