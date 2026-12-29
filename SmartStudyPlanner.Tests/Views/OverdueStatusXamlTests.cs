using System;
using System.IO;
using SmartStudyPlanner.Tests.Services.Soe;
using Xunit;

namespace SmartStudyPlanner.Tests.Views
{
    /// <summary>Trigger và key màu nằm trong XAML nên test ViewModel không bắt được khi thiếu.</summary>
    public class OverdueStatusXamlTests
    {
        private static string Read(params string[] parts)
            => File.ReadAllText(Path.Combine(RepoLocator.FindRepoRoot(), "SmartStudyPlanner", Path.Combine(parts)));

        [Fact]
        public void Palette_DefinesOverdueBrush()
            => Assert.Contains("x:Key=\"SeverityOverdue\"", Read("Themes", "SubjectPalette.xaml"), StringComparison.Ordinal);

        [Theory]
        [InlineData("DashboardPage.xaml")]
        [InlineData("QuanLyTaskPage.xaml")]
        public void Page_StylesOverduePill_AndNeutralMeter(string page)
        {
            string xaml = Read("Views", page);
            // nền pill và thanh điểm, mỗi thứ một trigger riêng
            Assert.True(xaml.Split("Value=\"Quá hạn\"").Length - 1 >= 2, "thiếu trigger Quá hạn");
            Assert.Contains("{StaticResource SeverityOverdue}", xaml, StringComparison.Ordinal);
        }

        [Fact]
        public void TaskPage_PillColour_DoesNotComeFromScore()
        {
            string xaml = Read("Views", "QuanLyTaskPage.xaml");
            string pill = xaml[xaml.IndexOf("Header=\"Mức độ\"", StringComparison.Ordinal)..xaml.IndexOf("Header=\"Thao tác\"", StringComparison.Ordinal)];
            Assert.DoesNotContain("PriorityBrush", pill, StringComparison.Ordinal);
        }

        [Fact]
        public void Dashboard_KpiIsNamedForWhatItCounts()
        {
            string xaml = Read("Views", "DashboardPage.xaml");
            Assert.Contains("AN TOÀN TRONG TOP 5", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("HOÀN THÀNH · TOP 5", xaml, StringComparison.Ordinal);
        }
    }
}
