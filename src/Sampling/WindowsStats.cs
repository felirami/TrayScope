using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace TrayScope
{
    internal sealed class WindowsStats
    {
        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [DllImport("kernel32.dll")]
        static extern ulong GetTickCount64();

        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref Memory m);

        [DllImport("psapi.dll")]
        static extern bool GetPerformanceInfo(out Info info, int size);

        [DllImport("powrprof.dll")]
        static extern uint CallNtPowerInformation(
            int level,
            IntPtr input,
            int bytes,
            out Power data,
            int size
        );

        [StructLayout(LayoutKind.Sequential)]
        struct Memory
        {
            public uint Length,
                Load;
            public ulong Total,
                Free,
                PageTotal,
                PageFree,
                Virtual,
                AvailVirtual,
                Extended;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Info
        {
            public uint Length;
            public ulong Commit,
                Limit,
                Peak,
                Total,
                Free,
                Cache,
                Kernel,
                Paged,
                NonPaged,
                Page;
            public uint Handles,
                Processes,
                Threads;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Power
        {
            public byte OnAc,
                Present,
                Charging,
                Discharging,
                Spare1,
                Spare2,
                Spare3,
                MaxCharge;
            public uint Full,
                Remaining;
            public int Rate;
            public uint Estimate,
                Default1,
                Default2;
        }

        sealed class Traffic
        {
            public long Received,
                Sent;
            public double At;
        }

        sealed class ProcessTime
        {
            public string Name;
            public double Seconds;
        }

        readonly Stopwatch timer = Stopwatch.StartNew();
        Dictionary<string, Traffic> previous = new Dictionary<string, Traffic>();
        Dictionary<int, ProcessTime> previousProcesses = new Dictionary<int, ProcessTime>();
        long prevIdle,
            prevTotal;
        double lastProcesses = -100,
            lastVolumes = -100,
            lastBattery = -1000;
        double received,
            sent;
        string cpu;
        List<Volume> volumes = new List<Volume>();
        List<TaskUsage> busy = new List<TaskUsage>(),
            large = new List<TaskUsage>();
        double design = double.NaN,
            cycles = double.NaN;

        public WindowsStats()
        {
            cpu = Convert
                .ToString(
                    Registry.GetValue(
                        @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                        "ProcessorNameString",
                        "Processor"
                    )
                )
                .Trim();
        }

        public void Basics(Sample s)
        {
            s.Uptime = TimeSpan.FromMilliseconds(GetTickCount64());
            s.CpuName = cpu;
            s.Threads = Environment.ProcessorCount;
            long idle,
                kernel,
                user;
            if (GetSystemTimes(out idle, out kernel, out user))
            {
                long total = kernel + user;
                if (prevTotal > 0 && total > prevTotal)
                    s.Cpu = Fmt.Clamp(
                        100.0 * (total - prevTotal - idle + prevIdle) / (total - prevTotal),
                        0,
                        100
                    );
                prevIdle = idle;
                prevTotal = total;
            }
            var m = new Memory { Length = (uint)Marshal.SizeOf(typeof(Memory)) };
            if (GlobalMemoryStatusEx(ref m))
            {
                s.RamMax = m.Total;
                s.Ram = m.Total - m.Free;
            }
            Info info;
            if (GetPerformanceInfo(out info, Marshal.SizeOf(typeof(Info))))
            {
                s.Processes = (int)info.Processes;
                s.Commit = info.Commit * info.Page;
                s.CommitMax = info.Limit * info.Page;
                s.Cache = info.Cache * info.Page;
            }
        }

        public void Tasks(Sample s)
        {
            double now = timer.Elapsed.TotalSeconds,
                dt = now - lastProcesses;
            if (dt >= 3)
            {
                var all = new List<TaskUsage>();
                var next = new Dictionary<int, ProcessTime>();
                foreach (Process process in Process.GetProcesses())
                    using (process)
                    {
                        try
                        {
                            int id = process.Id;
                            if (id < 5)
                                continue;
                            string name = process.ProcessName;
                            var item = new TaskUsage
                            {
                                Id = id,
                                Name = name,
                                Ram = process.WorkingSet64,
                                Cpu = double.NaN,
                            };
                            all.Add(item);
                            double seconds = process.TotalProcessorTime.TotalSeconds;
                            ProcessTime old;
                            if (
                                previousProcesses.TryGetValue(id, out old)
                                && old.Name == name
                                && seconds >= old.Seconds
                            )
                                item.Cpu = Math.Min(
                                    100,
                                    (seconds - old.Seconds) * 100 / (dt * Environment.ProcessorCount)
                                );
                            next[id] = new ProcessTime { Name = name, Seconds = seconds };
                        }
                        catch (Exception) { } // A process can exit or deny access while being sampled.
                    }
                previousProcesses = next;
                lastProcesses = now;
                busy = all.Where(p => Fmt.Valid(p.Cpu)).OrderByDescending(p => p.Cpu).Take(7).ToList();
                large = all.OrderByDescending(p => p.Ram).Take(7).ToList();
            }
            s.Busy = busy;
            s.Large = large;
        }

        public void Disks(Sample s)
        {
            double now = timer.Elapsed.TotalSeconds;
            if (now - lastVolumes >= 10)
            {
                var next = new List<Volume>();
                foreach (var d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (d.DriveType != DriveType.Fixed || !d.IsReady || d.TotalSize <= 0)
                            continue;
                        next.Add(
                            new Volume
                            {
                                Name = d.Name,
                                Free = d.TotalFreeSpace,
                                Size = d.TotalSize,
                            }
                        );
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                volumes = next;
                lastVolumes = now;
            }
            s.Volumes = volumes;
            if (volumes.Count == 0)
                return;
            s.Disk = volumes.Sum(v => v.Used);
            s.DiskMax = volumes.Sum(v => v.Size);
        }

        public void Network(Sample s)
        {
            var next = new Dictionary<string, Traffic>();
            double now = timer.Elapsed.TotalSeconds;
            double down = 0,
                up = 0;
            bool valid = false;
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (
                    n.OperationalStatus != OperationalStatus.Up
                    || n.NetworkInterfaceType == NetworkInterfaceType.Loopback
                    || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel
                )
                    continue;
                try
                {
                    var stats = n.GetIPStatistics();
                    var current = new Traffic
                    {
                        Received = stats.BytesReceived,
                        Sent = stats.BytesSent,
                        At = now,
                    };
                    next[n.Id] = current;
                    var link = new Link
                    {
                        Name = n.Name,
                        Capacity = n.Speed,
                        Down = double.NaN,
                        Up = double.NaN,
                    };
                    Traffic old;
                    if (
                        previous.TryGetValue(n.Id, out old)
                        && now - old.At > .1
                        && current.Received >= old.Received
                        && current.Sent >= old.Sent
                    )
                    {
                        long bytesIn = current.Received - old.Received,
                            bytesOut = current.Sent - old.Sent;
                        link.Down = bytesIn / (now - old.At);
                        link.Up = bytesOut / (now - old.At);
                        received += bytesIn;
                        sent += bytesOut;
                        down += link.Down;
                        up += link.Up;
                        valid = true;
                    }
                    s.Links.Add(link);
                }
                catch (NetworkInformationException) { }
            }
            previous = next;
            if (valid)
            {
                s.Down = down;
                s.Up = up;
            }
            s.Received = received;
            s.Sent = sent;
        }

        static double BatteryProperty(string table, string prop)
        {
            try
            {
                using (
                    var q = new ManagementObjectSearcher(@"root\WMI", "SELECT " + prop + " FROM " + table)
                )
                using (var rows = q.Get())
                {
                    foreach (ManagementObject row in rows)
                        using (row)
                        {
                            if (row[prop] != null)
                                return Convert.ToDouble(row[prop]);
                        }
                }
            }
            catch (Exception) { }
            return double.NaN;
        }

        public void Battery(Sample s)
        {
            var sys = System.Windows.Forms.SystemInformation.PowerStatus;
            s.Ac = sys.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
            if ((sys.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) != 0)
                return;
            if (sys.BatteryLifePercent >= 0 && sys.BatteryLifePercent <= 1)
                s.Battery = sys.BatteryLifePercent * 100;
            if (sys.BatteryLifeRemaining >= 0)
                s.BatterySeconds = sys.BatteryLifeRemaining;
            Power p;
            if (
                CallNtPowerInformation(5, IntPtr.Zero, 0, out p, Marshal.SizeOf(typeof(Power))) == 0
                && p.Present != 0
            )
            {
                s.Charging = p.Charging != 0;
                s.Discharging = p.Discharging != 0;
                if (p.Full > 0 && p.Full < 1000000 && p.Remaining <= p.Full)
                {
                    s.BatteryFull = p.Full / 1000.0;
                    s.BatteryRemaining = p.Remaining / 1000.0;
                }
                if (Math.Abs((long)p.Rate) < 1000000 && p.Rate != -1)
                    s.BatteryRate = p.Rate / 1000.0;
                if (p.Estimate > 0 && p.Estimate < 604800 && s.Discharging)
                    s.BatterySeconds = p.Estimate;
            }
            if (timer.Elapsed.TotalSeconds - lastBattery > 900)
            {
                design = BatteryProperty("BatteryStaticData", "DesignedCapacity") / 1000.0;
                cycles = BatteryProperty("BatteryCycleCount", "CycleCount");
                lastBattery = timer.Elapsed.TotalSeconds;
            }
            if (design > 0 && design < 1000)
                s.BatteryDesign = design;
            if (cycles >= 0 && cycles < 100000)
                s.Cycles = cycles;
        }
    }
}
