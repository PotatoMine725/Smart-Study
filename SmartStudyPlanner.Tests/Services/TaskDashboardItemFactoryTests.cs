using System;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using Xunit;

namespace SmartStudyPlanner.Tests.Services
{
    public class TaskDashboardItemFactoryTests
    {
        [Theory]
        [InlineData("1h 30p", TaskDisplayStatus.Safe, "Cần thêm 1h 30p")]
        [InlineData("Đã đạt mục tiêu 🎉", TaskDisplayStatus.Warn, "Đã đạt mục tiêu")]
        [InlineData("0 phút", TaskDisplayStatus.Overdue, "Chưa được xếp lịch")]
        [InlineData("0 phút", TaskDisplayStatus.Safe, "Không cần thêm giờ")]
        public void SuggestedTime_ReadsAsOnePhrase(string suggestion, TaskDisplayStatus status, string shown)
            => Assert.Equal(shown, TaskDashboardItemFactory.TimeLine(suggestion, status));
    }
}
