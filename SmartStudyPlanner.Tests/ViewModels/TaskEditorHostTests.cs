using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SmartStudyPlanner.Core.Parsing.Orchestrators;
using SmartStudyPlanner.Data;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Infrastructure.Persistence.SQLite.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Tests.Fixtures;
using SmartStudyPlanner.Tests.TestDoubles;
using SmartStudyPlanner.ViewModels;
using Xunit;

namespace SmartStudyPlanner.Tests.ViewModels
{
    /// <summary>S06: the side panel keeps drafts, asks before dropping them, and saves the task and then its
    /// note and links. Runs on the real SQLite repositories.</summary>
    public class TaskEditorHostTests : IDisposable
    {
        private static readonly DateTime Today = new(2026, 12, 29);

        private readonly SqliteConnection _conn = TestDb.OpenConnection();
        private readonly SemesterRepository _repo;
        private readonly EditorRepository _editor;
        private readonly TaskEditorHost _host;
        private readonly List<string> _notices = new();
        private int _changed;

        public TaskEditorHostTests()
        {
            using (var seed = TestDb.Create(_conn)) { }
            _repo = new SemesterRepository(new SqliteHocKyRepository(() => TestDb.Create(_conn)));
            _editor = new EditorRepository(new SqliteTaskEditorRepository(() => TestDb.Create(_conn)));
            var clock = new FakeClock(2026, 12, 29);
            _host = new TaskEditorHost(
                (hk, m) => new QuanLyTaskViewModel(hk, m, _repo, _editor, new FakeDecisionEngine(), new ParsingOrchestrator(clock), clock),
                hk => new QuanLyMonHocViewModel(hk, _repo))
            { OnNotice = _notices.Add };
            _host.Changed += () => _changed++;
        }

        public void Dispose() => _conn.Dispose();

        private sealed class SemesterRepository : IHocKyRepository
        {
            private readonly IHocKyRepository _inner;
            public bool Fail;
            public int Saves;
            public TaskCompletionSource? Gate;
            public SemesterRepository(IHocKyRepository inner) => _inner = inner;
            public Task<List<HocKy>> LayDanhSachHocKyAsync(CancellationToken ct = default) => _inner.LayDanhSachHocKyAsync(ct);
            public async Task LuuHocKyAsync(HocKy hocKy, CancellationToken ct = default)
            {
                Saves++;
                if (Gate != null) await Gate.Task;
                if (Fail) throw new InvalidOperationException("save failed");
                await _inner.LuuHocKyAsync(hocKy, ct);
            }
        }

        private sealed class EditorRepository : ITaskEditorRepository
        {
            private readonly ITaskEditorRepository _inner;
            public bool FailSave;
            public TaskCompletionSource? LoadGate;
            public EditorRepository(ITaskEditorRepository inner) => _inner = inner;
            public async Task<TaskEditorBundle?> GetBundleAsync(Guid taskId, CancellationToken ct = default)
            {
                if (LoadGate != null) await LoadGate.Task;
                return await _inner.GetBundleAsync(taskId, ct);
            }
            public Task UpsertNoteAsync(Guid taskId, string? content, CancellationToken ct = default) => _inner.UpsertNoteAsync(taskId, content, ct);
            public Task<List<TaskReferenceLink>> GetLinksAsync(Guid taskId, CancellationToken ct = default) => _inner.GetLinksAsync(taskId, ct);
            public Task AddLinkAsync(TaskReferenceLink link, CancellationToken ct = default) => _inner.AddLinkAsync(link, ct);
            public Task UpdateLinkAsync(TaskReferenceLink link, CancellationToken ct = default) => _inner.UpdateLinkAsync(link, ct);
            public Task DeleteLinkAsync(Guid linkId, CancellationToken ct = default) => _inner.DeleteLinkAsync(linkId, ct);
            public Task SaveEditorAsync(Guid taskId, string? noteContent, IReadOnlyList<TaskReferenceLink> links, CancellationToken ct = default)
                => FailSave ? throw new InvalidOperationException("editor save failed") : _inner.SaveEditorAsync(taskId, noteContent, links, ct);
        }

        private async Task<(HocKy Semester, MonHoc A, MonHoc B, StudyTask Task)> SeedAsync()
        {
            var semester = new HocKy("HK1", Today);
            foreach (var name in new[] { "Môn A", "Môn B" })
                semester.DanhSachMonHoc.Add(new MonHoc(name, 3) { MaHocKy = semester.MaHocKy });
            var a = semester.DanhSachMonHoc[0];
            var task = new StudyTask("Bài cũ", Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2) { MaMonHoc = a.MaMonHoc };
            a.DanhSachTask.Add(task);
            await _repo.LuuHocKyAsync(semester);
            await _editor.UpsertNoteAsync(task.MaTask, "ghi chú cũ");
            await _editor.AddLinkAsync(new TaskReferenceLink { Id = Guid.NewGuid(), MaTask = task.MaTask, Title = "L", Url = "https://example.com" });
            _repo.Saves = 0;
            return (semester, a, semester.DanhSachMonHoc[1], task);
        }

        private async Task<QuanLyTaskViewModel> OpenAsync(HocKy semester, MonHoc subject, StudyTask task)
        {
            _host.OpenTask(semester, subject, task);
            var form = _host.Editor!;
            await (form.SuaTaskCommand.ExecutionTask ?? Task.CompletedTask);
            return form;
        }

        [Fact]
        public async Task UntouchedForm_ClosesWithoutAsking()
        {
            var (semester, a, _, task) = await SeedAsync();
            await OpenAsync(semester, a, task);
            _host.Escape();
            Assert.False(_host.IsOpen);

            _host.OpenNew(semester, null);
            _host.Escape();
            Assert.False(_host.IsOpen);
        }

        [Theory]
        [InlineData("name")]
        [InlineData("note")]
        [InlineData("link")]
        [InlineData("typed link")]
        [InlineData("quick text")]
        public async Task ChangedForm_AsksBeforeClosing_AndEscKeepsEditing(string what)
        {
            var (semester, a, _, task) = await SeedAsync();
            var form = await OpenAsync(semester, a, task);
            switch (what)
            {
                case "name": form.TenTask = "Khác"; break;
                case "note": form.ClearNoteCommand.Execute(null); break;
                case "link": form.RemoveLinkCommand.Execute(form.StudyLinks[0]); break;
                case "typed link": form.NewLinkUrl = "https://"; break;
                default: form.VanBanNhapNhanh = "nộp bài"; break;
            }
            _host.RequestClose();
            Assert.True(_host.IsOpen);
            Assert.True(_host.IsAsking);
            _host.Escape();
            Assert.Same(form, _host.Editor);
            Assert.False(_host.IsAsking);
        }

        [Fact]
        public async Task RemovingTheNoteAndTheLastLink_IsSaved()
        {
            var (semester, a, _, task) = await SeedAsync();
            var form = await OpenAsync(semester, a, task);
            form.ClearNoteCommand.Execute(null);
            form.RemoveLinkCommand.Execute(form.StudyLinks[0]);
            await form.ThemTaskCommand.ExecuteAsync(null);

            var bundle = await _editor.GetBundleAsync(task.MaTask);
            Assert.True(string.IsNullOrEmpty(bundle?.Note?.Content));
            Assert.Empty(bundle?.Links ?? new List<TaskReferenceLink>());
            Assert.False(_host.IsOpen);
            Assert.Equal("Đã lưu thay đổi.", Assert.Single(_notices));
        }

        [Fact]
        public async Task SavingWithoutTouchingTheNote_DoesNotRewriteIt()
        {
            var (semester, a, _, task) = await SeedAsync();
            async Task<(long, long)> Revs()
            {
                using var db = TestDb.Create(_conn);
                return ((await db.TaskNotes.SingleAsync()).Rev, (await db.TaskReferenceLinks.SingleAsync()).Rev);
            }
            var before = await Revs();
            var form = await OpenAsync(semester, a, task);
            form.TenTask = "Đổi tên";
            await form.ThemTaskCommand.ExecuteAsync(null);
            Assert.Equal(before, await Revs());
        }

        [Fact]
        public async Task SaveBeforeTheNoteIsRead_IsRefused_SoTheOldNoteSurvives()
        {
            var (semester, a, _, task) = await SeedAsync();
            _editor.LoadGate = new TaskCompletionSource();
            _host.OpenTask(semester, a, task);
            var form = _host.Editor!;
            form.TenTask = "Vội";
            await form.ThemTaskCommand.ExecuteAsync(null);
            Assert.NotNull(form.LoiChung);
            Assert.Equal(0, _repo.Saves);

            _editor.LoadGate.SetResult();
            await form.SuaTaskCommand.ExecutionTask!;
            await form.ThemTaskCommand.ExecuteAsync(null);
            Assert.Equal("ghi chú cũ", (await _editor.GetBundleAsync(task.MaTask))!.Note!.Content);
        }

        [Fact]
        public async Task TextTypedWhileTheNoteLoads_StillCountsAsAChange()
        {
            var (semester, a, _, task) = await SeedAsync();
            _editor.LoadGate = new TaskCompletionSource();
            _host.OpenTask(semester, a, task);
            _host.Editor!.TenTask = "Gõ sớm";
            _editor.LoadGate.SetResult();
            await _host.Editor.SuaTaskCommand.ExecutionTask!;
            Assert.True(_host.Editor.CoThayDoi);
        }

        [Fact]
        public async Task DiscardAfterAFailedSave_ReturnsTheTaskToItsSavedValues()
        {
            var (semester, a, _, task) = await SeedAsync();
            var form = await OpenAsync(semester, a, task);
            form.TenTask = "Chưa lưu được";
            form.HanChot = Today;
            _repo.Fail = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => form.ThemTaskCommand.ExecuteAsync(null));
            Assert.Same(form, _host.Editor);
            Assert.Empty(_notices);

            _host.RequestClose();
            _host.DiscardCommand.Execute(null);
            Assert.False(_host.IsOpen);
            Assert.Equal(("Bài cũ", Today.AddDays(3)), (task.TenTask, task.HanChot));
        }

        [Fact]
        public async Task NewTask_SecondStepFails_KeepsTheForm_AndTheRetryUpdatesThatTask()
        {
            var (semester, _, b, _) = await SeedAsync();
            _host.OpenNew(semester, null);
            var form = _host.Editor!;
            form.MonHocHienTai = b;
            form.TenTask = "Mới";
            form.HanChot = Today;
            form.NoteContent = "ghi chú";
            _editor.FailSave = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => form.ThemTaskCommand.ExecuteAsync(null));
            Assert.Equal("ghi chú", _host.Editor!.NoteContent);
            Assert.False(form.ChoPhepChonMon); // the task now lives in that subject

            _editor.FailSave = false;
            await form.ThemTaskCommand.ExecuteAsync(null);
            var saved = Assert.Single(b.DanhSachTask);
            Assert.Equal("ghi chú", (await _editor.GetBundleAsync(saved.MaTask))!.Note!.Content);
            using var db = TestDb.Create(_conn);
            Assert.Equal(b.MaMonHoc, (await db.StudyTasks.SingleAsync(t => t.TenTask == "Mới")).MaMonHoc);
        }

        [Fact]
        public async Task PressingSaveTwice_SavesOnce_AndThePanelCannotCloseMeanwhile()
        {
            var (semester, a, _, _) = await SeedAsync();
            _host.OpenNew(semester, a.MaMonHoc);
            var form = _host.Editor!;
            form.TenTask = "Mới";
            form.HanChot = Today;
            _repo.Gate = new TaskCompletionSource();
            _host.Submit();
            _host.Submit();
            _host.RequestClose();
            Assert.Same(form, _host.Editor);
            _repo.Gate.SetResult();
            await form.ThemTaskCommand.ExecutionTask!;
            Assert.Equal(1, _repo.Saves);
            Assert.Single(a.DanhSachTask, t => t.TenTask == "Mới");
        }

        [Fact]
        public async Task InvalidFields_SayWhatToFix_AndNothingIsSaved()
        {
            var (semester, a, _, _) = await SeedAsync();
            _host.OpenNew(semester, a.MaMonHoc);
            var form = _host.Editor!;
            _host.Submit();
            Assert.Equal(("Nhập tên bài tập.", "Chọn hạn chót."), (form.LoiTen, form.LoiHan));

            form.TenTask = "Bài";
            form.HanChot = Today;
            Assert.Null(form.LoiTen);
            form.NewLinkUrl = "example.com";
            _host.Submit();
            Assert.NotNull(form.LoiLienKet);
            Assert.Equal(0, _repo.Saves);

            form.NewLinkUrl = "https://example.com/a"; // typed but "Thêm" was never pressed
            _host.Submit();
            await form.ThemTaskCommand.ExecutionTask!;
            var saved = a.DanhSachTask.Single(t => t.TenTask == "Bài");
            Assert.Equal("https://example.com/a", Assert.Single(await _editor.GetLinksAsync(saved.MaTask)).Url);
        }

        [Fact]
        public async Task QuickInput_FillsOnlyTheMainFields_AndSavesNothing()
        {
            var (semester, a, _, _) = await SeedAsync();
            _host.OpenNew(semester, a.MaMonHoc);
            var form = _host.Editor!;
            form.NoteContent = "giữ nguyên";
            form.VanBanNhapNhanh = "Nộp bài tập chương 3 ngày 31/12/2026";
            form.PhanTichNhapNhanhCommand.Execute(null);
            Assert.NotEqual("", form.TenTask);
            Assert.Equal("giữ nguyên", form.NoteContent);
            Assert.Equal(0, _repo.Saves);
            Assert.True(_host.IsOpen);
        }

        [Fact]
        public async Task NoSubjectYet_AsksForOne_ThenContinuesWithTheTask()
        {
            var semester = new HocKy("Trống", Today);
            _host.OpenNew(semester, null);
            Assert.Null(_host.Editor);
            var subject = _host.SubjectForm!;
            subject.TenMon = "Môn đầu tiên";
            subject.SoTinChi = "3";
            await subject.ThemMonCommand.ExecuteAsync(null);
            Assert.Null(_host.SubjectForm);
            Assert.Equal("Môn đầu tiên", _host.Editor!.MonHocHienTai.TenMonHoc);

            _host.RequestClose();
            Assert.False(_host.IsOpen);
        }

        [Fact]
        public void TypedSubject_IsNotDroppedWithoutAsking()
        {
            _host.OpenNew(new HocKy("Trống", Today), null);
            Assert.False(_host.HasUnsavedInput);
            _host.SubjectForm!.TenMon = "Môn đầu tiên";
            Assert.True(_host.HasUnsavedInput);

            _host.RequestClose();
            Assert.True(_host.IsAsking);
            Assert.NotNull(_host.SubjectForm);
            _host.DiscardCommand.Execute(null);
            Assert.False(_host.IsOpen);
        }

        [Fact]
        public async Task ClosingThePanel_TellsPagesToListAgain()
        {
            var (semester, a, _, task) = await SeedAsync();
            await OpenAsync(semester, a, task);
            Assert.Equal(0, _changed);
            _host.RequestClose();
            Assert.Equal(1, _changed);
        }
    }
}
