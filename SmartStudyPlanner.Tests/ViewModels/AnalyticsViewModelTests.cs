using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Analytics;
using SmartStudyPlanner.Services.Telemetry;
using SmartStudyPlanner.Tests.TestDoubles;
using SmartStudyPlanner.ViewModels;
using Xunit;

namespace SmartStudyPlanner.Tests.ViewModels
{
    public class AnalyticsViewModelTests
    {
        private static readonly FakeClock Clock = new(2026, 12, 29);
        private static DateTime Today => Clock.Now.Date;

        /// <summary>Môn A: một bài xong, một bài chưa. Môn B: một bài chưa xong.</summary>
        private static (AnalyticsViewModel Vm, LogRepository Repo, HocKy Semester) Build(params (string Task, int DaysAgo, int Minutes)[] logs)
        {
            var hocKy = new HocKy("HK", Today);
            MonHoc Subject(string name, params (string, bool)[] tasks)
            {
                var mon = new MonHoc(name, 3) { MaHocKy = hocKy.MaHocKy };
                foreach (var (task, done) in tasks)
                    mon.DanhSachTask.Add(new StudyTask(task, Today.AddDays(7), LoaiCongViec.BaiTapVeNha, 2)
                    { MaMonHoc = mon.MaMonHoc, TrangThai = done ? StudyTaskStatus.HoanThanh : StudyTaskStatus.ChuaLam });
                hocKy.DanhSachMonHoc.Add(mon);
                return mon;
            }
            Subject("A", ("A1", true), ("A2", false));
            Subject("B", ("B1", false));
            var ids = hocKy.DanhSachMonHoc.SelectMany(m => m.DanhSachTask).ToDictionary(t => t.TenTask, t => t.MaTask);
            var repo = new LogRepository(logs.Select(l => new StudyLog { MaTask = ids[l.Task], NgayHoc = Today.AddDays(-l.DaysAgo), SoPhutHoc = l.Minutes }).ToList());
            return (new AnalyticsViewModel(hocKy, repo, new StudyAnalyticsService(), new NoTelemetry(), clock: Clock), repo, hocKy);
        }

        // Mọi thứ vùng Toàn học kỳ hiển thị.
        private static string Semester(AnalyticsViewModel vm) => string.Join("|", vm.SemesterHasData, vm.WeeklyNarrative, vm.RangeSummary, vm.ProductivityValue,
            vm.ProductivityLabel, vm.RecommendedNextAction, string.Join(",", vm.Subjects), string.Join(",", vm.HeatmapCells.Where(c => c.TotalMinutes > 0)));

        [Fact]
        public async Task DoiMon_KhongDoiVungToanHocKy_VaMonTrongChiLamTrongVungTheoMon()
        {
            var (vm, _, _) = Build(("A1", 0, 40), ("A2", 2, 20));
            await vm.LoadAsync();
            Assert.Equal("A", vm.SelectedSubject); // môn học nhiều nhất
            Assert.True(vm.SubjectHasData);
            Assert.Equal(60, vm.SubjectDays.Sum(d => d.Minutes));
            var before = Semester(vm);

            vm.SelectedSubject = "B";

            Assert.False(vm.SubjectHasData);
            Assert.Empty(vm.SubjectDays);
            Assert.Equal("0/1 bài đã xong", vm.Subject!.Done);
            Assert.True(vm.HasContent);
            Assert.Equal(before, Semester(vm));
        }

        [Fact]
        public async Task KhoangThoiGian_ApDungChoCaHaiVung()
        {
            var (vm, _, _) = Build(("A1", 0, 40), ("A1", 20, 100));
            await vm.LoadAsync();
            Assert.Equal(30, vm.SubjectDays.Count);
            Assert.Contains("140 phút trong 2 phiên", vm.RangeSummary);

            vm.SelectedRangeDays = 7;

            Assert.Equal(7, vm.SubjectDays.Count);
            Assert.Equal(40, vm.SubjectDays[^1].Minutes);
            Assert.Contains("7 ngày qua: 40 phút trong 1 phiên", vm.RangeSummary);
            Assert.Equal("40 phút", vm.Subjects.Single(s => s.Name == "A").Minutes);
            Assert.Equal(40, vm.HeatmapCells.Sum(c => c.TotalMinutes));
        }

        [Fact]
        public async Task SoVoiTuanTruoc_VanDungKhiChiLoc7Ngay()
        {
            var (vm, _, _) = Build(("A1", 0, 40), ("A1", 8, 100));
            vm.SelectedRangeDays = 7;
            await vm.LoadAsync();
            Assert.Equal("7 ngày qua bạn học 40 phút, ít hơn 60 phút so với 7 ngày trước đó.", vm.WeeklyNarrative);
        }

        [Fact]
        public async Task KhongCoTrongKhoang_KhacVoiChuaCoLichSu()
        {
            var (old, _, _) = Build(("A1", 60, 40));
            await old.LoadAsync();
            Assert.True(old.HasContent);
            Assert.False(old.SemesterHasData);
            Assert.False(old.SubjectHasData);
            Assert.Equal(string.Empty, old.WeeklyNarrative);
            old.Xem90NgayCommand.Execute(null);
            Assert.True(old.SemesterHasData);
            Assert.False(old.CanWidenRange);

            var (none, _, _) = Build();
            await none.LoadAsync();
            Assert.True(none.HasNoHistory);
            Assert.False(none.HasContent);
        }

        [Fact]
        public async Task LoiTai_BaoLoi_RoiThuLaiDuoc()
        {
            var (vm, repo, _) = Build(("A1", 0, 40));
            repo.Fail = true;
            await vm.LoadAsync();
            Assert.True(vm.HasError);
            Assert.False(vm.HasContent || vm.HasNoHistory || vm.IsLoading);

            repo.Fail = false;
            await vm.LoadCommand.ExecuteAsync(null);
            Assert.False(vm.HasError);
            Assert.True(vm.HasContent);
        }

        [Fact]
        public async Task KetQuaTaiCu_KhongGhiDeKetQuaMoi()
        {
            var (vm, repo, _) = Build(("A1", 0, 40));
            var slow = repo.Hold();
            var first = vm.LoadAsync();
            Assert.True(vm.IsLoading);
            await vm.LoadAsync();
            vm.SelectedRangeDays = 7;
            var before = Semester(vm);

            slow.SetResult(new List<StudyLog>());
            await first;

            Assert.True(vm.HasContent);
            Assert.False(vm.HasNoHistory || vm.IsLoading);
            Assert.Equal(before, Semester(vm));
        }

        [Fact]
        public async Task TaiLai_GiuMonDangChon()
        {
            var (vm, _, hocKy) = Build(("A1", 0, 40));
            await vm.LoadAsync();
            vm.SelectedSubject = "B";
            hocKy.DanhSachMonHoc.Add(new MonHoc("C", 1));
            await vm.LoadAsync();
            Assert.Equal("B", vm.SelectedSubject);
            Assert.Equal(new[] { "A", "B", "C" }, vm.SubjectOptions);
        }

        [Fact]
        public async Task GoiY_MoMonConBaiChuaXong()
        {
            var (vm, _, hocKy) = Build(("A1", 0, 40));
            NavigationRequest? opened = null;
            vm.OnNavigate = r => opened = r;
            await vm.LoadAsync();
            Assert.Equal("Ưu tiên B: còn 1 bài chưa xong", vm.RecommendedNextAction);
            vm.XemMonUuTienCommand.Execute(null);
            Assert.Equal(new NavigationRequest(AppPage.Tasks, hocKy.DanhSachMonHoc[1].MaMonHoc), opened);

            foreach (var task in hocKy.DanhSachMonHoc.SelectMany(m => m.DanhSachTask)) task.TrangThai = StudyTaskStatus.HoanThanh;
            await vm.LoadAsync();
            Assert.Equal("Bạn đã hoàn thành hết bài tập.", vm.RecommendedNextAction);
            Assert.False(vm.XemMonUuTienCommand.CanExecute(null));
        }

        [Fact]
        public async Task BanDoNhiet_MoiODungNgay_HangLaThu()
        {
            var (vm, _, _) = Build(("A1", 0, 40));
            await vm.LoadAsync();
            Assert.Equal(364, vm.HeatmapCells.Count);
            for (int i = 0; i < 364; i++) Assert.Equal((DayOfWeek)((i / 52 + 1) % 7), vm.HeatmapCells[i].Date.DayOfWeek);
            Assert.Equal(Today, vm.HeatmapCells.Single(c => c.TotalMinutes > 0).Date);
            Assert.True(vm.HeatmapCells.Max(c => c.Date) < Today.AddDays(7));
        }

        internal sealed class LogRepository : IStudyLogRepository
        {
            private readonly List<StudyLog> _logs;
            private TaskCompletionSource<List<StudyLog>>? _held;
            public bool Fail;
            public LogRepository(List<StudyLog> logs) => _logs = logs;

            /// <summary>The next load waits for the returned source.</summary>
            public TaskCompletionSource<List<StudyLog>> Hold() => _held = new();

            public Task<List<StudyLog>> GetForHocKyAsync(HocKy hocKy, CancellationToken ct = default)
            {
                if (Fail) return Task.FromException<List<StudyLog>>(new InvalidOperationException("db"));
                var held = _held;
                _held = null;
                return held?.Task ?? Task.FromResult(_logs);
            }

            public Task AddAsync(StudyLog log, CancellationToken ct = default) => Task.CompletedTask;
            public Task<List<StudyLog>> GetByTaskAsync(Guid maTask, CancellationToken ct = default) => Task.FromResult(new List<StudyLog>());
            public Task<List<StudyLog>> GetSinceAsync(DateTime since, CancellationToken ct = default) => Task.FromResult(new List<StudyLog>());
            public Task<List<StudyLog>> GetAllAsync(CancellationToken ct = default) => Task.FromResult(new List<StudyLog>());
        }

        private sealed class NoTelemetry : IStudyTelemetry
        {
            public void Track(string eventName, IDictionary<string, string>? properties = null) { }
        }
    }
}
