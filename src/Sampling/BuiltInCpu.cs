using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BlackSharp.Driver.Configuration;
using BlackSharp.Driver.Devices;
using BlackSharp.Driver.Models;
using BlackSharp.Hardware.Abstractions.Enums;
using BlackSharp.Hardware.CPU;
using BlackSharp.Hardware.CPU.Provider;
using Microsoft.Win32;

namespace TrayScope
{
    // The public application is one .exe. Only the assemblies pinned at build time are embedded.
    internal static class BundledSensors
    {
        private static bool installed;
        private static readonly Dictionary<string, Assembly> loaded = new Dictionary<string, Assembly>(
            StringComparer.OrdinalIgnoreCase
        );

        public static void Register()
        {
            lock (loaded)
            {
                if (installed)
                    return;
                // The Framework checks the application directory before AssemblyResolve.
                // Decline to start the provider if any sidecar could shadow a bundled assembly.
                var app = typeof(BundledSensors).Assembly;
                const string prefix = "TrayScope.Lib.";
                string root = Path.GetDirectoryName(app.Location);
                foreach (string resource in app.GetManifestResourceNames())
                {
                    if (!resource.StartsWith(prefix, StringComparison.Ordinal))
                        continue;
                    string file = resource.Substring(prefix.Length);
                    if (
                        File.Exists(Path.Combine(root, file))
                        || File.Exists(Path.Combine(root, Path.GetFileNameWithoutExtension(file), file))
                    )
                        throw new FileLoadException(
                            "Keep TrayScope in a folder without other sensor DLLs."
                        );
                }
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                installed = true;
            }
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            var request = new AssemblyName(args.Name);
            string name = request.Name;
            if (
                !name.StartsWith("BlackSharp.", StringComparison.Ordinal)
                && name != "System.Memory"
                && name != "System.Buffers"
                && name != "System.Numerics.Vectors"
                && name != "System.Runtime.CompilerServices.Unsafe"
            )
                return null;
            lock (loaded)
            {
                Assembly result;
                if (loaded.TryGetValue(name, out result))
                    return result;
                using (
                    var stream = typeof(BundledSensors).Assembly.GetManifestResourceStream(
                        "TrayScope.Lib." + name + ".dll"
                    )
                )
                {
                    if (stream == null)
                        return null;
                    using (var ms = new MemoryStream())
                    {
                        stream.CopyTo(ms);
                        result = Assembly.Load(ms.ToArray());
                        loaded[name] = result;
                        return result;
                    }
                }
            }
        }
    }

    // Read stable sensor identifiers, not localized display text. In particular, a distance to
    // TjMax, SoC temperature or cache temperature must never be used as a CPU core value.
    internal sealed class CpuReadings
    {
        private readonly SortedDictionary<int, double> cores = new SortedDictionary<int, double>();
        private readonly Dictionary<int, double> watts = new Dictionary<int, double>(),
            clocks = new Dictionary<int, double>();
        private double package = double.NaN,
            maximum = double.NaN;
        private int priority = -1;
        private string label = "package",
            kind = "";

        public void Add(string id, double? input)
        {
            if (string.IsNullOrWhiteSpace(id) || !input.HasValue)
                return;
            double value = input.Value;
            if (!(value > 0))
                return;
            var a = id.Split('/');
            int socket;
            if (
                a.Length < 4
                || a[0] != "CPU"
                || !int.TryParse(a[1], out socket)
                || socket < 0
                || socket > 255
            )
                return;
            if (a.Length == 4 && a[2] == "Power" && a[3] == "Package" && value < 2000)
            {
                watts[socket] = value;
                return;
            }
            int index;
            if (
                a.Length == 5
                && a[2] == "Core"
                && a[4] == "Clock"
                && int.TryParse(a[3], out index)
                && index >= 0
                && index <= 4095
            )
            {
                // The BlackSharp API returns hertz. Windows and CSV use MHz.
                if (value >= 1000000 && value < 15000000000d)
                    clocks[socket * 4096 + index] = value / 1000000;
                return;
            }
            if (value >= 150)
                return;
            if (a.Length == 4 && a[2] == "Temperature")
            {
                int rank;
                string tag;
                switch (a[3])
                {
                    case "Tdie":
                        rank = 4;
                        tag = "Tdie";
                        break;
                    case "TctlTdie":
                        rank = 3;
                        tag = "Tctl/Tdie";
                        break;
                    case "Package":
                        rank = 2;
                        tag = "package";
                        break;
                    case "Tctl":
                        rank = 1;
                        tag = "Tctl";
                        break;
                    case "MaximumCore":
                        if (!Fmt.Valid(maximum) || maximum < value)
                            maximum = value;
                        return;
                    default:
                        return;
                }
                if (priority < rank || (priority == rank && package < value))
                {
                    priority = rank;
                    package = value;
                    label = tag;
                    kind = a[3];
                }
                return;
            }
            if (!((a.Length == 5 && a[2] == "Core") || (a.Length == 6 && a[2] == "PMT" && a[3] == "Core")))
                return;
            if (
                a[a.Length - 1] != "Temperature"
                || !int.TryParse(a[a.Length - 2], out index)
                || index < 0
                || index > 4095
            )
                return;
            int key = socket * 4096 + index;
            double old;
            if (!cores.TryGetValue(key, out old) || old < value)
                cores[key] = value;
        }

        public bool CopyTo(Sample s, bool preferCore)
        {
            if (cores.Count > 0)
            {
                double top = cores.Values.Max();
                if (!Fmt.Valid(maximum) || maximum < top)
                    maximum = top;
            }
            if (!Fmt.Valid(package) && !Fmt.Valid(maximum))
                return false;
            bool useCore = Fmt.Valid(maximum) && (preferCore || !Fmt.Valid(package));
            s.CpuTemp = useCore ? maximum : package;
            s.PackageTemp = package;
            s.PackageKind = kind;
            s.HottestCore = maximum;
            if (watts.Count > 0)
                s.CpuWatts = watts.Values.Sum();
            if (clocks.Count > 0)
                s.ClockMHz = clocks.Values.Average();
            // Keep numbering stable when a sensor is temporarily unavailable.
            var cells = new List<double>();
            foreach (var group in cores.GroupBy(pair => pair.Key / 4096))
            {
                int offset = cells.Count;
                foreach (var reading in group)
                {
                    int slot = offset + reading.Key % 4096;
                    if (slot >= 256)
                        break;
                    while (cells.Count < slot)
                        cells.Add(double.NaN);
                    cells.Add(reading.Value);
                }
            }
            s.CoreTemp = cells.ToArray();
            s.TempSource = "Built-in · " + (useCore ? "hottest core" : label);
            s.SourceCode = useCore ? "NativeCore" : "NativePackage";
            return true;
        }
    }

    // Keep BlackSharp types behind this interface so basic monitoring can still start if an
    // optional provider is inaccessible. Only the serialized sensor worker opens the driver.
    internal interface ICpuSession : IDisposable
    {
        bool Update(Sample s, bool preferCore);
    }

    internal sealed class BuiltInCpu : IDisposable
    {
        ICpuSession session;
        readonly Func<ICpuSession> factory;

        public BuiltInCpu()
            : this(OpenSession) { }

        internal BuiltInCpu(Func<ICpuSession> factory)
        {
            this.factory = factory;
        }

        static ICpuSession OpenSession()
        {
            if (!Legion.Elevated)
                return new CpuBridge();
            BundledSensors.Register();
            return Create();
        }

        DateTime retry = DateTime.MinValue;
        int misses;
        string detail = "";
        public string Detail
        {
            get { return detail; }
        }
        internal Exception Failure { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ICpuSession Create()
        {
            return new BlackSharpCpuSession();
        }

        public bool Read(Sample s, bool preferCore)
        {
            if (DateTime.UtcNow < retry)
                return false;
            try
            {
                if (session == null)
                    session = factory();
                if (session.Update(s, preferCore))
                {
                    misses = 0;
                    detail = "";
                    Failure = null;
                    return true;
                }
                detail =
                    "CPU reading unavailable. Check hardware support and Windows policy, or choose Set up to retry.";
                if (++misses >= 3)
                    Backoff();
            }
            catch (Exception ex)
            {
                Failure = ex;
                var win = ex as System.ComponentModel.Win32Exception;
                detail =
                    win != null && win.NativeErrorCode == 1223
                        ? "Permission declined. Choose Set up to enable CPU readings."
                    : ex is FileLoadException
                        ? "Move TrayScope.exe into a folder without other sensor DLLs and reopen it."
                    : "CPU reader unavailable. Check hardware support and Windows policy, or choose Set up to retry.";
                Backoff();
            }
            return false;
        }

        // An unsuccessful helper launch or canceled UAC must never cause a stream of prompts.
        void Backoff()
        {
            Close();
            retry = Legion.Elevated ? DateTime.UtcNow.AddMinutes(5) : DateTime.MaxValue;
        }

        void Close()
        {
            if (session != null)
            {
                try
                {
                    session.Dispose();
                }
                catch (Exception) { }
                session = null;
            }
            misses = 0;
        }

        public void Dispose()
        {
            Close();
            detail = "";
            Failure = null;
            retry = DateTime.MinValue;
        }
    }

    internal sealed class BlackSharpCpuSession : ICpuSession
    {
        readonly DriverDevice driver;
        readonly IReadOnlyList<CPUHardware> cpus;

        public BlackSharpCpuSession()
        {
            if (!Legion.Elevated)
                throw new UnauthorizedAccessException();
            bool shared =
                Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\HAWK",
                    "ImagePath",
                    null
                ) != null;
            var options = new DriverOptions
            {
                StopServiceOnDispose = !shared,
                DeleteServiceOnDispose = !shared,
                DeleteExtractedDriverOnDispose = !shared,
                // Keep the published embedded-driver integrity check unchanged.
            };
            DriverIoctlFailure? failure;
            if (!DriverDevice.TryOpen(out driver, out failure, options))
                throw new InvalidOperationException(
                    "Driver unavailable. " + DriverDevice.LastOpenDiagnostic
                );
            try
            {
                // Collect CPU thermals, package power and core clocks. PMT supplies Ryzen core readings.
                var settings = new CPUHardwareProviderOptions
                {
                    IncludeLoadSensors = false,
                    IncludeDetailedLoadSensors = false,
                    IncludeClockSensors = true,
                    IncludeRatioSensors = false,
                    IncludeTemperatureSensors = true,
                    IncludeVoltageSensors = false,
                    IncludePowerSensors = true,
                    IncludeEnergySensors = false,
                    IncludeResidencySensors = false,
                    IncludeStatusSensors = false,
                    IncludeIntelLastLevelCacheMisses = false,
                    IncludeAmdPmtSensors = true,
                };
                var provider = new CPUHardwareProvider(driver, settings);
                cpus = provider.DiscoverCPUHardware();
            }
            catch
            {
                driver.Dispose();
                throw;
            }
        }

        public bool Update(Sample s, bool preferCore)
        {
            var result = new CpuReadings();
            foreach (var cpu in cpus)
            {
                cpu.Refresh();
                if (!cpu.LastRefreshSucceeded)
                    continue;
                foreach (var sensor in cpu.Sensors)
                    if (
                        sensor.SensorType == SensorType.Temperature
                        || sensor.SensorType == SensorType.Power
                        || sensor.SensorType == SensorType.Clock
                    )
                        result.Add(sensor.ID, sensor.Value);
            }
            return result.CopyTo(s, preferCore);
        }

        public void Dispose()
        {
            driver.Dispose();
        }
    }
}
