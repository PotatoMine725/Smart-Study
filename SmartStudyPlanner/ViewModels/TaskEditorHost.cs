using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.ViewModels
{
    /// <summary>The side panel that adds and edits tasks, opened from any page and from search.
    /// It never drops typed text without asking.</summary>
    public partial class TaskEditorHost : ObservableObject
    {
        private readonly Func<HocKy, MonHoc, QuanLyTaskViewModel> _createEditor;
        private readonly Func<HocKy, QuanLyMonHocViewModel> _createSubjectForm;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsOpen))]
        private QuanLyTaskViewModel? editor;

        /// <summary>Shown first when the semester has no subject yet.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsOpen))]
        private QuanLyMonHocViewModel? subjectForm;

        /// <summary>The panel asks what to do with unsaved changes.</summary>
        [ObservableProperty] private bool isAsking;

        public bool IsOpen => Editor != null || SubjectForm != null;

        /// <summary>Closing now would lose something the user typed.</summary>
        public bool HasUnsavedInput => Editor?.CoThayDoi == true
            || !string.IsNullOrWhiteSpace(SubjectForm?.TenMon) || !string.IsNullOrWhiteSpace(SubjectForm?.SoTinChi);

        /// <summary>Raised when the panel closed and data may have changed, so pages list again.</summary>
        public event Action? Changed;

        /// <summary>Short message after a save succeeded.</summary>
        public Action<string>? OnNotice { get; set; }

        public TaskEditorHost(Func<HocKy, MonHoc, QuanLyTaskViewModel> createEditor, Func<HocKy, QuanLyMonHocViewModel> createSubjectForm)
        {
            _createEditor = createEditor;
            _createSubjectForm = createSubjectForm;
        }

        public void OpenTask(HocKy semester, MonHoc subject, StudyTask task)
        {
            if (IsOpen) return;
            Show(_createEditor(semester, subject)).SuaTaskCommand.Execute(task);
        }

        /// <summary>Opens a task by its ID. Does nothing when the semester no longer has it.</summary>
        public void OpenTask(HocKy semester, Guid taskId)
        {
            var subject = semester.DanhSachMonHoc.FirstOrDefault(m => m.DanhSachTask.Any(t => t.MaTask == taskId));
            if (subject != null) OpenTask(semester, subject, subject.DanhSachTask.First(t => t.MaTask == taskId));
        }

        /// <param name="subjectId">The subject to start with. The user can pick another one in the form.</param>
        public void OpenNew(HocKy semester, Guid? subjectId)
        {
            if (IsOpen) return;
            var subjects = semester.DanhSachMonHoc.Where(m => !m.IsDeleted).ToList();
            if (subjects.Count == 0)
            {
                OpenSubjectForm(semester);
                return;
            }
            Show(_createEditor(semester, subjects.FirstOrDefault(m => m.MaMonHoc == subjectId) ?? subjects[0])).BatDauBaiMoi();
        }

        private QuanLyTaskViewModel Show(QuanLyTaskViewModel form)
        {
            form.OnDong = RequestClose;
            form.OnDaLuu = message =>
            {
                Close();
                OnNotice?.Invoke(message);
            };
            Editor = form;
            return form;
        }

        private void OpenSubjectForm(HocKy semester)
        {
            var form = _createSubjectForm(semester);
            form.OnNotice = message => OnNotice?.Invoke(message);
            form.OnSubjectEdited = () => OpenNew(semester, null); // on to the task the user wanted to add
            form.MoFormThemCommand.Execute(null);
            form.PropertyChanged += CloseWithSubjectForm;
            SubjectForm = form;
        }

        private void CloseWithSubjectForm(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(QuanLyMonHocViewModel.IsFormOpen) && SubjectForm?.IsFormOpen == false) Close();
        }

        public void RequestClose()
        {
            if (Editor?.ThemTaskCommand.IsRunning == true || SubjectForm?.ThemMonCommand.IsRunning == true) return;
            if (HasUnsavedInput) IsAsking = true;
            else Discard();
        }

        /// <summary>Esc answers the question with "keep editing". Otherwise it closes the panel.</summary>
        public void Escape()
        {
            if (IsAsking) KeepEditing();
            else RequestClose();
        }

        /// <summary>Saves the open form. A second press while saving does nothing.</summary>
        public void Submit()
        {
            IAsyncRelayCommand? save = Editor?.ThemTaskCommand ?? SubjectForm?.ThemMonCommand;
            if (save?.CanExecute(null) != true) return;
            IsAsking = false;
            save.Execute(null);
        }

        [RelayCommand]
        private void Save() => Submit();

        [RelayCommand]
        private void KeepEditing() => IsAsking = false;

        [RelayCommand]
        private void Discard()
        {
            Editor?.HuyThayDoi();
            Close();
        }

        /// <summary>Owner ruling Q-1 on review #114 (2026-10-16): once a delete is saved, a form that edits the
        /// deleted task closes. Otherwise the next save would write the note onto a deleted task.</summary>
        public void CloseIfEditing(Guid taskId)
        {
            if (Editor?.BaiDangSua == taskId) Close();
        }

        private void Close()
        {
            if (SubjectForm != null) SubjectForm.PropertyChanged -= CloseWithSubjectForm;
            IsAsking = false;
            Editor = null;
            SubjectForm = null;
            Changed?.Invoke();
        }
    }
}
