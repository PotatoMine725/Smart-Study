using System;
using System.IO;
using TokenGen;

// Writes the WPF theme files from design-tokens.json: dotnet run --project tools/TokenGen
var root = new DirectoryInfo(Directory.GetCurrentDirectory());
while (root != null && !File.Exists(Path.Combine(root.FullName, "design-tokens.json"))) root = root.Parent;
if (root == null)
{
    Console.Error.WriteLine("design-tokens.json not found in this folder or any parent.");
    return 1;
}

try
{
    var files = WpfThemeGenerator.Generate(File.ReadAllText(Path.Combine(root.FullName, "design-tokens.json")));
    foreach (var (name, content) in files)
    {
        File.WriteAllText(Path.Combine(root.FullName, "SmartStudyPlanner", "Themes", name), content);
        Console.WriteLine($"SmartStudyPlanner/Themes/{name}");
    }
    return 0;
}
catch (FormatException e)
{
    Console.Error.WriteLine($"design-tokens.json: {e.Message}");
    return 1;
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException)
{
    // Every file is generated before the first write, so a second run repairs a half-written set.
    Console.Error.WriteLine($"Could not write all theme files: {e.Message} Fix the cause, then run TokenGen again.");
    return 1;
}
