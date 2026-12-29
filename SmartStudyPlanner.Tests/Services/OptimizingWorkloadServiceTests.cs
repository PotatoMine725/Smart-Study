using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Pipeline;
using SmartStudyPlanner.Services.Pipeline.Stages;
using SmartStudyPlanner.Services.Soe;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.Tests.Services.Soe;
using SmartStudyPlanner.Tests.TestDoubles;
using SmartStudyPlanner.ViewModels;
using Xunit;

namespace SmartStudyPlanner.Tests.Services
{
    /// <summary>
    /// G3-1 Phase 1: <see cref="OptimizingWorkloadService"/> against the plain allocator, on the T3.6 corpus and the
    /// Phase 0 generated family. Rulings: docs/plans/2026-11-05-g3-1-soe-wiring-decision.md.
    /// </summary>
    public class OptimizingWorkloadServiceTests
    {
        private sealed class RecordingWriter : IOptimizerRunLogWriter
        {
            public int Persisted;
            public bool Throw;

            public void Persist(Guid runId, OptimizeReport report)
            {
                if (Throw) throw new InvalidOperationException("disk full");
                Persisted++;
            }
        }

        private static OptimizingWorkloadService Decorate(
            WorkloadServiceImpl impl, IOptimizerRunLogWriter? writer = null, Action<string, Exception>? log = null)
            => new(impl, SoeG31Scenarios.NewOptimizer(), new OptimizerRunTelemetry(
                writer ?? new RecordingWriter(),
                work => work(),
                log ?? ((c, e) => Assert.Fail($"unexpected failure log: {c}: {e}"))));

        private static List<ScheduleDay> RunDecorator(SoeScenario scenario)
        {
            var (hocKy, impl) = SoeG31Scenarios.Build(scenario);
            return Decorate(impl).GenerateSchedule(hocKy, scenario.CapacityHours);
        }

        private static string[] Dump(IEnumerable<ScheduleDay> days) => days.SelectMany(d =>
            new[] { $"{d.Date:o}|{d.DisplayName}|{d.TotalMinutes}|{d.HeaderText}" }
                .Concat(d.Tasks.Select(t => $"  {t.TenTask}|{t.TenMon}|{t.SoPhut}"))).ToArray();

        /// <summary>A scenario the optimizer changes.</summary>
        private static SoeScenario AnyChanged => SoeG31Scenarios.Shown.First().Scenario;

        // ---- Scenario sanity: the invariants below are only worth something if schedules really change. ----

        [Fact]
        public void Scenarios_ReproducePhase0ChangedCounts()
        {
            Assert.Equal((230, 36), (SoeG31Scenarios.Corpus.Count, SoeG31Scenarios.Corpus.Count(r => r.Changed)));
            Assert.Equal((120, 21), (SoeG31Scenarios.Family.Count, SoeG31Scenarios.Family.Count(r => r.Changed)));
            Assert.Equal(50, SoeG31Scenarios.Shown.Count()); // the other 7 postpone overdue work
        }

        // ---- No-op equivalence ----

        [Fact]
        public void WhenOptimizeCommitsNothing_DaysEqualTheAllocators()
        {
            foreach (var run in SoeG31Scenarios.All.Where(r => !r.Changed))
                Assert.Equal(Dump(run.AllocatorDays), Dump(RunDecorator(run.Scenario)));
        }

        [Fact]
        public void EmptySemester_ReturnsTheEmptySevenDayFrame()
        {
            var scenario = new SoeScenario { Id = "empty", CapacityHours = 3, Today = new DateTime(2026, 11, 2) };

            var days = RunDecorator(scenario);

            Assert.Equal(7, days.Count);
            Assert.All(days, d => Assert.Empty(d.Tasks));
        }

        // ---- Task identity (UI rollout S07) ----

        private static List<(DateTime, Guid, int)> MinutesByDayAndTask(IEnumerable<ScheduledItem> items)
            => items.GroupBy(i => (i.Date, i.MaTask)).Select(g => (g.Key.Date, g.Key.MaTask, g.Sum(i => i.SoPhut)))
                .OrderBy(x => x.Date).ThenBy(x => x.MaTask).ToList();

        private static List<(DateTime, Guid, int)> MinutesByDayAndTask(IEnumerable<ScheduleDay> days)
            => days.SelectMany(d => d.Tasks.Select(t => (d.Date, t.MaTask, t.SoPhut)))
                .GroupBy(x => (x.Date, x.MaTask)).Select(g => (g.Key.Date, g.Key.MaTask, g.Sum(x => x.SoPhut)))
                .OrderBy(x => x.Date).ThenBy(x => x.MaTask).ToList();

        [Fact]
        public void EveryRow_CarriesItsTaskId_OnBothPaths_IncludingTheFallback()
        {
            Assert.Contains(SoeG31Scenarios.All, r => r.PostponesOverdueWork); // the fallback is exercised

            foreach (var run in SoeG31Scenarios.All)
            {
                Assert.Equal(MinutesByDayAndTask(run.AllocatorItems), MinutesByDayAndTask(run.AllocatorDays));
                Assert.Equal(
                    MinutesByDayAndTask(run.PostponesOverdueWork ? run.AllocatorItems : run.OptimizedItems),
                    MinutesByDayAndTask(RunDecorator(run.Scenario)));
            }
        }

        // ---- Projection invariants on changed schedules ----

        [Fact]
        public void ChangedSchedules_CarryTheOptimizedDayTotals_WithinCapacity_OnTheAllocatorsFrame()
        {
            foreach (var run in SoeG31Scenarios.Shown)
            {
                var days = RunDecorator(run.Scenario);

                Assert.Equal(
                    run.AllocatorDays.Select(d => (d.Date, d.DisplayName)),
                    days.Select(d => (d.Date, d.DisplayName)));
                Assert.Equal("Hôm nay", days[0].DisplayName);
                Assert.Equal("Ngày mai", days[1].DisplayName);
                Assert.True(days.Count >= 7);

                foreach (var day in days)
                {
                    int expected = run.OptimizedItems.Where(i => i.Date == day.Date).Sum(i => i.SoPhut);
                    Assert.Equal(expected, day.TotalMinutes);
                    Assert.Equal(expected, day.Tasks.Sum(t => t.SoPhut));
                    Assert.True(day.TotalMinutes <= run.CapacityMinutes, run.Scenario.Id);
                }
            }
        }

        [Fact]
        public void ChangedSchedules_KeepEachTasksMinutes_AndNumberItsPartsByDate()
        {
            foreach (var run in SoeG31Scenarios.Shown)
            {
                var rows = RunDecorator(run.Scenario)
                    .SelectMany(d => d.Tasks.Select(t => (d.Date, Row: t, Name: SoeScheduleMetrics.StripPhanSuffix(t.TenTask))))
                    .ToList();

                Assert.Equal(
                    run.AllocatorItems.GroupBy(i => i.TenTaskGoc).OrderBy(g => g.Key, StringComparer.Ordinal)
                        .Select(g => (g.Key, g.Sum(i => i.SoPhut))),
                    rows.GroupBy(r => r.Name).OrderBy(g => g.Key, StringComparer.Ordinal)
                        .Select(g => (g.Key, g.Sum(r => r.Row.SoPhut))));

                foreach (var task in rows.GroupBy(r => r.Name))
                {
                    var parts = task.OrderBy(r => r.Date).ToList();
                    Assert.Equal(parts.Count, parts.Select(p => p.Date).Distinct().Count());
                    Assert.Equal(
                        parts.Count == 1
                            ? new[] { task.Key }
                            : Enumerable.Range(1, parts.Count).Select(n => $"{task.Key} (Phần {n})"),
                        parts.Select(p => p.Row.TenTask));
                }
            }
        }

        [Fact]
        public void ChangedSchedules_KeepPriorityOrderWithinADay()
        {
            foreach (var run in SoeG31Scenarios.Shown)
            {
                var rank = run.AllocatorItems.Select(i => i.TenTaskGoc).Distinct()
                    .Select((name, index) => (name, index)).ToDictionary(x => x.name, x => x.index);

                foreach (var day in RunDecorator(run.Scenario))
                {
                    var ranks = day.Tasks.Select(t => rank[SoeScheduleMetrics.StripPhanSuffix(t.TenTask)]).ToList();
                    Assert.Equal(ranks.OrderBy(r => r), ranks);
                }
            }
        }

        // ---- Overdue work is never postponed (Q-2 amended, 2026-12-25) ----

        private static readonly DateTime OverdueToday = new DateTime(2026, 11, 2);

        private static SoeTaskDef Def(string name, int dueOffset, int minutes, double priority) => new()
        {
            TenTask = name,
            MonHoc = "Mon",
            LoaiTask = LoaiCongViec.BaiTapVeNha,
            DoKho = 3,
            HanChot = OverdueToday.AddDays(dueOffset),
            MinutesNeeded = minutes,
            Priority = priority,
        };

        /// <summary>The case found in the PR #118 review: the largest chunk of today belongs to task O.</summary>
        private static SoeScenario ReviewCase(int dueOffsetOfO) => new()
        {
            Id = "overdue",
            CapacityHours = 6,
            Today = OverdueToday,
            Tasks = new List<SoeTaskDef>
            {
                Def("O", dueOffsetOfO, 165, 100), Def("T5", 13, 150, 84), Def("T6", 6, 120, 79),
                Def("T4", 17, 150, 78), Def("T2", 19, 120, 72), Def("T1", 5, 105, 61), Def("T3", 17, 90, 51),
            },
        };

        [Fact]
        public void OverdueTaskTheOptimizerWouldPostpone_KeepsTheAllocatorsSchedule()
        {
            var scenario = ReviewCase(dueOffsetOfO: -1);
            var (hocKy, impl) = SoeG31Scenarios.Build(scenario);
            var (allocatorDays, items) = impl.GenerateScheduleWithIdentity(hocKy, scenario.CapacityHours);
            var optimized = SoeG31Scenarios.NewOptimizer().Optimize(items).Schedule;
            // Sanity: without the guard the overdue task does leave today.
            Assert.Equal(OverdueToday, items.Single(i => i.TenTaskGoc == "O").Date);
            Assert.True(optimized.Single(i => i.TenTaskGoc == "O").Date > OverdueToday);

            Assert.Equal(Dump(allocatorDays), Dump(RunDecorator(scenario)));
        }

        [Fact]
        public void PhaseZeroSchedulesThatPostponeOverdueWork_KeepTheAllocatorsSchedule()
        {
            foreach (var run in SoeG31Scenarios.Changed.Where(r => r.PostponesOverdueWork))
                Assert.Equal(Dump(run.AllocatorDays), Dump(RunDecorator(run.Scenario)));
        }

        [Fact]
        public void SameScheduleWithTheTaskNotOverdue_IsStillOptimized()
        {
            var scenario = ReviewCase(dueOffsetOfO: 5);
            var (hocKy, impl) = SoeG31Scenarios.Build(scenario);

            Assert.NotEqual(
                Dump(impl.GenerateSchedule(hocKy, scenario.CapacityHours)), Dump(RunDecorator(scenario)));
        }

        [Fact]
        public void GeneratedSemestersWithOverdueTasks_NeverScheduleAnOverdueTaskLaterThanTheAllocator()
        {
            var rng = new Random(20261225);
            int guarded = 0, optimizedAnyway = 0;

            for (int k = 0; k < 400; k++)
            {
                var scenario = new SoeScenario
                {
                    Id = $"overdue-{k}",
                    CapacityHours = 1 + rng.Next(8),
                    Today = OverdueToday,
                    Tasks = Enumerable.Range(0, rng.Next(3, 9))
                        .Select(i => Def($"{(i < 2 ? "O" : "T")}{i}", i < 2 ? -1 - rng.Next(3) : rng.Next(3, 20),
                            15 * (1 + rng.Next(12)), Math.Round(rng.NextDouble() * 100, 3)))
                        .ToList(),
                };
                var (hocKy, impl) = SoeG31Scenarios.Build(scenario);
                var (allocatorDays, items) = impl.GenerateScheduleWithIdentity(hocKy, scenario.CapacityHours);
                var optimized = SoeG31Scenarios.NewOptimizer().Optimize(items).Schedule;
                var days = RunDecorator(scenario);

                foreach (var o in new[] { "O0", "O1" })
                    foreach (var date in allocatorDays.Select(d => d.Date))
                        Assert.True(MinutesUpTo(days, o, date) >= MinutesUpTo(allocatorDays, o, date), $"{scenario.Id} {o} {date:d}");

                if (items.Zip(optimized).Any(p => p.First.TenTaskGoc[0] == 'O' && p.Second.Date > p.First.Date)) guarded++;
                else if (!Dump(allocatorDays).SequenceEqual(Dump(days))) optimizedAnyway++;
            }

            // Both kinds must occur, or the loop above checks nothing.
            Assert.True(guarded > 0, "no scenario tempted the optimizer to postpone overdue work");
            Assert.True(optimizedAnyway > 0, "the guard switched the optimizer off for every semester with overdue work");
        }

        private static int MinutesUpTo(IEnumerable<ScheduleDay> days, string task, DateTime date)
            => days.Where(d => d.Date <= date).SelectMany(d => d.Tasks)
                .Where(t => SoeScheduleMetrics.StripPhanSuffix(t.TenTask) == task).Sum(t => t.SoPhut);

        // ---- Telemetry through the decorator ----

        [Fact]
        public void Telemetry_OnePersistPerDistinctInput()
        {
            var (hocKy, impl) = SoeG31Scenarios.Build(AnyChanged);
            var writer = new RecordingWriter();
            var sut = Decorate(impl, writer);

            sut.GenerateSchedule(hocKy, AnyChanged.CapacityHours);
            sut.GenerateSchedule(hocKy, AnyChanged.CapacityHours);
            Assert.Equal(1, writer.Persisted);

            hocKy.DanhSachMonHoc[0].DanhSachTask[0].HanChot = hocKy.DanhSachMonHoc[0].DanhSachTask[0].HanChot.AddDays(1);
            sut.GenerateSchedule(hocKy, AnyChanged.CapacityHours);
            Assert.Equal(2, writer.Persisted);
        }

        [Fact]
        public void Telemetry_ThrowingWriter_StillReturnsTheSchedule_AndIsLogged()
        {
            var (hocKy, impl) = SoeG31Scenarios.Build(AnyChanged);
            var logged = new List<Exception>();
            var sut = Decorate(impl, new RecordingWriter { Throw = true }, (_, e) => logged.Add(e));

            var days = sut.GenerateSchedule(hocKy, AnyChanged.CapacityHours);

            Assert.Equal(Dump(RunDecorator(AnyChanged)), Dump(days));
            Assert.Single(logged);
        }

        // ---- DiemUuTien write-through (CP-2 amended) ----

        [Fact]
        public void DiemUuTien_IsStillWrittenOntoTheModel()
        {
            var (hocKy, impl) = SoeG31Scenarios.Build(AnyChanged);
            var tasks = hocKy.DanhSachMonHoc.SelectMany(m => m.DanhSachTask).ToList();
            Assert.All(tasks, t => Assert.Equal(0.0, t.DiemUuTien));

            Decorate(impl).GenerateSchedule(hocKy, AnyChanged.CapacityHours);

            var expected = AnyChanged.Tasks.ToDictionary(t => t.TenTask, t => t.Priority);
            Assert.All(tasks, t => Assert.Equal(expected[t.TenTask], t.DiemUuTien));
        }

        // ---- Balancer and Dashboard agree ----

        /// <summary>In-memory capacity over the real decorator: the balancer view model saves capacity in its
        /// constructor, and the real one would write the capacity.txt other tests read.</summary>
        private sealed class InMemoryCapacity : IWorkloadService
        {
            private readonly IWorkloadService _inner;
            private double _capacity;
            public InMemoryCapacity(IWorkloadService inner, double capacity) { _inner = inner; _capacity = capacity; }
            public double GetCapacity() => _capacity;
            public void SaveCapacity(double capacity) => _capacity = capacity;
            public List<ScheduleDay> GenerateSchedule(HocKy hocKy, double capacityHours) => _inner.GenerateSchedule(hocKy, capacityHours);
        }

        [Fact]
        public void BalancerAndDashboardPipeline_ProduceTheSameOptimizedSchedule()
        {
            foreach (var run in SoeG31Scenarios.Shown)
            {
                var (hocKy, impl) = SoeG31Scenarios.Build(run.Scenario);
                var service = new InMemoryCapacity(Decorate(impl), run.Scenario.CapacityHours);

                var balancer = new WorkloadBalancerViewModel(hocKy, service, _ => { });
                var pipeline = new PipelineOrchestrator(new IPipelineStage[] { new BalanceWorkloadStage(service) })
                    .Execute(new PipelineContext
                    {
                        Semester = hocKy,
                        Settings = new PipelineUserSettings { CapacityHours = service.GetCapacity() },
                    });

                var nonEmpty = Dump(pipeline.Schedule.Where(d => d.Tasks.Count > 0)); // the balancer hides empty days
                Assert.Equal(nonEmpty, Dump(balancer.Schedule));
                Assert.NotEqual(Dump(run.AllocatorDays.Where(d => d.Tasks.Count > 0)), nonEmpty);
            }
        }

        // ---- Kill switch: the production registrations, with the engine stubbed so no real file or DB is opened ----

        private static IWorkloadService ResolveProductionDefault()
        {
            var services = ServiceLocator.BuildServices(ServiceLocator.ScheduleOptimizerEnabled);
            services.AddSingleton<IDecisionEngine>(new SoeStubDecisionEngine());
            // Type checks only. Never call GenerateSchedule on this instance: its telemetry opens the default database.
            return services.BuildServiceProvider().GetRequiredService<IWorkloadService>();
        }

        [Fact]
        public void KillSwitch_DefaultsToOn()
            => Assert.IsType<OptimizingWorkloadService>(ResolveProductionDefault());

        [Fact]
        public void KillSwitch_Off_ResolvesThePlainAllocator_WithTodaysOutput()
        {
            foreach (var run in SoeG31Scenarios.Changed) // schedules the optimizer would change
            {
                var engine = new SoeStubDecisionEngine();
                foreach (var t in run.Scenario.Tasks)
                {
                    engine.Priorities[t.TenTask] = t.Priority;
                    engine.Minutes[t.TenTask] = t.MinutesNeeded;
                }

                var services = ServiceLocator.BuildServices(scheduleOptimizerEnabled: false);
                services.AddSingleton<IDecisionEngine>(engine);
                services.AddSingleton<IClock>(new FakeClock(run.Scenario.Today));
                // Safe to run: the plain allocator opens no file or database when it builds a schedule.
                var sut = services.BuildServiceProvider().GetRequiredService<IWorkloadService>();

                Assert.IsType<WorkloadServiceImpl>(sut);
                var (hocKy, _) = SoeG31Scenarios.Build(run.Scenario);
                Assert.Equal(Dump(run.AllocatorDays), Dump(sut.GenerateSchedule(hocKy, run.Scenario.CapacityHours)));
            }
        }

        [Fact]
        public void KillSwitch_IsOneSharedInstance_SoTelemetryDedupesAcrossScreens()
        {
            var services = ServiceLocator.BuildServices(scheduleOptimizerEnabled: true);
            Assert.Equal(ServiceLifetime.Singleton,
                Assert.Single(services, d => d.ServiceType == typeof(IWorkloadService)).Lifetime);
        }
    }
}
