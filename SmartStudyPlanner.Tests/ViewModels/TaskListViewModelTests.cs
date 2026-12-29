using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SmartStudyPlanner.Core.Parsing.Orchestrators;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Tests.TestDoubles;
using SmartStudyPlanner.ViewModels;
using Xunit;

namespace SmartStudyPlanner.Tests.ViewModels
{
    /// <summary>S05: one list for the semester or one subject, filtered by status, acting on the right task.</summary>
    public class TaskListViewModelTests
    {
        private static readonly DateTime Today = new(2026, 12, 29);

        private sealed class Repository : IHocKyRepository
        {
            public int Saves;
            public bool Fail;
            public Task<List<HocKy>> LayDanhSachHocKyAsync(CancellationToken ct = default) => Task.FromResult(new List<HocKy>());
            public Task LuuHocKyAsync(HocKy hocKy, CancellationToken ct = default)
            {
                if (Fail) throw new InvalidOperationException("save failed");
                Saves++;
                return Task.CompletedTask;
            }
        }

        private sealed class Setup
        {
            public readonly HocKy Semester = new("HK1", Today);
            public readonly MonHoc A = new("Môn A", 3), B = new("Môn B", 2);
            public readonly Repository Repo = new();
            public readonly FakeClock Clock = new(2026, 12, 29);
            public readonly List<string> Notices = new();
            public readonly List<NavigationRequest> Requests = new();

            public Setup()
            {
                Semester.DanhSachMonHoc.Add(A);
                Semester.DanhSachMonHoc.Add(B);
                Add(A, "Trễ", -10);
                Add(A, "Xong muộn", -10, done: true);
                Add(A, "Trùng tên", 5);
                Add(B, "Trùng tên", 1);
                Add(B, "Trễ B", -1);
            }

            public static void Add(MonHoc subject, string name, int due, bool done = false)
                => subject.DanhSachTask.Add(new StudyTask(name, Today.AddDays(due), LoaiCongViec.BaiTapVeNha, 2)
                {
                    MaMonHoc = subject.MaMonHoc,
                    TrangThai = done ? StudyTaskStatus.HoanThanh : StudyTaskStatus.ChuaLam
                });

            public TaskListViewModel Open(MonHoc? subject = null, TaskFilter filter = TaskFilter.All)
            {
                var engine = new FakeDecisionEngine();
                var vm = new TaskListViewModel(Semester, subject?.MaMonHoc, Repo, engine, Clock,
                    m => new QuanLyTaskViewModel(Semester, m, Repo, new FakeTaskEditorRepository(), engine, new ParsingOrchestrator(Clock), Clock))
                { OnNotice = Notices.Add, OnNavigate = Requests.Add, Confirm = _ => true };
                vm.Open(new NavigationRequest(AppPage.Tasks, subject?.MaMonHoc, Filter: filter));
                return vm;
            }
        }

        private static string[] Names(TaskListViewModel vm) => vm.Rows.Select(r => r.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        [Theory]
        [InlineData(TaskFilter.All, 5)]
        [InlineData(TaskFilter.Open, 4)] // overdue tasks are open tasks
        [InlineData(TaskFilter.Overdue, 2)]
        [InlineData(TaskFilter.Done, 1)]
        public void WholeSemester_FiltersByStatus(TaskFilter filter, int expected)
        {
            var vm = new Setup().Open(filter: filter);
            Assert.Equal(expected, vm.Rows.Count);
            Assert.Equal($"{expected} bài · Theo điểm ưu tiên", vm.CountText);
        }

        [Fact]
        public void OneSubject_CombinesWithTheStatusFilter()
        {
            var s = new Setup();
            Assert.Equal(new[] { "Trễ" }, Names(s.Open(s.A, TaskFilter.Overdue)));
            Assert.Equal(new[] { "Trễ B" }, Names(s.Open(s.B, TaskFilter.Overdue)));
        }

        [Fact]
        public void DoneTasksComeLast()
            => Assert.Equal("Xong muộn", new Setup().Open().Rows.Last().Name);

        [Fact]
        public void PickingASubject_Navigates_AndKeepsTheStatusFilter()
        {
            var s = new Setup();
            var vm = s.Open(filter: TaskFilter.Overdue);
            Assert.Equal(new[] { "Tất cả môn", "Môn A", "Môn B" }, vm.Subjects.Select(o => o.Name));
            Assert.Empty(s.Requests);
            vm.SelectedSubject = vm.Subjects[2];
            Assert.Equal(new NavigationRequest(AppPage.Tasks, s.B.MaMonHoc, Filter: TaskFilter.Overdue), Assert.Single(s.Requests));
        }

        [Fact]
        public async Task Complete_FinishesTheRightOneOfTwoTasksWithTheSameName()
        {
            var s = new Setup();
            var vm = s.Open();
            await vm.CompleteCommand.ExecuteAsync(vm.Rows.Single(r => r.Name == "Trùng tên" && r.Subject == s.B));
            Assert.Equal(StudyTaskStatus.HoanThanh, s.B.DanhSachTask.Single(t => t.TenTask == "Trùng tên").TrangThai);
            Assert.Equal(StudyTaskStatus.ChuaLam, s.A.DanhSachTask.Single(t => t.TenTask == "Trùng tên").TrangThai);
            Assert.Equal((1, "Đã hoàn thành bài."), (s.Repo.Saves, Assert.Single(s.Notices)));
            Assert.True(vm.Rows.Single(r => r.Name == "Trùng tên" && r.Subject == s.B).IsDone);
        }

        [Fact]
        public async Task Complete_SaveFails_TaskStaysOpen_AndNothingSaysItWorked()
        {
            var s = new Setup();
            var vm = s.Open();
            s.Repo.Fail = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => vm.CompleteCommand.ExecuteAsync(vm.Rows[0]));
            Assert.Equal(4, s.Semester.DanhSachMonHoc.SelectMany(m => m.DanhSachTask).Count(t => t.TrangThai == StudyTaskStatus.ChuaLam));
            Assert.Empty(s.Notices);
        }

        [Fact]
        public async Task Delete_AsksFirst_AndRemovesOnlyThatTask()
        {
            var s = new Setup();
            var vm = s.Open();
            var row = vm.Rows.Single(r => r.Name == "Trùng tên" && r.Subject == s.A);
            string asked = "";
            vm.Confirm = text => { asked = text; return false; };
            await vm.DeleteCommand.ExecuteAsync(row);
            Assert.Contains("Trùng tên", asked);
            Assert.Contains("Môn A", asked);
            Assert.Equal((5, 0), (vm.Rows.Count, s.Repo.Saves));

            vm.Confirm = _ => true;
            await vm.DeleteCommand.ExecuteAsync(row);
            Assert.DoesNotContain(s.A.DanhSachTask, t => t.TenTask == "Trùng tên");
            Assert.Contains(s.B.DanhSachTask, t => t.TenTask == "Trùng tên");
        }

        [Fact]
        public async Task Delete_SaveFails_PutsTheTaskBack()
        {
            var s = new Setup();
            var vm = s.Open();
            var before = s.A.DanhSachTask.ToList();
            s.Repo.Fail = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => vm.DeleteCommand.ExecuteAsync(vm.Rows.First(r => r.Subject == s.A)));
            Assert.Equal(before, s.A.DanhSachTask);
            Assert.Equal(5, vm.Rows.Count);
            Assert.Empty(s.Notices);
        }

        [Fact]
        public async Task EditFromTheWholeSemester_UsesTheSubjectOfTheTask_AndReturnsToTheListAfterSaving()
        {
            var s = new Setup();
            var vm = s.Open();
            await vm.EditCommand.ExecuteAsync(vm.Rows.Single(r => r.Name == "Trễ B"));
            Assert.Same(s.B, vm.Editor!.MonHocHienTai);
            vm.Editor.TenTask = "Đổi tên";
            await vm.Editor.ThemTaskCommand.ExecuteAsync(null);
            Assert.Null(vm.Editor);
            Assert.Contains(vm.Rows, r => r.Name == "Đổi tên" && r.Subject == s.B);
            Assert.Equal("Đã lưu thay đổi.", Assert.Single(s.Notices));
        }

        [Fact]
        public async Task SaveFails_FormStaysOpen()
        {
            var s = new Setup();
            var vm = s.Open(s.A);
            vm.Open(new NavigationRequest(AppPage.Tasks, s.A.MaMonHoc, Intent: TaskIntent.New));
            vm.Editor!.TenTask = "Mới";
            vm.Editor.HanChot = Today;
            s.Repo.Fail = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => vm.Editor.ThemTaskCommand.ExecuteAsync(null));
            Assert.Equal("Mới", vm.Editor!.TenTask);
            Assert.Empty(s.Notices);

            vm.Open(new NavigationRequest(AppPage.Tasks, s.A.MaMonHoc, Intent: TaskIntent.New));
            Assert.Equal("Mới", vm.Editor.TenTask); // pressing N again keeps the draft
        }

        [Fact]
        public void OpenATask_ClearsAFilterThatWouldHideIt()
        {
            var s = new Setup();
            var vm = s.Open(s.A, TaskFilter.Overdue);
            var done = s.A.DanhSachTask.Single(t => t.TenTask == "Xong muộn");
            vm.Open(new NavigationRequest(AppPage.Tasks, s.A.MaMonHoc, done.MaTask));
            Assert.Equal(done.MaTask, vm.SelectedRow!.Task.MaTask);
        }

        [Fact]
        public void NewDay_MovesTasksToOverdue_WithoutSaving()
        {
            var s = new Setup();
            var vm = s.Open(filter: TaskFilter.Overdue);
            s.Clock.Now = s.Clock.Now.AddDays(2);
            vm.Refresh();
            Assert.Equal(3, vm.Rows.Count);
            Assert.Equal(0, s.Repo.Saves);
        }
    }
}
