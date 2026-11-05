using System.Windows;
using ManageLogin.tools.pod.viewModel;
using ManageLogin.tools.reSearch.view;
using ManageLogin.tools.reSearch.viewModel;

namespace ManageLogin.tools.pod.view
{
    /// <summary>Cửa sổ POD Keyword: nhập từ khóa gốc, nhờ AI gợi ý từ khóa liên quan cho áo thun POD và sao chép những từ khóa an toàn.</summary>
    public partial class PodKeywordView : Window
    {
        private readonly AiSettingsViewModel _aiSettings;
        private readonly PodKeywordViewModel _vm;

        public PodKeywordView()
        {
            InitializeComponent();

            _aiSettings = new AiSettingsViewModel();
            _vm = new PodKeywordViewModel(_aiSettings);
            DataContext = _vm;

            _vm.AiSettingsRequested += (_, _) => new SettingsDialog(_aiSettings) { Owner = this }.ShowDialog();
        }
    }
}
