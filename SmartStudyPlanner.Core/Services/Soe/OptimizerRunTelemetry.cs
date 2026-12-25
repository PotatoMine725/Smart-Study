using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace SmartStudyPlanner.Services.Soe
{
    /// <summary>
    /// G3-1 (owner ruling Q-4): persists optimizer runs in the background, skipping a run whose input equals the last
    /// persisted one (<c>Optimize</c> is deterministic, so it would write the same rows again). A failed persist is
    /// logged and never reaches the caller.
    /// The last input is remembered in memory only, so the first run after an app start is always persisted.
    /// </summary>
    public sealed class OptimizerRunTelemetry
    {
        private readonly IOptimizerRunLogWriter _writer;
        private readonly Action<Action> _dispatch;
        private readonly Action<string, Exception> _logFailure;

        private readonly object _gate = new();
        private string? _lastInputHash;

        /// <param name="writer">Where the rows go.</param>
        /// <param name="dispatch">Runs the persist; defaults to the thread pool.</param>
        /// <param name="logFailure">Defaults to <see cref="CrashLogger.Log"/>.</param>
        public OptimizerRunTelemetry(
            IOptimizerRunLogWriter writer,
            Action<Action>? dispatch = null,
            Action<string, Exception>? logFailure = null)
        {
            _writer = writer ?? throw new ArgumentNullException(nameof(writer));
            _dispatch = dispatch ?? (work => _ = Task.Run(work));
            _logFailure = logFailure ?? CrashLogger.Log;
        }

        public void Record(IReadOnlyList<ScheduledItem> input, OptimizeReport report)
        {
            string hash = Hash(input);
            lock (_gate)
            {
                if (hash == _lastInputHash) return;
                // Claimed before the write finishes, so a second screen opening meanwhile does not queue it again.
                _lastInputHash = hash;
            }

            _dispatch(() => Persist(hash, report));
        }

        private void Persist(string hash, OptimizeReport report)
        {
            try
            {
                _writer.Persist(Guid.NewGuid(), report);
            }
            catch (Exception ex)
            {
                lock (_gate)
                {
                    // Not persisted after all: let the same input try again.
                    if (_lastInputHash == hash) _lastInputHash = null;
                }

                _logFailure("OptimizerRunTelemetry.Persist", ex);
            }
        }

        private static string Hash(IReadOnlyList<ScheduledItem> items)
        {
            using var buffer = new MemoryStream();
            using (var w = new BinaryWriter(buffer, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                foreach (var i in items)
                {
                    w.Write(i.MaTask.ToByteArray());
                    w.Write(i.HanChot.Ticks);
                    w.Write(i.TenTaskGoc ?? string.Empty);
                    w.Write(i.TenHienThi ?? string.Empty);
                    w.Write(i.TenMon ?? string.Empty);
                    w.Write(i.Date.Ticks);
                    w.Write(i.SoPhut);
                }
            }

            return Convert.ToHexString(SHA256.HashData(buffer.ToArray()));
        }
    }
}
