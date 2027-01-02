using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using SmartStudyPlanner.Tests.Services.Soe;
using TokenGen;
using Xunit;

namespace SmartStudyPlanner.Tests.Themes
{
    /// <summary>design-tokens.json is the source of the theme files; these tests keep the two in step.</summary>
    public class DesignTokenTests
    {
        private static readonly string Root = RepoLocator.FindRepoRoot();
        private static string ThemePath(string file) => Path.Combine(Root, "SmartStudyPlanner", "Themes", file);
        private static string Normalize(string s) => s.TrimStart('\uFEFF').Replace("\r\n", "\n");

        private static Dictionary<string, string> Brushes(string xaml)
        {
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            return XDocument.Parse(xaml).Root!.Elements()
                .ToDictionary(e => e.Attribute(x + "Key")!.Value, e => e.Attribute("Color")!.Value);
        }

        [Fact]
        public void ThemeFiles_MatchTheTokens()
        {
            var generated = WpfThemeGenerator.Generate(File.ReadAllText(Path.Combine(Root, "design-tokens.json")));

            Assert.Equal(new[] { "DarkTheme.xaml", "LightTheme.xaml", "Metrics.xaml", "SubjectPalette.xaml" }, generated.Keys.OrderBy(k => k));
            foreach (var (file, content) in generated)
                Assert.True(Normalize(File.ReadAllText(ThemePath(file))) == Normalize(content),
                    $"{file} lệch với design-tokens.json. Chạy: dotnet run --project tools/TokenGen");
        }

        [Fact]
        public void LightAndDark_DefineTheSameKeys()
            => Assert.Equal(
                Brushes(File.ReadAllText(ThemePath("LightTheme.xaml"))).Keys,
                Brushes(File.ReadAllText(ThemePath("DarkTheme.xaml"))).Keys);

        /// <summary>U-5: normal text needs 4.5:1 in both themes.</summary>
        [Theory]
        [InlineData("PrimaryText", "AppBackground", "CardBackground", "ChartBackground", "SurfaceHover")]
        [InlineData("SecondaryText", "AppBackground", "CardBackground", "ChartBackground", "SurfaceHover")]
        [InlineData("AccentText", "AppBackground", "CardBackground", "SidebarActiveBackground")]
        [InlineData("OnAccentText", "AccentColor", "AccentHover", "SuccessColor")]
        [InlineData("OnDangerText", "DangerColor")]
        [InlineData("DangerColor", "CardBackground", "DangerBackground")]
        [InlineData("WarningColor", "CardBackground", "WarningBackground")]
        [InlineData("SuccessColor", "CardBackground", "SuccessBackground")]
        [InlineData("StatusOverdueText", "StatusOverdueBackground", "CardBackground")]
        [InlineData("StatusUrgentText", "StatusUrgentBackground", "CardBackground")]
        [InlineData("StatusWarnText", "StatusWarnBackground", "CardBackground")]
        [InlineData("StatusSafeText", "StatusSafeBackground", "CardBackground")]
        [InlineData("StatusDoneText", "StatusDoneBackground", "CardBackground")]
        [InlineData("SidebarText", "SidebarBackground")]
        [InlineData("SidebarIconColor", "SidebarBackground")]
        [InlineData("SidebarActiveText", "SidebarActiveBackground", "SidebarBackground")]
        [InlineData("SidebarHoverText", "SidebarHoverBackground")]
        public void Text_IsReadable_InBothThemes(string text, params string[] backgrounds)
        {
            foreach (string theme in new[] { "LightTheme.xaml", "DarkTheme.xaml" })
            {
                var brushes = Brushes(File.ReadAllText(ThemePath(theme)));
                foreach (string background in backgrounds)
                {
                    double ratio = Contrast(brushes[text], brushes[background]);
                    Assert.True(ratio >= 4.5, $"{theme}: {text} trên {background} = {ratio:0.00}:1");
                }
            }
        }

        private static double Contrast(string a, string b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        private static double Luminance(string hex)
        {
            double Channel(int i)
            {
                double v = Convert.ToInt32(hex.Substring(hex.Length - 6 + i, 2), 16) / 255.0;
                return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Channel(0) + 0.7152 * Channel(2) + 0.0722 * Channel(4);
        }

        [Fact]
        public void Generate_WritesEachThemesOwnValue_AndFixedColoursOnce()
        {
            var files = WpfThemeGenerator.Generate("""
                { "themed": [ { "group": "Text", "colors": { "Ink": { "light": "#111111", "dark": "#EEEEEE" } } } ],
                  "fixed":  [ { "group": "Status & co", "colors": { "Late": "#80C93757" } } ],
                  "metrics": [ { "group": "Radius", "type": "CornerRadius", "values": { "R": "7" } },
                               { "group": "Font", "type": "Double", "values": { "F": "12.5" } },
                               { "group": "Space", "type": "Thickness", "values": { "S": "8,2" } } ] }
                """);

            Assert.Equal("#111111", Assert.Single(Brushes(files["LightTheme.xaml"])).Value);
            Assert.Equal("#EEEEEE", Assert.Single(Brushes(files["DarkTheme.xaml"])).Value);
            Assert.Equal("#80C93757", Assert.Single(Brushes(files["SubjectPalette.xaml"])).Value);

            var metrics = XDocument.Parse(files["Metrics.xaml"]).Root!.Elements().ToList();
            Assert.Equal(new[] { "CornerRadius=7", "Double=12.5", "Thickness=8,2" }, metrics.Select(e => $"{e.Name.LocalName}={e.Value}"));
        }

        [Theory]
        [InlineData("""{ "themed": [ { "group": "g", "colors": { "A": { "light": "#111111" } } } ], "fixed": [], "metrics": [] }""", "A")]
        [InlineData("""{ "themed": [ { "group": "g", "colors": { "A": { "light": "red", "dark": "#111111" } } } ], "fixed": [], "metrics": [] }""", "red")]
        [InlineData("""{ "themed": [], "fixed": [ { "group": "g", "colors": { "A": "#12345" } } ], "metrics": [] }""", "#12345")]
        [InlineData("""{ "themed": [], "fixed": [ { "group": "g", "colors": { "A": "#111111", "A": "#222222" } } ], "metrics": [] }""", "A")]
        [InlineData("""{ "themed": [ { "group": "g", "colors": { "A": { "light": "#111111", "dark": "#111111" } } } ], "fixed": [ { "group": "g", "colors": { "A": "#111111" } } ], "metrics": [] }""", "A")]
        [InlineData("""{ "themed": [], "fixed": [ { "group": "g", "colors": { "bad key": "#111111" } } ], "metrics": [] }""", "bad key")]
        [InlineData("""{ "themed": [], "fixed": [ { "group": "a -- b", "colors": { "A": "#111111" } } ], "metrics": [] }""", "a -- b")]
        [InlineData("""{ "fixed": [] }""", "themed")]
        [InlineData("""{ "themed": [], "fixed": [], "metrics": [ { "group": "g", "type": "Brush", "values": { "A": "1" } } ] }""", "Brush")]
        [InlineData("""{ "themed": [], "fixed": [], "metrics": [ { "group": "g", "type": "Double", "values": { "A": "8,2" } } ] }""", "8,2")]
        [InlineData("""{ "themed": [], "fixed": [], "metrics": [ { "group": "g", "type": "Thickness", "values": { "A": "wide" } } ] }""", "wide")]
        [InlineData("""{ "themed": [""", "JSON")]
        [InlineData("""[]""", "structure")]
        [InlineData("""{ "themed": {}, "fixed": [], "metrics": [] }""", "themed")]
        [InlineData("""{ "themed": [ { "colors": {} } ], "fixed": [], "metrics": [] }""", "structure")]
        [InlineData("""{ "themed": [ { "group": "g", "colors": [] } ], "fixed": [], "metrics": [] }""", "structure")]
        [InlineData("""{ "themed": [], "fixed": [], "metrics": [ { "group": "g", "values": { "A": "1" } } ] }""", "structure")]
        [InlineData("""{ "themed": [], "fixed": [ { "group": "a\u0001b", "colors": { "A": "#111111" } } ], "metrics": [] }""", "Group name")]
        [InlineData("""{ "themed": [], "fixed": [ { "group": "a\uFFFEb", "colors": { "A": "#111111" } } ], "metrics": [] }""", "Group name")]
        [InlineData("""{ "themed": [], "themed": [], "fixed": [], "metrics": [] }""", "themed")]
        [InlineData("""{ "themed": [ { "group": "g", "colors": { "A": { "light": "#111111", "light": "#222222", "dark": "#111111" } } } ], "fixed": [], "metrics": [] }""", "light")]
        [InlineData("""{ "themed": [], "fixed": [], "metrics": [ { "group": "g", "type": "CornerRadius", "values": { "A": "8,2" } } ] }""", "8,2")]
        public void Generate_RejectsBadTokens_NamingTheCulprit(string json, string culprit)
            => Assert.Contains(culprit, Assert.Throws<FormatException>(() => WpfThemeGenerator.Generate(json)).Message);

        [Fact]
        public void WriteAll_WhenOneFileCannotBeWritten_ChangesNone()
        {
            var folder = Directory.CreateTempSubdirectory("tokengen_").FullName;
            try
            {
                string a = Path.Combine(folder, "A.xaml"), b = Path.Combine(folder, "B.xaml");
                File.WriteAllText(a, "old");
                File.WriteAllText(b, "old");
                var files = new Dictionary<string, string> { ["A.xaml"] = "new", ["B.xaml"] = "new" };
                Directory.CreateDirectory(b + ".tmp"); // writing the new B fails

                Assert.ThrowsAny<Exception>(() => WpfThemeGenerator.WriteAll(folder, files));
                Assert.Equal(("old", "old"), (File.ReadAllText(a), File.ReadAllText(b)));

                Directory.Delete(b + ".tmp");
                WpfThemeGenerator.WriteAll(folder, files);
                Assert.Equal(("new", "new"), (File.ReadAllText(a), File.ReadAllText(b)));
                Assert.Equal(2, Directory.GetFiles(folder).Length);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
