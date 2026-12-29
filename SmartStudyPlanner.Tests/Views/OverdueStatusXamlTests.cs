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
        [InlineData("QuanLyTaskPage.xaml")]
        [InlineData("DashboardPage.xaml")]
        public void Pages_TakeNoColourFromTheScore(string page)
            => Assert.DoesNotContain("PriorityBrush", Read("Views", page), StringComparison.Ordinal);

        [Fact]
        public void Dashboard_KpiIsNamedForWhatItCounts()
        {
            string xaml = Read("Views", "DashboardPage.xaml");
            Assert.Contains("An toàn trong Top 5", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("Hoàn thành", xaml, StringComparison.Ordinal);
        }
    }
}
