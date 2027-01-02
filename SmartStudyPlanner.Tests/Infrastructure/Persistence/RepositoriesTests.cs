using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SmartStudyPlanner.Data;
using SmartStudyPlanner.Infrastructure.Persistence.SQLite.Repositories;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Tests.Fixtures;
using Xunit;
using Xunit.Abstractions;

namespace SmartStudyPlanner.Tests.Infrastructure.Persistence
{
    /// <summary>
    /// Integration tests cho các repository abstraction trong Slice 4.
    /// Dùng in-memory SQLite (shared connection) — pattern giống TaskNotesTests.
    /// </summary>
    public class RepositoriesTests
    {
        private readonly ITestOutputHelper _output;

        public RepositoriesTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static (SqliteConnection conn, Func<AppDbContext> factory) NewDb()
        {
            var conn = new SqliteConnection("Data Source=:memory:");
            conn.Open();
            // Tạo schema lần đầu — các call sau dùng cùng connection nên data persist.
            using (var seed = TestDb.Create(conn)) { /* EnsureCreated done */ }
            return (conn, () => TestDb.Create(conn));
        }

        [Fact]
        public async Task StudyTaskRepository_AddGetUpdateDelete_RoundTrip()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            Guid maMonHoc;
            using (var ctx = TestDb.Create(conn))
            {
                var seeded = await TestDb.SeedTaskAsync(ctx);
                maMonHoc = seeded.MaMonHoc;
            }

            var repo = new SqliteStudyTaskRepository(factory);
            var task = new StudyTask("T1", DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = maMonHoc,
                MucDoCanhBao = "An toàn",
            };
            await repo.AddAsync(task);

            var loaded = await repo.GetAsync(task.MaTask);
            Assert.NotNull(loaded);
            Assert.Equal("T1", loaded!.TenTask);

            loaded.TenTask = "T1-updated";
            await repo.UpdateAsync(loaded);

            var reload = await repo.GetAsync(task.MaTask);
            Assert.Equal("T1-updated", reload!.TenTask);

            await repo.DeleteAsync(task.MaTask);
            Assert.Null(await repo.GetAsync(task.MaTask));
        }

        [Fact]
        public async Task StudyTaskRepository_DeleteAsync_CascadesToNoteAndLinks()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            Guid maMonHoc;
            using (var ctx = TestDb.Create(conn))
            {
                var seeded = await TestDb.SeedTaskAsync(ctx);
                maMonHoc = seeded.MaMonHoc;
            }

            var repo = new SqliteStudyTaskRepository(factory);
            var task = new StudyTask("T1", DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = maMonHoc,
                MucDoCanhBao = "An toàn",
            };
            await repo.AddAsync(task);

            using (var ctx = factory())
            {
                ctx.TaskNotes.Add(new TaskNote { MaTask = task.MaTask, Content = "note" });
                ctx.TaskReferenceLinks.Add(new TaskReferenceLink { MaTask = task.MaTask, Title = "L", Url = "https://l.com" });
                await ctx.SaveChangesAsync();
            }

            await repo.DeleteAsync(task.MaTask);

            using var probe = factory();
            var deletedTask = await probe.StudyTasks.FirstOrDefaultAsync(t => t.MaTask == task.MaTask);
            Assert.NotNull(deletedTask);
            Assert.True(deletedTask!.IsDeleted);

            var note = await probe.TaskNotes.FirstOrDefaultAsync(n => n.MaTask == task.MaTask);
            Assert.NotNull(note);
            Assert.True(note!.IsDeleted);

            var link = await probe.TaskReferenceLinks.FirstOrDefaultAsync(l => l.MaTask == task.MaTask);
            Assert.NotNull(link);
            Assert.True(link!.IsDeleted);
        }

        [Fact]
        public async Task StudyLogRepository_AddGetByTaskAndSince()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            var repo = new SqliteStudyLogRepository(factory);

            var maTask = Guid.NewGuid();
            var baseTime = new DateTime(2026, 5, 1, 8, 0, 0);

            await repo.AddAsync(new StudyLog { MaTask = maTask, NgayHoc = baseTime, SoPhutHoc = 30, CreatedAtUtc = baseTime });
            await repo.AddAsync(new StudyLog { MaTask = maTask, NgayHoc = baseTime.AddDays(1), SoPhutHoc = 45, CreatedAtUtc = baseTime.AddDays(1) });
            await repo.AddAsync(new StudyLog { MaTask = Guid.NewGuid(), NgayHoc = baseTime, SoPhutHoc = 10, CreatedAtUtc = baseTime });

            var byTask = await repo.GetByTaskAsync(maTask);
            Assert.Equal(2, byTask.Count);

            var sinceDay2 = await repo.GetSinceAsync(baseTime.AddDays(1));
            Assert.Single(sinceDay2);
            Assert.Equal(45, sinceDay2[0].SoPhutHoc);
        }

        [Fact]
        public async Task MonHocRepository_GetByHocKy_TraVeKemTasks()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            using (var ctx = TestDb.Create(conn))
            {
                await TestDb.SeedTaskAsync(ctx);
            }

            var repo = new SqliteMonHocRepository(factory);

            using var probe = TestDb.Create(conn);
            var hocKyId = (await probe.HocKys.FirstAsync()).MaHocKy;

            var monHocs = await repo.GetByHocKyAsync(hocKyId);
            Assert.Single(monHocs);
            Assert.Single(monHocs[0].DanhSachTask);
        }

        [Fact]
        public async Task UserStatsRepository_TinhMissRateVaStreakDung()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            var reference = new DateTime(2026, 5, 18);

            using (var ctx = TestDb.Create(conn))
            {
                var hocKy = new HocKy("HK", DateTime.Today);
                var monHoc = new MonHoc("MH", 3) { MaHocKy = hocKy.MaHocKy };
                hocKy.DanhSachMonHoc.Add(monHoc);
                ctx.HocKys.Add(hocKy);
                await ctx.SaveChangesAsync();
                var maMonHoc = monHoc.MaMonHoc;
                // 2 task hoàn thành, 1 task overdue, 1 task tương lai
                ctx.StudyTasks.AddRange(
                    new StudyTask { MaMonHoc = maMonHoc, TenTask = "done-on-time", HanChot = reference.AddDays(-5),
                        TrangThai = StudyTaskStatus.HoanThanh, NgayHoanThanh = reference.AddDays(-6), MucDoCanhBao = "x" },
                    new StudyTask { MaMonHoc = maMonHoc, TenTask = "done-late", HanChot = reference.AddDays(-10),
                        TrangThai = StudyTaskStatus.HoanThanh, NgayHoanThanh = reference.AddDays(-8), MucDoCanhBao = "x" },
                    new StudyTask { MaMonHoc = maMonHoc, TenTask = "overdue", HanChot = reference.AddDays(-2),
                        TrangThai = StudyTaskStatus.ChuaLam, MucDoCanhBao = "x" },
                    new StudyTask { MaMonHoc = maMonHoc, TenTask = "future", HanChot = reference.AddDays(5),
                        TrangThai = StudyTaskStatus.ChuaLam, MucDoCanhBao = "x" }
                );
                // Streak: 3 ngày liên tiếp tới reference
                ctx.StudyLogs.AddRange(
                    new StudyLog { MaTask = Guid.NewGuid(), NgayHoc = reference, SoPhutHoc = 30, CreatedAtUtc = reference },
                    new StudyLog { MaTask = Guid.NewGuid(), NgayHoc = reference.AddDays(-1), SoPhutHoc = 45, CreatedAtUtc = reference.AddDays(-1) },
                    new StudyLog { MaTask = Guid.NewGuid(), NgayHoc = reference.AddDays(-2), SoPhutHoc = 20, CreatedAtUtc = reference.AddDays(-2) }
                    // gap day -3 → streak dừng ở 3
                );
                await ctx.SaveChangesAsync();
            }

            var repo = new SqliteUserStatsRepository(factory);
            var snap = await repo.GetSnapshotAsync(reference);

            Assert.Equal(4, snap.TotalTaskCount);
            Assert.Equal(2, snap.CompletedTaskCount);
            Assert.Equal(1, snap.OverdueTaskCount);
            Assert.Equal(0.25, snap.MissRate);
            // done-late: 2 ngày trễ; done-on-time hoàn thành trước hạn → không tính vào avg
            Assert.Equal(2.0, snap.AverageDelayDays);
            Assert.Equal(3, snap.FocusStreakDays);
            Assert.Equal(95, snap.TotalStudyMinutesLast30Days);
        }

        /// <summary>Hạn là một ngày, nên bài đến hạn hôm nay chưa quá hạn, giống trạng thái trên các trang.</summary>
        [Fact]
        public async Task UserStats_TaskDueToday_IsNotOverdue()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            var now = new DateTime(2026, 12, 29, 15, 0, 0);
            var hocKy = new HocKy("HK1", now.Date);
            var monHoc = new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy };
            foreach (int day in new[] { -1, 0 })
                monHoc.DanhSachTask.Add(new StudyTask("T" + day, now.Date.AddDays(day), LoaiCongViec.BaiTapVeNha, 2) { MaMonHoc = monHoc.MaMonHoc, MucDoCanhBao = "x" });
            hocKy.DanhSachMonHoc.Add(monHoc);
            await new SqliteHocKyRepository(factory).LuuHocKyAsync(hocKy);

            var snap = await new SqliteUserStatsRepository(factory).GetSnapshotAsync(now);

            Assert.Equal((1, 0.5), (snap.OverdueTaskCount, snap.MissRate));
        }

        /// <summary>Đang ở màn hình chọn học kỳ vẫn thêm bài được bằng Ctrl+N. Bấm Tiếp tục không được mở bản đã cũ,
        /// vì lần lưu sau sẽ xóa bài vừa thêm.</summary>
        [Fact]
        public async Task Setup_ContinueAfterTheSemesterWasEdited_OpensAndKeepsTheEdit()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            var repo = new SqliteHocKyRepository(factory);
            var open = new HocKy("HK1", DateTime.Today);
            var monHoc = new MonHoc("Toán", 3) { MaHocKy = open.MaHocKy };
            open.DanhSachMonHoc.Add(monHoc);
            await repo.LuuHocKyAsync(open);

            HocKy? opened = null;
            var setup = new SmartStudyPlanner.ViewModels.SetupViewModel(repo) { OnSetupCompleted = h => opened = h };
            for (int i = 0; i < 100 && setup.HocKyDuocChon == null; i++) await Task.Delay(10);

            monHoc.DanhSachTask.Add(new StudyTask("Vừa thêm", DateTime.Today, LoaiCongViec.BaiTapVeNha, 2) { MaMonHoc = monHoc.MaMonHoc, MucDoCanhBao = "x" });
            await repo.LuuHocKyAsync(open);
            setup.TiepTucHocKyCuCommand.Execute(null);
            for (int i = 0; i < 100 && opened == null; i++) await Task.Delay(10);

            Assert.NotNull(opened);
            Assert.Single(opened!.DanhSachMonHoc[0].DanhSachTask);
            await repo.LuuHocKyAsync(opened);
            Assert.Single((await repo.LayDanhSachHocKyAsync())[0].DanhSachMonHoc[0].DanhSachTask);
        }

        [Fact]
        public async Task HocKyRepository_LuuVaLayDanhSach_RoundTripVaOverwrite()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            var repo = new SqliteHocKyRepository(factory);

            var hocKy = new HocKy("HK1", DateTime.Today);
            var monHoc = new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy };
            monHoc.DanhSachTask.Add(new StudyTask("T1", DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = monHoc.MaMonHoc,
                MucDoCanhBao = "An toàn",
            });
            hocKy.DanhSachMonHoc.Add(monHoc);

            await repo.LuuHocKyAsync(hocKy);

            var loaded = await repo.LayDanhSachHocKyAsync();
            Assert.Single(loaded);
            Assert.Single(loaded[0].DanhSachMonHoc);
            Assert.Single(loaded[0].DanhSachMonHoc[0].DanhSachTask);
            Assert.Equal("T1", loaded[0].DanhSachMonHoc[0].DanhSachTask[0].TenTask);

            // Overwrite cùng MaHocKy: thêm task thứ 2 → không nhân đôi học kỳ, dữ liệu mới đầy đủ.
            hocKy.DanhSachMonHoc[0].DanhSachTask.Add(new StudyTask("T2", DateTime.Today.AddDays(5), LoaiCongViec.ThiGiuaKy, 3)
            {
                MaMonHoc = monHoc.MaMonHoc,
                MucDoCanhBao = "An toàn",
            });
            await repo.LuuHocKyAsync(hocKy);

            var reloaded = await repo.LayDanhSachHocKyAsync();
            Assert.Single(reloaded); // không nhân đôi học kỳ
            Assert.Equal(2, reloaded[0].DanhSachMonHoc[0].DanhSachTask.Count);
        }

        [Fact]
        public async Task HocKyRepository_DeleteTaskByAbsence_TombstonesNotHardDeletes()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            var repo = new SqliteHocKyRepository(factory);

            var hocKy = new HocKy("HK1", DateTime.Today);
            var monHoc = new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy };
            var task = new StudyTask("T1", DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = monHoc.MaMonHoc,
                MucDoCanhBao = "An toàn",
            };
            monHoc.DanhSachTask.Add(task);
            hocKy.DanhSachMonHoc.Add(monHoc);
            await repo.LuuHocKyAsync(hocKy);

            // User deletes the task in the UI -> dropped from the in-memory graph -> re-save (implicit-absence delete).
            hocKy.DanhSachMonHoc[0].DanhSachTask.Remove(task);
            await repo.LuuHocKyAsync(hocKy);

            var reloaded = await repo.LayDanhSachHocKyAsync();
            Assert.Empty(reloaded[0].DanhSachMonHoc[0].DanhSachTask); // read path filters tombstoned rows out

            using var probe = factory();
            var stillThere = await probe.StudyTasks.FirstOrDefaultAsync(t => t.MaTask == task.MaTask);
            Assert.NotNull(stillThere); // tombstoned, not hard-deleted
            Assert.True(stillThere!.IsDeleted);
        }

        [Fact]
        public async Task HocKyRepository_DeleteMonHocByAbsence_CascadesTombstoneToItsTasks()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            var repo = new SqliteHocKyRepository(factory);

            var hocKy = new HocKy("HK1", DateTime.Today);
            var monHoc = new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy };
            var task = new StudyTask("T1", DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = monHoc.MaMonHoc,
                MucDoCanhBao = "An toàn",
            };
            monHoc.DanhSachTask.Add(task);
            hocKy.DanhSachMonHoc.Add(monHoc);
            await repo.LuuHocKyAsync(hocKy);

            hocKy.DanhSachMonHoc.Remove(monHoc);
            await repo.LuuHocKyAsync(hocKy);

            using var probe = factory();
            var monStillThere = await probe.MonHocs.FirstOrDefaultAsync(m => m.MaMonHoc == monHoc.MaMonHoc);
            Assert.NotNull(monStillThere);
            Assert.True(monStillThere!.IsDeleted);
            var taskStillThere = await probe.StudyTasks.FirstOrDefaultAsync(t => t.MaTask == task.MaTask);
            Assert.NotNull(taskStillThere);
            Assert.True(taskStillThere!.IsDeleted);
        }

        // Manual QA scenario E6 (docs/plans/2026-08-19-e6-cascade-coverage-test.md): delete a subject
        // carrying SEVERAL tasks and confirm a *sibling* subject is untouched. The single-task test
        // above pins the cascade reaching one child; this pins it reaching every child AND stopping
        // at the victim's edge -- neither of which the suite exercised.
        // "Toán" and "Lý" must stay distinct under MonHocIdentity.Normalize: give both subjects the
        // same name and LayDanhSachHocKyAsync's dedup merges them, which quietly turns this into a
        // clone-merge test and drops the sibling coverage it exists for.
        [Fact]
        public async Task HocKyRepository_DeleteMonHocWithSeveralTasks_LeavesSiblingSubjectUntouched()
        {
            static StudyTask NewTask(string ten, Guid maMonHoc) =>
                new StudyTask(ten, DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
                {
                    MaMonHoc = maMonHoc,
                    MucDoCanhBao = "An toàn",
                };

            var (conn, factory) = NewDb();
            using var _ = conn;
            var repo = new SqliteHocKyRepository(factory);

            var hocKy = new HocKy("HK1", DateTime.Today);

            var victim = new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy };
            var t1 = NewTask("T1", victim.MaMonHoc);
            var t2 = NewTask("T2", victim.MaMonHoc);
            victim.DanhSachTask.Add(t1);
            victim.DanhSachTask.Add(t2);

            var sibling = new MonHoc("Lý", 3) { MaHocKy = hocKy.MaHocKy };
            var s1 = NewTask("S1", sibling.MaMonHoc);
            sibling.DanhSachTask.Add(s1);

            hocKy.DanhSachMonHoc.Add(victim);
            hocKy.DanhSachMonHoc.Add(sibling);
            await repo.LuuHocKyAsync(hocKy);

            // Exactly what QuanLyMonHocViewModel.XoaMon does: drop it from the in-memory graph and
            // re-save the whole HocKy (implicit-absence delete). No task changes parent here.
            hocKy.DanhSachMonHoc.Remove(victim);
            await repo.LuuHocKyAsync(hocKy);

            // Assert against rows through a fresh context -- the in-memory graph is the thing under test.
            using var probe = factory();

            var victimRow = await probe.MonHocs.FirstOrDefaultAsync(m => m.MaMonHoc == victim.MaMonHoc);
            Assert.NotNull(victimRow);
            Assert.True(victimRow!.IsDeleted); // tombstoned, not hard-deleted

            // Each child by identity -- a count would still pass if the cascade reached only T1.
            var t1Row = await probe.StudyTasks.FirstOrDefaultAsync(t => t.MaTask == t1.MaTask);
            Assert.NotNull(t1Row);
            Assert.True(t1Row!.IsDeleted);
            var t2Row = await probe.StudyTasks.FirstOrDefaultAsync(t => t.MaTask == t2.MaTask);
            Assert.NotNull(t2Row);
            Assert.True(t2Row!.IsDeleted);

            // ...and stopping there. No Rev assertion on the sibling: CopySyncSafeValues runs over
            // every surviving MonHoc on every save, so a bump there can be legitimate.
            var siblingRow = await probe.MonHocs.FirstOrDefaultAsync(m => m.MaMonHoc == sibling.MaMonHoc);
            Assert.NotNull(siblingRow);
            Assert.False(siblingRow!.IsDeleted);
            var s1Row = await probe.StudyTasks.FirstOrDefaultAsync(t => t.MaTask == s1.MaTask);
            Assert.NotNull(s1Row);
            Assert.False(s1Row!.IsDeleted);
        }

        [Fact]
        public async Task HocKyRepository_DeleteTaskByAbsence_CascadesToNoteAndLinks()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            var repo = new SqliteHocKyRepository(factory);

            var hocKy = new HocKy("HK1", DateTime.Today);
            var monHoc = new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy };
            var task = new StudyTask("T1", DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = monHoc.MaMonHoc,
                MucDoCanhBao = "An toàn",
            };
            monHoc.DanhSachTask.Add(task);
            hocKy.DanhSachMonHoc.Add(monHoc);
            await repo.LuuHocKyAsync(hocKy);

            using (var ctx = factory())
            {
                ctx.TaskNotes.Add(new TaskNote { MaTask = task.MaTask, Content = "note" });
                ctx.TaskReferenceLinks.Add(new TaskReferenceLink { MaTask = task.MaTask, Title = "L", Url = "https://l.com" });
                await ctx.SaveChangesAsync();
            }

            hocKy.DanhSachMonHoc[0].DanhSachTask.Remove(task);
            await repo.LuuHocKyAsync(hocKy);

            using var probe = factory();
            var note = await probe.TaskNotes.FirstOrDefaultAsync(n => n.MaTask == task.MaTask);
            Assert.NotNull(note);
            Assert.True(note!.IsDeleted);
            var link = await probe.TaskReferenceLinks.FirstOrDefaultAsync(l => l.MaTask == task.MaTask);
            Assert.NotNull(link);
            Assert.True(link!.IsDeleted);
        }

        // Epic 1 / M1.3 (D2): regression test for a pre-existing M1.2-era gap surfaced while
        // investigating M1.3 -- confirmed reproducing on unmodified M1.2 code (exact-duplicate
        // TenMonHoc clones, no normalization involved). LuuHocKyAsync's task reconcile used to be
        // scoped per-MonHoc-parent; a task that crossed clone boundaries during
        // LayDanhSachHocKyAsync's merge got cascade-tombstoned under its old parent AND
        // re-Add()-ed under the representative in the same SaveChanges -> EF "already being
        // tracked" exception. See docs/reports/ for the full trace.
        [Fact]
        public async Task HocKyRepository_DuplicateNamedMonHocClones_DistinctTasks_MergeReconcilesWithoutCollision()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;

            var hocKy = new HocKy("HK1", DateTime.Today);
            var monA = new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy };
            var taskA = new StudyTask("TA", DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = monA.MaMonHoc,
                MucDoCanhBao = "An toàn",
            };
            monA.DanhSachTask.Add(taskA);

            var monB = new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy };
            var taskB = new StudyTask("TB", DateTime.Today.AddDays(4), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = monB.MaMonHoc,
                MucDoCanhBao = "An toàn",
            };
            monB.DanhSachTask.Add(taskB);

            hocKy.DanhSachMonHoc.Add(monA);
            hocKy.DanhSachMonHoc.Add(monB);

            var repo = new SqliteHocKyRepository(factory);
            await repo.LuuHocKyAsync(hocKy);

            var loaded = await repo.LayDanhSachHocKyAsync();

            var ex = await Record.ExceptionAsync(() => repo.LuuHocKyAsync(loaded[0]));
            Assert.Null(ex);

            await AssertClonesMergedWithoutLoss(factory, repo, hocKy.MaHocKy, taskA.MaTask, taskB.MaTask);
        }

        // This is M1.3's discriminating test (per the implementation brief): widening the dedup
        // key from raw TenMonHoc to MonHocIdentity.Normalize merges MORE clones (case/whitespace
        // variants, not just byte-identical ones) and migrates more tasks across MonHoc
        // identities. Must not drop or PK-collide -- see the fix documented alongside
        // HocKyRepository_DuplicateNamedMonHocClones_DistinctTasks_MergeReconcilesWithoutCollision
        // above (same underlying reconcile gap, wider trigger).
        [Fact]
        public async Task HocKyRepository_CaseWhitespaceVariantMonHocClones_DistinctTasks_MergeReconcilesWithoutCollision()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;

            var hocKy = new HocKy("HK1", DateTime.Today);
            var monA = new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy };
            var taskA = new StudyTask("TA", DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = monA.MaMonHoc,
                MucDoCanhBao = "An toàn",
            };
            monA.DanhSachTask.Add(taskA);

            var monB = new MonHoc("toán ", 3) { MaHocKy = hocKy.MaHocKy };
            var taskB = new StudyTask("TB", DateTime.Today.AddDays(4), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = monB.MaMonHoc,
                MucDoCanhBao = "An toàn",
            };
            monB.DanhSachTask.Add(taskB);

            hocKy.DanhSachMonHoc.Add(monA);
            hocKy.DanhSachMonHoc.Add(monB);

            var repo = new SqliteHocKyRepository(factory);
            await repo.LuuHocKyAsync(hocKy);

            var loaded = await repo.LayDanhSachHocKyAsync();
            // Pre-M1.3 (raw TenMonHoc key), "Toán" and "toán " would NOT have merged here --
            // asserting 2 MonHoc at this point would pin the old behavior. M1.3 merges them.
            Assert.Single(loaded[0].DanhSachMonHoc);

            var ex = await Record.ExceptionAsync(() => repo.LuuHocKyAsync(loaded[0]));
            Assert.Null(ex);

            await AssertClonesMergedWithoutLoss(factory, repo, hocKy.MaHocKy, taskA.MaTask, taskB.MaTask);
        }

        private static async Task AssertClonesMergedWithoutLoss(
            Func<AppDbContext> factory, SqliteHocKyRepository repo, Guid maHocKy, Guid maTaskA, Guid maTaskB)
        {
            var reloaded = await repo.LayDanhSachHocKyAsync();
            var hocKy = reloaded.Single(h => h.MaHocKy == maHocKy);
            Assert.Single(hocKy.DanhSachMonHoc); // exactly one subject
            Assert.Equal(2, hocKy.DanhSachMonHoc[0].DanhSachTask.Count); // both tasks present
            Assert.Contains(hocKy.DanhSachMonHoc[0].DanhSachTask, t => t.MaTask == maTaskA);
            Assert.Contains(hocKy.DanhSachMonHoc[0].DanhSachTask, t => t.MaTask == maTaskB);

            using var probe = factory();
            Assert.Equal(1, await probe.MonHocs.CountAsync(m => m.MaHocKy == maHocKy && !m.IsDeleted));
            Assert.Equal(1, await probe.MonHocs.CountAsync(m => m.MaHocKy == maHocKy && m.IsDeleted)); // losing clone tombstoned

            var taskAProbe = await probe.StudyTasks.FirstAsync(t => t.MaTask == maTaskA);
            var taskBProbe = await probe.StudyTasks.FirstAsync(t => t.MaTask == maTaskB);
            Assert.False(taskAProbe.IsDeleted); // no task lost
            Assert.False(taskBProbe.IsDeleted);
        }

        [Fact]
        public async Task HocKyRepository_ResaveWithNoChanges_DoesNotBumpRevOfUnrelatedRows()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            var repo = new SqliteHocKyRepository(factory);

            var hocKy = new HocKy("HK1", DateTime.Today);
            var monHoc = new MonHoc("Toán", 3) { MaHocKy = hocKy.MaHocKy };
            var task = new StudyTask("T1", DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
            {
                MaMonHoc = monHoc.MaMonHoc,
                MucDoCanhBao = "An toàn",
            };
            monHoc.DanhSachTask.Add(task);
            hocKy.DanhSachMonHoc.Add(monHoc);
            await repo.LuuHocKyAsync(hocKy);

            using (var probe1 = factory())
            {
                var t = await probe1.StudyTasks.FirstAsync(x => x.MaTask == task.MaTask);
                Assert.Equal(1, t.Rev);
            }

            // Re-save the exact same graph (no edits) -- e.g. HoanThanhTask completing a sibling task.
            await repo.LuuHocKyAsync(hocKy);

            using var probe2 = factory();
            var reloaded = await probe2.StudyTasks.FirstAsync(x => x.MaTask == task.MaTask);
            Assert.Equal(1, reloaded.Rev); // unchanged row -> no Rev churn
        }

        // M1.1 T-metric: p95 task-save latency, captured before the sync-metadata stamping seam
        // lands and re-measured after (docs/plans/2026-07-03-epic-1-execution-plan.md success metric
        // "p95 task-save ≤ 1.2× baseline"). No hardcoded ms threshold here — cross-machine/CI timing
        // is inherently noisy; the two runs' p95 values are compared and reported in the milestone
        // closing note instead of asserted in-test.
        [Fact]
        public async Task TaskSave_P95Latency_Baseline()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            Guid maMonHoc;
            using (var ctx = TestDb.Create(conn))
            {
                var seeded = await TestDb.SeedTaskAsync(ctx);
                maMonHoc = seeded.MaMonHoc;
            }

            var repo = new SqliteStudyTaskRepository(factory);
            const int iterations = 50;
            var samplesMs = new List<double>(iterations);

            for (int i = 0; i < iterations; i++)
            {
                var task = new StudyTask($"Timing-{i}", DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
                {
                    MaMonHoc = maMonHoc,
                    MucDoCanhBao = "An toàn",
                };
                var sw = Stopwatch.StartNew();
                await repo.AddAsync(task);
                sw.Stop();
                samplesMs.Add(sw.Elapsed.TotalMilliseconds);
            }

            samplesMs.Sort();
            var p95Index = Math.Clamp((int)Math.Ceiling(0.95 * samplesMs.Count) - 1, 0, samplesMs.Count - 1);
            var p95 = samplesMs[p95Index];
            var mean = samplesMs.Average();

            _output.WriteLine($"TaskSave latency over {iterations} AddAsync calls: p95={p95:F3}ms mean={mean:F3}ms");
            Assert.Equal(iterations, samplesMs.Count);
        }

        [Fact]
        public async Task TaskEditorRepository_NoteUpsert_VaLinkCrud()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            Guid maTask;
            using (var ctx = TestDb.Create(conn))
            {
                var seeded = await TestDb.SeedTaskAsync(ctx);
                maTask = seeded.MaTask;
            }

            var repo = new SqliteTaskEditorRepository(factory);

            // Note: insert rồi update qua cùng entry point.
            await repo.UpsertNoteAsync(maTask, "ghi chú 1");
            await repo.UpsertNoteAsync(maTask, "ghi chú 2");
            var bundle = await repo.GetBundleAsync(maTask);
            Assert.NotNull(bundle);
            Assert.Equal("ghi chú 2", bundle!.Note!.Content);

            // Link CRUD.
            var link = new TaskReferenceLink { MaTask = maTask, Title = "Docs", Url = "https://x", SortOrder = 0 };
            await repo.AddLinkAsync(link);
            Assert.Single(await repo.GetLinksAsync(maTask));

            link.Title = "Docs v2";
            await repo.UpdateLinkAsync(link);
            var afterUpdate = await repo.GetLinksAsync(maTask);
            Assert.Equal("Docs v2", afterUpdate[0].Title);

            await repo.DeleteLinkAsync(link.Id);
            Assert.Empty(await repo.GetLinksAsync(maTask));
        }

        [Fact]
        public async Task LuuHocKyAsync_TaskAddedWithoutFkStamp_PersistsUnderNavigationOwner()
        {
            var (conn, factory) = NewDb();
            using var _ = conn;
            var repo = new SqliteHocKyRepository(factory);

            // First save: HocKy + MonHoc exist in DB, so the next save takes the reconcile path.
            var hocKy = new HocKy("HK Reopen", DateTime.Today);
            var monHoc = new MonHoc("MH Reopen", 3) { MaHocKy = hocKy.MaHocKy };
            hocKy.DanhSachMonHoc.Add(monHoc);
            await repo.LuuHocKyAsync(hocKy);

            // A task that enters the graph only via the navigation collection — MaMonHoc left
            // Guid.Empty, exactly what an unstamped call site produces.
            // MucDoCanhBao is NOT NULL in the schema and the 4-arg ctor leaves it null; the VM
            // always stamps it via TinhDiemVaSapXep() before saving. Set it so the ONLY variable
            // this test isolates is the unstamped MaMonHoc.
            var task = new StudyTask("Task khong stamp FK", DateTime.Today.AddDays(3), LoaiCongViec.BaiTapVeNha, 2)
            {
                MucDoCanhBao = "An toàn",
            };
            monHoc.DanhSachTask.Add(task);

            await repo.LuuHocKyAsync(hocKy);

            using var ctx = factory();
            var saved = await ctx.StudyTasks.SingleAsync(t => t.MaTask == task.MaTask);
            Assert.Equal(monHoc.MaMonHoc, saved.MaMonHoc);
        }
    }
}
