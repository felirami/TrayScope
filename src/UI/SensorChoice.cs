using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrayScope
{
    internal static class SensorChoice
    {
        public static void Notices(Design d)
        {
            string text;
            var assembly = typeof(SensorChoice).Assembly;
            using (var one = new StreamReader(assembly.GetManifestResourceStream("TrayScope.License")))
            using (var two = new StreamReader(assembly.GetManifestResourceStream("TrayScope.Notices")))
                text = one.ReadToEnd() + "\n\n" + two.ReadToEnd();
            var box = new TextBox
            {
                IsReadOnly = true,
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                Foreground = d.Ink,
                Background = d.Surface,
                FontFamily = Design.Typeface,
                FontSize = 13,
                Padding = new Thickness(16),
                BorderThickness = new Thickness(0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            };
            new Window
            {
                Title = "TrayScope licenses",
                Width = Math.Min(720, SystemParameters.WorkArea.Width * .9),
                Height = Math.Min(620, SystemParameters.WorkArea.Height * .9),
                Content = box,
                Background = d.Surface,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
            }.ShowDialog();
        }

        internal static FrameworkElement Content(Design d, Action accept, Action decline)
        {
            var labels = Design.Stack();
            labels.Children.Add(
                Design.Row(Design.Logo(34), Design.Space(10), d.Text("TrayScope", 18, d.Ink, true))
            );
            labels.Children.Add(Design.Gap(21));
            labels.Children.Add(d.Text("Show CPU temperature?", 23, d.Ink, true));
            labels.Children.Add(Design.Gap(8));
            labels.Children.Add(
                d.Note(
                    "Read CPU package and core temperatures, clock speeds and power on supported Intel and AMD processors. No other app is needed."
                )
            );
            labels.Children.Add(Design.Gap(16));
            labels.Children.Add(
                d.Box(
                    Design.Stack(
                        Design.Row(
                            Design.Icon("Sensors", d.Hue(Module.Sensors)),
                            Design.Space(7),
                            d.Text("Hardware access", 14, d.Ink, true)
                        ),
                        Design.Gap(7),
                        d.Note(
                            "A CPU reader inside this app needs administrator access to load the Microsoft-signed HAWK driver. Windows may ask for permission each time you launch TrayScope."
                        ),
                        Design.Gap(7),
                        d.Note(
                            "TrayScope releases the driver on exit. Basic monitoring works without it. Change this choice in Settings → General."
                        )
                    ),
                    d.Inset,
                    12,
                    15
                )
            );
            labels.Children.Add(Design.Gap(18));
            labels.Children.Add(
                Design.Columns(
                    8,
                    d.Button("Use basic monitoring", decline),
                    d.Button("Enable CPU readings", accept, true)
                )
            );
            labels.Children.Add(Design.Gap(8));
            labels.Children.Add(
                d.Button(
                    d.Text("View open-source licenses", 12, d.Muted),
                    () => Notices(d),
                    Brushes.Transparent,
                    "Licenses",
                    0,
                    5
                )
            );
            return d.Box(labels, d.Surface, 0, 23);
        }

        public static bool? Ask(Preferences pref)
        {
            var ui = new Design(pref);
            var w = new Window
            {
                Title = "TrayScope · CPU temperature",
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Width = Math.Min(480, SystemParameters.WorkArea.Width * .93),
                MaxHeight = SystemParameters.WorkArea.Height * .92,
                SizeToContent = SizeToContent.Height,
                Background = ui.Surface,
            };
            Placement.Style(w);
            bool? result = null;
            w.Content = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = Content(
                    ui,
                    () =>
                    {
                        result = true;
                        w.Close();
                    },
                    () =>
                    {
                        result = false;
                        w.Close();
                    }
                ),
            };
            w.ShowDialog();
            return result;
        }
    }
}
