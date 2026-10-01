using System;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ManageLogin.tools.common
{
    /// <summary>Một thông báo toast đang hiển thị. IsClosing chuyển sang True để view chạy hiệu ứng ẩn dần
    /// trước khi ToastService thực sự gỡ khỏi <see cref="ToastService.Items"/>.</summary>
    public sealed class ToastItem : ObservableObject
    {
        private bool _isClosing;

        public ToastItem(string message, bool isSuccess)
        {
            Message = message;
            IsSuccess = isSuccess;
        }

        public string Message { get; }

        /// <summary>True = thông báo khẳng định (nền xanh lá). False = phủ định (nền đỏ).</summary>
        public bool IsSuccess { get; }

        public bool IsClosing
        {
            get => _isClosing;
            set => SetProperty(ref _isClosing, value);
        }
    }

    /// <summary>Toast thông báo dùng chung cho toàn bộ ứng dụng.
    /// Gọi <see cref="Success"/>/<see cref="Error"/> từ bất kỳ ViewModel nào; đặt view.ToastHost
    /// ở gốc mỗi Window (ManageView, LoginView, ...) để hiển thị góc trên bên phải, tự ẩn sau vài giây.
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

        private void Show(string message, bool isSuccess)
        {
            var item = new ToastItem(message, isSuccess);
            Items.Add(item);

            var visibleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(VisibleSeconds) };
            visibleTimer.Tick += (_, _) =>
            {
                visibleTimer.Stop();
                item.IsClosing = true;

                var closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(CloseAnimationMs) };
                closeTimer.Tick += (_, _) =>
                {
                    closeTimer.Stop();
                    Items.Remove(item);
                };
                closeTimer.Start();
            };
            visibleTimer.Start();
        }
    }
}
