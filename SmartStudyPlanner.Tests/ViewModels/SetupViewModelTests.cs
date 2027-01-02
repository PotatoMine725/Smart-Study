using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SmartStudyPlanner.Infrastructure.Persistence.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.ViewModels;
using Xunit;

namespace SmartStudyPlanner.Tests.ViewModels
{
    public class SetupViewModelTests
    {
        private sealed class Repository : IHocKyRepository
        {
            public List<HocKy> Saved = new();
            public Task? Gate;

            public async Task<List<HocKy>> LayDanhSachHocKyAsync(CancellationToken ct = default)
            {
                if (Gate != null) await Gate;
                return Saved.ToList();
            }

            public Task LuuHocKyAsync(HocKy hocKy, CancellationToken ct = default) => Task.CompletedTask;
        }

        private static (SetupViewModel Vm, Repository Repo, List<HocKy> Opened, List<string> Notices) Build()
        {
            var repo = new Repository { Saved = { new HocKy("HK1", DateTime.Today), new HocKy("HK2", DateTime.Today) } };
            var opened = new List<HocKy>();
            var notices = new List<string>();
            return (new SetupViewModel(repo) { OnSetupCompleted = opened.Add, OnNotice = notices.Add }, repo, opened, notices);
        }

        [Fact]
        public async Task TiepTuc_DoiLuaChonTrongLucDoc_MoHocKyDangChon()
        {
            var (vm, repo, opened, _) = Build();
            var gate = new TaskCompletionSource();
            repo.Gate = gate.Task;

            var running = vm.TiepTucHocKyCuCommand.ExecuteAsync(null);
            vm.HocKyDuocChon = vm.DanhSachHocKyCu[1];
            gate.SetResult();
            await running;

            Assert.Equal("HK2", Assert.Single(opened).Ten);
        }

        [Fact]
        public async Task TiepTuc_HocKyKhongCon_NapLaiDanhSachVaBao()
        {
            var (vm, repo, opened, notices) = Build();
            repo.Saved.RemoveAt(0);

            await vm.TiepTucHocKyCuCommand.ExecuteAsync(null);

            Assert.Empty(opened);
            Assert.Single(notices);
            Assert.Equal("HK2", Assert.Single(vm.DanhSachHocKyCu).Ten);
            Assert.Equal("HK2", vm.HocKyDuocChon.Ten);

            repo.Saved.Clear();
            await vm.TiepTucHocKyCuCommand.ExecuteAsync(null);
            Assert.False(vm.CoHocKyCu);
        }
    }
}
