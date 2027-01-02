using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SmartStudyPlanner.Core.ML.Contracts;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Models.Telemetry;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Services.ML;
using SmartStudyPlanner.Services.ML.WeightOptimizer;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace SmartStudyPlanner.ViewModels
{
    public sealed record WeightRow(string Name, string Current, string Suggested);

    public partial class WeightOptimizerViewModel : ObservableObject
    {
        private readonly IDecisionEngine _engine;
        private readonly IMlConfidencePolicy _policy;
        private readonly Action<WeightConfig> _onSave;
        private readonly IWeightChangeLogRepository? _weightChangeLogRepo;
        private readonly IUserStatsRepository? _userStatsRepo;
        private readonly IStudyTaskRepository? _studyTaskRepo;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(ApplySuggestionCommand), nameof(YeuCauApDungCommand))]
        private WeightConfigSuggestion? suggestion;

        [ObservableProperty] private MlConfidenceDecision decision;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(ApplySuggestionCommand), nameof(YeuCauApDungCommand))]
        private bool hasSuggestion;

        [ObservableProperty] private bool isHighConfidence;
        [ObservableProperty] private bool isBusy;
        [ObservableProperty] private string statusMessage = string.Empty;
        [ObservableProperty] private string applyStatus = string.Empty;

        /// <summary>Đề xuất này đã được áp dụng. Muốn áp dụng tiếp phải làm mới.</summary>
        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(ApplySuggestionCommand), nameof(YeuCauApDungCommand))]
        private bool hasApplied;

        [ObservableProperty] private bool dangXacNhan;
        [ObservableProperty] private IReadOnlyList<WeightRow> soSanh = Array.Empty<WeightRow>();

        // Default constructor — resolves from DI (used by Window code-behind)
        public WeightOptimizerViewModel()
            : this(
                ServiceLocator.Get<IDecisionEngine>(),
                ServiceLocator.Get<IMlConfidencePolicy>(),
                null,
                ServiceLocator.Get<IWeightChangeLogRepository>(),
                ServiceLocator.Get<IUserStatsRepository>(),
                ServiceLocator.Get<IStudyTaskRepository>()) { }

        // Injection constructor — used by unit tests (optional new params preserve existing call sites)
        public WeightOptimizerViewModel(IDecisionEngine engine, IMlConfidencePolicy policy,
            Action<WeightConfig>? onSave = null,
            IWeightChangeLogRepository? weightChangeLogRepo = null,
            IUserStatsRepository? userStatsRepo = null,
            IStudyTaskRepository? studyTaskRepo = null)
        {
            _engine = engine;
            _policy = policy;
            _onSave = onSave ?? WeightConfigStore.Save;
            _weightChangeLogRepo = weightChangeLogRepo;
            _userStatsRepo = userStatsRepo;
            _studyTaskRepo = studyTaskRepo;
        }

        [RelayCommand]
        private async Task LoadSuggestion()
        {
            if (IsBusy) return; // hai lượt đọc chồng nhau thì lượt cũ có thể ghi đè lượt mới
            IsBusy = true;
            ApplyStatus = string.Empty;
            DangXacNhan = false;
            HasApplied = false;
            try
            {
                Suggestion = await _engine.SuggestWeightConfigAsync();
                Decision = Suggestion == null ? MlConfidenceDecision.Reject : _policy.Decide(Suggestion.Confidence);
                HasSuggestion = Decision != MlConfidenceDecision.Reject;
                IsHighConfidence = Decision == MlConfidenceDecision.AutoApply;
                StatusMessage = HasSuggestion ? string.Empty : await MissingDataMessageAsync();
                BuildRows();
            }
            catch (Exception)
            {
                Suggestion = null;
                Decision = MlConfidenceDecision.Reject;
                HasSuggestion = false;
                IsHighConfidence = false;
                StatusMessage = "Không đọc được dữ liệu học. Bấm Làm mới để thử lại.";
            }
            finally
            {
                IsBusy = false;
            }
        }

        // Nói đúng đơn vị mà WeightRuleEngine đếm: mọi bài chưa xóa và số phút học trong 30 ngày.
        private async Task<string> MissingDataMessageAsync()
        {
            const string general = "Chưa đủ dữ liệu để đưa ra đề xuất.";
            if (_userStatsRepo == null) return general;
            var stats = await _userStatsRepo.GetSnapshotAsync(DateTime.Now);
            if (stats.TotalTaskCount < WeightRuleEngine.MinTasks)
                return $"Cần ít nhất {WeightRuleEngine.MinTasks} bài tập để đưa ra đề xuất. Hiện có {stats.TotalTaskCount} bài, còn thiếu {WeightRuleEngine.MinTasks - stats.TotalTaskCount} bài.";
            if (Suggestion == null) return general;
            // Làm tròn xuống để 59,9% không hiện thành 60%.
            return $"Độ tin cậy mới đạt {Math.Floor(100 * Suggestion.Confidence + 1e-9):0}%, cần ít nhất {100 * DefaultMlConfidencePolicy.ReviewThreshold:0}%. "
                + $"Độ tin cậy tăng theo số bài tập (hiện có {stats.TotalTaskCount}, tối đa tính {WeightRuleEngine.FullConfidenceTasks}) "
                + $"và số phút học trong 30 ngày qua (hiện có {stats.TotalStudyMinutesLast30Days}, tối đa tính {WeightRuleEngine.FullConfidenceMinutes}).";
        }

        private void BuildRows()
        {
            static string P(double v) => $"{100 * v:0.#}%";
            var now = _engine.Config;
            var next = Suggestion?.Suggested ?? now;
            SoSanh = new[]
            {
                new WeightRow("Thời hạn", P(now.TimeWeight), P(next.TimeWeight)),
                new WeightRow("Loại bài tập", P(now.TaskTypeWeight), P(next.TaskTypeWeight)),
                new WeightRow("Số tín chỉ", P(now.CreditWeight), P(next.CreditWeight)),
                new WeightRow("Độ khó", P(now.DifficultyWeight), P(next.DifficultyWeight)),
            };
        }

        /// <summary>Bước một: hỏi lại trước khi thay trọng số đang dùng.</summary>
        [RelayCommand(CanExecute = nameof(CanApply))]
        private void YeuCauApDung() => DangXacNhan = true;

        [RelayCommand]
        private void HuyApDung() => DangXacNhan = false;

        [RelayCommand(CanExecute = nameof(CanApply))]
        private void ApplySuggestion()
        {
            if (Suggestion == null) return;
            DangXacNhan = false;
            var cfg = _engine.Config;

            // Snapshot before-state for ground-truth log (capture before mutation)
            var before = new WeightConfig();
            Copy(cfg, before);

            Copy(Suggestion.Suggested, cfg);
            cfg.Normalize();
            try
            {
                _onSave(cfg);
            }
            catch (Exception)
            {
                Copy(before, cfg); // chưa ghi được xuống đĩa thì không dùng nửa vời
                ApplyStatus = "Không lưu được trọng số. Trọng số cũ vẫn được dùng.";
                return;
            }
            HasApplied = true;
            BuildRows();
            ApplyStatus = "Đã áp dụng. Điểm ưu tiên được tính lại ở lần mở trang tiếp theo.";

            // Ground-truth instrumentation: fire-and-forget, never blocks apply path
            _ = CrashLogger.Observe(LogWeightChangeAsync(before, Suggestion), "WeightChangeLog");
        }

        private static void Copy(WeightConfig from, WeightConfig to)
        {
            to.TimeWeight = from.TimeWeight;
            to.TaskTypeWeight = from.TaskTypeWeight;
            to.CreditWeight = from.CreditWeight;
            to.DifficultyWeight = from.DifficultyWeight;
        }

        private bool CanApply() => HasSuggestion && Suggestion != null && !HasApplied;

        private async Task LogWeightChangeAsync(WeightConfig before, WeightConfigSuggestion sugg)
        {
            if (_weightChangeLogRepo == null) return;
            try
            {
                var nowUtc = DateTime.UtcNow;
                var snapshot = _userStatsRepo != null
                    ? await _userStatsRepo.GetSnapshotAsync(nowUtc)
                    : new UserStatsSnapshot { ReferenceUtc = nowUtc };

                List<Guid> cohortIds = new();
                if (_studyTaskRepo != null)
                {
                    var all = await _studyTaskRepo.GetAllAsync();
                    cohortIds = all
                        .Where(t => t.TrangThai != StudyTaskStatus.HoanThanh)
                        .Select(t => t.MaTask)
                        .ToList();
                }

                await _weightChangeLogRepo.AddAsync(new WeightChangeLog
                {
                    Id = Guid.NewGuid(),
                    AppliedUtc = nowUtc,
                    Confidence = sugg.Confidence,
                    Rationale = sugg.Rationale ?? string.Empty,
                    BeforeTime = before.TimeWeight,
                    BeforeTaskType = before.TaskTypeWeight,
                    BeforeCredit = before.CreditWeight,
                    BeforeDifficulty = before.DifficultyWeight,
                    AfterTime = sugg.Suggested.TimeWeight,
                    AfterTaskType = sugg.Suggested.TaskTypeWeight,
                    AfterCredit = sugg.Suggested.CreditWeight,
                    AfterDifficulty = sugg.Suggested.DifficultyWeight,
                    BaselineMissRate = snapshot.MissRate,
                    BaselineAvgDelayDays = snapshot.AverageDelayDays,
                    BaselineFocusStreak = snapshot.FocusStreakDays,
                    BaselineStudyMinutes30 = snapshot.TotalStudyMinutesLast30Days,
                    BaselineTaskCount = snapshot.TotalTaskCount,
                    BaselineCompletedCount = snapshot.CompletedTaskCount,
                    CohortTaskIdsJson = JsonSerializer.Serialize(cohortIds),
                });
            }
            catch
            {
                // Logging is an enhancement — never propagate errors to the apply path.
            }
        }
    }
}
