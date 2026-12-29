using System;
using System.Collections.Generic;
using System.Linq;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.Services
{
    /// <summary>Ánh xạ <see cref="TaskDisplayStatus"/> sang chữ và key màu của WPF.</summary>
    public static class TaskStatusPresentation
    {
        public static string Label(TaskDisplayStatus status) => status switch
        {
            TaskDisplayStatus.Done => "Đã xong",
            TaskDisplayStatus.Overdue => "Quá hạn",
            TaskDisplayStatus.Urgent => "Khẩn cấp",
            TaskDisplayStatus.Warn => "Chú ý",
            _ => "An toàn"
        };

        /// <summary>Dòng báo các bài mà lịch bỏ qua vì trễ quá 3 ngày. Null khi không có bài nào.</summary>
        public static string? LateTasksLine(IEnumerable<StudyTask> tasks, DateTime today)
        {
            int count = tasks.Count(t => TaskStatusEvaluator.IsTooLateToSchedule(t, today));
            return count == 0 ? null : $"{count} bài trễ quá 3 ngày chưa được xếp lịch";
        }

        /// <summary>Key màu trong SubjectPalette.xaml. Key lạ dùng màu trung tính, không dùng màu An toàn.</summary>
        public static string BrushKey(string? statusKey) => statusKey switch
        {
            nameof(TaskDisplayStatus.Overdue) => "SeverityOverdue",
            nameof(TaskDisplayStatus.Urgent) => "SeverityUrgent",
            nameof(TaskDisplayStatus.Warn) => "SeverityWarn",
            nameof(TaskDisplayStatus.Safe) => "SeveritySafe",
            _ => "SeverityDone"
        };
    }
}
