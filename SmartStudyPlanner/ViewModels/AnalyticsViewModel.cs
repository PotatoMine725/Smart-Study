using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Analytics;
using SmartStudyPlanner.Services.Analytics.Models;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.Services.Telemetry;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SmartStudyPlanner.ViewModels
{
    public sealed record RangeOption(int Days)
    {
        public override string ToString() => $"{Days} ngày qua";
    }

    /// <summary>Một cột trong biểu đồ phút học. <paramref name="Percent"/> so với ngày học nhiều nhất.</summary>
    public sealed record StudyDay(int Minutes, double Percent, string Tooltip);

    /// <summary>Tiến độ của một môn. Phút học chỉ tính trong khoảng thời gian đang chọn.</summary>
    public sealed record SubjectProgress(Guid SubjectId, string Name, double Percent, string Done, string Minutes);

    /// <summary>
    /// Hai vùng: Theo môn (theo bộ chọn môn) và Toàn học kỳ (không theo bộ chọn môn). Khoảng thời gian
    /// áp dụng cho cả hai.
    /// </summary>
    public partial class AnalyticsViewModel : ObservableObject
    {
        private readonly HocKy _hocKy;
        private readonly IStudyLogRepository _studyLogRepository;
        private readonly IStudyAnalytics _analytics;
        private readonly IStudyTelemetry _telemetry;
        private readonly IStreakManager? _streak;
        private readonly IClock _clock;
        private List<StudyLog> _allLogs = new();
        private int _loadVersion;
        private Guid? _monUuTien;

        // Trạng thái của cả trang. Tối đa một cái đúng tại một thời điểm.
        [ObservableProperty] private bool isLoading;
        [ObservableProperty] private bool hasError;
        [ObservableProperty] private bool hasNoHistory;
        [ObservableProperty] private bool hasContent;

        public IReadOnlyList<RangeOption> RangeOptions { get; } = new[] { new RangeOption(7), new RangeOption(30), new RangeOption(90) };

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanWidenRange))]
        private int selectedRangeDays = 30;

        public bool CanWidenRange => SelectedRangeDays < 90;

        // ---- Theo môn ----
        [ObservableProperty] private IReadOnlyList<string> subjectOptions = Array.Empty<string>();
        [ObservableProperty] private string? selectedSubject;
        [ObservableProperty] private SubjectProgress? subject;
        [ObservableProperty] private bool subjectHasData;
        [ObservableProperty] private IReadOnlyList<StudyDay> subjectDays = Array.Empty<StudyDay>();
        [ObservableProperty] private string subjectDaysCaption = string.Empty;
        [ObservableProperty] private string rangeStartLabel = string.Empty;
        [ObservableProperty] private string subjectEmptyMessage = string.Empty;

        // ---- Toàn học kỳ ----
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(SemesterIsEmpty))]
        private bool semesterHasData;

        public bool SemesterIsEmpty => !SemesterHasData;
        [ObservableProperty] private string semesterEmptyMessage = string.Empty;
        [ObservableProperty] private string weeklyNarrative = string.Empty;
        [ObservableProperty] private string rangeSummary = string.Empty;
        [ObservableProperty] private int productivityValue;
        [ObservableProperty] private string productivityLabel = string.Empty;
        [ObservableProperty] private string recommendedNextAction = string.Empty;
        [ObservableProperty] private IReadOnlyList<HeatCell> heatmapCells = Array.Empty<HeatCell>();
        [ObservableProperty] private string heatmapCaption = string.Empty;
        [ObservableProperty] private IReadOnlyList<SubjectProgress> subjects = Array.Empty<SubjectProgress>();

        public Action<NavigationRequest>? OnNavigate { get; set; }

        public AnalyticsViewModel(HocKy hocKy)
            : this(hocKy, ServiceLocator.Get<IStudyLogRepository>(), ServiceLocator.Get<IStudyAnalytics>(), ServiceLocator.Get<IStudyTelemetry>(),
                ServiceLocator.Get<IStreakManager>(), ServiceLocator.Get<IClock>()) { }

        /// <param name="streak">Null: không có chuỗi ngày học, không chạm đĩa.</param>
        public AnalyticsViewModel(HocKy hocKy, IStudyLogRepository studyLogRepository, IStudyAnalytics analytics, IStudyTelemetry telemetry,
            IStreakManager? streak = null, IClock? clock = null)
        {
            _hocKy = hocKy;
            _studyLogRepository = studyLogRepository;
            _analytics = analytics;
            _telemetry = telemetry;
            _streak = streak;
            _clock = clock ?? new SystemClock();
        }

        /// <summary>Tải lại nhật ký. Khi nhiều lần tải chồng nhau, chỉ lần gọi sau cùng được ghi kết quả.</summary>
        [RelayCommand(AllowConcurrentExecutions = true)]
        public async Task LoadAsync()
        {
            int version = ++_loadVersion;
            // Tải lại ngầm thì giữ nội dung đang xem, không nháy sang trạng thái đang tải.
            IsLoading = !HasContent;
            HasError = false;
            HasNoHistory = false;
            try
            {
                var logs = await _studyLogRepository.GetForHocKyAsync(_hocKy);
                if (version != _loadVersion) return;
                _allLogs = logs;
                Rebuild();
                HasNoHistory = _allLogs.Count == 0;
                HasContent = !HasNoHistory;
            }
            catch (Exception)
            {
                if (version != _loadVersion) return;
                HasError = true;
                HasContent = false;
            }
            finally
            {
                if (version == _loadVersion) IsLoading = false;
            }
            if (HasContent) _telemetry.Track("analytics_open", new Dictionary<string, string> { ["semester"] = _hocKy.Ten });
        }

        partial void OnSelectedRangeDaysChanged(int value)
        {
            Rebuild();
            TrackFilter();
        }

        partial void OnSelectedSubjectChanged(string? value)
        {
            if (_rebuilding) return;
            BuildSubjectZone();
            TrackFilter();
        }

        private bool _rebuilding;

        private DateTime Today => _clock.Now.Date;
        private DateTime RangeStart => Today.AddDays(1 - SelectedRangeDays);
        private IEnumerable<StudyLog> LogsInRange => _allLogs.Where(l => l.NgayHoc.Date >= RangeStart && l.NgayHoc.Date <= Today);

        // Hai môn cùng tên (khác hoa thường, thừa khoảng trắng) được gộp làm một, như ComputeSubjectInsights.
        private HashSet<Guid> TaskIdsOf(string? subjectName) => _hocKy.DanhSachMonHoc
            .Where(m => MonHocIdentity.NameComparer.Instance.Equals(m.TenMonHoc, subjectName))
            .SelectMany(m => m.DanhSachTask).Select(t => t.MaTask).ToHashSet();

        private void Rebuild()
        {
            _rebuilding = true;
            try
            {
                var names = _hocKy.DanhSachMonHoc.Select(m => m.TenMonHoc).Distinct(MonHocIdentity.NameComparer.Instance).OrderBy(x => x).ToList();
                var keep = SelectedSubject;
                if (!names.SequenceEqual(SubjectOptions)) SubjectOptions = names;
                SelectedSubject = names.FirstOrDefault(n => MonHocIdentity.NameComparer.Instance.Equals(n, keep))
                    ?? names.OrderByDescending(n => { var ids = TaskIdsOf(n); return LogsInRange.Where(l => ids.Contains(l.MaTask)).Sum(l => l.SoPhutHoc); }).FirstOrDefault();
            }
            finally
            {
                _rebuilding = false;
            }
            BuildSemesterZone();
            BuildSubjectZone();
        }

        private void BuildSubjectZone()
        {
            var ids = TaskIdsOf(SelectedSubject);
            var logs = LogsInRange.Where(l => ids.Contains(l.MaTask)).ToList();
            Subject = Subjects.FirstOrDefault(s => MonHocIdentity.NameComparer.Instance.Equals(s.Name, SelectedSubject));
            SubjectHasData = logs.Count > 0;
            SubjectEmptyMessage = $"Môn này chưa có phiên học nào trong {SelectedRangeDays} ngày qua";
            RangeStartLabel = $"{RangeStart:dd'/'MM}";
            if (!SubjectHasData)
            {
                SubjectDays = Array.Empty<StudyDay>();
                SubjectDaysCaption = string.Empty;
                return;
            }

            var byDate = logs.GroupBy(l => l.NgayHoc.Date).ToDictionary(g => g.Key, g => g.Sum(l => l.SoPhutHoc));
            int max = byDate.Values.Max();
            SubjectDays = Enumerable.Range(0, SelectedRangeDays).Select(i =>
            {
                var date = RangeStart.AddDays(i);
                int minutes = byDate.GetValueOrDefault(date);
                return new StudyDay(minutes, max == 0 ? 0 : 100.0 * minutes / max, $"{date:dd'/'MM'/'yyyy}: {minutes} phút");
            }).ToList();
            SubjectDaysCaption = $"{SelectedRangeDays} ngày qua · {byDate.Values.Sum()} phút · ngày nhiều nhất {max} phút";
        }

        private void BuildSemesterZone()
        {
            var logs = LogsInRange.ToList();
            var insights = _analytics.ComputeSubjectInsights(_hocKy, logs);
            Subjects = insights.Select(i =>
            {
                var ids = TaskIdsOf(i.SubjectName);
                // Tự cộng từ nhật ký: TotalStudyMinutes của insight lấy cả số phút ngoài khoảng đang chọn khi bài không có nhật ký.
                int minutes = logs.Where(l => ids.Contains(l.MaTask)).Sum(l => l.SoPhutHoc);
                return new SubjectProgress(_hocKy.DanhSachMonHoc.First(m => MonHocIdentity.NameComparer.Instance.Equals(m.TenMonHoc, i.SubjectName)).MaMonHoc,
                    i.SubjectName, 100 * i.CompletionRate, $"{i.CompletedTaskCount}/{i.TotalTaskCount} bài đã xong", $"{minutes} phút");
            }).ToList();

            SemesterHasData = logs.Count > 0;
            SemesterEmptyMessage = $"Chưa có phiên học nào trong {SelectedRangeDays} ngày qua";
            if (!SemesterHasData)
            {
                WeeklyNarrative = RangeSummary = RecommendedNextAction = ProductivityLabel = HeatmapCaption = string.Empty;
                ProductivityValue = 0;
                HeatmapCells = Array.Empty<HeatCell>();
                _monUuTien = null;
                return;
            }

            BuildNarrative(logs);
            BuildProductivity(logs, insights);
            BuildNextAction(insights);
            BuildHeatmap(logs);
        }

        private void BuildNarrative(List<StudyLog> logs)
        {
            // So với tuần trước luôn lấy từ toàn bộ nhật ký, kể cả khi bộ lọc chỉ có 7 ngày.
            int Minutes(int from, int to) => _allLogs.Where(l => l.NgayHoc.Date >= Today.AddDays(from) && l.NgayHoc.Date <= Today.AddDays(to)).Sum(l => l.SoPhutHoc);
            int current = Minutes(-6, 0), delta = current - Minutes(-13, -7);
            var trend = delta == 0 ? "bằng" : delta > 0 ? $"nhiều hơn {delta} phút so với" : $"ít hơn {-delta} phút so với";
            WeeklyNarrative = $"7 ngày qua bạn học {current} phút, {trend} 7 ngày trước đó.";
            RangeSummary = $"{SelectedRangeDays} ngày qua: {logs.Sum(l => l.SoPhutHoc)} phút trong {logs.Count} phiên.";
        }

        private void BuildProductivity(List<StudyLog> logs, List<SubjectInsight> insights)
        {
            int total = insights.Sum(x => x.TotalTaskCount);
            double completion = total == 0 ? 0 : (double)insights.Sum(x => x.CompletedTaskCount) / total;
            double efficiency = logs.Count(l => l.DaHoanThanh) / (double)logs.Count;
            var score = _analytics.ComputeProductivityScore(completion, _streak?.GetCurrentStreak().StreakCount ?? 0, efficiency);
            ProductivityValue = score.Value;
            // Nhãn thấp nhất của ProductivityScore là "Chưa có dữ liệu", không đúng khi đã có phiên học.
            ProductivityLabel = score.Value < 30 ? "Cần cải thiện" : score.Label;
        }

        private void BuildNextAction(List<SubjectInsight> insights)
        {
            var weakest = insights.Where(i => i.CompletedTaskCount < i.TotalTaskCount)
                .OrderBy(i => i.CompletionRate).ThenByDescending(i => i.TotalTaskCount).FirstOrDefault();
            _monUuTien = Subjects.FirstOrDefault(s => s.Name == weakest?.SubjectName)?.SubjectId;
            RecommendedNextAction = weakest == null
                ? "Bạn đã hoàn thành hết bài tập."
                : $"Ưu tiên {weakest.SubjectName}: còn {weakest.TotalTaskCount - weakest.CompletedTaskCount} bài chưa xong";
            XemMonUuTienCommand.NotifyCanExecuteChanged();
        }

        private void BuildHeatmap(List<StudyLog> logs)
        {
            var byDate = logs.GroupBy(l => l.NgayHoc.Date).ToDictionary(g => g.Key, g => g.Sum(l => l.SoPhutHoc));
            // Bắt đầu từ thứ Hai, 51 tuần trước tuần này.
            var start = Today.AddDays(-((int)Today.DayOfWeek + 6) % 7 - 51 * 7);

            // UniformGrid điền theo hàng: hàng 0 là mọi thứ Hai, hàng 1 là mọi thứ Ba...
            HeatmapCells = Enumerable.Range(0, 7 * 52).Select(i =>
            {
                var date = start.AddDays(i % 52 * 7 + i / 52);
                int minutes = byDate.GetValueOrDefault(date);
                return new HeatCell(date, minutes, minutes switch { 0 => 0, <= 30 => 1, <= 60 => 2, <= 120 => 3, _ => 4 });
            }).ToList();
            HeatmapCaption = $"52 tuần, mỗi ô là một ngày. Chỉ tô các ngày có phiên học trong {SelectedRangeDays} ngày qua.";
        }

        private void TrackFilter() => _telemetry.Track("analytics_filter_changed", new Dictionary<string, string>
        {
            ["range_days"] = SelectedRangeDays.ToString(),
            ["subject"] = SelectedSubject ?? string.Empty
        });

        [RelayCommand] private void Xem90Ngay() => SelectedRangeDays = 90;
        [RelayCommand] private void VeDashboard() => OnNavigate?.Invoke(new NavigationRequest(AppPage.Dashboard));
        [RelayCommand] private void MoMon(Guid subjectId) => OnNavigate?.Invoke(new NavigationRequest(AppPage.Tasks, subjectId));

        [RelayCommand(CanExecute = nameof(CoMonUuTien))]
        private void XemMonUuTien() => MoMon(_monUuTien!.Value);
        private bool CoMonUuTien() => _monUuTien != null;
    }
}
