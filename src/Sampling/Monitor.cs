using System;
using System.Collections.Generic;

namespace TrayScope
{
    // All calls run on the same background worker. Firmware writes cannot interleave with a sample.
    internal sealed class Monitor : IDisposable
    {
        readonly WindowsStats system = new WindowsStats();
        readonly BuiltInCpu builtIn = new BuiltInCpu();
        readonly Nvidia nvidia = new Nvidia();
        readonly LibreSensors libre = new LibreSensors();
        readonly Counters counters = new Counters(false);
        readonly BluetoothInventory radios = new BluetoothInventory();
        readonly Legion legion = new Legion();
        Counters gpu;
        bool nvidiaOn,
            closing;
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

        public Sample Read(
            bool tasks,
            bool sensors,
            bool graphics,
            bool bluetooth,
            bool native = false,
            bool preferCore = false
        )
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
            lock (builtIn)
            {
                if (!closing && sensors && native)
                {
                    builtIn.Read(s, preferCore);
                    s.SensorNote = builtIn.Detail;
                }
                else
                    builtIn.Dispose();
            }
            if (sensors)
            {
                if (!Fmt.Valid(s.CpuTemp))
                    CoreTemp.Read(s);
                if (!Fmt.Valid(s.CpuTemp) || (graphics && !Fmt.Valid(s.GpuTemp)))
                    libre.Read(s, preferCore);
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

        public void ResetCpu()
        {
            lock (builtIn)
                builtIn.Dispose();
        }

        // Quit can race a slow WMI query. Close only the serialized CPU provider in that case.
        public void ReleaseCpu()
        {
            lock (builtIn)
            {
                closing = true;
                builtIn.Dispose();
            }
        }

        public void Dispose()
        {
            ReleaseCpu();
            nvidia.Dispose();
            counters.Dispose();
            legion.Dispose();
            if (gpu != null)
                gpu.Dispose();
        }
    }
}
