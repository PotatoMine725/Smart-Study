using System;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.Services
{
    public enum AppPage { Dashboard, Subjects, Tasks, Workload, Analytics }

    /// <summary><see cref="Open"/> is everything not done, overdue tasks included.</summary>
    public enum TaskFilter { All, Open, Overdue, Done }

    /// <summary>Where to go. <see cref="AppPage.Tasks"/> without a subject shows the whole semester; with a
    /// task ID that task is brought into view.</summary>
    public sealed record NavigationRequest(AppPage Page, Guid? SubjectId = null, Guid? TaskId = null, TaskFilter Filter = TaskFilter.All);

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

        /// <summary>False when no semester is open or the subject is no longer in it.</summary>
        bool Navigate(NavigationRequest request);

        void OpenSemester(HocKy semester);
        void OpenSetup();

        /// <summary>Goes to the previous page, or to Dashboard when there is none.</summary>
        void GoBack();

        /// <summary>Call after an edit the collections do not report, such as renaming a subject.</summary>
        void NotifySemesterEdited();
    }

    /// <summary>A page that can filter its tasks and bring one into view.</summary>
    public interface ITaskPage
    {
        void Open(NavigationRequest request);
    }
}
