using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace TrayScope
{
    // Build the tree once per navigation or settings change. Each refresh only updates live fields.
    internal sealed partial class View
    {
        readonly List<Action> updates = new List<Action>();
        readonly State S;
        readonly Design U;
        Preferences P
        {
            get { return S.Pref; }
        }
        Sample N
        {
            get { return S.Now; }
        }

        public View(State state, Design ui)
        {
            S = state;
            U = ui;
        }

        public void Update()
        {
            foreach (Action action in updates)
                action();
        }

        void Bind(Action tick)
        {
            updates.Add(tick);
            tick();
        }

        static StackPanel V(params UIElement[] items)
        {
            return Design.Stack(items);
        }

        static StackPanel H(params UIElement[] items)
        {
            return Design.Row(items);
        }

        static DockPanel Pair(UIElement left, UIElement right)
        {
            return Design.Pair(left, right);
        }

        static Grid Col(double space, params UIElement[] items)
        {
            return Design.Columns(space, items);
        }

        static FrameworkElement Gap(double height)
        {
            return Design.Gap(height);
        }

        static FrameworkElement Space(double width)
        {
            return Design.Space(width);
        }

        Brush Hue(Module module)
        {
            return U.Hue(module);
        }

        TextBlock T(string text, double size = 13, Brush ink = null, bool bold = false)
        {
            return U.Text(text, size, ink, bold);
        }

        TextBlock Live(Func<string> get, double size = 13, Brush ink = null, bool bold = false)
        {
            var text = T("", size, ink, bold);
            Bind(() =>
            {
                string value = get() ?? "";
                if (text.Text != value)
                    text.Text = value;
            });
            return text;
        }

        Border Card(UIElement body, double pad = 17)
        {
            return U.Card(body, pad);
        }

        UIElement Icon(Module m, double size = 17)
        {
            return Design.Icon(m.ToString(), Hue(m), size);
        }

        UIElement Key(string title, Brush color)
        {
            return H(U.Dot(color), Space(6), T(title, 12, U.Muted, true));
        }

        UIElement Section(string name, string suffix = "")
        {
            return Pair(T(name, 15, U.Ink, true), T(suffix, 12, U.Muted));
        }

        UIElement Stat(string name, Func<string> value, Brush ink = null, double size = 21)
        {
            return V(T(name, 12, U.Muted), Gap(3), Live(value, size, ink ?? U.Ink, true));
        }

        UIElement Line(string name, Func<string> value, Brush ink = null, double height = 27)
        {
            var val = Live(value, 13, ink ?? U.Ink, true);
            val.MaxWidth = 240;
            val.SetBinding(
                FrameworkElement.ToolTipProperty,
                new System.Windows.Data.Binding("Text") { Source = val }
            );
            var row = Pair(T(name, 13, U.Muted), val);
            row.MinHeight = height;
            return row;
        }

        UIElement Units(Module m, double height = 6)
        {
            var meter = new Meter(() => new[] { N.Metric(m) }, Hue(m), U.Inset, height);
            Bind(meter.InvalidateVisual);
            return meter;
        }

        FrameworkElement Bars(Func<double[]> values, Brush ink, double height)
        {
            var meter = new Meter(values, ink, U.Inset, height, true);
            Bind(meter.InvalidateVisual);
            return meter;
        }

        public FrameworkElement Gauge(Module m, double size, bool label = true)
        {
            var dial = new Dial(U.Inset, Hue(m), () => N.Metric(m), size, Math.Max(2, size * .095));
            Bind(dial.InvalidateVisual);
            var grid = new Grid { Width = size, Height = size };
            grid.Children.Add(dial);
            if (label)
            {
                var value = Live(() => N.Value(m), size * .205, U.Ink, true);
                value.HorizontalAlignment = HorizontalAlignment.Center;
                grid.Children.Add(value);
            }
            return grid;
        }

        Plot Chart(
            Trace[] traces,
            double height,
            double max,
            Func<double, string> format,
            bool axis = true,
            int seconds = 0
        )
        {
            var chart = new Plot(U, S.History, traces, height, max, format, axis, seconds);
            Bind(chart.InvalidateVisual);
            return chart;
        }

        Trace[] Series(Module m)
        {
            if (m == Module.Network)
                return new[]
                {
                    new Trace("Down", Hue(m), s => s.Down),
                    new Trace("Up", Hue(Module.Cpu), s => s.Up),
                };
            if (m == Module.Storage)
                return new[]
                {
                    new Trace("Read", Hue(m), s => s.Read),
                    new Trace("Write", Hue(Module.Gpu), s => s.Write),
                };
            if (m == Module.Sensors)
                return new[]
                {
                    new Trace("CPU", Hue(m), s => s.CpuTemp),
                    new Trace("GPU", Hue(Module.Gpu), s => s.GpuTemp),
                };
            return new[] { new Trace(Catalog.Tag(m), Hue(m), s => s.Metric(m)) };
        }

        Plot PlotFor(Module m, double h, bool axis = true, int seconds = 0)
        {
            bool speed = m == Module.Network || m == Module.Storage;
            double max =
                speed || m == Module.Bluetooth ? 0
                : m == Module.Sensors ? 120
                : 100;
            Func<double, string> format = Fmt.Pc;
            if (speed)
                format = Fmt.Speed;
            if (m == Module.Sensors)
                format = Fmt.C;
            if (m == Module.Bluetooth)
                format = v => Fmt.Num(v);
            var chart = Chart(Series(m), h, max, format, axis, seconds);
            if (m == Module.Sensors && axis)
                chart.Alarm = P.Threshold;
            return chart;
        }

        UIElement Tab(string label, bool active, Action action)
        {
            var b = U.Button(
                T(label, 12, active ? U.Ink : U.Muted, true),
                action,
                active ? U.Surface : Brushes.Transparent,
                label,
                11,
                5,
                5
            );
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            return b;
        }

        public UIElement RangeSelect()
        {
            var row = H();
            foreach (int sec in new[] { 60, 600, 3600 })
            {
                int value = sec;
                row.Children.Add(
                    Tab(
                        sec == 60 ? "1 min"
                            : sec == 600 ? "10 min"
                            : "1 hour",
                        P.Range == sec,
                        () =>
                        {
                            P.Range = value;
                            S.Changed();
                        }
                    )
                );
            }
            return U.Box(row, U.Inset, 8, 3);
        }

        UIElement Label(Module m, string name = null)
        {
            return H(Icon(m), Space(8), T(name ?? Catalog.Name(m), 14, U.Ink, true));
        }

        UIElement Link(Module m, UIElement child)
        {
            var b = U.Button(child, () => S.Open(m), Brushes.Transparent, Catalog.Name(m), 0, 0);
            return b;
        }

        UIElement SummaryCard(Module m, Func<string> sub)
        {
            var card = V(
                Pair(Label(m), Design.Icon("Next", U.Faint, 14)),
                Gap(9),
                Pair(Live(() => N.Value(m), 29, U.Ink, true), Gauge(m, 39, false)),
                Gap(6),
                PlotFor(m, 47, false),
                Gap(8),
                Live(sub, 12, U.Muted)
            );
            return U.Box(
                U.Button(card, () => S.Open(m), U.Surface, Catalog.Name(m), 16, 14, 12),
                U.Surface,
                13,
                0,
                true
            );
        }

        UIElement TrafficValues(Module m)
        {
            bool net = m == Module.Network;
            return Col(
                12,
                Stat(net ? "↓  Download" : "Read", () => Fmt.Speed(net ? N.Down : N.Read), Hue(m), 17),
                Stat(
                    net ? "↑  Upload" : "Write",
                    () => Fmt.Speed(net ? N.Up : N.Write),
                    Hue(net ? Module.Cpu : Module.Gpu),
                    17
                )
            );
        }

        UIElement StatusValue(string title, Func<string> get, Brush ink)
        {
            return H(Key(title, ink), Space(7), Live(get, 14, U.Ink, true));
        }

        UIElement ThermalSummary()
        {
            var plot = PlotFor(Module.Sensors, 142);
            return Card(
                V(
                    Pair(
                        Link(Module.Sensors, Label(Module.Sensors, "Temperature")),
                        H(
                            StatusValue("CPU", () => Fmt.C(N.CpuTemp), Hue(Module.Sensors)),
                            Space(15),
                            StatusValue("GPU", () => Fmt.C(N.GpuTemp), Hue(Module.Gpu))
                        )
                    ),
                    Gap(14),
                    plot
                )
            );
        }

        Button LogButton()
        {
            return U.Button(
                S.Log.Recording ? "Pause logging"
                    : S.Log.PathName == null ? "Start logging"
                    : "Resume logging",
                S.ToggleLog,
                !S.Log.Recording
            );
        }

        UIElement FanSummary()
        {
            var actions = S.CanControl
                ? ModePair(true)
                : U.Button("View sensors", () => S.Open(Module.Sensors));
            return Card(
                V(
                    Link(Module.Sensors, Label(Module.Sensors, S.HasLegion() ? "Cooling" : "Power")),
                    Gap(11),
                    S.HasLegion()
                        ? Line("Fans", () => N.FanText)
                        : Line("Battery", () => Fmt.Pc(N.Battery)),
                    Line(
                        "Plan",
                        () => N.Plan == Plan.Other ? Fmt.Shorten(N.PowerName, 22) : N.Plan.ToString()
                    ),
                    Line("Source", () => N.Supply),
                    Gap(13),
                    actions
                )
            );
        }

        UIElement Dashboard()
        {
            var row1 = Col(
                14,
                SummaryCard(
                    Module.Cpu,
                    () => Fmt.C(N.CpuTemp) + "   ·   " + Fmt.Unit(N.ClockMHz / 1000, " GHz", "0.00")
                ),
                SummaryCard(Module.Gpu, () => Fmt.C(N.GpuTemp) + "   ·   " + Fmt.Unit(N.GpuWatts, " W")),
                SummaryCard(Module.Memory, () => Fmt.Bytes(N.Ram) + " of " + Fmt.Bytes(N.RamMax))
            );
            var thermal = new Grid();
            thermal.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) }
            );
            thermal.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }
            );
            var cool = FanSummary() as FrameworkElement;
            cool.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(cool, 1);
            var temp = ThermalSummary() as FrameworkElement;
            temp.Margin = new Thickness(0, 0, 4, 0);
            thermal.Children.Add(temp);
            thermal.Children.Add(cool);
            var net = Card(
                V(
                    Link(Module.Network, Label(Module.Network)),
                    Gap(12),
                    TrafficValues(Module.Network),
                    Gap(11),
                    PlotFor(Module.Network, 52, false)
                )
            );
            var disk = Card(
                V(
                    Pair(
                        Link(Module.Storage, Label(Module.Storage)),
                        Live(() => Fmt.Pc(N.DiskPc), 14, Hue(Module.Storage), true)
                    ),
                    Gap(13),
                    Units(Module.Storage, 7),
                    Gap(8),
                    Live(
                        () => Fmt.Bytes(N.DiskMax - N.Disk) + " free of " + Fmt.Bytes(N.DiskMax),
                        12,
                        U.Muted
                    ),
                    Gap(12),
                    TrafficValues(Module.Storage)
                )
            );
            var logs = Card(
                V(
                    Pair(
                        Link(Module.Sessions, Label(Module.Sessions, "Recording")),
                        Live(
                            () => S.Log.Recording ? "Live" : "Off",
                            12,
                            S.Log.Recording ? U.Good : U.Muted,
                            true
                        )
                    ),
                    Gap(10),
                    Line("Samples", () => S.Log.Stats.Total.ToString("N0")),
                    Line("CPU peak", () => Fmt.C(S.Log.Stats.Cpu.Peak)),
                    Gap(10),
                    LogButton()
                )
            );
            return V(row1, Gap(14), thermal, Gap(14), Col(14, net, disk, logs));
        }
    }
}
