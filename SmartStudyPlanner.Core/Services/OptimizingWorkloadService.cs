using System;
using System.Collections.Generic;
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
            return ScheduleProjection.Project(days, optimized);
        }
    }
}
