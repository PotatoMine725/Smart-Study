using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartStudyPlanner.Data;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Core.Risk.Contracts;
using SmartStudyPlanner.Services.Pipeline;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.Services.Telemetry;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace SmartStudyPlanner.ViewModels
{
    public partial class DashboardViewModel : ObservableObject
    {
        private readonly IDecisionEngine _decisionEngine;
        private readonly IWorkloadService _workloadService;
        private readonly TaskDashboardItemFactory _items;
        private readonly IPipelineOrchestrator _pipelineOrchestrator;
        private readonly IStudyTelemetry _telemetry;
        private readonly IStreakManager _streak;
        private readonly IClock _clock;
        private HocKy _hocKyHienTai;

        // Thứ tự lát trong biểu đồ và chú giải: nặng nhất trước.
        private static readonly TaskDisplayStatus[] ThuTuTrangThai =
        {
            TaskDisplayStatus.Overdue, TaskDisplayStatus.Urgent, TaskDisplayStatus.Warn,
            TaskDisplayStatus.Safe, TaskDisplayStatus.Done
        };

        [ObservableProperty] private ObservableCollection<TaskDashboardItem> top5Task = new();
        [ObservableProperty] private ObservableCollection<StatusSegment> trangThaiSegments = new();
        [ObservableProperty] private ObservableCollection<SubjectTimeProgress> tienDoThoiGian = new();
        [ObservableProperty] private double maxThoiGian = 1;
        [ObservableProperty] private ObservableCollection<SubjectWorkload> khoiLuongMonHoc = new();
        [ObservableProperty] private int maxKhoiLuong = 1;

        /// <summary>Phần học đầu tiên của hôm nay. Null khi hôm nay trống.</summary>
        [ObservableProperty] private StudyPart? phanTiepTheo;
        [ObservableProperty] private bool coPhanConLai;
        [ObservableProperty] private string soBaiHomNay = "0 bài";
        [ObservableProperty] private string soPhutHomNay = "0 phút";
        [ObservableProperty] private string chuoiNgayHoc = string.Empty;
        [ObservableProperty] private string tomTatAnToan = string.Empty;

        /// <summary>Null khi không có bài nào trễ quá 3 ngày.</summary>
        [ObservableProperty] private string? baiTreChuaXepLich;
        [ObservableProperty] private bool coDuDoanAi;
        [ObservableProperty] private bool khongCoTop5;
        [ObservableProperty] private bool hasData;
        [ObservableProperty] private bool hasError;
        [ObservableProperty] private string emptyStateMessage = "Chưa có dữ liệu để hiển thị.";

        public ObservableCollection<StudyPart> PhanConLai { get; } = new();
        public ObservableCollection<SubjectAdvice> GoiYThichNghi { get; } = new();

        /// <summary>Vòng tròn an toàn: số bài an toàn trong Top 5, phần còn lại để trống.</summary>
        public ObservableCollection<StatusSegment> VongAnToan { get; } = new();

        public string TyLeAnToanTop5Text
        {
            get
            {
                var total = Top5Task?.Count ?? 0;
                if (total == 0) return "—";
                var safe = Top5Task!.Count(t => t.TrangThaiHienThi == TaskDisplayStatus.Safe);
                return $"{Math.Round(safe * 100.0 / total, MidpointRounding.AwayFromZero):0}%";
            }
        }

        public Action<NavigationRequest>? OnNavigate { get; set; }
        public Action<Guid>? OnOpenTask { get; set; }
        public Action? OnNewTask { get; set; }
        public Action<string>? OnNotice { get; set; }

        /// <summary>Test thay phần mở cửa sổ học.</summary>
        public StudyStarter Starter { get; }

        public DashboardViewModel(HocKy hocKy)
            : this(hocKy,
                ServiceLocator.Get<IHocKyRepository>(),
                ServiceLocator.Get<IDecisionEngine>(),
                ServiceLocator.Get<IWorkloadService>(),
                ServiceLocator.Get<IRiskAnalyzer>(),
                ServiceLocator.Get<IPipelineOrchestrator>(),
                ServiceLocator.Get<IStudyTelemetry>(),
                ServiceLocator.Get<IStreakManager>(),
                ServiceLocator.Get<IClock>())
        {
        }

        public DashboardViewModel(HocKy hocKy, IHocKyRepository hocKyRepository, IDecisionEngine decisionEngine, IWorkloadService workloadService, IRiskAnalyzer riskAnalyzer, IPipelineOrchestrator pipelineOrchestrator, IStudyTelemetry telemetry, IStreakManager streak, IClock? clock = null)
        {
            _hocKyHienTai = hocKy;
            _decisionEngine = decisionEngine;
            _workloadService = workloadService;
            _items = new TaskDashboardItemFactory(decisionEngine, riskAnalyzer);
            _pipelineOrchestrator = pipelineOrchestrator;
            _telemetry = telemetry;
            _streak = streak;
            _clock = clock ?? new SystemClock();
            Starter = new StudyStarter(hocKyRepository, _items, telemetry, _clock);
            LoadDuLieuDashboard();
        }

        /// <summary>Tính lại phần hiển thị khi sang ngày mới. Không lưu, không ghi nhận là một lần mở trang.</summary>
        public void LamMoiTheoNgay() => TinhLaiDashboard(laMotLanMo: false);

        private void ApplyAdaptations(IReadOnlyList<AdaptationSuggestion> adaptations)
        {
            GoiYThichNghi.Clear();
            foreach (var a in adaptations.Take(5))
            {
                var subject = _hocKyHienTai.DanhSachMonHoc.FirstOrDefault(m => m.MaMonHoc == a.MaMonHoc);
                if (subject != null) GoiYThichNghi.Add(new SubjectAdvice(subject.MaMonHoc, subject.TenMonHoc, NoiDungGoiY(a)));
            }
        }

        private static string NoiDungGoiY(AdaptationSuggestion a) => a.RuleKey switch
        {
            "progress_below_expected" => "Tiến độ chậm hơn dự kiến. Ưu tiên các bài còn lại của môn này.",
            "milestone_exceeded" => "Đã hoàn thành các bài. Có thể giảm tải cho môn này.",
            _ => a.Message
        };

        public void LoadDuLieuDashboard() => TinhLaiDashboard(laMotLanMo: true);

        private void TinhLaiDashboard(bool laMotLanMo)
        {
            try
            {
                HasError = false;
                EmptyStateMessage = "Chưa có dữ liệu để hiển thị.";
                if (laMotLanMo)
                    _telemetry.Track("dashboard_open", new Dictionary<string, string> { ["semester"] = _hocKyHienTai.Ten });

                var now = _clock.Now; // một mốc thời gian cho cả lần tính
                var pipelineResult = _pipelineOrchestrator.Execute(new PipelineContext
                {
                    Semester = _hocKyHienTai,
                    ReferenceTime = new DateTimeOffset(now),
                    Settings = new PipelineUserSettings
                    {
                        EnableRiskAssessment = true,
                        EnableAdaptation = true,
                        CapacityHours = _workloadService.GetCapacity()
                    }
                });

                var summary = BuildDashboardSummary(pipelineResult, now.Date);
                ApplySummary(summary);
                ApplyChartData(summary);
                ApplySchedule(summary.ScheduleDay, now.Date);
                ApplyAdaptations(pipelineResult.Adaptations);
                ApplyStreak();

                HasData = summary.TaskCounts.Sum() > 0 || summary.ScheduleDay?.Tasks.Count > 0;
                if (!HasData)
                    EmptyStateMessage = "Bạn chưa có task hoạt động. Hãy thêm task mới ở màn Môn học & Bài tập.";
            }
            catch
            {
                HasError = true;
                HasData = false;
                EmptyStateMessage = "Không thể tải dữ liệu dashboard. Hãy thử mở lại trang.";
            }
            finally
            {
                OnPropertyChanged(nameof(TyLeAnToanTop5Text));
            }
        }

        private DashboardSummary BuildDashboardSummary(PipelineExecutionResult pipelineResult, DateTime today)
        {
            var todaySchedule = pipelineResult.Schedule.FirstOrDefault(d => d.Date.Date == today);
            var riskById = pipelineResult.RiskReport.ToDictionary(r => r.TaskId);

            var topTasks = new List<TaskDashboardItem>();
            var monLabels = new List<string>();
            var taskCounts = new List<int>();
            var expectedMinutes = new List<double>();
            var actualMinutes = new List<double>();
            var statusCounts = new Dictionary<TaskDisplayStatus, int>();

            foreach (var mon in _hocKyHienTai.DanhSachMonHoc)
            {
                monLabels.Add(TruncateLabel(mon.TenMonHoc));

                int taskCount = 0;
                double expected = 0;
                double actual = 0;

                foreach (var task in mon.DanhSachTask)
                {
                    taskCount++;
                    expected += _decisionEngine.CalculateRawSuggestedMinutes(task);
                    actual += task.ThoiGianDaHoc;

                    var status = TaskStatusEvaluator.Evaluate(task, today);
                    statusCounts[status] = statusCounts.GetValueOrDefault(status) + 1;

                    if (status != TaskDisplayStatus.Done)
                    {
                        topTasks.Add(_items.Create(task, mon, status, riskById.GetValueOrDefault(task.MaTask)));
                    }
                }

                taskCounts.Add(taskCount);
                expectedMinutes.Add(expected);
                actualMinutes.Add(actual);
            }

            var top5 = topTasks.OrderByDescending(t => t.DiemUuTien).Take(5).ToList();
            return new DashboardSummary(
                top5,
                monLabels,
                taskCounts,
                expectedMinutes,
                actualMinutes,
                statusCounts,
                todaySchedule);
        }

        private void ApplySummary(DashboardSummary summary)
        {
            Top5Task.Clear();
            foreach (var item in summary.TopTasks) Top5Task.Add(item);
            KhongCoTop5 = summary.TopTasks.Count == 0;
            CoDuDoanAi = summary.TopTasks.Any(t => t.IsMLPrediction);

            int safe = summary.TopTasks.Count(t => t.TrangThaiHienThi == TaskDisplayStatus.Safe);
            TomTatAnToan = $"{safe}/{summary.TopTasks.Count} bài ưu tiên ở mức an toàn";
            VongAnToan.Clear();
            VongAnToan.Add(new StatusSegment(nameof(TaskDisplayStatus.Safe), "An toàn", safe));
            VongAnToan.Add(new StatusSegment(Controls.DonutChart.TrackKey, string.Empty, summary.TopTasks.Count - safe));
        }

        private void ApplyChartData(DashboardSummary summary)
        {
            // Status donut
            TrangThaiSegments.Clear();
            foreach (var status in ThuTuTrangThai)
                if (summary.StatusCounts.TryGetValue(status, out int count))
                    TrangThaiSegments.Add(new StatusSegment(status.ToString(), TaskStatusPresentation.Label(status), count));

            // Time progress bars - top 5 subjects by peak time
            TienDoThoiGian.Clear();
            var topTienDo = summary.SubjectLabels
                .Select((label, i) => new SubjectTimeProgress(label, summary.ExpectedMinutes[i], summary.ActualMinutes[i]))
                .OrderByDescending(x => Math.Max(x.Expected, x.Actual))
                .Take(5);
            foreach (var item in topTienDo) TienDoThoiGian.Add(item);
            MaxThoiGian = TienDoThoiGian.Count > 0
                ? TienDoThoiGian.Max(x => Math.Max(x.Expected, x.Actual))
                : 1;
            if (MaxThoiGian <= 0) MaxThoiGian = 1;

            // Workload bars - top 5 subjects by task count
            KhoiLuongMonHoc.Clear();
            var topKhoiLuong = summary.SubjectLabels
                .Select((label, i) => new SubjectWorkload(label, summary.TaskCounts[i]))
                .OrderByDescending(x => x.Count)
                .Take(5);
            foreach (var item in topKhoiLuong) KhoiLuongMonHoc.Add(item);
            MaxKhoiLuong = KhoiLuongMonHoc.Count > 0
                ? KhoiLuongMonHoc.Max(x => x.Count)
                : 1;
            if (MaxKhoiLuong <= 0) MaxKhoiLuong = 1;
        }

        private void ApplySchedule(ScheduleDay? homNay, DateTime today)
        {
            var baiTheoId = _hocKyHienTai.DanhSachMonHoc.SelectMany(m => m.DanhSachTask).ToDictionary(t => t.MaTask);
            var phan = new List<StudyPart>();
            foreach (var p in homNay?.Tasks ?? new List<ScheduledTask>())
                if (baiTheoId.TryGetValue(p.MaTask, out var bai))
                    phan.Add(new StudyPart(p.MaTask, p.TenTask, p.TenMon, p.ThoiGianHienThi, $"Hạn {bai.HanChot:dd'/'MM}",
                        TaskStatusPresentation.Label(TaskStatusEvaluator.Evaluate(bai, today))));

            PhanTiepTheo = phan.FirstOrDefault();
            PhanConLai.Clear();
            foreach (var p in phan.Skip(1)) PhanConLai.Add(p);
            CoPhanConLai = PhanConLai.Count > 0;
            SoBaiHomNay = $"{phan.Select(p => p.TaskId).Distinct().Count()} bài";
            SoPhutHomNay = $"{homNay?.TotalMinutes ?? 0} phút";

            int tre = baiTheoId.Values.Count(t => TaskStatusEvaluator.IsTooLateToSchedule(t, today));
            BaiTreChuaXepLich = tre == 0 ? null : $"{tre} bài trễ quá 3 ngày chưa được xếp lịch";
        }

        private void ApplyStreak() => ChuoiNgayHoc = $"Chuỗi {_streak.GetCurrentStreak().StreakCount} ngày học";

        private static string TruncateLabel(string label)
        {
            return label.Length > 15 ? label[..12] + "..." : label;
        }

        /// <summary>Học ngay. Chỉ dùng ID: tên có thể trùng và có thể kèm "(Phần n)".</summary>
        [RelayCommand]
        private async Task HocNgay(Guid maTask)
        {
            bool daMo;
            try
            {
                daMo = await Starter.StartAsync(_hocKyHienTai, maTask);
            }
            finally
            {
                LamMoiTheoNgay();
            }
            if (!daMo) BaoLichCu();
        }

        [RelayCommand]
        private void XemChiTiet(Guid maTask)
        {
            if (TimMon(maTask) != null) OnOpenTask?.Invoke(maTask);
            else
            {
                LamMoiTheoNgay();
                BaoLichCu();
            }
        }

        [RelayCommand]
        private void DiToiTask(Guid maTask)
        {
            var mon = TimMon(maTask);
            if (mon == null) return;
            _telemetry.Track("dashboard_click_goto_task", new Dictionary<string, string>
            {
                ["task"] = mon.DanhSachTask.First(t => t.MaTask == maTask).TenTask
            });
            OnNavigate?.Invoke(new NavigationRequest(AppPage.Tasks, mon.MaMonHoc, maTask));
        }

        private MonHoc? TimMon(Guid maTask) => _hocKyHienTai.DanhSachMonHoc.FirstOrDefault(m => m.DanhSachTask.Any(t => t.MaTask == maTask));

        private void BaoLichCu() => OnNotice?.Invoke("Bài này đã thay đổi. Lịch vừa được cập nhật.");

        [RelayCommand] private void ThemBai() => OnNewTask?.Invoke();
        [RelayCommand] private void XemLich() => OnNavigate?.Invoke(new NavigationRequest(AppPage.Workload));
        [RelayCommand] private void XemTatCa() => OnNavigate?.Invoke(new NavigationRequest(AppPage.Tasks, Filter: TaskFilter.Open));
        [RelayCommand] private void XemQuaHan() => OnNavigate?.Invoke(new NavigationRequest(AppPage.Tasks, Filter: TaskFilter.Overdue));
        [RelayCommand] private void MoMon(Guid maMon) => OnNavigate?.Invoke(new NavigationRequest(AppPage.Tasks, maMon));
        [RelayCommand] private void ThuLai() => LamMoiTheoNgay();

        private sealed record DashboardSummary(
            IReadOnlyList<TaskDashboardItem> TopTasks,
            IReadOnlyList<string> SubjectLabels,
            IReadOnlyList<int> TaskCounts,
            IReadOnlyList<double> ExpectedMinutes,
            IReadOnlyList<double> ActualMinutes,
            IReadOnlyDictionary<TaskDisplayStatus, int> StatusCounts,
            ScheduleDay? ScheduleDay);
    }
}
