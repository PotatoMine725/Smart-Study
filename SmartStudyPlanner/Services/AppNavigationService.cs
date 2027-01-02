using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using System.Windows.Navigation;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.Services
{
    /// <summary><see cref="INavigationService"/> on top of the main window's Frame.</summary>
    public sealed class AppNavigationService : INavigationService
    {
        private readonly Func<NavigationRequest, HocKy, Page> _createPage;
        private readonly Func<Page> _createSetup;
        private readonly ConditionalWeakTable<object, NavigationRequest> _requests = new();
        private Frame? _frame;
        private bool _setupShown;
        private bool _dropHistory;
        private bool _opening; // a page was opened, as opposed to going back

        public AppNavigationService(Func<NavigationRequest, HocKy, Page> createPage, Func<Page> createSetup)
        {
            _createPage = createPage;
            _createSetup = createSetup;
        }

        public HocKy? CurrentSemester { get; private set; }
        public NavigationRequest? Current { get; private set; }
        public event Action? Changed;

        public void Attach(Frame frame)
        {
            _frame = frame;
            frame.Navigated += OnNavigated;
        }

        public void OpenSetup()
        {
            _opening = true;
            _frame?.Navigate(_createSetup());
        }

        public void OpenSemester(HocKy semester)
        {
            CurrentSemester = semester;
            _dropHistory = true;
            Show(new NavigationRequest(AppPage.Dashboard), semester);
        }

        public bool Navigate(NavigationRequest request)
        {
            if (CurrentSemester is not { } semester || !Exists(request)) return false;

            if (request.Page == AppPage.Tasks && Current?.Page == AppPage.Tasks && Current.SubjectId == request.SubjectId)
            {
                Open(_frame?.Content, request);
                return true;
            }

            Show(request, semester);
            return true;
        }

        public void GoBack()
        {
            if (_frame?.CanGoBack == true) _frame.GoBack();
            else Navigate(new NavigationRequest(AppPage.Dashboard));
        }

        public void NotifySemesterEdited() => Changed?.Invoke();

        private void Show(NavigationRequest request, HocKy semester)
        {
            var page = _createPage(request, semester);
            _requests.Add(page, request);
            _opening = true;
            _frame?.Navigate(page);
            Open(page, request);
        }

        private static void Open(object? page, NavigationRequest request)
        {
            if (page is ITaskPage tasks) tasks.Open(request);
        }

        private bool Exists(NavigationRequest request)
            => request.Page != AppPage.Tasks || request.SubjectId == null
               || CurrentSemester!.DanhSachMonHoc.Any(m => m.MaMonHoc == request.SubjectId && !m.IsDeleted);

        private void OnNavigated(object sender, NavigationEventArgs e)
        {
            bool fromSetup = _setupShown;
            var previous = Current;
            _setupShown = e.Content == null || !_requests.TryGetValue(e.Content, out _);
            Current = !_setupShown && _requests.TryGetValue(e.Content!, out var request) ? request : null;

            // Setup is a door, not a stop: Back never returns to it. The same page opened twice and a removed
            // subject leave no step either. A new semester starts a new history.
            if (_dropHistory)
            {
                _dropHistory = false;
                while (_frame!.CanGoBack) _frame.RemoveBackEntry();
            }
            else if (_opening && (fromSetup || (previous != null && (previous == Current || !Exists(previous)))) && _frame!.CanGoBack)
            {
                _frame.RemoveBackEntry();
            }

            _opening = false;

            if (Current != null && !Exists(Current))
            {
                Show(new NavigationRequest(AppPage.Subjects), CurrentSemester!);
                return;
            }
            Changed?.Invoke();
        }
    }
}
