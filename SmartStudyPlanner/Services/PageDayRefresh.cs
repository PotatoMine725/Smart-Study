using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SmartStudyPlanner.Services.Strategies;

namespace SmartStudyPlanner.Services
{
    /// <summary>
    /// Báo cho một trang khi sang ngày mới, chỉ trong lúc trang đang hiển thị. Hẹn giờ mỗi phút phủ
    /// trường hợp app mở qua đêm, kể cả khi ẩn ở khay hệ thống. Activated phủ trường hợp máy vừa thức dậy.
    /// Gỡ mọi đăng ký khi rời trang hoặc đóng cửa sổ.
    /// </summary>
    public sealed class PageDayRefresh
    {
        private readonly DispatcherTimer _timer;
        private readonly LocalDayWatcher _watcher;
        private Window? _window;

        private PageDayRefresh(Page page, Func<Window?> window, IClock clock, Action onDayChanged, TimeSpan interval)
        {
            _watcher = new LocalDayWatcher(clock, onDayChanged);
            _timer = new DispatcherTimer { Interval = interval };
            _timer.Tick += (_, _) => _watcher.Check();
            page.Loaded += (_, _) => Start(window());
            page.Unloaded += (_, _) => Stop();
        }

        public static PageDayRefresh Attach(Page page, IClock clock, Action onDayChanged)
            => new(page, () => Window.GetWindow(page), clock, onDayChanged, TimeSpan.FromMinutes(1));

        internal static PageDayRefresh AttachTo(Page page, Window window, IClock clock, Action onDayChanged, TimeSpan interval)
            => new(page, () => window, clock, onDayChanged, interval);

        private void Start(Window? window)
        {
            Stop();
            _window = window;
            if (_window != null)
            {
                _window.Activated += OnWindowActivated;
                _window.Closed += OnWindowClosed;
            }
            _timer.Start();
            _watcher.Check(); // trang giữ trong lịch sử điều hướng có thể quay lại vào ngày khác
        }

        private void Stop()
        {
            _timer.Stop();
            if (_window == null) return;
            _window.Activated -= OnWindowActivated;
            _window.Closed -= OnWindowClosed;
            _window = null;
        }

        private void OnWindowActivated(object? sender, EventArgs e) => _watcher.Check();

        private void OnWindowClosed(object? sender, EventArgs e) => Stop();
    }
}
