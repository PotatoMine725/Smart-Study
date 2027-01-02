using Microsoft.Toolkit.Uwp.Notifications;
using SmartStudyPlanner.Data;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Telemetry;
using SmartStudyPlanner.ViewModels;
using SmartStudyPlanner.Views;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using System.Threading.Tasks;

// Sử dụng alias để phân biệt các hàm của WPF và Windows Forms
using WinForms = System.Windows.Forms;
using Calendar = System.Windows.Controls.Calendar;
using ComboBox = System.Windows.Controls.ComboBox;
using IInputElement = System.Windows.IInputElement;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using TextBoxBase = System.Windows.Controls.Primitives.TextBoxBase;

namespace SmartStudyPlanner
{
    public partial class MainWindow : Window
    {
        private WinForms.NotifyIcon _notifyIcon;
        private DispatcherTimer _backgroundTimer;
        private bool _thucSuMuonTat = false;
        private readonly AppNavigationService _navigation;
        private readonly ShellViewModel _shell;
        private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(4) };
        private WeightOptimizerWindow? _weightOptimizerWindow;
        private readonly IStudyTelemetry _telemetry;

        public MainWindow()
        {
            InitializeComponent();
            _telemetry = ServiceLocator.Get<IStudyTelemetry>();
            this.Loaded += MainWindow_Loaded;
            MainFrame.Navigated += MainFrame_Navigated;

            _navigation = ServiceLocator.Get<AppNavigationService>();
            _navigation.Attach(MainFrame);
            _shell = ServiceLocator.Get<ShellViewModel>();
            _shell.PropertyChanged += Shell_PropertyChanged;
            _shell.Search.PropertyChanged += Search_PropertyChanged;
            _shell.Editor.PropertyChanged += Editor_PropertyChanged;
            _noticeTimer.Tick += (_, _) => _shell.Notice = null;
            DataContext = _shell;

            // 1. Cài đặt System Tray (Khay hệ thống)
            SetupSystemTray();

            // 2. Cài đặt vòng lặp kiểm tra ngầm định kỳ
            SetupBackgroundWorker();
            System.Windows.Application.Current.SessionEnding += Windows_SessionEnding;
        }

        private bool _daQuetLanDau;

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            _navigation.OpenSetup();
            _telemetry.Track("app_main_window_loaded");

            // Chốt một lần: Loaded của WPF gắn với việc phần tử vào visual tree, không phải
            // với "app vừa mở". Hide()/Show() từ khay hệ thống ĐƯỢC CHO LÀ không raise lại
            // Loaded cho Window — nhưng "được cho là" chính là loại khẳng định đã sai hai lần
            // trong package này. Rẻ hơn nhiều so với đi chứng minh: làm cho nó không quan
            // trọng nữa. Thiếu cờ này thì mỗi lần restore từ tray là một lần toast.
            if (_daQuetLanDau) return;
            _daQuetLanDau = true;

            // Quét một lượt ngay khi mở app. Trước đây việc này do DashboardViewModel làm
            // (toast riêng của nó), nhưng bản đó chỉ nhìn 1 học kỳ, chỉ đếm tối đa 5 task
            // và đọc DiemUuTien đã lưu — nên nó vừa trùng vừa yếu hơn. Giờ chỉ còn một
            // nguồn cảnh báo duy nhất, và nó cần chạy ở đây để người dùng không phải chờ
            // hết 5 phút mới biết mình có deadline gấp.
            //
            // Đặt ở Loaded chứ KHÔNG ở constructor: SetupBackgroundWorker() chạy trong
            // ctor, resolve ServiceLocator sớm như vậy có thể hỏng, mà try/catch bên dưới
            // sẽ nuốt vào crash.log — hỏng im lặng, nhìn y hệt như chạy tốt.
            await QuetVaCanhBaoDeadlineAsync();
        }

        private void MainFrame_Navigated(object sender, System.Windows.Navigation.NavigationEventArgs e)
        {
            string page = e.Content?.GetType().Name ?? "Unknown";
            _telemetry.Track("navigate_page", new System.Collections.Generic.Dictionary<string, string> { ["page"] = page });
        }

        private void SetupSystemTray()
        {
            _notifyIcon = new WinForms.NotifyIcon();

            // Tự động lấy icon gốc của app để nhét xuống góc màn hình
            string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            _notifyIcon.Icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
            _notifyIcon.Text = "Smart Study Planner (Đang chạy ngầm)";
            _notifyIcon.Visible = true;

            // Cho phép người dùng Click đúp để mở lại app nhanh
            _notifyIcon.DoubleClick += (s, e) => HienThiUngDung();

            // TẠO MENU CHUỘT PHẢI THEO YÊU CẦU
            var contextMenu = new WinForms.ContextMenuStrip();
            contextMenu.Items.Add("Mở ứng dụng", null, (s, e) => HienThiUngDung());
            contextMenu.Items.Add("Thoát hoàn toàn", null, (s, e) => ThoatHoanToan());

            _notifyIcon.ContextMenuStrip = contextMenu;
        }

        private void SetupBackgroundWorker()
        {
            _backgroundTimer = new DispatcherTimer();
            // 5 phút: vẫn kịp thời cho cảnh báo deadline, nhưng không quét lại toàn bộ học kỳ
            // (mọi HocKy × MonHoc × Task + CalculatePriority) mỗi phút. Giá trị 1 phút cũ là
            // giá trị debug, chính comment cũ đã ghi là "tạm thời để em test".
            _backgroundTimer.Interval = TimeSpan.FromMinutes(5);
            _backgroundTimer.Tick += BackgroundTimer_Tick;
            _backgroundTimer.Start();
        }

        // Chống spam toast: cùng một tình trạng khẩn cấp không réo lại trong 30 phút.
        private static readonly TimeSpan ToastCooldown = TimeSpan.FromMinutes(30);
        private DateTime _lanCanhBaoGanNhat = DateTime.MinValue;
        private int _soTaskKhanCapDaBao = 0;

        private async void BackgroundTimer_Tick(object sender, EventArgs e)
            => await QuetVaCanhBaoDeadlineAsync();

        private async Task QuetVaCanhBaoDeadlineAsync()
        {
            // async void trên DispatcherTimer: exception ở đây không ai await, nó rơi thẳng
            // vào DispatcherUnhandledException của App (App.xaml.cs:23) — mà handler đó bật
            // MessageBox. Tức là một lỗi DB thoáng qua sẽ dựng modal dialog LẶP LẠI mỗi lượt
            // tick, người dùng không thao tác được gì. Nuốt tại chỗ và ghi crash.log.
            try
            {
                var repo = ServiceLocator.Get<IHocKyRepository>();
                var decisionEngine = ServiceLocator.Get<IDecisionEngine>();

                var danhSachHocKy = await repo.LayDanhSachHocKyAsync();
                int soTaskKhanCap = 0;

                foreach (var hk in danhSachHocKy)
                {
                    foreach (var mon in hk.DanhSachMonHoc)
                    {
                        foreach (var task in mon.DanhSachTask)
                        {
                            if (task.TrangThai != StudyTaskStatus.HoanThanh)
                            {
                                double diem = decisionEngine.CalculatePriority(task, mon);
                                if (diem >= 80) soTaskKhanCap++;
                            }
                        }
                    }
                }

                if (soTaskKhanCap == 0)
                {
                    // Hết khẩn cấp -> quên trạng thái cũ, lần khẩn cấp sau được báo ngay.
                    _soTaskKhanCapDaBao = 0;
                    return;
                }

                // Báo lại sớm CHỈ khi mức khẩn cấp tăng (có task mới vượt ngưỡng — đó là tin
                // mới). Số giảm đi thì không đáng để réo, cứ chờ hết cooldown.
                bool dangKhanCapHon = soTaskKhanCap > _soTaskKhanCapDaBao;
                bool hetCooldown = DateTime.Now - _lanCanhBaoGanNhat >= ToastCooldown;
                if (!dangKhanCapHon && !hetCooldown) return;

                _lanCanhBaoGanNhat = DateTime.Now;
                _soTaskKhanCapDaBao = soTaskKhanCap;

                new ToastContentBuilder()
                    .AddText("🔥 CẢNH BÁO DEADLINE!")
                    .AddText($"Bạn đang có {soTaskKhanCap} bài tập KHẨN CẤP chưa làm!")
                    .AddText("Click vào đây để mở app và giải quyết ngay!")
                    .AddAudio(new Uri("ms-winsoundevent:Notification.Default"))
                    .Show();
            }
            catch (Exception ex)
            {
                CrashLogger.Log("MainWindow.BackgroundTimer_Tick", ex);
            }
        }

        // MA THUẬT NẰM Ở ĐÂY: Ghi đè sự kiện khi người dùng bấm nút [X] ở góc phải
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // THÊM DÒNG NÀY: Nếu là tắt thật thì thả cửa cho đóng luôn, không chạy code bên dưới nữa
            if (_thucSuMuonTat) return;

            // 1. Chặn lại, KHÔNG cho app tắt (NẾU CHỈ BẤM NÚT X BÌNH THƯỜNG)
            e.Cancel = true;

            // 2. Giấu cửa sổ đi
            this.Hide();

            // 3. Thông báo cho người dùng khỏi hoang mang
            new ToastContentBuilder()
                .AddText("Smart Study Planner đã được thu nhỏ")
                .AddText("Trợ lý ảo vẫn đang chạy ngầm để bảo vệ deadline cho bạn!")
                .Show();
        }

        private void HienThiUngDung()
        {
            this.Show();
            this.WindowState = WindowState.Maximized;
            this.Activate(); // Bật nó nổi lên trên cùng
        }

        /// <summary>Tắt máy hoặc đăng xuất cũng là thoát: hỏi Windows chờ khi còn thứ chưa lưu.</summary>
        private void Windows_SessionEnding(object sender, SessionEndingCancelEventArgs e)
        {
            if (ConViecChuaLuu()) e.Cancel = true;
            else ChuanBiThoat();
        }

        private void ThoatHoanToan()
        {
            if (ConViecChuaLuu()) return;
            ChuanBiThoat();
            // ĐÃ SỬA LỖI 2: Chỉ định rõ Application của thằng WPF
            System.Windows.Application.Current.Shutdown();
        }

        /// <summary>True khi còn bài đang nhập dở hoặc phiên học đang mở. Đưa đúng cửa sổ đó lên cho người dùng.</summary>
        private bool ConViecChuaLuu()
        {
            // Bài đang nhập dở: mở lại cửa sổ và hỏi, không thoát ngay.
            if (_shell.Editor.HasUnsavedInput)
            {
                HienThiUngDung();
                _shell.Editor.RequestClose();
                return true;
            }

            // Form môn nằm ngay trên trang Môn học, không thuộc khung bên.
            if (MainFrame.Content is FrameworkElement { DataContext: QuanLyMonHocViewModel { HasUnsavedInput: true } })
            {
                HienThiUngDung();
                _shell.ShowNotice("Lưu hoặc đóng môn học đang nhập trước khi thoát.");
                return true;
            }

            // Đang có phiên học: đưa cửa sổ học lên, để số phút được ghi trước khi thoát.
            foreach (Window window in System.Windows.Application.Current.Windows)
                if (window is FocusWindow)
                {
                    HienThiUngDung();
                    window.Activate();
                    _shell.ShowNotice("Kết thúc phiên học trước khi thoát.");
                    return true;
                }
            return false;
        }

        private void ChuanBiThoat()
        {
            _thucSuMuonTat = true;
            // Nhớ dọn dẹp cái icon rác dưới khay hệ thống trước khi ngắt thở
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
        }

        // ── Khung ứng dụng ──

        /// <summary>Hẹp hơn mức này thì sidebar chỉ còn biểu tượng.</summary>
        internal const double CompactBelow = 1100;
        internal const double NarrowBelow = 850;

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            _shell.IsCompact = ActualWidth < CompactBelow;
            _shell.IsNarrow = ActualWidth < NarrowBelow;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            // Bộ gõ tiếng Việt giữ phím thật trong ImeProcessedKey; Alt đưa phím vào SystemKey.
            var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key == Key.System ? e.SystemKey : e.Key;
            // Esc đóng danh sách đang xổ xuống trước, chưa đóng ngăn bên.
            if (!(key == Key.Escape && IsDropDownOpen(Keyboard.FocusedElement)) && !e.IsRepeat && _shell.Run(ShellShortcuts.Resolve(key, Keyboard.Modifiers, IsTyping(Keyboard.FocusedElement))))
                e.Handled = true;
            base.OnPreviewKeyDown(e);
        }

        // ComboBox và lịch cũng dùng phím chữ để chọn mục.
        private static bool IsTyping(IInputElement? focused)
            => focused is TextBoxBase or PasswordBox or ComboBox or ComboBoxItem or DatePicker or Calendar or CalendarDayButton;

        private static bool IsDropDownOpen(IInputElement? focused)
            => focused is ComboBox { IsDropDownOpen: true } or ComboBoxItem or Calendar or CalendarDayButton or CalendarButton;

        private IInputElement? _focusBeforeEditor;

        private void Editor_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            var editor = _shell.Editor;
            if (e.PropertyName == nameof(TaskEditorHost.IsOpen))
            {
                if (editor.IsOpen)
                {
                    _focusBeforeEditor ??= Keyboard.FocusedElement;
                    Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                    {
                        if (editor.Editor != null) EditorForm.FocusName();
                        else EditorSubjectForm.FocusName();
                    });
                }
                else
                {
                    _focusBeforeEditor?.Focus();
                    _focusBeforeEditor = null;
                }
            }
            else if (e.PropertyName == nameof(TaskEditorHost.IsAsking) && editor.IsOpen)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                {
                    if (editor.IsAsking) AskSave.Focus();
                    else if (editor.Editor != null) EditorForm.FocusName();
                });
            }
        }

        private void EditorBackdrop_Click(object sender, MouseButtonEventArgs e) => _shell.Editor.RequestClose();

        private IInputElement? _focusBeforeSearch;

        private void Search_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(SearchViewModel.IsOpen)) return;
            if (_shell.Search.IsOpen)
            {
                _focusBeforeSearch = Keyboard.FocusedElement;
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () => SearchBox.Focus());
            }
            else
            {
                _focusBeforeSearch?.Focus();
                _focusBeforeSearch = null;
            }
        }

        private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            if (e.Key == Key.Down) _shell.Search.Move(1);
            else if (e.Key == Key.Up) _shell.Search.Move(-1);
            else if (e.Key == Key.Enter) _shell.Search.OpenSelectedCommand.Execute(null);
            else return;
            if (SearchResults.SelectedItem != null) SearchResults.ScrollIntoView(SearchResults.SelectedItem);
            e.Handled = true;
        }

        private void SearchResult_Click(object sender, MouseButtonEventArgs e)
        {
            _shell.Search.SelectedIndex = SearchResults.Items.IndexOf(((ListBoxItem)sender).DataContext);
            _shell.Search.OpenSelectedCommand.Execute(null);
        }

        private void SearchBackdrop_Click(object sender, MouseButtonEventArgs e) => _shell.Search.Close();

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            _shell.Refresh(); // ngày trên tiêu đề có thể đã sang hôm sau
        }

        private void Shell_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(ShellViewModel.Notice)) return;
            _noticeTimer.Stop();
            if (_shell.Notice != null) _noticeTimer.Start();
        }

        private void NavWeightOptimizer_Click(object sender, RoutedEventArgs e)
        {
            _telemetry.Track("click_nav_weight_optimizer");
            OpenWeights();
        }

        /// <summary>Sidebar và trang Thống kê mở cùng một cửa sổ.</summary>
        public void OpenWeights()
        {
            var semester = _navigation.CurrentSemester;
            if (_weightOptimizerWindow is { IsLoaded: true } open && open.Semester != semester) open.Close();
            if (_weightOptimizerWindow == null || !_weightOptimizerWindow.IsLoaded)
            {
                _weightOptimizerWindow = new WeightOptimizerWindow(semester) { Owner = this };
                _weightOptimizerWindow.Closed += (_, _) => WeightOptimizerOpenBadge.Visibility = Visibility.Collapsed;
                _weightOptimizerWindow.Show();
                WeightOptimizerOpenBadge.Visibility = Visibility.Visible;
            }
            else
            {
                _weightOptimizerWindow.Activate();
                WeightOptimizerOpenBadge.Visibility = Visibility.Visible;
            }
        }

        private void BtnTheme_Click(object sender, RoutedEventArgs e)
        {
            _telemetry.Track("click_theme_toggle");
            ThemeManager.ToggleTheme();
            ThemeIcon.Text = ThemeManager.IsDarkMode ? "\uE706" : "\uE708"; // mặt trời hoặc mặt trăng
            ThemeLabel.Text = ThemeManager.IsDarkMode ? "Giao diện sáng" : "Giao diện tối";
        }
    }
}
