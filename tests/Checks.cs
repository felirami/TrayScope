using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TrayScope
{
    // The test executable has no firmware writes. Render fixtures use fictional readings only.
    internal static class Tests
    {
        static int passed;

        static void Check(bool good, string label)
        {
            if (!good)
                throw new Exception("FAIL: " + label);
            passed++;
        }

        sealed class SimulatedLegion : ICoolingDevice
        {
            public Guid Balanced = Guid.NewGuid(),
                Performance = Guid.NewGuid();
            public int Writes;
            public bool RejectMax;
            public bool Plugged { get; set; }
            public bool Full { get; set; }
            public int Mode { get; set; }
            public Guid Current;

            public SimulatedLegion()
            {
                Current = Balanced;
                Mode = 2;
                Plugged = true;
            }

            public Guid Active()
            {
                return Current;
            }

            public Plan CurrentPlan()
            {
                return Current == Balanced ? Plan.Balanced : Plan.Performance;
            }

            public Guid Id(Plan p)
            {
                return p == Plan.Balanced ? Balanced : Performance;
            }

            public void Activate(Guid id)
            {
                if (id != Current)
                {
                    Current = id;
                    Full = false;
                    Mode = id == Balanced ? 2 : 3;
                    Writes++;
                }
            }

            public void SetMode(int mode)
            {
                Mode = mode;
                Writes++;
            }

            public void FullSpeed(bool max)
            {
                if (!RejectMax || !max)
                    Full = max;
                Writes++;
            }

            public void Wait(int ms) { }
        }

        static void CoolingTests()
        {
            var fake = new SimulatedLegion();
            CoolingChange.Apply(fake, null, Cooling.Maximum);
            Check(fake.Full && fake.Mode == 255 && fake.Current == fake.Balanced, "max with Balanced");
            CoolingChange.Apply(fake, Plan.Performance, null);
            Check(
                fake.Full && fake.Mode == 255 && fake.Current == fake.Performance,
                "plan change preserves maximum request"
            );
            CoolingChange.Apply(fake, null, Cooling.Automatic);
            Check(
                !fake.Full && fake.Mode == 3 && fake.Current == fake.Performance,
                "auto restores corresponding performance mode"
            );
            CoolingChange.Apply(fake, Plan.Balanced, null);
            Check(!fake.Full && fake.Mode == 2 && fake.Current == fake.Balanced, "normal Balanced mode");
            fake.RejectMax = true;
            bool failed = false;
            try
            {
                CoolingChange.Apply(fake, Plan.Performance, Cooling.Maximum);
            }
            catch (InvalidOperationException)
            {
                failed = true;
            }
            Check(
                failed && !fake.Full && fake.Mode == 2 && fake.Current == fake.Balanced,
                "rejection rolls settings back"
            );
            fake.Plugged = false;
            fake.Writes = 0;
            failed = false;
            try
            {
                CoolingChange.Apply(fake, null, Cooling.Maximum);
            }
            catch (InvalidOperationException)
            {
                failed = true;
            }
            Check(failed && fake.Writes == 0, "block maximum fans on battery");
            fake.Plugged = true;
            fake.Mode = 87;
            failed = false;
            try
            {
                CoolingChange.Apply(fake, Plan.Performance, null);
            }
            catch (InvalidOperationException)
            {
                failed = true;
            }
            Check(failed && fake.Writes == 0, "block unknown starting mode");
        }

        static void NativeTests()
        {
            var snap = new Sample();
            var values = new CpuReadings();
            values.Add("CPU/0/Temperature/DistanceToTarget", 42);
            values.Add("CPU/0/PMT/SoC/0/Temperature", 99);
            values.Add("CPU/0/PMT/L3/1/Temperature", 80);
            values.Add("CPU/0/Temperature/Package", double.NaN);
            values.Add("CPU/0/Temperature/Package", 0);
            values.Add("CPU/0/Temperature/Tctl", 155);
            Check(!values.CopyTo(snap, false), "ignore distance, cache, SoC and invalid readings");
            values.Add("CPU/0/Temperature/TctlTdie", 85.3);
            values.Add("CPU/0/PMT/Core/0/Temperature", 66.2);
            values.Add("CPU/0/PMT/Core/1/Temperature", 71.7);
            Check(
                values.CopyTo(snap, false)
                    && snap.CpuTemp == 85.3
                    && snap.HottestCore == 71.7
                    && snap.CoreTemp.Length == 2,
                "AMD die and core telemetry"
            );
            Check(
                values.CopyTo(snap, true) && snap.CpuTemp == 71.7 && snap.PackageTemp == 85.3,
                "select core without losing die reading"
            );
            values = new CpuReadings();
            values.Add("CPU/0/Temperature/Tctl", 93);
            values.Add("CPU/0/Temperature/Tdie", 75);
            Check(
                values.CopyTo(snap, false) && snap.CpuTemp == 75,
                "physical die preferred to offset control value"
            );
            values = new CpuReadings();
            values.Add("CPU/0/Temperature/Package", 77);
            values.Add("CPU/0/Core/0/Temperature", 70);
            values.Add("CPU/0/Temperature/MaximumCore", 80);
            values.Add("CPU/1/Temperature/Package", 81);
            Check(
                values.CopyTo(snap, false) && snap.PackageTemp == 81 && snap.HottestCore == 80,
                "Intel package and maximum core readings"
            );
            values = new CpuReadings();
            values.Add("CPU/0/Core/2/Temperature", 56.8);
            Check(
                values.CopyTo(snap, false) && snap.CpuTemp == 56.8 && !Fmt.Valid(snap.PackageTemp),
                "core-only fallback"
            );
            Check(
                snap.CoreTemp.Length == 3 && !Fmt.Valid(snap.CoreTemp[0]) && snap.CoreTemp[2] == 56.8,
                "sparse cores retain indices"
            );
            values.Add("CPU/0/Power/Package", 35.5);
            values.Add("CPU/0/Power/Cores", 12);
            values.Add("CPU/0/Clock/Nominal", 3.2e9);
            values.Add("CPU/0/Core/0/Clock", 3.4e9);
            values.Add("CPU/0/Core/1/Clock", 3.8e9);
            values.Add("CPU/0/Core/2/Clock", double.PositiveInfinity);
            values.Add("CPU/0/Temperature/Package", 71.25);
            Check(
                values.CopyTo(snap, false) && snap.CpuWatts == 35.5 && snap.ClockMHz == 3600,
                "CPU package watts and mean core MHz"
            );
            using (var channel = MemoryMappedFile.CreateNew(null, 4096))
            using (var data = channel.CreateViewAccessor())
            {
                CpuBridge.Encode(data, snap, true);
                var target = new Sample();
                Check(
                    CpuBridge.Decode(data, target, true)
                        && target.CpuTemp == 56.8
                        && target.SourceCode == "NativeCore"
                        && target.PackageTemp == 71.25
                        && target.CpuWatts == 35.5
                        && target.ClockMHz == 3600
                        && target.CoreTemp.Length == 3,
                    "bounded CPU message preserves values and choice"
                );
                data.Write(4, int.MaxValue);
                Check(!CpuBridge.Decode(data, new Sample(), false), "oversized CPU message ignored");
                CpuBridge.Encode(data, snap, false);
                Check(
                    !CpuBridge.Decode(data, new Sample(), false),
                    "failed update never reuses an earlier value"
                );
            }
            Check(
                CpuBridge.Serve(new[] { "--cpu-reader", "0", "invalid" }) == 2,
                "refuse invalid reader invocation"
            );
            int requests = 0;
            using (
                var declined = new BuiltInCpu(
                    delegate
                    {
                        requests++;
                        throw new System.ComponentModel.Win32Exception(1223);
                    }
                )
            )
            {
                var basic = new Sample();
                Check(
                    !declined.Read(basic, false)
                        && !Fmt.Valid(basic.CpuTemp)
                        && declined.Detail.Contains("declined"),
                    "UAC cancellation keeps readings unavailable"
                );
                for (int i = 0; i < 20; i++)
                    declined.Read(basic, false);
                Check(requests == 1, "no repeated UAC prompts on polling");
                declined.Dispose();
                declined.Read(basic, true);
                Check(requests == 2, "allow explicit retry");
            }
            var resources = typeof(Tests).Assembly.GetManifestResourceNames();
            Check(
                resources.Contains("TrayScope.Notices")
                    && resources.Contains("TrayScope.License")
                    && resources.Contains("TrayScope.Lib.BlackSharp.Hardware.CPU.dll")
                    && resources.Contains("TrayScope.Lib.BlackSharp.Driver.dll"),
                "executable includes notices and sensor libraries"
            );
        }

        static void Independent()
        {
            // This path deliberately has no access to Core Temp or LibreHardwareMonitor.
            using (var reader = new BuiltInCpu())
            {
                for (int i = 0; i < 6; i++)
                {
                    var sample = new Sample();
                    bool valid = reader.Read(sample, false);
                    Console.WriteLine(
                        "{0:HH:mm:ss} {1} {2} | package {3}, hottest core {4}, cores {5} {6}",
                        DateTime.Now,
                        sample.TempSource,
                        Fmt.C(sample.CpuTemp),
                        Fmt.C(sample.PackageTemp),
                        Fmt.C(sample.HottestCore),
                        sample.CoreTemp.Length,
                        reader.Detail
                    );
                    Console.WriteLine("CPU {0} W, {1} MHz", sample.CpuWatts, sample.ClockMHz);
                    if (reader.Failure != null)
                        Console.WriteLine(reader.Failure);
                    Check(valid && Fmt.Valid(sample.CpuTemp), "standalone CPU sample");
                    if (i < 5)
                        Thread.Sleep(1000);
                }
            }
        }

        static void CoreTests()
        {
            using (var map = MemoryMappedFile.CreateNew(null, 4096))
            using (var view = map.CreateViewAccessor())
            {
                var s = new Sample();
                Check(!CoreTemp.Parse(view, s), "empty sensor block");
                view.Write(1536, 3);
                view.Write(1540, 1);
                view.Write(1544, 60f);
                view.Write(1548, 83.25f);
                view.Write(1552, float.NaN);
                view.Write(2572, 4080f);
                Check(
                    CoreTemp.Parse(view, s) && s.CpuTemp == 83.25 && s.ClockMHz == 4080,
                    "hottest valid core"
                );
                view.Write(2684, (byte)1);
                view.Write(1544, 212f);
                Check(CoreTemp.Parse(view, s) && Math.Abs(s.CpuTemp - 100) < .01, "Fahrenheit conversion");
                view.Write(2685, (byte)1);
                Check(!CoreTemp.Parse(view, s), "delta to junction blocked");
                view.Write(2685, (byte)0);
                view.Write(1536, 257);
                Check(!CoreTemp.Parse(view, s), "reject excessive core count");
                view.Write(1536, 1);
                view.Write(1540, 2);
                Check(!CoreTemp.Parse(view, s), "multi-socket data unsupported");
            }
            Check(Legion.Supported("LENOVO", "82JQ", "GKCN65WW"), "positive hardware match");
            Check(!Legion.Supported("LENOVO", "82JQ", "GKCN66WW"), "firmware mismatch");
            Check(!Legion.Supported("Other", "82JQ", "GKCN65WW"), "vendor mismatch");
            Check(!Legion.Supported("LENOVO", "82XX", "GKCN65WW"), "model mismatch");
            Check(PowerPlans.Identify("Legion Balance Mode ") == Plan.Balanced, "trailing whitespace");
            Check(PowerPlans.Identify("Legion Performance Mode") == Plan.Performance, "performance");
            Check(PowerPlans.Identify("Balanced") == Plan.Other, "don't target stock Windows");
            var readings = new Dictionary<string, double>
            {
                { "pid_1_luid_X_eng_1", 32 },
                { "pid_2_luid_X_eng_1", 23 },
                { "pid_3_luid_X_eng_3", 44 },
            };
            Check(Counters.BusiestEngine(readings) == 55, "per-engine sums");
            Check(
                !Fmt.Valid(Counters.BusiestEngine(new Dictionary<string, double>())),
                "missing GPU counter"
            );
            Check(Fmt.Bytes(2048) == "2 KiB" && Fmt.Bytes(double.NaN) == "—", "unit conversion");
        }

        static void SessionTests(string root)
        {
            var prefs = new Preferences();
            string file = Path.Combine(root, "state.txt");
            Check(!prefs.NativeCpu.HasValue && !prefs.PreferCore, "first run asks before native access");
            prefs.NativeCpu = true;
            prefs.PreferCore = true;
            prefs.Interval = 5;
            prefs.For(Module.Memory).Tray = true;
            prefs.Theme = Theme.Dark;
            prefs.Zones.Clear();
            prefs.Save(file);
            prefs.Range = 3600;
            prefs.Save(file);
            var loaded = Preferences.Load(file);
            Check(
                loaded.Interval == 5 && loaded.Range == 3600 && loaded.Theme == Theme.Dark,
                "settings persist"
            );
            Check(loaded.NativeCpu == true && loaded.PreferCore, "native preferences round trip");
            Check(loaded.For(Module.Memory).Tray && loaded.Zones.Count == 0, "widgets and empty zones");
            File.WriteAllText(
                file,
                "interval=0\nthreshold=666\nrange=-1\ntheme=99\nx=Infinity\nCpu=1,1,123,Bogus\n"
            );
            loaded = Preferences.Load(file);
            Check(
                loaded.Interval == 2
                    && loaded.Threshold == 95
                    && loaded.Range == 600
                    && loaded.Theme == Theme.System,
                "safe defaults"
            );
            Check(
                loaded.For(Module.Cpu).Shape == Shape.Bars && !Fmt.Valid(loaded.StripX),
                "unsupported values ignored"
            );
            var s = new Sample
            {
                Ac = true,
                Mode = 255,
                Max = true,
                FanA = 5200,
                FanB = 5300,
                Plan = Plan.Performance,
                CpuTemp = 83.5,
                GpuTemp = 69.4,
                Gpu = 85,
                Cpu = 40,
                Ram = 100,
                RamMax = 200,
                PowerName = "=INJECTION",
                CpuName = "private",
                TempSource = "local private",
                CpuWatts = 25.5,
            };
            Check(!loaded.NativeCpu.HasValue, "old preferences ask before enabling the driver");
            Check(s.Eligible, "valid full-speed data");
            s.Max = false;
            Check(!s.Eligible, "auto excluded");
            s.Max = true;
            s.FanB = 5000;
            Check(!s.Eligible, "spin-up excluded");
            s.FanB = 5100;
            s.Ac = false;
            Check(!s.Eligible, "battery excluded");
            s.Ac = true;
            s.Mode = 3;
            Check(!s.Eligible, "non-custom excluded");
            s.Mode = 255;
            s.CpuTemp = double.NaN;
            Check(!s.Eligible, "missing CPU excluded");
            s.CpuTemp = 83.5;
            s.GpuTemp = double.NaN;
            Check(!s.Eligible, "missing GPU excluded");
            s.GpuTemp = 69.4;
            s.Plan = Plan.Other;
            Check(!s.Eligible, "unknown plan excluded");
            s.Plan = Plan.Performance;
            s.Switching = true;
            Check(!s.Eligible, "plan change excluded");
            s.Switching = false;
            Thread.CurrentThread.CurrentCulture = new CultureInfo("es-CL");
            s.SourceCode = "=INJECTION";
            s.HottestCore = s.CpuTemp;
            var line = Sessions.Encode(s, 95);
            Check(
                line.Contains("83.5,69.4") && !line.Contains("private") && !line.Contains("INJECTION"),
                "privacy and decimal point"
            );
            Check(line.Split(',').Length == Sessions.Header.Split(',').Length, "CSV width");
            var log = new Sessions(root);
            log.Start();
            log.Record(s, 95);
            s.CpuTemp = s.HottestCore = 95;
            log.Record(s, 95);
            s.Plan = Plan.Balanced;
            s.Gpu = 22;
            log.Record(s, 95);
            s.CpuTemp = s.HottestCore = double.NaN;
            log.Record(s, 95);
            log.Recording = false;
            log.Record(s, 95);
            var saved = Sessions.Load(log.PathName);
            Check(
                saved.Total == 4 && saved.Count == 3 && saved.Warnings == 2,
                "CSV pause, warnings and comparison eligibility"
            );
            Check(
                saved.Loaded.Count == 2 && saved.Balanced.Count == 1 && saved.Performance.Count == 2,
                "GPU filter"
            );
            Check(saved.Performance.Cpu.Mean == 89.25 && saved.Cpu.Peak == 95, "mean and maximum");
            var a = new Aggregate();
            for (int i = 1; i <= 100; i++)
                a.Add(i);
            Check(a.P95 == 95 && a.Peak == 100 && a.Mean == 50.5, "percentile");
            string legacy = Path.Combine(root, "legacy.csv");
            File.WriteAllText(
                legacy,
                string.Join(",", Sessions.Header.Split(',').Take(17)).Replace("cpu_warning", "cpu_95C")
                    + "\r\n"
                    + string.Join(",", line.Split(',').Take(17))
                    + "\r\nbroken,row\r\n"
            );
            Check(Sessions.Load(legacy).Count == 1, "legacy file skips partial row");
            File.WriteAllLines(
                legacy,
                new[]
                {
                    string.Join(",", Sessions.Header.Split(',').Take(25)),
                    string.Join(",", line.Split(',').Take(25)),
                }
            );
            Check(Sessions.Load(legacy).Cpu.Mean == 83.5, "0.1 CSV keeps original reading");
            s.CpuTemp = s.HottestCore = 77.25;
            s.PackageTemp = 97.5;
            s.SourceCode = "NativeCore";
            s.Gpu = 70;
            var native = Sessions.Encode(s, 95);
            var fields = native.Split(',');
            Check(
                s.AlertTemperature == 97.5 && fields[15] == "True",
                "warmer package warns even with core displayed"
            );
            Check(
                fields[7] == "77.25"
                    && fields[24] == "NativeCore"
                    && fields[25] == "77.25"
                    && fields[26] == "97.5",
                "log independent temperatures"
            );
            s.CpuTemp = s.PackageTemp = 90;
            s.HottestCore = 99;
            s.SourceCode = "NativePackage";
            Check(s.AlertTemperature == 99, "hotter core warns with package displayed");
            string package = Sessions.Encode(s, 95);
            File.WriteAllLines(legacy, new[] { Sessions.Header, package });
            var v2 = Sessions.Load(legacy);
            Check(
                v2.Cpu.Mean == 90 && v2.Warnings == 1 && v2.CpuBasis == "Built-in package / die",
                "new CSV preserves graph basis and warning"
            );
            File.WriteAllLines(legacy, new[] { Sessions.Header, package, native });
            v2 = Sessions.Load(legacy);
            Check(
                v2.MixedSources && v2.Loaded.MixedSources && v2.Insight().Contains("sensor changed"),
                "do not infer a plan delta across sensors"
            );
            s.HottestCore = double.NaN;
            Check(Sessions.Encode(s, 95).Split(',')[7] == "", "package never logged as hottest core");
            s.CpuTemp = s.PackageTemp = double.NaN;
            Check(!Fmt.Valid(s.AlertTemperature), "unavailable alert sensor stays missing");
            var state = new State(loaded, root);
            state.Push(new Sample { Time = DateTimeOffset.Now.AddHours(-2) });
            state.Push(new Sample { Time = DateTimeOffset.Now });
            Check(state.History.Count == 1, "bounded history");
            Check(state.Now.ChartCopy().Busy == null, "chart privacy");
            state.Push(
                new Sample
                {
                    Max = true,
                    FanA = 5400,
                    FanB = 5200,
                }
            );
            state.Push(new Sample { Max = false });
            Check(state.LostMax, "maximum fan mode ended");
            var chart = new ThermalSketch();
            for (int i = 0; i < 15000; i++)
                chart.Add(new Sample { CpuTemp = i == 7684 ? 99 : 60 });
            Check(
                chart.Points.Count <= 2048
                    && chart.Points.Sum(b => b.Count) == 15000
                    && chart.Points.Max(b => b.Cpu) == 99,
                "bounded sketch preserves peaks and counts"
            );
            loaded.SetLayout("Gaming");
            loaded.Save(file);
            var gaming = Preferences.Load(file);
            Check(
                gaming.For(Module.Sensors).Alternate
                    && gaming.For(Module.Gpu).Tray
                    && gaming.For(Module.Cpu).Alternate,
                "gaming preset round trip"
            );
            Thread.CurrentThread.CurrentCulture = Fmt.Inv;
        }

        static double Wave(int i, double phase)
        {
            return Math.Sin(i * .109 + phase) * .35
                + Math.Cos(i * .032 + phase) * .34
                + Math.Sin(i * .382 + phase) * .18
                + Math.Cos(i * 1.74 + phase) * .12;
        }

        internal static State Fixture()
        {
            var p = new Preferences
            {
                Theme = Theme.Dark,
                NativeCpu = true,
                ShowStrip = true,
                Bluetooth = true,
                Hotkey = true,
            };
            var state = new State(p, "") { Demo = true, HotkeyActive = true };
            var random = new Random(65);
            var end = new DateTimeOffset(2026, 6, 19, 18, 34, 0, TimeSpan.Zero);
            for (int i = 0; i <= 600; i++)
            {
                double w = Wave(i, 0),
                    g = Wave(i, 2.5);
                var s = new Sample
                {
                    Time = end.AddSeconds(2 * (i - 600)),
                    Cpu = 45 + 24 * w + random.NextDouble() * 10,
                    Gpu = 70 + 19 * g + random.NextDouble() * 7,
                    CpuTemp = 74 + 10 * w + random.NextDouble() * 5,
                    GpuTemp = 64 + 5 * g + random.NextDouble() * 3,
                    CpuName = "8-core processor",
                    Threads = 16,
                    Processes = 164,
                    CpuWatts = 43.2,
                    ClockMHz = 3960,
                    TempSource = "Built-in · Tctl/Tdie",
                    SourceCode = "NativePackage",
                    GpuName = "Dedicated graphics",
                    GpuSource = "NVIDIA NVML · adapter 0",
                    GpuWatts = 93.2,
                    Vram = 3.6 * Fmt.GiB,
                    VramMax = 6 * Fmt.GiB,
                    GpuMHz = 1605,
                    Ram = (9.6 + Wave(i / 2, 4) * 1.1) * Fmt.GiB,
                    RamMax = 16 * Fmt.GiB,
                    Commit = 17 * Fmt.GiB,
                    CommitMax = 29 * Fmt.GiB,
                    Cache = 5 * Fmt.GiB,
                    Disk = 324 * Fmt.GiB,
                    DiskMax = 512 * Fmt.GiB,
                    Down = (.2 + Math.Pow(1 + w, 4) * 1.55) * Fmt.MiB,
                    Up = (.1 + Math.Pow(1 + g, 3) * .7) * Fmt.MiB,
                    Read = Math.Pow(1 + g, 4) * 22 * Fmt.MiB,
                    Write = Math.Pow(1 + w, 5) * 7 * Fmt.MiB,
                    Received = 3.6 * Fmt.GiB,
                    Sent = .67 * Fmt.GiB,
                    Battery = 56 + i * .04,
                    BatteryFull = 78,
                    BatteryDesign = 80,
                    BatteryRemaining = 62.4,
                    BatteryRate = 14.8,
                    Charging = true,
                    Cycles = 97,
                    Ac = true,
                    Max = true,
                    Mode = 255,
                    FanA = 5300,
                    FanB = 5400,
                    Plan = i < 300 ? Plan.Balanced : Plan.Performance,
                    PowerName = "Legion Performance Mode",
                    BluetoothKnown = true,
                    Uptime = TimeSpan.FromMinutes(286),
                };
                s.Devices.Add(new Peripheral { Name = "Studio headphones", Battery = 82 });
                s.Devices.Add(new Peripheral { Name = "Wireless mouse", Battery = 65 });
                s.Links.Add(
                    new Link
                    {
                        Name = "Wi-Fi",
                        Capacity = 866000000,
                        Down = s.Down,
                        Up = s.Up,
                    }
                );
                s.Volumes.Add(
                    new Volume
                    {
                        Name = @"C:\",
                        Size = s.DiskMax,
                        Free = s.DiskMax - s.Disk,
                    }
                );
                s.CoreLoad = Enumerable.Range(0, 16).Select(x => random.NextDouble() * 68 + 18).ToArray();
                s.CoreTemp = Enumerable
                    .Range(0, 8)
                    .Select(x => s.CpuTemp - 4 - random.NextDouble() * 8)
                    .ToArray();
                s.PackageTemp = s.CpuTemp;
                s.HottestCore = s.CoreTemp[0] = s.CpuTemp - 4;
                string[] names = { "Skyline", "Browser", "Studio", "Canvas", "Notes", "Terminal", "Files" };
                for (int j = 0; j < names.Length; j++)
                    s.Busy.Add(
                        new TaskUsage
                        {
                            Name = names[j],
                            Cpu = 22.1 / (j + 1) / (j + 1),
                            Ram = 3.2 * Fmt.GiB / (j + 1),
                        }
                    );
                s.Large = s.Busy;
                state.Push(s);
                state.Log.Stats.Add(s, false);
            }
            state.Log.PathName = "Sample session.csv";
            state.Log.Recording = true;
            return state;
        }

        static void Image(FrameworkElement item, int width, int height, string name, Brush bg)
        {
            var container = new Border
            {
                Child = item,
                Width = width,
                Background = bg,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true,
            };
            TextOptions.SetTextFormattingMode(container, TextFormattingMode.Display);
            container.Measure(new Size(width, height == 0 ? double.PositiveInfinity : height));
            if (height == 0)
                height = (int)Math.Ceiling(container.DesiredSize.Height);
            container.Height = height;
            container.Arrange(new Rect(0, 0, width, height));
            container.UpdateLayout();
            var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(container);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (var output = File.Create(Path.Combine("out", "previews", name + ".png")))
                encoder.Save(output);
        }

        static void Render()
        {
            Directory.CreateDirectory(Path.Combine("out", "previews"));
            var state = Fixture();
            var dashboard = new Dashboard(state);
            var popup = new Flyout(state);
            var strip = new StripWindow(state);
            foreach (Theme theme in new[] { Theme.Dark, Theme.Light })
            {
                state.Pref.Theme = theme;
                var design = new Design(state.Pref);
                Image(
                    SensorChoice.Content(design, delegate { }, delegate { }),
                    462,
                    0,
                    theme + "-setup",
                    design.Surface
                );
                foreach (Module m in Catalog.All)
                {
                    Image(dashboard.Build(m, design), 1080, 742, theme + "-" + m, design.Canvas);
                    if (Catalog.Widgets.Contains(m))
                        Image(popup.Build(m, design), 386, 0, theme + "-popup-" + m, Brushes.Transparent);
                }
                foreach (string tab in new[] { "General", "About", "Clocks" })
                {
                    state.SettingsTab = tab;
                    Image(
                        dashboard.Build(Module.Preferences, design),
                        1080,
                        742,
                        theme + "-" + tab,
                        design.Canvas
                    );
                }
                state.SettingsTab = "Widgets";
                var gallery = new StackPanel
                {
                    Margin = new Thickness(16, 24, 16, 24),
                    HorizontalAlignment = HorizontalAlignment.Center,
                };
                var bar = strip.Build(design);
                bar.HorizontalAlignment = HorizontalAlignment.Center;
                gallery.Children.Add(bar);
                gallery.Children.Add(Design.Gap(2));
                var group = Design.Row();
                foreach (var detail in new[] { Module.Cpu, Module.Sensors, Module.Network })
                {
                    var fly = popup.Build(detail, design);
                    fly.Width = 364;
                    fly.VerticalAlignment = VerticalAlignment.Top;
                    group.Children.Add(fly);
                }
                gallery.Children.Add(group);
                Image(gallery, 1190, 0, theme + "-gallery", design.Canvas);
                var widgets = strip.Build(design);
                widgets.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Image(
                    widgets,
                    (int)Math.Ceiling(widgets.DesiredSize.Width),
                    0,
                    theme + "-strip",
                    Brushes.Transparent
                );
            }
            state.Pref.SetLayout("Gaming");
            var gaming = strip.Build(new Design(state.Pref));
            gaming.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Image(
                gaming,
                (int)Math.Ceiling(gaming.DesiredSize.Width),
                0,
                "Gaming-strip",
                Brushes.Transparent
            );
            state.Now = new Sample();
            state.History.Clear();
            state.Demo = false;
            foreach (Module m in Catalog.All)
                Image(
                    dashboard.Build(m, new Design(state.Pref)),
                    924,
                    625,
                    "empty-" + m,
                    Design.Paint("#FFFFFF")
                );
            foreach (Shape shape in Enum.GetValues(typeof(Shape)))
            foreach (Tile tile in state.Pref.Tiles)
            {
                tile.Shape = shape;
                using (var icon = Tray.Draw(tile, state.Now, state.History, false))
                    Check(icon.Width > 0, "tray icon");
            }
            Console.WriteLine(
                "Rendered " + Directory.GetFiles(@"out\previews", "*.png").Length + " UI states."
            );
        }

        static Button FindButton(DependencyObject parent, string name)
        {
            var b = parent as Button;
            if (b != null && System.Windows.Automation.AutomationProperties.GetName(b) == name)
                return b;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var found = FindButton(VisualTreeHelper.GetChild(parent, i), name);
                if (found != null)
                    return found;
            }
            return null;
        }

        static void SetupSmokeTest()
        {
            // Use an in-process fixture. Do not save real preferences or trigger hardware access.
            bool pending = true,
                options = false;
            EventManager.RegisterClassHandler(
                typeof(Window),
                FrameworkElement.LoadedEvent,
                new RoutedEventHandler(
                    delegate(object sender, RoutedEventArgs args)
                    {
                        var dialog = (Window)sender;
                        if (!pending || dialog.Title != "TrayScope · CPU temperature")
                            return;
                        pending = false;
                        dialog.Opacity = 0;
                        dialog.ShowInTaskbar = false;
                        dialog.Dispatcher.BeginInvoke(
                            new Action(
                                delegate
                                {
                                    var basic = FindButton(dialog, "Use basic monitoring");
                                    options =
                                        FindButton(dialog, "Enable CPU readings") != null
                                        && FindButton(dialog, "Licenses") != null;
                                    if (basic == null)
                                        dialog.Close();
                                    else
                                        basic.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                }
                            )
                        );
                    }
                )
            );
            var pref = new Preferences();
            Check(
                SensorChoice.Ask(pref) == false && options && !pref.NativeCpu.HasValue,
                "first-run basic choice and licensing"
            );
        }

        static void Integration(string root, bool native)
        {
            // Exercise WPF and the actual notification-area host. No settings or firmware writes.
            if (!native)
                SetupSmokeTest();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var state = new State(
                new Preferences
                {
                    StartSmall = true,
                    NativeCpu = true,
                    ShowStrip = false,
                    Interval = 1,
                    Logging = true,
                    Hotkey = false,
                    Alert = false,
                },
                root
            );
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var host = new Host(app, show, state))
            {
                host.Limited = !native;
                Exception failure = null;
                var timeout = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(20),
                };
                timeout.Tick += delegate
                {
                    failure = new Exception("UI smoke test timed out");
                    app.Shutdown();
                };
                var tick = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(250),
                };
                int phase = 0;
                tick.Tick += delegate
                {
                    try
                    {
                        if (state.History.Count < 2)
                            return;
                        if (phase++ == 0)
                        {
                            Check(state.Log.Stats.Total >= 2, "live session writes");
                            if (native)
                            {
                                Check(
                                    state.Now.SourceCode.StartsWith("Native")
                                        && Fmt.Valid(state.Now.CpuTemp),
                                    "built-in reader selected"
                                );
                                Check(
                                    File.ReadAllText(state.Log.PathName).Contains(",Native"),
                                    "live log records native source"
                                );
                                Console.WriteLine(
                                    "Source {0}, package {1}, hottest {2}, {3} MHz, {4} W",
                                    state.Now.TempSource,
                                    Fmt.C(state.Now.PackageTemp),
                                    Fmt.C(state.Now.HottestCore),
                                    state.Now.ClockMHz,
                                    state.Now.CpuWatts
                                );
                            }
                            else
                                Check(
                                    !state.Now.SourceCode.StartsWith("Native")
                                        && state.Now.SensorNote.Contains("Basic monitoring"),
                                    "basic mode skips the reader"
                                );
                            Check(
                                state.Now.RamMax > 0 && Fmt.Valid(state.Now.Cpu),
                                "live Windows readings"
                            );
                            Check(state.Now.FanA < 0 || state.Now.FanA <= 15000, "fan input range");
                            Console.WriteLine(
                                "Live CPU {0}, GPU {1}, core count {2}, RPM {3}, plan {4}.",
                                Fmt.C(state.Now.CpuTemp),
                                Fmt.C(state.Now.GpuTemp),
                                state.Now.CoreTemp.Length,
                                state.Now.FanText,
                                state.Now.Plan
                            );
                            var windows = app.Windows.OfType<Dashboard>().ToList();
                            Check(windows.Count == 1, "dashboard creation");
                            var main = windows.First();
                            main.ShowActivated = false;
                            main.ShowInTaskbar = false;
                            main.Opacity = 0;
                            main.WindowStartupLocation = WindowStartupLocation.Manual;
                            main.Left = -8000;
                            main.Top = -8000;
                            main.Render(Module.Overview, new Design(state.Pref));
                            main.Show();
                            Check(main.Content != null, "live overview");
                            state.Pref.Theme = Theme.Dark;
                            state.Rebuild();
                        }
                        else if (phase == 2)
                        {
                            var main = app.Windows.OfType<Dashboard>().Single();
                            foreach (var m in Catalog.All)
                            {
                                main.Render(m, new Design(state.Pref));
                                main.UpdateLayout();
                                main.Refresh();
                            }
                            main.Hide();
                            state.ToggleLog();
                            Check(!state.Log.Recording, "pause recording");
                            state.ToggleLog();
                            state.Pref.Tiles.ForEach(t => t.Tray = false);
                            state.Rebuild();
                        }
                        else if (phase == 3)
                        {
                            state.Pref.Tiles.ForEach(t => t.Tray = t.Module == Module.Cpu);
                            state.Rebuild();
                        }
                        else if (state.History.Count >= 4)
                        {
                            Check(
                                Sessions.Load(state.Log.PathName).Total == state.Log.Stats.Total,
                                "live CSV round trip"
                            );
                            tick.Stop();
                            timeout.Stop();
                            state.Exit();
                        }
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                        app.Shutdown();
                    }
                };
                app.Startup += delegate
                {
                    host.Start(new[] { "--tray" });
                    tick.Start();
                    timeout.Start();
                };
                app.Run();
                if (failure != null)
                    throw failure;
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--cpu-reader")
                return CpuBridge.Serve(args);
            var root = Path.Combine(Path.GetTempPath(), "TrayScope-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                if (args.Contains("--native"))
                    Independent();
                else if (args.Contains("--render"))
                    Render();
                else if (args.Contains("--live") || args.Contains("--live-native"))
                    Integration(root, args.Contains("--live-native"));
                else
                {
                    NativeTests();
                    CoreTests();
                    CoolingTests();
                    SessionTests(root);
                }
                Console.WriteLine(passed + " checks passed.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
            finally
            {
                foreach (string file in Directory.GetFiles(root))
                    File.Delete(file);
                Directory.Delete(root, false);
            }
        }
    }
}
