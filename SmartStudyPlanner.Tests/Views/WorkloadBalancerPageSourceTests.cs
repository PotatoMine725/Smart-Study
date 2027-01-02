using System;
using System.IO;
using System.Text.RegularExpressions;
using SmartStudyPlanner.Tests.Services.Soe;   // RepoLocator (internal, cùng assembly)
using Xunit;

namespace SmartStudyPlanner.Tests.Views
{
    /// <summary>
    /// Lỗi gốc nằm trong BINDING và trong CHUỖI hiển thị — không unit test ViewModel nào chứng
    /// minh được XAML trỏ đúng property hay bản copy mô tả đúng thuật toán. Dùng lại tiền lệ
    /// source-assertion có sẵn trong repo: ObjectiveEvaluatorTests
    /// .SourceFiles_ContainNoHanChotOrDeadlineToken.
    /// </summary>
    public sealed class WorkloadBalancerPageSourceTests
    {
        private static string ReadRepoFile(params string[] parts)
        {
            string path = Path.Combine(RepoLocator.FindRepoRoot(), Path.Combine(parts));
            Assert.True(File.Exists(path), $"Không tìm thấy file: {path}");
            return File.ReadAllText(path);
        }

        private static string Xaml() =>
            ReadRepoFile("SmartStudyPlanner", "Views", "WorkloadBalancerPage.xaml");

        [Fact]
        public void Xaml_ChiSliderVaSoDangChon_DungMucChuaApDung()
        {
            // Biểu đồ và lịch lấy số đã tính sẵn theo RenderedCapacityHours (WorkloadDay). Mức đang trỏ
            // tới chỉ được xuất hiện ở số lớn và ở slider.
            Assert.Equal(2, Regex.Matches(Xaml(), @"\bCapacityHours\b").Count);
        }

        [Fact]
        public void Xaml_KhongConMoTaLuatXepLichCu()
        {
            string xaml = Xaml();

            foreach (var token in new[] { "đều khắp", "ít tải nhất" })
            {
                Assert.False(
                    xaml.Contains(token, StringComparison.Ordinal),
                    $"WorkloadBalancerPage.xaml còn chuỗi '{token}' — mô tả luật least-load mà T3.3 đã thay bằng ngày-sớm-nhất-còn-chỗ.");
            }
        }

        [Fact]
        public void IWorkloadService_DocComment_KhongConNoiLeastLoadHayChanHorizon7Ngay()
        {
            string src = ReadRepoFile("SmartStudyPlanner.Core", "Services", "IWorkloadService.cs");

            foreach (var token in new[] { "Least-Load", "7 ngày" })
            {
                Assert.False(
                    src.Contains(token, StringComparison.Ordinal),
                    $"IWorkloadService.cs còn chuỗi '{token}' — hợp đồng scheduling mô tả sai sau T3.3 (không còn least-load, cũng không chốt 7 ngày).");
            }
        }
    }
}
