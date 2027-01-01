using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace TrayScope
{
    // Use PDH's English API so counter names work on localized installations of Windows.
    internal sealed class Counters : IDisposable
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhOpenQuery(string source, IntPtr context, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounter(
            IntPtr query,
            string path,
            IntPtr context,
            out IntPtr counter
        );

        [DllImport("pdh.dll")]
        static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll")]
        static extern uint PdhCloseQuery(IntPtr query);

        [DllImport("pdh.dll")]
        static extern uint PdhGetFormattedCounterValue(
            IntPtr counter,
            uint format,
            IntPtr type,
            out Value value
        );

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        static extern uint PdhGetFormattedCounterArray(
            IntPtr counter,
            uint format,
            ref uint size,
            out uint count,
            IntPtr buffer
        );

        [StructLayout(LayoutKind.Sequential)]
        struct Value
        {
            public uint Status;
            public double Number;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Item
        {
            public IntPtr Name;
            public Value Value;
        }

        const uint FormatDouble = 0x200;
        const uint MoreData = 0x800007D2;
        IntPtr query,
            diskIn,
            diskOut,
            cores,
            frequency,
            engines;
        readonly bool gpu;
        bool primed;

        public Counters(bool gpuOnly)
        {
            gpu = gpuOnly;
            if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0)
                return;
            if (gpu)
                engines = Add(@"\GPU Engine(*)\Utilization Percentage");
            else
            {
                cores = Add(@"\Processor(*)\% Processor Time");
                frequency = Add(@"\Processor Information(_Total)\Processor Frequency");
                diskIn = Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
                diskOut = Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
            }
        }

        IntPtr Add(string path)
        {
            IntPtr counter;
            return PdhAddEnglishCounter(query, path, IntPtr.Zero, out counter) == 0 ? counter : IntPtr.Zero;
        }

        static double ReadOne(IntPtr counter)
        {
            Value value;
            if (
                counter == IntPtr.Zero
                || PdhGetFormattedCounterValue(counter, FormatDouble, IntPtr.Zero, out value) != 0
                || value.Status > 1
                || value.Number < 0
            )
                return double.NaN;
            return value.Number;
        }

        static Dictionary<string, double> ReadArray(IntPtr counter)
        {
            var values = new Dictionary<string, double>();
            if (counter == IntPtr.Zero)
                return values;
            uint size = 0,
                count;
            if (
                PdhGetFormattedCounterArray(counter, FormatDouble, ref size, out count, IntPtr.Zero)
                    != MoreData
                || size == 0
                || size > 32 * 1024 * 1024
            )
                return values;
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(counter, FormatDouble, ref size, out count, buffer) != 0)
                    return values;
                int stride = Marshal.SizeOf(typeof(Item));
                for (int i = 0; i < count && i < size / stride; i++)
                {
                    Item row = (Item)Marshal.PtrToStructure(IntPtr.Add(buffer, i * stride), typeof(Item));
                    if (row.Name == IntPtr.Zero || row.Value.Status > 1 || !Fmt.Valid(row.Value.Number))
                        continue;
                    values[Marshal.PtrToStringUni(row.Name)] = row.Value.Number;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
            return values;
        }

        internal static double BusiestEngine(Dictionary<string, double> readings)
        {
            // A GPU engine has separate counters per process. Sum those, then take the busiest engine.
            var totals = new Dictionary<string, double>();
            foreach (var item in readings)
            {
                int index = item.Key.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                if (index < 0 || !Fmt.Valid(item.Value))
                    continue;
                string key = item.Key.Substring(index).Split('#')[0];
                double previous;
                totals.TryGetValue(key, out previous);
                totals[key] = previous + Math.Max(0, item.Value);
            }
            return totals.Count == 0 ? double.NaN : Math.Min(100, totals.Values.Max());
        }

        public void Read(Sample s)
        {
            if (query == IntPtr.Zero || PdhCollectQueryData(query) != 0)
                return;
            if (!primed)
            {
                primed = true;
                return;
            }
            if (gpu)
            {
                s.Gpu = BusiestEngine(ReadArray(engines));
                if (Fmt.Valid(s.Gpu))
                    s.GpuSource = "Windows · busiest GPU engine";
                return;
            }
            s.Read = ReadOne(diskIn);
            s.Write = ReadOne(diskOut);
            if (!Fmt.Valid(s.ClockMHz))
                s.ClockMHz = ReadOne(frequency);
            var logical = new SortedDictionary<int, double>();
            foreach (var item in ReadArray(cores))
            {
                int index;
                if (int.TryParse(item.Key, out index))
                    logical[index] = Fmt.Clamp(item.Value, 0, 100);
            }
            s.CoreLoad = logical.Values.ToArray();
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero)
                PdhCloseQuery(query);
            query = IntPtr.Zero;
        }
    }
}
