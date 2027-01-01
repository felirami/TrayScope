using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TrayScope
{
    internal sealed class Tray : IDisposable
    {
        // Make a private copy before destroying the temporary Win32 icon handle.
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr handle);

        internal static Icon Draw(Tile tile, Sample now, List<Sample> history, bool hot)
        {
            var m = tile.Module;
            var accent = ColorTranslator.FromHtml(hot && m == Module.Sensors ? "#FF765D" : tile.Color);
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            using (var ink = new SolidBrush(accent))
            using (var fg = new SolidBrush(Color.FromArgb(15, 22, 34)))
            using (var pen = new Pen(accent, 3.3f))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.FillEllipse(fg, 0, 0, 32, 32);
                double value = tile.Metric(now);
                var points = history
                    .Skip(Math.Max(0, history.Count - 12))
                    .Select(s => tile.Metric(s))
                    .ToArray();
                var shape = tile.Shape;
                double cap =
                    m == Module.Network ? Math.Max(1, points.Where(Fmt.Valid).DefaultIfEmpty(0).Max())
                    : m == Module.Clock ? 60
                    : m == Module.Bluetooth ? 8
                    : m == Module.Sensors && tile.Alternate ? 5400
                    : 100;
                if (!Fmt.Valid(value))
                    shape = Shape.Number;
                if (m == Module.Clock && shape == Shape.Number)
                {
                    g.DrawEllipse(pen, 2, 2, 28, 28);
                    double minute = now.Time.Minute * Math.PI / 30;
                    double hour = (now.Time.Hour + now.Time.Minute / 60.0) * Math.PI / 6;
                    g.DrawLine(pen, 16, 16, 16 + (float)Math.Sin(hour) * 7, 16 - (float)Math.Cos(hour) * 7);
                    g.DrawLine(
                        pen,
                        16,
                        16,
                        16 + (float)Math.Sin(minute) * 10,
                        16 - (float)Math.Cos(minute) * 10
                    );
                }
                else if (shape == Shape.Dot)
                {
                    int r = 6 + (int)(8 * Fmt.Clamp(value / cap, 0, 1));
                    g.FillEllipse(ink, 16 - r, 16 - r, 2 * r, 2 * r);
                }
                else if (shape == Shape.Ring)
                {
                    using (var track = new Pen(Color.FromArgb(79, 92, 109), 4))
                        g.DrawEllipse(track, 4, 4, 24, 24);
                    g.DrawArc(pen, 4, 4, 24, 24, -90, (float)(359.9 * Fmt.Clamp(value / cap, 0, 1)));
                }
                else if (shape == Shape.Line || shape == Shape.Bars)
                {
                    g.Clear(fg.Color);
                    var data =
                        shape == Shape.Bars && m == Module.Cpu && !tile.Alternate && now.CoreLoad.Length > 0
                            ? now.CoreLoad
                            : points;
                    if (data.Length > 0)
                    {
                        PointF? previous = null;
                        float step = 28f / data.Length;
                        for (int i = 0; i < data.Length; i++)
                        {
                            if (!Fmt.Valid(data[i]))
                            {
                                previous = null;
                                continue;
                            }
                            var p = new PointF(
                                2 + (i + .5f) * step,
                                28 - (float)(24 * Fmt.Clamp(data[i] / cap, 0, 1))
                            );
                            if (shape == Shape.Bars)
                                g.FillRectangle(
                                    ink,
                                    p.X - step * .38f,
                                    p.Y,
                                    Math.Max(1, step * .76f),
                                    30 - p.Y
                                );
                            else if (previous.HasValue)
                                g.DrawLine(pen, previous.Value, p);
                            else
                                g.FillEllipse(ink, p.X - 1.5f, p.Y - 1.5f, 3, 3);
                            previous = p;
                        }
                    }
                }
                else
                {
                    g.Clear(accent);
                    string str = Fmt.Num(value, "0");
                    if (m == Module.Network && Fmt.Valid(value))
                        str =
                            value >= Fmt.MiB ? Fmt.Num(Math.Min(99, value / Fmt.MiB), "0") + "M"
                            : value >= 1024 ? Fmt.Num(Math.Min(99, value / 1024), "0") + "K"
                            : "0K";
                    if (m == Module.Sensors && tile.Alternate && Fmt.Valid(value))
                        str = Fmt.Num(value / 1000, "0.0");
                    if (m == Module.Clock)
                        str = now.Time.ToString("mm", Fmt.Inv);
                    using (
                        var font = new Font(
                            "Segoe UI",
                            str.Length > 2 ? 16 : 22,
                            FontStyle.Bold,
                            GraphicsUnit.Pixel
                        )
                    )
                    using (
                        var fmt = new StringFormat
                        {
                            Alignment = StringAlignment.Center,
                            LineAlignment = StringAlignment.Center,
                            FormatFlags = StringFormatFlags.NoWrap,
                        }
                    )
                        g.DrawString(str, font, fg, new RectangleF(-3, -1, 38, 33), fmt);
                }
                var handle = bmp.GetHicon();
                try
                {
                    return (Icon)Icon.FromHandle(handle).Clone();
                }
                finally
                {
                    DestroyIcon(handle);
                }
            }
        }

        sealed class Entry : IDisposable
        {
            public NotifyIcon Icon;
            public Icon Last;
            public Tile Tile;

            public void Dispose()
            {
                Icon.Visible = false;
                Icon.Dispose();
                if (Last != null)
                    Last.Dispose();
            }
        }

        readonly List<Entry> entries = new List<Entry>();
        readonly State state;
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly Icon mark;

        public Tray(State s)
        {
            state = s;
            mark = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
            menu.ShowImageMargin = false;
            menu.Opening += delegate
            {
                BuildMenu();
            };
        }

        void BuildMenu()
        {
            while (menu.Items.Count > 0)
            {
                var old = menu.Items[0];
                menu.Items.RemoveAt(0);
                old.Dispose();
            }
            var s = state;
            menu.Items.Add(
                "Open TrayScope",
                null,
                delegate
                {
                    s.Open(Module.Overview);
                }
            );
            menu.Items.Add(
                s.Pref.ShowStrip ? "Hide floating strip" : "Show floating strip",
                null,
                delegate
                {
                    s.ToggleStrip();
                }
            );
            menu.Items.Add(
                "Customize widgets",
                null,
                delegate
                {
                    s.GoSettings("Widgets");
                }
            );
            menu.Items.Add(new ToolStripSeparator());
            if (s.CanControl)
            {
                bool max = s.Now.Max == true;
                menu
                    .Items.Add(
                        max ? "Automatic fans" : "Maximum fans",
                        null,
                        delegate
                        {
                            s.Control(null, max ? Cooling.Automatic : Cooling.Maximum);
                        }
                    )
                    .Enabled = !s.Working;
                var next = s.Now.Plan == Plan.Balanced ? Plan.Performance : Plan.Balanced;
                menu
                    .Items.Add(
                        "Switch to " + next,
                        null,
                        delegate
                        {
                            s.Control(next, null);
                        }
                    )
                    .Enabled = !s.Working;
            }
            menu.Items.Add(
                s.Log.Recording ? "Pause logging" : "Start or resume logging",
                null,
                delegate
                {
                    s.ToggleLog();
                }
            );
            menu.Items.Add(
                "Compare sessions",
                null,
                delegate
                {
                    s.Open(Module.Sessions);
                }
            );
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(
                "Exit TrayScope",
                null,
                delegate
                {
                    s.Exit();
                }
            );
        }

        public void Sync()
        {
            var desired = state.Pref.Tiles.Where(t => t.Tray).ToList();
            if (
                entries.Count == Math.Max(1, desired.Count)
                && entries
                    .Where(x => x.Tile != null)
                    .Select(x => x.Tile.Module)
                    .SequenceEqual(desired.Select(x => x.Module))
            )
            {
                for (int i = 0; i < desired.Count; i++)
                    entries[i].Tile = desired[i];
                Refresh();
                return;
            }
            foreach (var entry in entries)
                entry.Dispose();
            entries.Clear();
            if (desired.Count == 0)
                desired.Add(null);
            foreach (var tile in desired)
            {
                var current = tile;
                var icon = new NotifyIcon { ContextMenuStrip = menu, Text = "TrayScope" };
                icon.MouseClick += delegate(object sender, MouseEventArgs args)
                {
                    if (args.Button != MouseButtons.Left)
                        return;
                    if (current == null)
                        state.Open(Module.Overview);
                    else
                        state.Popup(current.Module);
                };
                entries.Add(new Entry { Tile = tile, Icon = icon });
            }
            Refresh();
            foreach (var entry in entries)
                entry.Icon.Visible = true;
        }

        public void Refresh()
        {
            foreach (var entry in entries)
            {
                if (entry.Tile == null)
                {
                    entry.Icon.Icon = mark;
                    continue;
                }
                var t = entry.Tile;
                var n = state.Now;
                var next = Draw(t, n, state.History, state.Hot && state.Pref.Alert);
                var old = entry.Last;
                entry.Icon.Icon = next;
                entry.Last = next;
                if (old != null)
                    old.Dispose();
                string value =
                    t.Module == Module.Network ? "↓ " + Fmt.Speed(n.Down) + "  ↑ " + Fmt.Speed(n.Up)
                    : t.Module == Module.Sensors
                        ? (
                            t.Alternate
                                ? n.FanText
                                : "CPU " + Fmt.C(n.CpuTemp) + "  GPU " + Fmt.C(n.GpuTemp)
                        )
                    : t.Alternate ? Fmt.C(t.Metric(n)) + "   " + n.Value(t.Module)
                    : n.Value(t.Module);
                entry.Icon.Text = Fmt.Shorten("TrayScope · " + Catalog.Name(t.Module) + "   " + value, 62);
            }
        }

        public void Notify(string title, string message, bool alert)
        {
            if (entries.Count > 0)
                entries[0]
                    .Icon.ShowBalloonTip(
                        6000,
                        title,
                        message,
                        alert ? ToolTipIcon.Warning : ToolTipIcon.Info
                    );
        }

        public void Dispose()
        {
            foreach (var item in entries)
                item.Dispose();
            menu.Dispose();
            mark.Dispose();
        }
    }
}
