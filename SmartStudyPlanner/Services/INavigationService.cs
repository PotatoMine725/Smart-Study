using System;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.Services
{
    public enum AppPage { Dashboard, Subjects, Tasks, Workload, Analytics }

    /// <summary>Where to go. <see cref="AppPage.Tasks"/> needs a subject; a task ID also selects that task.</summary>
    public sealed record NavigationRequest(AppPage Page, Guid? SubjectId = null, Guid? TaskId = null);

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

    /// <summary>A page that can bring one task into view.</summary>
    public interface ITaskPage
    {
        /// <summary>False when the task is not on this page.</summary>
        bool ShowTask(Guid taskId);
    }
}
