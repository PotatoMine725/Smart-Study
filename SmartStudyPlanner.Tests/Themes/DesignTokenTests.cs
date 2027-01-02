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

            Assert.Equal(new[] { "DarkTheme.xaml", "LightTheme.xaml", "SubjectPalette.xaml" }, generated.Keys.OrderBy(k => k));
            foreach (var (file, content) in generated)
                Assert.True(Normalize(File.ReadAllText(ThemePath(file))) == Normalize(content),
                    $"{file} lệch với design-tokens.json. Chạy: dotnet run --project tools/TokenGen");
        }

        [Fact]
        public void LightAndDark_DefineTheSameKeys()
            => Assert.Equal(
                Brushes(File.ReadAllText(ThemePath("LightTheme.xaml"))).Keys,
                Brushes(File.ReadAllText(ThemePath("DarkTheme.xaml"))).Keys);

        [Fact]
        public void Generate_WritesEachThemesOwnValue_AndFixedColoursOnce()
        {
            var files = WpfThemeGenerator.Generate("""
                { "themed": [ { "group": "Text", "colors": { "Ink": { "light": "#111111", "dark": "#EEEEEE" } } } ],
                  "fixed":  [ { "group": "Status & co", "colors": { "Late": "#80C93757" } } ] }
                """);

            Assert.Equal("#111111", Assert.Single(Brushes(files["LightTheme.xaml"])).Value);
            Assert.Equal("#EEEEEE", Assert.Single(Brushes(files["DarkTheme.xaml"])).Value);
            Assert.Equal("#80C93757", Assert.Single(Brushes(files["SubjectPalette.xaml"])).Value);
        }

        [Theory]
        [InlineData("""{ "themed": [ { "group": "g", "colors": { "A": { "light": "#111111" } } } ], "fixed": [] }""", "A")]
        [InlineData("""{ "themed": [ { "group": "g", "colors": { "A": { "light": "red", "dark": "#111111" } } } ], "fixed": [] }""", "red")]
        [InlineData("""{ "themed": [], "fixed": [ { "group": "g", "colors": { "A": "#12345" } } ] }""", "#12345")]
        [InlineData("""{ "themed": [], "fixed": [ { "group": "g", "colors": { "A": "#111111", "A": "#222222" } } ] }""", "A")]
        [InlineData("""{ "themed": [ { "group": "g", "colors": { "A": { "light": "#111111", "dark": "#111111" } } } ], "fixed": [ { "group": "g", "colors": { "A": "#111111" } } ] }""", "A")]
        [InlineData("""{ "themed": [], "fixed": [ { "group": "g", "colors": { "bad key": "#111111" } } ] }""", "bad key")]
        [InlineData("""{ "themed": [], "fixed": [ { "group": "a -- b", "colors": { "A": "#111111" } } ] }""", "a -- b")]
        [InlineData("""{ "fixed": [] }""", "themed")]
        public void Generate_RejectsBadTokens_NamingTheCulprit(string json, string culprit)
            => Assert.Contains(culprit, Assert.Throws<FormatException>(() => WpfThemeGenerator.Generate(json)).Message);
    }
}
