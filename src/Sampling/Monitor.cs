using System;
using System.Collections.Generic;

namespace TrayScope
{
    // All calls run on the same background worker. Firmware writes cannot interleave with a sample.
    internal sealed class Monitor : IDisposable
    {
        readonly WindowsStats system = new WindowsStats();
        readonly Nvidia nvidia = new Nvidia();
        readonly LibreSensors libre = new LibreSensors();
        readonly Counters counters = new Counters(false);
        readonly BluetoothInventory radios = new BluetoothInventory();
        readonly Legion legion = new Legion();
        Counters gpu;
        bool nvidiaOn;
        public readonly Dictionary<string, string> Errors = new Dictionary<string, string>();

        void Collect(string key, Action read)
        {
            try
            {
                read();
                Errors.Remove(key);
            }
            catch (Exception ex)
            {
                Errors[key] = ex.GetType().Name;
            }
        }

        public Sample Read(bool tasks, bool sensors, bool graphics, bool bluetooth)
        {
            var s = new Sample();
            Collect("System", () => system.Basics(s));
            Collect("Battery", () => system.Battery(s));
            Collect("Cooling", () => legion.Read(s));
            Collect("Drives", () => system.Disks(s));
            Collect("Network", () => system.Network(s));
            if (tasks)
                Collect("Processes", () => system.Tasks(s));
            if (bluetooth)
                Collect("Bluetooth", () => radios.Read(s));
            if (graphics)
            {
                nvidiaOn = true;
                nvidia.Read(s);
                if (!Fmt.Valid(s.Gpu))
                {
                    Collect(
                        "GPU counters",
                        () =>
                        {
                            if (gpu == null)
                                gpu = new Counters(true);
                            gpu.Read(s);
                        }
                    );
                }
            }
            else if (nvidiaOn)
            {
                nvidia.Dispose();
                if (gpu != null)
                {
                    gpu.Dispose();
                    gpu = null;
                }
                nvidiaOn = false;
            }
            if (sensors)
            {
                CoreTemp.Read(s);
                if (!Fmt.Valid(s.CpuTemp) || (graphics && !Fmt.Valid(s.GpuTemp)))
                    libre.Read(s);
                if (!graphics)
                    s.GpuTemp = double.NaN;
            }
            Collect("Windows counters", () => counters.Read(s));
            s.Time = DateTimeOffset.Now;
            return s;
        }

        public void Change(Plan? plan, Cooling? cooling)
        {
            legion.Apply(plan, cooling);
        }

        public void Dispose()
        {
            nvidia.Dispose();
            counters.Dispose();
            legion.Dispose();
            if (gpu != null)
                gpu.Dispose();
        }
    }
}
