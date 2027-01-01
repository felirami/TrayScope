using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace TrayScope
{
    internal sealed partial class View
    {
        public UIElement Sidebar(Module selected)
        {
            var rail = new DockPanel();
            var brand = H(Design.Logo(30), Space(9), T("TrayScope", 18, U.Ink, true));
            brand.Margin = new Thickness(10, 6, 0, 20);
            DockPanel.SetDock(brand, Dock.Top);
            rail.Children.Add(brand);
            var bottom = V(
                U.Sep(10),
                H(
                    U.IconButton("Preferences", "Settings", () => S.Open(Module.Preferences)),
                    Space(4),
                    U.Button(
                        T("Exit", 12, U.Muted, true),
                        S.Exit,
                        Brushes.Transparent,
                        "Exit TrayScope",
                        9,
                        6
                    ),
                    Space(4),
                    U.IconButton("Strip", "Show or hide floating strip", S.ToggleStrip)
                )
            );
            DockPanel.SetDock(bottom, Dock.Bottom);
            rail.Children.Add(bottom);
            var pages = V();
            foreach (var item in Catalog.All)
            {
                Module m = item;
                if (m == Module.Preferences)
                    continue;
                if (m == Module.Cpu || m == Module.Sessions)
                    pages.Children.Add(U.Sep(10));
                bool active = selected == m;
                Brush color = active ? U.Accent : U.Ink;
                var label = H(
                    Design.Icon(m.ToString(), active ? U.Accent : U.Muted, 16),
                    Space(9),
                    T(Catalog.Name(m), 13, color, active)
                );
                var value = Live(
                    () =>
                        m == Module.Sessions ? (S.Log.Recording ? "REC" : "")
                        : m == Module.Overview ? ""
                        : m == Module.Network ? TinySpeed(N.Down)
                        : m == Module.Bluetooth && !P.Bluetooth ? ""
                        : N.Value(m),
                    11.5,
                    active ? U.Accent : U.Muted
                );
                var control = U.Button(
                    Pair(label, value),
                    () => S.Open(m),
                    active ? U.Soft : Brushes.Transparent,
                    Catalog.Name(m),
                    10,
                    8
                );
                control.Margin = new Thickness(0, 1, 0, 1);
                pages.Children.Add(control);
            }
            rail.Children.Add(
                new ScrollViewer
                {
                    Content = pages,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Focusable = false,
                }
            );
            var box = U.Box(rail, U.Rail, 0, 12);
            box.Width = 195;
            box.BorderThickness = new Thickness(0, 0, 1, 0);
            box.BorderBrush = U.Line;
            return box;
        }

        static string TinySpeed(double speed)
        {
            if (!Fmt.Valid(speed))
                return Fmt.Missing;
            if (speed >= Fmt.GiB)
                return Fmt.Num(speed / Fmt.GiB) + "G";
            if (speed >= Fmt.MiB)
                return Fmt.Num(speed / Fmt.MiB) + "M";
            if (speed >= 1024)
                return Fmt.Num(speed / 1024, "0") + "K";
            return Fmt.Num(speed, "0") + "B";
        }

        public UIElement PageHeader(Module current)
        {
            var right = H();
            if (
                current != Module.Clock
                && current != Module.Sessions
                && current != Module.Bluetooth
                && current != Module.Preferences
            )
            {
                right.Children.Add(RangeSelect());
                right.Children.Add(Space(10));
            }
            right.Children.Add(
                U.Button(
                    H(
                        Design.Icon("Strip", P.ShowStrip ? U.Accent : U.Muted, 16),
                        Space(6),
                        T(P.ShowStrip ? "Hide strip" : "Show strip", 12, U.Ink, true)
                    ),
                    S.ToggleStrip,
                    P.ShowStrip ? U.Soft : U.Inset,
                    "Toggle floating widgets",
                    10,
                    8
                )
            );
            if (current != Module.Preferences)
            {
                right.Children.Add(Space(4));
                right.Children.Add(
                    U.IconButton("Preferences", "Settings", () => S.Open(Module.Preferences))
                );
            }
            var title = T(Catalog.Name(current), 24, U.Ink, true);
            return Pair(title, right);
        }

        public UIElement Footer()
        {
            var msg = Live(
                () =>
                    S.Working ? "Updating Lenovo controls…"
                    : S.Log.Error != null ? S.Log.Error
                    : S.Hot && P.Alert ? "CPU warning  ·  " + Fmt.C(N.AlertTemperature)
                    : !string.IsNullOrEmpty(S.Status) ? S.Status
                    : S.Fault != "" ? "Unavailable  ·  " + S.Fault
                    : "Updated "
                        + N.Time.ToString("HH:mm:ss", Fmt.Inv)
                        + "    ·    "
                        + P.Interval
                        + " s interval",
                12,
                U.Muted
            );
            var dot = U.Dot(U.Good);
            Bind(() =>
            {
                dot.Background = (S.Hot && P.Alert) || S.Log.Error != null ? U.Alert : U.Good;
                msg.Foreground = (S.Hot && P.Alert) || S.Log.Error != null ? U.Alert : U.Muted;
            });
            var left = new DockPanel();
            dot.Margin = new Thickness(0, 0, 7, 0);
            left.Children.Add(dot);
            left.Children.Add(msg);
            var status = Live(
                () =>
                    S.Log.Recording
                        ? "Recording   ·   " + S.Log.Stats.Total.ToString("N0") + " samples"
                        : "Logging off",
                12,
                U.Muted,
                true
            );
            Bind(() => status.Foreground = S.Log.Recording ? U.Good : U.Muted);
            return Pair(
                left,
                H(
                    U.Button(
                        status,
                        () => S.Open(Module.Sessions),
                        Brushes.Transparent,
                        "Review sessions",
                        7,
                        4
                    ),
                    Space(5),
                    U.IconButton("Folder", "Show sessions", S.OpenFolder)
                )
            );
        }

        UIElement CompactGraph(Module m)
        {
            var chart = PlotFor(m, 75, false, 60);
            return V(chart, Gap(2), Pair(T("60 seconds ago", 11, U.Faint), T("Now", 11, U.Faint)));
        }

        public UIElement FlyoutBody(Module m)
        {
            var body = V();
            if (m == Module.Clock)
                return V(Clocks(), U.Sep(12), Calendar());
            if (m == Module.Bluetooth)
                return V(
                    PeripheralRows(8),
                    U.Note("Last known levels from Windows. Paired devices can appear while offline.")
                );
            if (m == Module.Sensors)
            {
                var temps = Col(
                    8,
                    Stat("CPU", () => Fmt.C(N.CpuTemp), Hue(m), 24),
                    Stat("GPU", () => Fmt.C(N.GpuTemp), Hue(Module.Gpu), 24)
                );
                return V(
                    temps,
                    Gap(4),
                    Live(
                        () => N.TempSource != "" ? N.TempSource : "Open Sensors to set up CPU readings",
                        12,
                        U.Muted
                    ),
                    Gap(7),
                    CompactGraph(m),
                    U.Sep(10),
                    Controls(true),
                    Gap(8),
                    U.Button(
                        S.Log.Recording ? "Review current session" : "Open sessions",
                        () => S.Open(Module.Sessions)
                    )
                );
            }
            if (m == Module.Storage || m == Module.Network)
            {
                body.Children.Add(TrafficValues(m));
            }
            else
            {
                var side = V();
                if (m == Module.Cpu)
                {
                    side.Children.Add(Live(() => N.CpuName, 12, U.Muted, true));
                    side.Children.Add(Gap(4));
                    side.Children.Add(Line("Clock", () => Fmt.Unit(N.ClockMHz / 1000, " GHz", "0.00")));
                    side.Children.Add(Line("Temperature", () => Fmt.C(N.CpuTemp)));
                }
                else if (m == Module.Gpu)
                {
                    side.Children.Add(
                        Live(() => N.GpuName == "" ? "Graphics" : N.GpuName, 12, U.Muted, true)
                    );
                    side.Children.Add(Gap(4));
                    side.Children.Add(Line("VRAM", () => Fmt.Bytes(N.Vram)));
                    side.Children.Add(Line("Temperature", () => Fmt.C(N.GpuTemp)));
                }
                else if (m == Module.Memory)
                {
                    side.Children.Add(Line("Used", () => Fmt.Bytes(N.Ram)));
                    side.Children.Add(Line("Free", () => Fmt.Bytes(N.RamMax - N.Ram)));
                    side.Children.Add(Line("Physical", () => Fmt.Bytes(N.RamMax)));
                }
                else
                {
                    side.Children.Add(Line("Power", () => N.Supply));
                    side.Children.Add(Line("Remaining", () => Fmt.Unit(N.BatteryRemaining, " Wh")));
                    side.Children.Add(Line("Rate", () => Fmt.Unit(N.BatteryRate, " W")));
                }
                var top = new DockPanel();
                top.Children.Add(Gauge(m, 86));
                top.Children.Add(Space(19));
                top.Children.Add(side);
                body.Children.Add(top);
            }
            body.Children.Add(Gap(12));
            body.Children.Add(CompactGraph(m));
            body.Children.Add(U.Sep(11));
            switch (m)
            {
                case Module.Cpu:
                    body.Children.Add(CoreBars(45));
                    body.Children.Add(U.Sep(10));
                    body.Children.Add(Section("Top processes", "CPU"));
                    body.Children.Add(Gap(6));
                    body.Children.Add(TaskRows(false, 5));
                    break;
                case Module.Memory:
                    body.Children.Add(Units(m, 7));
                    body.Children.Add(Gap(5));
                    body.Children.Add(Line("Cache", () => Fmt.Bytes(N.Cache)));
                    body.Children.Add(
                        Line("Commit", () => Fmt.Bytes(N.Commit) + " / " + Fmt.Bytes(N.CommitMax))
                    );
                    body.Children.Add(U.Sep(9));
                    body.Children.Add(Section("Top processes", "RAM"));
                    body.Children.Add(Gap(6));
                    body.Children.Add(TaskRows(true, 5));
                    break;
                case Module.Gpu:
                    body.Children.Add(GpuDetail());
                    body.Children.Add(Gap(6));
                    body.Children.Add(Live(() => N.GpuSource, 12, U.Muted));
                    break;
                case Module.Network:
                    body.Children.Add(Line("Received", () => Fmt.Bytes(N.Received)));
                    body.Children.Add(Line("Sent", () => Fmt.Bytes(N.Sent)));
                    body.Children.Add(U.Sep());
                    body.Children.Add(AdapterRows(4));
                    break;
                case Module.Storage:
                    body.Children.Add(VolumeRows(6));
                    break;
                case Module.Battery:
                    body.Children.Add(BatteryDetail());
                    break;
            }
            return body;
        }

        double WidgetLimit(Tile tile)
        {
            switch (tile.Module)
            {
                case Module.Sensors:
                    return tile.Alternate ? 5400 : 110;
                case Module.Network:
                    return Math.Max(
                        1,
                        S.History.Skip(Math.Max(0, S.History.Count - 30))
                            .Select(tile.Metric)
                            .Where(Fmt.Valid)
                            .DefaultIfEmpty(1)
                            .Max()
                    );
                case Module.Bluetooth:
                    return 8;
                case Module.Clock:
                    return 60;
                default:
                    return 100;
            }
        }

        string TileValue(Tile tile)
        {
            if (tile.Module == Module.Network)
                return (tile.Alternate ? "↑ " : "↓ ") + TinySpeed(tile.Metric(N));
            if (!tile.Alternate)
                return N.Value(tile.Module);
            if (tile.Module == Module.Sensors)
                return Fmt.Num(tile.Metric(N), "0");
            return Fmt.Unit(tile.Metric(N), "°C", "0");
        }

        string TileExtra(Tile tile)
        {
            switch (tile.Module)
            {
                case Module.Cpu:
                    return tile.Alternate ? N.Value(tile.Module) : Fmt.Unit(N.CpuTemp, "°", "0");
                case Module.Gpu:
                    return tile.Alternate ? N.Value(tile.Module) : Fmt.Unit(N.GpuTemp, "°", "0");
                case Module.Network:
                    return (tile.Alternate ? "↓ " : "↑ ") + TinySpeed(tile.Alternate ? N.Down : N.Up);
                case Module.Sensors:
                    return tile.Alternate ? "RPM" : Fmt.Unit(N.GpuTemp, "°", "0");
                case Module.Memory:
                    return Fmt.Unit(N.Ram / Fmt.GiB, "G");
                case Module.Battery:
                    return N.Ac ? "AC" : "DC";
                case Module.Storage:
                    return Fmt.Unit((N.DiskMax - N.Disk) / Fmt.GiB, "G", "0");
                default:
                    return "";
            }
        }

        public UIElement Widget(Tile tile)
        {
            var m = tile.Module;
            Brush hue = Hue(m);
            UIElement glyph;
            if (tile.Shape == Shape.Ring)
            {
                var dial = new Dial(U.Line, hue, () => 100 * tile.Metric(N) / WidgetLimit(tile), 20, 3);
                Bind(dial.InvalidateVisual);
                glyph = dial;
            }
            else if (tile.Shape == Shape.Line)
            {
                var graph =
                    m == Module.Network
                        ? PlotFor(m, 21, false, 60)
                        : Chart(
                            new[] { new Trace(Catalog.Tag(m), hue, tile.Metric) },
                            21,
                            WidgetLimit(tile),
                            Fmt.Pc,
                            false,
                            60
                        );
                graph.Width = 44;
                glyph = graph;
            }
            else if (tile.Shape == Shape.Bars)
            {
                var bar = Bars(
                    () =>
                    {
                        if (m == Module.Cpu && !tile.Alternate && N.CoreLoad.Length > 0)
                            return N.CoreLoad;
                        var last = S
                            .History.Skip(Math.Max(0, S.History.Count - 10))
                            .Select(tile.Metric)
                            .ToArray();
                        if (m == Module.Sensors && tile.Alternate && N.FanA >= 0 && N.FanB >= 0)
                            return new[] { N.FanA / 54.0, N.FanB / 54.0 };
                        double peak = WidgetLimit(tile);
                        return last.Select(v => v * 100 / peak).ToArray();
                    },
                    hue,
                    19
                );
                bar.Width = m == Module.Sensors && tile.Alternate ? 15 : 40;
                glyph = bar;
            }
            else if (tile.Shape == Shape.Dot)
                glyph = U.Dot(hue, 8);
            else
                glyph = Icon(m, 16);
            string tag = m == Module.Sensors ? (tile.Alternate ? "Fan" : "Temp") : Catalog.Tag(m);
            if (m == Module.Network && P.Detailed)
                tag = "Net";
            var label = T(tag, 10.5, U.Muted, true);
            var value = Live(() => TileValue(tile), 12.5, U.Ink, true);
            var text = V(label, value);
            if (P.Detailed && m != Module.Bluetooth && m != Module.Clock)
            {
                var extra = Live(() => TileExtra(tile), 11, hue, true);
                text = V(
                    Pair(T(tag, 10.5, U.Muted, true), extra),
                    Live(() => TileValue(tile), 12.5, U.Ink, true)
                );
                text.Width = m == Module.Network ? 72 : 62;
            }
            else
                text.Width = m == Module.Network ? 58 : 43;
            if (P.Detailed && m == Module.Sensors && !tile.Alternate)
            {
                text = V(
                    Pair(
                        T("GPU", 10, U.Muted, true),
                        Live(() => Fmt.Unit(N.GpuTemp, "°", "0"), 11, Hue(Module.Gpu), true)
                    ),
                    Pair(
                        T("CPU", 10, U.Muted, true),
                        Live(() => Fmt.Unit(N.CpuTemp, "°", "0"), 11.5, hue, true)
                    )
                );
                text.Width = 55;
            }
            var button = U.Button(
                H(glyph, Space(7), text),
                () => S.Popup(m),
                Brushes.Transparent,
                Catalog.Name(m),
                7,
                4
            );
            button.ToolTip =
                m == Module.Sensors && tile.Alternate ? "Slower of the two fans in RPM"
                : m == Module.Sensors ? "CPU and GPU temperatures"
                : Catalog.Name(m) + "  ·  Click for details";
            return button;
        }
    }
}
