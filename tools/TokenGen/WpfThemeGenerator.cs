using System;
using System.Collections.Generic;
using System.IO;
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
        private static readonly Regex Number = new(@"\A\d+(\.\d+)?\z");
        private static readonly Regex Numbers = new(@"\A\d+(\.\d+)?((,\d+(\.\d+)?){1}|(,\d+(\.\d+)?){3})?\z");
        private static readonly Regex Key = new(@"\A[A-Za-z_][A-Za-z0-9_]*\z");

        /// <summary>File name under SmartStudyPlanner/Themes → generated content, with LF line endings.</summary>
        /// <exception cref="FormatException">The tokens are incomplete or invalid; the message names the entry.</exception>
        public static IReadOnlyDictionary<string, string> Generate(string json)
        {
            try
            {
                return GenerateFiles(json);
            }
            catch (JsonException e)
            {
                throw new FormatException($"Invalid JSON: {e.Message}", e);
            }
            catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException)
            {
                throw new FormatException($"Unexpected structure: {e.Message}", e);
            }
        }

        private static Dictionary<string, string> GenerateFiles(string json)
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var seen = new HashSet<string>();
            var themed = ReadGroups(document.RootElement, "themed", "colors", seen);
            var fixedColors = ReadGroups(document.RootElement, "fixed", "colors", seen);
            var metrics = ReadGroups(document.RootElement, "metrics", "values", seen);

            return new Dictionary<string, string>
            {
                ["LightTheme.xaml"] = Write(themed, (_, key, value) => Brush(key, ThemeValue(key, value, "light"))),
                ["DarkTheme.xaml"] = Write(themed, (_, key, value) => Brush(key, ThemeValue(key, value, "dark"))),
                ["SubjectPalette.xaml"] = Write(fixedColors, (_, key, value) => Brush(key, Color(key, value))),
                ["Metrics.xaml"] = Write(metrics, Metric),
            };
        }

        /// <summary>Writes every file next to its target first, so a failed write leaves the old set as it was.</summary>
        public static void WriteAll(string folder, IReadOnlyDictionary<string, string> files)
        {
            foreach (var (name, content) in files) File.WriteAllText(Path.Combine(folder, name) + ".tmp", content);
            foreach (var name in files.Keys) File.Move(Path.Combine(folder, name) + ".tmp", Path.Combine(folder, name), overwrite: true);
        }

        private static List<(JsonElement Group, List<JsonProperty> Entries)> ReadGroups(
            JsonElement root, string section, string entriesName, HashSet<string> seen)
        {
            if (!root.TryGetProperty(section, out var groups))
                throw new FormatException($"Missing section \"{section}\".");
            if (groups.ValueKind != JsonValueKind.Array)
                throw new FormatException($"Section \"{section}\" must be a list of groups.");

            var result = new List<(JsonElement, List<JsonProperty>)>();
            foreach (var group in groups.EnumerateArray())
            {
                string name = group.GetProperty("group").GetString() ?? string.Empty;
                if (name.Contains("--")) // not allowed inside an XML comment
                    throw new FormatException($"Group name \"{name}\" must not contain \"--\".");
                if (name.Any(c => char.IsControl(c) || c is '\uFFFE' or '\uFFFF')) // not valid in XML
                    throw new FormatException($"Group name \"{name}\" must not contain characters that XML forbids.");

                var entries = group.GetProperty(entriesName).EnumerateObject().ToList();
                foreach (var entry in entries)
                {
                    if (!Key.IsMatch(entry.Name)) throw new FormatException($"Invalid key \"{entry.Name}\".");
                    if (!seen.Add(entry.Name)) throw new FormatException($"Duplicate key \"{entry.Name}\".");
                }
                result.Add((group, entries));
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

        private static string Brush(string key, string color) => $"<SolidColorBrush x:Key=\"{key}\" Color=\"{color}\"/>";

        private static string Metric(JsonElement group, string key, JsonElement value)
        {
            string type = group.GetProperty("type").GetString() ?? string.Empty;
            string text = value.ToString();
            string element = type switch
            {
                "Double" => "sys:Double",
                "CornerRadius" or "Thickness" => type,
                _ => throw new FormatException($"\"{key}\" has unknown type \"{type}\"."),
            };
            if (!(type == "Double" ? Number : Numbers).IsMatch(text) || (type == "CornerRadius" && text.Count(c => c == ',') == 1))
                throw new FormatException($"\"{key}\" is \"{text}\", which is not a {type}.");
            return $"<{element} x:Key=\"{key}\">{text}</{element}>";
        }

        private static string Write(
            List<(JsonElement Group, List<JsonProperty> Entries)> groups, Func<JsonElement, string, JsonElement, string> element)
        {
            var xaml = new StringBuilder();
            xaml.Append("<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"\n");
            xaml.Append("                    xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\n");
            xaml.Append("                    xmlns:sys=\"clr-namespace:System;assembly=System.Runtime\">\n");
            xaml.Append("    <!-- GENERATED from design-tokens.json. Edit that file, then run: dotnet run (project tools/TokenGen) -->\n");
            foreach (var (group, entries) in groups)
            {
                xaml.Append($"\n    <!-- {group.GetProperty("group").GetString()} -->\n");
                foreach (var entry in entries)
                    xaml.Append($"    {element(group, entry.Name, entry.Value)}\n");
            }
            return xaml.Append("</ResourceDictionary>\n").ToString();
        }
    }
}
