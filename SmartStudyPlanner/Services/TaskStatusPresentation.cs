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
