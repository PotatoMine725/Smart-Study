using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Strategies;

namespace SmartStudyPlanner.ViewModels
{
    /// <param name="Id">Null means every subject of the semester.</param>
    public sealed record SubjectOption(Guid? Id, string Name);

    public sealed record FilterOption(TaskFilter Filter, string Label);

    public sealed record TaskRowItem(MonHoc Subject, StudyTask Task, string Name, string SubjectName,
        string Details, string Score, string Status, bool IsDone);

    /// <summary>The tasks of the semester or of one subject, filtered by status, highest priority first.</summary>
    public partial class TaskListViewModel : ObservableObject
    {
        private readonly HocKy _semester;
        private readonly IHocKyRepository _repository;
        private readonly IDecisionEngine _engine;
        private readonly IClock _clock;
        private readonly Func<MonHoc, QuanLyTaskViewModel> _createEditor;
        private bool _refreshing;

        [ObservableProperty] private SubjectOption? selectedSubject;
        [ObservableProperty] private FilterOption selectedFilter = Filters[0];
        [ObservableProperty] private TaskRowItem? selectedRow;
        [ObservableProperty] private string countText = string.Empty;
        [ObservableProperty] private bool isEmpty;

        /// <summary>The form being filled in, or null while the list is shown.</summary>
        [ObservableProperty] private QuanLyTaskViewModel? editor;

        public static IReadOnlyList<FilterOption> Filters { get; } = new FilterOption[]
        {
            new(TaskFilter.All, "Mọi trạng thái"),
            new(TaskFilter.Open, "Chưa xong"),
            new(TaskFilter.Overdue, "Quá hạn"),
            new(TaskFilter.Done, "Đã hoàn thành")
        };

        public Guid? SubjectId { get; }
        public ObservableCollection<SubjectOption> Subjects { get; } = new();
        public ObservableCollection<TaskRowItem> Rows { get; } = new();

        /// <summary>Called when the user picks another subject.</summary>
        public Action<NavigationRequest>? OnNavigate { get; set; }

        /// <summary>Short message after a save succeeded.</summary>
        public Action<string>? OnNotice { get; set; }

        /// <summary>Asks before a delete. Without it nothing is deleted.</summary>
        public Func<string, bool>? Confirm { get; set; }

        public TaskListViewModel(HocKy semester, Guid? subjectId, IHocKyRepository repository, IDecisionEngine engine, IClock clock,
            Func<MonHoc, QuanLyTaskViewModel> createEditor)
        {
            _semester = semester;
            SubjectId = subjectId;
            _repository = repository;
            _engine = engine;
            _clock = clock;
            _createEditor = createEditor;
            Refresh();
        }

        /// <summary>Recomputes scores and labels and lists the tasks again. Saves nothing.</summary>
        public void Refresh()
        {
            _refreshing = true;
            var today = _clock.Now.Date;
            var subjects = _semester.DanhSachMonHoc.Where(m => !m.IsDeleted).ToList();

            var options = subjects.Select(m => new SubjectOption(m.MaMonHoc, m.TenMonHoc)).Prepend(new SubjectOption(null, "Tất cả môn")).ToList();
            if (!Subjects.SequenceEqual(options))
            {
                Subjects.Clear();
                foreach (var option in options) Subjects.Add(option);
            }
            SelectedSubject = Subjects.FirstOrDefault(s => s.Id == SubjectId);

            var found = new List<(MonHoc Subject, StudyTask Task, TaskDisplayStatus Status)>();
            foreach (var subject in subjects)
                foreach (var task in subject.DanhSachTask.Where(t => !t.IsDeleted))
                {
                    task.DiemUuTien = _engine.CalculatePriority(task, subject);
                    var status = TaskStatusEvaluator.Evaluate(task, today);
                    task.MucDoCanhBao = TaskStatusPresentation.Label(status);
                    if ((SubjectId == null || subject.MaMonHoc == SubjectId) && Matches(status)) found.Add((subject, task, status));
                }

            Guid? selected = SelectedRow?.Task.MaTask;
            Rows.Clear();
            foreach (var (subject, task, status) in found
                         .OrderBy(f => f.Status == TaskDisplayStatus.Done).ThenByDescending(f => f.Task.DiemUuTien).ThenBy(f => f.Task.HanChot))
                Rows.Add(new TaskRowItem(subject, task, task.TenTask, subject.TenMonHoc,
                    $"{TaskKindLabels.Of(task.LoaiTask)}  ·  Hạn {task.HanChot:dd'/'MM'/'yyyy}  ·  Độ khó {task.DoKho}/5",
                    $"Ưu tiên {task.DiemUuTien:0.##}", task.MucDoCanhBao, status == TaskDisplayStatus.Done));
            SelectedRow = Rows.FirstOrDefault(r => r.Task.MaTask == selected);
            CountText = $"{Rows.Count} bài · Theo điểm ưu tiên";
            IsEmpty = Rows.Count == 0;
            _refreshing = false;
        }

        private bool Matches(TaskDisplayStatus status) => SelectedFilter.Filter switch
        {
            TaskFilter.Open => status != TaskDisplayStatus.Done,
            TaskFilter.Overdue => status == TaskDisplayStatus.Overdue,
            TaskFilter.Done => status == TaskDisplayStatus.Done,
            _ => true
        };

        partial void OnSelectedFilterChanged(FilterOption value) => Refresh();

        partial void OnSelectedSubjectChanged(SubjectOption? value)
        {
            if (!_refreshing && value != null && value.Id != SubjectId)
                OnNavigate?.Invoke(new NavigationRequest(AppPage.Tasks, value.Id, Filter: SelectedFilter.Filter));
        }

        /// <summary>Shows what a navigation asked for.</summary>
        public void Open(NavigationRequest request)
        {
            if (request.Intent == TaskIntent.New)
            {
                StartNew();
                return;
            }
            SelectedFilter = Filters.First(f => f.Filter == request.Filter);
            SelectedRow = Rows.FirstOrDefault(r => r.Task.MaTask == request.TaskId);
            if (request.Intent == TaskIntent.Edit && SelectedRow != null) EditCommand.Execute(SelectedRow);
            else if (request.TaskId != null) CloseEditorWithoutDraft();
        }

        private void StartNew()
        {
            if (Editor?.CoNhapLieu == true) return; // keep what is being typed
            if (_semester.DanhSachMonHoc.FirstOrDefault(m => m.MaMonHoc == SubjectId) is { } subject) OpenEditor(subject);
        }

        private QuanLyTaskViewModel OpenEditor(MonHoc subject)
        {
            var form = _createEditor(subject);
            form.OnDong = () => Editor = null;
            form.OnDaLuu = message =>
            {
                Editor = null;
                Refresh();
                OnNotice?.Invoke(message);
            };
            Editor = form;
            return form;
        }

        private void CloseEditorWithoutDraft()
        {
            if (Editor?.CoNhapLieu == false) Editor = null;
        }

        [RelayCommand]
        private async Task Edit(TaskRowItem row)
        {
            if (Editor?.BaiDangSua == row.Task.MaTask) return;
            await OpenEditor(row.Subject).SuaTaskCommand.ExecuteAsync(row.Task);
        }

        [RelayCommand]
        private async Task Complete(TaskRowItem row)
        {
            if (row.Task.TrangThai == StudyTaskStatus.HoanThanh) return;
            string before = row.Task.TrangThai;
            row.Task.TrangThai = StudyTaskStatus.HoanThanh;
            try
            {
                await _repository.LuuHocKyAsync(_semester);
            }
            catch
            {
                row.Task.TrangThai = before;
                Refresh();
                throw;
            }
            Refresh();
            OnNotice?.Invoke("Đã hoàn thành bài.");
        }

        [RelayCommand]
        private async Task Delete(TaskRowItem row)
        {
            if (Confirm?.Invoke($"Xóa bài \"{row.Name}\" của môn {row.SubjectName}?\nGhi chú và liên kết của bài cũng bị xóa.") != true) return;

            var tasks = row.Subject.DanhSachTask;
            int index = tasks.IndexOf(row.Task);
            if (index < 0) return;
            tasks.RemoveAt(index);
            try
            {
                await _repository.LuuHocKyAsync(_semester);
            }
            catch
            {
                // A rejected save already put the task back.
                if (tasks.All(t => t.MaTask != row.Task.MaTask)) tasks.Insert(Math.Min(index, tasks.Count), row.Task);
                Refresh();
                throw;
            }

            // Owner ruling Q-1 on review #114 (2026-10-16): once the delete is saved, a form that edits the
            // deleted task closes. Otherwise the next click would save the note onto a deleted task.
            if (Editor?.BaiDangSua == row.Task.MaTask) Editor = null;
            Refresh();
            OnNotice?.Invoke("Đã xóa bài.");
        }
    }
}
