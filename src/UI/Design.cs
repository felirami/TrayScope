using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace TrayScope
{
    internal sealed class Design
    {
        static readonly Dictionary<string, Brush> cache = new Dictionary<string, Brush>();
        public readonly bool Dark;
        public readonly Brush Canvas,
            Rail,
            Surface,
            Inset,
            Line,
            Ink,
            Muted,
            Faint,
            Hover,
            Accent,
            Soft,
            Alert,
            Good;
        public static readonly FontFamily Typeface = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily Mono = new FontFamily("Cascadia Mono, Consolas");
        public readonly Preferences Pref;

        public static Brush Paint(string hex)
        {
            Brush result;
            if (!cache.TryGetValue(hex, out result))
            {
                result = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                result.Freeze();
                cache.Add(hex, result);
            }
            return result;
        }

        public static Brush Alpha(Brush brush, double opacity)
        {
            var b = brush.Clone();
            b.Opacity = opacity;
            b.Freeze();
            return b;
        }

        public static bool SystemDark()
        {
            try
            {
                return Convert.ToInt32(
                        Registry.GetValue(
                            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                            "AppsUseLightTheme",
                            1
                        )
                    ) == 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public Design(Preferences pref)
        {
            Pref = pref;
            Dark = pref.Theme == Theme.Dark || (pref.Theme == Theme.System && SystemDark());
            Canvas = Paint(Dark ? "#121419" : "#F4F5F8");
            Rail = Paint(Dark ? "#191C22" : "#EAEDF2");
            Surface = Paint(Dark ? "#20232B" : "#FFFFFF");
            Inset = Paint(Dark ? "#2A2E38" : "#EDF0F5");
            Line = Paint(Dark ? "#343842" : "#DDE1E9");
            Ink = Paint(Dark ? "#F3F5FA" : "#162034");
            Muted = Paint(Dark ? "#A8B1C3" : "#556278");
            Faint = Paint(Dark ? "#919BAC" : "#637086");
            Hover = Paint(Dark ? "#303642" : "#DDE4EE");
            Accent = Paint(Dark ? "#81BEFF" : "#1764C1");
            Soft = Paint(Dark ? "#273C56" : "#D8E9FF");
            Alert = Paint(Dark ? "#FF907B" : "#BE422B");
            Good = Paint(Dark ? "#59DCB5" : "#007F63");
        }

        public Brush Hue(Module m)
        {
            Brush b = Paint(Pref.Hue(m));
            if (Dark)
                return b;
            Color c = ((SolidColorBrush)b).Color;
            return Paint(
                string.Format(
                    Fmt.Inv,
                    "#{0:X2}{1:X2}{2:X2}",
                    (int)(c.R * .62),
                    (int)(c.G * .62),
                    (int)(c.B * .73)
                )
            );
        }

        public static StackPanel Stack(params UIElement[] children)
        {
            var p = new StackPanel();
            foreach (var child in children)
                if (child != null)
                    p.Children.Add(child);
            return p;
        }

        public static StackPanel Row(params UIElement[] children)
        {
            var p = Stack(children);
            p.Orientation = Orientation.Horizontal;
            return p;
        }

        public static Grid Columns(double gap, params UIElement[] children)
        {
            var p = new Grid();
            for (int i = 0; i < children.Length; i++)
            {
                p.ColumnDefinitions.Add(
                    new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }
                );
                var a = children[i] as FrameworkElement;
                if (a == null)
                    continue;
                a.Margin = new Thickness(
                    a.Margin.Left + (i == 0 ? 0 : gap / 2),
                    a.Margin.Top,
                    a.Margin.Right + (i == children.Length - 1 ? 0 : gap / 2),
                    a.Margin.Bottom
                );
                Grid.SetColumn(a, i);
                p.Children.Add(a);
            }
            return p;
        }

        public static DockPanel Pair(UIElement left, UIElement right)
        {
            var p = new DockPanel();
            DockPanel.SetDock(right, Dock.Right);
            p.Children.Add(right);
            p.Children.Add(left);
            return p;
        }

        public static FrameworkElement Gap(double height)
        {
            return new Border { Height = height };
        }

        public static FrameworkElement Space(double width)
        {
            return new Border { Width = width };
        }

        public Border Box(
            UIElement child,
            Brush color,
            double radius,
            double padding = 0,
            bool border = false
        )
        {
            return new Border
            {
                Child = child,
                Background = color,
                CornerRadius = new CornerRadius(radius),
                Padding = new Thickness(padding),
                BorderBrush = border ? Line : null,
                BorderThickness = new Thickness(border ? 1 : 0),
                SnapsToDevicePixels = true,
            };
        }

        public Border Card(UIElement child, double pad = 17)
        {
            return Box(child, Surface, 13, pad, true);
        }

        public Border Sep(double margin = 10)
        {
            return new Border
            {
                Height = 1,
                Background = Line,
                Margin = new Thickness(0, margin, 0, margin),
            };
        }

        public TextBlock Text(string text, double size = 13, Brush color = null, bool strong = false)
        {
            var label = new TextBlock
            {
                Text = text,
                FontFamily = Typeface,
                FontSize = size,
                Foreground = color ?? Ink,
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            System.Windows.Documents.Typography.SetNumeralAlignment(label, FontNumeralAlignment.Tabular);
            return label;
        }

        public TextBlock Note(string text)
        {
            var t = Text(text, 12.5, Muted);
            t.TextWrapping = TextWrapping.Wrap;
            t.LineHeight = 19;
            return t;
        }

        public TextBlock Caption(string text)
        {
            return Text(text, 12, Muted, true);
        }

        public Border Dot(Brush color, double px = 7)
        {
            return new Border
            {
                Width = px,
                Height = px,
                Background = color,
                CornerRadius = new CornerRadius(px / 2),
                VerticalAlignment = VerticalAlignment.Center,
            };
        }

        public Button Button(string name, Action click, bool active = false)
        {
            var b = Button(
                Text(name, 12.5, active ? Accent : Ink, true),
                click,
                active ? Soft : Inset,
                name
            );
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            return b;
        }

        public Button Button(
            UIElement body,
            Action click,
            Brush fill,
            string name,
            double horizontal = 12,
            double vertical = 7,
            double radius = 7
        )
        {
            var b = new Button
            {
                Content = body,
                Cursor = Cursors.Hand,
                Padding = new Thickness(horizontal, vertical, horizontal, vertical),
                Background = fill ?? Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center,
                FocusVisualStyle = null,
            };
            AutomationProperties.SetName(b, name);
            var template = new ControlTemplate(typeof(Button));
            var shell = new FrameworkElementFactory(typeof(Border), "shell");
            shell.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            shell.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            shell.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            shell.SetValue(
                Border.BackgroundProperty,
                new TemplateBindingExtension(Control.BackgroundProperty)
            );
            shell.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            presenter.SetValue(
                FrameworkElement.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty)
            );
            shell.AppendChild(presenter);
            template.VisualTree = shell;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Hover, "shell"));
            template.Triggers.Add(hover);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Accent, "shell"));
            template.Triggers.Add(focus);
            var down = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            down.Setters.Add(new Setter(UIElement.OpacityProperty, .72, "shell"));
            template.Triggers.Add(down);
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, .43, "shell"));
            template.Triggers.Add(disabled);
            b.Template = template;
            b.Click += delegate
            {
                click();
            };
            return b;
        }

        public Button IconButton(string glyph, string name, Action action)
        {
            var b = Button(Icon(glyph, Muted, 16), action, Brushes.Transparent, name, 7, 7);
            b.ToolTip = name;
            return b;
        }

        public static FrameworkElement Icon(string key, Brush color, double size = 18)
        {
            string path;
            if (!Paths.TryGetValue(key, out path))
                path = Paths["Overview"];
            var canvas = new Canvas { Width = 24, Height = 24 };
            var p = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(path),
                Stroke = color,
                StrokeThickness = 1.75,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
            };
            canvas.Children.Add(p);
            return new Viewbox
            {
                Child = canvas,
                Width = size,
                Height = size,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }

        public static UIElement Logo(double size)
        {
            var bars = new Canvas { Width = 32, Height = 32 };
            int[] heights = { 8, 15, 21, 12 };
            string[] colors = { "#59DFC1", "#70E7FF", "#879DFF", "#C2ACFF" };
            for (int i = 0; i < 4; i++)
            {
                var b = new Border
                {
                    Background = Paint(colors[i]),
                    CornerRadius = new CornerRadius(2),
                    Width = 3.6,
                    Height = heights[i],
                };
                System.Windows.Controls.Canvas.SetTop(b, 26 - heights[i]);
                System.Windows.Controls.Canvas.SetLeft(b, 5.4 + i * 5.9);
                bars.Children.Add(b);
            }
            return new Viewbox
            {
                Width = size,
                Height = size,
                Child = new Border
                {
                    Background = Paint("#132134"),
                    CornerRadius = new CornerRadius(8),
                    Child = bars,
                },
            };
        }

        static readonly Dictionary<string, string> Paths = new Dictionary<string, string>
        {
            { "Overview", "M3 3H10V10H3Z M14 3H21V10H14Z M3 14H10V21H3Z M14 14H21V21H14Z" },
            {
                "Cpu",
                "M5 5H19V19H5Z M9 9H15V15H9Z M9 2V5 M15 2V5 M9 19V22 M15 19V22 M2 9H5 M2 15H5 M19 9H22 M19 15H22"
            },
            {
                "Gpu",
                "M2 3V19H21V6H2 M6 19V22 M11 19V22 M7 12.5A4 4 0 1 1 15 12.5A4 4 0 1 1 7 12.5 M18 10V15"
            },
            {
                "Memory",
                "M2 5H22V17H2Z M5 9V13 M9 9V13 M13 9V13 M17 9V13 M5 17V20 M10 17V20 M15 17V20 M20 17V20"
            },
            { "Storage", "M3 13L6 4H18L21 13V20H3Z M3 13H21 M7 16.5H9 M16 16.5H17" },
            { "Network", "M3 8L8 3L13 8 M8 3V18 M11 16L16 21L21 16 M16 21V6" },
            { "Battery", "M2 6H20V18H2Z M22 10V14 M6 10V14 M10 10V14 M14 10V14" },
            { "Sensors", "M9 14V5A3 3 0 0 1 15 5V14A5 5 0 1 1 9 14 M12 10V18 M18 6H21 M18 10H20" },
            { "Bluetooth", "M5 6L18 17L11 22V2L18 7L5 18" },
            { "Clock", "M2 12A10 10 0 1 1 22 12A10 10 0 1 1 2 12 M12 6V12L16 14" },
            { "Sessions", "M3 3V20H22 M7 15L12 9L16 12L21 5" },
            {
                "Preferences",
                "M3 6H8 M12 6H21 M3 12H14 M18 12H21 M3 18H6 M10 18H21 M8 6A2 2 0 1 1 12 6A2 2 0 1 1 8 6 M14 12A2 2 0 1 1 18 12A2 2 0 1 1 14 12 M6 18A2 2 0 1 1 10 18A2 2 0 1 1 6 18"
            },
            { "Strip", "M2 5H22V19H2Z M5 15V12 M8 15V9 M11 15V11 M15 10H19 M15 14H18" },
            { "Pin", "M8 3H16 M9 3L8 10L5 13V15H19V13L16 10L15 3 M12 15V22" },
            { "Close", "M5 5L19 19 M19 5L5 19" },
            { "Up", "M5 15L12 8L19 15" },
            { "Down", "M5 9L12 16L19 9" },
            { "Open", "M10 5H4V20H19V14 M14 4H20V10 M20 4L10 14" },
            { "Next", "M9 5L16 12L9 19" },
            { "Back", "M15 5L8 12L15 19" },
            { "Grip", "M9 6V7 M15 6V7 M9 11V12 M15 11V12 M9 16V17 M15 16V17" },
            { "Check", "M4 12L9 17L20 6" },
            { "Folder", "M2 6V20H22V7H11L9 4H2Z M3 10H21" },
            { "Minus", "M5 12H19" },
            { "Plus", "M5 12H19 M12 5V19" },
        };
    }
}
