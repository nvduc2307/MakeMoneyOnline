using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ManageLogin.tools.manage.viewModel
{
    /// <summary>ViewModel cho hộp thoại "Hồ sơ mới" (tạo profile mới).</summary>
    public class CreateProfileViewModel : ObservableObject
    {
        /// <summary>Nguồn proxy tương ứng với "không dùng proxy" - khi chọn giá trị này thì không bắt buộc nhập địa chỉ.</summary>
        private const string NoProxySource = "Không dùng proxy (kết nối trực tiếp)";

        /// <summary>Nguồn proxy "Tùy chỉnh" - dùng địa chỉ proxy người dùng tự nhập.</summary>
        private const string CustomProxySource = "Tùy chỉnh";

        private string _profileName = string.Empty;
        private string _selectedGroup = "1: Default group";
        private string _startUrl = string.Empty;
        private string _proxySource = NoProxySource;
        private string _proxyProtocol = "Socks5";
        private string _proxyAddress = string.Empty;
        private string _proxyHost = string.Empty;
        private string _proxyPort = string.Empty;
        private string _proxyUsername = string.Empty;
        private string _proxyPassword = string.Empty;
        private bool _showProxySplitStatus;
        private bool _isPasswordVisible;

        /// <summary>Chặn đệ quy khi đồng bộ hai chiều giữa ô "Kết nối" (gộp) và các ô Host/Port/Username/Password (tách riêng).</summary>
        private bool _isSyncingProxyFields;
        private string _browserEngine = "Chrome 148 (v63)";
        private string _selectedOs = "Window";
        private string _selectedBrowser = "Chrome";
        private string _browserVersion = "148.0.7778.56";
        private string _selectedResolution = "Ngẫu nhiên";
        private string _selectedLanguage = "Mặc định";
        private string _selectedDialogTab = "Thêm";
        private bool _isAdvancedExpanded;

        private bool _isProfileNameInvalid;
        private bool _isGroupInvalid;
        private bool _isProxyAddressInvalid;
        private bool _isStartUrlInvalid;
        private string _validationMessage = string.Empty;

        private bool _isCheckingProxy;
        private string _proxyCheckResult = string.Empty;
        private bool _proxyCheckSucceeded;

        private bool _isEditMode;

        /// <summary>Tạo ViewModel; <paramref name="groups"/> là danh sách nhóm hiện có (dạng "id: Tên nhóm",
        /// xem GroupStorageService.FormatGroupLabel) để đổ vào ComboBox chọn nhóm - lấy từ trang Quản lý nhóm
        /// để hai nơi luôn khớp nhau. Nếu không truyền (vd. lúc thiết kế giao diện), dùng nhóm mặc định.</summary>
        public CreateProfileViewModel(IEnumerable<string>? groups = null, IEnumerable<model.ProfileStorageItem>? sourceProfiles = null)
        {
            var groupList = groups?.ToList();
            Groups = new ObservableCollection<string>(
                groupList != null && groupList.Count > 0 ? groupList : new List<string> { "1: Default group" });
            _selectedGroup = Groups[0];

            ProxySources = new ObservableCollection<string>
            {
                "Không dùng proxy (kết nối trực tiếp)",
                "Tùy chỉnh",
            };

            ProxyProtocols = new ObservableCollection<string>
            {
                "Socks5",
                "HTTP",
                "HTTPS",
                "Socks4",
            };

            BrowserEngines = new ObservableCollection<string>
            {
                "Chrome 148 (v63)",
                "Chrome 147 (v62)",
                "Chrome 146 (v61)",
            };

            OsOptions = new ObservableCollection<string> { "Window", "MacOS", "Linux", "Android", "iPhone", "Custom" };
            BrowserOptions = new ObservableCollection<string> { "Chrome", "Edge" };
            BrowserVersions = new ObservableCollection<string> { "148.0.7778.56", "147.0.7690.89", "146.0.7602.45" };
            ResolutionOptions = new ObservableCollection<string> { "Theo máy hiện tại", "Ngẫu nhiên", "Tùy chỉnh" };
            LanguageOptions = new ObservableCollection<string> { "Mặc định", "Ngẫu nhiên", "Tùy chỉnh" };
            DialogTabs = new ObservableCollection<string> { "Thêm", "Tạo nhanh", "Từ bảng tính", "Từ hồ sơ đã xuất" };

            StartUrls = new ObservableCollection<string>();
            StartUrls.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsFormValid));

            AddUrlCommand = new RelayCommand(() =>
            {
                var trimmed = StartUrl?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(trimmed))
                    return;

                // Kiểm tra định dạng ngay khi bấm "+ Thêm URL" (thay vì để dồn tới lúc bấm "Tạo hồ sơ") -
                // nếu sai định dạng thì báo đỏ ngay tại ô nhập, không thêm vào danh sách.
                if (!IsValidUrl(trimmed))
                {
                    IsStartUrlInvalid = true;
                    return;
                }

                StartUrls.Add(trimmed);
                StartUrl = string.Empty;
                IsStartUrlInvalid = false;
            });
            RemoveUrlCommand = new RelayCommand<object>(param =>
            {
                if (param is string url)
                    StartUrls.Remove(url);
            });
            CheckProxyCommand = new RelayCommand(async () => await CheckProxyAsync(), () => !IsCheckingProxy);
            ToggleAdvancedCommand = new RelayCommand(() => IsAdvancedExpanded = !IsAdvancedExpanded);
            TogglePasswordVisibilityCommand = new RelayCommand(() => IsPasswordVisible = !IsPasswordVisible);
            PasteProxyCommand = new RelayCommand(() =>
            {
                try
                {
                    if (System.Windows.Clipboard.ContainsText())
                        ProxyAddress = System.Windows.Clipboard.GetText().Trim();
                }
                catch { /* clipboard có thể không khả dụng */ }
            });

            SourceProfiles = new ObservableCollection<model.ProfileStorageItem>(sourceProfiles ?? Enumerable.Empty<model.ProfileStorageItem>());
            CopyFromSourceCommand = new RelayCommand(() =>
            {
                if (SelectedSourceProfile != null) ApplyProfileSettings(SelectedSourceProfile);
            }, () => SelectedSourceProfile != null);

            CreateCommand = new RelayCommand(() => { });
            CancelCommand = new RelayCommand(() => { });

            SelectOsCommand = new RelayCommand<object>(param => { if (param is string os) SelectedOs = os; });
            SelectBrowserCommand = new RelayCommand<object>(param => { if (param is string b) SelectedBrowser = b; });
            SelectResolutionCommand = new RelayCommand<object>(param => { if (param is string r) SelectedResolution = r; });
            SelectLanguageCommand = new RelayCommand<object>(param => { if (param is string l) SelectedLanguage = l; });
            SelectDialogTabCommand = new RelayCommand<object>(param => { if (param is string t) SelectedDialogTab = t; });
        }

        // ── Collections ──
        public ObservableCollection<string> Groups { get; }
        public ObservableCollection<string> ProxySources { get; }
        public ObservableCollection<string> ProxyProtocols { get; }
        public ObservableCollection<string> BrowserEngines { get; }
        public ObservableCollection<string> OsOptions { get; }
        public ObservableCollection<string> BrowserOptions { get; }
        public ObservableCollection<string> BrowserVersions { get; }
        public ObservableCollection<string> ResolutionOptions { get; }
        public ObservableCollection<string> LanguageOptions { get; }
        public ObservableCollection<string> DialogTabs { get; }
        public ObservableCollection<string> StartUrls { get; }

        // ── Sao chép thông số từ hồ sơ đã có (chỉ dùng ở chế độ tạo mới) ──
        /// <summary>Các hồ sơ đã có, để chọn trong ô "Sao chép từ".</summary>
        public ObservableCollection<model.ProfileStorageItem> SourceProfiles { get; }

        private model.ProfileStorageItem? _selectedSourceProfile;

        /// <summary>Hồ sơ đang chọn trong ô "Sao chép từ"; bấm "Sao chép" để đổ thông số của hồ sơ này vào form.</summary>
        public model.ProfileStorageItem? SelectedSourceProfile
        {
            get => _selectedSourceProfile;
            set
            {
                if (SetProperty(ref _selectedSourceProfile, value))
                    CopyFromSourceCommand.NotifyCanExecuteChanged();
            }
        }

        public RelayCommand CopyFromSourceCommand { get; }

        // ── Form fields ──
        public string ProfileName
        {
            get => _profileName;
            set => SetProperty(ref _profileName, value);
        }

        public string SelectedGroup
        {
            get => _selectedGroup;
            set => SetProperty(ref _selectedGroup, value);
        }

        public string StartUrl
        {
            get => _startUrl;
            set
            {
                if (SetProperty(ref _startUrl, value))
                    IsStartUrlInvalid = false;
            }
        }

        public string ProxySource
        {
            get => _proxySource;
            set
            {
                if (SetProperty(ref _proxySource, value))
                    ClearProxyCheckResult();
            }
        }

        public string ProxyProtocol
        {
            get => _proxyProtocol;
            set
            {
                if (SetProperty(ref _proxyProtocol, value))
                    ClearProxyCheckResult();
            }
        }

        public string ProxyAddress
        {
            get => _proxyAddress;
            set
            {
                if (SetProperty(ref _proxyAddress, value))
                {
                    ClearProxyCheckResult();

                    // Người dùng gõ địa chỉ proxy nhưng Nguồn đang để "Không dùng proxy" (vd. quên đổi,
                    // hoặc mới mở hộp thoại) -> tự chuyển Nguồn sang "Tùy chỉnh" để địa chỉ vừa nhập thực
                    // sự được áp dụng, tránh trường hợp lưu hồ sơ với địa chỉ proxy nhưng Chrome vẫn mở
                    // trực tiếp vì Nguồn không khớp.
                    if (!string.IsNullOrWhiteSpace(value) &&
                        string.Equals(_proxySource, NoProxySource, StringComparison.Ordinal))
                    {
                        ProxySource = CustomProxySource;
                    }

                    SyncSplitFieldsFromAddress(value);
                }
            }
        }

        /// <summary>Phần host tách ra từ "Kết nối" (ô "HOST" trên giao diện) - sửa ở đây sẽ tự gộp lại vào ProxyAddress.</summary>
        public string ProxyHost
        {
            get => _proxyHost;
            set
            {
                if (SetProperty(ref _proxyHost, value))
                    RecombineProxyAddress();
            }
        }

        /// <summary>Phần port tách ra từ "Kết nối" (ô "PORT" trên giao diện).</summary>
        public string ProxyPort
        {
            get => _proxyPort;
            set
            {
                if (SetProperty(ref _proxyPort, value))
                    RecombineProxyAddress();
            }
        }

        /// <summary>Tên đăng nhập proxy (nếu có) - ô "USERNAME" trên giao diện.</summary>
        public string ProxyUsername
        {
            get => _proxyUsername;
            set
            {
                if (SetProperty(ref _proxyUsername, value))
                    RecombineProxyAddress();
            }
        }

        /// <summary>Mật khẩu proxy (nếu có) - ô "PASSWORD" trên giao diện.</summary>
        public string ProxyPassword
        {
            get => _proxyPassword;
            set
            {
                if (SetProperty(ref _proxyPassword, value))
                    RecombineProxyAddress();
            }
        }

        /// <summary>true ngay sau khi ô "Kết nối" được dán/gõ và đã tách thành công vào Host/Port/Username/Password bên dưới.</summary>
        public bool ShowProxySplitStatus
        {
            get => _showProxySplitStatus;
            private set => SetProperty(ref _showProxySplitStatus, value);
        }

        /// <summary>true khi đang hiển thị mật khẩu proxy dạng chữ thường thay vì các dấu chấm ẩn.</summary>
        public bool IsPasswordVisible
        {
            get => _isPasswordVisible;
            set => SetProperty(ref _isPasswordVisible, value);
        }

        public string BrowserEngine
        {
            get => _browserEngine;
            set => SetProperty(ref _browserEngine, value);
        }

        public string SelectedOs
        {
            get => _selectedOs;
            set => SetProperty(ref _selectedOs, value);
        }

        public string SelectedBrowser
        {
            get => _selectedBrowser;
            set => SetProperty(ref _selectedBrowser, value);
        }

        public string BrowserVersion
        {
            get => _browserVersion;
            set => SetProperty(ref _browserVersion, value);
        }

        public string SelectedResolution
        {
            get => _selectedResolution;
            set => SetProperty(ref _selectedResolution, value);
        }

        public string SelectedLanguage
        {
            get => _selectedLanguage;
            set => SetProperty(ref _selectedLanguage, value);
        }

        public string SelectedDialogTab
        {
            get => _selectedDialogTab;
            set => SetProperty(ref _selectedDialogTab, value);
        }

        public bool IsAdvancedExpanded
        {
            get => _isAdvancedExpanded;
            set => SetProperty(ref _isAdvancedExpanded, value);
        }

        // ── Validation (cập nhật bởi Validate(), dùng để tô viền đỏ & hiển thị thông báo lỗi) ──
        public bool IsProfileNameInvalid
        {
            get => _isProfileNameInvalid;
            private set => SetProperty(ref _isProfileNameInvalid, value);
        }

        public bool IsGroupInvalid
        {
            get => _isGroupInvalid;
            private set => SetProperty(ref _isGroupInvalid, value);
        }

        public bool IsProxyAddressInvalid
        {
            get => _isProxyAddressInvalid;
            private set => SetProperty(ref _isProxyAddressInvalid, value);
        }

        public bool IsStartUrlInvalid
        {
            get => _isStartUrlInvalid;
            private set => SetProperty(ref _isStartUrlInvalid, value);
        }

        /// <summary>Danh sách lỗi (mỗi lỗi một dòng) sau lần gọi Validate() gần nhất; rỗng nếu hợp lệ.</summary>
        public string ValidationMessage
        {
            get => _validationMessage;
            private set
            {
                if (SetProperty(ref _validationMessage, value))
                    OnPropertyChanged(nameof(HasValidationMessage));
            }
        }

        public bool HasValidationMessage => !string.IsNullOrEmpty(ValidationMessage);

        // ── Chế độ chỉnh sửa (mở từ nút "Sửa" ở bảng danh sách, xem LoadFromProfile) ──
        /// <summary>Id của profile đang sửa, null nếu đây là hộp thoại tạo mới.</summary>
        public int? EditingProfileId { get; private set; }

        public bool IsEditMode
        {
            get => _isEditMode;
            private set
            {
                if (SetProperty(ref _isEditMode, value))
                {
                    OnPropertyChanged(nameof(DialogTitle));
                    OnPropertyChanged(nameof(DialogSubtitle));
                    OnPropertyChanged(nameof(PrimaryButtonText));
                }
            }
        }

        public string DialogTitle => IsEditMode ? "Chỉnh sửa hồ sơ" : "Hồ sơ mới";

        public string DialogSubtitle => IsEditMode
            ? "Cập nhật thông tin cho hồ sơ đã lưu."
            : "Tạo tay từng hồ sơ, tạo hàng loạt một lượt, hoặc nạp danh sách từ tệp.";

        public string PrimaryButtonText => IsEditMode ? "Cập nhật" : "Tạo hồ sơ";

        /// <summary>Nạp dữ liệu một profile đã lưu vào form để sửa, chuyển dialog sang chế độ chỉnh sửa.</summary>
        public void LoadFromProfile(model.ProfileStorageItem item)
        {
            EditingProfileId = item.Id;
            ProfileName = item.Name;
            ApplyProfileSettings(item);
            IsEditMode = true;
        }

        /// <summary>Đổ các thông số (nhóm, proxy, trình duyệt, độ phân giải, ngôn ngữ, URL mở) của một hồ sơ vào form.
        /// Không đụng tới tên hồ sơ. Dùng chung cho chế độ sửa và chức năng "Sao chép từ" khi tạo mới.</summary>
        private void ApplyProfileSettings(model.ProfileStorageItem item)
        {
            if (!string.IsNullOrWhiteSpace(item.Group)) SelectedGroup = item.Group;

            ProxySource = string.IsNullOrWhiteSpace(item.ProxySource) ? NoProxySource : item.ProxySource;
            if (!string.IsNullOrWhiteSpace(item.ProxyProtocol)) ProxyProtocol = item.ProxyProtocol;
            ProxyAddress = item.ProxyAddress ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(item.BrowserEngine)) BrowserEngine = item.BrowserEngine;
            if (!string.IsNullOrWhiteSpace(item.Os)) SelectedOs = item.Os;
            if (!string.IsNullOrWhiteSpace(item.Browser)) SelectedBrowser = item.Browser;
            if (!string.IsNullOrWhiteSpace(item.BrowserVersion)) BrowserVersion = item.BrowserVersion;
            if (!string.IsNullOrWhiteSpace(item.Resolution)) SelectedResolution = item.Resolution;
            if (!string.IsNullOrWhiteSpace(item.Language)) SelectedLanguage = item.Language;

            StartUrls.Clear();
            foreach (var url in item.StartUrls)
                StartUrls.Add(url);
        }

        // ── Kiểm tra kết nối proxy ──
        /// <summary>true trong lúc đang gọi kiểm tra kết nối (đang chờ phản hồi).</summary>
        public bool IsCheckingProxy
        {
            get => _isCheckingProxy;
            private set => SetProperty(ref _isCheckingProxy, value);
        }

        /// <summary>Trạng thái/kết quả lần kiểm tra kết nối gần nhất (rỗng nếu chưa kiểm tra hoặc đã bị hủy do sửa proxy).</summary>
        public string ProxyCheckResult
        {
            get => _proxyCheckResult;
            private set
            {
                if (SetProperty(ref _proxyCheckResult, value))
                    OnPropertyChanged(nameof(HasProxyCheckResult));
            }
        }

        public bool HasProxyCheckResult => !string.IsNullOrEmpty(ProxyCheckResult);

        /// <summary>true nếu lần kiểm tra gần nhất thành công (dùng để tô màu kết quả xanh/đỏ).</summary>
        public bool ProxyCheckSucceeded
        {
            get => _proxyCheckSucceeded;
            private set => SetProperty(ref _proxyCheckSucceeded, value);
        }

        private void ClearProxyCheckResult()
        {
            ProxyCheckSucceeded = false;
            ProxyCheckResult = string.Empty;
        }

        /// <summary>
        /// Tách chuỗi "Kết nối" (host:port hoặc host:port:user:pass) vừa dán/gõ vào các ô riêng
        /// Host/Port/Username/Password bên dưới, để người dùng "soát lại" từng phần trước khi lưu -
        /// đúng như hành vi của OmniLogin. Dùng cờ _isSyncingProxyFields để tránh đệ quy vô hạn với
        /// RecombineProxyAddress() (chiều ngược lại: từ các ô riêng gộp về ProxyAddress).
        /// </summary>
        private void SyncSplitFieldsFromAddress(string? value)
        {
            if (_isSyncingProxyFields) return;
            _isSyncingProxyFields = true;
            try
            {
                var trimmed = (value ?? string.Empty).Trim();
                var parts = trimmed.Split(':');

                if (trimmed.Length > 0 && (parts.Length == 2 || parts.Length == 4))
                {
                    ProxyHost = parts[0];
                    ProxyPort = parts[1];
                    ProxyUsername = parts.Length == 4 ? parts[2] : string.Empty;
                    ProxyPassword = parts.Length == 4 ? parts[3] : string.Empty;
                    ShowProxySplitStatus = true;
                }
                else
                {
                    ShowProxySplitStatus = false;
                    if (trimmed.Length == 0)
                    {
                        ProxyHost = string.Empty;
                        ProxyPort = string.Empty;
                        ProxyUsername = string.Empty;
                        ProxyPassword = string.Empty;
                    }
                }
            }
            finally
            {
                _isSyncingProxyFields = false;
            }
        }

        /// <summary>
        /// Gộp Host/Port/Username/Password (khi người dùng tự sửa từng ô riêng) trở lại thành chuỗi
        /// ProxyAddress duy nhất mà Validate()/ChromeLauncherService/ProxyTestService đang dùng, để
        /// không phải sửa lại các chỗ đó - dù người dùng nhập qua ô "Kết nối" gộp hay qua từng ô riêng,
        /// ProxyAddress luôn là nguồn dữ liệu chính xác và thống nhất.
        /// </summary>
        private void RecombineProxyAddress()
        {
            if (_isSyncingProxyFields) return;
            _isSyncingProxyFields = true;
            try
            {
                var host = ProxyHost?.Trim() ?? string.Empty;
                var port = ProxyPort?.Trim() ?? string.Empty;
                var user = ProxyUsername?.Trim() ?? string.Empty;
                var pass = ProxyPassword?.Trim() ?? string.Empty;

                string combined;
                if (string.IsNullOrEmpty(host) && string.IsNullOrEmpty(port))
                    combined = string.Empty;
                else if (!string.IsNullOrEmpty(user) || !string.IsNullOrEmpty(pass))
                    combined = $"{host}:{port}:{user}:{pass}";
                else
                    combined = $"{host}:{port}";

                ProxyAddress = combined;
            }
            finally
            {
                _isSyncingProxyFields = false;
            }
        }

        /// <summary>
        /// Gọi khi bấm "Kiểm tra kết nối": test proxy (hoặc kết nối trực tiếp nếu không dùng proxy)
        /// và báo rõ trạng thái OK/lỗi vào ProxyCheckResult để hiển thị ngay trên UI.
        /// </summary>
        private async System.Threading.Tasks.Task CheckProxyAsync()
        {
            IsCheckingProxy = true;
            ProxyCheckSucceeded = false;
            ProxyCheckResult = "Đang kiểm tra kết nối...";

            try
            {
                var result = await action.ProxyTestService.TestAsync(
                    ProxySource, ProxyProtocol, ProxyHost, ProxyPort, ProxyUsername, ProxyPassword);
                ProxyCheckSucceeded = result.Success;
                ProxyCheckResult = result.Success
                    ? $"✓ Proxy OK - kết nối thành công (IP: {result.PublicIp})"
                    : $"✗ Proxy lỗi - {result.ErrorMessage ?? "kiểm tra kết nối thất bại."}";
            }
            catch (Exception ex)
            {
                ProxyCheckSucceeded = false;
                ProxyCheckResult = $"✗ Lỗi không xác định: {ex.Message}";
            }
            finally
            {
                IsCheckingProxy = false;
            }
        }

        // ── Commands ──
        public RelayCommand AddUrlCommand { get; }
        public RelayCommand<object> RemoveUrlCommand { get; }
        public RelayCommand CheckProxyCommand { get; }
        public RelayCommand ToggleAdvancedCommand { get; }
        public RelayCommand PasteProxyCommand { get; }
        public RelayCommand TogglePasswordVisibilityCommand { get; }
        public RelayCommand CreateCommand { get; set; }
        public RelayCommand CancelCommand { get; set; }
        public RelayCommand<object> SelectOsCommand { get; }
        public RelayCommand<object> SelectBrowserCommand { get; }
        public RelayCommand<object> SelectResolutionCommand { get; }
        public RelayCommand<object> SelectLanguageCommand { get; }
        public RelayCommand<object> SelectDialogTabCommand { get; }

        /// <summary>
        /// Form có hợp lệ để tạo/cập nhật hồ sơ không. Chỉ tính toán, không đụng tới các cờ *Invalid
        /// hay ValidationMessage; nút "Tạo hồ sơ" bind vào đây để tự bật/tắt theo dữ liệu đang nhập.
        /// </summary>
        public bool IsFormValid => Evaluate().Errors.Count == 0;

        protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.PropertyName != nameof(IsFormValid))
                OnPropertyChanged(nameof(IsFormValid));
        }

        /// <summary>
        /// Kiểm tra toàn bộ dữ liệu form khi người dùng bấm "Tạo hồ sơ".
        /// Cập nhật các cờ *Invalid (để tô viền đỏ) và ValidationMessage (để hiển thị danh sách lỗi).
        /// Trả về true nếu dữ liệu hợp lệ và có thể tạo hồ sơ.
        /// </summary>
        public bool Validate()
        {
            var r = Evaluate();
            IsProfileNameInvalid = r.NameInvalid;
            IsGroupInvalid = r.GroupInvalid;
            IsProxyAddressInvalid = r.ProxyInvalid;
            IsStartUrlInvalid = r.UrlInvalid;
            ValidationMessage = string.Join("\n", r.Errors);
            return r.Errors.Count == 0;
        }

        private (List<string> Errors, bool NameInvalid, bool GroupInvalid, bool ProxyInvalid, bool UrlInvalid) Evaluate()
        {
            var errors = new List<string>();

            var trimmedName = ProfileName?.Trim() ?? string.Empty;
            bool nameInvalid = string.IsNullOrWhiteSpace(trimmedName);
            if (nameInvalid)
            {
                errors.Add("Vui lòng nhập tên hồ sơ.");
            }
            else if (trimmedName.Length > 100)
            {
                nameInvalid = true;
                errors.Add("Tên hồ sơ không được vượt quá 100 ký tự.");
            }

            bool groupInvalid = string.IsNullOrWhiteSpace(SelectedGroup);
            if (groupInvalid)
                errors.Add("Vui lòng chọn nhóm.");

            bool usesProxy = !string.Equals(ProxySource, NoProxySource, StringComparison.Ordinal);
            bool proxyInvalid = false;
            if (usesProxy)
            {
                var host = ProxyHost?.Trim() ?? string.Empty;
                var portText = ProxyPort?.Trim() ?? string.Empty;
                var username = ProxyUsername?.Trim() ?? string.Empty;
                var password = ProxyPassword?.Trim() ?? string.Empty;

                if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(portText))
                {
                    proxyInvalid = true;
                    errors.Add("Vui lòng nhập đầy đủ Host và Port của proxy.");
                }
                else if (!int.TryParse(portText, out var portNum) || portNum < 1 || portNum > 65535)
                {
                    proxyInvalid = true;
                    errors.Add("Port của proxy không hợp lệ (phải là số từ 1 đến 65535).");
                }

                // Username/Password không bắt buộc, nhưng nếu đã nhập một trong hai thì phải nhập đủ cả hai -
                // nhập nửa vời (vd. chỉ có Username) sẽ khiến proxy từ chối xác thực một cách khó hiểu.
                if (!string.IsNullOrEmpty(username) != !string.IsNullOrEmpty(password))
                {
                    proxyInvalid = true;
                    errors.Add("Vui lòng nhập đầy đủ cả Username và Password của proxy, hoặc để trống cả hai.");
                }
            }

            // URL mở khi bật profile: không bắt buộc. Chỉ kiểm tra các URL đã thực sự được thêm vào danh
            // sách (qua nút "+ Thêm URL"); AddUrlCommand đã tự kiểm tra định dạng lúc thêm.
            bool urlInvalid = StartUrls.Any(u => !IsValidUrl(u));
            if (urlInvalid)
                errors.Add("Có URL không hợp lệ trong danh sách URL mở khi bật profile.");

            return (errors, nameInvalid, groupInvalid, proxyInvalid, urlInvalid);
        }

        private static bool IsValidUrl(string url)
        {
            return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
                   && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }
    }
}
