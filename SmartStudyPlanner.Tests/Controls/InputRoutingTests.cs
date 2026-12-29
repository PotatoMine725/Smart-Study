using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SmartStudyPlanner.Controls;
using SmartStudyPlanner.Tests.Services.Soe;
using Xunit;

namespace SmartStudyPlanner.Tests.Controls
{
    public class InputRoutingTests
    {
        private static readonly string App = Path.Combine(RepoLocator.FindRepoRoot(), "SmartStudyPlanner");

        [Fact]
        public void WheelOverASidewaysScroller_ReachesThePage()
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var inner = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
                    WheelPassThrough.SetIsEnabled(inner, true);
                    var page = new Grid { Children = { inner } };
                    int seen = 0;
                    page.MouseWheel += (_, e) => seen += e.Handled ? 0 : e.Delta;

                    var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
                    inner.RaiseEvent(wheel);

                    Assert.Equal(-120, seen);
                    Assert.True(wheel.Handled); // the inner one must not scroll as well
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw new InvalidOperationException("See inner exception", error);
        }

        /// <summary>IsDefault takes Enter for the whole window. The side panel can lie over a page with an open form,
        /// and Enter in the panel then saved the form behind it.</summary>
        [Fact]
        public void NoButton_TakesEnterForTheWholeWindow()
        {
            var files = new[] { "Views", "Controls" }.SelectMany(f => Directory.EnumerateFiles(Path.Combine(App, f), "*.xaml"));
            Assert.Empty(files.Where(f => File.ReadAllText(f).Contains("IsDefault=")).Select(Path.GetFileName));
        }

        [Fact]
        public void EveryPageWithTasks_ListsAgainAfterTheSidePanelSaves()
        {
            foreach (string page in new[] { "DashboardPage", "QuanLyMonHocPage", "QuanLyTaskPage", "WorkloadBalancerPage", "AnalyticsPage" })
                Assert.True(File.ReadAllText(Path.Combine(App, "Views", page + ".xaml.cs")).Contains("PageEditRefresh.Attach("), page);
        }
    }
}
