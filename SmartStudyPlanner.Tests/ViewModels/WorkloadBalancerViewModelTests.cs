using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SmartStudyPlanner.Core.ML.Contracts;
using SmartStudyPlanner.Core.Risk.Contracts;
using SmartStudyPlanner.Core.Risk.Models;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.ML;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.Services.Telemetry;
using SmartStudyPlanner.Tests.Services.Soe;
using SmartStudyPlanner.Tests.TestDoubles;
using SmartStudyPlanner.ViewModels;
using Xunit;

namespace SmartStudyPlanner.Tests.ViewModels
{
    /// <summary>
    /// Ghim việc tách hai vai của sức học: <c>CapacityHours</c> là mức slider đang trỏ tới,
    /// <c>RenderedCapacityHours</c> là mức mà <c>Schedule</c> hiện tại THỰC SỰ được dựng bằng.
    /// Bất biến: biểu đồ nói thật đúng khi <c>IsScheduleStale</c> false.
    /// Xem docs/plans/2026-08-10-workload-balancer-stale-chart-fix-design.md §4.1.
    /// </summary>
    public sealed class WorkloadBalancerViewModelTests
    {
        /// <summary>Fake ghi lại lời gọi. Chỉ dùng trong file này nên khai báo inline
        /// theo quy ước test-doubles của repo.</summary>
        private sealed class RecordingWorkloadService : IWorkloadService
        {
            public double StoredCapacity = 3.0;
            public readonly List<double> SaveCapacityCalls = new();
            public readonly List<double> GenerateScheduleCalls = new();

            public double GetCapacity() => StoredCapacity;

            public void SaveCapacity(double capacity) => SaveCapacityCalls.Add(capacity);

            public bool Fail;

            public List<ScheduleDay> GenerateSchedule(HocKy hocKy, double capacityHours)
            {
                if (Fail) throw new InvalidOperationException("schedule failed");
                GenerateScheduleCalls.Add(capacityHours);
                return new List<ScheduleDay>
                {
                    new ScheduleDay
                    {
                        Date = new DateTime(2026, 8, 10),
                        DisplayName = "T2 10/08",
                        TotalMinutes = (int)(capacityHours * 60),
                        Tasks = { new ScheduledTask { TenTask = "T-A", TenMon = "Toán", SoPhut = 60 } },
                    },
                };
            }
        }

        private static (WorkloadBalancerViewModel Vm, RecordingWorkloadService Svc, List<string> Notified)
            Sut(double stored = 3.0)
        {
            var svc = new RecordingWorkloadService { StoredCapacity = stored };
            var notified = new List<string>();
            var vm = new WorkloadBalancerViewModel(
                new HocKy("HK1", DateTime.Today), svc, notified.Add);
            return (vm, svc, notified);
        }

        [Fact]
        public void Constructor_LichVuaDungXong_KhongBaoStale()
        {
            var (vm, svc, notified) = Sut(stored: 5.0);

            Assert.Equal(5.0, vm.CapacityHours);
            Assert.Equal(5.0, vm.RenderedCapacityHours);
            Assert.False(vm.IsScheduleStale);
            Assert.Single(svc.GenerateScheduleCalls);
            Assert.Empty(notified);   // mở trang không bung dialog
        }

        [Fact]
        public void DoiCapacityHours_ChuaBamXepLai_BaoStaleVaGiuNguyenRendered()
        {
            var (vm, _, _) = Sut(stored: 3.0);

            vm.CapacityHours = 6.0;

            Assert.Equal(3.0, vm.RenderedCapacityHours);
            Assert.True(vm.IsScheduleStale);
        }

        [Fact]
        public void GenerateScheduleCommand_DungLaiLichBangMucMoi_VaTatStale()
        {
            var (vm, svc, notified) = Sut(stored: 3.0);
            vm.CapacityHours = 6.0;

            vm.GenerateScheduleCommand.Execute(null);

            Assert.Equal(6.0, svc.GenerateScheduleCalls.Last());
            Assert.Equal(6.0, svc.SaveCapacityCalls.Last());
            Assert.Equal(6.0, vm.RenderedCapacityHours);
            Assert.False(vm.IsScheduleStale);
            Assert.Single(notified);
        }

        [Fact]
        public void XepLichLoi_KhongLuuMucMoi()
        {
            var (vm, svc, _) = Sut(stored: 3.0);
            int saved = svc.SaveCapacityCalls.Count;
            vm.CapacityHours = 6.0;
            svc.Fail = true;

            Assert.Throws<InvalidOperationException>(() => vm.GenerateScheduleCommand.Execute(null));

            Assert.Equal(saved, svc.SaveCapacityCalls.Count);
            Assert.Equal(3.0, vm.RenderedCapacityHours);
        }

        [Fact]
        public void QuayLaiTrangCu_DungMucVuaLuuOTrangKhac()
        {
            var (vm, svc, _) = Sut(stored: 3.0);
            svc.StoredCapacity = 6.0; // trang mở sau đã áp dụng 6 giờ

            vm.LamMoi();

            Assert.Equal((6.0, 6.0), (vm.CapacityHours, vm.RenderedCapacityHours));
            Assert.Equal(6.0, svc.GenerateScheduleCalls.Last());
        }

        [Fact]
        public void DoiCapacityHours_KhongTuDongXepLaiVaKhongLuu()
        {
            // Ghim quyết định D1: KHÔNG auto-reschedule khi kéo slider. SaveCapacity chạm đĩa
            // và GenerateSchedule kéo theo write-through DiemUuTien (CP-2) xuống database —
            // không đặt hai thứ đó sau một cử chỉ kéo.
            var (vm, svc, _) = Sut(stored: 3.0);
            int genTruoc = svc.GenerateScheduleCalls.Count;
            int saveTruoc = svc.SaveCapacityCalls.Count;

            vm.CapacityHours = 7.0;

            Assert.Equal(genTruoc, svc.GenerateScheduleCalls.Count);
            Assert.Equal(saveTruoc, svc.SaveCapacityCalls.Count);
        }

        [Fact]
        public void DoiCapacityHours_PhatPropertyChangedChoIsScheduleStale()
        {
            // IsScheduleStale là property tính toán, không phải [ObservableProperty]; thông báo
            // đổi của nó đến từ [NotifyPropertyChangedFor] trên hai field nguồn. Mất attribute
            // đó thì badge không bao giờ hiện trong app thật — mà 4 test trên vẫn xanh, vì
            // chúng đọc thẳng property chứ không nghe thông báo.
            var (vm, _, _) = Sut(stored: 3.0);
            var raised = new List<string?>();
            vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

            vm.CapacityHours = 4.0;

            Assert.Contains(nameof(WorkloadBalancerViewModel.IsScheduleStale), raised);
        }

        // ---- S10: ngày, bài và phiên học ----

        private static (WorkloadBalancerViewModel Vm, HocKy Semester, StudyTask Task, List<TaskDashboardItem> Sessions, List<string> Notices)
            Real(int minutes, double hours, int due = 10)
        {
            var today = new DateTime(2026, 12, 29);
            var def = new SoeTaskDef { TenTask = "Bài 117", MonHoc = "Môn", HanChot = today.AddDays(due), MinutesNeeded = minutes, Priority = 50, DoKho = 2 };
            var (hocKy, impl) = SoeG31Scenarios.Build(new SoeScenario { Id = "s10", CapacityHours = hours, Today = today, Tasks = new List<SoeTaskDef> { def } });
            var sessions = new List<TaskDashboardItem>();
            var notices = new List<string>();
            var clock = new FakeClock(2026, 12, 29);
            var starter = new StudyStarter(new FakeHocKyRepository(), new TaskDashboardItemFactory(new SoeStubDecisionEngine(), new LowRisk()), new NoTelemetry(), clock)
            {
                ShowSession = sessions.Add
            };
            var vm = new WorkloadBalancerViewModel(hocKy, new FixedCapacity(impl, hours), notices.Add, starter, clock);
            return (vm, hocKy, hocKy.DanhSachMonHoc[0].DanhSachTask[0], sessions, notices);
        }

        [Theory]
        [InlineData(1.0, "60 phút,57 phút", "Đã đầy,Còn 3 phút")]
        [InlineData(2.0, "117 phút", "Còn 3 phút")]
        public void Bai117Phut_ChiaTheoGioiHan(double hours, string minutes, string badges)
        {
            var (vm, _, task, _, _) = Real(117, hours);
            Assert.Equal(minutes, string.Join(",", vm.Days.Select(d => d.Minutes)));
            Assert.Equal(badges, string.Join(",", vm.Days.Select(d => d.Badge)));
            Assert.All(vm.Days.SelectMany(d => d.Parts), p => Assert.Equal(task.MaTask, p.TaskId));
        }

        [Fact]
        public void KeoSlider_BieuDoVaLichGiuNguyen_ChoDenKhiXepLai()
        {
            var (vm, _, _, _, notices) = Real(117, 1.0);
            var before = vm.Days.ToList();
            vm.CapacityHours = 2.0;
            Assert.Equal(before, vm.Days);
            Assert.Contains("1 giờ/ngày", vm.CanhBaoLichCu);

            vm.LamMoi(); // sửa một bài trong lúc chưa áp dụng mức mới
            Assert.Equal(2, vm.Days.Count);
            Assert.True(vm.IsScheduleStale);

            vm.GenerateScheduleCommand.Execute(null);
            Assert.Single(vm.Days);
            Assert.Equal("Đã xếp lại lịch với giới hạn 2 giờ/ngày.", Assert.Single(notices));
        }

        [Fact]
        public void LichDai_HienTungPhan_VaGiuSoNgayDangXem()
        {
            var (vm, _, _, _, _) = Real(60 * 40, 1.0); // 40 ngày
            Assert.Equal(40, vm.Days.Count);
            Assert.Equal(vm.Days.Take(14), vm.ShownDays);
            Assert.Equal("Xem thêm 14 ngày (còn 26 ngày)", vm.XemThemText);
            vm.ShowDays(35); // bấm cột của ngày 35
            Assert.Equal("Xem thêm 5 ngày (còn 5 ngày)", vm.XemThemText);
            vm.LamMoi();
            Assert.Equal(35, vm.ShownDays.Count);
            vm.XemThemNgayCommand.Execute(null);
            Assert.Equal(vm.Days, vm.ShownDays);
            Assert.Null(vm.XemThemText);
        }

        [Fact]
        public async Task HocNgay_MoDungBai_RoiDungLaiLich()
        {
            var (vm, _, task, sessions, _) = Real(117, 1.0);
            await vm.HocNgayCommand.ExecuteAsync(vm.Days[1].Parts[0].TaskId);
            Assert.Same(task, Assert.Single(sessions).TaskGoc);

            task.ThoiGianDaHoc = 100;
            vm.LamMoi();
            Assert.Equal("17 phút", Assert.Single(vm.Days).Minutes);
        }

        [Fact]
        public async Task HocNgay_BaiDaXoa_LamMoiVaBao()
        {
            var (vm, hocKy, task, sessions, notices) = Real(117, 1.0);
            hocKy.DanhSachMonHoc[0].DanhSachTask.Clear();
            await vm.HocNgayCommand.ExecuteAsync(task.MaTask);
            Assert.Empty(sessions);
            Assert.True(vm.IsEmpty);
            Assert.Single(notices);
        }

        [Theory]
        [InlineData(-3, null)]
        [InlineData(-4, "1 bài trễ quá 3 ngày chưa được xếp lịch")]
        public void BaiTre_DongThongBaoKhopVoiLichThat(int due, string? line)
        {
            var clock = new FakeClock(2026, 12, 29);
            var hocKy = new HocKy("HK", clock.Now);
            var mon = new MonHoc("Môn", 3) { MaHocKy = hocKy.MaHocKy };
            mon.DanhSachTask.Add(new StudyTask("Trễ", clock.Now.Date.AddDays(due), LoaiCongViec.BaiTapVeNha, 2) { MaMonHoc = mon.MaMonHoc });
            hocKy.DanhSachMonHoc.Add(mon);
            var engine = new DecisionEngineService(new DefaultTaskTypeWeightProvider(), clock, new NoPredictor(), new WeightConfig());
            var vm = new WorkloadBalancerViewModel(hocKy, new FixedCapacity(new WorkloadServiceImpl(engine, clock), 3), clock: clock);
            Assert.Equal(line, vm.BaiTreChuaXepLich);
            Assert.Equal(line != null, vm.IsEmpty); // công thức điểm thật quyết định có xếp hay không
        }

        private sealed class FixedCapacity : IWorkloadService
        {
            private readonly IWorkloadService _inner;
            private double _hours;
            public FixedCapacity(IWorkloadService inner, double hours) => (_inner, _hours) = (inner, hours);
            public double GetCapacity() => _hours;
            public void SaveCapacity(double capacity) => _hours = capacity;
            public List<ScheduleDay> GenerateSchedule(HocKy hocKy, double capacityHours) => _inner.GenerateSchedule(hocKy, capacityHours);
        }

        private sealed class LowRisk : IRiskAnalyzer
        {
            public RiskAssessment Assess(StudyTask task, MonHoc mon) => new() { TaskId = task.MaTask, Score = 0.1, Level = RiskLevel.Low };
        }

        private sealed class NoPredictor : IStudyTimePredictor
        {
            public bool IsReady => false;
            public Task<StudyTimePredictionResult> PredictAsync(StudyTask task, MonHoc monHoc, System.Threading.CancellationToken ct = default)
                => Task.FromResult(new StudyTimePredictionResult(0, false, 0f));
        }

        private sealed class NoTelemetry : IStudyTelemetry
        {
            public void Track(string eventName, IDictionary<string, string>? properties = null) { }
        }
    }
}
