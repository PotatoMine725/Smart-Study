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
    public sealed record SearchResultItem(Guid SubjectId, Guid TaskId, string Name, string Subject, string Due, string Status);

    /// <summary>The search box over the current semester.</summary>
    public partial class SearchViewModel : ObservableObject
    {
        private readonly ITaskEditorRepository _notesRepository;
        private readonly IClock _clock;
        private readonly Action<Guid, Guid> _openTask;
        private HocKy? _semester;
        private IReadOnlyDictionary<Guid, string> _notes = new Dictionary<Guid, string>();

        [ObservableProperty] private bool isOpen;
        [ObservableProperty] private string query = string.Empty;
        [ObservableProperty] private int selectedIndex = -1;
        [ObservableProperty] private bool showNoResults;

        public ObservableCollection<SearchResultItem> Results { get; } = new();

        /// <param name="openTask">Receives the subject ID and the task ID.</param>
        public SearchViewModel(ITaskEditorRepository notesRepository, IClock clock, Action<Guid, Guid> openTask)
        {
            _notesRepository = notesRepository;
            _clock = clock;
            _openTask = openTask;
        }

        /// <summary>Opens at once; matches in notes appear when the notes have been read.</summary>
        public async Task OpenAsync(HocKy semester)
        {
            _semester = semester;
            var opening = _notes = new Dictionary<Guid, string>();
            Query = string.Empty;
            Update();
            IsOpen = true;

            var ids = semester.DanhSachMonHoc.SelectMany(m => m.DanhSachTask).Select(t => t.MaTask).ToList();
            var notes = await _notesRepository.GetNotesAsync(ids);
            if (!ReferenceEquals(_notes, opening)) return; // opened again in the meantime
            _notes = notes;
            var selected = SelectedIndex >= 0 ? Results[SelectedIndex].TaskId : (Guid?)null;
            Update();
            if (Results.FirstOrDefault(r => r.TaskId == selected) is { } same) SelectedIndex = Results.IndexOf(same);
        }

        [RelayCommand]
        public void Close() => IsOpen = false;

        public void Move(int step)
        {
            if (Results.Count > 0) SelectedIndex = Math.Clamp(SelectedIndex + step, 0, Results.Count - 1);
        }

        [RelayCommand]
        private void OpenSelected()
        {
            if (SelectedIndex < 0 || SelectedIndex >= Results.Count) return;
            var item = Results[SelectedIndex];
            Close();
            _openTask(item.SubjectId, item.TaskId);
        }

        partial void OnQueryChanged(string value) => Update();

        private void Update()
        {
            Results.Clear();
            if (_semester != null)
                foreach (var (subject, task) in TaskSearch.Find(_semester, _notes, Query))
                    Results.Add(new SearchResultItem(subject.MaMonHoc, task.MaTask, task.TenTask, subject.TenMonHoc,
                        $"{task.HanChot:dd'/'MM'/'yyyy}", TaskStatusPresentation.Label(TaskStatusEvaluator.Evaluate(task, _clock.Now.Date))));
            SelectedIndex = Results.Count > 0 ? 0 : -1;
            ShowNoResults = Results.Count == 0 && !string.IsNullOrWhiteSpace(Query);
        }
    }
}
