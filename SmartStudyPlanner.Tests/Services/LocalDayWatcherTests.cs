using System;
using SmartStudyPlanner.Services;
using SmartStudyPlanner.Tests.TestDoubles;
using Xunit;

namespace SmartStudyPlanner.Tests.Services
{
    public class LocalDayWatcherTests
    {
        [Fact]
        public void Check_FiresOncePerLocalDayChange()
        {
            var clock = new FakeClock(new DateTime(2026, 12, 29, 23, 59, 0));
            int fired = 0;
            var watcher = new LocalDayWatcher(clock, () => fired++);

            watcher.Check();
            Assert.Equal(0, fired);

            clock.Now = new DateTime(2026, 12, 30, 0, 0, 0);
            watcher.Check();
            watcher.Check();
            Assert.Equal(1, fired);

            // Máy ngủ nhiều ngày: chỉ làm mới một lần khi thức dậy.
            clock.Now = new DateTime(2027, 1, 3, 8, 0, 0);
            watcher.Check();
            Assert.Equal(2, fired);
        }
    }
}
