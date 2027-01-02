using System;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.Services
{
    public enum AppPage { Dashboard, Subjects, Tasks, Workload, Analytics }

    public enum TaskIntent { Show, Edit, New }

    /// <summary><see cref="Open"/> is everything not done, overdue tasks included.</summary>
    public enum TaskFilter { All, Open, Overdue, Done }

    /// <summary>Where to go. <see cref="AppPage.Tasks"/> without a subject shows the whole semester; with a
    /// task ID that task is selected or edited, and <see cref="TaskIntent.New"/> starts an empty form.</summary>
    public sealed record NavigationRequest(AppPage Page, Guid? SubjectId = null, Guid? TaskId = null,
        TaskIntent Intent = TaskIntent.Show, TaskFilter Filter = TaskFilter.All);

    /// <summary>Moves between the pages of the current semester. Pages kept in history are the same
    /// objects, so their tabs, scroll position and selection are still there on the way back.</summary>
    public interface INavigationService
    {
        /// <summary>Null until a semester is opened from Setup.</summary>
        HocKy? CurrentSemester { get; }

        /// <summary>The page on screen, or null while Setup is shown.</summary>
        NavigationRequest? Current { get; }

        /// <summary>Raised after the page changed and after <see cref="NotifySemesterEdited"/>.</summary>
        event Action? Changed;

        /// <summary>The form on the current page, if that page has one.</summary>
        IFormPage? CurrentForm { get; }

        /// <summary>False when no semester is open or the subject is no longer in it.</summary>
        bool Navigate(NavigationRequest request);

        void OpenSemester(HocKy semester);
        void OpenSetup();

        /// <summary>Goes to the previous page, or to Dashboard when there is none.</summary>
        void GoBack();

        /// <summary>Call after an edit the collections do not report, such as renaming a subject.</summary>
        void NotifySemesterEdited();
    }

    /// <summary>A page that can filter its tasks, bring one into view, edit it, or start a new one.</summary>
    public interface ITaskPage
    {
        void Open(NavigationRequest request);
    }

    /// <summary>A page with a form that Ctrl+S and Ctrl+Enter can save.</summary>
    public interface IFormPage
    {
        bool HasDraft { get; }
        void Submit();
    }
}
