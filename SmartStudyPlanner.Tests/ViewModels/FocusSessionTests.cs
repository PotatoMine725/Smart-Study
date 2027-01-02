using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Models.Telemetry;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.Telemetry;
using SmartStudyPlanner.ViewModels;
using Xunit;

namespace SmartStudyPlanner.Tests.ViewModels
{
    /// <summary>S09: a study session is recorded once, whatever step fails and however the window closes.</summary>
    public class FocusSessionTests
    {
        private readonly Outcomes _outcomes = new();
        private readonly Logs _logs = new();
        private readonly Streak _streak = new();
        private readonly StudyTask _task = new("T", DateTime.Today.AddDays(5), LoaiCongViec.BaiTapVeNha, 2) { ThoiGianDaHoc = 10 };
        private int _ended;

        private FocusViewModel Session(int seconds)
        {
            var item = new TaskDashboardItem { TaskGoc = _task, TenTask = "T", TenMonHoc = "Môn" };
            var vm = new FocusViewModel(item, _logs, new Telemetry(), _outcomes, _streak) { OnKetThuc = () => _ended++ };
            vm.SimulateStudySeconds(seconds);
            return vm;
        }

        [Theory]
        [InlineData("outcome")]
        [InlineData("log")]
        [InlineData("streak")]
        public async Task AnyStepFails_ThenRetry_RecordsEverythingOnce(string step)
        {
            _outcomes.Fail = step == "outcome";
            _logs.Fail = step == "log";
            _streak.Fail = step == "streak";
            var vm = Session(150);
            await vm.HoanThanhCommand.ExecuteAsync(null);
            Assert.Equal(0, _ended);
            Assert.NotEqual(StudyTaskStatus.HoanThanh, _task.TrangThai);
            if (step != "streak") Assert.Equal(10, _task.ThoiGianDaHoc);
            Assert.False(vm.TamDungTiepTucCommand.CanExecute(null)); // the result is fixed, studying on would not count

            _outcomes.Fail = _logs.Fail = _streak.Fail = false;
            await vm.HoanThanhCommand.ExecuteAsync(null);
            Assert.Equal((2, 10), (Assert.Single(_outcomes.Rows).ActualMinutes, _outcomes.Rows[0].StudiedMinutesSoFar));
            Assert.Equal((2, true), (Assert.Single(_logs.Rows).SoPhutHoc, _logs.Rows[0].DaHoanThanh));
            Assert.Equal((12, 1, 1), (_task.ThoiGianDaHoc, _streak.Updates, _ended));
        }

        [Fact]
        public async Task FailedAttempts_UseTheSameIds()
        {
            _logs.Fail = _outcomes.Fail = true;
            var vm = Session(60);
            await vm.HoanThanhCommand.ExecuteAsync(null);
            _outcomes.Fail = false;
            await vm.HoanThanhCommand.ExecuteAsync(null);
            _logs.Fail = false;
            await vm.HoanThanhCommand.ExecuteAsync(null);
            Assert.Single(_outcomes.Tried.Distinct());
            Assert.Single(_logs.Tried.Distinct());
        }

        [Fact]
        public async Task UnderAMinute_ExitWritesNothing_DoneKeepsAZeroMinuteMark()
        {
            await Session(59).ThoatKhanCapCommand.ExecuteAsync(null);
            Assert.Empty(_logs.Rows);
            Assert.Empty(_outcomes.Rows);

            await Session(59).HoanThanhCommand.ExecuteAsync(null);
            Assert.Equal((0, true), (Assert.Single(_logs.Rows).SoPhutHoc, _logs.Rows[0].DaHoanThanh));
            Assert.Empty(_outcomes.Rows);
            Assert.Equal((10, 0), (_task.ThoiGianDaHoc, _streak.Updates));
        }

        [Fact]
        public async Task EmergencyExit_KeepsTheTaskOpen_AndClosesEvenWhenSavingFails()
        {
            await Session(60).ThoatKhanCapCommand.ExecuteAsync(null);
            Assert.Equal((11, 1), (_task.ThoiGianDaHoc, _ended));
            Assert.NotEqual(StudyTaskStatus.HoanThanh, _task.TrangThai);
            Assert.False(_logs.Rows[0].DaHoanThanh);

            _logs.Fail = true;
            await Session(60).ThoatKhanCapCommand.ExecuteAsync(null);
            Assert.Equal((11, 2), (_task.ThoiGianDaHoc, _ended));
        }

        [Fact]
        public async Task DoneFails_ThenExit_DoesNotLogTheTaskAsDone()
        {
            _logs.Fail = true;
            var vm = Session(60);
            await vm.HoanThanhCommand.ExecuteAsync(null);
            _logs.Fail = false;
            await vm.ThoatKhanCapCommand.ExecuteAsync(null);
            Assert.False(Assert.Single(_logs.Rows).DaHoanThanh);
            Assert.Equal(1, _ended);
        }

        [Fact]
        public async Task PressingTwiceOrClosingWhileSaving_RecordsOnce()
        {
            _logs.Gate = new TaskCompletionSource();
            var vm = Session(60);
            var done = vm.HoanThanhCommand.ExecuteAsync(null);
            vm.KetThucTuCuaSo();
            vm.ThoatKhanCapCommand.Execute(null);
            _logs.Gate.SetResult();
            await done;
            vm.KetThucTuCuaSo();
            Assert.True(Assert.Single(_logs.Rows).DaHoanThanh);
            Assert.Equal((11, 1), (_task.ThoiGianDaHoc, _ended));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ClosingTheWindow_RecordsTheMinutes_ThenCloses(bool savingFails)
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    _logs.Fail = savingFails;
                    var window = new Window();
                    bool closed = false;
                    window.Closed += (_, _) => closed = true;
                    SessionCloseGuard.Attach(window, Session(120));
                    window.Close();
                    Assert.False(closed);
                    window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    Assert.True(closed);
                    Assert.Equal(savingFails ? new int[0] : new[] { 2 }, _logs.Rows.Select(r => r.SoPhutHoc));
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw new InvalidOperationException("See inner exception", error);
        }

        [Theory]
        [InlineData("https://example.com", true)]
        [InlineData("http://example.com/a", true)]
        [InlineData("file:///C:/Windows/System32/calc.exe", false)]
        [InlineData("calc.exe", false)]
        [InlineData(null, false)]
        public void OnlyWebLinksOpen(string? url, bool opens) => Assert.Equal(opens, LinkOpener.IsWebAddress(url));

        // ---- stubs ----

        private sealed class Outcomes : IStudyTimeOutcomeLogRepository
        {
            public bool Fail;
            public List<StudyTimeOutcomeLog> Rows { get; } = new();
            public List<Guid> Tried { get; } = new();
            public Task AddAsync(StudyTimeOutcomeLog entry, CancellationToken ct = default)
            {
                Tried.Add(entry.Id);
                if (Fail) throw new InvalidOperationException("outcome");
                Rows.Add(entry);
                return Task.CompletedTask;
            }
            public Task<IReadOnlyList<StudyTimeOutcomeLog>> GetAllAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<StudyTimeOutcomeLog>>(Rows);
            public Task<IReadOnlyList<StudyTimeOutcomeLog>> GetSinceAsync(DateTime since, CancellationToken ct = default) => GetAllAsync(ct);
            public Task<int> CountAsync(CancellationToken ct = default) => Task.FromResult(Rows.Count);
        }

        private sealed class Logs : IStudyLogRepository
        {
            public bool Fail;
            public TaskCompletionSource? Gate;
            public List<StudyLog> Rows { get; } = new();
            public List<Guid> Tried { get; } = new();
            public async Task AddAsync(StudyLog log, CancellationToken ct = default)
            {
                Tried.Add(log.Id);
                if (Gate != null) await Gate.Task;
                if (Fail) throw new InvalidOperationException("log");
                Rows.Add(log);
            }
            public Task<List<StudyLog>> GetByTaskAsync(Guid maTask, CancellationToken ct = default) => Task.FromResult(Rows);
            public Task<List<StudyLog>> GetForHocKyAsync(HocKy hocKy, CancellationToken ct = default) => Task.FromResult(Rows);
            public Task<List<StudyLog>> GetSinceAsync(DateTime sinceUtc, CancellationToken ct = default) => Task.FromResult(Rows);
        }

        private sealed class Streak : IStreakManager
        {
            public bool Fail;
            public int Updates;
            public UserStreakData GetCurrentStreak() => new();
            public void UpdateStreak()
            {
                if (Fail) throw new System.IO.IOException("streak");
                Updates++;
            }
        }

        private sealed class Telemetry : IStudyTelemetry
        {
            public void Track(string eventName, IDictionary<string, string>? properties = null) { }
        }
    }
}
