using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SmartStudyPlanner.Services.Soe;
using SmartStudyPlanner.Tests.Fixtures;
using Xunit;

namespace SmartStudyPlanner.Tests.Services.Soe
{
    /// <summary>
    /// G3-1 ruling Q-4: dedupe by input, fire-and-forget, failures logged and never thrown. Failure cases always inject
    /// the logger: the default one appends to the user's real crash.log.
    /// </summary>
    public class OptimizerRunTelemetryTests
    {
        private static readonly DateTime Day0 = new(2026, 11, 2);
        private static readonly Guid Task1 = new("11111111-0000-0000-0000-000000000000");

        private static readonly OptimizeReport Report = new(
            OptimizerTermination.Terminated_FixedPoint, 1, Array.Empty<OptimizerPassReport>());

        private static ScheduledItem Base => new(Task1, Day0.AddDays(5), "A", "A", "Toán", Day0, 60);

        private sealed class RecordingWriter : IOptimizerRunLogWriter
        {
            public readonly List<Guid> RunIds = new();
            public int Attempts;
            public Func<bool> ShouldThrow = () => false;

            public void Persist(Guid runId, OptimizeReport report)
            {
                Attempts++;
                if (ShouldThrow()) throw new InvalidOperationException("disk full");
                Assert.Same(Report, report);
                RunIds.Add(runId);
            }
        }

        private static void Inline(Action work) => work();
        private static void NoLog(string context, Exception ex) => Assert.Fail($"unexpected failure log: {context}: {ex}");

        [Fact]
        public void IdenticalInput_PersistsOnce()
        {
            var writer = new RecordingWriter();
            var sut = new OptimizerRunTelemetry(writer, Inline, NoLog);

            sut.Record(new[] { Base }, Report);
            sut.Record(new[] { Base }, Report);

            Assert.Single(writer.RunIds);
        }

        public static IEnumerable<object[]> ChangedInputs() => new[]
        {
            new object[] { "MaTask", new[] { Base with { MaTask = Guid.Parse("22222222-0000-0000-0000-000000000000") } } },
            new object[] { "HanChot", new[] { Base with { HanChot = Day0.AddDays(6) } } },
            new object[] { "TenTaskGoc", new[] { Base with { TenTaskGoc = "B" } } },
            new object[] { "TenHienThi", new[] { Base with { TenHienThi = "A (Phần 1)" } } },
            new object[] { "TenMon", new[] { Base with { TenMon = "Lý" } } },
            new object[] { "Date", new[] { Base with { Date = Day0.AddDays(1) } } },
            new object[] { "SoPhut", new[] { Base with { SoPhut = 61 } } },
            new object[] { "count", new[] { Base, Base } },
            new object[] { "empty", Array.Empty<ScheduledItem>() },
        };

        [Theory]
        [MemberData(nameof(ChangedInputs))]
        public void ChangedInput_PersistsAgain_UnderANewRunId(string what, ScheduledItem[] changed)
        {
            var writer = new RecordingWriter();
            var sut = new OptimizerRunTelemetry(writer, Inline, NoLog);

            sut.Record(new[] { Base }, Report);
            sut.Record(changed, Report);

            Assert.True(writer.RunIds.Distinct().Count() == 2, what);
        }

        [Fact]
        public void OnlyTheLastPersistedInputIsRemembered()
        {
            var writer = new RecordingWriter();
            var sut = new OptimizerRunTelemetry(writer, Inline, NoLog);
            var other = Base with { SoPhut = 90 };

            sut.Record(new[] { Base }, Report);
            sut.Record(new[] { other }, Report);
            sut.Record(new[] { Base }, Report);

            Assert.Equal(3, writer.RunIds.Count);
        }

        [Fact]
        public void PersistOnlyRunsThroughTheDispatcher_AndAPendingIdenticalInputIsNotQueuedTwice()
        {
            var writer = new RecordingWriter();
            var queue = new List<Action>();
            var sut = new OptimizerRunTelemetry(writer, queue.Add, NoLog);

            sut.Record(new[] { Base }, Report);
            sut.Record(new[] { Base }, Report);

            Assert.Equal(0, writer.Attempts);
            Assert.Single(queue)();
            Assert.Single(writer.RunIds);
        }

        [Fact]
        public void FailedPersist_IsLogged_NotThrown_AndTheSameInputIsRetried()
        {
            var logged = new List<(string Context, Exception Ex)>();
            bool fail = true;
            var writer = new RecordingWriter { ShouldThrow = () => fail };
            var sut = new OptimizerRunTelemetry(writer, Inline, (c, e) => logged.Add((c, e)));

            sut.Record(new[] { Base }, Report);

            Assert.IsType<InvalidOperationException>(Assert.Single(logged).Ex);
            Assert.Empty(writer.RunIds);

            fail = false;
            sut.Record(new[] { Base }, Report); // the failed input was never persisted, so it is not a duplicate
            sut.Record(new[] { Base }, Report);

            Assert.Single(writer.RunIds);
            Assert.Single(logged);
        }

        private sealed class GatedWriter : IOptimizerRunLogWriter
        {
            public readonly ManualResetEventSlim CallerReturned = new();
            public readonly ManualResetEventSlim Finished = new();
            public bool SawCallerReturn;

            public void Persist(Guid runId, OptimizeReport report)
            {
                SawCallerReturn = CallerReturned.Wait(TimeSpan.FromSeconds(5));
                Finished.Set();
            }
        }

        [Fact]
        public void DefaultDispatcher_ReturnsToTheCallerWhileThePersistIsStillRunning()
        {
            var writer = new GatedWriter();
            var sut = new OptimizerRunTelemetry(writer, logFailure: NoLog);

            sut.Record(new[] { Base }, Report); // a synchronous persist would sit in the writer until its timeout
            writer.CallerReturned.Set();

            Assert.True(writer.Finished.Wait(TimeSpan.FromSeconds(30)));
            Assert.True(writer.SawCallerReturn);
        }

        private sealed class SignallingWriter : IOptimizerRunLogWriter
        {
            private readonly IOptimizerRunLogWriter _inner;
            public readonly ManualResetEventSlim Finished = new();
            public SignallingWriter(IOptimizerRunLogWriter inner) => _inner = inner;

            public void Persist(Guid runId, OptimizeReport report)
            {
                _inner.Persist(runId, report);
                Finished.Set();
            }
        }

        [Fact]
        public void RealWriter_OnTheDefaultDispatcher_WritesTheRunToSqlite()
        {
            using var fx = new FileBackedSqliteFixture();
            var writer = new SignallingWriter(new OptimizerRunLogWriter(() => fx.NewContext(timeoutSeconds: 5)));
            var report = SoeG31Scenarios.NewOptimizer().Optimize(new[] { Base }).Report;

            new OptimizerRunTelemetry(writer, logFailure: NoLog).Record(new[] { Base }, report);

            Assert.True(writer.Finished.Wait(TimeSpan.FromSeconds(30)));
            using var db = fx.NewContext(timeoutSeconds: 5);
            Assert.Equal(report.Passes.Sum(p => p.Checkpoints.Count), db.OptimizerRunLogs.Count());
        }
    }
}
