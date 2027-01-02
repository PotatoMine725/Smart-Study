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
    public class SearchViewModelTests
    {
        private sealed class NotesRepository : ITaskEditorRepository
        {
            public Dictionary<Guid, string> Notes = new();
            public TaskCompletionSource? Gate;
            public async Task<IReadOnlyDictionary<Guid, string>> GetNotesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken ct = default)
            {
                var notes = Notes;
                if (Gate != null) await Gate.Task;
                return notes;
            }
            public Task<TaskEditorBundle?> GetBundleAsync(Guid taskId, CancellationToken ct = default) => throw new NotSupportedException();
            public Task UpsertNoteAsync(Guid taskId, string? content, CancellationToken ct = default) => throw new NotSupportedException();
            public Task<List<TaskReferenceLink>> GetLinksAsync(Guid taskId, CancellationToken ct = default) => throw new NotSupportedException();
            public Task AddLinkAsync(TaskReferenceLink link, CancellationToken ct = default) => throw new NotSupportedException();
            public Task UpdateLinkAsync(TaskReferenceLink link, CancellationToken ct = default) => throw new NotSupportedException();
            public Task DeleteLinkAsync(Guid linkId, CancellationToken ct = default) => throw new NotSupportedException();
        }

        private readonly HocKy _semester = new("HK1", new DateTime(2026, 9, 1));
        private readonly StudyTask _first = new("Bài 1", new DateTime(2026, 12, 1), LoaiCongViec.BaiTapVeNha, 2) { DiemUuTien = 9 };
        private readonly StudyTask _second = new("Bài 2", new DateTime(2026, 12, 30), LoaiCongViec.BaiTapVeNha, 2);
        private readonly NotesRepository _repo = new();
        private readonly List<(Guid Subject, Guid Task)> _opened = new();

        private SearchViewModel Create()
        {
            var subject = new MonHoc("Toán", 3);
            subject.DanhSachTask.Add(_first);
            subject.DanhSachTask.Add(_second);
            _semester.DanhSachMonHoc.Add(subject);
            return new SearchViewModel(_repo, new FakeClock(2026, 12, 29), (s, t) => _opened.Add((s, t)));
        }

        [Fact]
        public async Task Enter_OpensTheFirstResult_ByIdAndCloses()
        {
            var vm = Create();
            await vm.OpenAsync(_semester);
            vm.Query = "bai";
            Assert.Equal(new[] { "Bài 1", "Bài 2" }, vm.Results.Select(r => r.Name));
            Assert.Equal("Quá hạn", vm.Results[0].Status);

            vm.OpenSelectedCommand.Execute(null);
            Assert.Equal((_semester.DanhSachMonHoc[0].MaMonHoc, _first.MaTask), Assert.Single(_opened));
            Assert.False(vm.IsOpen);
        }

        [Fact]
        public async Task ArrowKeys_MoveTheSelection_WithinTheList()
        {
            var vm = Create();
            await vm.OpenAsync(_semester);
            vm.Query = "bai";
            vm.Move(-1);
            Assert.Equal(0, vm.SelectedIndex);
            vm.Move(1);
            vm.Move(1);
            Assert.Equal(1, vm.SelectedIndex);
            vm.OpenSelectedCommand.Execute(null);
            Assert.Equal(_second.MaTask, _opened.Single().Task);
        }

        [Fact]
        public async Task Notes_ArriveLater_AndTheResultsCatchUp()
        {
            var vm = Create();
            _repo.Notes[_second.MaTask] = "Nộp GitHub";
            _repo.Gate = new TaskCompletionSource();
            var opening = vm.OpenAsync(_semester);
            Assert.True(vm.IsOpen);
            vm.Query = "github";
            Assert.Empty(vm.Results);
            Assert.True(vm.ShowNoResults);

            _repo.Gate.SetResult();
            await opening;
            Assert.Equal("Bài 2", Assert.Single(vm.Results).Name);
            Assert.False(vm.ShowNoResults);
        }

        [Fact]
        public async Task Notes_ArriveLater_AndTheSelectionStays()
        {
            var vm = Create();
            _repo.Gate = new TaskCompletionSource();
            var opening = vm.OpenAsync(_semester);
            vm.Query = "bai";
            vm.Move(1);

            _repo.Gate.SetResult();
            await opening;
            Assert.Equal("Bài 2", vm.Results[vm.SelectedIndex].Name);
        }

        [Fact]
        public async Task Reopening_IgnoresNotesReadForTheEarlierOpening()
        {
            var vm = Create();
            var slow = _repo.Gate = new TaskCompletionSource();
            var earlier = vm.OpenAsync(_semester);
            vm.Close();
            _repo.Gate = null;
            _repo.Notes = new() { [_second.MaTask] = "Nộp GitHub" };
            await vm.OpenAsync(_semester);

            slow.SetResult();
            await earlier;
            vm.Query = "github";
            Assert.Equal("Bài 2", Assert.Single(vm.Results).Name);
        }

        [Fact]
        public async Task Reopening_StartsEmpty_AndEnterWithoutResultsDoesNothing()
        {
            var vm = Create();
            await vm.OpenAsync(_semester);
            vm.Query = "bai";
            vm.Close();
            await vm.OpenAsync(_semester);
            Assert.Equal("", vm.Query);
            Assert.Empty(vm.Results);
            Assert.False(vm.ShowNoResults);
            vm.OpenSelectedCommand.Execute(null);
            Assert.Empty(_opened);
            Assert.True(vm.IsOpen);
        }
    }
}
