using System;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using Xunit;

namespace SmartStudyPlanner.Tests.Services
{
    public class TaskStatusEvaluatorTests
    {
        private static readonly DateTime Today = new(2026, 12, 29);

        [Theory]
        [InlineData(0, 0, TaskDisplayStatus.Safe)]
        [InlineData(0, 49.99, TaskDisplayStatus.Safe)]
        [InlineData(0, 50, TaskDisplayStatus.Warn)]
        [InlineData(0, 79.99, TaskDisplayStatus.Warn)]
        [InlineData(0, 80, TaskDisplayStatus.Urgent)]
        [InlineData(1, 0, TaskDisplayStatus.Safe)]
        [InlineData(1, 49.99, TaskDisplayStatus.Safe)]
        [InlineData(1, 50, TaskDisplayStatus.Warn)]
        [InlineData(1, 79.99, TaskDisplayStatus.Warn)]
        [InlineData(1, 80, TaskDisplayStatus.Urgent)]
        [InlineData(-1, 0, TaskDisplayStatus.Overdue)]
        [InlineData(-1, 49.99, TaskDisplayStatus.Overdue)]
        [InlineData(-1, 50, TaskDisplayStatus.Overdue)]
        [InlineData(-1, 79.99, TaskDisplayStatus.Overdue)]
        [InlineData(-1, 80, TaskDisplayStatus.Overdue)]
        public void OpenTask_DeadlineDayThenScore(int dueOffsetDays, double score, TaskDisplayStatus expected)
            => Assert.Equal(expected, TaskStatusEvaluator.Evaluate(false, Today.AddDays(dueOffsetDays), score, Today));

        [Theory]
        [InlineData(-200, 0)]
        [InlineData(-1, 100)]
        [InlineData(0, 80)]
        [InlineData(5, 0)]
        public void CompletedTask_IsDone_EvenWhenLate(int dueOffsetDays, double score)
            => Assert.Equal(TaskDisplayStatus.Done, TaskStatusEvaluator.Evaluate(true, Today.AddDays(dueOffsetDays), score, Today));

        [Fact]
        public void TimeOfDay_IsIgnored_OnBothSides()
        {
            // Hạn 00:00 hôm nay, xét lúc 23:59 cùng ngày: chưa quá hạn.
            Assert.Equal(TaskDisplayStatus.Safe,
                TaskStatusEvaluator.Evaluate(false, Today, 0, Today.AddHours(23).AddMinutes(59)));
            // Hạn 23:59 hôm qua, xét lúc 00:00: đã quá hạn.
            Assert.Equal(TaskDisplayStatus.Overdue,
                TaskStatusEvaluator.Evaluate(false, Today.AddMinutes(-1), 0, Today));
        }

        [Fact]
        public void TaskOverload_IgnoresStoredLabel()
        {
            var task = new StudyTask("K1", Today.AddDays(-10), LoaiCongViec.BaiTapVeNha, 2) { MucDoCanhBao = "An toàn" };
            Assert.Equal(TaskDisplayStatus.Overdue, TaskStatusEvaluator.Evaluate(task, Today));
        }

        [Theory]
        [InlineData(TaskDisplayStatus.Done, "Đã xong", "SeverityDone")]
        [InlineData(TaskDisplayStatus.Overdue, "Quá hạn", "SeverityOverdue")]
        [InlineData(TaskDisplayStatus.Urgent, "Khẩn cấp", "SeverityUrgent")]
        [InlineData(TaskDisplayStatus.Warn, "Chú ý", "SeverityWarn")]
        [InlineData(TaskDisplayStatus.Safe, "An toàn", "SeveritySafe")]
        public void Presentation_MapsLabelAndBrush(TaskDisplayStatus status, string label, string brushKey)
        {
            Assert.Equal(label, TaskStatusPresentation.Label(status));
            Assert.Equal(brushKey, TaskStatusPresentation.BrushKey(status.ToString()));
        }

        [Theory]
        [InlineData("Unknown")]
        [InlineData(null)]
        public void Presentation_UnknownKey_NeverLooksSafe(string? key)
            => Assert.Equal("SeverityDone", TaskStatusPresentation.BrushKey(key));
    }
}
