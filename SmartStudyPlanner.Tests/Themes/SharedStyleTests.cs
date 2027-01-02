using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media;
using SmartStudyPlanner.Controls;
using SmartStudyPlanner.Converters;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Tests.Services.Soe;
using Xunit;

namespace SmartStudyPlanner.Tests.Themes
{
    /// <summary>Colours come from tokens, and a colour picked by a converter follows a live theme switch.</summary>
    public class SharedStyleTests
    {
        private static readonly string App = Path.Combine(RepoLocator.FindRepoRoot(), "SmartStudyPlanner");

        private static IEnumerable<string> Files(string folder, string pattern)
            => Directory.EnumerateFiles(Path.Combine(App, folder), pattern);

        private static IEnumerable<string> SharedXaml()
            => Files("Themes", "*Styles.xaml").Append(Path.Combine(App, "App.xaml"));

        private static HashSet<string> Keys(IEnumerable<string> files)
            => files.SelectMany(f => Regex.Matches(File.ReadAllText(f), "x:Key=\"([^\"{]+)\"").Select(m => m.Groups[1].Value)).ToHashSet();

        private static HashSet<string> TokenKeys()
            => Keys(new[] { "LightTheme.xaml", "SubjectPalette.xaml" }.Select(f => Path.Combine(App, "Themes", f)));

        [Fact]
        public void ConvertersAndSharedStyles_HaveNoHardCodedColour()
        {
            foreach (string file in SharedXaml().Concat(Files("Converters", "*.cs")).Concat(Files("Controls", "*.*")))
            {
                string text = File.ReadAllText(file);
                Assert.False(Regex.IsMatch(text, "\"#[0-9A-Fa-f]{3,8}\""), $"{Path.GetFileName(file)} còn mã màu viết cứng");
                Assert.False(Regex.IsMatch(text, "(Foreground\"\\s+Value|Foreground)=\"White\""), $"{Path.GetFileName(file)} còn chữ trắng cố định");
            }
        }

        /// <summary>A missing StaticResource key crashes the page when it opens, and the build does not notice.</summary>
        [Fact]
        public void EveryStaticResource_IsDefined()
        {
            var xaml = Files("Themes", "*.xaml").Concat(Files("Views", "*.xaml")).Concat(Files("Controls", "*.xaml")).Append(Path.Combine(App, "App.xaml")).ToList();
            var shared = Keys(Files("Themes", "*.xaml").Append(Path.Combine(App, "App.xaml")));
            foreach (string file in xaml)
            {
                var known = Keys(new[] { file });
                Assert.All(Regex.Matches(File.ReadAllText(file), @"\{StaticResource (\w+)\}").Select(m => m.Groups[1].Value).Distinct(),
                    key => Assert.True(shared.Contains(key) || known.Contains(key), $"{Path.GetFileName(file)}: {key}"));
            }
        }

        /// <summary>A missing DynamicResource key is silent at run time.</summary>
        [Fact]
        public void EveryDynamicResource_IsDefined()
        {
            var xaml = Files("Themes", "*.xaml").Concat(Files("Views", "*.xaml")).Concat(Files("Controls", "*.xaml"))
                .Append(Path.Combine(App, "App.xaml")).ToList();
            var defined = Keys(xaml);
            var missing = xaml.SelectMany(f => Regex.Matches(File.ReadAllText(f), @"\{DynamicResource (\w+)\}")
                    .Select(m => m.Groups[1].Value).Where(k => !defined.Contains(k)).Select(k => $"{Path.GetFileName(f)}: {k}"))
                .Distinct();
            Assert.Empty(missing);
        }

        [Theory]
        [InlineData(0.75, "StatusOverdueText")]
        [InlineData(0.55, "StatusUrgentText")]
        [InlineData(0.35, "StatusWarnText")]
        [InlineData(0.34, "StatusSafeText")]
        public void RiskKey(object? score, string key) => AssertKey(key, new RiskScoreToBrushKeyConverter(), score);

        [Theory]
        [InlineData(-1, "Heat0")]
        [InlineData(2, "Heat2")]
        [InlineData(9, "Heat4")]
        public void HeatKey(object? level, string key) => AssertKey(key, new HeatLevelToBrushKeyConverter(), level);

        [Fact]
        public void StatusKeys_AreAllTokens()
        {
            foreach (string status in Enum.GetNames<TaskDisplayStatus>())
                AssertKey(TaskStatusPresentation.BrushKey(status), new StatusToBrushKeyConverter(), status);
        }

        private static void AssertKey(string expected, System.Windows.Data.IValueConverter converter, object? value)
        {
            Assert.Equal(expected, converter.Convert(value!, typeof(string), null!, CultureInfo.InvariantCulture));
            Assert.Contains(expected, TokenKeys());
        }

        [Fact]
        public void ThemeBrush_FollowsTheResource_WhenTheThemeIsSwapped()
            => OnSta(() =>
            {
                var root = new StackPanel();
                var border = new Border();
                var text = new TextBlock();
                root.Children.Add(border);
                root.Children.Add(text);
                root.Resources["A"] = Brushes.Red;
                root.Resources["B"] = Brushes.Lime;

                ThemeBrush.SetBackgroundKey(border, "A");
                ThemeBrush.SetForegroundKey(text, "A");
                Assert.Same(Brushes.Red, border.Background);
                Assert.Same(Brushes.Red, text.Foreground);

                root.Resources["A"] = Brushes.Blue;
                Assert.Same(Brushes.Blue, border.Background);
                Assert.Same(Brushes.Blue, text.Foreground);

                ThemeBrush.SetBackgroundKey(border, "B");
                Assert.Same(Brushes.Lime, border.Background);

                ThemeBrush.SetBackgroundKey(border, null);
                Assert.Null(border.Background);
            });

        [Fact]
        public void StatusBadge_StylesEveryStatusLabel()
        {
            string xaml = File.ReadAllText(Path.Combine(App, "Themes", "ComponentStyles.xaml"));
            foreach (TaskDisplayStatus status in Enum.GetValues<TaskDisplayStatus>())
            {
                Assert.Contains($"<Trigger Property=\"Content\" Value=\"{TaskStatusPresentation.Label(status)}\">", xaml, StringComparison.Ordinal);
                Assert.Contains($"{{DynamicResource Status{status}Text}}", xaml, StringComparison.Ordinal);
                Assert.Contains($"{{DynamicResource Status{status}Background}}", xaml, StringComparison.Ordinal);
            }
        }

        [Theory]
        [InlineData("DashboardPage.xaml", "MucDoCanhBao")]
        [InlineData("QuanLyTaskPage.xaml", "Status")]
        public void Pages_ShowStatusWithTheSharedBadge(string page, string property)
            => Assert.Contains($"Style=\"{{StaticResource StatusBadge}}\" Content=\"{{Binding {property}}}\"",
                File.ReadAllText(Path.Combine(App, "Views", page)), StringComparison.Ordinal);

        private static void OnSta(Action action)
        {
            Exception? error = null;
            var thread = new Thread(() => { try { action(); } catch (Exception e) { error = e; } });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw new Xunit.Sdk.XunitException(error.ToString());
        }
    }
}
