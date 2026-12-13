using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using SmartStudyPlanner.Sync.Merge;
using Xunit;

namespace SmartStudyPlanner.Tests.Core
{
    /// <summary>
    /// Mobile spec INV-1 / INV-2: <c>SmartStudyPlanner.Core</c> references no WPF/WinForms/XAML assembly and no ML.NET.
    /// Asserted on the compiled metadata, so a stray <c>using</c> in a moved file cannot slip past a grep.
    /// <para>
    /// The check is an allowlist: every assembly Core references must either ship in the base
    /// <c>Microsoft.NETCore.App</c> shared framework (desktop-only assemblies such as <c>System.Xaml</c> or
    /// <c>PresentationCore</c> live in <c>Microsoft.WindowsDesktop.App</c> instead) or be one of the named
    /// EF Core / SQLite package assemblies in <see cref="AllowedPackageAssemblies"/>. A new package reference in
    /// Core therefore fails here until it is added to that list on purpose. On top of the allowlist, a blocklist
    /// rejects desktop or Windows-only names that the base framework still ships as compatibility facades
    /// (for example <c>WindowsBase</c> and <c>Microsoft.Win32.Registry</c>).
    /// </para>
    /// </summary>
    public class CoreAssemblyPurityTests
    {
        /// <summary>Package assemblies Core may reference: EF Core Sqlite 10.0.5 and its own EF Core dependencies.</summary>
        private static readonly HashSet<string> AllowedPackageAssemblies = new(StringComparer.Ordinal)
        {
            "Microsoft.Data.Sqlite",
            "Microsoft.EntityFrameworkCore",
            "Microsoft.EntityFrameworkCore.Abstractions",
            "Microsoft.EntityFrameworkCore.Relational",
            "Microsoft.EntityFrameworkCore.Sqlite",
        };

        /// <summary>Always rejected, even where the base framework ships a facade with the same name.</summary>
        private static readonly HashSet<string> ForbiddenExact = new(StringComparer.Ordinal)
        {
            "PresentationFramework", "PresentationCore", "WindowsBase", "System.Xaml",
            "ReachFramework", "System.Printing", "WindowsFormsIntegration", "Accessibility",
            "System.Drawing.Common", "Microsoft.Win32.Registry", "Microsoft.Win32.SystemEvents",
            "Microsoft.VisualBasic.Forms",
        };

        private static readonly string[] ForbiddenPrefixes =
            { "System.Windows", "PresentationFramework.", "UIAutomation", "Microsoft.ML" };

        /// <summary>Directory of the base runtime (<c>Microsoft.NETCore.App</c>), where <c>System.Object</c> lives.</summary>
        private static readonly string BaseFrameworkDir =
            Path.GetDirectoryName(typeof(object).Assembly.Location) ?? "";

        private static bool IsAllowed(string name)
        {
            if (ForbiddenExact.Contains(name)
                || ForbiddenPrefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal)))
                return false;

            return AllowedPackageAssemblies.Contains(name)
                || File.Exists(Path.Combine(BaseFrameworkDir, name + ".dll"));
        }

        private static string[] Offenders(Assembly assembly) =>
            assembly.GetReferencedAssemblies()
                .Select(a => a.Name ?? "")
                .Where(n => !IsAllowed(n))
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();

        [Fact]
        public void BaseFrameworkDir_IsTheBaseRuntime_NotWindowsDesktop()
        {
            // Guards the allowlist itself: if this pointed at Microsoft.WindowsDesktop.App, System.Xaml would pass.
            Assert.Equal("Microsoft.NETCore.App", new DirectoryInfo(BaseFrameworkDir).Parent?.Name);
            Assert.True(File.Exists(Path.Combine(BaseFrameworkDir, "System.Runtime.dll")));
            Assert.False(File.Exists(Path.Combine(BaseFrameworkDir, "System.Xaml.dll")));
            Assert.False(File.Exists(Path.Combine(BaseFrameworkDir, "PresentationCore.dll")));
        }

        [Theory]
        [InlineData("System.Xaml")]
        [InlineData("PresentationCore")]
        [InlineData("PresentationFramework")]
        [InlineData("WindowsBase")]
        [InlineData("System.Windows.Forms")]
        [InlineData("System.Windows.Forms.Primitives")]
        [InlineData("System.Drawing.Common")]
        [InlineData("Microsoft.Win32.Registry")]
        [InlineData("UIAutomationClient")]
        [InlineData("Microsoft.ML")]
        [InlineData("Microsoft.ML.Data")]
        [InlineData("CommunityToolkit.Mvvm")]
        [InlineData("LiveChartsCore.SkiaSharpView.WPF")]
        public void DesktopMlOrUnlistedPackageReference_IsRejected(string name)
        {
            Assert.False(IsAllowed(name), $"'{name}' must not be allowed in SmartStudyPlanner.Core");
        }

        [Theory]
        [InlineData("System.Runtime")]
        [InlineData("System.Linq")]
        [InlineData("System.Text.Json")]
        [InlineData("Microsoft.EntityFrameworkCore")]
        [InlineData("Microsoft.Data.Sqlite")]
        public void BaseRuntimeOrEfCoreReference_IsAllowed(string name)
        {
            Assert.True(IsAllowed(name), $"'{name}' should be allowed in SmartStudyPlanner.Core");
        }

        [Fact]
        public void CoreAssembly_ReferencesOnlyAllowlistedAssemblies()
        {
            var core = typeof(ThreeWayMerge).Assembly;
            Assert.Equal("SmartStudyPlanner.Core", core.GetName().Name);

            // Non-vacuity: Core really does reference the base runtime and EF Core.
            var referenced = core.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            Assert.Contains("System.Runtime", referenced);
            Assert.Contains("Microsoft.EntityFrameworkCore", referenced);

            // Self-check: the same probe does flag the WPF app, which really references WPF and ML.NET.
            var wpfOffenders = Offenders(typeof(App).Assembly);
            Assert.Contains("PresentationFramework", wpfOffenders);
            Assert.Contains(wpfOffenders, n => n.StartsWith("Microsoft.ML", StringComparison.Ordinal));

            Assert.Equal(Array.Empty<string>(), Offenders(core));
        }
    }
}
