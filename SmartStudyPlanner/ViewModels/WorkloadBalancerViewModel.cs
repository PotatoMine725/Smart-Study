using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Strategies;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace SmartStudyPlanner.ViewModels
{
    /// <summary>Một ngày trong lịch. Tỉ lệ và nhãn đo theo mức sức học đã dùng để dựng lịch này.</summary>
    /// <param name="Percent">0–100 so với giới hạn của ngày.</param>
    public sealed record WorkloadDay(string Title, string Minutes, double Percent, bool IsFull, string Badge, IReadOnlyList<StudyPart> Parts);

    public partial class WorkloadBalancerViewModel : ObservableObject
    {
        private readonly HocKy _hocKy;
        private readonly IWorkloadService _workloadService;
        private readonly StudyStarter? _starter;
        private readonly IClock _clock;

        /// <summary>Mức sức học slider đang trỏ tới. Đổi ngay khi người dùng kéo.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsScheduleStale))]
        private double capacityHours;

        /// <summary>
        /// Mức sức học mà <see cref="Schedule"/> hiện tại THỰC SỰ được dựng bằng. Biểu đồ đo theo giá trị
        /// này, không theo <see cref="CapacityHours"/>: nếu không, kéo slider sẽ vẽ phân bổ CŨ đo bằng mức
        /// trần MỚI.
        /// </summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsScheduleStale), nameof(ChuThichGioiHan), nameof(CanhBaoLichCu))]
        private double renderedCapacityHours;

        [ObservableProperty] private ObservableCollection<ScheduleDay> schedule = new();
        [ObservableProperty] private bool isEmpty;
        [ObservableProperty] private string tongKet = string.Empty;

        /// <summary>Null khi không có bài nào trễ quá 3 ngày.</summary>
        [ObservableProperty] private string? baiTreChuaXepLich;

        /// <summary>Các ngày có bài, theo thứ tự ngày.</summary>
        public ObservableCollection<WorkloadDay> Days { get; } = new();

        /// <summary>Phần đầu của <see cref="Days"/> hiện trong lịch chi tiết. Danh sách nằm trong trang cuộn chung
        /// nên WPF không ảo hóa được; học kỳ vài trăm bài sẽ dựng hàng nghìn phần tử nếu hiện hết ngay.</summary>
        public ObservableCollection<WorkloadDay> ShownDays { get; } = new();

        public const int DaysPerStep = 14;
        private int _shownCount = DaysPerStep;

        /// <summary>Null khi đã hiện hết.</summary>
        [ObservableProperty] private string? xemThemText;

        /// <summary>
        /// Biểu đồ đang mô tả một mức sức học khác mức slider đang trỏ tới. 0.01 là chặn
        /// so-sánh-float, không phải ngưỡng: slider snap theo tick nguyên (IsSnapToTickEnabled,
        /// TickFrequency=1) nên chênh lệch thật nhỏ nhất là 1.0.
        /// </summary>
        public bool IsScheduleStale => Math.Abs(CapacityHours - RenderedCapacityHours) > 0.01;

        public string ChuThichGioiHan => $"Đường nét đứt là giới hạn {RenderedCapacityHours * 60:0} phút mỗi ngày. Bấm một cột để xem ngày đó.";
        public string CanhBaoLichCu => $"Lịch bên dưới vẫn theo mức {RenderedCapacityHours:0.#} giờ/ngày. Bấm Xếp lịch lại để áp dụng mức mới.";

        public Action<NavigationRequest>? OnNavigate { get; set; }
        public Action<Guid>? OnOpenTask { get; set; }
        public Action<string>? OnNotice { get; set; }

        // Constructor mặc định — resolve từ DI
        public WorkloadBalancerViewModel(HocKy hocKy)
            : this(hocKy, ServiceLocator.Get<IWorkloadService>(), starter: ServiceLocator.Get<StudyStarter>(), clock: ServiceLocator.Get<IClock>()) { }

        // Constructor có injection — dùng cho unit test.
        public WorkloadBalancerViewModel(
            HocKy hocKy,
            IWorkloadService workloadService,
            Action<string>? notify = null,
            StudyStarter? starter = null,
            IClock? clock = null)
        {
            _hocKy = hocKy;
            _workloadService = workloadService;
            _starter = starter;
            _clock = clock ?? new SystemClock();
            OnNotice = notify;
            CapacityHours = _workloadService.GetCapacity();
            _workloadService.SaveCapacity(CapacityHours);
            BuildSchedule(CapacityHours);
        }

        [RelayCommand]
        private void GenerateSchedule()
        {
            BuildSchedule(CapacityHours); // dựng được lịch rồi mới lưu mức mới
            _workloadService.SaveCapacity(CapacityHours);
            OnNotice?.Invoke($"Đã xếp lại lịch với giới hạn {CapacityHours:0.#} giờ/ngày.");
        }

        /// <summary>Dựng lại sau khi bài thay đổi, sang ngày mới hoặc quay lại trang. Dùng mức đã lưu, vì trang
        /// khác có thể vừa đổi nó. Slider đang trỏ sang mức chưa xác nhận thì giữ nguyên.</summary>
        public void LamMoi()
        {
            double saved = _workloadService.GetCapacity();
            if (!IsScheduleStale) CapacityHours = saved;
            BuildSchedule(saved);
        }

        private void BuildSchedule(double hours)
        {
            var today = _clock.Now.Date;
            var generated = _workloadService.GenerateSchedule(_hocKy, hours).Where(d => d.Tasks.Count > 0).ToList();
            var tasks = _hocKy.DanhSachMonHoc.SelectMany(m => m.DanhSachTask).ToDictionary(t => t.MaTask);
            double limit = hours * 60;

            Schedule.Clear();
            Days.Clear();
            foreach (var day in generated)
            {
                Schedule.Add(day);
                bool full = day.TotalMinutes >= limit - 0.5;
                Days.Add(new WorkloadDay(day.DisplayName, $"{day.TotalMinutes} phút", Math.Clamp(100 * day.TotalMinutes / limit, 0, 100), full,
                    full ? "Đã đầy" : $"Còn {limit - day.TotalMinutes:0} phút",
                    day.Tasks.Where(p => tasks.ContainsKey(p.MaTask)).Select(p => StudyPart.Of(p, tasks[p.MaTask], today)).ToList()));
            }

            ShownDays.Clear();
            ShowDays(_shownCount);

            // Sau điểm này biểu đồ mới được phép đo theo mức vừa dùng.
            RenderedCapacityHours = hours;
            IsEmpty = Days.Count == 0;
            int total = generated.Sum(d => d.TotalMinutes);
            TongKet = $"Theo điểm ưu tiên · {generated.Count} ngày · {total / 60} giờ {total % 60} phút";
            BaiTreChuaXepLich = TaskStatusPresentation.LateTasksLine(tasks.Values, today);
        }

        /// <summary>Hiện ít nhất <paramref name="count"/> ngày đầu.</summary>
        public void ShowDays(int count)
        {
            _shownCount = Math.Max(_shownCount, count);
            foreach (var day in Days.Skip(ShownDays.Count).Take(_shownCount - ShownDays.Count).ToList()) ShownDays.Add(day);
            int rest = Days.Count - ShownDays.Count;
            XemThemText = rest == 0 ? null : $"Xem thêm {Math.Min(rest, DaysPerStep)} ngày (còn {rest} ngày)";
        }

        [RelayCommand] private void XemThemNgay() => ShowDays(ShownDays.Count + DaysPerStep);

        /// <summary>Học ngay theo ID của bài.</summary>
        [RelayCommand]
        private async Task HocNgay(Guid maTask)
        {
            if (_starter == null) return;
            bool daMo;
            try
            {
                daMo = await _starter.StartAsync(_hocKy, maTask);
            }
            finally
            {
                LamMoi();
            }
            if (!daMo) BaoLichCu();
        }

        [RelayCommand]
        private void XemChiTiet(Guid maTask)
        {
            if (_hocKy.DanhSachMonHoc.Any(m => m.DanhSachTask.Any(t => t.MaTask == maTask))) OnOpenTask?.Invoke(maTask);
            else
            {
                LamMoi();
                BaoLichCu();
            }
        }

        private void BaoLichCu() => OnNotice?.Invoke(StudyStarter.StaleScheduleNotice);

        [RelayCommand] private void XemQuaHan() => OnNavigate?.Invoke(new NavigationRequest(AppPage.Tasks, Filter: TaskFilter.Overdue));
        [RelayCommand] private void XemBaiTap() => OnNavigate?.Invoke(new NavigationRequest(AppPage.Tasks, Filter: TaskFilter.Open));
    }
}
