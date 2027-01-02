using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.Services
{
    public sealed record TaskSearchResult(MonHoc Subject, StudyTask Task);

    /// <summary>Finds tasks of one semester by task name, subject name or note, ignoring case and Vietnamese marks.</summary>
    public static class TaskSearch
    {
        public const int MaxResults = 50;

        public static string Fold(string? text)
        {
            var folded = new StringBuilder();
            foreach (char c in (text ?? string.Empty).ToLowerInvariant().Normalize(NormalizationForm.FormD))
            {
                if (c == 'đ') folded.Append('d'); // đ has no decomposed form
                else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) folded.Append(c);
            }
            return folded.ToString().Trim();
        }

        /// <summary>Every word of the query must appear somewhere in the task. Unfinished tasks come first,
        /// then name matches, then the higher priority score.</summary>
        public static IReadOnlyList<TaskSearchResult> Find(HocKy semester, IReadOnlyDictionary<Guid, string> notes, string query)
        {
            string[] words = Fold(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            string phrase = string.Join(' ', words);
            if (words.Length == 0) return Array.Empty<TaskSearchResult>();

            return (from subject in semester.DanhSachMonHoc
                    where !subject.IsDeleted
                    from task in subject.DanhSachTask
                    where !task.IsDeleted
                    let name = Fold(task.TenTask)
                    let text = $"{name}\n{Fold(subject.TenMonHoc)}\n{Fold(notes.GetValueOrDefault(task.MaTask))}"
                    where words.All(w => text.Contains(w, StringComparison.Ordinal))
                    orderby task.TrangThai == StudyTaskStatus.HoanThanh, !name.Contains(phrase, StringComparison.Ordinal), task.DiemUuTien descending
                    select new TaskSearchResult(subject, task)).Take(MaxResults).ToList();
        }
    }
}
