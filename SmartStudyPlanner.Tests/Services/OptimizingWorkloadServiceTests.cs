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
        private static SoeScenario AnyChanged => SoeG31Scenarios.Changed.First().Scenario;

        // ---- Scenario sanity: the invariants below are only worth something if schedules really change. ----

        [Fact]
        public void Scenarios_ReproducePhase0ChangedCounts()
        {
            Assert.Equal((230, 36), (SoeG31Scenarios.Corpus.Count, SoeG31Scenarios.Corpus.Count(r => r.Changed)));
            Assert.Equal((120, 21), (SoeG31Scenarios.Family.Count, SoeG31Scenarios.Family.Count(r => r.Changed)));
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

        // ---- Projection invariants on changed schedules ----

        [Fact]
        public void ChangedSchedules_CarryTheOptimizedDayTotals_WithinCapacity_OnTheAllocatorsFrame()
        {
            foreach (var run in SoeG31Scenarios.Changed)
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
            foreach (var run in SoeG31Scenarios.Changed)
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
            foreach (var run in SoeG31Scenarios.Changed)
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
            foreach (var run in SoeG31Scenarios.Changed)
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
