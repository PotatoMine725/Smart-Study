using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TokenGen
{
    /// <summary>
    /// Turns design-tokens.json into the WPF colour dictionaries. "themed" colours have one value per theme;
    /// "fixed" colours are the same in both and go to SubjectPalette.xaml.
    /// </summary>
    public static class WpfThemeGenerator
    {
        private static readonly Regex Hex = new(@"\A#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})\z");
        private static readonly Regex Key = new(@"\A[A-Za-z_][A-Za-z0-9_]*\z");

        /// <summary>File name under SmartStudyPlanner/Themes → generated content, with LF line endings.</summary>
        /// <exception cref="FormatException">The tokens are incomplete or invalid; the message names the entry.</exception>
        public static IReadOnlyDictionary<string, string> Generate(string json)
        {
            using var document = JsonDocument.Parse(json);
            var seen = new HashSet<string>();
            var themed = ReadGroups(document.RootElement, "themed", seen);
            var fixedColors = ReadGroups(document.RootElement, "fixed", seen);

            return new Dictionary<string, string>
            {
                ["LightTheme.xaml"] = Write(themed, (key, value) => ThemeValue(key, value, "light")),
                ["DarkTheme.xaml"] = Write(themed, (key, value) => ThemeValue(key, value, "dark")),
                ["SubjectPalette.xaml"] = Write(fixedColors, Color),
            };
        }

        private static List<(string Name, List<JsonProperty> Colors)> ReadGroups(
            JsonElement root, string section, HashSet<string> seen)
        {
            if (!root.TryGetProperty(section, out var groups))
                throw new FormatException($"Missing section \"{section}\".");

            var result = new List<(string, List<JsonProperty>)>();
            foreach (var group in groups.EnumerateArray())
            {
                string name = group.GetProperty("group").GetString() ?? string.Empty;
                if (name.Contains("--")) // not allowed inside an XML comment
                    throw new FormatException($"Group name \"{name}\" must not contain \"--\".");

                var colors = group.GetProperty("colors").EnumerateObject().ToList();
                foreach (var color in colors)
                {
                    if (!Key.IsMatch(color.Name)) throw new FormatException($"Invalid key \"{color.Name}\".");
                    if (!seen.Add(color.Name)) throw new FormatException($"Duplicate key \"{color.Name}\".");
                }
                result.Add((name, colors));
            }
            return result;
        }

        private static string ThemeValue(string key, JsonElement value, string theme)
            => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(theme, out var color)
                ? Color(key, color)
                : throw new FormatException($"\"{key}\" has no \"{theme}\" value.");

        private static string Color(string key, JsonElement value)
        {
            string text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
            return Hex.IsMatch(text)
                ? text
                : throw new FormatException($"\"{key}\" is \"{text}\"; expected #RRGGBB or #AARRGGBB.");
        }

        private static string Write(
            List<(string Name, List<JsonProperty> Colors)> groups, Func<string, JsonElement, string> color)
        {
            var xaml = new StringBuilder();
            xaml.Append("<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\n");
            xaml.Append("                    xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">\n");
            xaml.Append("    <!-- GENERATED from design-tokens.json. Edit that file, then run: dotnet run (project tools/TokenGen) -->\n");
            foreach (var (name, colors) in groups)
            {
                xaml.Append($"\n    <!-- {name} -->\n");
                foreach (var entry in colors)
                    xaml.Append($"    <SolidColorBrush x:Key=\"{entry.Name}\" Color=\"{color(entry.Name, entry.Value)}\"/>\n");
            }
            return xaml.Append("</ResourceDictionary>\n").ToString();
        }
    }
}
