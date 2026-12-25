using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SmartStudyPlanner.Services.Soe
{
    /// <summary>G3-1 (owner ruling Q-4): deduped, fire-and-forget persistence of optimizer runs.</summary>
    public sealed class OptimizerRunTelemetry
    {
        public OptimizerRunTelemetry(
            IOptimizerRunLogWriter writer,
            Action<Action>? dispatch = null,
            Action<string, Exception>? logFailure = null) { }

        public void Record(IReadOnlyList<ScheduledItem> input, OptimizeReport report) => throw new NotImplementedException();
    }
}
