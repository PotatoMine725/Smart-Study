using System;
using System.Collections.Generic;
using System.Linq;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services.Soe;

namespace SmartStudyPlanner.Services
{
    /// <summary>
    /// G3-1 (owner ruling Q-3, option C; docs/plans/2026-11-05-g3-1-soe-wiring-decision.md): runs the Study
    /// Optimization Engine over the allocator's schedule. Allocator behaviour, including the <c>DiemUuTien</c>
    /// write-through (CP-2 amended), stays in <see cref="WorkloadServiceImpl"/>.
    /// Takes the concrete type because the optimizer needs task identity, which only the internal
    /// <see cref="WorkloadServiceImpl.GenerateScheduleWithIdentity"/> returns.
    /// </summary>
    public sealed class OptimizingWorkloadService : IWorkloadService
    {
        private readonly WorkloadServiceImpl _inner;
        private readonly IScheduleOptimizer _optimizer;
        private readonly OptimizerRunTelemetry _telemetry;

        public OptimizingWorkloadService(
            WorkloadServiceImpl inner, IScheduleOptimizer optimizer, OptimizerRunTelemetry telemetry)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _optimizer = optimizer ?? throw new ArgumentNullException(nameof(optimizer));
            _telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));
        }

        public double GetCapacity() => _inner.GetCapacity();

        public void SaveCapacity(double capacity) => _inner.SaveCapacity(capacity);

        public List<ScheduleDay> GenerateSchedule(HocKy hocKy, double capacityHours)
        {
            var (days, items) = _inner.GenerateScheduleWithIdentity(hocKy, capacityHours);
            var (optimized, report) = _optimizer.Optimize(items);
            _telemetry.Record(items, report);
            return ScheduleProjection.Project(days, PostponesOverdueWork(items, optimized, days[0].Date) ? items : optimized);
        }

        /// <summary>
        /// Q-2 amended (owner, 2026-12-25): work already past its deadline is never moved to a later day. The validator
        /// cannot see such a move, because it counts how many minutes are late and not by how many days. When the
        /// optimizer makes one, the whole allocator schedule is used: putting back just that chunk could exceed the
        /// day's capacity.
        /// </summary>
        /// <remarks><c>Optimize</c> keeps the item order and only rewrites dates, so the lists pair up by position.</remarks>
        private static bool PostponesOverdueWork(
            IReadOnlyList<ScheduledItem> before, IReadOnlyList<ScheduledItem> after, DateTime today)
            => before.Zip(after).Any(p => p.First.HanChot.Date < today && p.Second.Date > p.First.Date);
    }
}
