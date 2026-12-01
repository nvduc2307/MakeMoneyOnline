using System;
using System.Collections.ObjectModel;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ManageLogin.tools.common
{
    /// <summary>Một thông báo toast đang hiển thị. IsClosing chuyển sang True để view chạy hiệu ứng ẩn dần
    /// trước khi ToastService thực sự gỡ khỏi <see cref="ToastService.Items"/>.
    /// Màu sắc được tính sẵn ở đây để ToastHost.xaml chỉ cần binding.</summary>
    public sealed class ToastItem : ObservableObject
    {
        private bool _isClosing;

        public ToastItem(string message, bool isSuccess, string? title = null, string? actionText = null,
            Action? onAction = null, Action? onDismiss = null)
        {
            Message = message;
            IsSuccess = isSuccess;
            Title = title;
            ActionText = actionText;
            ActionCommand = new RelayCommand(() => onAction?.Invoke());
            DismissCommand = new RelayCommand(() => onDismiss?.Invoke());
        }

        public string Message { get; }

        /// <summary>Tiêu đề in đậm phía trên nội dung. Null = không có tiêu đề.</summary>
        public string? Title { get; }

        public bool HasTitle => Title != null;

        /// <summary>True = thông báo khẳng định. False = phủ định (lỗi).</summary>
        public bool IsSuccess { get; }

        /// <summary>Nhãn nút hành động. Null = toast thường (tự ẩn, không có nút).</summary>
        public string? ActionText { get; }

        public bool HasAction => ActionText != null;

        public IRelayCommand ActionCommand { get; }

        public IRelayCommand DismissCommand { get; }

        /// <summary>Icon Segoe MDL2 Assets: tải xuống (toast cập nhật), dấu tích (thành công), dấu X (lỗi).</summary>
        public string IconGlyph => HasAction ? "" : IsSuccess ? "" : "";

        // Toast cập nhật: thẻ trắng, chữ tối, nút xanh. Toast thường: nền xanh lá/đỏ, chữ trắng.
        public Brush CardBrush => HasAction ? Hex("#FFFFFF") : IsSuccess ? Hex("#16A34A") : Hex("#EF4444");
        public Brush BorderBrush => HasAction ? Hex("#E5E7EB") : Hex("#00000000");
        public Brush TextBrush => HasAction ? Hex("#111827") : Hex("#FFFFFF");
        public Brush MutedBrush => HasAction ? Hex("#6B7280") : Hex("#E6FFFFFF");
        public Brush IconBackground => HasAction ? Hex("#EFF6FF") : Hex("#33FFFFFF");
        public Brush IconForeground => HasAction ? Hex("#2563EB") : Hex("#FFFFFF");
        public Brush ButtonBackground => Hex("#2563EB");
        public Brush ButtonForeground => Hex("#FFFFFF");
        public Brush DismissForeground => HasAction ? Hex("#9CA3AF") : Hex("#FFFFFF");

        public bool IsClosing
        {
            get => _isClosing;
            set => SetProperty(ref _isClosing, value);
        }

        private static Brush Hex(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>Toast thông báo dùng chung cho toàn bộ ứng dụng.
    /// Gọi <see cref="Success"/>/<see cref="Error"/> từ bất kỳ ViewModel nào; đặt view.ToastHost
    /// ở gốc mỗi Window (ManageView, LoginView, ...) để hiển thị góc trên bên phải, tự ẩn sau vài giây.
    /// <see cref="ShowAction"/> tạo toast có nút bấm, không tự ẩn.
    /// Gọi nhiều lần trong lúc toast trước chưa kịp ẩn sẽ xếp chồng xuống dưới, mỗi toast tự đếm giờ
    /// và tự đóng độc lập với nhau.</summary>
    public sealed class ToastService
    {
        public static ToastService Instance { get; } = new ToastService();

        private const int VisibleSeconds = 2;
        private const int CloseAnimationMs = 350;

        private ToastService() { }

        public ObservableCollection<ToastItem> Items { get; } = new();

        /// <summary>Hiện toast khẳng định (nền xanh lá), vd "Đã sao chép", "Đã lưu".</summary>
        public void Success(string message) => Show(message, isSuccess: true);

        /// <summary>Hiện toast phủ định (nền đỏ), vd "Không thể sao chép", "Thao tác thất bại".</summary>
        public void Error(string message) => Show(message, isSuccess: false);

        /// <summary>
        /// Hiện toast có tiêu đề, nội dung và nút <paramref name="actionText"/>. Toast không tự ẩn; bấm nút sẽ
        /// đóng toast rồi chạy <paramref name="onAction"/>; bấm × chỉ đóng toast.
        /// </summary>
        public void ShowAction(string message, string actionText, Action onAction, string? title = null)
        {
            ToastItem? item = null;
            item = new ToastItem(message, isSuccess: true, title, actionText,
                onAction: () =>
                {
                    Dismiss(item!);
                    onAction();
                },
                onDismiss: () => Dismiss(item!));
            Items.Add(item);
        }

        private void Show(string message, bool isSuccess)
        {
            var item = new ToastItem(message, isSuccess);
            Items.Add(item);

            var visibleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(VisibleSeconds) };
            visibleTimer.Tick += (_, _) =>
            {
                visibleTimer.Stop();
                Dismiss(item);
            };
            visibleTimer.Start();
        }

        /// <summary>Cho toast chạy hiệu ứng ẩn dần rồi gỡ khỏi danh sách.</summary>
        private void Dismiss(ToastItem item)
        {
            if (item.IsClosing) return;
            item.IsClosing = true;

            var closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(CloseAnimationMs) };
            closeTimer.Tick += (_, _) =>
            {
                closeTimer.Stop();
                Items.Remove(item);
            };
            closeTimer.Start();
        }
    }
}
