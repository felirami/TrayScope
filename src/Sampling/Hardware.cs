using System;
using System.Collections.Generic;
using System.IO.MemoryMappedFiles;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace TrayScope
{
    // Core Temp's documented shared-memory layout. Never execute a binary from the sensor folder.
    internal static class CoreTemp
    {
        public static bool Read(Sample sample)
        {
            try
            {
                using (
                    var map = MemoryMappedFile.OpenExisting(
                        "CoreTempMappingObject",
                        MemoryMappedFileRights.Read
                    )
                )
                using (var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                    return Parse(view, sample);
            }
            catch (Exception)
            {
                return false;
            } // Optional, can disappear between samples
        }

        internal static bool Parse(System.IO.UnmanagedMemoryAccessor view, Sample s)
        {
            if (view.Capacity < 2686)
                return false;
            int cores = view.ReadInt32(1536),
                sockets = view.ReadInt32(1540);
            if (cores < 1 || cores > 256 || sockets != 1 || view.ReadByte(2685) != 0)
                return false;
            bool fahrenheit = view.ReadByte(2684) != 0;
            double[] temps = new double[cores];
            double peak = double.NaN;
            for (int i = 0; i < cores; i++)
            {
                double value = view.ReadSingle(1544 + 4 * i);
                if (fahrenheit)
                    value = (value - 32) * 5 / 9;
                if (!(value > 0 && value < 150))
                    value = double.NaN;
                temps[i] = value;
                if (Fmt.Valid(value) && (!Fmt.Valid(peak) || value > peak))
                    peak = value;
            }
            if (!Fmt.Valid(peak))
                return false;
            s.CoreTemp = temps;
            s.CpuTemp = peak;
            s.HottestCore = peak;
            s.SourceCode = "CoreTemp";
            s.TempSource = "Core Temp · hottest core";
            double mhz = view.ReadSingle(2572);
            if (mhz > 0 && mhz < 15000)
                s.ClockMHz = mhz;
            if (view.Capacity >= 3208 && view.ReadByte(2687) == 1 && view.ReadInt32(2688) >= 2)
            {
                double watts = view.ReadSingle(3204);
                if (watts > 0 && watts < 2000)
                    s.CpuWatts = watts;
            }
            return true;
        }
    }

    // LibreHardwareMonitor is optional and runs separately. Query its local WMI provider only.
    internal sealed class LibreSensors
    {
        private DateTime nextCheck;
        private bool seen;

        public void Read(Sample s, bool preferCore)
        {
            if (DateTime.UtcNow < nextCheck)
                return;
            try
            {
                var options = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(2) };
                using (
                    var search = new ManagementObjectSearcher(
                        new ManagementScope(@"root\LibreHardwareMonitor"),
                        new ObjectQuery(
                            "SELECT SensorType, Identifier, Name, Value FROM Sensor WHERE SensorType='Temperature' OR SensorType='Power'"
                        ),
                        options
                    )
                )
                using (var rows = search.Get())
                {
                    double core = double.NaN,
                        package = double.NaN;
                    foreach (ManagementBaseObject row in rows)
                        using (row)
                        {
                            if (row["Value"] == null)
                                continue;
                            string id = (row["Identifier"] as string ?? "").ToLowerInvariant();
                            string name = (row["Name"] as string ?? "").ToLowerInvariant();
                            double v = Convert.ToDouble(row["Value"]);
                            bool cpu = id.Contains("cpu/"),
                                temp = (string)row["SensorType"] == "Temperature";
                            if (
                                cpu
                                && !temp
                                && name.Contains("package")
                                && v > 0
                                && v < 2000
                                && !Fmt.Valid(s.CpuWatts)
                            )
                                s.CpuWatts = v;
                            if (
                                !temp
                                || !(v > 0 && v < 150)
                                || name.Contains("distance")
                                || name.Contains("tjmax")
                            )
                                continue;
                            if (
                                cpu
                                && (
                                    name.Contains("package")
                                    || name.Contains("tctl")
                                    || name.Contains("tdie")
                                )
                            )
                                package = v;
                            else if (cpu && name.Contains("core") && (!Fmt.Valid(core) || v > core))
                                core = v;
                            if (id.Contains("gpu") && name.Contains("core") && !Fmt.Valid(s.GpuTemp))
                                s.GpuTemp = v;
                        }
                    if (!Fmt.Valid(s.CpuTemp))
                    {
                        bool useCore = Fmt.Valid(core) && (preferCore || !Fmt.Valid(package));
                        s.CpuTemp = useCore ? core : package;
                        s.HottestCore = core;
                        s.PackageTemp = package;
                        if (Fmt.Valid(s.CpuTemp))
                        {
                            s.SourceCode = useCore ? "LibreCore" : "LibrePackage";
                            s.TempSource = useCore
                                ? "LibreHardwareMonitor · core"
                                : "LibreHardwareMonitor · package";
                        }
                    }
                    seen = true;
                }
            }
            catch (Exception)
            {
                nextCheck = DateTime.UtcNow.AddSeconds(seen ? 10 : 45);
                seen = false;
            }
        }
    }

    internal sealed class Nvidia : IDisposable
    {
        // Load the driver's installed copy only. No DLL search in the working directory.
        const string Lib = "nvml.dll";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr LoadLibraryEx(string name, IntPtr file, uint flags);

        [DllImport("kernel32.dll")]
        static extern bool FreeLibrary(IntPtr lib);

        [DllImport(Lib)]
        static extern int nvmlInit_v2();

        [DllImport(Lib)]
        static extern int nvmlShutdown();

        [DllImport(Lib)]
        static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

        [DllImport(Lib)]
        static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

        [DllImport(Lib)]
        static extern int nvmlDeviceGetTemperature(IntPtr device, uint type, out uint value);

        [DllImport(Lib)]
        static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out Memory memory);

        [DllImport(Lib)]
        static extern int nvmlDeviceGetClockInfo(IntPtr device, uint clock, out uint value);

        [DllImport(Lib)]
        static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint value);

        [DllImport(Lib)]
        static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Load utilization);

        [StructLayout(LayoutKind.Sequential)]
        struct Load
        {
            public uint Gpu,
                Memory;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Memory
        {
            public ulong Total,
                Free,
                Used;
        }

        IntPtr lib,
            device;
        string name;
        bool initialized;
        DateTime retry;

        bool Open()
        {
            if (device != IntPtr.Zero)
                return true;
            if (DateTime.UtcNow < retry)
                return false;
            retry = DateTime.UtcNow.AddMinutes(1);
            if (lib == IntPtr.Zero)
                lib = LoadLibraryEx(
                    System.IO.Path.Combine(Environment.SystemDirectory, Lib),
                    IntPtr.Zero,
                    0x800
                );
            if (lib == IntPtr.Zero)
                return false;
            if (!initialized)
                initialized = nvmlInit_v2() == 0;
            if (!initialized || nvmlDeviceGetHandleByIndex_v2(0, out device) != 0)
            {
                device = IntPtr.Zero;
                return false;
            }
            var buf = new StringBuilder(128);
            name = nvmlDeviceGetName(device, buf, 128) == 0 ? buf.ToString() : "NVIDIA GPU";
            return true;
        }

        public void Read(Sample s)
        {
            try
            {
                if (!Open())
                    return;
                uint t,
                    mw,
                    mhz;
                Load load;
                Memory mem;
                s.GpuName = name;
                s.GpuSource = "NVIDIA NVML · adapter 0";
                if (nvmlDeviceGetTemperature(device, 0, out t) == 0 && t > 0 && t < 150)
                    s.GpuTemp = t;
                if (nvmlDeviceGetUtilizationRates(device, out load) == 0 && load.Gpu <= 100)
                    s.Gpu = load.Gpu;
                if (nvmlDeviceGetMemoryInfo(device, out mem) == 0 && mem.Total > 0 && mem.Used <= mem.Total)
                {
                    s.Vram = mem.Used;
                    s.VramMax = mem.Total;
                }
                if (nvmlDeviceGetPowerUsage(device, out mw) == 0 && mw < 3000000)
                    s.GpuWatts = mw / 1000.0;
                if (nvmlDeviceGetClockInfo(device, 0, out mhz) == 0 && mhz < 20000)
                    s.GpuMHz = mhz;
                if (!Fmt.Valid(s.Gpu) && !Fmt.Valid(s.GpuTemp) && !Fmt.Valid(s.Vram))
                    Dispose();
            }
            catch (Exception)
            {
                Dispose();
            }
        }

        public void Dispose()
        {
            if (initialized)
            {
                try
                {
                    nvmlShutdown();
                }
                catch (Exception) { }
            }
            if (lib != IntPtr.Zero)
                FreeLibrary(lib);
            initialized = false;
            lib = device = IntPtr.Zero;
        }
    }
}
