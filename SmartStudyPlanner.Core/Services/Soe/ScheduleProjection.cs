using System.Collections.Generic;
using System.Linq;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.Services.Soe
{
    /// <summary>
    /// G3-1 (owner ruling Q-5): projects an optimized item list onto the allocator's day frame. Same-day chunks of one
    /// task become one row, then each task's rows are numbered "(Phần 1..k)" by date; a single row gets the plain name.
    /// On an unmoved schedule this reproduces the allocator's own days.
    /// </summary>
    internal static class ScheduleProjection
    {
        /// <param name="frame">The allocator's days. Only dates and display names are used; nothing is mutated.</param>
        /// <param name="items">Items in the allocator's emission order, which is priority order.</param>
        public static List<ScheduleDay> Project(IReadOnlyList<ScheduleDay> frame, IReadOnlyList<ScheduledItem> items)
        {
            var days = frame.Select(d => new ScheduleDay { Date = d.Date, DisplayName = d.DisplayName }).ToList();
            var dayByDate = days.ToDictionary(d => d.Date);

            // GroupBy keeps first-appearance order, so tasks are visited, and rows added to a day, in priority order.
            foreach (var task in items.GroupBy(i => i.MaTask))
            {
                var parts = task
                    .GroupBy(i => i.Date)
                    .OrderBy(g => g.Key)
                    .Select(g => (Date: g.Key, First: g.First(), Minutes: g.Sum(i => i.SoPhut)))
                    .ToList();

                for (int n = 0; n < parts.Count; n++)
                {
                    var (date, first, minutes) = parts[n];
                    var day = dayByDate[date];
                    day.Tasks.Add(new ScheduledTask
                    {
                        MaTask = task.Key,
                        TenTask = parts.Count == 1 ? first.TenTaskGoc : $"{first.TenTaskGoc} (Phần {n + 1})",
                        TenMon = first.TenMon,
                        SoPhut = minutes,
                    });
                    day.TotalMinutes += minutes;
                }
            }

            return days;
        }
    }
}
