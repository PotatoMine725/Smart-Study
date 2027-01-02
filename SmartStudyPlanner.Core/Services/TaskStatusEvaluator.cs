using System;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.Services
{
    /// <summary>Trạng thái hiển thị của một bài. Mỗi bài thuộc đúng một nhóm.</summary>
    public enum TaskDisplayStatus
    {
        Safe,
        Warn,
        Urgent,
        Overdue,
        Done
    }

    /// <summary>
    /// Nguồn duy nhất quyết định trạng thái hiển thị. Hàm thuần: ngày tham chiếu do nơi gọi truyền
    /// vào để cả lần tính dùng chung một ngày. Không đọc <see cref="StudyTask.MucDoCanhBao"/> đã lưu.
    /// </summary>
    public static class TaskStatusEvaluator
    {
        public static TaskDisplayStatus Evaluate(bool isCompleted, DateTime deadline, double priorityScore, DateTime today)
        {
            if (isCompleted) return TaskDisplayStatus.Done;
            if (deadline.Date < today.Date) return TaskDisplayStatus.Overdue;
            if (priorityScore >= 80) return TaskDisplayStatus.Urgent;
            if (priorityScore >= 50) return TaskDisplayStatus.Warn;
            return TaskDisplayStatus.Safe;
        }

        /// <summary>Bài chưa xong trễ quá 3 ngày. Điểm của nó là 0 (UrgencyRule) nên lịch bỏ qua nó.</summary>
        public static bool IsTooLateToSchedule(StudyTask task, DateTime today)
            => task.TrangThai != StudyTaskStatus.HoanThanh && (today.Date - task.HanChot.Date).Days > 3;

        public static TaskDisplayStatus Evaluate(StudyTask task, DateTime today)
            => Evaluate(task.TrangThai == StudyTaskStatus.HoanThanh, task.HanChot, task.DiemUuTien, today);
    }
}
