using System.Collections.Generic;
using SmartStudyPlanner.Models;

namespace SmartStudyPlanner.Services
{
    /// <summary>Tên tiếng Việt của <see cref="LoaiCongViec"/>, theo đúng thứ tự của enum.</summary>
    public static class TaskKindLabels
    {
        public static IReadOnlyList<string> All { get; } = new[]
        {
            "Bài tập về nhà", "Kiểm tra thường xuyên", "Thi giữa kỳ", "Đồ án cuối kỳ", "Thi cuối kỳ"
        };

        public static string Of(LoaiCongViec kind) => All[(int)kind];
    }
}
