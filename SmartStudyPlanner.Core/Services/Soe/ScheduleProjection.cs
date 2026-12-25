using System;
using System.Collections.Generic;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.Services.Soe
{
    /// <summary>G3-1 (owner ruling Q-5): projects an optimized item list back onto the allocator's day frame.</summary>
    internal static class ScheduleProjection
    {
        public static List<ScheduleDay> Project(IReadOnlyList<ScheduleDay> frame, IReadOnlyList<ScheduledItem> items)
            => throw new NotImplementedException();
    }
}
