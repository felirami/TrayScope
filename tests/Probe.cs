using System;
using System.Linq;
using System.Threading;

namespace TrayScope
{
    // Local read-only smoke check. Never prints process, adapter, Bluetooth or user names.
    internal static class Probe
    {
        static int Main()
        {
            using (var monitor = new Monitor())
            {
                Console.WriteLine("Legion match {0}, elevated {1}", Legion.Matched, Legion.Elevated);
                for (int i = 0; i < 4; i++)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var s = monitor.Read(true, true, true, false);
                    Console.WriteLine(
                        "CPU {0} / {1} at {2} MHz, {3} W, {4} threads, {5} temperatures, {6} tasks. GPU {7}, {8}, {9} W. RAM {10} / {11}. Disk {12} read {13}. Down {14}. Power {15} {16} / {17}. Fans {18} {19} {20}. {21} ms.",
                        Fmt.Pc(s.Cpu),
                        Fmt.C(s.CpuTemp),
                        Fmt.Num(s.ClockMHz),
                        Fmt.Num(s.CpuWatts),
                        s.CoreLoad.Length,
                        s.CoreTemp.Length,
                        s.Busy.Count,
                        Fmt.Pc(s.Gpu),
                        Fmt.C(s.GpuTemp),
                        Fmt.Num(s.GpuWatts),
                        Fmt.Pc(s.RamPc),
                        Fmt.Bytes(s.RamMax),
                        Fmt.Pc(s.DiskPc),
                        Fmt.Speed(s.Read),
                        Fmt.Speed(s.Down),
                        Fmt.Pc(s.Battery),
                        Fmt.Num(s.BatteryFull),
                        Fmt.Num(s.BatteryDesign),
                        s.FanText,
                        s.Mode,
                        s.Plan,
                        watch.ElapsedMilliseconds
                    );
                    foreach (var error in monitor.Errors)
                        Console.WriteLine(error.Key + " " + error.Value);
                    if (i != 3)
                        Thread.Sleep(1400);
                }
                return monitor.Errors.Count > 0 ? 1 : 0;
            }
        }
    }
}
