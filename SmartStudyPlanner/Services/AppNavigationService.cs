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

        public AppNavigationService(Func<NavigationRequest, HocKy, Page> createPage, Func<Page> createSetup)
        {
            _createPage = createPage;
            _createSetup = createSetup;
        }

        public HocKy? CurrentSemester { get; private set; }
        public NavigationRequest? Current { get; private set; }
        public IFormPage? CurrentForm => _frame?.Content as IFormPage;
        public event Action? Changed;

        public void Attach(Frame frame)
        {
            _frame = frame;
            frame.Navigated += OnNavigated;
        }

        public void OpenSetup() => _frame?.Navigate(_createSetup());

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
            _frame?.Navigate(page);
            Open(page, request);
        }

        private static void Open(object? page, NavigationRequest request)
        {
            if (page is ITaskPage tasks && (request.TaskId != null || request.Intent == TaskIntent.New))
                tasks.Open(request.TaskId, request.Intent);
        }

        private bool Exists(NavigationRequest request)
            => request.Page != AppPage.Tasks
               || CurrentSemester!.DanhSachMonHoc.Any(m => m.MaMonHoc == request.SubjectId && !m.IsDeleted);

        private void OnNavigated(object sender, NavigationEventArgs e)
        {
            bool fromSetup = _setupShown;
            _setupShown = e.Content == null || !_requests.TryGetValue(e.Content, out _);
            Current = !_setupShown && _requests.TryGetValue(e.Content!, out var request) ? request : null;

            // Setup is a door, not a stop: Back never returns to it. A new semester starts a new history.
            if (_dropHistory)
            {
                _dropHistory = false;
                while (_frame!.CanGoBack) _frame.RemoveBackEntry();
            }
            else if (fromSetup && !_setupShown && _frame!.CanGoBack)
            {
                _frame.RemoveBackEntry();
            }

            if (Current != null && !Exists(Current))
            {
                Show(new NavigationRequest(AppPage.Subjects), CurrentSemester!);
                return;
            }
            Changed?.Invoke();
        }
    }
}
