using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace TrayScope
{
    internal sealed class PowerPlans
    {
        [DllImport("powrprof.dll")]
        static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr id);

        [DllImport("powrprof.dll")]
        static extern uint PowerSetActiveScheme(IntPtr root, ref Guid id);

        [DllImport("powrprof.dll")]
        static extern uint PowerEnumerate(
            IntPtr root,
            IntPtr scheme,
            IntPtr subgroup,
            int access,
            uint index,
            out Guid id,
            ref uint length
        );

        [DllImport("powrprof.dll")]
        static extern uint PowerReadFriendlyName(
            IntPtr root,
            ref Guid scheme,
            IntPtr subgroup,
            IntPtr setting,
            [Out] byte[] name,
            ref uint size
        );

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr p);

        readonly Dictionary<Guid, string> names = new Dictionary<Guid, string>();
        readonly Dictionary<Plan, Guid> plans = new Dictionary<Plan, Guid>();
        public bool Ready
        {
            get { return plans.Count == 2; }
        }

        public PowerPlans()
        {
            for (uint i = 0; i < 256; i++)
            {
                Guid id;
                uint count = 16;
                if (PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16, i, out id, ref count) != 0)
                    break;
                byte[] buf = new byte[2048];
                uint size = (uint)buf.Length;
                if (
                    PowerReadFriendlyName(IntPtr.Zero, ref id, IntPtr.Zero, IntPtr.Zero, buf, ref size) != 0
                )
                    continue;
                string name = Encoding.Unicode.GetString(buf, 0, (int)size).TrimEnd('\0').Trim();
                names[id] = name;
                Plan p = Identify(name);
                if (p != Plan.Other && !plans.ContainsKey(p))
                    plans.Add(p, id);
            }
        }

        internal static Plan Identify(string name)
        {
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "legion balance mode":
                case "legion balanced mode":
                    return Plan.Balanced;
                case "legion performance mode":
                    return Plan.Performance;
                default:
                    return Plan.Other;
            }
        }

        public Guid Active()
        {
            IntPtr ptr;
            if (PowerGetActiveScheme(IntPtr.Zero, out ptr) != 0 || ptr == IntPtr.Zero)
                throw new InvalidOperationException("Windows did not report a power plan.");
            try
            {
                return (Guid)Marshal.PtrToStructure(ptr, typeof(Guid));
            }
            finally
            {
                LocalFree(ptr);
            }
        }

        public void Read(Sample s)
        {
            string name;
            if (names.TryGetValue(Active(), out name))
            {
                s.PowerName = name;
                s.Plan = Identify(name);
            }
        }

        public Guid Id(Plan p)
        {
            Guid id;
            if (!plans.TryGetValue(p, out id))
                throw new InvalidOperationException("The Lenovo power plan is missing.");
            return id;
        }

        public void Activate(Guid id)
        {
            if (Active() == id)
                return;
            if (PowerSetActiveScheme(IntPtr.Zero, ref id) != 0 || Active() != id)
                throw new InvalidOperationException("Windows didn't confirm the selected plan.");
            Thread.Sleep(1800);
        }
    }

    // Conservative allow-list. All other machines remain read-only. No EC writes or power-limit changes.
    internal sealed class Legion : IDisposable, ICoolingDevice
    {
        public static readonly bool Elevated = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(
            WindowsBuiltInRole.Administrator
        );
        const string BiosKey = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS";

        public static bool Supported(string maker, string model, string bios)
        {
            return string.Equals(maker, "LENOVO", StringComparison.OrdinalIgnoreCase)
                && model == "82JQ"
                && bios == "GKCN65WW";
        }

        static string Bios(string key)
        {
            return Convert.ToString(Registry.GetValue(BiosKey, key, ""));
        }

        public static readonly bool Matched = Supported(
            Bios("SystemManufacturer"),
            Bios("SystemProductName"),
            Bios("BIOSVersion")
        );
        ManagementObject game,
            fan;
        DateTime retry;
        public readonly PowerPlans Plans = new PowerPlans();

        static ManagementObject First(string name)
        {
            using (var query = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM " + name))
            using (var rows = query.Get())
            {
                foreach (ManagementObject obj in rows)
                    return obj;
            }
            throw new InvalidOperationException("The Lenovo fan interface isn't available.");
        }

        void Open()
        {
            if (!Matched || !Elevated)
                throw new InvalidOperationException("This system isn't authorized for Legion controls.");
            if (game == null)
                game = First("LENOVO_GAMEZONE_DATA");
            if (fan == null)
                fan = First("LENOVO_FAN_METHOD");
        }

        static object Invoke(
            ManagementObject obj,
            string method,
            string output,
            string key = null,
            object value = null
        )
        {
            using (var input = key == null ? null : obj.GetMethodParameters(method))
            {
                if (key != null)
                    input[key] = value;
                using (var response = obj.InvokeMethod(method, input, null))
                {
                    if (output == null)
                        return null;
                    if (response == null || response[output] == null)
                        throw new InvalidOperationException("No response from Lenovo firmware.");
                    return response[output];
                }
            }
        }

        bool Full
        {
            get { return (bool)Invoke(fan, "Fan_Get_FullSpeed", "Status"); }
        }
        int Mode
        {
            get { return Convert.ToInt32(Invoke(game, "GetSmartFanMode", "Data")); }
        }

        int Rpm(byte index)
        {
            return Convert.ToInt32(
                Invoke(fan, "Fan_GetCurrentFanSpeed", "CurrentFanSpeed", "FanID", index)
            );
        }

        void FullSpeed(bool enable)
        {
            Invoke(fan, "Fan_Set_FullSpeed", null, "Status", enable);
        }

        void SetMode(int mode)
        {
            if (mode != 1 && mode != 2 && mode != 3 && mode != 255)
                throw new InvalidOperationException("Unrecognized thermal mode.");
            if (Mode == mode)
                return;
            Invoke(game, "SetSmartFanMode", null, "Data", (uint)mode);
            Thread.Sleep(1250);
            if (Mode != mode)
                throw new InvalidOperationException("Lenovo firmware didn't confirm the thermal mode.");
        }

        public void Read(Sample s)
        {
            try
            {
                Plans.Read(s);
            }
            catch (Exception)
            {
                s.PowerName = "Unavailable";
            }
            if (!Matched)
            {
                s.FirmwareNote = "Fan controls are unavailable on this model or firmware.";
                return;
            }
            if (!Elevated)
            {
                s.FirmwareNote = "Administrator access unlocks fan readings and controls.";
                return;
            }
            s.FirmwareNote = "Lenovo fan readings unavailable. Retrying.";
            if (DateTime.UtcNow < retry)
                return;
            try
            {
                Open();
                int a = Rpm(0),
                    b = Rpm(1),
                    mode = Mode;
                bool full = Full;
                if (a > 15000 || b > 15000)
                    throw new InvalidOperationException();
                s.FanA = a;
                s.FanB = b;
                s.Max = full;
                s.Mode = mode;
                s.FirmwareNote = Plans.Ready ? "" : "Lenovo Balanced or Performance plan not found.";
            }
            catch (Exception)
            {
                Dispose();
                retry = DateTime.UtcNow.AddSeconds(15);
            }
        }

        public void Apply(Plan? requested, Cooling? cooling)
        {
            Open();
            CoolingChange.Apply(this, requested, cooling);
        }

        Guid ICoolingDevice.Active()
        {
            return Plans.Active();
        }

        Plan ICoolingDevice.CurrentPlan()
        {
            var snapshot = new Sample();
            Plans.Read(snapshot);
            return snapshot.Plan;
        }

        Guid ICoolingDevice.Id(Plan p)
        {
            return Plans.Id(p);
        }

        void ICoolingDevice.Activate(Guid id)
        {
            Plans.Activate(id);
        }

        bool ICoolingDevice.Plugged
        {
            get
            {
                return System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus
                    == System.Windows.Forms.PowerLineStatus.Online;
            }
        }
        bool ICoolingDevice.Full
        {
            get { return Full; }
        }
        int ICoolingDevice.Mode
        {
            get { return Mode; }
        }

        void ICoolingDevice.SetMode(int mode)
        {
            SetMode(mode);
        }

        void ICoolingDevice.FullSpeed(bool max)
        {
            FullSpeed(max);
        }

        void ICoolingDevice.Wait(int ms)
        {
            Thread.Sleep(ms);
        }

        public void Dispose()
        {
            if (game != null)
                game.Dispose();
            if (fan != null)
                fan.Dispose();
            game = fan = null;
        }
    }

    internal interface ICoolingDevice
    {
        Guid Active();
        Plan CurrentPlan();
        Guid Id(Plan p);
        void Activate(Guid id);
        bool Plugged { get; }
        bool Full { get; }
        int Mode { get; }
        void SetMode(int mode);
        void FullSpeed(bool max);
        void Wait(int ms);
    }

    internal static class CoolingChange
    {
        public static void Apply(ICoolingDevice device, Plan? requested, Cooling? cooling)
        {
            Guid original = device.Active();
            int oldMode = device.Mode;
            bool oldFull = device.Full;
            if (oldMode != 1 && oldMode != 2 && oldMode != 3 && oldMode != 255)
                throw new InvalidOperationException("Unknown starting thermal mode. No changes applied.");
            Plan target = requested ?? device.CurrentPlan();
            bool max = cooling.HasValue ? cooling.Value == Cooling.Maximum : oldFull;
            bool plugged = device.Plugged;
            if (!plugged && (max || requested == Plan.Performance))
                throw new InvalidOperationException("Plug in to use maximum fans or Performance.");
            Guid next = requested.HasValue ? device.Id(target) : original;
            int mode = max ? 255 : (plugged && target == Plan.Performance ? 3 : 2);
            try
            {
                device.Activate(next);
                if (!max && device.Full)
                    device.FullSpeed(false);
                device.SetMode(mode);
                if (max)
                    device.FullSpeed(true);
                device.Wait(2400);
                if (device.Full != max || device.Mode != mode || device.Active() != next)
                    throw new InvalidOperationException("Firmware or Windows overrode the request.");
            }
            catch (Exception e)
            {
                try
                {
                    device.Activate(original);
                    if (!oldFull && device.Full)
                        device.FullSpeed(false);
                    device.SetMode(oldMode);
                    if (oldFull)
                        device.FullSpeed(true);
                    device.Wait(1200);
                    if (device.Full != oldFull || device.Mode != oldMode || device.Active() != original)
                        throw new InvalidOperationException();
                }
                catch (Exception)
                {
                    throw new InvalidOperationException(
                        "Couldn't verify recovery. Check fan RPM and use Fn+Q or Lenovo Vantage to restore a stock mode."
                    );
                }
                throw new InvalidOperationException(e.Message + " Previous settings restored.");
            }
        }
    }
}
