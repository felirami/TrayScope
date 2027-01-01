using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Forms = System.Windows.Forms;

namespace TrayScope
{
    internal static class Placement
    {
        public static Rect WorkArea(Window w, Forms.Screen screen)
        {
            var v = screen.WorkingArea;
            var source = PresentationSource.FromVisual(w);
            Matrix transform =
                source != null && source.CompositionTarget != null
                    ? source.CompositionTarget.TransformFromDevice
                    : Matrix.Identity;
            Point pt = transform.Transform(new Point(v.Left, v.Top));
            Point end = transform.Transform(new Point(v.Right, v.Bottom));
            return new Rect(pt, end);
        }

        public static void NearMouse(Window w)
        {
            var mouse = Forms.Cursor.Position;
            Rect area = WorkArea(w, Forms.Screen.FromPoint(mouse));
            var source = PresentationSource.FromVisual(w);
            Point p = new Point(mouse.X, mouse.Y);
            if (source != null && source.CompositionTarget != null)
                p = source.CompositionTarget.TransformFromDevice.Transform(p);
            double x = Fmt.Clamp(
                p.X - w.ActualWidth / 2,
                area.Left,
                Math.Max(area.Left, area.Right - w.ActualWidth)
            );
            double y = p.Y + 8 + w.ActualHeight <= area.Bottom ? p.Y + 8 : p.Y - 8 - w.ActualHeight;
            w.Left = x;
            w.Top = Fmt.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - w.ActualHeight));
        }

        public static void Style(Window window)
        {
            window.FontFamily = Design.Typeface;
            window.UseLayoutRounding = true;
            window.SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(window, TextRenderingMode.Auto);
        }
    }

    internal sealed class Dashboard : Window
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public Module Current = Module.Overview;
        readonly State state;
        View view;
        ScrollViewer scroll;
        string lastTab;

        public Dashboard(State s)
        {
            state = s;
            Title = "TrayScope";
            Width = Math.Min(1100, SystemParameters.WorkArea.Width * .96);
            Height = Math.Min(778, SystemParameters.WorkArea.Height * .95);
            MinWidth = Math.Min(922, Width);
            MinHeight = Math.Min(550, Height);
            Background = Design.Paint("#191C22");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Placement.Style(this);
            StateChanged += delegate
            {
                if (WindowState == WindowState.Minimized)
                    Hide();
            };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    Hide();
                    e.Handled = true;
                }
                if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.OemComma)
                {
                    state.Open(Module.Preferences);
                    e.Handled = true;
                }
            };
        }

        public FrameworkElement Build(Module module, Design ui)
        {
            bool same = module == Current && lastTab == state.SettingsTab;
            double offset = same && scroll != null ? scroll.VerticalOffset : 0;
            Current = module;
            lastTab = state.SettingsTab;
            view = new View(state, ui);
            var layout = new DockPanel { Background = ui.Canvas };
            layout.Children.Add(view.Sidebar(module));
            var body = new DockPanel { Margin = new Thickness(22, 20, 20, 9) };
            var head = new Border { Child = view.PageHeader(module), Margin = new Thickness(0, 0, 6, 17) };
            DockPanel.SetDock(head, Dock.Top);
            body.Children.Add(head);
            var footer = new Border { Child = view.Footer(), Margin = new Thickness(0, 8, 6, 0) };
            DockPanel.SetDock(footer, Dock.Bottom);
            body.Children.Add(footer);
            scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = new Border { Child = view.Page(module), Padding = new Thickness(0, 0, 6, 2) },
                Focusable = false,
            };
            scroll.ScrollToVerticalOffset(offset);
            body.Children.Add(scroll);
            layout.Children.Add(body);
            return layout;
        }

        public void Render(Module m, Design ui)
        {
            Background = ui.Canvas;
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                int dark = ui.Dark ? 1 : 0;
                DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
            }
            var page = Build(m, ui);
            if (SystemParameters.WorkArea.Width < 960)
            {
                page.Width = 930;
                page.Height = 656;
                Content = new Viewbox
                {
                    Child = page,
                    Stretch = Stretch.Uniform,
                    VerticalAlignment = VerticalAlignment.Top,
                };
            }
            else
                Content = page;
        }

        public void Present(Module m, Design ui)
        {
            Render(m, ui);
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            if (!IsVisible)
                Show();
            Activate();
        }

        public void Refresh()
        {
            if (IsVisible && view != null)
                view.Update();
        }
    }

    internal sealed class Flyout : Window
    {
        readonly State state;
        View view;
        public Module Current;
        public bool Pinned { get; private set; }

        public Flyout(State s)
        {
            state = s;
            Title = "TrayScope details";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            SizeToContent = SizeToContent.Height;
            Width = 386;
            Placement.Style(this);
            Deactivated += delegate
            {
                if (!Pinned)
                    Hide();
            };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    Hide();
                    e.Handled = true;
                }
            };
        }

        public FrameworkElement Build(Module m, Design ui)
        {
            Current = m;
            view = new View(state, ui);
            var title = Design.Row(
                Design.Icon(m.ToString(), ui.Hue(m), 19),
                Design.Space(8),
                ui.Text(Catalog.Name(m), 16, ui.Ink, true)
            );
            title.Cursor = Cursors.SizeAll;
            title.MouseLeftButtonDown += delegate
            {
                if (Mouse.LeftButton == MouseButtonState.Pressed)
                    DragMove();
            };
            var pin = ui.IconButton(
                "Pin",
                Pinned ? "Unpin panel" : "Keep open",
                () =>
                {
                    Pinned = !Pinned;
                    Content = Build(m, ui);
                }
            );
            if (Pinned)
                pin.Background = ui.Soft;
            var tools = Design.Row(
                pin,
                ui.IconButton(
                    "Preferences",
                    "Widget settings",
                    () =>
                    {
                        Hide();
                        state.GoSettings("Widgets");
                    }
                ),
                ui.IconButton("Close", "Close panel", Hide)
            );
            var footer = ui.Button(
                Design.Pair(
                    ui.Text(
                        "Open "
                            + (
                                m == Module.Cpu || m == Module.Gpu
                                    ? Catalog.Name(m)
                                    : Catalog.Name(m).ToLowerInvariant()
                            )
                            + " details",
                        12.5,
                        ui.Accent,
                        true
                    ),
                    Design.Icon("Open", ui.Accent, 14)
                ),
                () =>
                {
                    Hide();
                    state.Open(m);
                },
                ui.Inset,
                "Open dashboard",
                11,
                8
            );
            var pane = Design.Stack(
                Design.Pair(title, tools),
                ui.Sep(10),
                view.FlyoutBody(m),
                Design.Gap(13),
                footer
            );
            var shell = ui.Box(
                new ScrollViewer
                {
                    Content = pane,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Focusable = false,
                },
                ui.Surface,
                17,
                16,
                true
            );
            shell.Margin = new Thickness(11);
            shell.Effect = new DropShadowEffect
            {
                ShadowDepth = 2,
                BlurRadius = 14,
                Opacity = .22,
                Color = Colors.Black,
            };
            return shell;
        }

        public void Present(Module m, Design ui)
        {
            if (IsVisible && Current == m)
            {
                if (Pinned)
                    Activate();
                else
                    Hide();
                return;
            }
            Content = Build(m, ui);
            new WindowInteropHelper(this).EnsureHandle();
            MaxHeight = Placement.WorkArea(this, Forms.Screen.FromPoint(Forms.Cursor.Position)).Height - 8;
            if (!IsVisible)
            {
                Opacity = 0;
                Show();
            }
            UpdateLayout();
            Placement.NearMouse(this);
            Opacity = 1;
            Activate();
        }

        public void Refresh()
        {
            if (IsVisible && view != null)
                view.Update();
        }
    }

    internal sealed class StripWindow : Window
    {
        readonly State state;
        View view;

        public StripWindow(State s)
        {
            state = s;
            Title = "TrayScope strip";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            ShowActivated = false;
            Placement.Style(this);
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    s.ToggleStrip();
                    e.Handled = true;
                }
            };
        }

        public FrameworkElement Build(Design ui)
        {
            view = new View(state, ui);
            var grip = ui.Box(Design.Icon("Grip", ui.Faint, 17), Brushes.Transparent, 4, 2);
            grip.ToolTip = "Drag to move · double-click for overview";
            grip.Cursor = Cursors.SizeAll;
            grip.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2)
                {
                    state.Open(Module.Overview);
                    return;
                }
                if (Mouse.LeftButton == MouseButtonState.Pressed)
                {
                    DragMove();
                    state.Pref.StripX = Left;
                    state.Pref.StripY = Top;
                    state.Save();
                }
            };
            var row = Design.Row(grip);
            bool first = true;
            foreach (var tile in state.Pref.Tiles.Where(t => t.Strip))
            {
                if (!first)
                    row.Children.Add(
                        new Border
                        {
                            Width = 1,
                            Height = 18,
                            Background = ui.Line,
                        }
                    );
                row.Children.Add(view.Widget(tile));
                first = false;
            }
            row.Children.Add(
                ui.IconButton("Preferences", "Customize widgets", () => state.GoSettings("Widgets"))
            );
            row.Children.Add(ui.IconButton("Close", "Hide strip", state.ToggleStrip));
            var outer = ui.Box(row, ui.Surface, 14, 3, true);
            outer.Margin = new Thickness(6);
            outer.Effect = new DropShadowEffect
            {
                ShadowDepth = 1,
                BlurRadius = 9,
                Opacity = .24,
            };
            return new Viewbox
            {
                Child = outer,
                MaxWidth = Math.Max(310, SystemParameters.WorkArea.Width - 20),
                StretchDirection = StretchDirection.DownOnly,
            };
        }

        public void Present(Design ui)
        {
            if (!state.Pref.ShowStrip)
            {
                Hide();
                return;
            }
            Topmost = state.Pref.StripOnTop;
            Content = Build(ui);
            if (!IsVisible)
            {
                Opacity = 0;
                Show();
            }
            UpdateLayout();
            var p = state.Pref;
            var screen = Forms.Screen.PrimaryScreen;
            if (Fmt.Valid(p.StripX) && Fmt.Valid(p.StripY))
            {
                var source = PresentationSource.FromVisual(this);
                if (source != null && source.CompositionTarget != null)
                {
                    var pt = source.CompositionTarget.TransformToDevice.Transform(
                        new Point(p.StripX + 10, p.StripY + 10)
                    );
                    screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)pt.X, (int)pt.Y));
                }
            }
            Rect area = Placement.WorkArea(this, screen);
            Left = Fmt.Valid(p.StripX)
                ? Fmt.Clamp(p.StripX, area.Left, Math.Max(area.Left, area.Right - ActualWidth))
                : Math.Max(area.Left, area.Right - ActualWidth - 8);
            Top = Fmt.Valid(p.StripY)
                ? Fmt.Clamp(p.StripY, area.Top, Math.Max(area.Top, area.Bottom - ActualHeight))
                : area.Top + 6;
            Opacity = 1;
        }

        public void Refresh()
        {
            if (IsVisible && view != null)
                view.Update();
        }
    }
}
