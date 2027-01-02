using System;
using System.Collections.Generic;
using System.Linq;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services.Soe;
using Xunit;

namespace SmartStudyPlanner.Tests.Services.Soe
{
    /// <summary>G3-1 ruling Q-5 on small hand-built schedules: merge same-day chunks, then renumber by date.</summary>
    public class ScheduleProjectionTests
    {
        private static readonly DateTime Day0 = new(2026, 11, 2);
        private static readonly Guid TaskA = new("aaaaaaaa-0000-0000-0000-000000000000");
        private static readonly Guid TaskB = new("bbbbbbbb-0000-0000-0000-000000000000");

        private static List<ScheduleDay> Frame(int days) => Enumerable.Range(0, days)
            .Select(i => new ScheduleDay
            {
                Date = Day0.AddDays(i),
                DisplayName = $"D{i}",
                TotalMinutes = 999, // S0 content: must not leak into the projection
                Tasks = { new ScheduledTask { TenTask = "S0", TenMon = "S0", SoPhut = 999 } },
            }).ToList();

        private static ScheduledItem Item(Guid id, string name, string display, int day, int minutes, string subject = "Toán")
            => new(id, Day0.AddDays(30), name, display, subject, Day0.AddDays(day), minutes);

        private static string[] Rows(ScheduleDay day) => day.Tasks.Select(t => $"{t.TenTask}|{t.TenMon}|{t.SoPhut}").ToArray();

        [Fact]
        public void SameDayChunksOfOneTask_MergeIntoOneRow_AndKeepThePlainNameWhenOnePartIsLeft()
        {
            var days = ScheduleProjection.Project(Frame(2), new[]
            {
                Item(TaskA, "A", "A (Phần 1)", 1, 40),
                Item(TaskA, "A", "A (Phần 2)", 1, 25),
            });

            Assert.Empty(days[0].Tasks);
            Assert.Equal(0, days[0].TotalMinutes);
            Assert.Equal(new[] { "A|Toán|65" }, Rows(days[1]));
            Assert.Equal(65, days[1].TotalMinutes);
        }

        [Fact]
        public void PartsAreNumberedByDate_NotByAllocatorOrder()
        {
            var days = ScheduleProjection.Project(Frame(3), new[]
            {
                Item(TaskA, "A", "A (Phần 1)", 2, 10), // moved past the other two
                Item(TaskA, "A", "A (Phần 2)", 0, 20),
                Item(TaskA, "A", "A (Phần 3)", 1, 30),
            });

            Assert.Equal(new[] { "A (Phần 1)|Toán|20" }, Rows(days[0]));
            Assert.Equal(new[] { "A (Phần 2)|Toán|30" }, Rows(days[1]));
            Assert.Equal(new[] { "A (Phần 3)|Toán|10" }, Rows(days[2]));
        }

        [Fact]
        public void MergeHappensBeforeNumbering()
        {
            var days = ScheduleProjection.Project(Frame(2), new[]
            {
                Item(TaskA, "A", "A (Phần 1)", 1, 10),
                Item(TaskA, "A", "A (Phần 2)", 0, 20),
                Item(TaskA, "A", "A (Phần 3)", 1, 30),
            });

            Assert.Equal(new[] { "A (Phần 1)|Toán|20" }, Rows(days[0]));
            Assert.Equal(new[] { "A (Phần 2)|Toán|40" }, Rows(days[1]));
        }

        [Fact]
        public void TwoTasksWithTheSameName_AreNotMerged()
        {
            var days = ScheduleProjection.Project(Frame(1), new[]
            {
                Item(TaskA, "Bài tập", "Bài tập", 0, 10, "Toán"),
                Item(TaskB, "Bài tập", "Bài tập", 0, 20, "Lý"),
            });

            Assert.Equal(new[] { "Bài tập|Toán|10", "Bài tập|Lý|20" }, Rows(days[0]));
            Assert.Equal(new[] { TaskA, TaskB }, days[0].Tasks.Select(t => t.MaTask));
        }

        [Fact]
        public void TwoTasksWithTheSameName_InOneSubject_KeepTheirOwnId_WhenMergedAndSplit()
        {
            var days = ScheduleProjection.Project(Frame(2), new[]
            {
                Item(TaskA, "Bài tập", "Bài tập (Phần 1)", 0, 10),
                Item(TaskA, "Bài tập", "Bài tập (Phần 2)", 0, 5),
                Item(TaskA, "Bài tập", "Bài tập (Phần 3)", 1, 7),
                Item(TaskB, "Bài tập", "Bài tập", 1, 20),
            });

            Assert.Equal(new[] { (TaskA, 15) }, days[0].Tasks.Select(t => (t.MaTask, t.SoPhut)));
            Assert.Equal(new[] { (TaskA, 7), (TaskB, 20) }, days[1].Tasks.Select(t => (t.MaTask, t.SoPhut)));
        }

        [Fact]
        public void RowsKeepPriorityOrder_AndTheFrameIsCopiedNotMutated()
        {
            var frame = Frame(2);
            // Item order is priority order: B before A.
            var days = ScheduleProjection.Project(frame, new[]
            {
                Item(TaskB, "B", "B", 1, 15),
                Item(TaskA, "A", "A", 1, 50),
            });

            Assert.Equal(new[] { "B|Toán|15", "A|Toán|50" }, Rows(days[1]));
            Assert.Equal(new[] { "D0", "D1" }, days.Select(d => d.DisplayName));
            Assert.All(frame, d => { Assert.Equal(999, d.TotalMinutes); Assert.Single(d.Tasks); });
        }
    }
}
