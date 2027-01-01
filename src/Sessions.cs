using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace TrayScope
{
    internal sealed class Aggregate
    {
        public int N { get; private set; }
        double total;
        public double Peak = double.NaN;
        readonly int[] bins = new int[151];
        public double Mean
        {
            get { return N == 0 ? double.NaN : total / N; }
        }

        public void Add(double value)
        {
            if (!Fmt.Valid(value))
                return;
            total += value;
            N++;
            if (!Fmt.Valid(Peak) || value > Peak)
                Peak = value;
            bins[(int)Fmt.Clamp(Math.Round(value), 0, 150)]++;
        }

        public double P95
        {
            get
            {
                if (N == 0)
                    return double.NaN;
                int target = (int)Math.Ceiling(N * .95),
                    n = 0;
                for (int i = 0; i < bins.Length; i++)
                {
                    n += bins[i];
                    if (n >= target)
                        return i;
                }
                return double.NaN;
            }
        }
    }

    internal sealed class PlanStats
    {
        public readonly Aggregate Cpu = new Aggregate(),
            Gpu = new Aggregate(),
            Load = new Aggregate(),
            Watts = new Aggregate(),
            CpuLoad = new Aggregate();
        public int Count
        {
            get { return Cpu.N; }
        }

        public void Add(Sample s)
        {
            Cpu.Add(s.CpuTemp);
            Gpu.Add(s.GpuTemp);
            Load.Add(s.Gpu);
            Watts.Add(s.GpuWatts);
            CpuLoad.Add(s.Cpu);
        }
    }

    internal sealed class SessionStats
    {
        public readonly PlanStats Balanced = new PlanStats(),
            Performance = new PlanStats();
        public readonly Aggregate Cpu = new Aggregate(),
            Gpu = new Aggregate();
        public readonly SessionStats Loaded;
        public readonly ThermalSketch Chart = new ThermalSketch();
        public int Total,
            Warnings;
        string comparisonSource;
        public bool MixedSources { get; private set; }
        public string CpuBasis
        {
            get
            {
                if (MixedSources)
                    return "Mixed CPU sensors";
                switch (comparisonSource)
                {
                    case "NativePackage":
                        return "Built-in package / die";
                    case "NativeCore":
                        return "Built-in hottest core";
                    case "CoreTemp":
                        return "Core Temp";
                    case "LibrePackage":
                        return "Libre package";
                    case "LibreCore":
                        return "Libre hottest core";
                    default:
                        return Count > 0 ? "Legacy CPU reading" : "";
                }
            }
        }
        public DateTimeOffset Start,
            End;

        public SessionStats(bool all = true)
        {
            if (all)
                Loaded = new SessionStats(false);
        }

        public int Count
        {
            get { return Balanced.Count + Performance.Count; }
        }

        public void Add(Sample s, bool warning)
        {
            if (Total == 0)
                Start = s.Time;
            End = s.Time;
            Total++;
            Chart.Add(s);
            if (warning)
                Warnings++;
            Cpu.Add(s.CpuTemp);
            Gpu.Add(s.GpuTemp);
            if (s.Eligible)
            {
                string source = Sessions.KnownSource(s.SourceCode);
                if (comparisonSource == null)
                    comparisonSource = source;
                else if (comparisonSource != source)
                    MixedSources = true;
                (s.Plan == Plan.Balanced ? Balanced : Performance).Add(s);
            }
            if (Loaded != null && s.Gpu >= 50)
                Loaded.Add(s, warning);
        }

        public string Insight()
        {
            if (Count == 0)
                return "Plug in and run both fans at maximum for a plan comparison.";
            if (MixedSources)
                return "CPU sensor changed during this session. Repeat both plans with the same reading selected.";
            if (Math.Min(Balanced.Count, Performance.Count) < 30)
                return "Collect at least 30 full-speed samples on each plan. Repeat the same game scene.";
            if (!Fmt.Valid(Balanced.Load.Mean + Performance.Load.Mean))
                return "GPU load is unavailable. Check that both runs used a comparable workload.";
            if (
                Math.Abs(Balanced.Load.Mean - Performance.Load.Mean) > 10
                || Math.Abs(Balanced.CpuLoad.Mean - Performance.CpuLoad.Mean) > 10
            )
                return "Loads differ by over 10 percentage points. Repeat the same scene and frame cap.";
            double delta = Performance.Cpu.Mean - Balanced.Cpu.Mean;
            if (Math.Abs(delta) < .1)
                return "Average CPU readings differ by less than 0.1°C. Compare FPS in the game.";
            return "Performance averaged "
                + Fmt.C(Math.Abs(delta))
                + (delta > 0 ? " warmer" : " cooler")
                + " on the CPU in these samples. Check FPS separately.";
        }
    }

    internal sealed class Sessions
    {
        public const string Header =
            "time_local,windows_plan,firmware_mode,plugged_in,max_requested,fan1_rpm,fan2_rpm,hottest_core_C,gpu_C,gpu_load_pct,gpu_W,cpu_load_pct,ram_pct,download_KiBs,upload_KiBs,cpu_warning,comparison_sample,read_KiBs,write_KiBs,battery_pct,cpu_MHz,cpu_W,vram_MiB,alert_threshold_C,temperature_source,cpu_C,cpu_package_C";
        public SessionStats Stats = new SessionStats();
        public string PathName;
        public bool Recording;
        public string Error;
        readonly string directory;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public Sessions(string dir)
        {
            directory = dir;
        }

        static string Scalar(double value)
        {
            return Fmt.Valid(value) ? value.ToString("0.###", Fmt.Inv) : "";
        }

        // Logs accept only known sources, numeric values and enums. Never export device names.
        internal static string KnownSource(string value)
        {
            switch (value)
            {
                case "NativePackage":
                case "NativeCore":
                case "CoreTemp":
                case "LibrePackage":
                case "LibreCore":
                    return value;
                default:
                    return "";
            }
        }

        internal static string Encode(Sample s, int threshold)
        {
            return string.Join(
                ",",
                new[]
                {
                    s.Time.ToString("o", Fmt.Inv),
                    s.Plan.ToString(),
                    s.Mode < 0 ? "" : s.Mode.ToString(Fmt.Inv),
                    s.Ac.ToString(),
                    s.Max.ToString(),
                    s.FanA < 0 ? "" : s.FanA.ToString(Fmt.Inv),
                    s.FanB < 0 ? "" : s.FanB.ToString(Fmt.Inv),
                    Scalar(s.HottestCore),
                    Scalar(s.GpuTemp),
                    Scalar(s.Gpu),
                    Scalar(s.GpuWatts),
                    Scalar(s.Cpu),
                    Scalar(s.RamPc),
                    Scalar(s.Down / 1024),
                    Scalar(s.Up / 1024),
                    (s.AlertTemperature >= threshold).ToString(),
                    s.Eligible.ToString(),
                    Scalar(s.Read / 1024),
                    Scalar(s.Write / 1024),
                    Scalar(s.Battery),
                    Scalar(s.ClockMHz),
                    Scalar(s.CpuWatts),
                    Scalar(s.Vram / Fmt.MiB),
                    threshold.ToString(Fmt.Inv),
                    KnownSource(s.SourceCode),
                    Scalar(s.CpuTemp),
                    Scalar(s.PackageTemp),
                }
            );
        }

        public void Start()
        {
            Directory.CreateDirectory(directory);
            string name = "TrayScope-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", Fmt.Inv) + ".csv";
            string path = Path.Combine(directory, name);
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, Utf8))
                writer.WriteLine(Header);
            Stats = new SessionStats();
            PathName = path;
            Error = null;
            Recording = true;
        }

        public void Record(Sample s, int threshold)
        {
            if (!Recording)
                return;
            try
            {
                // Close after each row so a forced shutdown loses as little history as possible.
                using (
                    var stream = new FileStream(
                        PathName,
                        FileMode.Open,
                        FileAccess.Write,
                        FileShare.ReadWrite
                    )
                )
                {
                    stream.Seek(0, SeekOrigin.End);
                    byte[] bytes = Utf8.GetBytes(Encode(s, threshold) + "\r\n");
                    stream.Write(bytes, 0, bytes.Length);
                }
                Stats.Add(s, s.AlertTemperature >= threshold);
            }
            catch (Exception ex)
            {
                Recording = false;
                Error = "Recording paused. " + ex.Message;
            }
        }

        static double Number(string token, double max)
        {
            double n;
            return double.TryParse(token, NumberStyles.Float, Fmt.Inv, out n) && n >= 0 && n <= max
                ? n
                : double.NaN;
        }

        static int Integer(string tok)
        {
            int result;
            return int.TryParse(tok, NumberStyles.None, Fmt.Inv, out result) && result <= 16000
                ? result
                : -1;
        }

        public static SessionStats Load(string path)
        {
            var stats = new SessionStats();
            if (new FileInfo(path).Length > 128 * 1024 * 1024)
                throw new InvalidDataException("Choose a CSV under 128 MiB.");
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream, Utf8))
            {
                var header = reader.ReadLine();
                if (header == null)
                    throw new InvalidDataException("This CSV is empty.");
                string[] names = header.Split(',');
                if (
                    names.Length < 17
                    || names[0] != "time_local"
                    || names[7] != "hottest_core_C"
                    || names[16] != "comparison_sample"
                )
                    throw new InvalidDataException("Choose a TrayScope or Legion Cooling session CSV.");
                int cpu = Array.IndexOf(names, "cpu_C"),
                    package = Array.IndexOf(names, "cpu_package_C"),
                    source = Array.IndexOf(names, "temperature_source");
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length > 4096)
                        continue;
                    var a = line.Split(',');
                    if (a.Length != names.Length)
                        continue;
                    Sample s = new Sample();
                    if (!DateTimeOffset.TryParseExact(a[0], "o", Fmt.Inv, DateTimeStyles.None, out s.Time))
                        continue;
                    s.Plan =
                        a[1] == "Performance" ? Plan.Performance
                        : a[1] == "Balanced" ? Plan.Balanced
                        : Plan.Other;
                    s.Mode = Integer(a[2]);
                    s.Ac = a[3] == "True";
                    s.Max = a[4] == "True";
                    s.FanA = Integer(a[5]);
                    s.FanB = Integer(a[6]);
                    s.HottestCore = Number(a[7], 150);
                    s.CpuTemp = cpu < 0 ? s.HottestCore : Number(a[cpu], 150);
                    if (package >= 0)
                        s.PackageTemp = Number(a[package], 150);
                    if (source >= 0)
                        s.SourceCode = KnownSource(a[source]);
                    s.GpuTemp = Number(a[8], 150);
                    s.Gpu = Number(a[9], 100);
                    s.GpuWatts = Number(a[10], 3000);
                    s.Cpu = Number(a[11], 100);
                    s.Switching = a[16] != "True";
                    stats.Add(s, a[15] == "True");
                }
            }
            return stats;
        }
    }
}
