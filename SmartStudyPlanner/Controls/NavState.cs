using System.Windows;

namespace SmartStudyPlanner.Controls
{
    /// <summary>Marks a sidebar button as the page on screen.</summary>
    public static class NavState
    {
        public static readonly DependencyProperty IsActiveProperty = DependencyProperty.RegisterAttached(
            "IsActive", typeof(bool), typeof(NavState), new PropertyMetadata(false));

        public static bool GetIsActive(DependencyObject d) => (bool)d.GetValue(IsActiveProperty);
        public static void SetIsActive(DependencyObject d, bool value) => d.SetValue(IsActiveProperty, value);
    }
}
