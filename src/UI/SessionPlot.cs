using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace TrayScope
{
    // A bounded sketch keeps per-bucket peaks, even when opening an all-day CSV.
    // Every column represents the same number of accepted rows, regardless of pauses.
    internal sealed class ThermalSketch
    {
        internal struct Bucket
        {
            public double Cpu,
                Gpu;
            public int Plans,
                Count;
            public DateTimeOffset First,
                Last;

            internal void Merge(Bucket b)
            {
                if (Count == 0)
                {
                    this = b;
                    return;
                }
                Count += b.Count;
                Plans |= b.Plans;
                Last = b.Last;
                if (!Fmt.Valid(Cpu) || b.Cpu > Cpu)
                    Cpu = b.Cpu;
                if (!Fmt.Valid(Gpu) || b.Gpu > Gpu)
                    Gpu = b.Gpu;
            }
        }

        internal readonly List<Bucket> Points = new List<Bucket>();
        internal int Step = 1;

        public void Add(Sample s)
        {
            int plan = s.Eligible ? (s.Plan == Plan.Performance ? 2 : 1) : 4;
            var next = new Bucket
            {
                Cpu = s.CpuTemp,
                Gpu = s.GpuTemp,
                Plans = plan,
                Count = 1,
                First = s.Time,
                Last = s.Time,
            };
            if (Points.Count > 0 && Points[Points.Count - 1].Count < Step)
            {
                var last = Points[Points.Count - 1];
                last.Merge(next);
                Points[Points.Count - 1] = last;
            }
            else
                Points.Add(next);
            if (Points.Count < 2048 || Points[Points.Count - 1].Count != Step)
                return;
            for (int i = 0; i < 1024; i++)
            {
                var a = Points[i * 2];
                a.Merge(Points[i * 2 + 1]);
                Points[i] = a;
            }
            Points.RemoveRange(1024, 1024);
            Step *= 2;
        }
    }

    internal sealed class SessionPlot : FrameworkElement
    {
        readonly State state;
        readonly Design ui;
        Point? pointer;

        public SessionPlot(State s, Design u)
        {
            state = s;
            ui = u;
            Height = 158;
            MouseMove += delegate(object sender, System.Windows.Input.MouseEventArgs e)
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

        FormattedText Text(string value, Brush ink)
        {
            return new FormattedText(
                value,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(Design.Typeface, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                11.5,
                ink,
                VisualTreeHelper.GetDpi(this).PixelsPerDip
            );
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            var rows = state.Viewed.Chart.Points;
            double left = 43,
                w = ActualWidth - left - 6;
            if (w < 50)
                return;
            if (rows.Count == 0)
            {
                dc.DrawText(Text("Waiting for matching samples…", ui.Muted), new Point(0, 45));
                return;
            }
            Func<double, double> y = v => 12 + (120 - Fmt.Clamp(v, 0, 120)) * .8;
            foreach (int v in new[] { 0, 40, 80, 120 })
            {
                dc.DrawText(Text(v + "°C", ui.Muted), new Point(0, y(v) - 7));
                dc.DrawLine(new Pen(ui.Line, 1), new Point(left, y(v)), new Point(w + left, y(v)));
            }
            double step = w / rows.Count;
            var cpu = new Pen(ui.Hue(Module.Sensors), 1.65);
            var gpu = new Pen(ui.Hue(Module.Gpu), 1.65);
            Point? lastCpu = null,
                lastGpu = null;
            for (int i = 0; i < rows.Count; i++)
            {
                double x = left + (i + .5) * step;
                var b = rows[i];
                Brush color =
                    b.Plans == 2 ? ui.Hue(Module.Gpu)
                    : b.Plans == 1 ? ui.Hue(Module.Network)
                    : ui.Line;
                dc.DrawRectangle(color, null, new Rect(left + i * step, 118, step + .3, 5));
                Connect(dc, ref lastCpu, x, y(b.Cpu), cpu);
                Connect(dc, ref lastGpu, x, y(b.Gpu), gpu);
            }
            var start = Text(rows[0].First.ToString("HH:mm:ss", Fmt.Inv), ui.Muted);
            var finish = Text(rows[rows.Count - 1].Last.ToString("HH:mm:ss", Fmt.Inv), ui.Muted);
            dc.DrawText(start, new Point(left, 131));
            dc.DrawText(finish, new Point(left + w - finish.Width, 131));
            if (!pointer.HasValue)
                return;
            int k = (int)Fmt.Clamp((pointer.Value.X - left) / step, 0, rows.Count - 1);
            var selected = rows[k];
            var label = Text(
                selected.First.ToString("HH:mm:ss", Fmt.Inv)
                    + (
                        selected.Count > 1
                            ? " – " + selected.Last.ToString("HH:mm:ss", Fmt.Inv) + " peak"
                            : ""
                    )
                    + "    CPU "
                    + Fmt.C(selected.Cpu)
                    + "     GPU "
                    + Fmt.C(selected.Gpu),
                ui.Ink
            );
            double at = left + (k + .5) * step;
            dc.DrawLine(new Pen(ui.Muted, 1), new Point(at, 10), new Point(at, 123));
            double pos = Fmt.Clamp(at - label.Width / 2, left, left + w - label.Width - 16);
            dc.DrawRoundedRectangle(
                ui.Surface,
                new Pen(ui.Line, 1),
                new Rect(pos, 0, label.Width + 16, 24),
                6,
                6
            );
            dc.DrawText(label, new Point(pos + 8, 4));
        }

        static void Connect(DrawingContext dc, ref Point? previous, double x, double y, Pen pen)
        {
            if (!Fmt.Valid(y))
            {
                previous = null;
                return;
            }
            var pt = new Point(x, y);
            if (previous.HasValue)
                dc.DrawLine(pen, previous.Value, pt);
            else
                dc.DrawEllipse(pen.Brush, null, pt, 2, 2);
            previous = pt;
        }
    }
}
