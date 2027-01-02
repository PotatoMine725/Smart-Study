using System.Windows;
using System.Windows.Controls;

namespace SmartStudyPlanner.Controls
{
    /// <summary>
    /// Sets a brush from a resource key that a binding computes. The element keeps a live resource
    /// reference, so its colour also changes when the user switches theme; a converter that returns
    /// a brush would keep the old one.
    /// </summary>
    public static class ThemeBrush
    {
        public static readonly DependencyProperty BackgroundKeyProperty = DependencyProperty.RegisterAttached(
            "BackgroundKey", typeof(string), typeof(ThemeBrush),
            new PropertyMetadata(null, (d, e) => Apply(d, d is Border ? Border.BackgroundProperty : System.Windows.Controls.Control.BackgroundProperty, e.NewValue)));

        public static readonly DependencyProperty ForegroundKeyProperty = DependencyProperty.RegisterAttached(
            "ForegroundKey", typeof(string), typeof(ThemeBrush),
            new PropertyMetadata(null, (d, e) => Apply(d, TextBlock.ForegroundProperty, e.NewValue)));

        public static string? GetBackgroundKey(DependencyObject d) => (string?)d.GetValue(BackgroundKeyProperty);
        public static void SetBackgroundKey(DependencyObject d, string? value) => d.SetValue(BackgroundKeyProperty, value);
        public static string? GetForegroundKey(DependencyObject d) => (string?)d.GetValue(ForegroundKeyProperty);
        public static void SetForegroundKey(DependencyObject d, string? value) => d.SetValue(ForegroundKeyProperty, value);

        private static void Apply(DependencyObject d, DependencyProperty property, object? key)
        {
            if (key is string k && d is FrameworkElement element) element.SetResourceReference(property, k);
            else d.ClearValue(property);
        }
    }
}
