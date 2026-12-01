using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManageLogin.tools.common;
using ManageLogin.tools.manage.model;

namespace ManageLogin.tools.manage.viewModel
{
    /// <summary>ViewModel cho màn hình quản lý profile sau khi đăng nhập (view/ManageView.xaml).</summary>
    public class ManageViewModel : ObservableObject
    {
        private const int TwoFactorPeriodSeconds = 30;

        private string _searchKeyword = string.Empty;
        private string _sortField = "ID";
        private string _pageSize = "10 / trang";
        private int _currentPage = 1;
        private bool _isAllSelected;
        private ManageTabItem? _activeTab;

        private string _groupSearchKeyword = string.Empty;
        private string _groupSortField = "ID";
        private bool _isGroupSortDescending;
        private string _groupPageSize = "10 / trang";
        private int _groupCurrentPage = 1;
        private bool _isAllGroupsSelected;

        // ── Lọc bảng Profile theo nhóm ──
        private GroupItem _selectedGroupFilter;

        private readonly DispatcherTimer _twoFactorTimer;
        private string _currentCode = string.Empty;
        private int _secondsRemaining = TwoFactorPeriodSeconds;
        private long _lastTwoFactorStep = -1;
        private string _secretKeyInput = GenerateSecretKey();
        private bool _isSecretKeyValid = true;

        private string _extensionSearchKeyword = string.Empty;
        private string _mailAccountsText = "hoang.tm94@hotmail.com|Vn8812kd|M.C523_BAY...|9e5f94bc-...";
        private int _mailboxCount;
        private string _activitySearchKeyword = string.Empty;

        // ── Cấu hình DNS chung của "Xoay Proxy" (xem RotatingProxySettingsService/ChromeLauncherService) ──
        private const string DnsViaProxyLabel = "Qua Proxy (khuyến nghị)";
        private const string DnsCustomLabel = "Tùy chỉnh...";

        /// <summary>Nhãn hiển thị -> host DNS-over-HTTPS thật sự dùng khi lưu xuống RotatingProxySettingsData.</summary>
        private static readonly System.Collections.Generic.Dictionary<string, string> DnsPresetHosts = new()
        {
            ["Google DNS (8.8.8.8)"] = "dns.google",
            ["Cloudflare (1.1.1.1)"] = "cloudflare-dns.com",
            ["Quad9 (9.9.9.9)"] = "dns.quad9.net",
        };

        private readonly model.RotatingProxySettingsData _rotatingProxySettings;
        private bool _suppressDnsSave;
        private string _selectedDnsProvider = DnsViaProxyLabel;
        private string _customDnsHost = string.Empty;

        // ── Find Product: cửa sổ riêng (Etsy | Amazon | AI), mở từ mục menu "Find Product" ──
        private const string FindProductKey = "find-product";
        private ManageLogin.tools.findProduct.view.FindProductView? _findProductWindow;

        /// <summary>Mở cửa sổ Find Product; đang mở rồi thì đưa lên phía trước thay vì mở thêm cửa sổ.</summary>
        private void OpenFindProduct()
        {
            if (_findProductWindow != null)
            {
                if (_findProductWindow.WindowState == WindowState.Minimized) _findProductWindow.WindowState = WindowState.Maximized;
                _findProductWindow.Activate();
                return;
            }

            _findProductWindow = new ManageLogin.tools.findProduct.view.FindProductView();
            _findProductWindow.Closed += (_, _) => _findProductWindow = null;
            _findProductWindow.Show();
        }

        // ── TikTok Keyword: cửa sổ riêng, đọc hashtag thịnh hành ở Hoa Kỳ qua proxy đã cấu hình ──
        // ── POD Keyword: cửa sổ riêng, nhờ AI gợi ý từ khóa liên quan cho áo thun POD ──
        private const string PodKeywordKey = "pod-keyword";
        private ManageLogin.tools.pod.view.PodKeywordView? _podKeywordWindow;

        /// <summary>Mở cửa sổ POD Keyword; đang mở rồi thì đưa lên phía trước.</summary>
        private void OpenPodKeyword()
        {
            if (_podKeywordWindow != null)
            {
                if (_podKeywordWindow.WindowState == WindowState.Minimized) _podKeywordWindow.WindowState = WindowState.Maximized;
                _podKeywordWindow.Activate();
                return;
            }

            _podKeywordWindow = new ManageLogin.tools.pod.view.PodKeywordView();
            _podKeywordWindow.Closed += (_, _) => _podKeywordWindow = null;
            _podKeywordWindow.Show();
        }

        // ── Giá vàng: cửa sổ riêng, giá vàng thế giới và trong nước kèm chart theo ngày/tuần/tháng/năm ──
        private const string GoldPriceKey = "gold-price";
        private ManageLogin.tools.goldPrice.view.GoldPriceView? _goldPriceWindow;

        /// <summary>Mở cửa sổ Giá vàng; đang mở rồi thì đưa lên phía trước.</summary>
        private void OpenGoldPrice()
        {
            if (_goldPriceWindow != null)
            {
                if (_goldPriceWindow.WindowState == WindowState.Minimized) _goldPriceWindow.WindowState = WindowState.Maximized;
                _goldPriceWindow.Activate();
                return;
            }

            _goldPriceWindow = new ManageLogin.tools.goldPrice.view.GoldPriceView();
            _goldPriceWindow.Closed += (_, _) => _goldPriceWindow = null;
            _goldPriceWindow.Show();
        }

        private const string TikTokKeywordKey = "tiktok-keyword";
        private ManageLogin.tools.tikTok.view.TikTokView? _tikTokWindow;

        /// <summary>Mở cửa sổ TikTok Keyword; đang mở rồi thì đưa lên phía trước.</summary>
        private void OpenTikTokKeyword()
        {
            if (_tikTokWindow != null)
            {
                if (_tikTokWindow.WindowState == WindowState.Minimized) _tikTokWindow.WindowState = WindowState.Maximized;
                _tikTokWindow.Activate();
                return;
            }

            _tikTokWindow = new ManageLogin.tools.tikTok.view.TikTokView();
            _tikTokWindow.Closed += (_, _) => _tikTokWindow = null;
            _tikTokWindow.Show();
        }

        public ManageViewModel()
        {
            NavItems = new ObservableCollection<NavItem>
            {
                new() { Icon = "", Label = "Quản lý Profile", IsSelected = true, ContentKey = "profile" },
                new() { Icon = "", Label = "Quản lý nhóm", ContentKey = "groups" },
                new() { Icon = "", Label = "2FA", ContentKey = "2fa" },
                new() { Icon = "", Label = "Find Product", ContentKey = FindProductKey },
                new() { Icon = "", Label = "TikTok Keyword (US)", ContentKey = TikTokKeywordKey },
                new() { Icon = "", Label = "POD Keyword (AI)", ContentKey = PodKeywordKey },
                new() { Icon = "", Label = "Giá vàng", ContentKey = GoldPriceKey },
            };

            // User (Member) chỉ thấy các tool được cấp; admin thấy đủ (xem AccessControl).
            for (int i = NavItems.Count - 1; i >= 0; i--)
            {
                if (!AccessControl.CanAccess(NavItems[i].ContentKey)) NavItems.RemoveAt(i);
            }

            Profiles = new ObservableCollection<ProfileItem>();
            ProfilesView = CollectionViewSource.GetDefaultView(Profiles);
            ProfilesView.Filter = MatchesProfileFilter;
            _selectedGroupFilter = AllGroupsFilter;
            var stored = action.ProfileStorageService.Load();
            foreach (var item in stored.Profiles)
            {
                var proxyDisplay = string.IsNullOrWhiteSpace(item.ProxyAddress)
                    ? item.ProxySource
                    : $"{item.ProxyProtocol}://{item.ProxyAddress}";

                var profileItem = new ProfileItem
                {
                    Id = item.Id,
                    Name = item.Name,
                    GroupName = item.Group,
                    Proxy = proxyDisplay,
                    Version = item.BrowserVersion,
                    Status = ProfileStatus.Offline,
                    LastAccessed = item.CreatedAt,
                };
                Profiles.Add(profileItem);
            }
            foreach (var profile in Profiles)
                profile.PropertyChanged += Profile_PropertyChanged;

            Groups = new ObservableCollection<GroupItem>();
            foreach (var storedGroup in action.GroupStorageService.LoadAll())
            {
                var groupItem = new GroupItem
                {
                    Id = storedGroup.Id,
                    Name = storedGroup.Name,
                    CreatedAt = storedGroup.CreatedAt,
                    CreatedAtDisplay = FormatRelativeTime(storedGroup.CreatedAt),
                };
                Groups.Add(groupItem);
            }
            foreach (var group in Groups)
                group.PropertyChanged += Group_PropertyChanged;
            RecomputeGroupProfileCounts();

            // ComboBox lọc nhóm luôn khớp với danh sách nhóm hiện có.
            Groups.CollectionChanged += (_, _) => RebuildGroupFilterOptions();
            RebuildGroupFilterOptions();

            Extensions = new ObservableCollection<ExtensionItem>
            {
                new()
                {
                    Name = "Human Typing By Omnilogin",
                    Description = "Emulates clipboard paste as human typing for fast and easy data input into fields in the browser.",
                },
                new()
                {
                    Name = "Bypass Telegram - Omnilogin",
                    Description = "Chỉ kích hoạt extension này khi bạn cần chơi game trên Telegram trực tiếp từ trình duyệt máy tính và tắt...",
                },
                new()
                {
                    Name = "Bypass Telegram - Omnilogin",
                    Description = "Chỉ kích hoạt extension này khi bạn cần chơi game trên Telegram trực tiếp từ trình duyệt máy tính và tắt...",
                },
                new()
                {
                    Name = "Bypass Telegram - Omnilogin",
                    Description = "Chỉ kích hoạt extension này khi bạn cần chơi game trên Telegram trực tiếp từ trình duyệt máy tính và tắt...",
                },
            };

            ActivityLogs = new ObservableCollection<ActivityLogItem>
            {
                new()
                {
                    Ip = "116.111.99.147",
                    Action = ActivityAction.Created,
                    Event = "Created profile #1 \"elianahope54875456\"",
                    Timestamp = "2 ngày trước",
                },
                new()
                {
                    Ip = "116.111.99.147",
                    Action = ActivityAction.Updated,
                    Event = "Login",
                    Timestamp = "2 ngày trước",
                },
            };

            RotatingProxyService = new ServiceToggleViewModel();
            Ipv6ProxyService = new ServiceToggleViewModel();
            DcomProxyService = new ServiceToggleViewModel();

            DnsProviderOptions = new ObservableCollection<string>
            {
                DnsViaProxyLabel,
                "Google DNS (8.8.8.8)",
                "Cloudflare (1.1.1.1)",
                "Quad9 (9.9.9.9)",
                DnsCustomLabel,
            };

            _rotatingProxySettings = action.RotatingProxySettingsService.Load();
            _suppressDnsSave = true;
            // Luôn bật dịch vụ Xoay Proxy mỗi khi mở tool, bất kể lần trước người dùng đã tắt hay chưa.
            _rotatingProxySettings.Enabled = true;
            RotatingProxyService.IsOn = true;
            action.RotatingProxySettingsService.Save(_rotatingProxySettings);
            if (string.Equals(_rotatingProxySettings.DnsMode, "Custom", StringComparison.Ordinal))
            {
                var presetLabel = DnsPresetHosts.FirstOrDefault(kv =>
                    string.Equals(kv.Value, _rotatingProxySettings.CustomDnsHost, StringComparison.OrdinalIgnoreCase)).Key;
                if (presetLabel != null)
                {
                    _selectedDnsProvider = presetLabel;
                }
                else
                {
                    _selectedDnsProvider = DnsCustomLabel;
                    _customDnsHost = _rotatingProxySettings.CustomDnsHost;
                }
            }
            _suppressDnsSave = false;

            // Đồng bộ nút "Bật lên"/"Trạng thái dịch vụ" xuống file cấu hình, để ChromeLauncherService (static,
            // không có tham chiếu tới ViewModel đang chạy) biết dịch vụ Xoay Proxy có đang bật hay không.
            RotatingProxyService.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(ServiceToggleViewModel.IsOn)) return;
                _rotatingProxySettings.Enabled = RotatingProxyService.IsOn;
                action.RotatingProxySettingsService.Save(_rotatingProxySettings);
            };

            AddExtensionCommand = new RelayCommand(() => MessageBox.Show("TODO: thêm extension mới.", "Thêm Extension"));
            RefreshExtensionsCommand = new RelayCommand(() => { });

            ReadMailCommand = new RelayCommand(() => { }, () => !string.IsNullOrWhiteSpace(MailAccountsText));
            ClearMailAccountsCommand = new RelayCommand(() => MailAccountsText = string.Empty, () => !string.IsNullOrWhiteSpace(MailAccountsText));

            AddMemberCommand = new RelayCommand(() => MessageBox.Show("TODO: thêm thành viên mới.", "Thêm thành viên"));
            LimitLoginIpCommand = new RelayCommand(() => MessageBox.Show("TODO: cấu hình giới hạn IP đăng nhập.", "Giới hạn IP đăng nhập"));

            OpenTabs.CollectionChanged += (_, _) => OnPropertyChanged(nameof(CanCloseTabs));

            var initialNav = NavItems.First(n => n.IsSelected);
            var initialTab = new ManageTabItem(initialNav);
            OpenTabs.Add(initialTab);
            ActiveTab = initialTab;

            SelectNavCommand = new RelayCommand<object>(param =>
            {
                if (param is not NavItem selected) return;
                // Chặn mở tool không được cấp kể cả khi gọi trực tiếp (không qua menu).
                if (!AccessControl.CanAccess(selected.ContentKey)) return;

                // Find Product mở cửa sổ riêng, không mở tab.
                if (selected.ContentKey == FindProductKey)
                {
                    OpenFindProduct();
                    return;
                }

                // TikTok Keyword cũng mở cửa sổ riêng (cần WebView2 toàn màn hình), không mở tab.
                if (selected.ContentKey == TikTokKeywordKey)
                {
                    OpenTikTokKeyword();
                    return;
                }

                // POD Keyword cũng mở cửa sổ riêng, không mở tab.
                if (selected.ContentKey == PodKeywordKey)
                {
                    OpenPodKeyword();
                    return;
                }

                // Giá vàng cũng mở cửa sổ riêng, không mở tab.
                if (selected.ContentKey == GoldPriceKey)
                {
                    OpenGoldPrice();
                    return;
                }

                var tab = OpenTabs.FirstOrDefault(t => ReferenceEquals(t.NavItem, selected));
                if (tab == null)
                {
                    tab = new ManageTabItem(selected);
                    OpenTabs.Add(tab);
                }
                ActiveTab = tab;
            });

            SelectTabCommand = new RelayCommand<object>(param =>
            {
                if (param is ManageTabItem tab) ActiveTab = tab;
            });

            CloseTabCommand = new RelayCommand<object>(param =>
            {
                if (param is not ManageTabItem tab || OpenTabs.Count <= 1) return;

                int index = OpenTabs.IndexOf(tab);
                bool wasActive = ReferenceEquals(ActiveTab, tab);
                OpenTabs.Remove(tab);

                if (wasActive && OpenTabs.Count > 0)
                    ActiveTab = OpenTabs[Math.Min(index, OpenTabs.Count - 1)];
            }, _ => OpenTabs.Count > 1);

            CreateProfileCommand = new RelayCommand(() =>
            {
                var dialog = new ManageLogin.tools.manage.view.CreateProfileDialog(GetGroupDisplayList(),
                    action.ProfileStorageService.Load().Profiles);
                dialog.Owner = Application.Current.MainWindow;
                if (dialog.ShowDialog() != true) return;

                var vm = dialog.ViewModel;
                var storageItem = new model.ProfileStorageItem
                {
                    Name = vm.ProfileName,
                    Group = vm.SelectedGroup,
                    StartUrls = new(vm.StartUrls),
                    ProxySource = vm.ProxySource,
                    ProxyProtocol = vm.ProxyProtocol,
                    ProxyAddress = vm.ProxyAddress,
                    BrowserEngine = vm.BrowserEngine,
                    Os = vm.SelectedOs,
                    Browser = vm.SelectedBrowser,
                    BrowserVersion = vm.BrowserVersion,
                    Resolution = vm.SelectedResolution,
                    Language = vm.SelectedLanguage,
                    CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                };

                var saved = action.ProfileStorageService.AddProfile(storageItem);

                var proxyDisplay = string.IsNullOrWhiteSpace(saved.ProxyAddress)
                    ? saved.ProxySource
                    : $"{saved.ProxyProtocol}://{saved.ProxyAddress}";

                var profileItem = new ProfileItem
                {
                    Id = saved.Id,
                    Name = saved.Name,
                    GroupName = saved.Group,
                    Proxy = proxyDisplay,
                    Version = saved.BrowserVersion,
                    Status = ProfileStatus.Offline,
                    LastAccessed = "Vừa tạo",
                };
                profileItem.PropertyChanged += Profile_PropertyChanged;
                Profiles.Add(profileItem);
                OnPropertyChanged(nameof(TotalCount));
                OnPropertyChanged(nameof(TotalPages));
                RecomputeGroupProfileCounts();
            });
            DeleteCommand = new RelayCommand(async () => await DeleteSelectedProfilesAsync(), () => SelectedCount > 0);
            MoveGroupCommand = new RelayCommand(() => { }, () => SelectedCount > 0);
            ExportCommand = new RelayCommand(() => { });
            BatchUtilityCommand = new RelayCommand(() => { });
            AutomationCommand = new RelayCommand(() => { });
            OpenSelectedCommand = new RelayCommand(async () =>
            {
                var selected = Profiles.Where(p => p.IsSelected && !action.ChromeLauncherService.IsRunning(p.Id)).ToList();
                if (selected.Count == 0) return;

                foreach (var profile in selected)
                    await OpenSingleProfileAsync(profile);
            }, () => SelectedCount > 0);
            CloseSelectedCommand = new RelayCommand(() => { }, () => SelectedCount > 0);
            ArrangeWindowsCommand = new RelayCommand(() => { }, () => SelectedCount > 0);
            RefreshCommand = new RelayCommand(() => { });
            OpenSettingsCommand = new RelayCommand(() => { });
            LogoutCommand = new RelayCommand(Logout);
            PrevPageCommand = new RelayCommand(() => CurrentPage--, () => CurrentPage > 1);
            NextPageCommand = new RelayCommand(() => CurrentPage++, () => CurrentPage < TotalPages);

            OpenProfileCommand = new RelayCommand<object>(async param =>
            {
                if (param is not ProfileItem profile) return;

                // Đang mở -> nút đã chuyển thành "Đóng", bấm lần này để tắt Chrome của hồ sơ.
                if (action.ChromeLauncherService.IsRunning(profile.Id))
                {
                    action.ChromeLauncherService.Close(profile.Id);
                    // Không cần cập nhật Status/IsOpen ở đây: sự kiện Exited đăng ký lúc mở
                    // (bên dưới) sẽ tự đưa profile về Offline khi tiến trình Chrome thực sự thoát.
                    return;
                }

                await OpenSingleProfileAsync(profile);
            });
            ModifyProfileCommand = new RelayCommand<object>(param =>
            {
                if (param is not ProfileItem profile) return;

                var stored = action.ProfileStorageService.GetById(profile.Id);
                if (stored == null)
                {
                    MessageBox.Show($"Không tìm thấy dữ liệu của hồ sơ \"{profile.Name}\".", "Lỗi",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var dialog = new ManageLogin.tools.manage.view.CreateProfileDialog(stored, GetGroupDisplayList());
                dialog.Owner = Application.Current.MainWindow;
                if (dialog.ShowDialog() != true) return;

                var vm = dialog.ViewModel;
                var updated = new model.ProfileStorageItem
                {
                    Id = stored.Id,
                    Name = vm.ProfileName,
                    Group = vm.SelectedGroup,
                    StartUrls = new(vm.StartUrls),
                    ProxySource = vm.ProxySource,
                    ProxyProtocol = vm.ProxyProtocol,
                    ProxyAddress = vm.ProxyAddress,
                    BrowserEngine = vm.BrowserEngine,
                    Os = vm.SelectedOs,
                    Browser = vm.SelectedBrowser,
                    BrowserVersion = vm.BrowserVersion,
                    Resolution = vm.SelectedResolution,
                    Language = vm.SelectedLanguage,
                    CreatedAt = stored.CreatedAt,
                };
                action.ProfileStorageService.UpdateProfile(updated);

                // Cập nhật ngay dòng đang hiển thị trên bảng để khớp với dữ liệu vừa lưu, không cần tải lại toàn bộ danh sách.
                var proxyDisplay = string.IsNullOrWhiteSpace(updated.ProxyAddress)
                    ? updated.ProxySource
                    : $"{updated.ProxyProtocol}://{updated.ProxyAddress}";

                profile.Name = updated.Name;
                profile.GroupName = updated.Group;
                profile.Proxy = proxyDisplay;
                profile.Version = updated.BrowserVersion;
                RecomputeGroupProfileCounts();

                ToastService.Instance.Success($"Đã cập nhật hồ sơ \"{updated.Name}\".");
            });
            AddTagCommand = new RelayCommand<object>(param =>
            {
                if (param is ProfileItem profile) MessageBox.Show($"TODO: thêm tag cho \"{profile.Name}\".", "Thêm tag");
            });
            RowMenuCommand = new RelayCommand<object>(param =>
            {
                if (param is ProfileItem profile) MessageBox.Show($"TODO: menu thao tác cho \"{profile.Name}\".", "Tuỳ chọn");
            });

            // ── Quản lý nhóm ──
            CreateGroupCommand = new RelayCommand(() =>
            {
                var dialog = new ManageLogin.tools.manage.view.CreateGroupDialog();
                dialog.Owner = Application.Current.MainWindow;
                if (dialog.ShowDialog() != true) return;

                var saved = action.GroupStorageService.AddGroup(dialog.ViewModel.GroupName);
                var groupItem = new GroupItem
                {
                    Id = saved.Id,
                    Name = saved.Name,
                    CreatedAt = saved.CreatedAt,
                    CreatedAtDisplay = FormatRelativeTime(saved.CreatedAt),
                };
                groupItem.PropertyChanged += Group_PropertyChanged;
                Groups.Add(groupItem);
                RaiseGroupListChanged();
                ToastService.Instance.Success($"Đã tạo nhóm \"{saved.Name}\".");
            });
            DeleteGroupCommand = new RelayCommand(async () => await DeleteSelectedGroupsAsync(), () => GroupSelectedCount > 0);
            ModifyGroupCommand = new RelayCommand<object>(param =>
            {
                if (param is not GroupItem group) return;

                var dialog = new ManageLogin.tools.manage.view.CreateGroupDialog(group.Name);
                dialog.Owner = Application.Current.MainWindow;
                if (dialog.ShowDialog() != true) return;

                var newName = dialog.ViewModel.GroupName.Trim();
                action.GroupStorageService.RenameGroup(group.Id, newName);
                group.Name = newName;

                var newLabel = $"{group.Id}: {newName}";
                foreach (var profile in Profiles.Where(p => action.GroupStorageService.ExtractGroupId(p.GroupName) == group.Id))
                    profile.GroupName = newLabel;

                ToastService.Instance.Success($"Đã cập nhật nhóm \"{newName}\".");
            });
            GroupMembersCommand = new RelayCommand<object>(param =>
            {
                if (param is GroupItem group) MessageBox.Show($"TODO: quản lý thành viên nhóm \"{group.Name}\".", "Thành viên nhóm");
            });
            ReverseGroupSortCommand = new RelayCommand(() =>
            {
                _isGroupSortDescending = !_isGroupSortDescending;
                OnPropertyChanged(nameof(GroupsView));
            });
            RefreshGroupsCommand = new RelayCommand(() =>
            {
                int filterId = _selectedGroupFilter.Id; // Groups.Clear() làm ComboBox lọc bỏ chọn; khôi phục sau khi nạp lại.
                foreach (var group in Groups.ToList())
                    group.PropertyChanged -= Group_PropertyChanged;
                Groups.Clear();
                foreach (var storedGroup in action.GroupStorageService.LoadAll())
                {
                    var groupItem = new GroupItem
                    {
                        Id = storedGroup.Id,
                        Name = storedGroup.Name,
                        CreatedAt = storedGroup.CreatedAt,
                        CreatedAtDisplay = FormatRelativeTime(storedGroup.CreatedAt),
                    };
                    groupItem.PropertyChanged += Group_PropertyChanged;
                    Groups.Add(groupItem);
                }
                RecomputeGroupProfileCounts();
                RaiseGroupListChanged();
                SelectedGroupFilter = Groups.FirstOrDefault(g => g.Id == filterId) ?? AllGroupsFilter;
                DeleteGroupCommand.NotifyCanExecuteChanged();
            });
            GroupSettingsCommand = new RelayCommand(() => { });
            GroupPrevPageCommand = new RelayCommand(() => GroupCurrentPage--, () => GroupCurrentPage > 1);
            GroupNextPageCommand = new RelayCommand(() => GroupCurrentPage++, () => GroupCurrentPage < GroupTotalPages);

            CopyCodeCommand = new RelayCommand(() =>
            {
                if (!IsSecretKeyValid)
                {
                    ToastService.Instance.Error("Khóa bí mật không hợp lệ");
                    return;
                }
                try
                {
                    Clipboard.SetText(CurrentCode);
                    ToastService.Instance.Success("Đã sao chép mã OTP");
                }
                catch { ToastService.Instance.Error("Không thể sao chép mã OTP"); }
            });
            RefreshTwoFactorCode(force: true);
            _twoFactorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _twoFactorTimer.Tick += (_, _) => RefreshTwoFactorCode();
            _twoFactorTimer.Start();
        }

        public ObservableCollection<NavItem> NavItems { get; }
        public ObservableCollection<ProfileItem> Profiles { get; }

        /// <summary>View của Profiles đã áp bộ lọc nhóm - nguồn dữ liệu hiển thị của DataGrid Profile.</summary>
        public ICollectionView ProfilesView { get; }

        /// <summary>Mục "Tất cả" trong ComboBox lọc nhóm. Id = 0 không trùng nhóm thật (nhóm bắt đầu từ DefaultGroupId = 1).</summary>
        public GroupItem AllGroupsFilter { get; } = new() { Id = 0, Name = "Tất cả" };

        /// <summary>Các lựa chọn của ComboBox lọc nhóm: "Tất cả" + mọi nhóm trong Groups (dựng lại mỗi khi danh sách nhóm đổi).</summary>
        public ObservableCollection<GroupItem> GroupFilterOptions { get; } = new();

        public ObservableCollection<GroupItem> Groups { get; }
        public ObservableCollection<ManageTabItem> OpenTabs { get; } = new();
        public ObservableCollection<ExtensionItem> Extensions { get; }
        public ObservableCollection<ActivityLogItem> ActivityLogs { get; }

        public ServiceToggleViewModel RotatingProxyService { get; }
        public ServiceToggleViewModel Ipv6ProxyService { get; }
        public ServiceToggleViewModel DcomProxyService { get; }

        /// <summary>Khóa bí mật người dùng nhập/dán: Base32 thuần hoặc liên kết otpauth:// (lấy từ ảnh QR). Mặc định là khóa ngẫu nhiên.</summary>
        public string SecretKeyInput
        {
            get => _secretKeyInput;
            set
            {
                if (SetProperty(ref _secretKeyInput, value ?? string.Empty))
                    RefreshTwoFactorCode(force: true);
            }
        }

        /// <summary>false khi khóa đang nhập không giải mã được Base32 -> mã hiển thị "------".</summary>
        public bool IsSecretKeyValid
        {
            get => _isSecretKeyValid;
            private set => SetProperty(ref _isSecretKeyValid, value);
        }

        public string SearchKeyword
        {
            get => _searchKeyword;
            set => SetProperty(ref _searchKeyword, value);
        }

        public string SortField
        {
            get => _sortField;
            set => SetProperty(ref _sortField, value);
        }

        /// <summary>Nhóm đang lọc bảng Profile; AllGroupsFilter nghĩa là "Tất cả" (mặc định).</summary>
        public GroupItem SelectedGroupFilter
        {
            get => _selectedGroupFilter;
            set
            {
                // ComboBox báo null khi nhóm đang chọn bị xóa khỏi danh sách -> quay về "Tất cả".
                if (SetProperty(ref _selectedGroupFilter, value ?? AllGroupsFilter))
                    ProfilesView.Refresh();
            }
        }

        public string PageSize
        {
            get => _pageSize;
            set
            {
                if (SetProperty(ref _pageSize, value))
                {
                    OnPropertyChanged(nameof(TotalPages));
                    CurrentPage = 1;
                }
            }
        }

        public int CurrentPage
        {
            get => _currentPage;
            set => SetProperty(ref _currentPage, value);
        }

        /// <summary>true/false: đã chọn tất cả / chưa chọn gì; null: chọn một phần (hiển thị dấu gạch ngang).</summary>
        public bool? IsAllSelected
        {
            get => _isAllSelected;
            set
            {
                bool selectAll = value == true;
                // Chỉ chọn các dòng đang hiển thị (sau khi lọc theo nhóm) để không chọn nhầm profile đang bị ẩn.
                foreach (ProfileItem profile in ProfilesView) profile.IsSelected = selectAll;
            }
        }

        /// <summary>Tab đang được xem ở khu vực nội dung bên phải.</summary>
        public ManageTabItem? ActiveTab
        {
            get => _activeTab;
            private set
            {
                if (SetProperty(ref _activeTab, value))
                {
                    foreach (var tab in OpenTabs) tab.IsActive = ReferenceEquals(tab, value);
                    foreach (var nav in NavItems) nav.IsSelected = value != null && ReferenceEquals(nav, value.NavItem);
                }
            }
        }

        /// <summary>true khi chỉ còn 1 tab đang mở, dùng để ẩn nút đóng (x) trên tab đó.</summary>
        public bool CanCloseTabs => OpenTabs.Count > 1;

        public string CurrentCode
        {
            get => _currentCode;
            private set
            {
                if (SetProperty(ref _currentCode, value))
                    OnPropertyChanged(nameof(CurrentCodeFormatted));
            }
        }

        /// <summary>Mã OTP hiện tại, định dạng "123 456" cho dễ đọc.</summary>
        public string CurrentCodeFormatted => CurrentCode.Length == 6 ? $"{CurrentCode[..3]} {CurrentCode[3..]}" : CurrentCode;

        public int SecondsRemaining
        {
            get => _secondsRemaining;
            private set
            {
                if (SetProperty(ref _secondsRemaining, value))
                    OnPropertyChanged(nameof(ProgressFraction));
            }
        }

        /// <summary>Tỉ lệ thời gian còn lại (1 = vừa mới sinh mã, 0 = sắp hết hạn), dùng cho vòng tròn & thanh đếm ngược.</summary>
        public double ProgressFraction => SecondsRemaining / (double)TwoFactorPeriodSeconds;

        // ── Cấu hình DNS chung của "Xoay Proxy" ──
        public ObservableCollection<string> DnsProviderOptions { get; }

        public string SelectedDnsProvider
        {
            get => _selectedDnsProvider;
            set
            {
                if (SetProperty(ref _selectedDnsProvider, value))
                {
                    OnPropertyChanged(nameof(IsCustomDnsSelected));
                    SaveDnsSettings(showToast: true);
                }
            }
        }

        /// <summary>true khi đang chọn "Tùy chỉnh..." - hiện ô nhập host/IP DNS riêng.</summary>
        public bool IsCustomDnsSelected => SelectedDnsProvider == DnsCustomLabel;

        public string CustomDnsHost
        {
            get => _customDnsHost;
            set
            {
                if (SetProperty(ref _customDnsHost, value) && IsCustomDnsSelected)
                    SaveDnsSettings(showToast: false);
            }
        }

        /// <summary>Ghi cấu hình DNS hiện tại xuống RotatingProxySettingsService để ChromeLauncherService áp
        /// dụng ở lần mở Chrome tiếp theo; showToast=false khi gọi do gõ phím (CustomDnsHost) để tránh spam toast.</summary>
        private void SaveDnsSettings(bool showToast)
        {
            if (_suppressDnsSave) return;

            if (SelectedDnsProvider == DnsViaProxyLabel)
            {
                _rotatingProxySettings.DnsMode = "ViaProxy";
                _rotatingProxySettings.CustomDnsHost = string.Empty;
            }
            else if (SelectedDnsProvider == DnsCustomLabel)
            {
                _rotatingProxySettings.DnsMode = "Custom";
                _rotatingProxySettings.CustomDnsHost = CustomDnsHost?.Trim() ?? string.Empty;
            }
            else
            {
                _rotatingProxySettings.DnsMode = "Custom";
                _rotatingProxySettings.CustomDnsHost = DnsPresetHosts.TryGetValue(SelectedDnsProvider, out var host) ? host : string.Empty;
            }

            action.RotatingProxySettingsService.Save(_rotatingProxySettings);
            if (showToast)
                ToastService.Instance.Success($"Đã áp dụng cấu hình DNS: {SelectedDnsProvider}");
        }

        public string ExtensionSearchKeyword
        {
            get => _extensionSearchKeyword;
            set => SetProperty(ref _extensionSearchKeyword, value);
        }

        public string MailAccountsText
        {
            get => _mailAccountsText;
            set => SetProperty(ref _mailAccountsText, value);
        }

        public int MailboxCount
        {
            get => _mailboxCount;
            set => SetProperty(ref _mailboxCount, value);
        }

        public string ActivitySearchKeyword
        {
            get => _activitySearchKeyword;
            set => SetProperty(ref _activitySearchKeyword, value);
        }

        public int TotalCount => Profiles.Count;

        public int SelectedCount => Profiles.Count(p => p.IsSelected);

        private int PageSizeNumber => int.TryParse(PageSize.Split('/')[0].Trim(), out var n) ? n : 10;

        public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSizeNumber));

        // ── Quản lý nhóm: tìm kiếm / sắp xếp / phân trang, cùng cơ chế với bảng Profile ở trên ──
        public string GroupSearchKeyword
        {
            get => _groupSearchKeyword;
            set
            {
                if (SetProperty(ref _groupSearchKeyword, value))
                {
                    GroupCurrentPage = 1;
                    RaiseGroupListChanged();
                }
            }
        }

        public string GroupSortField
        {
            get => _groupSortField;
            set
            {
                if (SetProperty(ref _groupSortField, value))
                    OnPropertyChanged(nameof(GroupsView));
            }
        }

        public string GroupPageSize
        {
            get => _groupPageSize;
            set
            {
                if (SetProperty(ref _groupPageSize, value))
                {
                    GroupCurrentPage = 1;
                    OnPropertyChanged(nameof(GroupTotalPages));
                    OnPropertyChanged(nameof(GroupsView));
                }
            }
        }

        public int GroupCurrentPage
        {
            get => _groupCurrentPage;
            set
            {
                if (SetProperty(ref _groupCurrentPage, value))
                    OnPropertyChanged(nameof(GroupsView));
            }
        }

        /// <summary>true/false: đã chọn tất cả / chưa chọn gì nhóm nào; null: chọn một phần.</summary>
        public bool? IsAllGroupsSelected
        {
            get => _isAllGroupsSelected;
            set
            {
                bool selectAll = value == true;
                foreach (var group in Groups) group.IsSelected = selectAll;
            }
        }

        /// <summary>Danh sách nhóm sau khi lọc theo từ khoá, sắp xếp và cắt theo trang hiện tại - nguồn dữ liệu hiển thị của DataGrid.</summary>
        public IEnumerable<GroupItem> GroupsView
        {
            get
            {
                IEnumerable<GroupItem> filtered = Groups.Where(MatchesGroupSearch);
                filtered = GroupSortField switch
                {
                    "Tên" => filtered.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase),
                    "Ngày tạo" => filtered.OrderBy(g => g.CreatedAt, StringComparer.Ordinal),
                    _ => filtered.OrderBy(g => g.Id),
                };
                if (_isGroupSortDescending) filtered = filtered.Reverse();

                return filtered.Skip((GroupCurrentPage - 1) * GroupPageSizeNumber).Take(GroupPageSizeNumber).ToList();
            }
        }

        public int GroupTotalCount => Groups.Count(MatchesGroupSearch);

        public int GroupSelectedCount => Groups.Count(g => g.IsSelected);

        private int GroupPageSizeNumber => int.TryParse(GroupPageSize.Split('/')[0].Trim(), out var n) ? n : 10;

        public int GroupTotalPages => Math.Max(1, (int)Math.Ceiling(GroupTotalCount / (double)GroupPageSizeNumber));

        public RelayCommand<object> SelectNavCommand { get; }
        public RelayCommand<object> SelectTabCommand { get; }
        public RelayCommand<object> CloseTabCommand { get; }
        public RelayCommand CreateProfileCommand { get; }
        public RelayCommand DeleteCommand { get; }
        public RelayCommand MoveGroupCommand { get; }
        public RelayCommand ExportCommand { get; }
        public RelayCommand BatchUtilityCommand { get; }
        public RelayCommand AutomationCommand { get; }
        public RelayCommand OpenSelectedCommand { get; }
        public RelayCommand CloseSelectedCommand { get; }
        public RelayCommand ArrangeWindowsCommand { get; }
        public RelayCommand RefreshCommand { get; }
        public RelayCommand OpenSettingsCommand { get; }
        public RelayCommand LogoutCommand { get; }

        /// <summary>Tên đăng nhập của tài khoản đang dùng (hiện ở góc dưới thanh bên); lấy từ phiên đã xác thực với máy chủ.</summary>
        public string CurrentUserName => ManageLogin.tools.login.action.AuthService.CurrentSession?.Username ?? string.Empty;

        /// <summary>Xóa phiên đã lưu rồi khởi động lại app để hiện màn hình đăng nhập.</summary>
        private static void Logout()
        {
            if (!ManageLogin.tools.common.view.ConfirmDialog.Ask(
                    Application.Current.MainWindow,
                    title: "Đăng xuất",
                    message: "Bạn có chắc muốn đăng xuất?",
                    detail: "Phiên đăng nhập đã lưu trên máy này sẽ bị xóa, bạn cần đăng nhập lại để tiếp tục.",
                    confirmText: "Đăng xuất",
                    cancelText: "Hủy",
                    iconGlyph: ""))
                return;

            ManageLogin.tools.login.action.AuthService.Logout();
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true });
            Application.Current.Shutdown();
        }
        public RelayCommand PrevPageCommand { get; }
        public RelayCommand NextPageCommand { get; }
        public RelayCommand<object> OpenProfileCommand { get; }
        public RelayCommand<object> ModifyProfileCommand { get; }
        public RelayCommand<object> AddTagCommand { get; }
        public RelayCommand<object> RowMenuCommand { get; }
        public RelayCommand CopyCodeCommand { get; }
        public RelayCommand AddExtensionCommand { get; }
        public RelayCommand RefreshExtensionsCommand { get; }
        public RelayCommand ReadMailCommand { get; }
        public RelayCommand ClearMailAccountsCommand { get; }
        public RelayCommand AddMemberCommand { get; }
        public RelayCommand LimitLoginIpCommand { get; }
        public RelayCommand CreateGroupCommand { get; }
        public RelayCommand DeleteGroupCommand { get; }
        public RelayCommand<object> ModifyGroupCommand { get; }
        public RelayCommand<object> GroupMembersCommand { get; }
        public RelayCommand ReverseGroupSortCommand { get; }
        public RelayCommand RefreshGroupsCommand { get; }
        public RelayCommand GroupSettingsCommand { get; }
        public RelayCommand GroupPrevPageCommand { get; }
        public RelayCommand GroupNextPageCommand { get; }

        /// <summary>
        /// Xóa các profile đang được chọn (checkbox) sau khi người dùng xác nhận trong hộp thoại cảnh báo.
        /// Nếu Chrome của profile nào đang mở thì đóng và chờ tiến trình thoát hẳn trước khi xóa dữ liệu,
        /// để tránh xóa nhầm thư mục đang bị Chrome khóa file.
        /// </summary>
        private async System.Threading.Tasks.Task DeleteSelectedProfilesAsync()
        {
            var selected = Profiles.Where(p => p.IsSelected).ToList();
            if (selected.Count == 0) return;

            bool confirmed = ManageLogin.tools.common.view.ConfirmDialog.Ask(
                Application.Current.MainWindow,
                title: selected.Count == 1 ? "Xóa hồ sơ?" : $"Xóa {selected.Count} hồ sơ?",
                message: selected.Count == 1
                    ? $"Hồ sơ \"{selected[0].Name}\" sẽ bị xóa."
                    : $"{selected.Count} hồ sơ đã chọn sẽ bị xóa.",
                detail: "Hành động này không thể hoàn tác. Dữ liệu trình duyệt của hồ sơ cũng sẽ bị xóa.",
                confirmText: "Xóa hồ sơ",
                cancelText: "Hủy",
                danger: true);
            if (!confirmed) return;

            foreach (var profile in selected)
            {
                if (action.ChromeLauncherService.IsRunning(profile.Id))
                {
                    action.ChromeLauncherService.Close(profile.Id);

                    // Chờ Chrome thoát hẳn (tối đa ~6 giây) trước khi xóa thư mục dữ liệu, tránh lỗi
                    // "file đang được sử dụng". Nếu quá thời gian vẫn cứ tiếp tục - DeleteProfileDataDirectory
                    // đã được viết theo kiểu best-effort, bỏ qua lỗi nếu vài file còn bị khóa.
                    for (int i = 0; i < 30 && action.ChromeLauncherService.IsRunning(profile.Id); i++)
                        await System.Threading.Tasks.Task.Delay(200);
                }

                action.ProfileStorageService.RemoveProfile(profile.Id);
                action.ChromeLauncherService.DeleteProfileDataDirectory(profile.Id);

                profile.PropertyChanged -= Profile_PropertyChanged;
                Profiles.Remove(profile);
            }

            OnPropertyChanged(nameof(TotalCount));
            OnPropertyChanged(nameof(TotalPages));
            OnPropertyChanged(nameof(SelectedCount));
            _isAllSelected = Profiles.Count > 0 && Profiles.All(p => p.IsSelected);
            OnPropertyChanged(nameof(IsAllSelected));
            RecomputeGroupProfileCounts();

            if (CurrentPage > TotalPages)
                CurrentPage = TotalPages;
        }

        /// <summary>
        /// Kiểm tra proxy rồi mở Chrome cho một hồ sơ duy nhất. Dùng chung cho cả nút "Mở" trên
        /// từng dòng (OpenProfileCommand) và nút "Mở" hàng loạt trên toolbar (OpenSelectedCommand).
        /// </summary>
        private async System.Threading.Tasks.Task OpenSingleProfileAsync(ProfileItem profile)
        {
            var stored = action.ProfileStorageService.GetById(profile.Id);
            if (stored == null)
            {
                ToastService.Instance.Error($"Không tìm thấy dữ liệu của hồ sơ \"{profile.Name}\".");
                return;
            }

            // Kiểm tra proxy trước khi mở Chrome: proxy lỗi thì báo toast đỏ và dừng lại, không mở trình duyệt.
            var proxyCheck = await action.ProxyTestService.TestAsync(stored.ProxySource, stored.ProxyProtocol, stored.ProxyAddress);
            if (!proxyCheck.Success)
            {
                ToastService.Instance.Error($"[{profile.Name}] Proxy không hợp lệ - {proxyCheck.ErrorMessage ?? "kiểm tra kết nối thất bại."}");
                return;
            }
            ToastService.Instance.Success($"[{profile.Name}] Proxy OK (IP: {proxyCheck.PublicIp})");

            try
            {
                var process = action.ChromeLauncherService.Launch(stored);

                profile.Status = ProfileStatus.Running;
                profile.IsOpen = true;
                profile.LastAccessed = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

                process.Exited += (_, _) =>
                {
                    Application.Current?.Dispatcher.Invoke(() =>
                    {
                        profile.Status = ProfileStatus.Offline;
                        profile.IsOpen = false;
                    });
                };
            }
            catch (Exception ex)
            {
                profile.Status = ProfileStatus.Offline;
                profile.IsOpen = false;
                ToastService.Instance.Error($"[{profile.Name}] Không thể mở Chrome: {ex.Message}");
            }
        }

        private void Profile_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            // Đổi nhóm (sửa hồ sơ / xóa nhóm) có thể đưa profile ra khỏi hoặc vào bộ lọc đang chọn.
            if (e.PropertyName == nameof(ProfileItem.GroupName))
            {
                ProfilesView.Refresh();
                return;
            }
            if (e.PropertyName != nameof(ProfileItem.IsSelected)) return;

            OnPropertyChanged(nameof(SelectedCount));
            _isAllSelected = Profiles.Count > 0 && Profiles.All(p => p.IsSelected);
            OnPropertyChanged(nameof(IsAllSelected));

            // Cập nhật trạng thái enable/disable của các nút phụ thuộc vào lựa chọn profile.
            DeleteCommand.NotifyCanExecuteChanged();
            MoveGroupCommand.NotifyCanExecuteChanged();
            OpenSelectedCommand.NotifyCanExecuteChanged();
            CloseSelectedCommand.NotifyCanExecuteChanged();
            ArrangeWindowsCommand.NotifyCanExecuteChanged();
        }

        /// <summary>Danh sách nhóm hiện có, dạng "id: Tên nhóm", để đổ vào ComboBox chọn nhóm của hộp thoại Tạo/Sửa Profile.</summary>
        private List<string> GetGroupDisplayList() => Groups.Select(g => $"{g.Id}: {g.Name}").ToList();

        /// <summary>Tính lại "Số Profile" của từng nhóm dựa trên danh sách Profiles hiện tại, gọi lại mỗi khi
        /// một profile được thêm/xóa hoặc đổi nhóm.</summary>
        private void RecomputeGroupProfileCounts()
        {
            foreach (var group in Groups)
                group.ProfileCount = Profiles.Count(p => action.GroupStorageService.ExtractGroupId(p.GroupName) == group.Id);
        }

        /// <summary>Dựng lại danh sách ComboBox lọc nhóm ("Tất cả" + các nhóm hiện có). Giữ lựa chọn cũ nếu nhóm đó vẫn còn, không thì về "Tất cả".</summary>
        private void RebuildGroupFilterOptions()
        {
            int selectedId = _selectedGroupFilter.Id;
            GroupFilterOptions.Clear();
            GroupFilterOptions.Add(AllGroupsFilter);
            foreach (var group in Groups) GroupFilterOptions.Add(group);

            SelectedGroupFilter = Groups.FirstOrDefault(g => g.Id == selectedId) ?? AllGroupsFilter;
            // Làm ComboBox đọc lại lựa chọn sau khi danh sách đã có đủ mục (Clear có thể đã làm nó bỏ chọn).
            OnPropertyChanged(nameof(SelectedGroupFilter));
        }

        /// <summary>Bộ lọc của bảng Profile: chỉ giữ các profile thuộc nhóm đang chọn (hoặc tất cả khi chọn "Tất cả").</summary>
        private bool MatchesProfileFilter(object item)
        {
            if (item is not ProfileItem profile) return false;
            if (ReferenceEquals(_selectedGroupFilter, AllGroupsFilter)) return true;
            return action.GroupStorageService.ExtractGroupId(profile.GroupName) == _selectedGroupFilter.Id;
        }

        private bool MatchesGroupSearch(GroupItem group) =>
            string.IsNullOrWhiteSpace(GroupSearchKeyword) ||
            group.Name.Contains(GroupSearchKeyword, StringComparison.OrdinalIgnoreCase) ||
            group.Id.ToString().Contains(GroupSearchKeyword, StringComparison.OrdinalIgnoreCase);

        /// <summary>Báo cho giao diện biết danh sách/số lượng nhóm đã đổi (thêm, xóa, hoặc lọc lại) để làm mới bảng và chân trang.</summary>
        private void RaiseGroupListChanged()
        {
            OnPropertyChanged(nameof(GroupsView));
            OnPropertyChanged(nameof(GroupTotalCount));
            OnPropertyChanged(nameof(GroupTotalPages));
            if (GroupCurrentPage > GroupTotalPages)
                GroupCurrentPage = GroupTotalPages;
        }

        /// <summary>Xóa các nhóm đang được chọn (không cho xóa nhóm mặc định); các profile thuộc nhóm bị xóa
        /// sẽ tự chuyển về nhóm mặc định, giống hành vi của GroupStorageService.RemoveGroups.</summary>
        private async System.Threading.Tasks.Task DeleteSelectedGroupsAsync()
        {
            var selected = Groups.Where(g => g.IsSelected).ToList();
            if (selected.Count == 0) return;

            if (selected.Any(g => g.Id == action.GroupStorageService.DefaultGroupId))
            {
                ToastService.Instance.Error("Không thể xóa nhóm mặc định.");
                selected = selected.Where(g => g.Id != action.GroupStorageService.DefaultGroupId).ToList();
                if (selected.Count == 0) return;
            }

            bool confirmed = ManageLogin.tools.common.view.ConfirmDialog.Ask(
                Application.Current.MainWindow,
                title: selected.Count == 1 ? "Xóa nhóm?" : $"Xóa {selected.Count} nhóm?",
                message: selected.Count == 1
                    ? $"Nhóm \"{selected[0].Name}\" sẽ bị xóa."
                    : $"{selected.Count} nhóm đã chọn sẽ bị xóa.",
                detail: selected.Count == 1
                    ? "Các profile trong nhóm sẽ được chuyển về nhóm mặc định."
                    : "Các profile trong các nhóm này sẽ được chuyển về nhóm mặc định.",
                confirmText: "Xóa nhóm",
                cancelText: "Hủy",
                danger: true);
            if (!confirmed) return;

            action.GroupStorageService.RemoveGroups(selected.Select(g => g.Id));

            var defaultGroup = Groups.First(g => g.Id == action.GroupStorageService.DefaultGroupId);
            var defaultLabel = $"{defaultGroup.Id}: {defaultGroup.Name}";
            var removedIds = new HashSet<int>(selected.Select(g => g.Id));
            foreach (var profile in Profiles.Where(p => removedIds.Contains(action.GroupStorageService.ExtractGroupId(p.GroupName) ?? -1)))
                profile.GroupName = defaultLabel;

            foreach (var group in selected)
            {
                group.PropertyChanged -= Group_PropertyChanged;
                Groups.Remove(group);
            }

            RecomputeGroupProfileCounts();
            OnPropertyChanged(nameof(GroupSelectedCount));
            DeleteGroupCommand.NotifyCanExecuteChanged();
            _isAllGroupsSelected = Groups.Count > 0 && Groups.All(g => g.IsSelected);
            OnPropertyChanged(nameof(IsAllGroupsSelected));
            RaiseGroupListChanged();
        }

        private void Group_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(GroupItem.IsSelected)) return;

            OnPropertyChanged(nameof(GroupSelectedCount));
            // Nút "Xóa" của tab Nhóm chỉ bật khi có nhóm được chọn. Phải báo lại mỗi lần chọn/bỏ chọn,
            // nếu không nút sẽ luôn xám dù đã tick nhóm.
            DeleteGroupCommand.NotifyCanExecuteChanged();
            _isAllGroupsSelected = Groups.Count > 0 && Groups.All(g => g.IsSelected);
            OnPropertyChanged(nameof(IsAllGroupsSelected));
        }

        /// <summary>Định dạng thời điểm tạo (yyyy-MM-dd HH:mm:ss) thành chuỗi tương đối kiểu "3 ngày trước".</summary>
        private static string FormatRelativeTime(string createdAt)
        {
            if (!DateTime.TryParse(createdAt, out var time))
                return createdAt;

            var span = DateTime.Now - time;
            if (span.TotalMinutes < 1) return "Vừa xong";
            if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} phút trước";
            if (span.TotalHours < 24) return $"{(int)span.TotalHours} giờ trước";
            if (span.TotalDays < 30) return $"{(int)span.TotalDays} ngày trước";
            if (span.TotalDays < 365) return $"{(int)(span.TotalDays / 30)} tháng trước";
            return $"{(int)(span.TotalDays / 365)} năm trước";
        }

        /// <summary>Cập nhật đồng hồ đếm ngược và mã TOTP. Mã chỉ tính lại khi sang khung 30 giây mới (hoặc khi force).</summary>
        private void RefreshTwoFactorCode(bool force = false)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long step = now / TwoFactorPeriodSeconds;
            SecondsRemaining = TwoFactorPeriodSeconds - (int)(now % TwoFactorPeriodSeconds);

            if (!force && step == _lastTwoFactorStep) return;
            _lastTwoFactorStep = step;

            byte[]? key = DecodeBase32(NormalizeSecret(_secretKeyInput));
            IsSecretKeyValid = key != null;
            CurrentCode = key != null ? ComputeTotp(key, step) : "------";
        }

        /// <summary>Lấy khóa từ liên kết otpauth:// (tham số secret=) hoặc chuỗi thô; bỏ khoảng trắng, gạch ngang, padding '=' và đưa về chữ hoa.</summary>
        private static string NormalizeSecret(string raw)
        {
            string text = raw.Trim();
            if (text.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase))
                text = ExtractSecretParam(text) ?? string.Empty;

            var chars = text.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray();
            return new string(chars).TrimEnd('=');
        }

        private static string? ExtractSecretParam(string uri)
        {
            int q = uri.IndexOf('?');
            if (q < 0) return null;

            foreach (string part in uri[(q + 1)..].Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq > 0 && part[..eq].Equals("secret", StringComparison.OrdinalIgnoreCase))
                    return Uri.UnescapeDataString(part[(eq + 1)..]);
            }
            return null;
        }

        /// <summary>Giải mã Base32 (RFC 4648, bảng A–Z, 2–7). Trả null nếu có ký tự lạ hoặc không đủ byte.</summary>
        private static byte[]? DecodeBase32(string input)
        {
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            var bytes = new List<byte>();
            int buffer = 0, bitsLeft = 0;

            foreach (char c in input)
            {
                int value = alphabet.IndexOf(c);
                if (value < 0) return null;

                buffer = (buffer << 5) | value;
                bitsLeft += 5;
                if (bitsLeft >= 8)
                {
                    bitsLeft -= 8;
                    bytes.Add((byte)(buffer >> bitsLeft));
                    buffer &= (1 << bitsLeft) - 1;
                }
            }
            return bytes.Count > 0 ? bytes.ToArray() : null;
        }

        /// <summary>TOTP chuẩn (RFC 6238): HMAC-SHA1 trên bộ đếm thời gian, lấy 6 chữ số.</summary>
        private static string ComputeTotp(byte[] key, long timeStep)
        {
            byte[] counter = BitConverter.GetBytes(timeStep);
            if (BitConverter.IsLittleEndian) Array.Reverse(counter);

            using var hmac = new HMACSHA1(key);
            byte[] hash = hmac.ComputeHash(counter);

            int offset = hash[^1] & 0x0F;
            int binary = ((hash[offset] & 0x7F) << 24)
                         | (hash[offset + 1] << 16)
                         | (hash[offset + 2] << 8)
                         | hash[offset + 3];
            return (binary % 1_000_000).ToString("D6");
        }

        private static string GenerateSecretKey()
        {
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            var random = new Random();
            var chars = new char[52];
            for (int i = 0; i < chars.Length; i++) chars[i] = alphabet[random.Next(alphabet.Length)];
            return new string(chars);
        }
    }
}
