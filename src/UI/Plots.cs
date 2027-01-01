using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace TrayScope
{
    internal sealed class Trace
    {
        public string Name;
        public Brush Ink;
        public Func<Sample, double> Value;

        public Trace(string name, Brush ink, Func<Sample, double> value)
        {
            Name = name;
            Ink = ink;
            Value = value;
        }
    }

    internal sealed class Plot : FrameworkElement
    {
        readonly Design ui;
        readonly Trace[] lines;
        readonly List<Sample> history;
        readonly bool axis;
        readonly double max;
        readonly int fixedWindow;
        readonly Func<double, string> format;
        public double Alarm = double.NaN;
        Point? pointer;

        public Plot(
            Design design,
            List<Sample> data,
            Trace[] series,
            double height,
            double ceiling,
            Func<double, string> unit,
            bool labels = true,
            int seconds = 0
        )
        {
            ui = design;
            lines = series;
            history = data;
            axis = labels;
            max = ceiling;
            format = unit;
            fixedWindow = seconds;
            Height = height;
            ClipToBounds = true;
            SnapsToDevicePixels = false;
            if (axis)
            {
                MouseMove += delegate(object sender, MouseEventArgs e)
                {
                    pointer = e.GetPosition(this);
                    InvalidateVisual();
                };
                MouseLeave += delegate
                {
                    pointer = null;
                    InvalidateVisual();
                };
            }
            else
                IsHitTestVisible = false;
        }

        FormattedText Label(string text, Brush b, double size = 11)
        {
            return new FormattedText(
                text,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(Design.Typeface, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                size,
                b,
                VisualTreeHelper.GetDpi(this).PixelsPerDip
            );
        }

        static double RoundTop(double value)
        {
            if (value < 1)
                return 1;
            double pow = Math.Pow(10, Math.Floor(Math.Log10(value)));
            return Math.Ceiling(value / pow) * pow;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth,
                h = ActualHeight;
            if (w < 4 || h < 6)
                return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            int range = fixedWindow > 0 ? fixedWindow : ui.Pref.Range;
            DateTimeOffset end = history.Count > 0 ? history[history.Count - 1].Time : DateTimeOffset.Now;
            if (axis && history.Count > 0)
            {
                double available = (end - history[0].Time).TotalSeconds;
                if (available < range)
                    range = Math.Min(range, Math.Max(30, (int)Math.Ceiling(available / 30) * 30));
            }
            DateTimeOffset start = end.AddSeconds(-range);
            int first = history.Count;
            while (first > 0 && history[first - 1].Time >= start)
                first--;
            double limit = max;
            if (limit <= 0)
            {
                double peak = 0;
                for (int i = first; i < history.Count; i++)
                    foreach (var line in lines)
                    {
                        double v = line.Value(history[i]);
                        if (Fmt.Valid(v))
                            peak = Math.Max(peak, v);
                    }
                limit = RoundTop(peak * 1.04);
            }
            double top = axis ? 10 : 2,
                bottom = axis ? h - 23 : h - 2;
            double left = axis ? Math.Max(38, Label(format(limit), ui.Faint).Width + 8) : 1;
            double right = w - (axis ? 4 : 1);
            if (right - left < 4 || bottom - top < 3)
                return;
            Func<double, double> Y = value => bottom - (bottom - top) * Fmt.Clamp(value / limit, 0, 1);
            Func<Sample, double> X = s => right - (end - s.Time).TotalSeconds / range * (right - left);
            if (axis)
            {
                Pen pen = new Pen(ui.Line, 1);
                for (int j = 0; j <= 2; j++)
                {
                    double v = limit * j / 2,
                        y = Y(v);
                    dc.DrawLine(pen, new Point(left, y), new Point(right, y));
                    dc.DrawText(Label(format(v), ui.Faint), new Point(0, y - 7));
                }
                for (int i = 0; i <= 2; i++)
                {
                    int age = (2 - i) * range / 2;
                    var text = Label(
                        i == 2 ? "Now"
                            : age == 3600 ? "1h"
                            : age % 60 == 0 ? age / 60 + "m"
                            : age < 60 ? age + "s"
                            : (age / 60) + "m " + (age % 60) + "s",
                        ui.Faint
                    );
                    dc.DrawText(
                        text,
                        new Point(
                            i == 0 ? left
                                : i == 1 ? (right + left - text.Width) / 2
                                : right - text.Width,
                            bottom + 5
                        )
                    );
                }
                if (Fmt.Valid(Alarm) && Alarm < limit)
                {
                    var pen2 = new Pen(Design.Alpha(ui.Alert, .78), 1) { DashStyle = DashStyles.Dash };
                    dc.DrawLine(pen2, new Point(left, Y(Alarm)), new Point(right, Y(Alarm)));
                    dc.DrawText(Label(format(Alarm), ui.Alert), new Point(0, Y(Alarm) - 7));
                }
            }

            // Group readings by pixel, retaining local spikes even on hour-long traces.
            int gap = Math.Max(7, ui.Pref.Interval * 3);
            foreach (var line in lines)
            {
                var bucket = new List<Point>();
                DateTimeOffset prev = start;
                int pixel = -1;
                Point lo = new Point(),
                    hi = new Point(),
                    last = new Point();
                bool active = false;
                Action emit = delegate
                {
                    if (!active)
                        return;
                    if (lo.X <= hi.X)
                    {
                        bucket.Add(lo);
                        if (lo != hi)
                            bucket.Add(hi);
                    }
                    else
                    {
                        bucket.Add(hi);
                        bucket.Add(lo);
                    }
                    if (last != bucket[bucket.Count - 1])
                        bucket.Add(last);
                    active = false;
                };
                for (int i = first; i < history.Count; i++)
                {
                    var sample = history[i];
                    double value = line.Value(sample);
                    if (!Fmt.Valid(value) || (sample.Time - prev).TotalSeconds > gap)
                    {
                        emit();
                        Segment(dc, bucket, line.Ink, bottom, false);
                        bucket.Clear();
                        if (!Fmt.Valid(value))
                            continue;
                    }
                    Point point = new Point(X(sample), Y(value));
                    if ((int)point.X != pixel)
                        emit();
                    if (!active)
                    {
                        lo = hi = point;
                        active = true;
                        pixel = (int)point.X;
                    }
                    if (point.Y < lo.Y)
                        lo = point;
                    if (point.Y > hi.Y)
                        hi = point;
                    last = point;
                    prev = sample.Time;
                }
                emit();
                Segment(dc, bucket, line.Ink, bottom, true);
            }
            if (pointer.HasValue && history.Count > first)
            {
                double px = pointer.Value.X;
                int idx = history.Count - 1;
                while (idx > first && Math.Abs(X(history[idx - 1]) - px) < Math.Abs(X(history[idx]) - px))
                    idx--;
                var current = history[idx];
                double x = X(current);
                dc.DrawLine(new Pen(ui.Muted, 1), new Point(x, top), new Point(x, bottom));
                var labels = new List<FormattedText>
                {
                    Label(current.Time.ToString("HH:mm:ss", Fmt.Inv), ui.Muted),
                };
                foreach (Trace trace in lines)
                {
                    double val = trace.Value(current);
                    labels.Add(Label(trace.Name + "  " + format(val), trace.Ink, 12));
                    if (Fmt.Valid(val))
                        dc.DrawEllipse(trace.Ink, new Pen(ui.Surface, 1), new Point(x, Y(val)), 3.5, 3.5);
                }
                double width = labels.Max(l => l.Width) + 22;
                double anchor = Fmt.Clamp(x + width + 12 > w ? x - width - 10 : x + 10, 0, w - width);
                dc.DrawRoundedRectangle(
                    ui.Surface,
                    new Pen(ui.Line, 1),
                    new Rect(anchor, 3, width, labels.Count * 17 + 13),
                    7,
                    7
                );
                for (int i = 0; i < labels.Count; i++)
                    dc.DrawText(labels[i], new Point(anchor + 11, 9 + i * 17));
            }
        }

        void Segment(DrawingContext dc, List<Point> points, Brush ink, double bottom, bool end)
        {
            if (points.Count == 0)
                return;
            if (points.Count > 1)
            {
                var curve = new StreamGeometry();
                using (var g = curve.Open())
                {
                    g.BeginFigure(points[0], true, true);
                    for (int i = 1; i < points.Count; i++)
                        g.LineTo(points[i], true, true);
                    g.LineTo(new Point(points[points.Count - 1].X, bottom), false, false);
                    g.LineTo(new Point(points[0].X, bottom), false, false);
                    g.LineTo(points[0], false, false);
                }
                curve.Freeze();
                Color c = ((SolidColorBrush)ink).Color;
                var fill = new LinearGradientBrush(
                    Color.FromArgb((byte)(lines.Length == 1 ? 58 : 36), c.R, c.G, c.B),
                    Color.FromArgb(2, c.R, c.G, c.B),
                    90
                );
                var pen = new Pen(ink, ActualHeight < 40 ? 1.5 : 1.9) { LineJoin = PenLineJoin.Round };
                dc.DrawGeometry(fill, pen, curve);
            }
            if (end || points.Count == 1)
                dc.DrawEllipse(ink, null, points[points.Count - 1], axis ? 2.6 : 1.7, axis ? 2.6 : 1.7);
        }
    }

    internal sealed class Dial : FrameworkElement
    {
        readonly Brush track,
            ink;
        readonly Func<double> read;
        readonly double thickness;

        public Dial(Brush a, Brush b, Func<double> value, double size, double stroke)
        {
            track = a;
            ink = b;
            read = value;
            Height = Width = size;
            thickness = stroke;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double mid = ActualWidth / 2,
                r = mid - thickness / 2;
            if (r <= 0)
                return;
            dc.DrawEllipse(null, new Pen(track, thickness), new Point(mid, mid), r, r);
            double v = read();
            if (!Fmt.Valid(v) || v <= 0)
                return;
            double fraction = Fmt.Clamp(v / 100, 0, .9999),
                angle = 2 * Math.PI * fraction;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(mid, mid - r), false, false);
                ctx.ArcTo(
                    new Point(mid + Math.Sin(angle) * r, mid - Math.Cos(angle) * r),
                    new Size(r, r),
                    0,
                    fraction > .5,
                    SweepDirection.Clockwise,
                    true,
                    false
                );
            }
            dc.DrawGeometry(
                null,
                new Pen(ink, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                g
            );
        }
    }

    internal sealed class Meter : FrameworkElement
    {
        readonly Func<double[]> values;
        readonly Brush ink,
            track;
        readonly bool vertical;

        public Meter(Func<double[]> source, Brush fill, Brush bg, double height, bool columns = false)
        {
            values = source;
            ink = fill;
            track = bg;
            Height = height;
            vertical = columns;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var data = values();
            if (data == null || data.Length == 0 || ActualWidth <= 0)
                return;
            double w = ActualWidth,
                h = ActualHeight;
            if (!vertical)
            {
                dc.DrawRoundedRectangle(track, null, new Rect(0, 0, w, h), h / 2, h / 2);
                if (Fmt.Valid(data[0]) && data[0] > 0)
                    dc.DrawRoundedRectangle(
                        ink,
                        null,
                        new Rect(0, 0, w * Fmt.Clamp(data[0] / 100, 0, 1), h),
                        h / 2,
                        h / 2
                    );
                return;
            }
            double step = w / data.Length,
                width = Math.Max(.5, step * .76),
                radius = Math.Min(3, width / 3);
            for (int i = 0; i < data.Length; i++)
            {
                double x = step * i;
                dc.DrawRoundedRectangle(track, null, new Rect(x, 0, width, h), radius, radius);
                if (!Fmt.Valid(data[i]))
                    continue;
                double size = Math.Max(1, h * Fmt.Clamp(data[i] / 100, 0, 1));
                dc.DrawRoundedRectangle(ink, null, new Rect(x, h - size, width, size), radius, radius);
            }
        }
    }
}
