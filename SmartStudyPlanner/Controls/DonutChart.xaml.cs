using SmartStudyPlanner.ViewModels;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using WpfPoint  = System.Windows.Point;
using WpfSize   = System.Windows.Size;

namespace SmartStudyPlanner.Controls
{
    public partial class DonutChart : System.Windows.Controls.UserControl
    {
        // ─── ring geometry constants ──────────────────────────────────────────
        private const double Cx              = 80;
        private const double Cy              = 80;
        private const double R               = 70;
        private const double RingThickness   = 13;
        private const double GapRad          = 0.04;   // ~2.3° gap between segments

        // ─── dependency property ──────────────────────────────────────────────
        public static readonly System.Windows.DependencyProperty SegmentsProperty =
            System.Windows.DependencyProperty.Register(
                nameof(Segments),
                typeof(System.Collections.Generic.IEnumerable<StatusSegment>),
                typeof(DonutChart),
                new System.Windows.PropertyMetadata(null, OnSegmentsChanged));

        public IEnumerable<StatusSegment>? Segments
        {
            get => (IEnumerable<StatusSegment>?)GetValue(SegmentsProperty);
            set => SetValue(SegmentsProperty, value);
        }

        /// <summary>Key of the part of the ring that stays empty.</summary>
        public const string TrackKey = "Track";

        /// <summary>Text in the middle. Without it the total is shown.</summary>
        public static readonly System.Windows.DependencyProperty CenterTextProperty =
            System.Windows.DependencyProperty.Register(nameof(CenterText), typeof(string), typeof(DonutChart),
                new System.Windows.PropertyMetadata(null, (d, _) => ((DonutChart)d).RenderArcs()));

        public string? CenterText
        {
            get => (string?)GetValue(CenterTextProperty);
            set => SetValue(CenterTextProperty, value);
        }

        public static readonly System.Windows.DependencyProperty CaptionProperty =
            System.Windows.DependencyProperty.Register(nameof(Caption), typeof(string), typeof(DonutChart),
                new System.Windows.PropertyMetadata(string.Empty));

        public string Caption
        {
            get => (string)GetValue(CaptionProperty);
            set => SetValue(CaptionProperty, value);
        }

        public DonutChart()
        {
            InitializeComponent();
        }

        // ─── collection-change wiring ─────────────────────────────────────────
        private static void OnSegmentsChanged(System.Windows.DependencyObject d, System.Windows.DependencyPropertyChangedEventArgs e)
        {
            var chart = (DonutChart)d;

            if (e.OldValue is INotifyCollectionChanged oldCol)
                oldCol.CollectionChanged -= chart.OnSegmentsCollectionChanged;

            if (e.NewValue is INotifyCollectionChanged newCol)
                newCol.CollectionChanged += chart.OnSegmentsCollectionChanged;

            chart.RenderArcs();
        }

        private void OnSegmentsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
            => RenderArcs();

        // ─── rendering ───────────────────────────────────────────────────────
        private void RenderArcs()
        {
            ArcCanvas.Children.Clear();

            var all    = Segments?.ToList() ?? new List<StatusSegment>();
            var active = all.Where(s => s.Count > 0).ToList();
            int total  = active.Sum(s => s.Count);

            TotalLabel.Text = CenterText ?? total.ToString();

            if (total == 0)
            {
                DrawRing("BorderColor");
                return;
            }

            if (active.Count == 1)
            {
                // ArcSegment degenerates at exactly 360° → use Ellipse
                DrawRing(BrushKey(active[0].Key));
                return;
            }

            // Cumulative angles; last segment closes ring exactly to avoid rounding drift
            double[] angles = new double[active.Count + 1];
            angles[0] = -Math.PI / 2;
            double cumFraction = 0;
            for (int i = 0; i < active.Count - 1; i++)
            {
                cumFraction += (double)active[i].Count / total;
                angles[i + 1] = -Math.PI / 2 + 2 * Math.PI * cumFraction;
            }
            angles[active.Count] = -Math.PI / 2 + 2 * Math.PI;

            for (int i = 0; i < active.Count; i++)
            {
                double startA = angles[i] + GapRad / 2;
                double endA   = angles[i + 1] - GapRad / 2;
                double sweep  = endA - startA;
                if (sweep <= 0) continue;

                ArcCanvas.Children.Add(BuildArcPath(startA, endA, sweep, BrushKey(active[i].Key)));
            }
        }

        private System.Windows.Shapes.Path BuildArcPath(double startA, double endA, double sweep, string strokeKey)
        {
            var figure = new System.Windows.Media.PathFigure
            {
                StartPoint = ArcPoint(startA),
                IsClosed   = false
            };
            figure.Segments.Add(new System.Windows.Media.ArcSegment
            {
                Point          = ArcPoint(endA),
                Size           = new WpfSize(R, R),
                IsLargeArc     = sweep > Math.PI,
                SweepDirection = System.Windows.Media.SweepDirection.Clockwise,
                RotationAngle  = 0
            });

            var path = new System.Windows.Shapes.Path
            {
                Data = new System.Windows.Media.PathGeometry(new[] { figure }),
                StrokeThickness    = RingThickness,
                StrokeStartLineCap = System.Windows.Media.PenLineCap.Flat,
                StrokeEndLineCap   = System.Windows.Media.PenLineCap.Flat,
                Fill               = null
            };
            path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, strokeKey);
            return path;
        }

        private WpfPoint ArcPoint(double angle)
            => new WpfPoint(Cx + R * Math.Cos(angle), Cy + R * Math.Sin(angle));

        private void DrawRing(string strokeKey)
        {
            var e = new System.Windows.Shapes.Ellipse
            {
                Width           = R * 2,
                Height          = R * 2,
                StrokeThickness = RingThickness,
                Fill            = null
            };
            e.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, strokeKey);
            System.Windows.Controls.Canvas.SetLeft(e, Cx - R);
            System.Windows.Controls.Canvas.SetTop(e, Cy - R);
            ArcCanvas.Children.Add(e);
        }

        private static string BrushKey(string key) => key == TrackKey ? "BorderColor" : Services.TaskStatusPresentation.BrushKey(key);
    }
}
