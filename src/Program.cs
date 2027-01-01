using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("TrayScope")]
[assembly: AssemblyDescription("Local Windows system monitor and tray widgets")]
[assembly: AssemblyProduct("TrayScope")]
[assembly: AssemblyVersion("0.2.0.0")]
[assembly: AssemblyFileVersion("0.2.0.0")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace TrayScope
{
    internal static class Program
    {
        internal static bool Relaunch(string args)
        {
            var info = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, args)
            {
                UseShellExecute = true,
                Verb = "runas",
            };
            using (var child = Process.Start(info))
                return child != null;
        }

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--cpu-reader")
                return CpuBridge.Serve(args);
            string key = @"Local\TrayScope-" + WindowsIdentity.GetCurrent().User.Value;
            bool restart = Array.IndexOf(args, "--elevated") >= 0;
            using (var gate = new Mutex(false, key))
            {
                bool own;
                try
                {
                    own = gate.WaitOne(restart ? 10000 : 0);
                }
                catch (AbandonedMutexException)
                {
                    own = true;
                }
                if (!own)
                {
                    try
                    {
                        using (
                            var ev = EventWaitHandle.OpenExisting(
                                key + "-show",
                                System.Security.AccessControl.EventWaitHandleRights.Modify
                            )
                        )
                            ev.Set();
                    }
                    catch (Exception)
                    {
                        MessageBox.Show(
                            "TrayScope is already running. Click its tray icon to open it.",
                            "TrayScope"
                        );
                    }
                    return 0;
                }
                try
                {
                    using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, key + "-show"))
                    {
                        System.Windows.Forms.Application.EnableVisualStyles();
                        var prefs = Preferences.Load(Preferences.Settings);
                        bool limited = Array.IndexOf(args, "--basic") >= 0;
                        if (!limited && !prefs.NativeCpu.HasValue && prefs.Sensors)
                        {
                            bool? choice = SensorChoice.Ask(prefs);
                            if (!choice.HasValue)
                                return 0;
                            prefs.NativeCpu = choice.Value;
                            try
                            {
                                prefs.Save(Preferences.Settings);
                            }
                            catch (Exception)
                            {
                                limited = true;
                                MessageBox.Show(
                                    "TrayScope could not save your choice. Basic monitoring will continue for this session.",
                                    "TrayScope"
                                );
                            }
                        }
                        // A modal first-run window runs a nested dispatcher. Create Application only
                        // after it closes so WPF cannot fire Startup before the host is attached.
                        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                        var host = new Host(app, signal, new State(prefs, Preferences.LogRoot));
                        host.Limited = limited;
                        app.Startup += delegate
                        {
                            host.Start(args);
                        };
                        app.Exit += delegate
                        {
                            host.Dispose();
                        };
                        return app.Run();
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        ex.GetBaseException().Message,
                        "TrayScope could not start",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error
                    );
                    return 1;
                }
                finally
                {
                    gate.ReleaseMutex();
                }
            }
        }
    }

    internal sealed class Host : IDisposable
    {
        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr window, int id);

        internal bool Limited;
        bool resetCpu;
        readonly Application app;
        readonly State state;
        readonly BackgroundWorker worker = new BackgroundWorker();
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
        readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly EventWaitHandle signal;
        DateTime lastWarning = DateTime.MinValue,
            lastStatus = DateTime.MinValue;
        Design design;
        Dashboard main;
        readonly Dictionary<Module, Flyout> panels = new Dictionary<Module, Flyout>();
        StripWindow strip;
        Tray tray;
        IntPtr handle;
        Monitor monitor;
        bool shutting,
            pending,
            running,
            disposed,
            rebuilding;
        Plan? pendingPlan;
        Cooling? pendingCooling;
        Module start;
        RegisteredWaitHandle secondInstance;

        internal Host(Application app, EventWaitHandle signal)
            : this(app, signal, new State(Preferences.Load(Preferences.Settings), Preferences.LogRoot)) { }

        internal Host(Application app, EventWaitHandle signal, State model)
        {
            this.app = app;
            this.signal = signal;
            state = model;
        }

        internal void Start(string[] args)
        {
            start = Array.IndexOf(args, "--sensors") >= 0 ? Module.Sensors : Module.Overview;

            design = new Design(state.Pref);
            main = new Dashboard(state);
            app.MainWindow = main;
            handle = new WindowInteropHelper(main).EnsureHandle();
            HwndSource.FromHwnd(handle).AddHook(Hook);

            strip = new StripWindow(state);
            tray = new Tray(state);
            state.Open = m =>
            {
                DismissPanels();
                main.Present(m, design);
            };
            state.Popup = PresentPanel;
            state.Rebuild = ScheduleRebuild;
            state.Refresh = Refresh;
            state.Exit = Quit;
            state.Control = Request;
            state.Elevate = Elevate;
            state.ChooseCpu = ChooseCpu;
            state.Message = msg => Notify(msg, true);

            if (state.Pref.Logging || Array.IndexOf(args, "--log") >= 0)
                state.StartLog();
            main.Closing += delegate(object sender, CancelEventArgs e)
            {
                if (!shutting)
                {
                    e.Cancel = true;
                    main.Hide();
                    tray.Notify(
                        "TrayScope is in the tray",
                        "Right-click a widget to exit. Monitoring continues.",
                        false
                    );
                }
            };
            strip.Closing += delegate(object sender, CancelEventArgs e)
            {
                if (!shutting)
                {
                    e.Cancel = true;
                    state.ToggleStrip();
                }
            };

            secondInstance = ThreadPool.RegisterWaitForSingleObject(
                signal,
                delegate(object o, bool timeout)
                {
                    app.Dispatcher.BeginInvoke(
                        new Action(() =>
                        {
                            if (!shutting)
                                state.Open(Module.Overview);
                        })
                    );
                },
                null,
                Timeout.Infinite,
                false
            );
            worker.DoWork += Read;
            worker.RunWorkerCompleted += Done;
            timer.Tick += delegate
            {
                Begin();
            };
            clock.Tick += delegate
            {
                if (
                    (main.IsVisible && main.Current == Module.Clock)
                    || panels.Values.Any(x => x.IsVisible && x.Current == Module.Clock)
                )
                {
                    if (main.Current == Module.Clock)
                        main.Refresh();
                    foreach (var panel in panels.Values)
                        if (panel.Current == Module.Clock)
                            panel.Refresh();
                }
                if (state.Status != "" && (DateTime.UtcNow - lastStatus).TotalSeconds > 12)
                    state.StatusText("");
            };
            SystemEvents.UserPreferenceChanged += ThemeChanged;
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            SyncHotkey();
            tray.Sync();
            if (
                (!state.Pref.StartSmall && Array.IndexOf(args, "--tray") < 0)
                || start == Module.Sensors
                || Array.IndexOf(args, "--show") >= 0
            )
                main.Present(start, design);
            strip.Present(design);
            timer.Interval = TimeSpan.FromSeconds(state.Pref.Interval);
            timer.Start();
            clock.Start();
            Begin();
        }

        void DismissPanels()
        {
            foreach (var panel in panels.Values)
                if (!panel.Pinned && panel.IsVisible)
                    panel.Hide();
        }

        void PresentPanel(Module m)
        {
            Flyout panel;
            if (!panels.TryGetValue(m, out panel))
            {
                panel = new Flyout(state);
                panel.Closing += delegate(object sender, CancelEventArgs e)
                {
                    if (!shutting)
                    {
                        e.Cancel = true;
                        panel.Hide();
                    }
                };
                panels.Add(m, panel);
            }
            foreach (var other in panels.Values)
                if (other != panel && !other.Pinned && other.IsVisible)
                    other.Hide();
            panel.Present(m, design);
        }

        void ThemeChanged(object o, UserPreferenceChangedEventArgs e)
        {
            if (state.Pref.Theme == Theme.System && !disposed)
                app.Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        if (Design.SystemDark() != design.Dark)
                            ScheduleRebuild();
                    })
                );
        }

        void DisplayChanged(object sender, EventArgs args)
        {
            if (!disposed)
                app.Dispatcher.BeginInvoke(new Action(ScheduleRebuild));
        }

        void Notify(string message, bool warn)
        {
            lastStatus = DateTime.UtcNow;
            state.Status = message;
            tray.Notify("TrayScope", message, warn);
            Refresh();
        }

        void SyncHotkey()
        {
            bool wanted = state.Pref.Hotkey && Legion.Elevated && Legion.Matched;
            if (state.HotkeyActive && !wanted)
            {
                UnregisterHotKey(handle, 92);
                state.HotkeyActive = false;
            }
            else if (!state.HotkeyActive && wanted)
            {
                state.HotkeyActive = RegisterHotKey(handle, 92, 0x4003, 0x78);
                if (!state.HotkeyActive)
                    Notify("Ctrl + Alt + F9 is unavailable. Use the tray menu.", true);
            }
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x312 && w.ToInt32() == 92 && state.HotkeyActive)
            {
                handled = true;
                Request(state.Now.Plan == Plan.Balanced ? Plan.Performance : Plan.Balanced, null);
            }
            return IntPtr.Zero;
        }

        void ScheduleRebuild()
        {
            if (rebuilding || shutting)
                return;
            rebuilding = true;
            app.Dispatcher.BeginInvoke(
                new Action(
                    delegate
                    {
                        rebuilding = false;
                        if (shutting)
                            return;
                        design = new Design(state.Pref);
                        if (main.IsVisible)
                            main.Render(main.Current, design);
                        foreach (var panel in panels.Values)
                            if (panel.IsVisible)
                                panel.Content = panel.Build(panel.Current, design);
                        strip.Present(design);
                        tray.Sync();
                        SyncHotkey();
                        timer.Interval = TimeSpan.FromSeconds(state.Pref.Interval);
                    }
                )
            );
        }

        void Refresh()
        {
            if (shutting)
                return;
            main.Refresh();
            foreach (var panel in panels.Values)
                panel.Refresh();
            strip.Refresh();
            tray.Refresh();
        }

        void Request(Plan? plan, Cooling? cooling)
        {
            if (state.Working || shutting)
                return;
            if (!state.CanControl)
            {
                Notify("Legion fan controls are unavailable. Open Sensors for details.", true);
                return;
            }
            pendingPlan = plan;
            pendingCooling = cooling;
            pending = true;
            state.Working = true;
            state.Status = "";
            Refresh();
            Begin();
        }

        sealed class Job
        {
            public bool Change,
                Tasks,
                Sensors,
                NativeCpu,
                ResetCpu,
                PreferCore,
                Graphics,
                Bluetooth;
            public Plan? Plan;
            public Cooling? Cooling;
            public string Error,
                Fault;
            public Sample Data;
        }

        void Begin()
        {
            if (running || shutting)
                return;
            var p = state.Pref;
            var job = new Job
            {
                Change = pending,
                Plan = pendingPlan,
                Cooling = pendingCooling,
                Tasks = p.Processes,
                Sensors = p.Sensors,
                NativeCpu = p.NativeCpu == true && !Limited,
                ResetCpu = resetCpu,
                PreferCore = p.PreferCore,
                Graphics = p.Gpu,
                Bluetooth = p.Bluetooth,
            };
            running = true;
            resetCpu = false;
            pending = false;
            worker.RunWorkerAsync(job);
        }

        void Read(object sender, DoWorkEventArgs e)
        {
            var job = (Job)e.Argument;
            if (monitor == null)
                monitor = new Monitor();
            if (job.ResetCpu)
                monitor.ResetCpu();
            if (job.Change)
            {
                try
                {
                    monitor.Change(job.Plan, job.Cooling);
                }
                catch (Exception ex)
                {
                    job.Error = ex.Message;
                }
            }
            job.Data = monitor.Read(
                job.Tasks,
                job.Sensors,
                job.Graphics,
                job.Bluetooth,
                job.NativeCpu,
                job.PreferCore
            );
            job.Fault = string.Join(", ", monitor.Errors.Keys);
            e.Result = job;
        }

        void Done(object sender, RunWorkerCompletedEventArgs e)
        {
            running = false;
            if (shutting)
            {
                app.Shutdown();
                return;
            }
            if (e.Error != null)
            {
                state.Working = false;
                if (state.Fault == "")
                    Notify("A sampler failed. Retrying on the next update.", true);
                state.Fault = e.Error.GetType().Name;
            }
            else
            {
                var job = (Job)e.Result;
                bool before = state.CanControl;
                state.Fault = job.Fault;
                if (job.Change)
                    state.Working = false;
                if (Limited && job.Sensors && state.Pref.NativeCpu == true)
                    job.Data.SensorNote =
                        "Basic monitoring is active. Choose Set up to allow hardware access.";
                state.Push(job.Data);
                if (before != state.CanControl)
                    ScheduleRebuild();
                if (job.Change)
                {
                    Notify(
                        job.Error
                            ?? (
                                job.Data.Plan
                                + " · "
                                + (job.Data.Max == true ? "Maximum fans" : "Automatic cooling")
                            ),
                        job.Error != null
                    );
                    timer.Stop();
                    timer.Start();
                }
                if (state.Pref.FanAlerts && !job.Change && state.LostMax)
                    Notify("Maximum fan mode ended. Check Sensors if the change was unexpected.", true);
                if (state.Pref.FanAlerts && state.SlowFanSamples == Math.Max(3, 15 / state.Pref.Interval))
                    Notify(
                        "Maximum mode is selected but a fan is below 5,100 RPM. Check airflow and readings.",
                        true
                    );
                if (state.Hot && state.Pref.Alert && (DateTime.UtcNow - lastWarning).TotalMinutes >= 1)
                {
                    lastWarning = DateTime.UtcNow;
                    tray.Notify(
                        "CPU temperature warning",
                        Fmt.C(job.Data.AlertTemperature) + " reported. Check cooling and reduce load.",
                        true
                    );
                    System.Media.SystemSounds.Exclamation.Play();
                }
            }
            if (pending || resetCpu)
                Begin();
        }

        void ChooseCpu()
        {
            if (state.Working)
                return;
            var pref = state.Pref;
            bool? choice = SensorChoice.Ask(pref);
            if (!choice.HasValue)
                return;
            Limited = false;
            pref.NativeCpu = choice.Value;
            pref.Sensors = true;
            state.Changed();
            resetCpu = true;
            Begin();
        }

        void Elevate()
        {
            if (Legion.Elevated || state.Working)
                return;
            try
            {
                if (
                    Program.Relaunch(
                        "--elevated --sensors"
                            + (state.Log.Recording ? " --log" : "")
                            + (Limited ? " --basic" : "")
                    )
                )
                    Quit();
            }
            catch (Win32Exception)
            {
                Notify("Fan control access canceled. Monitoring continues.", false);
            }
        }

        void Quit()
        {
            if (shutting)
                return;
            if (state.Working)
            {
                Notify("Wait for the fan change to finish before exiting.", true);
                return;
            }
            shutting = true;
            timer.Stop();
            clock.Stop();
            if (!running)
                app.Shutdown();
            else
            {
                // An optional provider can be slow. Never delay shutdown indefinitely on a read.
                var close = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                close.Tick += delegate
                {
                    close.Stop();
                    app.Shutdown();
                };
                close.Start();
            }
        }

        public void Dispose()
        {
            disposed = true;
            SystemEvents.UserPreferenceChanged -= ThemeChanged;
            SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            if (secondInstance != null)
                secondInstance.Unregister(null);
            if (state.HotkeyActive)
                UnregisterHotKey(handle, 92);
            if (tray != null)
                tray.Dispose();
            if (monitor != null)
            {
                if (running)
                    monitor.ReleaseCpu();
                else
                    monitor.Dispose();
            }
        }
    }
}
