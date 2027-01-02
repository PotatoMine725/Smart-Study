using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services.Strategies;
using SmartStudyPlanner.Services.Telemetry;

namespace SmartStudyPlanner.Services
{
    /// <summary>Starts a study session by task ID, from any page that shows a schedule or a task.</summary>
    public sealed class StudyStarter
    {
        public const string StaleScheduleNotice = "Bài này đã thay đổi. Lịch vừa được cập nhật.";

        private readonly IHocKyRepository _repository;
        private readonly TaskDashboardItemFactory _items;
        private readonly IStudyTelemetry _telemetry;
        private readonly IClock _clock;

        /// <summary>Opens the study window and returns when it closed. The clock is already running.</summary>
        public Action<TaskDashboardItem> ShowSession { get; set; } = item => new Views.FocusWindow(item, autoStart: true).ShowDialog();

        public StudyStarter(IHocKyRepository repository, TaskDashboardItemFactory items, IStudyTelemetry telemetry, IClock clock)
        {
            _repository = repository;
            _items = items;
            _telemetry = telemetry;
            _clock = clock;
        }

        /// <summary>False when the schedule is out of date: the task is gone or already done. Nothing opened then.</summary>
        public async Task<bool> StartAsync(HocKy semester, Guid taskId)
        {
            var subject = semester.DanhSachMonHoc.FirstOrDefault(m => m.DanhSachTask.Any(t => t.MaTask == taskId));
            var task = subject?.DanhSachTask.First(t => t.MaTask == taskId);
            if (task == null || task.IsDeleted || task.TrangThai == StudyTaskStatus.HoanThanh) return false;

            _telemetry.Track("focus_start", new Dictionary<string, string> { ["task"] = task.TenTask });
            ShowSession(_items.Create(task, subject!, TaskStatusEvaluator.Evaluate(task, _clock.Now.Date)));
            await _repository.LuuHocKyAsync(semester);
            return true;
        }
    }
}
