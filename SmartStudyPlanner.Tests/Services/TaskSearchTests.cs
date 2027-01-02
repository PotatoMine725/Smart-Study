using System;
using System.Collections.Generic;
using System.Linq;
using SmartStudyPlanner.Models;
using SmartStudyPlanner.Services;
using Xunit;

namespace SmartStudyPlanner.Tests.Services
{
    public class TaskSearchTests
    {
        private readonly HocKy _semester = new("HK1", new DateTime(2026, 9, 1));
        private readonly Dictionary<Guid, string> _notes = new();

        private StudyTask Add(string subject, string name, double score = 0, bool done = false, string? note = null)
        {
            var s = _semester.DanhSachMonHoc.FirstOrDefault(m => m.TenMonHoc == subject);
            if (s == null) _semester.DanhSachMonHoc.Add(s = new MonHoc(subject, 3));
            var task = new StudyTask(name, new DateTime(2026, 12, 30), LoaiCongViec.BaiTapVeNha, 2) { DiemUuTien = score };
            if (done) task.TrangThai = StudyTaskStatus.HoanThanh;
            s.DanhSachTask.Add(task);
            if (note != null) _notes[task.MaTask] = note;
            return task;
        }

        private string[] Find(string query) => TaskSearch.Find(_semester, _notes, query).Select(r => r.Task.TenTask).ToArray();

        [Theory]
        [InlineData("Đồ án cuối kỳ", "do an cuoi ky")]
        [InlineData("  ĐỒ ÁN ", "do an")]
        [InlineData("Đồ án", "do an")] // decomposed input
        [InlineData("ĐỒNG", "dong")]
        public void Fold_DropsCaseAndVietnameseMarks(string text, string expected) => Assert.Equal(expected, TaskSearch.Fold(text));

        [Theory]
        [InlineData("do an")]
        [InlineData("ĐỒ ÁN")]
        [InlineData("lap trinh")]  // subject name
        [InlineData("github")]     // note
        [InlineData("do lap")]     // words may come from different fields
        public void Find_LooksInNameSubjectAndNote(string query)
        {
            Add("Lập Trình", "Đồ án 1", note: "Nộp qua GitHub");
            Add("Toán", "Bài 1");
            Assert.Equal(new[] { "Đồ án 1" }, Find(query));
        }

        [Fact]
        public void Find_PutsOpenTasksFirst_ThenNameMatches_ThenScore()
        {
            Add("Toán", "Bài toán xong", 0, done: true);
            Add("Toán", "Khác", 90);
            Add("Toán", "Toán nhỏ", 10);
            Add("Toán", "Toán lớn", 50);
            Assert.Equal(new[] { "Toán lớn", "Toán nhỏ", "Khác", "Bài toán xong" }, Find("toan"));
        }

        [Fact]
        public void Find_RanksTheNamePhraseFirst_AlsoWithDoubledSpaces()
        {
            Add("Toán", "Nhỏ mà khó", 90);
            Add("Toán", "Toán nhỏ", 10);
            Assert.Equal("Toán nhỏ", Find("toan  nho")[0]);
        }

        [Fact]
        public void Find_KeepsTasksWithTheSameNameApart()
        {
            var a = Add("Toán", "Bài 1");
            var b = Add("Lý", "Bài 1");
            var found = TaskSearch.Find(_semester, _notes, "bai 1");
            Assert.Equal(new[] { a.MaTask, b.MaTask }.OrderBy(x => x), found.Select(r => r.Task.MaTask).OrderBy(x => x));
            Assert.All(found, r => Assert.Contains(r.Task, r.Subject.DanhSachTask));
        }

        [Fact]
        public void Find_EmptyQueryOrNoMatch_ReturnsNothing()
        {
            Add("Toán", "Bài 1");
            Assert.Empty(Find("   "));
            Assert.Empty(Find("xyz"));
        }
    }
}
