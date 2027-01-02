using System;
using System.ComponentModel;
using System.Windows;
using SmartStudyPlanner.ViewModels;

namespace SmartStudyPlanner.Services
{
    /// <summary>Closing the study window with X or Alt+F4 ends the session like "Thoát khẩn cấp", so the minutes
    /// are recorded. The window closes only after that.</summary>
    public static class SessionCloseGuard
    {
        public static void Attach(Window window, FocusViewModel session)
        {
            bool ended = false;
            session.OnKetThuc = () =>
            {
                ended = true;
                window.Close();
            };
            window.Closing += (_, e) =>
            {
                if (ended) return;
                e.Cancel = true;
                // Close() must not run inside Closing, and the save can finish at once.
                window.Dispatcher.BeginInvoke(new Action(() => session.KetThucTuCuaSo()));
            };
        }
    }
}
