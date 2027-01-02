using System;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Threading;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using Xunit;

namespace SmartStudyPlanner.Tests.Services
{
    public class AppNavigationServiceTests
    {
        private sealed class TaskPage : Page, ITaskPage
        {
            public NavigationRequest? Request;
            public Guid? Shown => Request?.TaskId;
            public void Open(NavigationRequest request) => Request = request;
        }

        private sealed class Setup
        {
            public readonly Frame Frame = new();
            public readonly HocKy Semester = new("HK1", new DateTime(2026, 9, 1));
            public readonly MonHoc A = new("Môn A", 3);
            public readonly MonHoc B = new("Môn B", 2);
            public readonly AppNavigationService Nav = new((r, _) => r.Page == AppPage.Tasks ? new TaskPage() : new Page(), () => new Page());
            public int Changed;

            public Setup()
            {
                Semester.DanhSachMonHoc.Add(A);
                Semester.DanhSachMonHoc.Add(B);
                Nav.Attach(Frame);
                Nav.Changed += () => Changed++;
            }

            public void Go(Action step) { step(); Pump(); }
            public void Go(NavigationRequest request) => Go(() => Assert.True(Nav.Navigate(request)));
        }

        [Fact]
        public void Navigate_NeedsASemester()
            => RunSta(() =>
            {
                var s = new Setup();
                s.Go(s.Nav.OpenSetup);
                Assert.False(s.Nav.Navigate(new(AppPage.Dashboard)));
                Assert.Null(s.Nav.Current);
            });

        [Fact]
        public void OpenSemester_ShowsDashboard_AndLeavesNoWayBackToSetup()
            => RunSta(() =>
            {
                var s = new Setup();
                s.Go(s.Nav.OpenSetup);
                int before = s.Changed;
                s.Go(() => s.Nav.OpenSemester(s.Semester));

                Assert.Same(s.Semester, s.Nav.CurrentSemester);
                Assert.Equal(AppPage.Dashboard, s.Nav.Current!.Page);
                Assert.False(s.Frame.CanGoBack);
                Assert.True(s.Changed > before);
            });

        [Fact]
        public void GoBack_ReturnsTheSamePageObject_SoScrollAndSelectionSurvive()
            => RunSta(() =>
            {
                var s = new Setup();
                s.Go(() => s.Nav.OpenSemester(s.Semester));
                s.Go(new NavigationRequest(AppPage.Subjects));
                object subjects = s.Frame.Content;
                s.Go(new NavigationRequest(AppPage.Tasks, s.A.MaMonHoc));
                Assert.Equal(s.A.MaMonHoc, s.Nav.Current!.SubjectId);

                s.Go(s.Nav.GoBack);
                Assert.Same(subjects, s.Frame.Content);
                Assert.Equal(AppPage.Subjects, s.Nav.Current!.Page);
            });

        [Fact]
        public void GoBack_WithNoHistory_GoesToDashboard()
            => RunSta(() =>
            {
                var s = new Setup();
                s.Go(() => s.Nav.OpenSemester(s.Semester));
                s.Go(new NavigationRequest(AppPage.Tasks, s.A.MaMonHoc));
                s.Go(s.Nav.GoBack);
                s.Go(s.Nav.GoBack);
                Assert.Equal(AppPage.Dashboard, s.Nav.Current!.Page);
            });

        [Fact]
        public void Tasks_WithATaskId_AsksThePageToShowIt_AlsoWhenThatSubjectIsAlreadyOpen()
            => RunSta(() =>
            {
                var s = new Setup();
                var first = Guid.NewGuid();
                var second = Guid.NewGuid();
                s.Go(() => s.Nav.OpenSemester(s.Semester));
                s.Go(new NavigationRequest(AppPage.Tasks, s.A.MaMonHoc, first));
                var page = (TaskPage)s.Frame.Content;
                Assert.Equal(first, page.Shown);

                s.Go(new NavigationRequest(AppPage.Tasks, s.A.MaMonHoc, second));
                Assert.Same(page, s.Frame.Content);
                Assert.Equal(second, page.Shown);
            });

        [Fact]
        public void Tasks_WithoutASubject_ShowsTheWholeSemester_WithTheAskedFilter()
            => RunSta(() =>
            {
                var s = new Setup();
                s.Go(() => s.Nav.OpenSemester(s.Semester));
                s.Go(new NavigationRequest(AppPage.Tasks, Filter: TaskFilter.Overdue));
                Assert.Equal(TaskFilter.Overdue, ((TaskPage)s.Frame.Content).Request!.Filter);
            });

        [Fact]
        public void RemovedSubject_CannotBeOpened_AndIsSkippedWhenGoingBack()
            => RunSta(() =>
            {
                var s = new Setup();
                s.Go(() => s.Nav.OpenSemester(s.Semester));
                s.Go(new NavigationRequest(AppPage.Tasks, s.A.MaMonHoc));
                s.Go(new NavigationRequest(AppPage.Subjects));
                s.Semester.DanhSachMonHoc.Remove(s.A);

                Assert.False(s.Nav.Navigate(new(AppPage.Tasks, s.A.MaMonHoc)));
                s.Go(s.Nav.GoBack);
                Assert.Equal(AppPage.Subjects, s.Nav.Current!.Page);
            });

        [Fact]
        public void OpeningAnotherSemester_DropsTheOldHistory()
            => RunSta(() =>
            {
                var s = new Setup();
                s.Go(() => s.Nav.OpenSemester(s.Semester));
                s.Go(new NavigationRequest(AppPage.Subjects));
                s.Go(s.Nav.OpenSetup);
                Assert.Same(s.Semester, s.Nav.CurrentSemester); // sidebar still leads back

                var other = new HocKy("HK2", new DateTime(2027, 2, 1));
                s.Go(() => s.Nav.OpenSemester(other));
                Assert.Same(other, s.Nav.CurrentSemester);
                Assert.False(s.Frame.CanGoBack);
            });

        [Fact]
        public void LeavingSetupFromTheSidebar_DoesNotKeepSetupInHistory()
            => RunSta(() =>
            {
                var s = new Setup();
                s.Go(() => s.Nav.OpenSemester(s.Semester));
                s.Go(s.Nav.OpenSetup);
                s.Go(new NavigationRequest(AppPage.Subjects));
                s.Go(s.Nav.GoBack);
                Assert.Equal(AppPage.Dashboard, s.Nav.Current!.Page);
            });

        [Fact]
        public void BackAfterARemovedSubject_ReachesThePageBeforeIt()
            => RunSta(() =>
            {
                var s = new Setup();
                s.Go(() => s.Nav.OpenSemester(s.Semester));
                s.Go(new NavigationRequest(AppPage.Tasks, s.A.MaMonHoc));
                s.Go(new NavigationRequest(AppPage.Analytics));
                s.Semester.DanhSachMonHoc.Remove(s.A);

                s.Go(s.Nav.GoBack);
                Assert.Equal(AppPage.Subjects, s.Nav.Current!.Page);
                s.Go(s.Nav.GoBack);
                Assert.Equal(AppPage.Dashboard, s.Nav.Current!.Page);
            });

        [Fact]
        public void OpeningTheCurrentPageAgain_AddsNoStepToHistory()
            => RunSta(() =>
            {
                var s = new Setup();
                s.Go(() => s.Nav.OpenSemester(s.Semester));
                s.Go(new NavigationRequest(AppPage.Analytics));
                s.Go(new NavigationRequest(AppPage.Analytics));
                s.Go(s.Nav.OpenSetup);
                s.Go(s.Nav.OpenSetup);
                s.Go(new NavigationRequest(AppPage.Subjects));

                s.Go(s.Nav.GoBack);
                Assert.Equal(AppPage.Analytics, s.Nav.Current!.Page);
                s.Go(s.Nav.GoBack);
                Assert.Equal(AppPage.Dashboard, s.Nav.Current!.Page);
            });

        private static void Pump()
            => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static void RunSta(Action action)
        {
            Exception? error = null;
            var thread = new Thread(() => { try { action(); } catch (Exception e) { error = e; } finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); } });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw new Xunit.Sdk.XunitException(error.ToString());
        }
    }
}
