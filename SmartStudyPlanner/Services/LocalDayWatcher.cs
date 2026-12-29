using System;
using SmartStudyPlanner.Services.Strategies;

namespace SmartStudyPlanner.Services
{
    /// <summary>Gọi <c>onDayChanged</c> đúng một lần mỗi khi ngày địa phương khác lần kiểm tra trước.</summary>
    public sealed class LocalDayWatcher
    {
        private readonly IClock _clock;
        private readonly Action _onDayChanged;
        private DateTime _lastDay;

        public LocalDayWatcher(IClock clock, Action onDayChanged)
        {
            _clock = clock;
            _onDayChanged = onDayChanged;
            _lastDay = clock.Now.Date;
        }

        public void Check()
        {
            var today = _clock.Now.Date;
            if (today == _lastDay) return;
            _lastDay = today;
            _onDayChanged();
        }
    }
}
