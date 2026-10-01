using CommunityToolkit.Mvvm.ComponentModel;

namespace ManageLogin.tools.manage.model
{
    /// <summary>Một tiện ích mở rộng (extension) trong màn "Quản lý Extensions".</summary>
    public class ExtensionItem : ObservableObject
    {
        private bool _isEnabled;

        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string SourceLabel { get; set; } = "Từ Omnilogin";
        public bool IsInstalled { get; set; }

        public string StatusLabel => IsInstalled ? "Đã cài" : "Chưa cài";

        public bool IsEnabled
        {
            get => _isEnabled;
            set => SetProperty(ref _isEnabled, value);
        }
    }
}
