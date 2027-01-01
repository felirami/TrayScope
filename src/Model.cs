using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TrayScope
{
    internal enum Module
    {
        Overview,
        Cpu,
        Gpu,
        Memory,
        Storage,
        Network,
        Battery,
        Sensors,
        Bluetooth,
        Clock,
        Sessions,
        Preferences,
    }

    internal enum Shape
    {
        Number,
        Line,
        Bars,
        Ring,
        Dot,
    }

    internal enum Theme
    {
        System,
        Light,
        Dark,
    }

    internal enum Plan
    {
        Other,
        Balanced,
        Performance,
    }

    internal enum Cooling
    {
        Automatic,
        Maximum,
    }

    internal static class Catalog
    {
        internal const string Version = "0.2.0";
        internal static readonly Module[] All = (Module[])Enum.GetValues(typeof(Module));
        internal static readonly Module[] Widgets = All.Where(m =>
                m > Module.Overview && m < Module.Sessions
            )
            .ToArray();
        internal static readonly string[] Names =
        {
            "Overview",
            "CPU",
            "GPU",
            "Memory",
            "Storage",
            "Network",
            "Battery",
            "Sensors",
            "Bluetooth",
            "Clock",
            "Sessions",
            "Settings",
        };
        internal static readonly string[] Short =
        {
            "All",
            "CPU",
            "GPU",
            "RAM",
            "Disk",
            "Net",
            "Power",
            "Temp",
            "BT",
            "Time",
            "Logs",
            "Setup",
        };
        internal static readonly string[] Hues =
        {
            "#63D6CD",
            "#56AEFF",
            "#AB91FF",
            "#FFB65E",
            "#EE8BC2",
            "#47D4B2",
            "#85D577",
            "#FF8067",
            "#738FFF",
            "#65D3E5",
            "#62D8BB",
            "#95AADA",
        };
        internal static readonly string[] Palette =
        {
            "#56AEFF",
            "#AB91FF",
            "#47D4B2",
            "#FFB65E",
            "#EE8BC2",
            "#FF8067",
            "#85D577",
            "#65D3E5",
        };

        internal static string Name(Module m)
        {
            return Names[(int)m];
        }

        internal static string Tag(Module m)
        {
            return Short[(int)m];
        }
    }

    internal static class Fmt
    {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public const double GiB = 1073741824.0,
            MiB = 1048576.0;
        public const string Missing = "—";

        public static bool Valid(double x)
        {
            return !double.IsNaN(x) && !double.IsInfinity(x);
        }

        public static string Num(double x, string format = "0.#")
        {
            return Valid(x) ? x.ToString(format, Inv) : Missing;
        }

        public static string Unit(double x, string unit, string format = "0.#")
        {
            return Valid(x) ? Num(x, format) + unit : Missing;
        }

        public static string Pc(double x)
        {
            return Unit(x, "%", "0");
        }

        public static string C(double x)
        {
            return Unit(x, "°C", "0.#");
        }

        public static string Bytes(double x)
        {
            if (!Valid(x) || x < 0)
                return Missing;
            string[] suffix = { " B", " KiB", " MiB", " GiB", " TiB", " PiB" };
            int i = 0;
            while (x >= 1024 && i < suffix.Length - 1)
            {
                x /= 1024;
                i++;
            }
            return Unit(x, suffix[i], i == 0 || x >= 100 ? "0" : "0.#");
        }

        public static string Speed(double x)
        {
            return Valid(x) && x >= 0 ? Bytes(x) + "/s" : Missing;
        }

        public static string Elapsed(TimeSpan t)
        {
            if (t.TotalSeconds < 0)
                return Missing;
            if (t.TotalDays >= 1)
                return t.Days + "d " + t.Hours + "h";
            return t.TotalHours >= 1
                ? t.Hours + "h " + t.Minutes + "m"
                : t.Minutes + "m " + t.Seconds + "s";
        }

        public static double Clamp(double x, double min, double max)
        {
            return Math.Max(min, Math.Min(max, x));
        }

        public static string Shorten(string s, int n)
        {
            if (string.IsNullOrEmpty(s))
                return Missing;
            return s.Length <= n ? s : s.Substring(0, Math.Max(1, n - 1)) + "…";
        }
    }

    internal sealed class TaskUsage
    {
        public string Name;
        public int Id;
        public double Cpu,
            Ram;
    }

    internal sealed class Volume
    {
        public string Name;
        public double Free,
            Size;
        public double Used
        {
            get { return Size - Free; }
        }
    }

    internal sealed class Link
    {
        public string Name;
        public double Down,
            Up,
            Capacity;
    }

    internal sealed class Peripheral
    {
        public string Name;
        public int Battery = -1;
    }

    internal sealed class Sample
    {
        const double NA = double.NaN;
        public DateTimeOffset Time = DateTimeOffset.Now;
        public double Cpu = NA,
            CpuTemp = NA,
            HottestCore = NA,
            PackageTemp = NA,
            ClockMHz = NA,
            CpuWatts = NA;
        public double[] CoreLoad = new double[0],
            CoreTemp = new double[0];
        public string CpuName = "",
            GpuName = "",
            TempSource = "",
            SourceCode = "",
            PackageKind = "",
            SensorNote = "",
            GpuSource = "";
        public int Threads,
            Processes;
        public TimeSpan Uptime;
        public double Gpu = NA,
            GpuTemp = NA,
            GpuWatts = NA,
            GpuMHz = NA,
            Vram = NA,
            VramMax = NA;
        public double Ram = NA,
            RamMax = NA,
            Commit = NA,
            CommitMax = NA,
            Cache = NA;
        public double RamPc
        {
            get { return RamMax > 0 ? Ram * 100 / RamMax : NA; }
        }
        public double Read = NA,
            Write = NA,
            Disk = NA,
            DiskMax = NA;
        public double DiskPc
        {
            get { return DiskMax > 0 ? Disk * 100 / DiskMax : NA; }
        }
        public double Down = NA,
            Up = NA,
            Received,
            Sent;
        public double Battery = NA,
            BatterySeconds = NA,
            BatteryFull = NA,
            BatteryRemaining = NA;
        public double BatteryRate = NA,
            BatteryDesign = NA,
            Cycles = NA;
        public bool Ac,
            Charging,
            Discharging;
        public Plan Plan;
        public string PowerName = "";
        public bool? Max;
        public int Mode = -1,
            FanA = -1,
            FanB = -1;
        public string FirmwareNote = "";
        public bool Switching;
        public List<Volume> Volumes = new List<Volume>();
        public List<Link> Links = new List<Link>();
        public List<TaskUsage> Busy = new List<TaskUsage>(),
            Large = new List<TaskUsage>();
        public List<Peripheral> Devices = new List<Peripheral>();
        public bool BluetoothKnown;

        // The plotted value is a preference. A warmer exposed sensor still triggers an alert.
        public double AlertTemperature
        {
            get
            {
                double highest = CpuTemp;
                if (Fmt.Valid(PackageTemp) && (!Fmt.Valid(highest) || PackageTemp > highest))
                    highest = PackageTemp;
                if (Fmt.Valid(HottestCore) && (!Fmt.Valid(highest) || HottestCore > highest))
                    highest = HottestCore;
                return highest;
            }
        }
        public bool Eligible
        {
            get
            {
                return !Switching
                    && Ac
                    && Max == true
                    && Mode == 255
                    && Math.Min(FanA, FanB) >= 5100
                    && Fmt.Valid(CpuTemp)
                    && Fmt.Valid(GpuTemp)
                    && (Plan == Plan.Balanced || Plan == Plan.Performance);
            }
        }
        public string FanText
        {
            get { return FanA < 0 || FanB < 0 ? Fmt.Missing : FanA + " / " + FanB + " RPM"; }
        }
        public string Supply
        {
            get
            {
                return Charging ? "Charging"
                    : Discharging ? "On battery"
                    : Ac ? "Plugged in"
                    : "Offline";
            }
        }

        public double Metric(Module m)
        {
            switch (m)
            {
                case Module.Cpu:
                    return Cpu;
                case Module.Gpu:
                    return Gpu;
                case Module.Memory:
                    return RamPc;
                case Module.Storage:
                    return DiskPc;
                case Module.Network:
                    return Down;
                case Module.Battery:
                    return Battery;
                case Module.Sensors:
                    return CpuTemp;
                case Module.Bluetooth:
                    return BluetoothKnown ? (Devices == null ? DeviceCount : Devices.Count) : NA;
                case Module.Clock:
                    return Time.Minute;
                default:
                    return NA;
            }
        }

        public string Value(Module m)
        {
            switch (m)
            {
                case Module.Sensors:
                    return Fmt.Unit(CpuTemp, "°C", "0");
                case Module.Network:
                    return Fmt.Speed(Down);
                case Module.Clock:
                    return Time.ToString("HH:mm", Fmt.Inv);
                case Module.Bluetooth:
                    return Fmt.Num(Metric(m));
                default:
                    return Fmt.Pc(Metric(m));
            }
        }

        // Don't retain per-process names or full inventory in the chart buffer.
        public Sample ChartCopy()
        {
            Sample s = (Sample)MemberwiseClone();
            s.Busy = s.Large = null;
            s.Volumes = null;
            s.Links = null;
            s.CoreTemp = s.CoreLoad = null;
            s.Devices = null;
            s.DeviceCount = BluetoothKnown ? Devices.Count : -1;
            return s;
        }

        public int DeviceCount = -1;
    }
}
