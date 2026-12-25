using System;
using System.Collections.Generic;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services.Soe;

namespace SmartStudyPlanner.Services
{
    /// <summary>G3-1 (owner ruling Q-3, option C): decorator that runs the SOE over the allocator's output.</summary>
    public sealed class OptimizingWorkloadService : IWorkloadService
    {
        public OptimizingWorkloadService(
            WorkloadServiceImpl inner, IScheduleOptimizer optimizer, OptimizerRunTelemetry telemetry) { }

        public double GetCapacity() => throw new NotImplementedException();
        public void SaveCapacity(double capacity) => throw new NotImplementedException();
        public List<ScheduleDay> GenerateSchedule(HocKy hocKy, double capacityHours) => throw new NotImplementedException();
    }
}
