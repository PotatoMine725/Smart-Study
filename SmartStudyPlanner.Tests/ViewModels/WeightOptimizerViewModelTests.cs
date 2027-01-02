using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Services.ML.WeightOptimizer;
using SmartStudyPlanner.Core.ML.Contracts;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.ViewModels;
using System.Threading;
using System.Threading.Tasks;
using SmartStudyPlanner.Services.ML;

namespace SmartStudyPlanner.Tests.ViewModels
{
    public class WeightOptimizerViewModelTests
    {
        // ── inline stubs ──────────────────────────────────────────────────

        private sealed class StubDecisionEngine : IDecisionEngine
        {
            public WeightConfig Config { get; } = new();
            public WeightConfigSuggestion? SuggestionResult { get; set; }

            public Task? Gate;
            public int Calls;

            public async Task<WeightConfigSuggestion?> SuggestWeightConfigAsync(CancellationToken ct = default)
            {
                Calls++;
                if (Gate != null) await Gate;
                return SuggestionResult;
            }

            public double CalculatePriority(StudyTask t, MonHoc m) => 0;
            public int CalculateRawSuggestedMinutes(StudyTask t) => 0;
            public string SuggestStudyTime(StudyTask t) => string.Empty;
            public StudyTimePredictionResult PredictStudyMinutes(StudyTask t, MonHoc m) => new StudyTimePredictionResult(0, false, 0f);
        }

        private sealed class StubPolicy : IMlConfidencePolicy
        {
            private readonly double _autoApply;
            private readonly double _review;

            public StubPolicy(double autoApply = 0.75, double review = 0.60)
            {
                _autoApply = autoApply;
                _review = review;
            }

            public MlConfidenceDecision Decide(double confidence)
            {
                if (confidence >= _autoApply) return MlConfidenceDecision.AutoApply;
                if (confidence >= _review) return MlConfidenceDecision.Review;
                return MlConfidenceDecision.Reject;
            }
        }

        private static WeightConfigSuggestion MakeSuggestion(double confidence) => new()
        {
            Suggested = new WeightConfig { TimeWeight = 0.50, TaskTypeWeight = 0.25, CreditWeight = 0.15, DifficultyWeight = 0.10 },
            Confidence = confidence,
            Rationale = "Test rationale"
        };

        // ── tests ────────────────────────────────────────────────────────

        [Fact]
        public async Task LoadSuggestion_WhenDecisionReject_HasSuggestionFalse()
        {
            var engine = new StubDecisionEngine { SuggestionResult = MakeSuggestion(0.40) };
            var vm = new WeightOptimizerViewModel(engine, new StubPolicy(), _ => { });

            await vm.LoadSuggestionCommand.ExecuteAsync(null);

            Assert.False(vm.HasSuggestion);
            Assert.Equal(MlConfidenceDecision.Reject, vm.Decision);
            Assert.False(vm.IsHighConfidence);
            Assert.False(string.IsNullOrWhiteSpace(vm.StatusMessage));
        }

        [Fact]
        public async Task LoadSuggestion_WhileOneIsRunning_DoesNotStartAnother()
        {
            var gate = new TaskCompletionSource();
            var engine = new StubDecisionEngine { SuggestionResult = MakeSuggestion(0.87), Gate = gate.Task };
            var vm = new WeightOptimizerViewModel(engine, new StubPolicy(), _ => { });

            var first = vm.LoadSuggestionCommand.ExecuteAsync(null);
            var second = vm.LoadSuggestionCommand.ExecuteAsync(null);
            gate.SetResult();
            await Task.WhenAll(first, second);

            Assert.Equal(1, engine.Calls);
            Assert.True(vm.HasSuggestion);
        }

        [Fact]
        public async Task LoadSuggestion_WhenDecisionReview_HasSuggestionTrue_IsHighConfidenceFalse()
        {
            var engine = new StubDecisionEngine { SuggestionResult = MakeSuggestion(0.68) };
            var vm = new WeightOptimizerViewModel(engine, new StubPolicy(), _ => { });

            await vm.LoadSuggestionCommand.ExecuteAsync(null);

            Assert.True(vm.HasSuggestion);
            Assert.Equal(MlConfidenceDecision.Review, vm.Decision);
            Assert.False(vm.IsHighConfidence);
        }

        [Fact]
        public async Task LoadSuggestion_WhenDecisionAutoApply_HasSuggestionTrue_IsHighConfidenceTrue()
        {
            var engine = new StubDecisionEngine { SuggestionResult = MakeSuggestion(0.87) };
            var vm = new WeightOptimizerViewModel(engine, new StubPolicy(), _ => { });

            await vm.LoadSuggestionCommand.ExecuteAsync(null);

            Assert.True(vm.HasSuggestion);
            Assert.Equal(MlConfidenceDecision.AutoApply, vm.Decision);
            Assert.True(vm.IsHighConfidence);
        }

        [Fact]
        public async Task ApplySuggestion_MutatesDecisionEngineConfig()
        {
            var engine = new StubDecisionEngine { SuggestionResult = MakeSuggestion(0.87) };
            WeightConfig? savedConfig = null;
            var vm = new WeightOptimizerViewModel(engine, new StubPolicy(), cfg => savedConfig = cfg);
            await vm.LoadSuggestionCommand.ExecuteAsync(null);

            vm.ApplySuggestionCommand.Execute(null);

            Assert.Equal(0.50, engine.Config.TimeWeight, precision: 3);
            Assert.Equal(0.25, engine.Config.TaskTypeWeight, precision: 3);
            Assert.NotNull(savedConfig);
            Assert.False(string.IsNullOrEmpty(vm.ApplyStatus));
        }

        [Fact]
        public async Task LoadSuggestion_WhenNullResult_HasSuggestionFalse()
        {
            var engine = new StubDecisionEngine { SuggestionResult = null };
            var vm = new WeightOptimizerViewModel(engine, new StubPolicy(), _ => { });

            await vm.LoadSuggestionCommand.ExecuteAsync(null);

            Assert.False(vm.HasSuggestion);
            Assert.Equal(MlConfidenceDecision.Reject, vm.Decision);
        }

        // ---- S11: điều kiện dữ liệu và xác nhận ----

        // Đề xuất do WeightRuleEngine thật tính từ snapshot.
        private static async Task<WeightOptimizerViewModel> FromStats(int tasks, int minutes)
        {
            var stats = new UserStatsSnapshot { TotalTaskCount = tasks, TotalStudyMinutesLast30Days = minutes };
            var engine = new StubDecisionEngine { SuggestionResult = WeightRuleEngine.Compute(new WeightConfig(), stats) };
            var vm = new WeightOptimizerViewModel(engine, new DefaultMlConfidencePolicy(), _ => { }, userStatsRepo: new FixedStats(stats));
            await vm.LoadSuggestionCommand.ExecuteAsync(null);
            return vm;
        }

        [Fact]
        public async Task BonBai_BaoThieuMotBai()
        {
            var vm = await FromStats(4, 600);
            Assert.False(vm.HasSuggestion);
            Assert.Contains("Hiện có 4 bài, còn thiếu 1 bài", vm.StatusMessage);
        }

        [Fact]
        public async Task NamBai_DoTinCayThap_BaoDoTinCay_KhongBaoThieuBai()
        {
            var vm = await FromStats(5, 500); // 0,125 + 0,4167
            Assert.False(vm.HasSuggestion);
            Assert.Contains("đạt 54%, cần ít nhất 60%", vm.StatusMessage);
            Assert.DoesNotContain("còn thiếu", vm.StatusMessage);
        }

        [Fact]
        public async Task NamBai_DuPhutHoc_CoDeXuat() => Assert.True((await FromStats(5, 600)).HasSuggestion); // 0,625

        [Fact]
        public async Task ApDung_PhaiXacNhan_VaChiMotLan()
        {
            var engine = new StubDecisionEngine { SuggestionResult = MakeSuggestion(0.87) };
            int saves = 0;
            var vm = new WeightOptimizerViewModel(engine, new StubPolicy(), _ => saves++);
            await vm.LoadSuggestionCommand.ExecuteAsync(null);
            Assert.Equal(("40%", "50%"), (vm.SoSanh[0].Current, vm.SoSanh[0].Suggested));

            vm.YeuCauApDungCommand.Execute(null);
            Assert.True(vm.DangXacNhan);
            Assert.Equal(0, saves);
            vm.HuyApDungCommand.Execute(null);
            Assert.False(vm.DangXacNhan);

            vm.ApplySuggestionCommand.Execute(null);
            Assert.Equal(1, saves);
            Assert.Equal("50%", vm.SoSanh[0].Current);
            Assert.False(vm.ApplySuggestionCommand.CanExecute(null));
        }

        [Fact]
        public async Task ApDung_LuuLoi_GiuTrongSoCu()
        {
            var engine = new StubDecisionEngine { SuggestionResult = MakeSuggestion(0.87) };
            var vm = new WeightOptimizerViewModel(engine, new StubPolicy(), _ => throw new System.IO.IOException("disk"));
            await vm.LoadSuggestionCommand.ExecuteAsync(null);
            vm.ApplySuggestionCommand.Execute(null);
            Assert.Equal(0.40, engine.Config.TimeWeight, precision: 3);
            Assert.Contains("Không lưu được", vm.ApplyStatus);
            Assert.True(vm.ApplySuggestionCommand.CanExecute(null));
        }

        private sealed class FixedStats : IUserStatsRepository
        {
            private readonly UserStatsSnapshot _stats;
            public FixedStats(UserStatsSnapshot stats) => _stats = stats;
            public Task<UserStatsSnapshot> GetSnapshotAsync(System.DateTime referenceUtc, CancellationToken ct = default) => Task.FromResult(_stats);
        }
    }
}
