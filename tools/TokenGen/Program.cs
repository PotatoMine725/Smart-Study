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
    WpfThemeGenerator.WriteAll(Path.Combine(root.FullName, "SmartStudyPlanner", "Themes"), files);
    foreach (var name in files.Keys) Console.WriteLine($"SmartStudyPlanner/Themes/{name}");
    return 0;
}
catch (FormatException e)
{
    Console.Error.WriteLine($"design-tokens.json: {e.Message}");
    return 1;
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Could not write all theme files: {e.Message} Fix the cause, then run TokenGen again.");
    return 1;
}
