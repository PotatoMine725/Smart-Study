using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Models.Telemetry;
using SmartStudyPlanner.Services.ML;
using SmartStudyPlanner.Services.ML.Schema;
using SmartStudyPlanner.ViewModels;
using Xunit;

namespace SmartStudyPlanner.Tests.ViewModels
{
    public class ModelTrainingViewModelTests
    {
        private static (ModelTrainingViewModel Vm, Outcomes Outcomes, SpyModel Model) Build(int sessions, int rows)
        {
            var logs = Enumerable.Range(0, sessions).Select(_ => new StudyLog()).ToList();
            var outcomes = new Outcomes { Count = rows };
            var model = new SpyModel();
            return (new ModelTrainingViewModel(new HocKy("HK", DateTime.Today), new AnalyticsViewModelTests.LogRepository(logs), outcomes,
                new StudyTimeTrainingDataSource(outcomes), () => model), outcomes, model);
        }

        [Theory]
        [InlineData(49, false, "49/50 phiên học, còn thiếu 1 phiên")]
        [InlineData(50, true, "50 phiên học, đủ điều kiện")]
        public async Task SoPhienHoc_BatNut(int sessions, bool enabled, string line)
        {
            var (vm, _, model) = Build(sessions, 50);
            await vm.LoadAsync();
            Assert.Equal(enabled, vm.RetrainModelCommand.CanExecute(null));
            Assert.Contains(line, vm.SessionLine);
            await vm.RetrainModelCommand.ExecuteAsync(null);
            Assert.Equal(enabled, model.Data != null);
        }

        [Theory]
        [InlineData(49, true, 180)] // dữ liệu giả lập: 3 nhóm 60 dòng
        [InlineData(50, false, 50)]
        public async Task SoKetQuaThat_QuyetDinhNguon_VaDuocBaoTruoc(int rows, bool synthetic, int trainedRows)
        {
            var (vm, _, model) = Build(50, rows);
            await vm.LoadAsync();
            Assert.Equal(synthetic, vm.DataLine.Contains("dữ liệu giả lập"));
            Assert.Contains($"{rows}", vm.DataLine);
            Assert.Equal(synthetic, vm.ButtonText.Contains("giả lập"));

            await vm.RetrainModelCommand.ExecuteAsync(null);
            Assert.Equal(trainedRows, model.Data!.Count);
            Assert.Equal(synthetic, vm.ResultMessage.Contains("giả lập"));
        }

        [Fact]
        public async Task DaBaoDuLieuThat_NhungKhongConDu_ThiKhongDungGiaLap()
        {
            var (vm, outcomes, model) = Build(50, 50);
            await vm.LoadAsync();
            outcomes.Count = 49;
            await vm.RetrainModelCommand.ExecuteAsync(null);
            Assert.Null(model.Data);
            Assert.True(vm.UsesSyntheticData);
            Assert.NotEmpty(vm.ResultMessage);
        }

        [Fact]
        public async Task MoHinhKem_HoacLoi_KhongBaoLaDaXong()
        {
            var (vm, _, model) = Build(50, 50);
            await vm.LoadAsync();
            model.Replaces = false;
            await vm.RetrainModelCommand.ExecuteAsync(null);
            Assert.Contains("giữ mô hình cũ", vm.ResultMessage);
            model.Throws = true;
            await vm.RetrainModelCommand.ExecuteAsync(null);
            Assert.Contains("Không huấn luyện được", vm.ResultMessage);
        }

        private sealed class Outcomes : IStudyTimeOutcomeLogRepository
        {
            public int Count;
            public Task AddAsync(StudyTimeOutcomeLog entry, CancellationToken ct = default) => Task.CompletedTask;
            public Task<int> CountAsync(CancellationToken ct = default) => Task.FromResult(Count);
            public Task<IReadOnlyList<StudyTimeOutcomeLog>> GetAllAsync(CancellationToken ct = default)
                => Task.FromResult<IReadOnlyList<StudyTimeOutcomeLog>>(Enumerable.Range(0, Count).Select(_ => new StudyTimeOutcomeLog { ActualMinutes = 45 }).ToList());
            public Task<IReadOnlyList<StudyTimeOutcomeLog>> GetSinceAsync(DateTime since, CancellationToken ct = default) => GetAllAsync(ct);
        }

        private sealed class SpyModel : IMLModelManager
        {
            public IReadOnlyList<StudyTimeInput>? Data;
            public bool Replaces = true, Throws;
            public bool IsReady => true;
            public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;
            public Task<bool> RetrainAsync(IReadOnlyList<StudyTimeInput> data, CancellationToken ct = default)
            {
                if (Throws) throw new InvalidOperationException("disk");
                Data = data;
                return Task.FromResult(Replaces);
            }
            public Task<float> EvaluateR2Async(CancellationToken ct = default) => Task.FromResult(0.5f);
            public int PredictMinutes(StudyTimeInput input) => 60;
        }
    }
}
