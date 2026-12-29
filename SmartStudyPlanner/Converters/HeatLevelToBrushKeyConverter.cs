using System;
using System.Globalization;
using System.Windows.Data;

namespace SmartStudyPlanner.Converters
{
    /// <summary>Heatmap level 0..4 → token key Heat0..Heat4.</summary>
    public sealed class HeatLevelToBrushKeyConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => $"Heat{(value is int level ? Math.Clamp(level, 0, 4) : 0)}";

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }
}
