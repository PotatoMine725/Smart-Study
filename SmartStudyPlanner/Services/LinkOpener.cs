using System;
using System.Diagnostics;

namespace SmartStudyPlanner.Services
{
    /// <summary>Opens a study link in the browser. Anything but http and https is refused, because the shell
    /// would run it.</summary>
    public static class LinkOpener
    {
        public static bool IsWebAddress(string? url)
            => Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

        public static void Open(string? url)
        {
            if (IsWebAddress(url)) Process.Start(new ProcessStartInfo(url!) { UseShellExecute = true });
        }
    }
}
