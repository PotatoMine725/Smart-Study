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

        [Fact]
        public void Dashboard_UsesNeutralMeter_ForOverdueTasks()
        {
            string xaml = Read("Views", "DashboardPage.xaml");
            // Mỗi chỗ tô màu theo điểm phải có ngay trigger trung tính cho bài quá hạn.
            string[] byScore = xaml.Split("ctl:ThemeBrush.BackgroundKey\" Value=\"{Binding DiemUuTien, Converter={StaticResource PriorityBrushKey}}\"/>");
            Assert.True(byScore.Length > 1);
            foreach (string rest in byScore[1..])
            {
                string triggers = rest[..rest.IndexOf("</Style.Triggers>", StringComparison.Ordinal)];
                Assert.Contains("Value=\"Quá hạn\"", triggers, StringComparison.Ordinal);
                Assert.Contains("BackgroundKey\" Value=\"SecondaryText\"", triggers, StringComparison.Ordinal);
            }
        }

        [Fact]
        public void TaskPage_TakesNoColourFromTheScore()
            => Assert.DoesNotContain("PriorityBrush", Read("Views", "QuanLyTaskPage.xaml"), StringComparison.Ordinal);

        [Fact]
        public void Dashboard_KpiIsNamedForWhatItCounts()
        {
            string xaml = Read("Views", "DashboardPage.xaml");
            Assert.Contains("AN TOÀN TRONG TOP 5", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("HOÀN THÀNH · TOP 5", xaml, StringComparison.Ordinal);
        }
    }
}
