using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace SmartStudyPlanner.Controls
{
    /// <summary>A ScrollViewer that only scrolls sideways swallows the mouse wheel, so the page stops moving while the
    /// pointer is over it. This hands the wheel to the parent.</summary>
    public static class WheelPassThrough
    {
        public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
            "IsEnabled", typeof(bool), typeof(WheelPassThrough), new PropertyMetadata(false, OnChanged));

        public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);
        public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not UIElement element) return;
            element.PreviewMouseWheel -= Pass;
            if ((bool)e.NewValue) element.PreviewMouseWheel += Pass;
        }

        private static void Pass(object sender, MouseWheelEventArgs e)
        {
            if (e.Handled || VisualTreeHelper.GetParent((DependencyObject)sender) is not UIElement parent) return;
            e.Handled = true;
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
        }
    }
}
