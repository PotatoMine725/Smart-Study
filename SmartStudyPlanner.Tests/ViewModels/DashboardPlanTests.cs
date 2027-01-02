using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SmartStudyPlanner.Core.ML.Contracts;
using SmartStudyPlanner.Core.Risk.Contracts;
using SmartStudyPlanner.Core.Risk.Models;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Models.Telemetry;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.ML;
using SmartStudyPlanner.Services.Pipeline;
using SmartStudyPlanner.Services.Pipeline.Stages;
using SmartStudyPlanner.Services.Telemetry;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Tests.TestDoubles;
using SmartStudyPlanner.ViewModels;
using Xunit;

namespace SmartStudyPlanner.Tests.ViewModels
{
    /// <summary>S08: today's plan on the Dashboard, and starting a session from it by task ID.</summary>
    public class DashboardPlanTests
    {
        private static readonly DateTime Today = new(2026, 12, 29);

        private readonly FakeClock _clock = new(2026, 12, 29);
        private readonly FakeHocKyRepository _repo = new();
        private readonly Pipeline _pipeline = new();
        private readonly HocKy _semester = new("HK1", Today);
        private readonly MonHoc _a;
        private readonly MonHoc _b;
        private readonly List<string> _notices = new();
        private readonly List<NavigationRequest> _opened = new();
        private readonly List<TaskDashboardItem> _sessions = new();

        public DashboardPlanTests()
        {
            _a = Subject("Môn A");
            _b = Subject("Môn B");
        }

        private MonHoc Subject(string name)
        {
            var m = new MonHoc(name, 3) { MaHocKy = _semester.MaHocKy };
            _semester.DanhSachMonHoc.Add(m);
            return m;
        }

        private static StudyTask Add(MonHoc m, string name, int due, double score = 50, bool done = false)
        {
            var t = new StudyTask(name, Today.AddDays(due), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = m.MaMonHoc,
                DiemUuTien = score,
                TrangThai = done ? StudyTaskStatus.HoanThanh : StudyTaskStatus.ChuaLam
            };
            m.DanhSachTask.Add(t);
            return t;
        }

        private void Plan(int day, params (StudyTask Task, string Name, int Minutes)[] parts)
            => _pipeline.Schedule.Add(new ScheduleDay
            {
                Date = Today.AddDays(day),
                TotalMinutes = parts.Sum(p => p.Minutes),
                Tasks = parts.Select(p => new ScheduledTask { MaTask = p.Task.MaTask, TenTask = p.Name, TenMon = "Môn", SoPhut = p.Minutes }).ToList()
            });

        private DashboardViewModel Open()
        {
            var vm = new DashboardViewModel(_semester, _repo, new Engine(), new Workload(), new Risk(), _pipeline, new Telemetry(), new Streak(), _clock)
            {
                OnNavigate = _opened.Add,
                OnNotice = _notices.Add
            };
            vm.Starter.ShowSession = _sessions.Add;
            return vm;
        }

        [Fact]
        public void TodaysParts_FirstIsNext_RestFollow_TasksAreCountedOnce()
        {
            var x = Add(_a, "X", 1);
            var y = Add(_b, "Y", -1);
            Plan(0, (x, "X (Phần 1)", 60), (y, "Y", 30), (x, "X (Phần 2)", 20));
            Plan(1, (y, "Y ngày mai", 45));
            var vm = Open();

            Assert.Equal((x.MaTask, "X (Phần 1)", "60 phút", "Hạn 30/12"), (vm.PhanTiepTheo!.TaskId, vm.PhanTiepTheo.Title, vm.PhanTiepTheo.Minutes, vm.PhanTiepTheo.Due));
            Assert.Equal(new[] { "Y", "X (Phần 2)" }, vm.PhanConLai.Select(p => p.Title));
            Assert.Equal("Quá hạn", vm.PhanConLai[0].Status);
            Assert.Equal(("2 bài", "110 phút"), (vm.SoBaiHomNay, vm.SoPhutHomNay));
        }

        /// <summary>Tên cắt ngắn làm hai môn trông như một và đổi màu môn, vì màu tính từ tên.</summary>
        [Fact]
        public void Charts_KeepTheFullSubjectName()
        {
            const string x = "Lập trình ứng dụng web", y = "Lập trình ứng dụng di động";
            Add(Subject(x), "1", 5);
            Add(Subject(y), "2", 5);
            var vm = Open();
            Assert.Contains(x, vm.KhoiLuongMonHoc.Select(m => m.Subject));
            Assert.Contains(y, vm.TienDoThoiGian.Select(m => m.Subject));
        }

        [Fact]
        public void ScheduleStartingTomorrow_IsNotShownAsToday()
        {
            Plan(1, (Add(_a, "X", 3), "X", 60));
            var vm = Open();
            Assert.Null(vm.PhanTiepTheo);
            Assert.Equal("0 phút", vm.SoPhutHomNay);
        }

        [Fact]
        public async Task StudyNow_SameNames_StartsTheTaskWithThatId_AndSaves()
        {
            Add(_a, "Trùng tên", 5);
            var second = Add(_a, "Trùng tên", 5);
            Plan(0, (second, "Trùng tên", 30));
            var vm = Open();
            await vm.HocNgayCommand.ExecuteAsync(vm.PhanTiepTheo!.TaskId);
            Assert.Same(second, Assert.Single(_sessions).TaskGoc);
            Assert.Single(_repo.SavedHocKys);
        }

        [Fact]
        public async Task StudyNow_OutsideTop5_StillLogsThePrediction()
        {
            for (int i = 0; i < 5; i++) Add(_a, "Gấp " + i, 1, 90);
            var low = Add(_b, "Ngoài Top 5", 20, 1);
            Plan(0, (low, "Ngoài Top 5", 30));
            var vm = Open();
            Assert.DoesNotContain(vm.Top5Task, t => t.TaskGoc == low);

            await vm.HocNgayCommand.ExecuteAsync(low.MaTask);
            var log = new OutcomeLog();
            var focus = new FocusViewModel(Assert.Single(_sessions), new FakeStudyLogRepository(), new Telemetry(), log);
            focus.SimulateStudySeconds(120);
            await focus.HoanThanhCommand.ExecuteAsync(null);

            var row = Assert.Single(log.Rows);
            Assert.Equal((low.MaTask, 77, true, 0.9f), (row.MaTask, row.PredictedMinutes, row.WasMlPrediction, row.Confidence));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task StudyNow_TaskGoneOrDone_RefreshesAndSaysSo(bool removed)
        {
            var x = Add(_a, "X", 1);
            Plan(0, (x, "X", 30));
            var vm = Open();
            var id = vm.PhanTiepTheo!.TaskId;
            _pipeline.Schedule.Clear();
            if (removed) _a.DanhSachTask.Remove(x);
            else x.TrangThai = StudyTaskStatus.HoanThanh;

            await vm.HocNgayCommand.ExecuteAsync(id);
            Assert.Empty(_sessions);
            Assert.Empty(_repo.SavedHocKys);
            Assert.Single(_notices);
            Assert.Null(vm.PhanTiepTheo);
        }

        [Fact]
        public void LateTasks_MoreThanThreeDays_AreCounted_DoneOnesAreNot()
        {
            Add(_a, "3 ngày", -3);
            Assert.Null(Open().BaiTreChuaXepLich);

            Add(_a, "4 ngày", -4);
            Add(_b, "Xong", -30, done: true);
            var vm = Open();
            Assert.Equal("1 bài trễ quá 3 ngày chưa được xếp lịch", vm.BaiTreChuaXepLich);
            vm.XemQuaHanCommand.Execute(null);
            Assert.Equal(new NavigationRequest(AppPage.Tasks, Filter: TaskFilter.Overdue), Assert.Single(_opened));
        }

        [Fact]
        public void GoTo_OpensTheSubjectAtThatTask()
        {
            var x = Add(_b, "X", 1);
            Open().DiToiTaskCommand.Execute(x.MaTask);
            Assert.Equal(new NavigationRequest(AppPage.Tasks, _b.MaMonHoc, x.MaTask), Assert.Single(_opened));
        }

        [Fact]
        public void Advice_LeadsToItsSubject()
        {
            Add(_b, "Xong", 1, done: true);
            new AdaptStage().Execute(_pipeline.Context = new PipelineContext { Semester = _semester, ReferenceTime = new DateTimeOffset(Today) });
            var vm = Open();
            var advice = Assert.Single(vm.GoiYThichNghi);
            Assert.Equal(("Môn B", "Đã hoàn thành các bài. Có thể giảm tải cho môn này."), (advice.Subject, advice.Text));
            vm.MoMonCommand.Execute(advice.SubjectId);
            Assert.Equal(_b.MaMonHoc, Assert.Single(_opened).SubjectId);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FocusSession_RunsAtOnce_OnlyWhenAsked(bool autoStart)
        {
            var x = Add(_a, "X", 1);
            var item = new TaskDashboardItemFactory(new Engine(), new Risk()).Create(x, _a, TaskDisplayStatus.Safe);
            var vm = new FocusViewModel(item, new FakeStudyLogRepository(), new Telemetry(), new OutcomeLog(), new Streak(), autoStart: autoStart);
            Assert.Equal(autoStart, vm.DangChay);
            vm.TamDungTiepTucCommand.Execute(null);
            Assert.Equal(!autoStart, vm.DangChay);
            if (vm.DangChay) vm.TamDungTiepTucCommand.Execute(null);
        }

        // ---- stubs ----

        private sealed class Pipeline : IPipelineOrchestrator
        {
            public List<ScheduleDay> Schedule { get; } = new();
            public PipelineContext? Context { get; set; }
            public PipelineExecutionResult Execute(PipelineContext context) => new()
            {
                Status = PipelineStatus.Completed,
                Schedule = Schedule.ToList(),
                Adaptations = Context?.Adaptations.ToList() ?? new List<AdaptationSuggestion>()
            };
        }

        private sealed class Engine : IDecisionEngine
        {
            public WeightConfig Config { get; } = new();
            public double CalculatePriority(StudyTask task, MonHoc monHoc) => task.DiemUuTien;
            public int CalculateRawSuggestedMinutes(StudyTask task) => 60;
            public string SuggestStudyTime(StudyTask task) => "60 phút";
            public StudyTimePredictionResult PredictStudyMinutes(StudyTask task, MonHoc monHoc) => new(77, true, 0.9f);
            public Task<WeightConfigSuggestion?> SuggestWeightConfigAsync(CancellationToken ct = default) => Task.FromResult<WeightConfigSuggestion?>(null);
        }

        private sealed class Risk : IRiskAnalyzer
        {
            public RiskAssessment Assess(StudyTask task, MonHoc mon) => new() { TaskId = task.MaTask, Score = 0.1, Level = RiskLevel.Low };
        }

        private sealed class Workload : IWorkloadService
        {
            public double GetCapacity() => 3;
            public void SaveCapacity(double capacity) { }
            public List<ScheduleDay> GenerateSchedule(HocKy hocKy, double capacityHours) => new();
        }

        private sealed class Telemetry : IStudyTelemetry
        {
            public void Track(string eventName, IDictionary<string, string>? properties = null) { }
        }

        private sealed class Streak : IStreakManager
        {
            public UserStreakData GetCurrentStreak() => new() { StreakCount = 2 };
            public void UpdateStreak() { }
        }

        private sealed class OutcomeLog : IStudyTimeOutcomeLogRepository
        {
            public List<StudyTimeOutcomeLog> Rows { get; } = new();
            public Task AddAsync(StudyTimeOutcomeLog entry, CancellationToken ct = default) { Rows.Add(entry); return Task.CompletedTask; }
            public Task<IReadOnlyList<StudyTimeOutcomeLog>> GetAllAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<StudyTimeOutcomeLog>>(Rows);
            public Task<IReadOnlyList<StudyTimeOutcomeLog>> GetSinceAsync(DateTime since, CancellationToken ct = default) => GetAllAsync(ct);
            public Task<int> CountAsync(CancellationToken ct = default) => Task.FromResult(Rows.Count);
        }
    }
}
