using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Soe;
using SmartStudyPlanner.Tests.TestDoubles;

namespace SmartStudyPlanner.Tests.Services.Soe
{
    /// <summary>
    /// G3-1 Phase 1: the scenarios the decorator tests run on, i.e. the T3.6 corpus plus the Phase 0 generated family.
    /// The family generator is a copy of the private one in <see cref="SoeG31EffectSizeMeasurementTests"/> (existing
    /// tests may not change). <c>OptimizingWorkloadServiceTests.Scenarios_ReproducePhase0ChangedCounts</c> pins the
    /// copy to the Phase 0 figures (36/230 and 21/120 changed).
    /// </summary>
    internal static class SoeG31Scenarios
    {
        private const int FamilySeed = 20261105;
        private static readonly DateTime FamilyToday = new DateTime(2026, 11, 2);

        private static readonly Lazy<IReadOnlyList<Run>> _corpus =
            new(() => SoeCorpusGenerator.Generate().Select(Execute).ToList());
        private static readonly Lazy<IReadOnlyList<Run>> _family =
            new(() => GenerateFamily().Select(Execute).ToList());

        public static IReadOnlyList<Run> Corpus => _corpus.Value;
        public static IReadOnlyList<Run> Family => _family.Value;
        public static IEnumerable<Run> All => Corpus.Concat(Family);
        /// <summary>Schedules <c>Optimize</c> changes, whether or not the decorator then shows them.</summary>
        public static IEnumerable<Run> Changed => All.Where(r => r.Changed);
        /// <summary>The changed schedules the decorator shows: all but those that postpone overdue work.</summary>
        public static IEnumerable<Run> Shown => Changed.Where(r => !r.PostponesOverdueWork);

        /// <summary>One scenario, with the allocator output S0 and an independent <c>Optimize(S0)</c>.</summary>
        public sealed record Run(
            SoeScenario Scenario,
            IReadOnlyList<ScheduleDay> AllocatorDays,
            IReadOnlyList<ScheduledItem> AllocatorItems,
            IReadOnlyList<ScheduledItem> OptimizedItems)
        {
            public bool Changed => !AllocatorItems.SequenceEqual(OptimizedItems);
            public bool PostponesOverdueWork => AllocatorItems.Zip(OptimizedItems)
                .Any(p => p.First.HanChot.Date < Scenario.Today.Date && p.Second.Date > p.First.Date);
            public int CapacityMinutes => CapacityMath.ClampCapacityMinutes(Scenario.CapacityHours);
        }

        public static ScheduleOptimizer NewOptimizer() => new(
            new IOptimizerStage[] { new LoadRebalanceStage() },
            new ConstraintValidator(),
            new ObjectiveEvaluator(),
            new SoeWeights());

        /// <summary>A fresh semester and allocator for the scenario. MaTask is derived from the task name, because the
        /// stage breaks ties on MaTask and a random id would make runs incomparable.</summary>
        public static (HocKy HocKy, WorkloadServiceImpl Impl) Build(SoeScenario scenario)
        {
            var engine = new SoeStubDecisionEngine();
            var hocKy = new HocKy($"HK-{scenario.Id}", scenario.Today);
            var subjects = new Dictionary<string, MonHoc>();

            foreach (var t in scenario.Tasks)
            {
                if (!subjects.TryGetValue(t.MonHoc, out var mon))
                {
                    mon = new MonHoc(t.MonHoc, 3) { MaHocKy = hocKy.MaHocKy };
                    subjects[t.MonHoc] = mon;
                    hocKy.DanhSachMonHoc.Add(mon);
                }

                mon.DanhSachTask.Add(new StudyTask(t.TenTask, t.HanChot, t.LoaiTask, t.DoKho)
                {
                    MaTask = new Guid(MD5.HashData(Encoding.UTF8.GetBytes(t.TenTask))),
                });
                engine.Priorities[t.TenTask] = t.Priority;
                engine.Minutes[t.TenTask] = t.MinutesNeeded;
            }

            return (hocKy, new WorkloadServiceImpl(engine, new FakeClock(scenario.Today)));
        }

        private static Run Execute(SoeScenario scenario)
        {
            var (hocKy, impl) = Build(scenario);
            var (days, items) = impl.GenerateScheduleWithIdentity(hocKy, scenario.CapacityHours);
            return new Run(scenario, days, items, NewOptimizer().Optimize(items).Schedule);
        }

        private static IEnumerable<SoeScenario> GenerateFamily()
        {
            var rng = new Random(FamilySeed);
            var types = (LoaiCongViec[])Enum.GetValues(typeof(LoaiCongViec));

            foreach (int taskCount in new[] { 5, 15, 40, 80, 160 })
            foreach (string density in new[] { "tight", "medium", "loose" })
            foreach (double cap in new[] { 1.0, 3.0, 5.0, 8.0 })
            for (int rep = 0; rep < 2; rep++)
            {
                string id = F($"G31-n{taskCount}-{density}-c{cap:0}-r{rep}");
                int subjects = taskCount <= 5 ? 2 : 8;
                var tasks = new List<SoeTaskDef>(taskCount);
                for (int j = 0; j < taskCount; j++)
                {
                    int dueOffset = density switch
                    {
                        "tight" => rng.Next(0, 4),
                        "medium" => rng.Next(0, 15),
                        _ => rng.Next(7, 46),
                    };
                    tasks.Add(new SoeTaskDef
                    {
                        TenTask = F($"{id}-T{j:000}"),
                        MonHoc = F($"Mon{j % subjects}"),
                        LoaiTask = types[rng.Next(types.Length)],
                        DoKho = 1 + rng.Next(5),
                        HanChot = FamilyToday.AddDays(dueOffset),
                        MinutesNeeded = 15 + rng.Next(0, 226),
                        Priority = Math.Round(rng.NextDouble() * 100, 3),
                    });
                }

                yield return new SoeScenario
                {
                    Id = id,
                    Category = F($"{density}/c{cap:0}"),
                    CapacityHours = cap,
                    Today = FamilyToday,
                    Tasks = tasks,
                };
            }
        }

        private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
    }
}
