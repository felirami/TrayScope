using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TrayScope
{
    internal sealed class Tile
    {
        public Module Module;
        public bool Strip,
            Tray,
            Alternate;
        public Shape Shape;
        public string Color;
        public bool CanSwitch
        {
            get
            {
                return Module == Module.Cpu
                    || Module == Module.Gpu
                    || Module == Module.Sensors
                    || Module == Module.Network;
            }
        }
        public string Reading
        {
            get
            {
                if (Module == Module.Network)
                    return Alternate ? "Up" : "Down";
                if (Module == Module.Sensors)
                    return Alternate ? "Fan RPM" : "CPU °C";
                if (Module == Module.Cpu || Module == Module.Gpu)
                    return Alternate ? "Temp" : "Load";
                return Module == Module.Clock ? "Local"
                    : Module == Module.Bluetooth ? "Devices"
                    : Module == Module.Battery ? "Charge"
                    : "Usage";
            }
        }

        public double Metric(Sample sample)
        {
            if (!Alternate)
                return sample.Metric(Module);
            switch (Module)
            {
                case Module.Cpu:
                    return sample.CpuTemp;
                case Module.Gpu:
                    return sample.GpuTemp;
                case Module.Sensors:
                    return sample.FanA >= 0 && sample.FanB >= 0
                        ? Math.Min(sample.FanA, sample.FanB)
                        : double.NaN;
                case Module.Network:
                    return sample.Up;
                default:
                    return sample.Metric(Module);
            }
        }

        public Tile(Module module)
        {
            Module = module;
            Tray = module == Module.Sensors || module == Module.Cpu;
            Strip =
                module == Module.Cpu
                || module == Module.Gpu
                || module == Module.Memory
                || module == Module.Network
                || module == Module.Sensors
                || module == Module.Battery;
            Shape =
                module == Module.Memory ? Shape.Ring
                : module == Module.Cpu ? Shape.Bars
                : module == Module.Gpu || module == Module.Network ? Shape.Line
                : Shape.Number;
            Color = Catalog.Hues[(int)module];
        }
    }

    internal sealed class Preferences
    {
        internal static readonly string Root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TrayScope"
        );
        internal static readonly string LogRoot = Path.Combine(Root, "Sessions");
        internal static readonly string Settings = Path.Combine(Root, "settings.txt");
        public Theme Theme = Theme.System;
        public int Interval = 2,
            Range = 600,
            Threshold = 95;
        public bool Detailed = true,
            ShowStrip = true,
            StripOnTop = true,
            Logging,
            Alert = true,
            Hotkey,
            Bluetooth,
            StartSmall;
        public bool? NativeCpu;
        public bool PreferCore;
        public bool FanAlerts = true,
            Sensors = true,
            Processes = true,
            Gpu = true;
        public double StripX = double.NaN,
            StripY = double.NaN;
        public List<Tile> Tiles = Catalog.Widgets.Select(m => new Tile(m)).ToList();
        public List<string> Zones = new List<string>
        {
            "UTC",
            "Eastern Standard Time",
            "Tokyo Standard Time",
        };

        public void SetLayout(string name)
        {
            Tiles = Catalog.Widgets.Select(m => new Tile(m)).ToList();
            ShowStrip = true;
            Detailed = true;
            if (name == "Gaming")
            {
                foreach (Tile t in Tiles)
                {
                    t.Tray = t.Module == Module.Cpu || t.Module == Module.Gpu;
                    t.Strip = t.Tray || t.Module == Module.Sensors || t.Module == Module.Memory;
                    t.Alternate = t.Tray || t.Module == Module.Sensors;
                    if (t.Tray)
                        t.Shape = Shape.Number;
                }
                For(Module.Sensors).Shape = Shape.Bars;
            }
            else if (name == "Minimal")
            {
                Detailed = false;
                foreach (Tile t in Tiles)
                {
                    t.Tray = t.Module == Module.Cpu;
                    t.Strip = t.Tray || t.Module == Module.Memory || t.Module == Module.Network;
                }
            }
        }

        public Tile For(Module m)
        {
            return Tiles.FirstOrDefault(x => x.Module == m);
        }

        public string Hue(Module m)
        {
            Tile tile = For(m);
            return tile == null ? Catalog.Hues[(int)m] : tile.Color;
        }

        public static Preferences Load(string file)
        {
            var p = new Preferences();
            try
            {
                if (!File.Exists(file) || new FileInfo(file).Length > 65536)
                    return p;
                var map = new Dictionary<string, string>();
                foreach (string line in File.ReadLines(file))
                {
                    int at = line.IndexOf('=');
                    if (at > 0)
                        map[line.Substring(0, at)] = line.Substring(at + 1);
                }
                Func<string, string> get = k => map.ContainsKey(k) ? map[k] : "";
                Func<string, bool, bool> flag = (k, def) =>
                {
                    bool v;
                    return bool.TryParse(get(k), out v) ? v : def;
                };
                Theme theme;
                if (Enum.TryParse(get("theme"), out theme) && Enum.IsDefined(typeof(Theme), theme))
                    p.Theme = theme;
                int n;
                if (int.TryParse(get("interval"), out n) && new[] { 1, 2, 5, 10 }.Contains(n))
                    p.Interval = n;
                if (int.TryParse(get("range"), out n) && new[] { 60, 600, 3600 }.Contains(n))
                    p.Range = n;
                if (int.TryParse(get("threshold"), out n) && n >= 60 && n <= 105)
                    p.Threshold = n;
                p.Detailed = flag("detailed", true);
                p.ShowStrip = flag("strip", true);
                p.StripOnTop = flag("top", true);
                p.Logging = flag("logging", false);
                p.Alert = flag("alert", true);
                p.FanAlerts = flag("fanAlerts", true);
                p.Hotkey = flag("hotkey", false);
                p.Bluetooth = flag("bluetooth", false);
                p.Sensors = flag("sensors", true);
                bool enabled;
                if (bool.TryParse(get("nativeCpu"), out enabled))
                    p.NativeCpu = enabled;
                p.PreferCore = flag("preferCore", false);
                p.Gpu = flag("gpu", true);
                p.Processes = flag("processes", true);
                p.StartSmall = flag("small", false);
                double d;
                if (
                    double.TryParse(get("x"), System.Globalization.NumberStyles.Float, Fmt.Inv, out d)
                    && Math.Abs(d) < 100000
                )
                    p.StripX = d;
                if (
                    double.TryParse(get("y"), System.Globalization.NumberStyles.Float, Fmt.Inv, out d)
                    && Math.Abs(d) < 100000
                )
                    p.StripY = d;
                var order = get("order").Split(',');
                p.Tiles = p
                    .Tiles.OrderBy(t =>
                    {
                        int i = Array.IndexOf(order, t.Module.ToString());
                        return i < 0 ? 99 : i;
                    })
                    .ToList();
                foreach (Tile tile in p.Tiles)
                {
                    string[] a = get(tile.Module.ToString()).Split(',');
                    if (a.Length != 4 && a.Length != 5)
                        continue;
                    tile.Alternate = tile.CanSwitch && a.Length == 5 && a[4] == "1";
                    tile.Strip = a[0] == "1";
                    tile.Tray = a[1] == "1";
                    Shape style;
                    if (Enum.TryParse(a[2], out style) && Enum.IsDefined(typeof(Shape), style))
                        tile.Shape = style;
                    if (Catalog.Palette.Contains(a[3]) || Catalog.Hues.Contains(a[3]))
                        tile.Color = a[3];
                }
                if (map.ContainsKey("zones"))
                {
                    var ids = new HashSet<string>(TimeZoneInfo.GetSystemTimeZones().Select(z => z.Id));
                    p.Zones = get("zones").Split('|').Where(ids.Contains).Distinct().Take(6).ToList();
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return p;
        }

        public void Save(string file)
        {
            var lines = new List<string>
            {
                "theme=" + Theme,
                "interval=" + Interval,
                "range=" + Range,
                "threshold=" + Threshold,
                "strip=" + ShowStrip,
                "detailed=" + Detailed,
                "top=" + StripOnTop,
                "logging=" + Logging,
                "alert=" + Alert,
                "fanAlerts=" + FanAlerts,
                "hotkey=" + Hotkey,
                "bluetooth=" + Bluetooth,
                "sensors=" + Sensors,
                "nativeCpu=" + NativeCpu,
                "preferCore=" + PreferCore,
                "processes=" + Processes,
                "gpu=" + Gpu,
                "small=" + StartSmall,
                "x=" + StripX.ToString(Fmt.Inv),
                "y=" + StripY.ToString(Fmt.Inv),
                "order=" + string.Join(",", Tiles.Select(t => t.Module.ToString())),
                "zones=" + string.Join("|", Zones),
            };
            foreach (Tile t in Tiles)
                lines.Add(
                    t.Module
                        + "="
                        + (t.Strip ? "1" : "0")
                        + ","
                        + (t.Tray ? "1" : "0")
                        + ","
                        + t.Shape
                        + ","
                        + t.Color
                        + ","
                        + (t.Alternate ? "1" : "0")
                );
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllLines(temp, lines, new UTF8Encoding(false));
            if (File.Exists(file))
                File.Replace(temp, file, null);
            else
                File.Move(temp, file);
        }
    }
}
