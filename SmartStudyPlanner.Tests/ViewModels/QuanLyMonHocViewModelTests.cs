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
    public class QuanLyMonHocViewModelTests
    {
        private sealed class FakeHocKyRepository : IHocKyRepository
        {
            public int LuuCallCount;

            public Task<List<HocKy>> LayDanhSachHocKyAsync(CancellationToken ct = default) =>
                Task.FromResult(new List<HocKy>());

            public bool Fail;

            public Task LuuHocKyAsync(HocKy hocKy, CancellationToken ct = default)
            {
                if (Fail) throw new InvalidOperationException("save failed");
                LuuCallCount++;
                return Task.CompletedTask;
            }
        }

        [Fact]
        public async Task ThemMon_NormalizeEqualNameAlreadyLive_DoesNotAddSecondMonHoc()
        {
            var hocKy = new HocKy("HK1", DateTime.Today);
            hocKy.DanhSachMonHoc.Add(new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy });
            var repo = new FakeHocKyRepository();
            var vm = new QuanLyMonHocViewModel(hocKy, repo)
            {
                TenMon = "toán ",
                SoTinChi = "3",
            };

            await vm.ThemMonCommand.ExecuteAsync(null);

            Assert.Single(hocKy.DanhSachMonHoc);
            Assert.Equal(0, repo.LuuCallCount);
            Assert.Equal("Môn \"Toán\" đã tồn tại.", vm.LoiNhap);
        }

        [Fact]
        public async Task ThemMon_DistinctName_AddsMonHocAndSaves()
        {
            var hocKy = new HocKy("HK1", DateTime.Today);
            hocKy.DanhSachMonHoc.Add(new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy });
            var repo = new FakeHocKyRepository();
            var vm = new QuanLyMonHocViewModel(hocKy, repo)
            {
                TenMon = "Lý",
                SoTinChi = "2",
            };

            await vm.ThemMonCommand.ExecuteAsync(null);

            Assert.Equal(2, hocKy.DanhSachMonHoc.Count);
            Assert.Equal(1, repo.LuuCallCount);
        }

        private static (QuanLyMonHocViewModel Vm, HocKy HocKy, FakeHocKyRepository Repo) TwoSubjects()
        {
            var hocKy = new HocKy("HK1", DateTime.Today);
            var toan = new MonHoc("Toán", 3);
            toan.DanhSachTask.Add(new StudyTask("A", DateTime.Today, LoaiCongViec.BaiTapVeNha, 2) { TrangThai = StudyTaskStatus.HoanThanh });
            toan.DanhSachTask.Add(new StudyTask("B", DateTime.Today, LoaiCongViec.BaiTapVeNha, 2));
            hocKy.DanhSachMonHoc.Add(toan);
            hocKy.DanhSachMonHoc.Add(new MonHoc("Lý", 2));
            var repo = new FakeHocKyRepository();
            return (new QuanLyMonHocViewModel(hocKy, repo), hocKy, repo);
        }

        [Fact]
        public void HasUnsavedInput_OnlyWhenSomethingWasTyped()
        {
            var (vm, hocKy, _) = TwoSubjects();
            vm.MoFormThemCommand.Execute(null);
            Assert.False(vm.HasUnsavedInput);
            vm.TenMon = "Hóa";
            Assert.True(vm.HasUnsavedInput);

            vm.SuaMonCommand.Execute(hocKy.DanhSachMonHoc[0]);
            Assert.False(vm.HasUnsavedInput);
            vm.SoTinChi = "4";
            Assert.True(vm.HasUnsavedInput);

            vm.DongFormCommand.Execute(null);
            Assert.False(vm.HasUnsavedInput);
        }

        [Fact]
        public void Rows_ShowCreditsTasksAndProgress()
        {
            var (vm, _, _) = TwoSubjects();
            Assert.Equal(new[] { ("Toán", "3 tín chỉ · 2 bài tập · 1 đã xong", 50.0), ("Lý", "2 tín chỉ · 0 bài tập · 0 đã xong", 0.0) },
                vm.Rows.Select(r => (r.Name, r.Summary, r.Progress)));
        }

        [Theory]
        [InlineData("  ", "3", "Nhập tên môn.")]
        [InlineData("Hóa", "0", "Số tín chỉ là số nguyên từ 1.")]
        [InlineData("Hóa", "ba", "Số tín chỉ là số nguyên từ 1.")]
        public async Task ThemMon_InvalidInput_SaysWhatToFix(string name, string credits, string expected)
        {
            var (vm, _, repo) = TwoSubjects();
            vm.TenMon = name;
            vm.SoTinChi = credits;
            await vm.ThemMonCommand.ExecuteAsync(null);
            Assert.Equal(expected, vm.LoiNhap);
            Assert.Equal(0, repo.LuuCallCount);
        }

        [Fact]
        public async Task Rename_ToTheNameOfAnotherSubject_IsRefused_ButKeepingTheNameIsFine()
        {
            var (vm, hocKy, repo) = TwoSubjects();
            vm.SuaMonCommand.Execute(hocKy.DanhSachMonHoc[1]);
            vm.TenMon = "TOÁN";
            await vm.ThemMonCommand.ExecuteAsync(null);
            Assert.NotNull(vm.LoiNhap);
            Assert.True(vm.IsFormOpen);
            Assert.Equal("Lý", hocKy.DanhSachMonHoc[1].TenMonHoc);

            vm.TenMon = "Lý";
            vm.SoTinChi = "4";
            await vm.ThemMonCommand.ExecuteAsync(null);
            Assert.False(vm.IsFormOpen);
            Assert.StartsWith("4 tín chỉ", vm.Rows[1].Summary);
            Assert.Equal(1, repo.LuuCallCount);
        }

        [Fact]
        public async Task XoaMon_AsksWithTheScope_AndOnlyDeletesAfterYes()
        {
            var (vm, hocKy, repo) = TwoSubjects();
            string asked = "";
            vm.Confirm = text => { asked = text; return false; };
            await vm.XoaMonCommand.ExecuteAsync(vm.Rows[0]);
            Assert.Contains("2 bài tập", asked);
            Assert.Equal(2, hocKy.DanhSachMonHoc.Count);

            vm.Confirm = _ => true;
            await vm.XoaMonCommand.ExecuteAsync(vm.Rows[0]);
            Assert.Equal("Lý", Assert.Single(vm.Rows).Name);
            Assert.Equal(1, repo.LuuCallCount);
        }

        [Fact]
        public async Task XoaMon_SaveFails_PutsTheSubjectBack_AndDoesNotSayItWorked()
        {
            var (vm, hocKy, repo) = TwoSubjects();
            var notices = new List<string>();
            vm.OnNotice = notices.Add;
            vm.Confirm = _ => true;
            repo.Fail = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => vm.XoaMonCommand.ExecuteAsync(vm.Rows[0]));
            Assert.Equal(new[] { "Toán", "Lý" }, hocKy.DanhSachMonHoc.Select(m => m.TenMonHoc));
            Assert.Equal(2, vm.Rows.Count);
            Assert.Empty(notices);
        }

        [Fact]
        public async Task ThemMon_EditFailsToSave_KeepsTheFormButNotTheEdit()
        {
            var (vm, hocKy, repo) = TwoSubjects();
            vm.SuaMonCommand.Execute(hocKy.DanhSachMonHoc[0]);
            vm.TenMon = "Toán cao cấp";
            vm.SoTinChi = "4";
            int credits = hocKy.DanhSachMonHoc[0].SoTinChi;
            repo.Fail = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => vm.ThemMonCommand.ExecuteAsync(null));

            Assert.Equal("Toán cao cấp", vm.TenMon);
            Assert.True(vm.IsFormOpen);
            Assert.Equal("Toán", hocKy.DanhSachMonHoc[0].TenMonHoc);
            Assert.Equal(credits, hocKy.DanhSachMonHoc[0].SoTinChi);
        }

        [Fact]
        public async Task ThemMon_NormalizeEqualToDeletedMonHoc_StillAdds()
        {
            var hocKy = new HocKy("HK1", DateTime.Today);
            hocKy.DanhSachMonHoc.Add(new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy, IsDeleted = true });
            var repo = new FakeHocKyRepository();
            var vm = new QuanLyMonHocViewModel(hocKy, repo)
            {
                TenMon = "toán",
                SoTinChi = "3",
            };

            await vm.ThemMonCommand.ExecuteAsync(null);

            Assert.Equal(2, hocKy.DanhSachMonHoc.Count);
            Assert.Equal(1, repo.LuuCallCount);
        }
    }
}
