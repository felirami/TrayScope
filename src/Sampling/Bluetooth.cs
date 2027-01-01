using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace TrayScope
{
    // Read only the local PnP inventory. No discovery scan, pairing or radio control.
    internal sealed class BluetoothInventory
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Key
        {
            public Guid Format;
            public uint Id;

            public Key(string format, uint id)
            {
                Format = new Guid(format);
                Id = id;
            }
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern uint CM_Get_Device_ID_List_Size(out uint count, string filter, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern uint CM_Get_Device_ID_List(string filter, [Out] char[] list, uint size, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern uint CM_Locate_DevNode(out uint node, string id, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern uint CM_Get_DevNode_Property(
            uint node,
            ref Key key,
            out uint type,
            [Out] byte[] bytes,
            ref uint size,
            uint flags
        );

        static readonly Key Friendly = new Key("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        static readonly Key Container = new Key("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);
        static readonly Key Level = new Key("104ea319-6ee2-4701-bd47-8ddbf425bbe5", 2);
        const uint PresentByEnumerator = 0x101;
        List<Peripheral> devices = new List<Peripheral>();
        bool known;
        DateTime next;

        static byte[] Property(uint node, Key key, uint expectedType)
        {
            byte[] buf = new byte[1024];
            uint size = (uint)buf.Length,
                type;
            if (
                CM_Get_DevNode_Property(node, ref key, out type, buf, ref size, 0) != 0
                || type != expectedType
                || size > buf.Length
            )
                return null;
            Array.Resize(ref buf, (int)size);
            return buf;
        }

        void Refresh()
        {
            var found = new Dictionary<string, Peripheral>();
            known = false;
            foreach (string provider in new[] { "BTHENUM", "BTHLE", "BTHLEDEVICE" })
            {
                uint n;
                if (
                    CM_Get_Device_ID_List_Size(out n, provider, PresentByEnumerator) != 0
                    || n == 0
                    || n > 1000000
                )
                    continue;
                char[] raw = new char[n];
                if (CM_Get_Device_ID_List(provider, raw, n, PresentByEnumerator) != 0)
                    continue;
                known = true;
                foreach (
                    string id in new string(raw).Split(
                        new[] { '\0' },
                        StringSplitOptions.RemoveEmptyEntries
                    )
                )
                {
                    uint node;
                    if (CM_Locate_DevNode(out node, id, 0) != 0)
                        continue;
                    var group = Property(node, Container, 0x0D);
                    string key = group != null && group.Length == 16 ? new Guid(group).ToString() : id;
                    Peripheral dev;
                    if (!found.TryGetValue(key, out dev))
                        found.Add(key, dev = new Peripheral());
                    if (id.IndexOf(@"\DEV_", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var data = Property(node, Friendly, 0x12);
                        if (data != null)
                            dev.Name = Encoding.Unicode.GetString(data).TrimEnd('\0');
                    }
                    var charge = Property(node, Level, 3);
                    if (charge != null && charge.Length == 1 && charge[0] <= 100)
                        dev.Battery = charge[0];
                }
            }
            devices = found
                .Values.Where(d => !string.IsNullOrWhiteSpace(d.Name))
                .OrderBy(d => d.Name)
                .ToList();
        }

        public void Read(Sample s)
        {
            if (DateTime.UtcNow >= next)
            {
                next = DateTime.UtcNow.AddSeconds(45);
                Refresh();
            }
            s.Devices = devices;
            s.BluetoothKnown = known;
        }
    }
}
