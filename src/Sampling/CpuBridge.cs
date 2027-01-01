using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace TrayScope
{
    // The standard-user dashboard stays at normal integrity. Only another copy of this exact
    // executable needs UAC. The elevated reader never opens a log, reads settings or accepts
    // hardware parameters. It can only wait for a sample request, publish CPU readings and quit.
    internal sealed class CpuBridge : ICpuSession
    {
        const int MaxCores = 256,
            Header = 48,
            Capacity = Header + MaxCores * 8;
        readonly string name = @"Local\TrayScope-CPU-" + Guid.NewGuid().ToString("N");
        MemoryMappedFile channel;
        MemoryMappedViewAccessor view;
        EventWaitHandle request,
            ready,
            stop;
        Process helper;
        bool first = true;
        static readonly string[] packages = { "Tdie", "TctlTdie", "Package", "Tctl" };

        static EventWaitHandle Signal(string name, EventResetMode mode, EventWaitHandleSecurity acl)
        {
            bool created;
            var signal = new EventWaitHandle(false, mode, name, out created, acl);
            if (created)
                return signal;
            signal.Dispose();
            throw new IOException("Unexpected event collision.");
        }

        public CpuBridge()
        {
            try
            {
                var events = new EventWaitHandleSecurity();
                var memory = new MemoryMappedFileSecurity();
                // The UAC prompt can select a different administrator on a standard account.
                using (var user = WindowsIdentity.GetCurrent())
                {
                    foreach (
                        var sid in new[]
                        {
                            user.User,
                            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                        }
                    )
                    {
                        events.AddAccessRule(
                            new EventWaitHandleAccessRule(
                                sid,
                                EventWaitHandleRights.FullControl,
                                AccessControlType.Allow
                            )
                        );
                        memory.AddAccessRule(
                            new AccessRule<MemoryMappedFileRights>(
                                sid,
                                MemoryMappedFileRights.FullControl,
                                AccessControlType.Allow
                            )
                        );
                    }
                }
                channel = MemoryMappedFile.CreateNew(
                    name,
                    Capacity,
                    MemoryMappedFileAccess.ReadWrite,
                    MemoryMappedFileOptions.None,
                    memory,
                    HandleInheritability.None
                );
                view = channel.CreateViewAccessor(0, Capacity, MemoryMappedFileAccess.Read);
                request = Signal(name + "-request", EventResetMode.AutoReset, events);
                ready = Signal(name + "-ready", EventResetMode.AutoReset, events);
                stop = Signal(name + "-stop", EventResetMode.ManualReset, events);
                using (var parent = Process.GetCurrentProcess())
                {
                    string token = name.Substring(name.Length - 32);
                    var info = new ProcessStartInfo(
                        Assembly.GetExecutingAssembly().Location,
                        "--cpu-reader " + parent.Id.ToString(Fmt.Inv) + " " + token
                    )
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = ProcessWindowStyle.Hidden,
                    };
                    helper = Process.Start(info);
                }
                if (helper == null)
                    throw new IOException("Windows did not start the CPU reader.");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public bool Update(Sample s, bool preferCore)
        {
            request.Set();
            int attempts = first ? 100 : 40;
            first = false;
            for (int i = 0; i < attempts; i++)
            {
                if (ready.WaitOne(100))
                    return Decode(view, s, preferCore);
                if (helper.HasExited)
                    throw new IOException("The CPU reader exited.");
            }
            // Never let a late reply overwrite the next sample.
            throw new TimeoutException("The CPU reader timed out.");
        }

        // Fixed size, primitive values only. Neither side accepts paths or serialized objects.
        internal static void Encode(MemoryMappedViewAccessor output, Sample s, bool valid)
        {
            output.Write(0, valid ? 1 : 0);
            if (!valid)
                return;
            int count = Math.Min(MaxCores, s.CoreTemp.Length);
            output.Write(4, count);
            output.Write(8, s.PackageTemp);
            output.Write(16, s.HottestCore);
            output.Write(24, Array.IndexOf(packages, s.PackageKind));
            output.Write(32, s.CpuWatts);
            output.Write(40, s.ClockMHz);
            output.WriteArray(Header, s.CoreTemp, 0, count);
        }

        internal static bool Decode(MemoryMappedViewAccessor input, Sample s, bool preferCore)
        {
            if (input.ReadInt32(0) != 1)
                return false;
            int n = input.ReadInt32(4),
                kind = input.ReadInt32(24);
            if (n < 0 || n > MaxCores)
                return false;
            var value = new CpuReadings();
            if (kind >= 0 && kind < packages.Length)
                value.Add("CPU/0/Temperature/" + packages[kind], input.ReadDouble(8));
            value.Add("CPU/0/Temperature/MaximumCore", input.ReadDouble(16));
            for (int i = 0; i < n; i++)
                value.Add(
                    "CPU/0/Core/" + i.ToString(Fmt.Inv) + "/Temperature",
                    input.ReadDouble(Header + 8 * i)
                );
            if (!value.CopyTo(s, preferCore))
                return false;
            double power = input.ReadDouble(32),
                clock = input.ReadDouble(40);
            if (power > 0 && power < 16000)
                s.CpuWatts = power;
            if (clock > 0 && clock < 15000)
                s.ClockMHz = clock;
            return true;
        }

        public static int Serve(string[] args)
        {
            int pid;
            Guid id;
            if (
                !Legion.Elevated
                || args.Length != 3
                || !int.TryParse(args[1], out pid)
                || pid <= 0
                || !Guid.TryParseExact(args[2], "N", out id)
            )
                return 2;
            try
            {
                using (var parent = Process.GetProcessById(pid))
                using (var me = Process.GetCurrentProcess())
                {
                    if (
                        parent.Id == me.Id
                        || parent.SessionId != me.SessionId
                        || parent.StartTime > me.StartTime
                        || !string.Equals(
                            parent.MainModule.FileName,
                            me.MainModule.FileName,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                        return 2;
                    string key = @"Local\TrayScope-CPU-" + id.ToString("N");
                    using (var output = MemoryMappedFile.OpenExisting(key, MemoryMappedFileRights.Write))
                    using (var data = output.CreateViewAccessor(0, Capacity, MemoryMappedFileAccess.Write))
                    using (
                        var request = EventWaitHandle.OpenExisting(
                            key + "-request",
                            EventWaitHandleRights.Synchronize
                        )
                    )
                    using (
                        var ready = EventWaitHandle.OpenExisting(
                            key + "-ready",
                            EventWaitHandleRights.Modify
                        )
                    )
                    using (
                        var stop = EventWaitHandle.OpenExisting(
                            key + "-stop",
                            EventWaitHandleRights.Synchronize
                        )
                    )
                    using (var reader = new BuiltInCpu())
                    {
                        var signals = new WaitHandle[] { stop, request };
                        while (!parent.HasExited)
                        {
                            int action = WaitHandle.WaitAny(signals, 1000);
                            if (action == 0)
                                break;
                            if (action != 1)
                                continue;
                            var sample = new Sample();
                            bool valid = reader.Read(sample, false);
                            Encode(data, sample, valid);
                            ready.Set();
                        }
                    }
                }
                return 0;
            }
            catch (Exception)
            {
                return 1;
            }
        }

        public void Dispose()
        {
            if (stop != null)
                stop.Set();
            if (helper != null)
            {
                try
                {
                    helper.WaitForExit(3000);
                }
                catch (Exception) { }
                helper.Dispose();
                helper = null;
            }
            if (view != null)
                view.Dispose();
            if (channel != null)
                channel.Dispose();
            if (request != null)
                request.Dispose();
            if (ready != null)
                ready.Dispose();
            if (stop != null)
            {
                stop.Dispose();
                stop = null;
            }
        }
    }
}
