using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Tests.TestDoubles;
using SmartStudyPlanner.ViewModels;
using Xunit;

namespace SmartStudyPlanner.Tests.ViewModels
{
    public class ShellViewModelTests
    {
        private sealed class FakeNavigation : INavigationService
        {
            public HocKy? CurrentSemester { get; set; }
            public NavigationRequest? Current { get; set; }
            public event Action? Changed;
            public readonly List<NavigationRequest> Requests = new();
            public int SetupOpened;
            public bool Navigate(NavigationRequest request) { Requests.Add(request); Current = request; Changed?.Invoke(); return true; }
            public void OpenSemester(HocKy semester) { CurrentSemester = semester; Navigate(new(AppPage.Dashboard)); }
            public void OpenSetup() { SetupOpened++; Current = null; Changed?.Invoke(); }
            public void GoBack() { }
            public void NotifySemesterEdited() => Changed?.Invoke();
        }

        private sealed class FailableRepository : IHocKyRepository
        {
            public int SaveCount;
            public bool Fail;
            public Task<List<HocKy>> LayDanhSachHocKyAsync(CancellationToken ct = default) => Task.FromResult(new List<HocKy>());
            public Task LuuHocKyAsync(HocKy hocKy, CancellationToken ct = default)
            {
                if (Fail) throw new InvalidOperationException("save failed");
                SaveCount++;
                return Task.CompletedTask;
            }
        }

        private static (ShellViewModel Vm, FakeNavigation Nav, HocKy Semester, FailableRepository Repo) Create()
        {
            var semester = new HocKy("HK1", new DateTime(2026, 9, 1));
            foreach (var (name, credits, tasks) in new[] { ("Môn A", 3, 2), ("Môn B", 2, 0) })
            {
                var subject = new MonHoc(name, credits);
                for (int i = 0; i < tasks; i++) subject.DanhSachTask.Add(new StudyTask($"T{i}", new DateTime(2026, 12, 30), LoaiCongViec.BaiTapVeNha, 2));
                semester.DanhSachMonHoc.Add(subject);
            }
            var nav = new FakeNavigation();
            var repo = new FailableRepository();
            var vm = new ShellViewModel(nav, repo, new FakeClock(2026, 12, 29));
            return (vm, nav, semester, repo);
        }

        [Fact]
        public void BeforeASemesterIsChosen_NothingCanBeOpenedOrSaved()
        {
            var (vm, _, _, _) = Create();
            Assert.False(vm.HasSemester);
            Assert.False(vm.OpenPageCommand.CanExecute(AppPage.Dashboard));
            Assert.False(vm.SaveCommand.CanExecute(null));
        }

        [Fact]
        public void Sidebar_ListsSubjectsWithTaskCounts_AndFollowsEdits()
        {
            var (vm, nav, semester, _) = Create();
            nav.OpenSemester(semester);
            Assert.Equal("2 môn · 2 bài tập", vm.SemesterSummary);
            Assert.Equal(new[] { ("Môn A", 2), ("Môn B", 0) }, vm.Subjects.Select(s => (s.Name, s.TaskCount)));

            var itemA = vm.Subjects[0];
            semester.DanhSachMonHoc[1].DanhSachTask.Add(new StudyTask("Mới", new DateTime(2026, 12, 30), LoaiCongViec.BaiTapVeNha, 2));
            Assert.Equal(1, vm.Subjects[1].TaskCount);
            Assert.Same(itemA, vm.Subjects[0]); // same object, so keyboard focus in the sidebar is not lost

            semester.DanhSachMonHoc[0].TenMonHoc = "Môn A1";
            nav.NotifySemesterEdited();
            Assert.Equal("Môn A1", vm.Subjects[0].Name);

            semester.DanhSachMonHoc.RemoveAt(0);
            Assert.Equal(new[] { "Môn B" }, vm.Subjects.Select(s => s.Name));
        }

        [Fact]
        public void OpeningASubject_GoesStraightToItsTasks_AndMarksOnlyThatSubject()
        {
            var (vm, nav, semester, _) = Create();
            nav.OpenSemester(semester);
            vm.OpenSubjectCommand.Execute(vm.Subjects[0]);

            Assert.Equal(new NavigationRequest(AppPage.Tasks, semester.DanhSachMonHoc[0].MaMonHoc), nav.Requests.Last());
            Assert.Equal(new[] { true, false }, vm.Subjects.Select(s => s.IsActive));
            Assert.Equal("Môn A", vm.PageTitle);
            Assert.Equal("3 tín chỉ · 2 bài tập", vm.PageSubtitle);
            Assert.Null(vm.ActivePage);

            vm.OpenPageCommand.Execute(AppPage.Subjects);
            Assert.All(vm.Subjects, s => Assert.False(s.IsActive));
            Assert.Equal(AppPage.Subjects, vm.ActivePage);
            Assert.Equal("Môn học & bài tập", vm.PageTitle);
        }

        [Fact]
        public void Dashboard_SubtitleShowsTheDay()
        {
            var (vm, nav, semester, _) = Create();
            nav.OpenSemester(semester);
            Assert.Equal("Hôm nay, 29/12/2026 · HK1", vm.PageSubtitle);
        }

        [Theory]
        [InlineData(AppPage.Dashboard)]
        [InlineData(AppPage.Analytics)]
        public async Task Save_WorksOnEveryPage(AppPage page)
        {
            var (vm, nav, semester, repo) = Create();
            nav.OpenSemester(semester);
            nav.Navigate(new(page));
            await vm.SaveCommand.ExecuteAsync(null);
            Assert.Equal(1, repo.SaveCount);
            Assert.Equal("Đã lưu tiến trình.", vm.Notice);
        }

        [Fact]
        public async Task ChangingSemester_SavesFirst_AndStaysWhenTheSaveFails()
        {
            var (vm, nav, semester, repo) = Create();
            nav.OpenSemester(semester);
            repo.Fail = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => vm.ChangeSemesterCommand.ExecuteAsync(null));
            Assert.Equal(0, nav.SetupOpened);

            repo.Fail = false;
            await vm.ChangeSemesterCommand.ExecuteAsync(null);
            Assert.Equal(1, nav.SetupOpened);
            Assert.Equal("", vm.PageTitle);
        }
    }
}
