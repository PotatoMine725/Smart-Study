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
    /// Priority score (0–100, DiemUuTien) → key of the meter colour.
    /// ≥80 urgent · ≥50 attention · else safe. Colours the score meter only: an overdue task can
    /// score 0, so the pages override it with a neutral key when the status is "Quá hạn".
    /// </summary>
    public sealed class PriorityToBrushKeyConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => (value == null ? 0 : System.Convert.ToDouble(value, CultureInfo.InvariantCulture)) switch
            {
                >= 80 => "SeverityUrgent",
                >= 50 => "SeverityWarn",
                _ => "SeveritySafe"
            };

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => System.Windows.Data.Binding.DoNothing;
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
    /// Strips a leading emoji/glyph from a label so the icon-free redesign can
    /// reuse ChuoiStreak ("🔥 12 Ngày") and TieuDeLichHomNay ("🎯 KẾ HOẠCH…")
    /// without touching the ViewModel. Returns text from the first
    /// letter/digit onward, e.g. "12 Ngày".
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
    /// IMultiValueConverter: (value, max) + ConverterParameter track →
    /// track * clamp(value/max, 0, 1). Guards max=0 → returns 0 (avoids NaN).
    /// Used for native bar charts (Border.Height, Border.Width) where track is
    /// the pixel length of the chart area passed as ConverterParameter.
    /// </summary>
    public sealed class RatioToLengthConverter : System.Windows.Data.IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            double val = ToDouble(values.Length > 0 ? values[0] : null);
            double max = ToDouble(values.Length > 1 ? values[1] : null);
            double track = parameter != null
                ? double.Parse(parameter.ToString()!, CultureInfo.InvariantCulture)
                : 100.0;
            if (max <= 0) return 0.0;
            double ratio = Math.Max(0.0, Math.Min(1.0, val / max));
            return ratio * track;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotImplementedException();

        private static double ToDouble(object? v)
            => v == null ? 0 : System.Convert.ToDouble(v, CultureInfo.InvariantCulture);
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
