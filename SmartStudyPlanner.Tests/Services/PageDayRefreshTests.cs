using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Tests.TestDoubles;
using Xunit;

namespace SmartStudyPlanner.Tests.Services
{
    public class PageDayRefreshTests
    {
        [Fact]
        public void Page_ReturnedToFromHistoryOnAnotherDay_RefreshesOnce()
            => RunSta(() =>
            {
                var clock = new FakeClock(2026, 12, 29);
                var page = new Page();
                int refreshed = 0;
                PageDayRefresh.Attach(page, clock, () => refreshed++);

                Raise(page, FrameworkElement.LoadedEvent);
                Assert.Equal(0, refreshed);

                Raise(page, FrameworkElement.UnloadedEvent);
                clock.Now = clock.Now.AddDays(1);
                Raise(page, FrameworkElement.LoadedEvent);
                Assert.Equal(1, refreshed);

                Raise(page, FrameworkElement.LoadedEvent); // WPF có thể raise Loaded nhiều lần
                Assert.Equal(1, refreshed);
                Raise(page, FrameworkElement.UnloadedEvent);
            });

        [Fact]
        public void Window_Activated_Refreshes_OnlyWhilePageIsShown()
            => RunSta(() =>
            {
                var clock = new FakeClock(2026, 12, 29);
                var page = new Page();
                var window = new TestWindow { Content = new Frame { Content = page } };
                int refreshed = 0;
                PageDayRefresh.AttachTo(page, window, clock, () => refreshed++);

                Raise(page, FrameworkElement.LoadedEvent);
                clock.Now = clock.Now.AddDays(1);
                window.RaiseActivated();
                Assert.Equal(1, refreshed);

                Raise(page, FrameworkElement.UnloadedEvent);
                clock.Now = clock.Now.AddDays(1);
                window.RaiseActivated();
                Assert.Equal(1, refreshed);
            });

        private sealed class TestWindow : Window
        {
            public void RaiseActivated() => OnActivated(EventArgs.Empty);
        }

        private static void Raise(Page page, RoutedEvent e) => page.RaiseEvent(new RoutedEventArgs(e, page));

        private static void RunSta(Action body)
        {
            Exception? error = null;
            var thread = new Thread(() => { try { body(); } catch (Exception ex) { error = ex; } });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) throw new Xunit.Sdk.XunitException(error.ToString());
        }
    }
}
