using System;
using System.Globalization;

namespace SmartStudyPlanner.Converters
{
    // =====================================================================
    //  Dashboard redesign — value converters
    //  Converters named ...BrushKey return a token key, not a brush. Bind them
    //  to controls:ThemeBrush so the colour follows a live theme switch.
    // =====================================================================

    /// <summary>
    /// Maps a subject name deterministically to one of the identity colours in
    /// Themes/SubjectPalette.xaml. Hashes the NAME (not the row index) so a
    /// subject keeps its colour even when the source collection is rebuilt.
    /// </summary>
    public sealed class SubjectToBrushConverter : System.Windows.Data.IValueConverter
    {
        private const int ColorCount = 6;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var name = value as string ?? string.Empty;
            int hash = 0;
            foreach (var ch in name) hash = (hash * 31 + ch) & 0x7FFFFFFF;
            return System.Windows.Application.Current?.TryFindResource($"SubjectColor{hash % ColorCount + 1}") as System.Windows.Media.Brush
                ?? System.Windows.Media.Brushes.Gray;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => System.Windows.Data.Binding.DoNothing;
    }

    /// <summary>
    /// 0–100 score → bar fill width in DIPs. Pass the track width as parameter
    /// (e.g. ConverterParameter=40). Clamps to [0, track].
    /// </summary>
    public sealed class ScoreToWidthConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double v = ToDouble(value);
            double track = parameter != null
                ? double.Parse(parameter.ToString()!, CultureInfo.InvariantCulture)
                : 100.0;
            double pct = Math.Max(0.0, Math.Min(1.0, v / 100.0));
            return pct * track;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => System.Windows.Data.Binding.DoNothing;

        private static double ToDouble(object v)
            => v == null ? 0 : System.Convert.ToDouble(v, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Risk score (0.0–1.0, RiskScore) → key of a readable text colour for the "Rủi ro" text.
    /// ≥.75 very-high · ≥.55 high · ≥.35 medium · else low.
    /// </summary>
    public sealed class RiskScoreToBrushKeyConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => (value == null ? 0 : System.Convert.ToDouble(value, CultureInfo.InvariantCulture)) switch
            {
                >= 0.75 => "StatusOverdueText",
                >= 0.55 => "StatusUrgentText",
                >= 0.35 => "StatusWarnText",
                _ => "StatusSafeText"
            };

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => System.Windows.Data.Binding.DoNothing;
    }

    /// <summary>
    /// Strips a leading emoji/glyph from a label such as the risk level ("⚠ Khẩn cấp") without
    /// touching its source. Returns the text from the first letter or digit onward.
    /// </summary>
    public sealed class StripLeadingGlyphConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var s = value as string ?? string.Empty;
            int i = 0;
            while (i < s.Length && !char.IsLetterOrDigit(s[i])) i++;
            return s.Substring(i).Trim();
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => System.Windows.Data.Binding.DoNothing;
    }

    /// <summary>
    /// Maps a StatusSegment.Key string (a TaskDisplayStatus name) to the
    /// corresponding SeverityXxx token key.
    /// Used in the donut legend ItemsControl so legend swatches match arc colours.
    /// </summary>
    public sealed class StatusToBrushKeyConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => SmartStudyPlanner.Services.TaskStatusPresentation.BrushKey(value as string);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => System.Windows.Data.Binding.DoNothing;
    }
}
