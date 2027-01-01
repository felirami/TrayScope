using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace TrayScope
{
    // Presentation state only. Samples arrive on the UI thread after all sensor reads complete.
    internal sealed class State
    {
        public readonly Preferences Pref;
        public readonly Sessions Log;
        public readonly List<Sample> History = new List<Sample>();
        public Sample Now = new Sample();
        public SessionStats Saved;
        public string SavedName;
        public bool LoadedOnly,
            Working,
            Importing,
            HotkeyActive,
            Demo = false;
        public string Status = "",
            Fault = "";
        public int SlowFanSamples;
        public bool LostMax;
        public string SettingsTab = "Widgets";
        public int Month;
        public Action Rebuild = delegate { };
        public Action Refresh = delegate { };
        public Action<Module> Open = delegate { };
        public Action<Module> Popup = delegate { };
        public Action<string> Message = delegate { };
        public Action<Plan?, Cooling?> Control = delegate { };
        public Action Elevate = delegate { };
        public Action ChooseCpu = delegate { };
        public Action Exit = delegate { };

        public bool HasLegion()
        {
            return Demo || Legion.Matched;
        }

        public bool CanControl
        {
            get { return Demo || (Legion.Matched && Legion.Elevated && Now.Max.HasValue); }
        }
        public SessionStats Viewed
        {
            get
            {
                var stats = Saved ?? Log.Stats;
                return LoadedOnly ? stats.Loaded : stats;
            }
        }
        public bool Hot
        {
            get { return Now.AlertTemperature >= Pref.Threshold; }
        }

        public State(Preferences preferences, string dir)
        {
            Pref = preferences;
            Log = new Sessions(dir);
        }

        public void Push(Sample next)
        {
            LostMax = Now.Max == true && next.Max == false;
            SlowFanSamples =
                next.Max == true && Math.Min(next.FanA, next.FanB) < 5100 ? SlowFanSamples + 1 : 0;
            Now = next;
            if (History.Count != 0 && History[History.Count - 1].Time > next.Time)
                History.Clear();
            History.Add(next.ChartCopy());
            int trim = 0;
            while (trim < History.Count && (next.Time - History[trim].Time).TotalHours > 1)
                trim++;
            if (trim > 0)
                History.RemoveRange(0, trim);
            if (History.Count > 3800)
                History.RemoveRange(0, History.Count - 3800);
            bool on = Log.Recording;
            Log.Record(next, Pref.Threshold);
            if (on && !Log.Recording)
                Message(Log.Error);
            Refresh();
        }

        public void Save()
        {
            if (Demo)
                return;
            try
            {
                Pref.Save(Preferences.Settings);
            }
            catch (Exception ex)
            {
                Message("Could not save settings. " + ex.Message);
            }
        }

        public void Changed()
        {
            Save();
            Rebuild();
        }

        public void StartLog()
        {
            if (Demo)
                return;
            try
            {
                Log.Start();
                Saved = null;
                SavedName = null;
                Status = "";
            }
            catch (Exception ex)
            {
                Message("Could not create the session. " + ex.Message);
            }
            Rebuild();
        }

        public void ToggleLog()
        {
            if (Log.PathName == null || Log.Error != null)
            {
                StartLog();
                return;
            }
            Log.Recording = !Log.Recording;
            Saved = null;
            SavedName = null;
            Rebuild();
        }

        public void OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(Preferences.LogRoot);
                Process.Start(
                    Path.Combine(Environment.SystemDirectory, "explorer.exe"),
                    "\"" + Preferences.LogRoot + "\""
                );
            }
            catch (Exception ex)
            {
                Message(ex.Message);
            }
        }

        public void Import()
        {
            if (Importing)
                return;
            string path;
            using (
                var dialog = new Forms.OpenFileDialog
                {
                    Title = "Review a recorded session",
                    Filter = "TrayScope and Legion Cooling logs|*.csv",
                    CheckFileExists = true,
                    RestoreDirectory = true,
                    InitialDirectory = Preferences.LogRoot,
                }
            )
            {
                if (dialog.ShowDialog() != Forms.DialogResult.OK)
                    return;
                path = dialog.FileName;
            }
            Importing = true;
            var worker = new System.ComponentModel.BackgroundWorker();
            worker.DoWork += delegate(object sender, System.ComponentModel.DoWorkEventArgs args)
            {
                args.Result = Sessions.Load(path);
            };
            worker.RunWorkerCompleted += delegate(
                object sender,
                System.ComponentModel.RunWorkerCompletedEventArgs args
            )
            {
                Importing = false;
                if (args.Error != null)
                    Message(args.Error.Message);
                else
                {
                    Saved = (SessionStats)args.Result;
                    SavedName = Path.GetFileName(path);
                }
                Rebuild();
            };
            worker.RunWorkerAsync();
            Rebuild();
        }

        public void GoSettings(string tab)
        {
            SettingsTab = tab;
            Open(Module.Preferences);
        }

        public void ToggleStrip()
        {
            Pref.ShowStrip = !Pref.ShowStrip;
            if (Pref.ShowStrip && !Pref.Tiles.Any(t => t.Strip))
                Pref.For(Module.Cpu).Strip = true;
            Changed();
        }

        public void StatusText(string message)
        {
            Status = message;
            Refresh();
        }
    }
}
