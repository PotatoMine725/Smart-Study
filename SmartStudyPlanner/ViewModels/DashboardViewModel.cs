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
using System.Windows;

namespace SmartStudyPlanner.ViewModels
{
    public partial class DashboardViewModel : ObservableObject
    {
        private readonly IHocKyRepository _hocKyRepository;
        private readonly IDecisionEngine _decisionEngine;
        private readonly IWorkloadService _workloadService;
        private readonly IRiskAnalyzer _riskAnalyzer;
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

        [ObservableProperty] private string tieuDe;
        [ObservableProperty] private string thongKe;
        [ObservableProperty] private ObservableCollection<TaskDashboardItem> top5Task = new();
        [ObservableProperty] private ObservableCollection<StatusSegment> trangThaiSegments = new();
        [ObservableProperty] private ObservableCollection<SubjectTimeProgress> tienDoThoiGian = new();
        [ObservableProperty] private double maxThoiGian = 1;
        [ObservableProperty] private ObservableCollection<SubjectWorkload> khoiLuongMonHoc = new();
        [ObservableProperty] private int maxKhoiLuong = 1;
        [ObservableProperty] private string chuoiStreak;
        [ObservableProperty] private ObservableCollection<ScheduledTask> lichHocHomNay = new();
        [ObservableProperty] private string tieuDeLichHomNay;
        [ObservableProperty] private ObservableCollection<AdaptationSuggestion> adaptationItems = new();
        [ObservableProperty] private bool isLoading;
        [ObservableProperty] private bool hasData;
        [ObservableProperty] private bool hasError;
        [ObservableProperty] private string emptyStateMessage = "Chưa có dữ liệu để hiển thị.";

        public int SoTaskHomNay => LichHocHomNay?.Count ?? 0;

        public bool HasAdaptations => AdaptationItems.Count > 0;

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

        public Action<HocKy> OnNavigateToMonHoc { get; set; }
        public Action<HocKy, MonHoc> OnNavigateToTask { get; set; }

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
            _hocKyRepository = hocKyRepository;
            _decisionEngine = decisionEngine;
            _workloadService = workloadService;
            _riskAnalyzer = riskAnalyzer;
            _pipelineOrchestrator = pipelineOrchestrator;
            _telemetry = telemetry;
            _streak = streak;
            _clock = clock ?? new SystemClock();
            LoadDuLieuDashboard();
        }

        /// <summary>Tính lại phần hiển thị khi sang ngày mới. Không lưu, không ghi nhận là một lần mở trang.</summary>
        public void LamMoiTheoNgay() => TinhLaiDashboard(laMotLanMo: false);

        private void ApplyAdaptations(IReadOnlyList<AdaptationSuggestion> adaptations)
        {
            AdaptationItems.Clear();
            foreach (var a in adaptations.Take(5)) AdaptationItems.Add(a);
        }

        public void LoadDuLieuDashboard() => TinhLaiDashboard(laMotLanMo: true);

        private void TinhLaiDashboard(bool laMotLanMo)
        {
            try
            {
                IsLoading = true;
                HasError = false;
                EmptyStateMessage = "Chưa có dữ liệu để hiển thị.";
                TieuDe = $"TỔNG QUAN - {_hocKyHienTai.Ten.ToUpper()}";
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
                ApplySchedule(summary.ScheduleDay);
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
                IsLoading = false;
                OnPropertyChanged(nameof(SoTaskHomNay));
                OnPropertyChanged(nameof(TyLeAnToanTop5Text));
                OnPropertyChanged(nameof(HasAdaptations));
            }
        }

        private DashboardSummary BuildDashboardSummary(PipelineExecutionResult pipelineResult, DateTime today)
        {
            var todaySchedule = pipelineResult.Schedule.FirstOrDefault();
            var riskById = pipelineResult.RiskReport.ToDictionary(r => r.TaskId);

            int tongSoMon = _hocKyHienTai.DanhSachMonHoc.Count;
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
                        var risk = riskById.TryGetValue(task.MaTask, out var cached)
                            ? cached
                            : _riskAnalyzer.Assess(task, mon); // fallback: pipeline was skipped
                        var prediction = _decisionEngine.PredictStudyMinutes(task, mon);
                        bool isMl = prediction.IsMLPrediction;
                        topTasks.Add(new TaskDashboardItem
                        {
                            TenMonHoc = mon.TenMonHoc,
                            TenTask = task.TenTask,
                            HanChot = task.HanChot,
                            DiemUuTien = task.DiemUuTien,
                            MucDoCanhBao = TaskStatusPresentation.Label(status),
                            TrangThaiHienThi = status,
                            ThoiGianGoiY = isMl ? $"{prediction.Minutes} phút" : _decisionEngine.SuggestStudyTime(task),
                            TaskGoc = task,
                            MonHocGoc = mon,
                            IsMLPrediction = isMl,
                            // DFD-9a: log what was predicted, on BOTH branches. On the rejected branch
                            // (confidence < 0.6) the predictor returns the formula estimate with
                            // IsMLPrediction=false — that population is exactly the one needed to tell
                            // whether the threshold sits in the right place, so it must not be dropped.
                            PredictedMinutes = prediction.Minutes,
                            Confidence = prediction.Confidence,
                            MucDoRuiRo = risk.DisplayLabel,
                            RiskScore = risk.Score
                        });
                    }
                }

                taskCounts.Add(taskCount);
                expectedMinutes.Add(expected);
                actualMinutes.Add(actual);
            }

            var top5 = topTasks.OrderByDescending(t => t.DiemUuTien).Take(5).ToList();
            return new DashboardSummary(
                tongSoMon,
                topTasks.Count,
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
            ThongKe = $"Bạn đang quản lý {summary.TotalSubjects} môn học và có {summary.TotalOpenTasks} deadline chưa hoàn thành.";
            Top5Task.Clear();
            foreach (var item in summary.TopTasks) Top5Task.Add(item);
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

        private void ApplySchedule(ScheduleDay? todaySchedule)
        {
            LichHocHomNay.Clear();
            if (todaySchedule?.Tasks.Count > 0)
            {
                foreach (var task in todaySchedule.Tasks) LichHocHomNay.Add(task);
                TieuDeLichHomNay = $"🎯 KẾ HOẠCH HỌC TẬP HÔM NAY ({todaySchedule.TotalMinutes} phút)";
            }
            else
            {
                TieuDeLichHomNay = "🎯 KẾ HOẠCH HỌC TẬP HÔM NAY (Không có lịch học tự động hôm nay)";
            }
        }

        private void ApplyStreak()
        {
            var dataStreak = _streak.GetCurrentStreak();
            ChuoiStreak = $"🔥 {dataStreak.StreakCount} Ngày";
        }

        private static string TruncateLabel(string label)
        {
            return label.Length > 15 ? label[..12] + "..." : label;
        }

        [RelayCommand]
        private void MoQuanLyMonHoc() => OnNavigateToMonHoc?.Invoke(_hocKyHienTai);

        [RelayCommand]
        private async Task LuuDuLieu()
        {
            _telemetry.Track("dashboard_click_save");
            await _hocKyRepository.LuuHocKyAsync(_hocKyHienTai);
            System.Windows.MessageBox.Show("Đã lưu tiến trình thành công!", "Save Game", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        [RelayCommand]
        private void DiToiTask(TaskDashboardItem taskDuocChon)
        {
            if (taskDuocChon == null) return;
            _telemetry.Track("dashboard_click_goto_task", new Dictionary<string, string> { ["task"] = taskDuocChon.TenTask });
            MonHoc? monHocCanTim = _hocKyHienTai.DanhSachMonHoc.FirstOrDefault(m => m.TenMonHoc == taskDuocChon.TenMonHoc);
            if (monHocCanTim != null) OnNavigateToTask?.Invoke(_hocKyHienTai, monHocCanTim);
        }

        [RelayCommand]
        private async Task MoFocusMode(TaskDashboardItem taskDuocChon)
        {
            if (taskDuocChon == null) return;
            _telemetry.Track("focus_start", new Dictionary<string, string> { ["task"] = taskDuocChon.TenTask });
            var focusWin = new Views.FocusWindow(taskDuocChon);
            focusWin.ShowDialog();
            await _hocKyRepository.LuuHocKyAsync(_hocKyHienTai);
            LoadDuLieuDashboard();
        }

        [RelayCommand]
        private void ToggleTheme() => Services.ThemeManager.ToggleTheme();

        private sealed record DashboardSummary(
            int TotalSubjects,
            int TotalOpenTasks,
            IReadOnlyList<TaskDashboardItem> TopTasks,
            IReadOnlyList<string> SubjectLabels,
            IReadOnlyList<int> TaskCounts,
            IReadOnlyList<double> ExpectedMinutes,
            IReadOnlyList<double> ActualMinutes,
            IReadOnlyDictionary<TaskDisplayStatus, int> StatusCounts,
            ScheduleDay? ScheduleDay);
    }
}
