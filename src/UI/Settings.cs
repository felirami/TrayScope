using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace TrayScope
{
    internal sealed partial class View
    {
        UIElement SmallSwitch(bool on, string title, Action toggle)
        {
            var ball = U.Dot(on ? U.Surface : U.Muted, 14);
            ball.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            var track = U.Box(ball, on ? U.Accent : U.Line, 12, 3);
            track.Width = 36;
            var b = U.Button(track, toggle, Brushes.Transparent, title + (on ? ", on" : ", off"), 4, 3);
            b.ToolTip = title;
            return b;
        }

        UIElement Switch(string title, string info, bool on, Action toggle)
        {
            var cell = Pair(
                V(T(title, 13, U.Ink, true), Gap(2), U.Note(info)),
                SmallSwitch(
                    on,
                    title,
                    () =>
                    {
                        toggle();
                        S.Changed();
                    }
                )
            );
            cell.Margin = new Thickness(0, 5, 0, 5);
            return cell;
        }

        UIElement Setting(string label, UIElement control)
        {
            var row = Pair(T(label, 13, U.Ink, true), control);
            row.MinHeight = 42;
            row.Margin = new Thickness(0, 3, 0, 3);
            return row;
        }

        UIElement Select(string[] values, int selected, Action<int> choose)
        {
            var panel = H();
            for (int i = 0; i < values.Length; i++)
            {
                int idx = i;
                panel.Children.Add(
                    Tab(
                        values[i],
                        selected == i,
                        () =>
                        {
                            choose(idx);
                            S.Changed();
                        }
                    )
                );
            }
            return U.Box(panel, U.Inset, 8, 3);
        }

        UIElement Stepper(string text, Action down, Action up)
        {
            var t = T(text, 13, U.Ink, true);
            t.MinWidth = 49;
            t.TextAlignment = TextAlignment.Center;
            return H(U.IconButton("Minus", "Decrease", down), t, U.IconButton("Plus", "Increase", up));
        }

        UIElement General()
        {
            int[] times = { 1, 2, 5, 10 };
            return V(
                Card(
                    V(
                        Section("Appearance and sampling"),
                        U.Sep(),
                        Setting(
                            "Color scheme",
                            Select(
                                new[] { "System", "Light", "Dark" },
                                (int)P.Theme,
                                i => P.Theme = (Theme)i
                            )
                        ),
                        Setting(
                            "Refresh interval",
                            Select(
                                new[] { "1 s", "2 s", "5 s", "10 s" },
                                Array.IndexOf(times, P.Interval),
                                i => P.Interval = times[i]
                            )
                        ),
                        Switch(
                            "Open in the tray",
                            "Hide the dashboard at launch. Click a tray icon to see its module.",
                            P.StartSmall,
                            () => P.StartSmall = !P.StartSmall
                        ),
                        Switch(
                            "Always on top",
                            "Keep the floating strip above other windows.",
                            P.StripOnTop,
                            () => P.StripOnTop = !P.StripOnTop
                        )
                    )
                ),
                Gap(14),
                Card(
                    V(
                        Section("Sensors and activity"),
                        U.Sep(),
                        Switch(
                            "Graphics",
                            "Query NVIDIA or Windows counters. GPU polling can draw extra power.",
                            P.Gpu,
                            () => P.Gpu = !P.Gpu
                        ),
                        Switch(
                            "CPU temperatures",
                            "Pause all CPU temperature polling by switching this off.",
                            P.Sensors,
                            () => P.Sensors = !P.Sensors
                        ),
                        Setting(
                            "Built-in CPU reader",
                            U.Button(
                                P.NativeCpu == true && P.Sensors ? "Configure" : "Enable readings",
                                S.ChooseCpu
                            )
                        ),
                        Setting(
                            "Display and graph",
                            Select(
                                new[] { "Package / die", "Hottest core" },
                                P.PreferCore ? 1 : 0,
                                i => P.PreferCore = i == 1
                            )
                        ),
                        U.Note(
                            "Both readings are logged when available. The display uses the available reading if your first choice is missing."
                        ),
                        U.Sep(),
                        Switch(
                            "Top processes",
                            "Rank local CPU time and working set. Names stay out of CSV files.",
                            P.Processes,
                            () => P.Processes = !P.Processes
                        ),
                        Switch(
                            "Bluetooth inventory",
                            "Read Windows device and battery properties every 45 seconds.",
                            P.Bluetooth,
                            () => P.Bluetooth = !P.Bluetooth
                        )
                    )
                ),
                Gap(14),
                Card(
                    V(
                        Section("Sessions and alerts"),
                        U.Sep(),
                        Switch(
                            "Log on launch",
                            "Start a local CSV each time TrayScope opens.",
                            P.Logging,
                            () => P.Logging = !P.Logging
                        ),
                        Switch(
                            "CPU warning",
                            "Warn on the warmer CPU reading, at most once per minute.",
                            P.Alert,
                            () => P.Alert = !P.Alert
                        ),
                        Setting(
                            "Warning threshold",
                            Stepper(
                                P.Threshold + "°C",
                                () =>
                                {
                                    P.Threshold = Math.Max(60, P.Threshold - 1);
                                    S.Changed();
                                },
                                () =>
                                {
                                    P.Threshold = Math.Min(105, P.Threshold + 1);
                                    S.Changed();
                                }
                            )
                        ),
                        S.HasLegion()
                            ? Switch(
                                "Fan speed warnings",
                                "Notify when maximum mode drops out or reported RPM stays below 5,100.",
                                P.FanAlerts,
                                () => P.FanAlerts = !P.FanAlerts
                            )
                            : null,
                        S.HasLegion()
                            ? Switch(
                                "Ctrl + Alt + F9",
                                "Switch between the two Lenovo plans and keep your current fan choice.",
                                P.Hotkey,
                                () => P.Hotkey = !P.Hotkey
                            )
                            : null,
                        U.Sep(),
                        H(
                            U.Button("Show session folder", S.OpenFolder),
                            Space(8),
                            U.Button(
                                "Review a CSV",
                                () =>
                                {
                                    S.Open(Module.Sessions);
                                    S.Import();
                                }
                            )
                        )
                    )
                )
            );
        }

        static FrameworkElement Slot(UIElement child, double width)
        {
            var box = new Border
            {
                Width = width,
                Child = child,
                VerticalAlignment = VerticalAlignment.Center,
            };
            return box;
        }

        void Move(Tile tile, int delta)
        {
            int old = P.Tiles.IndexOf(tile),
                next = old + delta;
            if (next < 0 || next >= P.Tiles.Count)
                return;
            P.Tiles.RemoveAt(old);
            P.Tiles.Insert(next, tile);
            S.Changed();
        }

        UIElement TileLine(Tile tile)
        {
            Module m = tile.Module;
            var color = U.Button(
                U.Dot(Hue(m), 16),
                () =>
                {
                    int next = (Array.IndexOf(Catalog.Palette, tile.Color) + 1) % Catalog.Palette.Length;
                    tile.Color = Catalog.Palette[next];
                    S.Changed();
                },
                U.Inset,
                "Cycle " + Catalog.Name(m) + " color",
                7,
                7,
                16
            );
            color.ToolTip = "Cycle accent color";
            var style = U.Button(
                tile.Shape + "  ›",
                () =>
                {
                    tile.Shape = (Shape)(((int)tile.Shape + 1) % 5);
                    S.Changed();
                }
            );
            style.ToolTip = "Cycle through number, line, bars, ring and dot";
            var order = H(
                U.IconButton("Up", "Move " + Catalog.Name(m) + " earlier", () => Move(tile, -1)),
                U.IconButton("Down", "Move " + Catalog.Name(m) + " later", () => Move(tile, 1))
            );
            UIElement reading = tile.CanSwitch
                ? (UIElement)
                    U.Button(
                        tile.Reading + "  ›",
                        () =>
                        {
                            tile.Alternate = !tile.Alternate;
                            S.Changed();
                        }
                    )
                : T(tile.Reading, 12, U.Muted);
            var right = H(
                Slot(
                    SmallSwitch(
                        tile.Tray,
                        "Tray icon for " + Catalog.Name(m),
                        () =>
                        {
                            tile.Tray = !tile.Tray;
                            S.Changed();
                        }
                    ),
                    58
                ),
                Slot(
                    SmallSwitch(
                        tile.Strip,
                        "Strip widget for " + Catalog.Name(m),
                        () =>
                        {
                            tile.Strip = !tile.Strip;
                            if (!P.Tiles.Any(t => t.Strip))
                                P.ShowStrip = false;
                            S.Changed();
                        }
                    ),
                    58
                ),
                Slot(reading, 95),
                Space(12),
                Slot(style, 103),
                Space(15),
                Slot(color, 49),
                Slot(order, 69)
            );
            var label = H(Icon(m, 16), Space(9), T(Catalog.Name(m), 13, U.Ink, true));
            var line = Pair(label, right);
            line.MinHeight = 43;
            return line;
        }

        UIElement WidgetSettings()
        {
            var list = V(
                Pair(
                    T("Module", 12, U.Muted, true),
                    H(
                        Slot(U.Caption("Tray"), 58),
                        Slot(U.Caption("Strip"), 58),
                        Slot(U.Caption("Reading"), 107),
                        Slot(U.Caption("Style"), 118),
                        Slot(U.Caption("Tint"), 49),
                        Slot(U.Caption("Order"), 69)
                    )
                ),
                U.Sep(6)
            );
            foreach (var tile in P.Tiles)
                list.Children.Add(TileLine(tile));
            return V(
                Card(
                    V(
                        Pair(
                            Section("Floating strip"),
                            U.Button(P.ShowStrip ? "Hide strip" : "Show strip", S.ToggleStrip, true)
                        ),
                        Gap(9),
                        H(
                            U.Button(
                                "Everyday",
                                () =>
                                {
                                    P.SetLayout("Everyday");
                                    S.Changed();
                                }
                            ),
                            Space(6),
                            U.Button(
                                "Gaming",
                                () =>
                                {
                                    P.SetLayout("Gaming");
                                    S.Changed();
                                }
                            ),
                            Space(6),
                            U.Button(
                                "Minimal",
                                () =>
                                {
                                    P.SetLayout("Minimal");
                                    S.Changed();
                                }
                            ),
                            Space(14),
                            Select(
                                new[] { "Compact", "Detailed" },
                                P.Detailed ? 1 : 0,
                                i => P.Detailed = i == 1
                            )
                        ),
                        Gap(9),
                        U.Note(
                            "Presets replace the widget layout. Drag the strip by its grip. Click a widget to inspect it, then pin the panel to keep it open."
                        )
                    )
                ),
                Gap(14),
                Card(list),
                Gap(12),
                U.Note(
                    "Click a reading, style or tint to cycle it. Windows manages tray order. Fan numbers in the tray use thousands of RPM."
                ),
                Gap(12),
                H(
                    U.Button(
                        "Reset widgets",
                        () =>
                        {
                            P.Tiles = Catalog.Widgets.Select(m => new Tile(m)).ToList();
                            P.StripX = P.StripY = double.NaN;
                            S.Changed();
                        }
                    )
                )
            );
        }

        static string City(TimeZoneInfo zone)
        {
            string label = zone.DisplayName;
            int end = label.IndexOf(") ", StringComparison.Ordinal);
            if (end > 0)
                label = label.Substring(end + 2);
            return zone.Id == "UTC" ? "UTC" : label.Split(',')[0];
        }

        UIElement Clocks()
        {
            var stack = V();
            var zones = new List<TimeZoneInfo> { TimeZoneInfo.Local };
            foreach (var id in P.Zones)
                try
                {
                    zones.Add(TimeZoneInfo.FindSystemTimeZoneById(id));
                }
                catch (TimeZoneNotFoundException) { }
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i];
                var title = i == 0 ? "Local time" : City(z);
                Func<DateTimeOffset> time = () => TimeZoneInfo.ConvertTime(DateTimeOffset.Now, z);
                stack.Children.Add(
                    Pair(
                        V(
                            T(title, 13, U.Ink, true),
                            Live(() => time().ToString("ddd, MMM d   ·   zzz", Fmt.Inv), 11.5, U.Muted)
                        ),
                        Live(() => time().ToString("HH:mm", Fmt.Inv), 20, U.Ink, true)
                    )
                );
                if (i < zones.Count - 1)
                    stack.Children.Add(U.Sep(10));
            }
            return stack;
        }

        UIElement Calendar()
        {
            var current = DateTime.Today;
            var first = new DateTime(current.Year, current.Month, 1).AddMonths(S.Month);
            var days = new UniformGrid { Columns = 7 };
            foreach (string name in new[] { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" })
            {
                var label = U.Caption(name);
                label.TextAlignment = TextAlignment.Center;
                days.Children.Add(label);
            }
            var start = first.AddDays(-((6 + (int)first.DayOfWeek) % 7));
            for (int i = 0; i < 42; i++)
            {
                var day = start.AddDays(i);
                bool today = day == current;
                var label = T(
                    day.Day.ToString(),
                    12.5,
                    today ? U.Accent
                        : day.Month == first.Month ? U.Ink
                        : U.Faint,
                    today
                );
                label.TextAlignment = TextAlignment.Center;
                var box = U.Box(label, today ? U.Soft : Brushes.Transparent, 7, 0);
                box.Height = 32;
                if (day.Month != first.Month)
                    box.Opacity = .6;
                days.Children.Add(box);
            }
            return V(
                Pair(
                    T(first.ToString("MMMM yyyy", Fmt.Inv), 15, U.Ink, true),
                    H(
                        U.IconButton(
                            "Back",
                            "Previous month",
                            () =>
                            {
                                S.Month = Math.Max(-120, S.Month - 1);
                                S.Rebuild();
                            }
                        ),
                        U.IconButton(
                            "Next",
                            "Next month",
                            () =>
                            {
                                S.Month = Math.Min(120, S.Month + 1);
                                S.Rebuild();
                            }
                        )
                    )
                ),
                Gap(14),
                days,
                Gap(8),
                U.Button(
                    "Today",
                    () =>
                    {
                        S.Month = 0;
                        S.Rebuild();
                    }
                )
            );
        }

        UIElement ZoneSettings()
        {
            var list = V(Section("World clocks", "Up to six additional zones"), U.Sep());
            foreach (string zone in P.Zones)
            {
                string id = zone;
                list.Children.Add(
                    Setting(
                        id,
                        U.IconButton(
                            "Close",
                            "Remove " + id,
                            () =>
                            {
                                P.Zones.Remove(id);
                                S.Changed();
                            }
                        )
                    )
                );
            }
            if (P.Zones.Count < 6)
            {
                var select = new ComboBox
                {
                    MinHeight = 33,
                    ItemsSource = TimeZoneInfo
                        .GetSystemTimeZones()
                        .Where(z => !P.Zones.Contains(z.Id))
                        .ToList(),
                    DisplayMemberPath = "DisplayName",
                    SelectedIndex = 0,
                    FontFamily = Design.Typeface,
                    FontSize = 13,
                    VerticalContentAlignment = VerticalAlignment.Center,
                };
                list.Children.Add(U.Sep());
                list.Children.Add(
                    Pair(
                        select,
                        H(
                            Space(10),
                            U.Button(
                                "Add zone",
                                () =>
                                {
                                    var z = select.SelectedItem as TimeZoneInfo;
                                    if (z != null)
                                    {
                                        P.Zones.Add(z.Id);
                                        S.Changed();
                                    }
                                },
                                true
                            )
                        )
                    )
                );
            }
            list.Children.Add(Gap(14));
            list.Children.Add(U.Button("Open clock", () => S.Open(Module.Clock)));
            return Card(list);
        }

        UIElement SettingsPage()
        {
            var nav = H();
            foreach (string name in new[] { "Widgets", "General", "Clocks", "About" })
            {
                string tab = name;
                nav.Children.Add(
                    Tab(
                        tab,
                        S.SettingsTab == tab,
                        () =>
                        {
                            S.SettingsTab = tab;
                            S.Rebuild();
                        }
                    )
                );
            }
            UIElement content;
            switch (S.SettingsTab)
            {
                case "General":
                    content = General();
                    break;
                case "Clocks":
                    content = ZoneSettings();
                    break;
                case "About":
                    content = Card(
                        V(
                            H(
                                Design.Logo(44),
                                Space(12),
                                V(
                                    T("TrayScope", 19, U.Ink, true),
                                    T("Version " + Catalog.Version + "   ·   MIT License", 12, U.Muted)
                                )
                            ),
                            U.Sep(17),
                            U.Note(
                                "Independent Windows system monitor inspired by Stats for macOS. Measurements stay on this PC. The optional CPU reader uses the bundled BlackSharp libraries and signed HAWK driver."
                            ),
                            Gap(15),
                            Line("Sensor source", () => N.TempSource == "" ? Fmt.Missing : N.TempSource),
                            Line("Graphics", () => N.GpuSource == "" ? Fmt.Missing : N.GpuSource),
                            Line(
                                "Legion controls",
                                () =>
                                    S.CanControl ? "Available"
                                    : S.HasLegion() ? "Administrator access needed"
                                    : "Unsupported"
                            ),
                            Line(
                                "Global shortcut",
                                () =>
                                    S.HotkeyActive ? "Ctrl + Alt + F9"
                                    : P.Hotkey ? "Unavailable"
                                    : "Off"
                            ),
                            Line("Reader status", () => S.Fault == "" ? "Ready" : S.Fault),
                            U.Sep(16),
                            U.Note(
                                "github.com/felirami/TrayScope   ·   Inspired by github.com/exelban/stats"
                            ),
                            Gap(14),
                            H(
                                U.Button("Open-source licenses", () => SensorChoice.Notices(U)),
                                Space(9),
                                U.Button("Exit TrayScope", S.Exit)
                            )
                        )
                    );
                    break;
                default:
                    content = WidgetSettings();
                    break;
            }
            return V(H(U.Box(nav, U.Inset, 8, 3)), Gap(15), content);
        }

        UIElement PlanCard(Plan plan)
        {
            Func<PlanStats> stats = () => plan == Plan.Balanced ? S.Viewed.Balanced : S.Viewed.Performance;
            var hue = plan == Plan.Balanced ? Hue(Module.Network) : Hue(Module.Gpu);
            return Card(
                V(
                    Pair(
                        H(U.Dot(hue, 9), Space(8), T(plan.ToString(), 16, U.Ink, true)),
                        Live(() => stats().Count.ToString("N0") + " samples", 12, U.Muted)
                    ),
                    Gap(17),
                    Col(
                        7,
                        Stat("CPU average", () => Fmt.C(stats().Cpu.Mean), hue, 24),
                        Stat("GPU average", () => Fmt.C(stats().Gpu.Mean), hue, 24)
                    ),
                    U.Sep(13),
                    Line("CPU peak", () => Fmt.C(stats().Cpu.Peak)),
                    Line("CPU 95th percentile", () => Fmt.C(stats().Cpu.P95)),
                    Line("GPU peak", () => Fmt.C(stats().Gpu.Peak)),
                    Line("Average CPU load", () => Fmt.Pc(stats().CpuLoad.Mean)),
                    Line("Average GPU load", () => Fmt.Pc(stats().Load.Mean)),
                    Line("Average GPU power", () => Fmt.Unit(stats().Watts.Mean, " W"))
                )
            );
        }

        UIElement SessionsPage()
        {
            Func<SessionStats> source = () => S.Saved ?? S.Log.Stats;
            var buttons = H(
                U.Button("New session", S.StartLog, true),
                Space(7),
                LogButton(),
                Space(7),
                U.Button(S.Importing ? "Reading…" : "Open CSV", S.Import),
                Space(7),
                U.Button("Show logs", S.OpenFolder)
            );
            var feedback = Live(() => S.Viewed.Insight(), 13, U.Ink, true);
            feedback.TextWrapping = TextWrapping.Wrap;
            var chart = new SessionPlot(S, U);
            Bind(chart.InvalidateVisual);
            var current = Live(
                () =>
                    S.Saved != null ? "Reviewing  " + S.SavedName
                    : S.Log.PathName == null ? "Start logging to record a comparison."
                    : System.IO.Path.GetFileName(S.Log.PathName),
                12.5,
                U.Muted
            );
            return V(
                Card(
                    V(
                        buttons,
                        Gap(11),
                        S.Saved != null
                            ? Pair(
                                current,
                                U.Button(
                                    "Back to live",
                                    () =>
                                    {
                                        S.Saved = null;
                                        S.Rebuild();
                                    }
                                )
                            )
                            : (UIElement)current,
                        U.Sep(12),
                        Col(
                            10,
                            Stat("All samples", () => source().Total.ToString("N0")),
                            Stat(
                                "CPU avg / peak",
                                () => Fmt.C(source().Cpu.Mean) + " / " + Fmt.C(source().Cpu.Peak),
                                null,
                                16
                            ),
                            Stat(
                                "GPU avg / peak",
                                () => Fmt.C(source().Gpu.Mean) + " / " + Fmt.C(source().Gpu.Peak),
                                null,
                                16
                            ),
                            Stat("Hot samples", () => source().Warnings.ToString("N0"))
                        )
                    )
                ),
                Gap(16),
                Pair(
                    V(Section("Max fans · AC power"), Live(() => S.Viewed.CpuBasis, 12, U.Muted)),
                    Select(
                        new[] { "All loads", "GPU ≥ 50%" },
                        S.LoadedOnly ? 1 : 0,
                        i => S.LoadedOnly = i == 1
                    )
                ),
                Gap(10),
                Col(14, PlanCard(Plan.Balanced), PlanCard(Plan.Performance)),
                Gap(13),
                Card(
                    V(
                        feedback,
                        Gap(6),
                        U.Note(
                            "Both plans use Custom firmware. Only rows with maximum fans enabled, both fans at 5,100+ RPM and both temperatures available enter this table. Keep the game scene and frame cap the same."
                        )
                    )
                ),
                Gap(14),
                Card(
                    V(
                        Pair(
                            Section("Session history"),
                            H(Key("CPU", Hue(Module.Sensors)), Space(14), Key("GPU", Hue(Module.Gpu)))
                        ),
                        Gap(9),
                        chart,
                        Gap(3),
                        H(
                            Key("Balanced", Hue(Module.Network)),
                            Space(14),
                            Key("Performance", Hue(Module.Gpu)),
                            Space(14),
                            Key("Other or mixed", U.Muted)
                        ),
                        Gap(6),
                        U.Note(
                            "Horizontal spacing follows recorded samples. Long sessions show peaks for each group of samples. Pauses leave no rows."
                        )
                    )
                ),
                Gap(14),
                S.HasLegion() ? Card(V(Section("Live controls"), Gap(8), Controls(true))) : null
            );
        }
    }
}
