using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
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
    /// <summary>One subject in the sidebar.</summary>
    public partial class SidebarSubject : ObservableObject
    {
        public SidebarSubject(Guid id) => Id = id;

        public Guid Id { get; }

        [ObservableProperty] private string name = string.Empty;
        [ObservableProperty] private int taskCount;
        [ObservableProperty] private bool isActive;
    }

    /// <summary>The frame around every page: sidebar, page title, saving and changing semester.</summary>
    public partial class ShellViewModel : ObservableObject
    {
        private readonly INavigationService _navigation;
        private readonly IHocKyRepository _repository;
        private readonly IClock _clock;
        private readonly List<INotifyCollectionChanged> _watched = new();

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(OpenPageCommand), nameof(OpenSubjectCommand), nameof(SaveCommand), nameof(ChangeSemesterCommand), nameof(OpenSearchCommand), nameof(NewTaskCommand))]
        private bool hasSemester;

        [ObservableProperty] private string semesterName = "Chưa chọn học kỳ";
        [ObservableProperty] private string semesterSummary = string.Empty;
        [ObservableProperty] private string pageTitle = string.Empty;
        [ObservableProperty] private string pageSubtitle = string.Empty;

        /// <summary>The highlighted sidebar page. Null while one subject is highlighted instead.</summary>
        [ObservableProperty] private AppPage? activePage;

        /// <summary>The window is narrow: the sidebar shows icons only.</summary>
        [ObservableProperty] private bool isCompact;

        /// <summary>The window is too narrow for the text of the search button.</summary>
        [ObservableProperty] private bool isNarrow;

        /// <summary>Short confirmation at the bottom of the window. The window clears it after a while.</summary>
        [ObservableProperty] private string? notice;

        public ObservableCollection<SidebarSubject> Subjects { get; } = new();

        public SearchViewModel Search { get; }
        public TaskEditorHost Editor { get; }

        public ShellViewModel(INavigationService navigation, IHocKyRepository repository, ITaskEditorRepository editorRepository, TaskEditorHost editor, IClock clock)
        {
            _navigation = navigation;
            _repository = repository;
            _clock = clock;
            _navigation.Changed += Refresh;
            Editor = editor;
            Editor.OnNotice = ShowNotice;
            Search = new SearchViewModel(editorRepository, clock, OpenTask);
        }

        [RelayCommand(CanExecute = nameof(HasSemester))]
        private void OpenPage(AppPage page) => _navigation.Navigate(new NavigationRequest(page));

        [RelayCommand(CanExecute = nameof(HasSemester))]
        private void OpenSubject(SidebarSubject subject)
            => _navigation.Navigate(new NavigationRequest(AppPage.Tasks, subject.Id));

        [RelayCommand(CanExecute = nameof(HasSemester))]
        private async Task Save()
        {
            await _repository.LuuHocKyAsync(_navigation.CurrentSemester!);
            ShowNotice("Đã lưu tiến trình.");
        }

        public void ShowNotice(string message)
        {
            Notice = null; // the same message twice in a row shows twice
            Notice = message;
        }

        [RelayCommand(CanExecute = nameof(HasSemester))]
        private Task OpenSearch() => Search.IsOpen ? Task.CompletedTask : Search.OpenAsync(_navigation.CurrentSemester!);

        /// <summary>Adds to the open subject. The form lets the user pick another one.</summary>
        [RelayCommand(CanExecute = nameof(HasSemester))]
        private void NewTask() => Editor.OpenNew(_navigation.CurrentSemester!, _navigation.Current?.SubjectId);

        private void OpenTask(Guid subjectId, Guid taskId)
        {
            var subject = _navigation.CurrentSemester?.DanhSachMonHoc.FirstOrDefault(m => m.MaMonHoc == subjectId);
            var task = subject?.DanhSachTask.FirstOrDefault(t => t.MaTask == taskId);
            if (task != null) Editor.OpenTask(_navigation.CurrentSemester!, subject!, task);
        }

        /// <summary>Runs a shortcut. False when it does not apply, so the key goes on to the control.
        /// While search or the side panel is open, the page behind it gets no shortcut.</summary>
        public bool Run(ShellShortcut shortcut)
        {
            if (shortcut == ShellShortcut.None) return false;
            if (Search.IsOpen)
            {
                if (shortcut == ShellShortcut.Close) Search.Close();
                return true;
            }
            if (Editor.IsOpen)
            {
                if (shortcut == ShellShortcut.Close) Editor.Escape();
                else if (shortcut is ShellShortcut.Save or ShellShortcut.Submit) Editor.Submit();
                return true;
            }

            return shortcut switch
            {
                ShellShortcut.Search => Execute(OpenSearchCommand),
                ShellShortcut.NewTask => Execute(NewTaskCommand),
                ShellShortcut.Save => Execute(SaveCommand),
                _ => false
            };
        }

        private static bool Execute(IRelayCommand command)
        {
            if (!command.CanExecute(null)) return false;
            command.Execute(null);
            return true;
        }

        /// <summary>Setup reloads semesters from the database, so what is in memory is saved first.</summary>
        [RelayCommand(CanExecute = nameof(HasSemester))]
        private async Task ChangeSemester()
        {
            await _repository.LuuHocKyAsync(_navigation.CurrentSemester!);
            _navigation.OpenSetup();
        }

        /// <summary>Reads everything again from the semester. Cheap, so callers need not say what changed.</summary>
        public void Refresh()
        {
            var semester = _navigation.CurrentSemester;
            var current = _navigation.Current;
            Watch(semester);
            HasSemester = semester != null;
            // The task list of the whole semester is the second tab of the subjects page.
            ActivePage = current?.Page != AppPage.Tasks ? current?.Page : current.SubjectId == null ? AppPage.Subjects : null;
            if (semester == null) return;

            var subjects = semester.DanhSachMonHoc.Where(m => !m.IsDeleted).ToList();
            int tasks = subjects.Sum(CountTasks);
            SemesterName = semester.Ten;
            SemesterSummary = $"{subjects.Count} môn · {tasks} bài tập";
            SyncSubjects(subjects, current?.SubjectId);

            var opened = subjects.FirstOrDefault(m => m.MaMonHoc == current?.SubjectId);
            (PageTitle, PageSubtitle) = current?.Page switch
            {
                AppPage.Dashboard => ("Dashboard", $"Hôm nay, {_clock.Now:dd'/'MM'/'yyyy} · {semester.Ten}"),
                AppPage.Subjects => ("Môn học & bài tập", $"{semester.Ten} · {subjects.Count} môn học"),
                AppPage.Tasks when opened != null => (opened.TenMonHoc, $"{opened.SoTinChi} tín chỉ · {CountTasks(opened)} bài tập"),
                AppPage.Tasks when current.SubjectId == null => ("Môn học & bài tập", $"{semester.Ten} · {tasks} bài tập"),
                AppPage.Workload => ("Cân bằng tải", "Trợ lý xếp lịch tự động"),
                AppPage.Analytics => ("Analytics", $"Nhật ký học tập · {semester.Ten}"),
                _ => (string.Empty, string.Empty)
            };
        }

        private static int CountTasks(MonHoc subject) => subject.DanhSachTask.Count(t => !t.IsDeleted);

        // Updates in place so a sidebar button that has keyboard focus is not recreated.
        private void SyncSubjects(List<MonHoc> subjects, Guid? activeId)
        {
            for (int i = 0; i < subjects.Count; i++)
            {
                var item = Subjects.Skip(i).FirstOrDefault(s => s.Id == subjects[i].MaMonHoc);
                if (item == null) Subjects.Insert(i, item = new SidebarSubject(subjects[i].MaMonHoc));
                else if (Subjects.IndexOf(item) != i) Subjects.Move(Subjects.IndexOf(item), i);

                item.Name = subjects[i].TenMonHoc;
                item.TaskCount = CountTasks(subjects[i]);
                item.IsActive = item.Id == activeId;
            }
            while (Subjects.Count > subjects.Count) Subjects.RemoveAt(Subjects.Count - 1);
        }

        private void Watch(HocKy? semester)
        {
            foreach (var collection in _watched) collection.CollectionChanged -= OnCollectionChanged;
            _watched.Clear();
            if (semester == null) return;

            _watched.Add(semester.DanhSachMonHoc);
            _watched.AddRange(semester.DanhSachMonHoc.Select(m => m.DanhSachTask));
            foreach (var collection in _watched) collection.CollectionChanged += OnCollectionChanged;
        }

        private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();
    }
}
