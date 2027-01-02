using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SmartStudyPlanner.Core.ML.Contracts;
using SmartStudyPlanner.Core.Parsing.Orchestrators;
using SmartStudyPlanner.Core.Risk.Contracts;
using SmartStudyPlanner.Core.Risk.Models;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.ML;
using SmartStudyPlanner.Services.Pipeline;
using SmartStudyPlanner.Services.Telemetry;
using SmartStudyPlanner.Tests.TestDoubles;
using SmartStudyPlanner.ViewModels;
using Xunit;

namespace SmartStudyPlanner.Tests.ViewModels
{
    /// <summary>
    /// S01 — bài trễ quá 3 ngày có điểm 0 nên từng mang nhãn "An toàn". Bộ mẫu lấy từ
    /// docs/mockups/hom-nay.html, ngày cố định 29/12/2026.
    /// </summary>
    public class OverdueStatusTests
    {
        private static readonly DateTime Today = new(2026, 12, 29);

        // ---- Dashboard ----

        [Fact]
        public void Dashboard_MockSample_CountsEachTaskInExactlyOneGroup()
        {
            var vm = Dashboard(MockSample(), new FakeClock(2026, 12, 29), out _, out _);

            Assert.Equal(
                new[] { ("Overdue", "Quá hạn", 9), ("Warn", "Chú ý", 1), ("Done", "Đã xong", 4) },
                vm.TrangThaiSegments.Select(s => (s.Key, s.Label, s.Count)).ToArray());
        }

        [Fact]
        public void Dashboard_MockSample_Top5IsFourOverdueOneWarn_AndZeroPercentSafe()
        {
            var vm = Dashboard(MockSample(), new FakeClock(2026, 12, 29), out _, out _);

            Assert.Equal(5, vm.Top5Task.Count);
            Assert.Equal("Chú ý", vm.Top5Task[0].MucDoCanhBao);
            Assert.All(vm.Top5Task.Skip(1), t => Assert.Equal("Quá hạn", t.MucDoCanhBao));
            Assert.Equal("0%", vm.TyLeAnToanTop5Text);
        }

        [Theory]
        [InlineData(0, 0, "—")]
        [InlineData(1, 1, "100%")]
        [InlineData(3, 1, "33%")]
        [InlineData(3, 2, "67%")]
        [InlineData(4, 1, "25%")]
        public void Dashboard_SafeShareOfTop5_DividesByActualCount(int open, int safe, string expected)
        {
            var hk = Semester(Enumerable.Range(0, open)
                .Select(i => Make($"T{i}", 5, i < safe ? 10 : 60)).ToArray());

            Assert.Equal(expected, Dashboard(hk, new FakeClock(2026, 12, 29), out _, out _).TyLeAnToanTop5Text);
        }

        [Fact]
        public void Dashboard_AllTasksDone_StillShowsSemesterSummary()
        {
            var vm = Dashboard(Semester(Make("T", -5, 0, done: true)), new FakeClock(2026, 12, 29), out _, out _);

            Assert.True(vm.HasData);
            Assert.Equal("—", vm.TyLeAnToanTop5Text);
            Assert.Equal("Done", Assert.Single(vm.TrangThaiSegments).Key);
        }

        [Fact]
        public void Dashboard_NoTasks_ShowsEmptyState()
            => Assert.False(Dashboard(Semester(), new FakeClock(2026, 12, 29), out _, out _).HasData);

        [Fact]
        public void Dashboard_NewDay_RefreshesLabels_WithoutSavingOrCountingAsOpen()
        {
            var clock = new FakeClock(2026, 12, 29);
            var vm = Dashboard(Semester(Make("Hạn hôm nay", 0, 90)), clock, out var repo, out var telemetry);
            Assert.Equal("Khẩn cấp", Assert.Single(vm.Top5Task).MucDoCanhBao);
            int events = telemetry.Events.Count;

            clock.Now = clock.Now.AddDays(1);
            vm.LamMoiTheoNgay();

            Assert.Equal("Quá hạn", Assert.Single(vm.Top5Task).MucDoCanhBao);
            Assert.Equal("Overdue", Assert.Single(vm.TrangThaiSegments).Key);
            Assert.Empty(repo.SavedHocKys);
            Assert.Equal(events, telemetry.Events.Count);
        }

        // ---- Danh sách bài của môn ----

        [Fact]
        public void TaskList_UsesTheSameClassification()
        {
            var hk = Semester(
                Make("late", -10, 0), Make("late1", -1, 100), Make("today", 0, 80),
                Make("warn", 1, 50), Make("safe", 1, 0), Make("done", -10, 0, done: true));

            _ = TaskList(hk, new FakeClock(2026, 12, 29), out _);

            var labels = hk.DanhSachMonHoc[0].DanhSachTask.ToDictionary(t => t.TenTask, t => t.MucDoCanhBao);
            Assert.Equal("Quá hạn", labels["late"]);
            Assert.Equal("Quá hạn", labels["late1"]);
            Assert.Equal("Khẩn cấp", labels["today"]);
            Assert.Equal("Chú ý", labels["warn"]);
            Assert.Equal("An toàn", labels["safe"]);
            Assert.Equal("Đã xong", labels["done"]);
        }

        [Fact]
        public async Task TaskList_OpenOvernightWhileEditing_UpdatesLabel_KeepsForm_DoesNotSave()
        {
            var clock = new FakeClock(2026, 12, 29);
            var hk = Semester(Make("Bài đang sửa", 0, 60));
            var vm = TaskList(hk, clock, out var repo);
            var task = hk.DanhSachMonHoc[0].DanhSachTask[0];
            await vm.SuaTaskCommand.ExecuteAsync(task);
            vm.TenTask = "Tên đang gõ dở";
            vm.NoteContent = "ghi chú dở";
            int gridRefreshes = 0;
            vm.OnRefreshGrid = () => gridRefreshes++;

            clock.Now = clock.Now.AddDays(1);
            vm.LamMoiTheoNgay();

            Assert.Equal("Quá hạn", task.MucDoCanhBao);
            Assert.Equal(1, gridRefreshes);
            Assert.Equal("Tên đang gõ dở", vm.TenTask);
            Assert.Equal("ghi chú dở", vm.NoteContent);
            Assert.Equal("Lưu thay đổi", vm.TextNutThem);
            Assert.Empty(repo.SavedHocKys);
        }

        [Fact]
        public async Task TaskList_MovingDeadlineForward_ClearsOverdue()
        {
            var hk = Semester(Make("T", -10, 0));
            var vm = TaskList(hk, new FakeClock(2026, 12, 29), out _);
            var task = hk.DanhSachMonHoc[0].DanhSachTask[0];
            Assert.Equal("Quá hạn", task.MucDoCanhBao);
            await vm.SuaTaskCommand.ExecuteAsync(task);

            vm.HanChot = Today;
            await vm.ThemTaskCommand.ExecuteAsync(null);

            Assert.Equal("An toàn", task.MucDoCanhBao);
        }

        // ---- dữ liệu và stub ----

        private static StudyTask Make(string name, int dueOffset, double score, bool done = false)
            => new(name, Today.AddDays(dueOffset), LoaiCongViec.BaiTapVeNha, 2)
            {
                DiemUuTien = score,
                TrangThai = done ? StudyTaskStatus.HoanThanh : StudyTaskStatus.ChuaLam,
                MucDoCanhBao = "An toàn", // giá trị cũ đã lưu, phải bị bỏ qua
            };

        private static HocKy Semester(params StudyTask[] tasks)
        {
            var hk = new HocKy("HK Test", Today);
            var mon = new MonHoc("Toán", 3) { MaHocKy = hk.MaHocKy };
            foreach (var t in tasks) { t.MaMonHoc = mon.MaMonHoc; mon.DanhSachTask.Add(t); }
            hk.DanhSachMonHoc.Add(mon);
            return hk;
        }

        private static HocKy MockSample()
        {
            var tasks = new List<StudyTask> { Make("Task A", 12, 67.99) };
            for (int i = 0; i < 9; i++) tasks.Add(Make($"Trễ {i}", -142 - i * 7, 0));
            tasks.Add(Make("Task B", 19, 0, done: true));
            tasks.Add(Make("K5", -201, 0, done: true));
            tasks.Add(Make("K5", -201, 0, done: true));
            tasks.Add(Make("Bài tập A", -175, 0, done: true));
            return Semester(tasks.ToArray());
        }

        private static DashboardViewModel Dashboard(HocKy hk, FakeClock clock, out FakeHocKyRepository repo, out RecordingTelemetry telemetry)
        {
            repo = new FakeHocKyRepository();
            telemetry = new RecordingTelemetry();
            return new DashboardViewModel(hk, repo, new StoredScoreEngine(), new StubWorkloadService(),
                new StubRiskAnalyzer(), new StubPipelineOrchestrator(), telemetry, new StubStreakManager(), clock);
        }

        private static QuanLyTaskViewModel TaskList(HocKy hk, FakeClock clock, out FakeHocKyRepository repo)
        {
            repo = new FakeHocKyRepository();
            return new QuanLyTaskViewModel(hk, hk.DanhSachMonHoc[0], repo, new FakeTaskEditorRepository(),
                new StoredScoreEngine(), new RecordingTelemetry(), new ParsingOrchestrator(clock), clock: clock);
        }

        /// <summary>Trả lại điểm có sẵn trên bài để mỗi ca tự đặt điểm.</summary>
        private sealed class StoredScoreEngine : IDecisionEngine
        {
            public WeightConfig Config { get; } = new();
            public double CalculatePriority(StudyTask task, MonHoc monHoc) => task.DiemUuTien;
            public int CalculateRawSuggestedMinutes(StudyTask task) => 0;
            public string SuggestStudyTime(StudyTask task) => "0 phút";
            public StudyTimePredictionResult PredictStudyMinutes(StudyTask task, MonHoc monHoc) => new(0, false, 0f);
            public Task<WeightConfigSuggestion?> SuggestWeightConfigAsync(CancellationToken ct = default)
                => Task.FromResult<WeightConfigSuggestion?>(null);
        }

        private sealed class StubPipelineOrchestrator : IPipelineOrchestrator
        {
            public PipelineExecutionResult Execute(PipelineContext context) => new() { Status = PipelineStatus.Completed };
        }

        private sealed class StubRiskAnalyzer : IRiskAnalyzer
        {
            public RiskAssessment Assess(StudyTask task, MonHoc mon)
                => new() { TaskId = task.MaTask, Score = 1.0, Level = RiskLevel.High };
        }

        private sealed class StubWorkloadService : IWorkloadService
        {
            public double GetCapacity() => 3.0;
            public void SaveCapacity(double capacity) { }
            public List<ScheduleDay> GenerateSchedule(HocKy hocKy, double capacityHours) => new();
        }

        private sealed class RecordingTelemetry : IStudyTelemetry
        {
            public List<string> Events { get; } = new();
            public void Track(string eventName, IDictionary<string, string>? properties = null) => Events.Add(eventName);
        }

        private sealed class StubStreakManager : IStreakManager
        {
            public UserStreakData GetCurrentStreak() => new() { StreakCount = 0 };
            public void UpdateStreak() { }
        }
    }
}
