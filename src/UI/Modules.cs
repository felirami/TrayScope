using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrayScope
{
    internal sealed partial class View
    {
        UIElement TaskRows(bool memory, int limit)
        {
            if (!P.Processes)
                return U.Note("Enable process rankings in Settings → General.");
            var panel = V();
            for (int i = 0; i < limit; i++)
            {
                int k = i;
                Func<TaskUsage> get = () => (memory ? N.Large : N.Busy).ElementAtOrDefault(k);
                var name = Live(
                    () => get() == null ? (k == 0 ? "Waiting for samples…" : "") : get().Name,
                    12.5
                );
                var number = Live(
                    () =>
                        get() == null ? ""
                        : memory ? Fmt.Bytes(get().Ram)
                        : Fmt.Unit(get().Cpu, "%", "0.0"),
                    12.5,
                    U.Muted,
                    true
                );
                name.Margin = new Thickness(0, 0, 12, 0);
                var row = Pair(name, number);
                row.Height = 25;
                panel.Children.Add(row);
            }
            return panel;
        }

        UIElement Tasks(bool memory)
        {
            return Card(
                V(
                    Section("Top processes", memory ? "Working set" : "CPU time"),
                    U.Sep(),
                    TaskRows(memory, 7)
                )
            );
        }

        UIElement VolumeRows(int max)
        {
            var panel = V();
            int count = -1;
            Bind(() =>
            {
                int next = Math.Min(max, N.Volumes.Count);
                if (count == next && panel.Tag == N.Volumes)
                    return;
                count = next;
                panel.Tag = N.Volumes;
                panel.Children.Clear();
                if (count == 0)
                    panel.Children.Add(U.Note("No fixed volumes reported."));
                foreach (var volume in N.Volumes.Take(max))
                {
                    var v = volume;
                    panel.Children.Add(
                        Pair(
                            T(v.Name, 13, U.Ink, true),
                            T(Fmt.Bytes(v.Free) + " free of " + Fmt.Bytes(v.Size), 12, U.Muted)
                        )
                    );
                    panel.Children.Add(Gap(7));
                    panel.Children.Add(
                        new Meter(() => new[] { 100 * v.Used / v.Size }, Hue(Module.Storage), U.Inset, 6)
                    );
                    panel.Children.Add(Gap(13));
                }
            });
            return panel;
        }

        UIElement AdapterRows(int max)
        {
            var panel = V();
            Bind(() =>
            {
                panel.Children.Clear();
                if (N.Links.Count == 0)
                    panel.Children.Add(U.Note("No active network interfaces."));
                foreach (var link in N.Links.Take(max))
                {
                    panel.Children.Add(
                        Pair(
                            T(link.Name, 13, U.Ink, true),
                            T(Fmt.Unit(link.Capacity / 1000000, " Mbps"), 12, U.Muted)
                        )
                    );
                    panel.Children.Add(Gap(3));
                    panel.Children.Add(
                        T("↓  " + Fmt.Speed(link.Down) + "      ↑  " + Fmt.Speed(link.Up), 12, U.Muted)
                    );
                    panel.Children.Add(Gap(11));
                }
            });
            return panel;
        }

        UIElement PeripheralRows(int max)
        {
            if (!P.Bluetooth)
                return V(
                    U.Note("Show the local Windows Bluetooth device list and available battery estimates."),
                    Gap(14),
                    U.Button(
                        "Enable Bluetooth readings",
                        () =>
                        {
                            P.Bluetooth = true;
                            S.Changed();
                        },
                        true
                    )
                );
            var content = V();
            Bind(() =>
            {
                content.Children.Clear();
                if (!N.BluetoothKnown)
                    content.Children.Add(U.Note("Waiting for the Windows device list…"));
                else if (N.Devices.Count == 0)
                    content.Children.Add(U.Note("Windows has no matching Bluetooth devices to show."));
                foreach (var device in N.Devices.Take(max))
                {
                    var dev = device;
                    var name = T(dev.Name, 13, U.Ink, true);
                    name.Margin = new Thickness(0, 0, 6, 0);
                    content.Children.Add(
                        Pair(name, T(dev.Battery < 0 ? "No reading" : Fmt.Pc(dev.Battery), 13, U.Muted))
                    );
                    content.Children.Add(Gap(6));
                    if (dev.Battery >= 0)
                        content.Children.Add(
                            new Meter(
                                () => new[] { (double)dev.Battery },
                                Hue(Module.Bluetooth),
                                U.Inset,
                                5
                            )
                        );
                    content.Children.Add(Gap(13));
                }
            });
            return content;
        }

        UIElement CoreBars(double height)
        {
            var bars = Bars(() => N.CoreLoad, Hue(Module.Cpu), height);
            return V(
                Pair(
                    T("Logical processors", 12, U.Muted),
                    Live(
                        () => N.CoreLoad.Length == 0 ? "Collecting…" : N.CoreLoad.Length + " threads",
                        12,
                        U.Muted
                    )
                ),
                Gap(8),
                bars
            );
        }

        UIElement CoreHeat(int columns)
        {
            var panel = V();
            Bind(() =>
            {
                panel.Children.Clear();
                if (N.CoreTemp.Length == 0)
                {
                    panel.Children.Add(U.Note("Individual core temperatures are unavailable."));
                    return;
                }
                for (int i = 0; i < Math.Min(N.CoreTemp.Length, 32); i += columns)
                {
                    var tiles = new UIElement[columns];
                    for (int j = 0; j < columns; j++)
                    {
                        int k = i + j;
                        if (k >= N.CoreTemp.Length)
                            break;
                        double temp = N.CoreTemp[k];
                        var value = T(
                            Fmt.Unit(temp, "°", "0"),
                            14,
                            temp >= P.Threshold ? U.Alert : U.Ink,
                            true
                        );
                        tiles[j] = U.Box(V(T("C" + (k + 1), 11, U.Muted), Gap(1), value), U.Inset, 7, 8);
                    }
                    panel.Children.Add(Col(6, tiles));
                    panel.Children.Add(Gap(6));
                }
            });
            return panel;
        }

        UIElement CpuDetail()
        {
            return V(
                CoreBars(60),
                U.Sep(),
                Line("Clock", () => Fmt.Unit(N.ClockMHz / 1000, " GHz", "0.00")),
                Line("Temperature", () => Fmt.C(N.CpuTemp)),
                Line("Package power", () => Fmt.Unit(N.CpuWatts, " W")),
                Line("Processes", () => N.Processes.ToString()),
                Line("Uptime", () => Fmt.Elapsed(N.Uptime))
            );
        }

        UIElement GpuDetail()
        {
            return V(
                Line("Temperature", () => Fmt.C(N.GpuTemp)),
                Line("Clock", () => Fmt.Unit(N.GpuMHz, " MHz")),
                Line("Power", () => Fmt.Unit(N.GpuWatts, " W")),
                U.Sep(),
                Line("Video memory", () => Fmt.Bytes(N.Vram)),
                Line("Total VRAM", () => Fmt.Bytes(N.VramMax))
            );
        }

        UIElement RamDetail()
        {
            return V(
                Line("In use", () => Fmt.Bytes(N.Ram)),
                Line("Available", () => Fmt.Bytes(N.RamMax - N.Ram)),
                Line("Physical memory", () => Fmt.Bytes(N.RamMax)),
                U.Sep(),
                Line("System cache", () => Fmt.Bytes(N.Cache)),
                Line("Committed", () => Fmt.Bytes(N.Commit)),
                Line("Commit limit", () => Fmt.Bytes(N.CommitMax))
            );
        }

        UIElement BatteryDetail()
        {
            return V(
                Line("Power source", () => N.Supply),
                Line(
                    "Estimated time",
                    () =>
                        Fmt.Valid(N.BatterySeconds)
                            ? Fmt.Elapsed(TimeSpan.FromSeconds(N.BatterySeconds))
                            : Fmt.Missing
                ),
                Line("Charge rate", () => Fmt.Unit(N.BatteryRate, " W")),
                U.Sep(),
                Line("Remaining", () => Fmt.Unit(N.BatteryRemaining, " Wh")),
                Line("Full charge", () => Fmt.Unit(N.BatteryFull, " Wh")),
                Line("Design capacity", () => Fmt.Unit(N.BatteryDesign, " Wh")),
                Line("Estimated health", () => Fmt.Pc(100 * N.BatteryFull / N.BatteryDesign)),
                Line("Cycles", () => Fmt.Num(N.Cycles))
            );
        }

        UIElement ModePair(bool fans)
        {
            Func<bool?, string, Action, Button> build = (first, name, run) =>
            {
                var title = T(name, 12.5, U.Ink, true);
                var b = U.Button(title, run, U.Inset, name, 5, 7);
                b.HorizontalContentAlignment = HorizontalAlignment.Center;
                Bind(() =>
                {
                    bool selected = fans
                        ? N.Max == first
                        : N.Plan == (first == true ? Plan.Balanced : Plan.Performance);
                    b.Background = selected ? U.Soft : U.Inset;
                    title.Foreground = selected ? U.Accent : U.Ink;
                    b.IsEnabled =
                        S.CanControl
                        && !S.Working
                        && (
                            fans ? first != true || N.Ac : (N.FirmwareNote == "" && (first == true || N.Ac))
                        );
                });
                return b;
            };
            return fans
                ? Col(
                    6,
                    build(true, "Maximum", () => S.Control(null, Cooling.Maximum)),
                    build(false, "Automatic", () => S.Control(null, Cooling.Automatic))
                )
                : Col(
                    6,
                    build(true, "Balanced", () => S.Control(Plan.Balanced, null)),
                    build(false, "Performance", () => S.Control(Plan.Performance, null))
                );
        }

        UIElement Controls(bool compact)
        {
            if (!S.HasLegion())
                return U.Note(
                    "Fan switching is available on the validated Legion 5 Pro only. Monitoring works independently."
                );
            if (!Legion.Elevated && !S.Demo)
            {
                return V(
                    U.Note("Lenovo requires administrator access for fan RPM and mode controls."),
                    Gap(9),
                    U.Button("Restart as administrator", S.Elevate, true)
                );
            }
            var notice = Live(
                () =>
                    S.Working ? "Applying settings…"
                    : !string.IsNullOrEmpty(S.Status) ? S.Status
                    : N.FirmwareNote != "" ? N.FirmwareNote
                    : N.Max == true && Math.Min(N.FanA, N.FanB) < 5100
                        ? "Fan speed below comparison threshold."
                    : S.HotkeyActive ? "Ctrl + Alt + F9 switches plans."
                    : "Fan settings stay active when you exit.",
                12,
                U.Muted
            );
            notice.TextWrapping = TextWrapping.Wrap;
            return V(
                Line("Fans", () => N.FanText),
                Gap(5),
                ModePair(true),
                Gap(12),
                T("Windows power plan", 12, U.Muted, true),
                Gap(6),
                ModePair(false),
                Gap(10),
                notice,
                compact ? null : Gap(4),
                compact ? null : U.Note("Maximum uses Custom firmware mode. Sleep or Fn+Q can reset it.")
            );
        }

        UIElement GraphPage(Module m)
        {
            bool net = m == Module.Network,
                disk = m == Module.Storage,
                sensor = m == Module.Sensors;
            UIElement heading,
                foot,
                extra;
            if (net || disk)
            {
                heading = TrafficValues(m);
                foot = net
                    ? Card(V(Section("Interfaces"), U.Sep(), AdapterRows(20)))
                    : Card(V(Section("Fixed volumes"), U.Sep(), VolumeRows(32)));
                extra = net
                    ? Card(
                        V(
                            Section("Since launch"),
                            U.Sep(),
                            Line("Downloaded", () => Fmt.Bytes(N.Received)),
                            Line("Uploaded", () => Fmt.Bytes(N.Sent)),
                            Line("Active interfaces", () => N.Links.Count.ToString()),
                            Gap(10),
                            U.Note(
                                "Totals combine active adapters. Virtual networks may count some traffic twice."
                            )
                        )
                    )
                    : Card(
                        V(
                            Section("Local storage"),
                            U.Sep(),
                            Units(m, 9),
                            Gap(9),
                            Line("Used", () => Fmt.Bytes(N.Disk)),
                            Line("Free", () => Fmt.Bytes(N.DiskMax - N.Disk)),
                            Line("Total", () => Fmt.Bytes(N.DiskMax)),
                            Gap(10),
                            U.Note(
                                "The graph measures physical disk activity. Capacity includes fixed volumes only."
                            )
                        )
                    );
            }
            else if (sensor)
            {
                heading = Col(
                    10,
                    Stat("CPU", () => Fmt.C(N.CpuTemp), Hue(m)),
                    Stat("GPU", () => Fmt.C(N.GpuTemp), Hue(Module.Gpu)),
                    Stat("CPU alert", () => P.Alert ? P.Threshold + "°C" : "Off", S.Hot ? U.Alert : U.Muted)
                );
                var note = Live(
                    () =>
                        !P.Sensors ? "CPU temperature monitoring is off."
                        : N.SensorNote != "" ? N.SensorNote
                        : P.NativeCpu != true && !Fmt.Valid(N.CpuTemp)
                            ? "Choose Set up to enable built-in CPU readings."
                        : "Alerts use the higher of the package and hottest core readings.",
                    12,
                    U.Muted
                );
                note.TextWrapping = TextWrapping.Wrap;
                foot = Card(
                    V(
                        Pair(Section("Processor sensors"), U.Button("Set up", S.ChooseCpu)),
                        Gap(3),
                        Live(() => N.TempSource != "" ? N.TempSource : "CPU sensor offline", 12, U.Muted),
                        Gap(9),
                        Col(
                            10,
                            Stat("Package / die", () => Fmt.C(N.PackageTemp), null, 17),
                            Stat("Hottest core", () => Fmt.C(N.HottestCore), null, 17)
                        ),
                        Gap(12),
                        CoreHeat(4),
                        Gap(4),
                        note
                    )
                );
                extra = Card(V(Section("Cooling"), Gap(7), Controls(false)));
            }
            else
            {
                UIElement detail;
                switch (m)
                {
                    case Module.Cpu:
                        heading = Col(
                            14,
                            Stat("CPU use", () => N.Value(m), Hue(m)),
                            Stat("Clock", () => Fmt.Unit(N.ClockMHz / 1000, " GHz", "0.00")),
                            Stat("Temperature", () => Fmt.C(N.CpuTemp)),
                            Stat("Processes", () => Fmt.Num(N.Processes))
                        );
                        detail = V(Live(() => N.CpuName, 14, U.Ink, true), U.Sep(), CpuDetail());
                        extra = Tasks(false);
                        break;
                    case Module.Gpu:
                        heading = Col(
                            14,
                            Stat("GPU use", () => N.Value(m), Hue(m)),
                            Stat("Temperature", () => Fmt.C(N.GpuTemp)),
                            Stat("Power", () => Fmt.Unit(N.GpuWatts, " W"))
                        );
                        detail = V(
                            Live(() => N.GpuName != "" ? N.GpuName : "Graphics telemetry", 14, U.Ink, true),
                            U.Sep(),
                            GpuDetail()
                        );
                        extra = Card(
                            V(
                                Section("Video memory"),
                                Gap(12),
                                Chart(
                                    new[] { new Trace("VRAM", Hue(m), s => 100 * s.Vram / s.VramMax) },
                                    106,
                                    100,
                                    Fmt.Pc
                                ),
                                Gap(15),
                                Live(
                                    () =>
                                        P.Gpu
                                            ? N.GpuSource != ""
                                                ? N.GpuSource
                                                : "Waiting for a supported driver"
                                            : "GPU monitoring disabled",
                                    13,
                                    U.Muted,
                                    true
                                ),
                                Gap(7),
                                U.Note(
                                    "Windows can report the busiest engine without temperature, power or dedicated memory."
                                )
                            )
                        );
                        break;
                    case Module.Memory:
                        heading = Col(
                            14,
                            Stat("Memory use", () => N.Value(m), Hue(m)),
                            Stat("In use", () => Fmt.Bytes(N.Ram)),
                            Stat("Available", () => Fmt.Bytes(N.RamMax - N.Ram))
                        );
                        detail = V(Section("Physical and committed"), U.Sep(), RamDetail());
                        extra = Tasks(true);
                        break;
                    default:
                        heading = Col(
                            14,
                            Stat("Charge", () => N.Value(m), Hue(m)),
                            Stat("Status", () => N.Supply),
                            Stat("Rate", () => Fmt.Unit(N.BatteryRate, " W"))
                        );
                        detail = V(Section("Battery details"), U.Sep(), BatteryDetail());
                        extra = Card(
                            V(
                                Section("Power draw"),
                                Gap(10),
                                Chart(
                                    new[] { new Trace("Rate", Hue(m), s => Math.Abs(s.BatteryRate)) },
                                    126,
                                    0,
                                    v => Fmt.Unit(v, " W")
                                ),
                                Gap(12),
                                U.Note(
                                    "The chart uses the magnitude of battery charge or discharge. Firmware determines which estimates are available."
                                )
                            )
                        );
                        break;
                }
                foot = Card(detail);
            }
            return V(Card(V(heading, Gap(15), PlotFor(m, 191))), Gap(14), Col(14, foot, extra));
        }

        public UIElement Page(Module m)
        {
            switch (m)
            {
                case Module.Overview:
                    return Dashboard();
                case Module.Bluetooth:
                    return V(
                        Card(V(Section("Bluetooth devices"), U.Sep(), PeripheralRows(40))),
                        Gap(15),
                        U.Note(
                            "Windows reports paired and present devices. The last reported battery level can persist after a device disconnects. No active discovery scans are performed."
                        ),
                        Gap(10),
                        H(U.Button("Device preferences", () => S.GoSettings("General")))
                    );
                case Module.Clock:
                    return Col(
                        14,
                        Card(
                            V(
                                Section("World time"),
                                Gap(9),
                                Clocks(),
                                Gap(12),
                                U.Button("Edit time zones", () => S.GoSettings("Clocks"))
                            )
                        ),
                        Card(Calendar())
                    );
                case Module.Sessions:
                    return SessionsPage();
                case Module.Preferences:
                    return SettingsPage();
                default:
                    return GraphPage(m);
            }
        }
    }
}
