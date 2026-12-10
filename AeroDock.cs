using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Interop;
using System.Windows.Threading;

namespace AeroDock
{
    [Flags]
    internal enum DockRevealMode
    {
        Edge = 1,
        Click = 2,
        EdgeAndClick = Edge | Click
    }

    internal sealed partial class Settings
    {
        internal static readonly string Path = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AeroDock", "settings.txt");
        internal bool Motion = true;
        internal bool StartFeedback = true;
        internal string StartColor = "#80C6FF", StartIcon = "", StartHoverIcon = "", StartPressedIcon = "";
        internal string StartNormalColor = "", StartPressedColor = "";
        internal DockHoverStyle HoverStyle;
        internal DockWidgets Widgets = DockWidgets.Cpu | DockWidgets.Memory | DockWidgets.Network | DockWidgets.Battery |
            DockWidgets.Timer | DockWidgets.Codex | DockWidgets.SystemClock;
        internal DockWidgets[] WidgetOrder = WidgetDefinition.ParseOrder("");
        internal bool Clock = true;
        internal bool Light;
        internal int Gap;
        internal DockRevealMode OverlayReveal = DockRevealMode.Edge;
        internal string[] Pins = new string[0];
        internal string[] Recent = new string[0];
        internal string[] DockPins = new string[0];

        internal static Settings Load()
        {
            var result = new Settings();
            if (!File.Exists(Path)) return result;
            bool hasWidgetOrder = false;
            bool hasOptionalDockClock = false;
            foreach (string line in File.ReadAllLines(Path))
            {
                string[] pair = line.Split(new[] { '=' }, 2);
                if (pair.Length != 2) continue;
                switch (pair[0])
                {
                    case "folder":
                        var parts = pair[1].Split('|');
                        if (parts.Length >= 2)
                        {
                            try { result.Folders[Decode(parts[0])] = new PinFolder { Name = Decode(parts[1]), Items = parts.Skip(2).Select(Decode).ToArray() }; }
                            catch (FormatException) { }
                        }
                        break;
                    case "small":
                        try { result.SmallTiles.Add(Decode(pair[1])); } catch (FormatException) { }
                        break;
                    case "large":
                        try { result.LargeTiles.Add(Decode(pair[1])); } catch (FormatException) { }
                        break;
                    case "hoverstyle": result.HoverStyle = pair[1] == "MacOS" ? DockHoverStyle.MacOS : DockHoverStyle.Classic; break;
                    case "motion": result.Motion = pair[1] == "1"; break;
                    case "startfeedback": result.StartFeedback = pair[1] == "1"; break;
                    case "startcolor": try { ColorConverter.ConvertFromString(pair[1]); result.StartColor = pair[1]; } catch { } break;
                    case "startnormalcolor": try { ColorConverter.ConvertFromString(pair[1]); result.StartNormalColor = pair[1]; } catch { } break;
                    case "startpressedcolor": try { ColorConverter.ConvertFromString(pair[1]); result.StartPressedColor = pair[1]; } catch { } break;
                    case "starticon": try { result.StartIcon = Decode(pair[1]); } catch { } break;
                    case "starthovericon": try { result.StartHoverIcon = Decode(pair[1]); } catch { } break;
                    case "startpressedicon": try { result.StartPressedIcon = Decode(pair[1]); } catch { } break;
                    case "widgetorder":
                        result.WidgetOrder = WidgetDefinition.ParseOrder(pair[1]);
                        hasWidgetOrder = true;
                        hasOptionalDockClock = pair[1].Split(',').Any(value => value.Trim() == ((int)DockWidgets.SystemClock).ToString());
                        break;
                    case "widgets":
                        int enabled;
                        if (int.TryParse(pair[1], out enabled)) result.Widgets = (DockWidgets)(enabled & (int)WidgetDefinition.Available);
                        break;
                    case "clock": result.Clock = pair[1] == "1"; break;
                    case "light": result.Light = pair[1] == "1"; break;
                    case "overlayreveal":
                        if (pair[1] == "Click") result.OverlayReveal = DockRevealMode.Click;
                        else if (pair[1] == "EdgeAndClick") result.OverlayReveal = DockRevealMode.EdgeAndClick;
                        else result.OverlayReveal = DockRevealMode.Edge;
                        break;
                    case "gap":
                        int gap;
                        if (int.TryParse(pair[1], out gap)) result.Gap = Math.Max(0, Math.Min(36, gap));
                        break;
                    case "dockpin": result.DockPins = pair[1].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries); break;
                    case "recent":
                        try { result.Recent = pair[1].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(Decode).Take(12).ToArray(); }
                        catch (FormatException) { }
                        break;
                    case "pin": result.Pins = pair[1].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries); break;
                }
            }
            if (!hasWidgetOrder) result.Widgets |= DockWidgets.Codex;
            if (!hasOptionalDockClock) result.Widgets |= DockWidgets.SystemClock;
            return result;
        }

        internal bool ShouldRevealDock(bool pointerAtEdge, bool mouseButtonDown)
        {
            return (pointerAtEdge && (OverlayReveal & DockRevealMode.Edge) != 0) ||
                (mouseButtonDown && (OverlayReveal & DockRevealMode.Click) != 0);
        }

        internal void Save()
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            string temp = Path + "." + Process.GetCurrentProcess().Id + ".tmp";
            var lines = new List<string>(new[] {
                "motion=" + (Motion ? "1" : "0"), "clock=" + (Clock ? "1" : "0"),
                "light=" + (Light ? "1" : "0"), "gap=" + Gap, "pin=" + string.Join("|", Pins), "dockpin=" + string.Join("|", DockPins)
            });
            lines.Add("hoverstyle=" + HoverStyle);
            lines.Add("startfeedback=" + (StartFeedback ? "1" : "0"));
            lines.Add("startcolor=" + StartColor);
            if (!string.IsNullOrEmpty(StartNormalColor)) lines.Add("startnormalcolor=" + StartNormalColor);
            if (!string.IsNullOrEmpty(StartPressedColor)) lines.Add("startpressedcolor=" + StartPressedColor);
            lines.Add("starticon=" + Encode(StartIcon));
            lines.Add("starthovericon=" + Encode(StartHoverIcon));
            lines.Add("startpressedicon=" + Encode(StartPressedIcon));
            lines.Add("widgets=" + (int)Widgets);
            lines.Add("overlayreveal=" + OverlayReveal);
            lines.Add("widgetorder=" + string.Join(",", WidgetOrder.Select(kind => (int)kind)));
            lines.Add("recent=" + string.Join("|", Recent.Select(Encode)));
            foreach (var folder in Folders) lines.Add("folder=" + Encode(folder.Key) + "|" + Encode(folder.Value.Name) + (folder.Value.Items.Length == 0 ? "" : "|" + string.Join("|", folder.Value.Items.Select(Encode))));
            foreach (string target in SmallTiles) lines.Add("small=" + Encode(target));
            foreach (string target in LargeTiles) lines.Add("large=" + Encode(target));
            File.WriteAllLines(temp, lines);
            if (File.Exists(Path)) File.Replace(temp, Path, null);
            else File.Move(temp, Path);
        }
    }

    internal sealed class LaunchItem
    {
        internal readonly string Name, Target, Glyph;
        internal LaunchItem(string name, string target, string glyph)
        {
            Name = name; Target = target; Glyph = glyph;
        }

        internal static LaunchItem FromTarget(string target)
        {
            switch (target.ToLowerInvariant())
            {
                case "explorer.exe": return new LaunchItem("Проводник", target, "\uE8B7");
                case "ms-settings:": return new LaunchItem("Параметры Windows", target, "\uE713");
                case "notepad.exe": return new LaunchItem("Блокнот", target, "\uE70F");
                default:
                    const string appsFolder = "shell:AppsFolder\\";
                    if (target.StartsWith(appsFolder, StringComparison.OrdinalIgnoreCase))
                    {
                        string id = target.Substring(appsFolder.Length).Split('!')[0].Split('_')[0];
                        return new LaunchItem(id.StartsWith("Microsoft.") ? id.Substring(10) : id, target, "\uE71D");
                    }
                    return new LaunchItem(System.IO.Path.GetFileNameWithoutExtension(target), target, "\uE71D");
            }
        }
    }

    internal interface IStartWidget : IDisposable
    {
        FrameworkElement View { get; }
    }

    internal sealed class ClockWidget : IStartWidget
    {
        private readonly TextBlock label;
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        public FrameworkElement View { get { return label; } }
        internal ClockWidget(Brush brush)
        {
            label = new TextBlock { Foreground = brush, FontSize = 14, TextAlignment = TextAlignment.Center };
            timer.Tick += delegate { Update(); };
            Update();
            timer.Start();
        }
        private void Update() { label.Text = DateTime.Now.ToString("HH:mm  ·  d MMMM", new System.Globalization.CultureInfo("ru-RU")); }
        public void Dispose() { timer.Stop(); }
    }

    internal sealed partial class Surface
    {
        private Settings settings;
        private readonly Window dock;
        private Window menu;
        private bool menuClosing;
        private readonly StartSearch startSearch = new StartSearch();
        private List<LaunchItem> catalog;
        private DateTime catalogRead;
        private IStartWidget widget;
        private DateTime settingsStamp;
        private readonly DispatcherTimer refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private Brush Ink { get { return BrushOf(settings.Light ? "#FF252525" : "#FFF2F2F2"); } }
        private Brush Muted { get { return BrushOf(settings.Light ? "#FF606060" : "#FFBDBDBD"); } }

        private AppBar appBar;
        private StartKey startKey;
        private TextBlock taskbarLanguage;
        private DateTime trayOpened;
        private bool trayShowing;
        private bool trayPopupSeen;
        private Button trayButton;
        private Button wifiButton;
        private Button startButton;
        private Border dockPlate;
        private const double DockPlateHeight = 52;
        private const double DockBottomInset = 2;
        private const double DockPopupGap = 10;
        private readonly ShortcutIconCache shortcutIcons = new ShortcutIconCache(192, 6 * 1024 * 1024);
        private IntPtr dockHandle;
        private StackPanel runningRow;
        private DockMagnifier dockMagnifier;
        private AdornerLayer dockIconLayer;
        private StackPanel pinnedRow;
        private readonly Dictionary<IntPtr, Button> running = new Dictionary<IntPtr, Button>();
        private readonly Dictionary<IntPtr, string> runningKeys = new Dictionary<IntPtr, string>();
        private readonly Dictionary<IntPtr, string> runningPackages = new Dictionary<IntPtr, string>();
        private readonly Dictionary<string, Button> pinnedButtons = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> pinKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private IntPtr activeBeforeClick;
        private IntPtr lastExternalForeground;
        private volatile int iconGeneration;
        private bool overlayMode;
        private bool dockHidden;
        private int popupCount;
        private DateTime lastDockInteraction = DateTime.UtcNow;
        private readonly DispatcherTimer visibility = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };

        internal Surface(bool replacing)
        {
            settings = Settings.Load();
            settingsStamp = File.GetLastWriteTimeUtc(Settings.Path);
            dock = Floating();

            dock.Title = "Aero Dock";
            dock.PreviewMouseDown += delegate {
                IntPtr foreground = Desktop.GetForegroundWindow();
                if (foreground != IntPtr.Zero && foreground != dockHandle) activeBeforeClick = foreground;
            };
            dock.ShowActivated = false;
            dock.SizeChanged += delegate { LayoutDock(); };
            dock.SourceInitialized += delegate {
                dockHandle = new WindowInteropHelper(dock).Handle;
                HwndSource.FromHwnd(dockHandle).AddHook(delegate(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled) {
                    const int mouseActivate = 0x21, leftButtonDown = 0x0201;
                    if (message == mouseActivate && ((l.ToInt64() >> 16) & 0xffff) == leftButtonDown)
                    {
                        IntPtr foreground = Desktop.GetForegroundWindow();
                        activeBeforeClick = foreground == IntPtr.Zero || foreground == dockHandle
                            ? lastExternalForeground : foreground;
                        handled = true;
                        // Deliver the click while leaving the application's window active.
                        return new IntPtr(3);
                    }
                    return IntPtr.Zero;
                });
            };
            dock.Loaded += delegate {
                try
                {
                    if (replacing)
                    {
                        appBar = new AppBar(dock);
                        windowEvents = new WindowCloseEvents(dock.Dispatcher, OnApplicationClosed);
                        startKey = new StartKey(dock.Dispatcher, OpenMenu);
                        if (!startKey.IsInstalled)
                            MessageBox.Show("Не удалось подключить клавишу Win. Меню открывается кнопкой на панели.", "Aero Dock");
                    }
                }
                catch (InvalidOperationException ex) { MessageBox.Show(ex.Message, "Aero Dock"); dock.Close(); return; }
                RefreshWindows();
                LayoutDock();
                if (replacing)
                    DockInstallation.Remember(Process.GetCurrentProcess().MainModule.FileName);
            };
            visibility.Tick += delegate { UpdateAutoHide(); };
            visibility.Start();
            dock.Closing += delegate {
                visibility.Stop();
                CloseWifi();
                iconWork.CompleteAdding();
                if (windowEvents != null) windowEvents.Dispose();
                iconGeneration++;
                if (trayShowing) HideTray();
                if (startKey != null) { startKey.Dispose(); startKey = null; }
                if (appBar != null) { appBar.Dispose(); appBar = null; }
            };
            dock.Closed += delegate { refresh.Stop(); if (menu != null) menu.Close(); Application.Current.Shutdown(); };
            BuildDock();
            refresh.Tick += delegate {
                ReloadDockSettings();
                RefreshWindows();
                UpdateWidgets();
                LayoutDock();
                PositionMenu();
            };
            refresh.Start();
        }

        private void ReloadDockSettings()
        {
            DateTime stamp = File.GetLastWriteTimeUtc(Settings.Path);
            if (stamp == settingsStamp) return;
            settings = Settings.Load();
            settingsStamp = stamp;
            if (menu != null) menu.Close();
            CloseWifi();
            BuildDock();
        }

        internal void Show() { dock.Show(); }

        internal bool IsReplacementActive
        {
            get { return appBar != null && !Desktop.IsWindowVisible(Desktop.SystemTaskbar); }
        }

        private void LayoutDock()
        {
            if (appBar != null) appBar.Layout(settings.Gap, overlayMode, DockPlateHeight + DockBottomInset);
            else Position(dock, settings.Gap);
            PositionWifi();
        }

        private void UpdateAutoHide()
        {
            if (appBar == null || dockHandle == IntPtr.Zero) return;
            IntPtr foreground = Desktop.GetForegroundWindow();
            if (foreground != IntPtr.Zero && foreground != dockHandle) lastExternalForeground = foreground;
            TrackActiveWindow();
            bool nextOverlay = Desktop.NeedsOverlay(dockHandle);
            bool enteringOverlay = nextOverlay && !overlayMode;
            if (overlayMode != nextOverlay)
            {
                overlayMode = nextOverlay;
                lastDockInteraction = DateTime.MinValue;
                LayoutDock();
            }
            if (!overlayMode)
            {
                SetDockHidden(false);
                return;
            }
            bool needsReveal = dockHidden || enteringOverlay;
            bool pointerOverDock = Desktop.PointerOverDock(dockHandle, needsReveal);
            bool mouseButtonDown = (settings.OverlayReveal & DockRevealMode.Click) != 0 && Desktop.MouseButtonDown;
            bool interacting = menu != null || trayShowing || popupCount > 0 ||
                (!needsReveal && pointerOverDock) || settings.ShouldRevealDock(pointerOverDock, mouseButtonDown);
            DateTime now = DateTime.UtcNow;
            if (interacting) lastDockInteraction = now;
            SetDockHidden(!interacting && now - lastDockInteraction >= TimeSpan.FromSeconds(2));
        }

        private void SetDockHidden(bool hide, bool animate = true)
        {
            if (dockHidden == hide) return;
            dockHidden = hide;
            var frame = (FrameworkElement)dock.Content;
            var slide = frame.RenderTransform as TranslateTransform;
            if (slide == null) { slide = new TranslateTransform(); frame.RenderTransform = slide; }
            dock.IsHitTestVisible = !hide;
            double offset = hide ? dock.ActualHeight + 8 : 0;
            double opacity = hide ? 0 : 1;
            if (animate && settings.Motion && SystemParameters.ClientAreaAnimation)
            {
                int duration = hide ? 230 : 245;
                slide.BeginAnimation(TranslateTransform.YProperty, InterfaceMotion.To(offset, duration));
                frame.BeginAnimation(UIElement.OpacityProperty, InterfaceMotion.To(opacity, duration));
            }
            else
            {
                slide.BeginAnimation(TranslateTransform.YProperty, null);
                frame.BeginAnimation(UIElement.OpacityProperty, null);
                slide.Y = offset;
                frame.Opacity = opacity;
            }
        }

        private void InvokeApplicationWindow(IntPtr handle)
        {
            if (Desktop.SwitchTo(handle, activeBeforeClick == handle))
                lastExternalForeground = handle;
        }

        private void RefreshWindows()
        {
            IntPtr menuHandle = menu == null ? IntPtr.Zero : new WindowInteropHelper(menu).Handle;
            var windows = Desktop.Windows(dockHandle, menuHandle).ToDictionary(item => item.Handle);
            foreach (IntPtr handle in running.Keys.Where(handle => !windows.ContainsKey(handle)).ToArray())
            {
                AnimateClosingWindow(handle, ClosingTarget(handle, running[handle]));
                runningRow.Children.Remove(running[handle]);
                if (dockMagnifier != null) dockMagnifier.Remove(running[handle]);
                running.Remove(handle);
                runningKeys.Remove(handle);
                runningPackages.Remove(handle);
            }
            IntPtr active = Desktop.GetForegroundWindow();
            foreach (RunningWindow item in windows.Values)
            {
                Button button;
                if (!running.TryGetValue(item.Handle, out button))
                {
                    IntPtr handle = item.Handle;
                    string executable = Desktop.WindowExecutable(handle);
                    string package = Desktop.WindowPackageKey(handle);
                    string target = package ?? executable;
                    button = Tile(new LaunchItem(item.Title, "", "\uE737"), 62, false,
                        delegate { InvokeApplicationWindow(handle); }, neutral: true, dockTile: true, appIcon: true);
                    if (target != null)
                    {
                        button.ContextMenu = NewPopup();
                        button.ContextMenu.Opened += delegate {
                            button.ContextMenu.Items.Clear();
                            button.ContextMenu.Items.Add(DockPinCommand(target));
                        };
                    }
                    running.Add(handle, button);
                    QueueRunningIcon(handle, executable, button);
                    runningKeys.Add(handle, executable);
                    runningPackages.Add(handle, package);
                    RememberWindow(handle);

                }
                button.ToolTip = item.Title;
                System.Windows.Automation.AutomationProperties.SetName(button, item.Title);
                SetAppIconState(button, true, !Desktop.IsIconic(item.Handle));
            }
            UpdateGroupedButtons(active);
        }

        private static readonly Dictionary<string, Brush> Palette = new Dictionary<string, Brush>();

        private static Brush BrushOf(string value)
        {
            Brush brush;
            if (!Palette.TryGetValue(value, out brush))
            {
                brush = (Brush)new BrushConverter().ConvertFromString(value);
                brush.Freeze();
                Palette.Add(value, brush);
            }
            return brush;
        }

        private static Window Floating()
        {
            return new Window {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true,
                Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true,
                SizeToContent = SizeToContent.WidthAndHeight, FontFamily = new FontFamily("Segoe UI"),
                WindowStartupLocation = WindowStartupLocation.Manual, UseLayoutRounding = true
            };
        }

        private static void Position(Window window, double gap)
        {
            Rect area = SystemParameters.WorkArea;
            window.Left = area.Left + Math.Max(0, (area.Width - window.ActualWidth) / 2);
            window.Top = Math.Max(area.Top, area.Bottom - window.ActualHeight - gap);
        }

        private void PositionMenu()
        {
            if (menu == null) return;
            Rect area = SystemParameters.WorkArea;
            menu.Left = area.Left + Math.Max(0, (area.Width - menu.ActualWidth) / 2);
            double plateTop = dockPlate != null && dockPlate.IsLoaded ? dock.Top + dockPlate.TranslatePoint(new Point(), dock).Y : dock.Top;
            menu.Top = Math.Max(area.Top, Math.Min(area.Bottom, plateTop) - menu.ActualHeight - DockPopupGap);
        }

        private Border Glass(UIElement child, double radius, bool shadow, bool neutral = false)
        {
            var edge = BrushOf(neutral ? "#56B9B9B9" : settings.Light ? "#789EBDDA" : "#62D4EDFF");
            var fill = BrushOf(neutral ? (settings.Light ? "#EAEDEDED" : "#E6222222") : (settings.Light ? "#BFE2EFFB" : "#BB152239"));
            var result = new Border {
                Child = child, CornerRadius = new CornerRadius(radius), Background = fill, BorderBrush = edge,
                BorderThickness = new Thickness(1), Padding = new Thickness(12), Margin = new Thickness(shadow ? 14 : 0)
            };
            if (shadow) result.Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 3, Opacity = 0.45 };
            return result;
        }

        private TextBlock Text(string text, double size, Brush brush)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = brush, TextTrimming = TextTrimming.CharacterEllipsis };
        }

        private Button Tile(LaunchItem item, double width, bool named, Action action, bool neutral = false, ImageSource image = null, bool startStyle = false, bool dockTile = false, bool appIcon = false)
        {
            bool mac = dockTile && settings.HoverStyle == DockHoverStyle.MacOS;
            double iconSize = mac && appIcon ? 30 : 24;
            var glyph = Text(item.Glyph, named ? 23 : 21, neutral ? BrushOf(settings.Light ? "#FF252525" : "#FFF4F4F4") : Ink);
            glyph.FontFamily = new FontFamily("Segoe MDL2 Assets");
            var bitmap = new Image { Source = image, Width = iconSize, Height = iconSize, SnapsToDevicePixels = true };
            RenderOptions.SetBitmapScalingMode(bitmap, BitmapScalingMode.HighQuality);
            FrameworkElement icon = image == null ? (FrameworkElement)glyph : bitmap;
            icon.IsHitTestVisible = false;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            var transform = new TransformGroup();
            var scale = new ScaleTransform();
            var lift = new TranslateTransform();
            transform.Children.Add(scale);
            transform.Children.Add(lift);
            icon.RenderTransform = transform;
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = Math.Max(1, width - 10) };
            content.Children.Add(icon);
            if (appIcon)
            {
                glyph.Width = glyph.Height = iconSize;
                glyph.TextAlignment = TextAlignment.Center;
                content.Children.Add(new System.Windows.Shapes.Ellipse {
                    Width = 5, Height = 5, Margin = new Thickness(0, 2, 0, 0),
                    Fill = BrushOf(settings.Light ? "#FF2871C5" : "#FFF4F4F4"),
                    HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Hidden, IsHitTestVisible = false
                });
            }
            if (named)
            {
                var caption = Text(item.Name, 11, Ink);
                caption.Margin = new Thickness(4, 6, 4, 0);
                caption.HorizontalAlignment = HorizontalAlignment.Stretch;
                caption.TextAlignment = TextAlignment.Center;
                content.Children.Add(caption);
            }
            var template = TileTemplate(named, neutral, startStyle, dockTile);
            var button = new Button {
                Content = content, Template = template, ToolTip = item.Name, Width = width, Height = dockTile ? appIcon ? 48 : 44 : named ? 76 : 44,
                VerticalAlignment = dockTile ? VerticalAlignment.Bottom : VerticalAlignment.Center,
                Margin = new Thickness(dockTile ? 2 : 3), Cursor = Cursors.Hand
            };
            if (dockTile) button.FocusVisualStyle = dockKeyboardFocus;
            System.Windows.Automation.AutomationProperties.SetName(button, item.Name);
            button.Click += delegate { action(); };
            if (appIcon && settings.Motion) DockIconLift.Track(button, scale, dockIconLayer);
            if (settings.Motion && mac && (startStyle || appIcon) && dockMagnifier != null)
                dockMagnifier.Add(button, transform);
            else if (settings.Motion && !mac)
            {
                button.MouseEnter += delegate { if (SystemParameters.ClientAreaAnimation) Animate(scale, lift, 1.23, -5); };
                button.MouseLeave += delegate { Animate(scale, lift, 1, 0); };
            }
            return button;
        }

        private readonly Dictionary<int, ControlTemplate> tileTemplates = new Dictionary<int, ControlTemplate>();
        private static readonly Style dockKeyboardFocus = CreateDockKeyboardFocus();

        private static Style CreateDockKeyboardFocus()
        {
            var outline = new FrameworkElementFactory(typeof(Border));
            outline.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            outline.SetValue(Border.MarginProperty, new Thickness(2));
            outline.SetValue(Border.BorderBrushProperty, BrushOf("#D94786C8"));
            outline.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            var style = new Style(typeof(Control));
            style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = outline }));
            return style;
        }

        private ControlTemplate TileTemplate(bool named, bool neutral, bool startStyle, bool dockTile)
        {
            int key = (named ? 1 : 0) | (neutral ? 2 : 0) | (startStyle ? 4 : 0) | (settings.Light ? 8 : 0) | (dockTile ? 16 : 0);
            ControlTemplate existing;
            if (tileTemplates.TryGetValue(key, out existing)) return existing;
            var plate = new FrameworkElementFactory(typeof(Border));
            plate.Name = "Plate";
            plate.SetValue(Border.CornerRadiusProperty, new CornerRadius(named ? 17 : 14));
            plate.SetValue(Border.BackgroundProperty, dockTile ? Brushes.Transparent : BrushOf(startStyle ? "#2EA0A0A0" : neutral ? "#20AAAAAA" : "#16CFE7FF"));
            plate.SetValue(Border.BorderBrushProperty, dockTile ? Brushes.Transparent : BrushOf(neutral ? "#48A0A0A0" : "#30D4EDFF"));
            plate.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            plate.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            var template = new ControlTemplate(typeof(Button)) { VisualTree = plate };
            if (dockTile)
            {
                tileTemplates.Add(key, template);
                return template;
            }
            foreach (DependencyProperty state in new[] { UIElement.IsMouseOverProperty, UIElement.IsKeyboardFocusedProperty })
            {
                var trigger = new Trigger { Property = state, Value = true };
                trigger.Setters.Add(new Setter(Border.BackgroundProperty, BrushOf(startStyle ? "#68B0B0B0" : neutral ? "#50AAAAAA" : "#42B3DBFF"), "Plate"));
                trigger.Setters.Add(new Setter(Border.BorderBrushProperty, BrushOf(neutral ? "#A0B0B0B0" : "#A1D4EDFF"), "Plate"));
                template.Triggers.Add(trigger);
            }
            if (startStyle)
            {
                var pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
                pressed.Setters.Add(new Setter(Border.BackgroundProperty, BrushOf(settings.Light ? "#78747474" : "#B04C4C4C"), "Plate"));
                pressed.Setters.Add(new Setter(Border.BorderBrushProperty, BrushOf("#D9BDBDBD"), "Plate"));
                template.Triggers.Add(pressed);
            }
            tileTemplates.Add(key, template);
            return template;
        }

        private static void Animate(ScaleTransform scale, TranslateTransform lift, double factor, double up)
        {
            var duration = TimeSpan.FromMilliseconds(165);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(factor, duration) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(factor, duration) { EasingFunction = ease });
            lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(up, duration) { EasingFunction = ease });
        }

        private void BuildDock()
        {
            const double hoverRoom = 24;
            var dockLayers = new AdornerDecorator();
            dockIconLayer = dockLayers.AdornerLayer;
            var row = new StackPanel { Orientation = Orientation.Horizontal, MinHeight = DockPlateHeight + hoverRoom - 2,
                Margin = new Thickness(4, 0, 4, 0) };
            bool mac = settings.HoverStyle == DockHoverStyle.MacOS;
            dockMagnifier = mac && settings.Motion ? new DockMagnifier(row) : null;
            Button start = Tile(new LaunchItem("Пуск", "", ""), 46, false, OpenMenu, neutral: true, startStyle: true, dockTile: true);
            startButton = start;
            var logo = new System.Windows.Shapes.Path {
                Data = Geometry.Parse("M0,0 H7 V7 H0 Z M9,0 H16 V7 H9 Z M0,9 H7 V16 H0 Z M9,9 H16 V16 H9 Z"),
                Width = mac ? 24 : 20, Height = mac ? 24 : 20, Stretch = Stretch.Fill, SnapsToDevicePixels = true, IsHitTestVisible = false,
                Fill = BrushOf(settings.Light ? "#FF222222" : "#FFF4F4F4")
            };
            var startContent = (StackPanel)start.Content;
            var oldIcon = (FrameworkElement)startContent.Children[0];
            var customLogo = new Image { Width = logo.Width, Height = logo.Height, Stretch = Stretch.Uniform, IsHitTestVisible = false };
            Func<string, ImageSource> loadStartIcon = delegate(string path) {
                if (string.IsNullOrWhiteSpace(path)) return null;
                try { var bitmap = new System.Windows.Media.Imaging.BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bitmap.UriSource = new Uri(path, UriKind.Absolute); bitmap.EndInit(); bitmap.Freeze(); return bitmap; }
                catch { return null; }
            };
            ImageSource normalStart = loadStartIcon(settings.StartIcon);
            ImageSource hoverStart = loadStartIcon(settings.StartHoverIcon);
            ImageSource pressedStart = loadStartIcon(settings.StartPressedIcon);
            var startVisual = new Grid { Width = logo.Width, Height = logo.Height, IsHitTestVisible = false,
                RenderTransform = oldIcon.RenderTransform, RenderTransformOrigin = oldIcon.RenderTransformOrigin };
            startVisual.Children.Add(logo);
            startVisual.Children.Add(customLogo);
            Action<bool> updateStart = delegate(bool pressed) {
                bool hovered = start.IsMouseOver;
                ImageSource selected = pressed ? pressedStart ?? hoverStart ?? normalStart : hovered ? hoverStart ?? normalStart : normalStart;
                customLogo.Source = selected;
                customLogo.Visibility = selected == null ? Visibility.Collapsed : Visibility.Visible;
                logo.Visibility = selected == null ? Visibility.Visible : Visibility.Collapsed;
                string normalColor = string.IsNullOrEmpty(settings.StartNormalColor) ? (settings.Light ? "#FF222222" : "#FFF4F4F4") : settings.StartNormalColor;
                string pressedColor = string.IsNullOrEmpty(settings.StartPressedColor) ? settings.StartColor : settings.StartPressedColor;
                logo.Fill = BrushOf(settings.StartFeedback && pressed ? pressedColor : settings.StartFeedback && hovered ? settings.StartColor : normalColor);
            };
            start.MouseEnter += delegate { updateStart(false); };
            start.MouseLeave += delegate { updateStart(false); };
            start.PreviewMouseLeftButtonDown += delegate { updateStart(true); };
            start.PreviewMouseLeftButtonUp += delegate { updateStart(false); };
            updateStart(false);
            startContent.Children.RemoveAt(0);
            startContent.Children.Add(startVisual);
            pinnedRow = new StackPanel { Orientation = Orientation.Horizontal };
            var appRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(5, hoverRoom, 5, 0) };
            appRow.Children.Add(pinnedRow);
            BuildPinnedRow();
            running.Clear();
            runningKeys.Clear();
            runningPackages.Clear();
            closingOrigins.Clear();
            runningRow = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
            var runningScroll = HorizontalDockScroll(appRow);
            appRow.Children.Add(runningRow);
            var leftWidgets = new StackPanel { Orientation = Orientation.Horizontal };
            var rightWidgets = new StackPanel { Orientation = Orientation.Horizontal };
            var afterTrayWidgets = new StackPanel { Orientation = Orientation.Horizontal };
            var leftScroll = HorizontalDockScroll(leftWidgets);
            var rightScroll = HorizontalDockScroll(rightWidgets);
            var afterTrayScroll = HorizontalDockScroll(afterTrayWidgets);
            row.Children.Add(leftScroll);
            row.Children.Add(start);
            row.Children.Add(runningScroll);
            row.Children.Add(rightScroll);
            trayButton = Tile(new LaunchItem("Открыть системный трей", "", "\uE70E"), 36, false, ToggleTray, neutral: true, dockTile: true);
            row.Children.Add(trayButton);
            wifiButton = Tile(new LaunchItem("Подключиться к Wi-Fi", "", "\uE701"), 36, false,
                delegate {
                    if (trayShowing) HideTray();
                    if (menu != null) CloseMenu();
                    ToggleWifi(wifiButton);
                }, neutral: true, dockTile: true);
            row.Children.Add(wifiButton);
            Brush widgetInk = BrushOf(settings.Light ? "#FF252525" : "#FFF4F4F4");
            taskbarLanguage = Text("", 12, widgetInk);
            taskbarLanguage.VerticalAlignment = VerticalAlignment.Bottom;
            taskbarLanguage.Margin = new Thickness(7, 0, 7, 12);
            taskbarLanguage.ToolTip = "Текущая раскладка клавиатуры";
            row.Children.Add(taskbarLanguage);
            row.Children.Add(afterTrayScroll);
            double widgetBudget = Math.Max(0, SystemParameters.WorkArea.Width - 346);
            var zones = new[] { leftWidgets, rightWidgets, afterTrayWidgets };
            var widgetScrolls = new[] { leftScroll, rightScroll, afterTrayScroll };
            var widgetWidths = BuildLiveWidgets(zones);
            int total = widgetWidths.Sum();
            double shrink = Math.Min(1, widgetBudget / Math.Max(1, total));
            for (int i = 0; i < widgetScrolls.Length; i++)
            {
                widgetScrolls[i].MaxWidth = widgetWidths[i] * shrink;
                widgetScrolls[i].Height = DockPlateHeight;
                zones[i].VerticalAlignment = VerticalAlignment.Center;
            }
            runningScroll.MaxWidth = Math.Max(96, SystemParameters.WorkArea.Width - total * shrink - 242);
            EnableDockWidgetDragging(row, widgetScrolls, zones);
            UpdateWidgets();
            var context = NewPopup();
            var exit = new MenuItem { Header = "Закрыть Aero Dock" };
            exit.Click += delegate { dock.Close(); };
            var configure = new MenuItem { Header = "Конфигуратор" };
            configure.Click += delegate { OpenSettings(); };
            context.Items.Add(configure);
            context.Items.Add(exit);
            dockPlate = Glass(null, 19, true, neutral: true);
            dockPlate.Height = DockPlateHeight;
            dockPlate.VerticalAlignment = VerticalAlignment.Bottom;
            dockPlate.Padding = dockPlate.Margin = new Thickness(0);
            dockPlate.Background = BrushOf(settings.Light ? "#D5F4F7FA" : mac ? "#D8232933" : "#CB202020");
            var layers = new Grid();
            layers.Children.Add(dockPlate);
            layers.Children.Add(row);
            dockLayers.Child = layers;
            dock.Content = new Border { Child = dockLayers, Margin = new Thickness(8, 0, 8, DockBottomInset) };
            if (dockHidden)
            {
                dockHidden = false;
                SetDockHidden(true, false);
            }
            dock.ContextMenu = context;
        }

        private static ScrollViewer HorizontalDockScroll(UIElement content)
        {
            var scroll = new ScrollViewer {
                Content = content, VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            scroll.PreviewMouseWheel += delegate(object sender, MouseWheelEventArgs e) {
                if (scroll.ScrollableWidth <= 0) return;
                scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - Math.Sign(e.Delta) * 72);
                e.Handled = true;
            };
            return scroll;
        }

        private void BuildPinnedRow()
        {
            if (dockMagnifier != null)
                foreach (Button button in pinnedButtons.Values) dockMagnifier.Remove(button);
            pinnedRow.Children.Clear();
            pinnedButtons.Clear();
            foreach (string target in settings.DockPins)
            {
                LaunchItem item = LaunchItem.FromTarget(target);
                string key = PinKey(target);
                if (pinnedButtons.ContainsKey(key)) continue;
                var tile = Tile(item, 62, false, delegate {
                    IntPtr existing = running.Keys.Where(handle => MatchesPin(handle, key)).OrderByDescending(handle => handle == activeBeforeClick).FirstOrDefault();
                    if (existing == IntPtr.Zero) Launch(target);
                    else InvokeApplicationWindow(existing);
                }, neutral: true, dockTile: true, appIcon: true);
                QueuePinnedIcon(target, tile);
                tile.ContextMenu = NewPopup();
                tile.ContextMenu.Opened += delegate {
                    tile.ContextMenu.Items.Clear();
                    tile.ContextMenu.Items.Add(DockPinCommand(target));
                };
                pinnedButtons.Add(key, tile);
                pinnedRow.Children.Add(tile);
            }
        }

        private string PinKey(string target)
        {
            string key;
            if (!pinKeys.TryGetValue(target, out key))
            {
                key = Desktop.ApplicationKey(target) ?? target;
                pinKeys[target] = key;
            }
            return key;
        }

        private void UpdateGroupedButtons(IntPtr active)
        {
            var openPins = new HashSet<Button>();
            Button activePin = null;
            bool anySeparate = false;
            foreach (var entry in running)
            {
                Button target = ClosingTarget(entry.Key, entry.Value);
                bool grouped = target != entry.Value;
                if (grouped)
                {
                    runningRow.Children.Remove(entry.Value);
                    openPins.Add(target);
                    if (!Desktop.IsIconic(entry.Key)) activePin = target;
                }
                else if (entry.Value.Parent == null)
                    runningRow.Children.Add(entry.Value);
                anySeparate |= !grouped;
            }
            foreach (Button button in pinnedButtons.Values)
                SetAppIconState(button, openPins.Contains(button), button == activePin);
            runningRow.Visibility = anySeparate ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SetAppIconState(Button button, bool open, bool active)
        {
            bool mac = settings.HoverStyle == DockHoverStyle.MacOS;
            button.Opacity = mac || active ? 1 : 0.90;
            var dot = ((StackPanel)button.Content).Children[1];
            dot.Visibility = open ? Visibility.Visible : Visibility.Hidden;
            dot.Opacity = active ? 1 : 0.35;
        }

        private bool MatchesPin(IntPtr handle, string key)
        {
            string target;
            return (runningKeys.TryGetValue(handle, out target) && string.Equals(target, key, StringComparison.OrdinalIgnoreCase)) ||
                (runningPackages.TryGetValue(handle, out target) && string.Equals(target, key, StringComparison.OrdinalIgnoreCase));
        }

        private Button ClosingTarget(IntPtr handle, Button fallback)
        {
            string key;
            Button pinned;
            if (runningPackages.TryGetValue(handle, out key) && key != null && pinnedButtons.TryGetValue(key, out pinned)) return pinned;
            return runningKeys.TryGetValue(handle, out key) && key != null && pinnedButtons.TryGetValue(key, out pinned)
                ? pinned : fallback;
        }

        private MenuItem DockPinCommand(string target)
        {
            string key = PinKey(target);
            bool pinned = settings.DockPins.Any(item => string.Equals(PinKey(item), key, StringComparison.OrdinalIgnoreCase));
            var command = new MenuItem { Header = pinned ? "Открепить от панели задач" : "Закрепить на панели задач" };
            command.Click += delegate {
                var next = Settings.Load();
                next.DockPins = next.DockPins.Any(item => string.Equals(PinKey(item), key, StringComparison.OrdinalIgnoreCase))
                    ? next.DockPins.Where(item => !string.Equals(PinKey(item), key, StringComparison.OrdinalIgnoreCase)).ToArray()
                    : next.DockPins.Concat(new[] { target }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (SavePins(next)) { BuildPinnedRow(); UpdateGroupedButtons(Desktop.GetForegroundWindow()); }
            };
            return command;
        }

        private void UpdateWidgets()
        {
            string language = Desktop.InputLanguage();
            if (language.Length != 0) taskbarLanguage.Text = language;
            UpdateLiveWidgets();
            if (!trayShowing) return;
            bool popup = Desktop.TrayOverflowVisible;
            if (popup && !trayPopupSeen) PositionTray();
            if (popup) trayPopupSeen = true;
            if ((!popup && trayPopupSeen) || (!popup && DateTime.UtcNow - trayOpened > TimeSpan.FromSeconds(15)))
                HideTray();
        }

        private void ToggleTray()
        {
            if (trayShowing) { HideTray(); return; }
            if (appBar == null) return;
            CloseWifi();
            trayShowing = true;
            trayPopupSeen = false;
            trayOpened = DateTime.UtcNow;

            var open = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            open.Tick += delegate {
                open.Stop();
                if (!trayShowing) return;
                Desktop.OpenTrayOverflow();
                var position = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
                int attempts = 0;
                position.Tick += delegate {
                    if (!trayShowing || PositionTray() || ++attempts == 12) position.Stop();
                };
                position.Start();
            };
            open.Start();
        }

        private bool PositionTray()
        {
            if (trayButton == null || !trayButton.IsLoaded || dockPlate == null || !dockPlate.IsLoaded) return false;
            Point anchor = trayButton.PointToScreen(new Point(trayButton.ActualWidth / 2, 0));
            anchor.Y = dockPlate.PointToScreen(new Point(0, -DockPopupGap)).Y;
            return Desktop.AnchorTrayOverflow(anchor);
        }

        private void HideTray()
        {
            trayShowing = false;
            Desktop.CloseTrayOverflow();
            if (appBar != null) LayoutDock();
        }

        private ContextMenu NewPopup()
        {
            var popup = PopupMenu.Create(settings.Light);
            popup.Opened += delegate { popupCount++; lastDockInteraction = DateTime.UtcNow; };
            popup.Closed += delegate {
                popupCount = Math.Max(0, popupCount - 1);
                lastDockInteraction = DateTime.UtcNow;
                dock.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                    if (menu == null || editingLayout) return;
                    IntPtr foreground = Desktop.GetForegroundWindow();
                    if (foreground != new WindowInteropHelper(menu).Handle && foreground != dockHandle)
                        CloseMenu();
                }));
            };
            return popup;
        }

        private readonly System.Collections.Concurrent.BlockingCollection<Action> iconWork =
            new System.Collections.Concurrent.BlockingCollection<Action>();
        private bool iconWorkerStarted;

        private void QueueIconWork(Action work)
        {
            if (iconWork.IsAddingCompleted) return;
            if (!iconWorkerStarted)
            {
                iconWorkerStarted = true;
                var worker = new Thread(delegate() {
                    foreach (Action request in iconWork.GetConsumingEnumerable())
                    {
                        if (iconWork.IsAddingCompleted) return;
                        request();
                    }
                });
                worker.IsBackground = true;
                worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
            }
            iconWork.Add(work);
        }

        private static ImageSource ReadIcon(Func<ImageSource> load)
        {
            try { return load(); }
            catch (ArgumentException) { return null; }
            catch (System.Runtime.InteropServices.ExternalException) { return null; }
        }

        private void QueueRunningIcon(IntPtr handle, string path, Button button)
        {
            QueueIconWork(delegate {
                if (!Desktop.WindowExists(handle)) return;
                var image = ReadIcon(delegate { return Desktop.Icon(handle, path); });
                if (image == null || dock.Dispatcher.HasShutdownStarted) return;
                dock.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                    Button current;
                    if (running.TryGetValue(handle, out current) && current == button) SetButtonIcon(button, image);
                }));
            });
        }

        private void QueuePinnedIcon(string target, Button button)
        {
            ImageSource cached = shortcutIcons.Find(target);
            if (cached != null) { SetButtonIcon(button, cached); return; }
            var destination = new WeakReference<Button>(button);
            QueueIconWork(delegate {
                var image = LoadShortcutIcon(target);
                if (image == null || dock.Dispatcher.HasShutdownStarted) return;
                dock.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                    Button loaded;
                    if (destination.TryGetTarget(out loaded) && loaded.Parent == pinnedRow) SetButtonIcon(loaded, image);
                }));
            });
        }

        private ImageSource LoadShortcutIcon(string target)
        {
            ImageSource image = shortcutIcons.Find(target);
            if (image != null) return image;
            image = ReadIcon(delegate { return Desktop.Icon(target); });
            shortcutIcons.Store(target, image);
            return image;
        }

        private static void SetButtonIcon(Button button, ImageSource image)
        {
            if (image == null) return;
            var content = (StackPanel)button.Content;
            var placeholder = (FrameworkElement)content.Children[0];
            var icon = new Image { Source = image, Width = double.IsNaN(placeholder.Width) ? 24 : placeholder.Width,
                Height = double.IsNaN(placeholder.Height) ? 24 : placeholder.Height, IsHitTestVisible = false,
                RenderTransform = placeholder.RenderTransform, RenderTransformOrigin = placeholder.RenderTransformOrigin };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            content.Children.RemoveAt(0);
            content.Children.Insert(0, icon);
        }

        private void LoadMenuIcons(List<Tuple<string, WeakReference<Button>>> requests, int generation)
        {
            if (requests.Count == 0) return;
            QueueIconWork(delegate {
                foreach (var request in requests)
                {
                    if (generation != iconGeneration) return;
                    var image = LoadShortcutIcon(request.Item1);
                    if (generation != iconGeneration || dock.Dispatcher.HasShutdownStarted) return;
                    if (image == null) continue;
                    dock.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                        Button button;
                        if (generation == iconGeneration && request.Item2.TryGetTarget(out button)) SetButtonIcon(button, image);
                    }));
                }
            });
        }

        private List<LaunchItem> ReadCatalog()
        {
            var items = settings.Pins.Where(target => !settings.Folders.ContainsKey(target)).Concat(settings.Folders.Values.SelectMany(folder => folder.Items)).Distinct(StringComparer.OrdinalIgnoreCase).Select(LaunchItem.FromTarget).ToList();
            items.AddRange(Desktop.StartMenuShortcuts().Select(LaunchItem.FromTarget));
            return items.GroupBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(group => group.First()).OrderBy(item => item.Name).ToList();
        }

        internal void OpenMenu()
        {
            SetDockHidden(false);
            lastDockInteraction = DateTime.UtcNow;
            if (menu != null)
            {
                if (menuClosing)
                {
                    menuClosing = false;
                    menu.IsHitTestVisible = true;
                    menu.Activate();
                    AnimateMenu(true);
                }
                else CloseMenu();
                return;
            }
            menu = Floating();
            menu.Title = "Пуск — Aero Dock";
            menu.Owner = dock;
            menu.MaxHeight = Math.Max(150, SystemParameters.WorkArea.Height - 6);
            double width = Math.Min(520, SystemParameters.WorkArea.Width * 0.8 - 70);
            var panel = new StackPanel { Width = width, Margin = new Thickness(8) };
            var search = new TextBox {
                FontSize = 15, Padding = new Thickness(14, 8, 14, 8), Background = BrushOf(settings.Light ? "#FFF9F9F9" : "#FF353535"),
                Foreground = Ink, CaretBrush = Ink, BorderBrush = BrushOf(settings.Light ? "#FFBDBDBD" : "#FF686868"),
                Margin = new Thickness(0, 0, 0, 15)
            };
            System.Windows.Automation.AutomationProperties.SetName(search, "Поиск Windows");
            var hint = Text("Поиск Windows", 15, Muted);
            hint.IsHitTestVisible = false;
            hint.Margin = new Thickness(15, 9, 0, 0);
            var searchBox = new Grid();
            searchBox.Children.Add(search);
            searchBox.Children.Add(hint);
            panel.Children.Add(searchBox);
            var heading = Text("Закреплённые", 17, Ink);
            heading.FontWeight = FontWeights.SemiBold;
            heading.Margin = new Thickness(3, 0, 0, 8);
            panel.Children.Add(heading);
            var tiles = new Canvas { Width = width - 18 };
            var tileScroll = new ScrollViewer { Content = tiles, MaxHeight = 282, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            panel.Children.Add(tileScroll);
            var results = new StackPanel();
            var resultScroll = new ScrollViewer {
                Content = results, Height = 282, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Visibility = Visibility.Collapsed
            };
            panel.Children.Add(resultScroll);
            var footer = new DockPanel { LastChildFill = true };
            var settingsButton = Tile(new LaunchItem("Конфигуратор", "", "\uE713"), 44, false, OpenSettings, neutral: true);
            DockPanel.SetDock(settingsButton, Dock.Right);
            footer.Children.Add(settingsButton);
            Button power = null;
            power = Tile(new LaunchItem("Питание", "", "\uE7E8"), 44, false, delegate { power.ContextMenu.IsOpen = true; }, neutral: true);
            power.ContextMenu = CreatePowerMenu(power);
            DockPanel.SetDock(power, Dock.Right);
            footer.Children.Add(power);
            if (settings.Clock)
            {
                widget = new ClockWidget(Muted);
                widget.View.VerticalAlignment = VerticalAlignment.Center;
                footer.Children.Add(widget.View);
            }
            var footerFrame = Glass(footer, 18, false, true);
            footerFrame.Margin = new Thickness(0, 16, 0, 0);
            panel.Children.Add(footerFrame);
            bool showAll = false;
            bool showRecent = false;
            string folderView = null;
            var all = ActionButton.Create("Все приложения", settings.Light);
            all.HorizontalAlignment = HorizontalAlignment.Left;
            all.Margin = new Thickness(3, 10, 0, 0);
            var tools = new WrapPanel();
            tools.Children.Add(all);
            var newFolder = ActionButton.Create("Новая папка", settings.Light);
            newFolder.Margin = new Thickness(10, 10, 0, 0);
            tools.Children.Add(newFolder);
            var recent = ActionButton.Create("Недавние", settings.Light);
            recent.Margin = new Thickness(10, 10, 0, 0);
            tools.Children.Add(recent);
            var clearRecent = ActionButton.Create("Очистить историю", settings.Light);
            clearRecent.Margin = new Thickness(10, 10, 0, 0);
            tools.Children.Add(clearRecent);
            panel.Children.Insert(panel.Children.Count - 1, tools);
            var searchDelay = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(180) };
            CancellationTokenSource activeSearch = null;
            bool launchFirst = false;
            Action render = null;
            render = delegate {
                if (showAll && (catalog == null || DateTime.UtcNow - catalogRead > TimeSpan.FromSeconds(30)))
                {
                    catalog = ReadCatalog();
                    catalogRead = DateTime.UtcNow;
                }
                bool pinnedView = !showAll && !showRecent;
                bool folderOpen = folderView != null && settings.Folders.ContainsKey(folderView);
                all.Content = showAll || showRecent ? "Закреплённые" : folderOpen ? "Назад" : "Все приложения";
                newFolder.Visibility = pinnedView && !folderOpen ? Visibility.Visible : Visibility.Collapsed;
                recent.Visibility = showRecent ? Visibility.Collapsed : Visibility.Visible;
                clearRecent.Visibility = showRecent && settings.Recent.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                heading.Text = showRecent ? "Недавние приложения" : showAll ? "Все приложения" : folderOpen ? settings.Folders[folderView].Name : "Закреплённые";
                int generation = ++iconGeneration;

                tiles.Children.Clear();
                IEnumerable<LaunchItem> matches;
                if (showAll) matches = catalog;
                else if (showRecent) matches = settings.Recent.Select(PinnedItem);
                else matches = (folderOpen ? settings.Folders[folderView].Items : settings.Pins).Select(PinnedItem);
                var layout = new TilePlacement(tiles, width - 18);
                string letter = null;
                var entries = matches.ToList();
                int index = 0;
                Action addBatch = null;
                addBatch = delegate {
                    if (generation != iconGeneration) return;
                    var icons = new List<Tuple<string, WeakReference<Button>>>();
                    int end = Math.Min(entries.Count, index + (index == 0 ? 20 : 12));
                    for (; index < end; index++)
                    {
                        LaunchItem item = entries[index];
                        ImageSource cached = shortcutIcons.Find(item.Target);
                        bool isFolder = settings.Folders.ContainsKey(item.Target);
                        if (showAll)
                        {
                            string nextLetter = AlphabetLetter(item.Name);
                            if (nextLetter != letter) { layout.Heading(nextLetter, Ink); letter = nextLetter; }
                        }
                        int cells = 2;
                        if (pinnedView)
                        {
                            if (settings.SmallTiles.Contains(item.Target)) cells = 1;
                            else if (settings.LargeTiles.Contains(item.Target)) cells = 4;
                        }
                        double tileSize = layout.Cell * cells - (cells == 1 ? 3 : 6);
                        var tile = Tile(item, tileSize, true, delegate {
                            if (isFolder) { folderView = item.Target; showAll = false; showRecent = false; search.Clear(); render(); }
                            else Launch(item.Target, fromStart: true);
                        }, neutral: true, image: cached);
                        tile.Height = tileSize;
                        if (cells == 1) tile.Margin = new Thickness(1.5);
                        tile.AllowDrop = pinnedView;
                        ConfigureTileDrag(tile, item.Target, folderView, render);
                        if (cached == null && !isFolder) icons.Add(Tuple.Create(item.Target, new WeakReference<Button>(tile)));
                        var options = NewPopup();
                        options.Opened += delegate {
                            options.Items.Clear();
                            bool inFolder = folderOpen && settings.Folders[folderView].Items.Contains(item.Target, StringComparer.OrdinalIgnoreCase);
                            bool pinned = settings.Pins.Contains(item.Target, StringComparer.OrdinalIgnoreCase) || inFolder;
                            var pin = new MenuItem { Header = inFolder ? "Вернуть на главный экран" : pinned ? "Открепить от «Пуска»" : "Закрепить в «Пуске»" };
                            pin.Click += delegate {
                                var next = Settings.Load();
                                if (inFolder && next.Folders.ContainsKey(folderView)) {
                                    next.Folders[folderView].Items = next.Folders[folderView].Items.Where(value => value != item.Target).ToArray();
                                    next.Pins = next.Pins.Concat(new[] { item.Target }).Distinct().ToArray();
                                } else next.Pins = next.Pins.Contains(item.Target, StringComparer.OrdinalIgnoreCase)
                                    ? next.Pins.Where(value => !string.Equals(value, item.Target, StringComparison.OrdinalIgnoreCase)).ToArray()
                                    : next.Pins.Concat(new[] { item.Target }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                                if (SavePins(next)) render();
                            };
                            if (isFolder)
                            {
                                var rename = new MenuItem { Header = "Переименовать папку…" };
                                rename.Click += delegate { ChooseFolder(null, render, item.Target); };
                                options.Items.Add(rename);
                                var remove = new MenuItem { Header = "Удалить папку" };
                                remove.Click += delegate { RemoveStartFolder(item.Target, render); };
                                options.Items.Add(remove);
                            }
                            else options.Items.Add(pin);
                            if (!isFolder) options.Items.Add(DockPinCommand(item.Target));
                            if (pinned)
                            {
                                if (!settings.SmallTiles.Contains(item.Target))
                                    options.Items.Add(TileSizeCommand(item.Target, "Размер · маленький", 1, render));
                                if (settings.SmallTiles.Contains(item.Target) || settings.LargeTiles.Contains(item.Target))
                                    options.Items.Add(TileSizeCommand(item.Target, "Размер · обычный", 2, render));
                                if (!settings.LargeTiles.Contains(item.Target))
                                    options.Items.Add(TileSizeCommand(item.Target, "Размер · большой", 4, render));
                            }
                            if (!isFolder)
                            {
                                var move = new MenuItem { Header = "Переместить в папку…" };
                                move.Click += delegate { ChooseFolder(item.Target, render); };
                                options.Items.Add(move);
                            }
                        };
                        tile.ContextMenu = options;
                        layout.Add(tile, cells);
                    }
                    layout.Finish();
                    LoadMenuIcons(icons, generation);
                    if (index < entries.Count)
                        dock.Dispatcher.BeginInvoke(DispatcherPriority.Background, addBatch);
                };
                addBatch();
                if (tiles.Children.Count == 0) {
                    tiles.Height = 44;
                    tiles.Children.Add(Text(showAll ? "Приложения не найдены" : showRecent ? "Здесь появятся приложения, запущенные из «Пуска»." : folderOpen ? "Папка пуста" : "Закрепите приложение через «Все приложения».", 14, Muted));
                }
            };
            newFolder.Click += delegate { ChooseFolder(null, render); };
            all.Click += delegate {
                if (folderView != null || showRecent) { folderView = null; showAll = false; showRecent = false; }
                else showAll = !showAll;
                search.Clear();
                render();
            };
            recent.Click += delegate { folderView = null; showAll = false; showRecent = true; search.Clear(); render(); };
            clearRecent.Click += delegate {
                var next = Settings.Load();
                next.Recent = new string[0];
                if (SavePins(next)) render();
            };
            Action findResults = async delegate {
                searchDelay.Stop();
                string query = search.Text.Trim();
                if (query.Length == 0 || activeSearch != null) return;
                var request = new CancellationTokenSource();
                activeSearch = request;
                var pinned = settings.Pins.Where(target => !settings.Folders.ContainsKey(target))
                    .Concat(settings.Folders.Values.SelectMany(folder => folder.Items)).Concat(settings.Recent)
                    .Distinct(StringComparer.OrdinalIgnoreCase).Select(PinnedItem).ToArray();
                try
                {
                    var matches = await System.Threading.Tasks.Task.Run(() => startSearch.Find(query, pinned, request.Token));
                    if (request.IsCancellationRequested) return;
                    results.Children.Clear();
                    if (matches.Count == 0) results.Children.Add(Text("Ничего не найдено", 14, Muted));
                    foreach (StartSearchResult result in matches)
                    {
                        var button = ActionButton.Create(result.Name, settings.Light);
                        var entry = new StackPanel { Margin = new Thickness(4) };
                        entry.Children.Add(Text(result.Name, 15, Ink));
                        string description = result.Category;
                        if (result.Category == "Файл")
                            description += " · " + System.IO.Path.GetDirectoryName(result.Target);
                        entry.Children.Add(Text(description, 12, Muted));
                        button.Content = entry;
                        button.Margin = new Thickness(0, 0, 0, 4);
                        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                        button.ToolTip = description;
                        System.Windows.Automation.AutomationProperties.SetName(button, result.Name);
                        button.Click += delegate { Launch(result.Target, fromStart: result.IsApplication); };
                        if (result.IsApplication)
                        {
                            button.ContextMenu = SearchApplicationMenu(result, render);
                            button.ToolTip = "Действия с приложением: правая кнопка мыши или Shift+F10";
                        }
                        results.Children.Add(button);
                    }
                    resultScroll.ScrollToTop();
                    var first = results.Children.OfType<Button>().FirstOrDefault();
                    if (launchFirst && !menuClosing && first != null)
                        first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                catch (OperationCanceledException) { }
                finally
                {
                    if (activeSearch == request) activeSearch = null;
                    request.Dispose();
                }
            };
            searchDelay.Tick += delegate { findResults(); };
            search.TextChanged += delegate {
                hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                searchDelay.Stop();
                if (activeSearch != null) { activeSearch.Cancel(); activeSearch = null; }
                launchFirst = false;
                bool searching = !string.IsNullOrWhiteSpace(search.Text);
                tileScroll.Visibility = tools.Visibility = searching ? Visibility.Collapsed : Visibility.Visible;
                resultScroll.Visibility = searching ? Visibility.Visible : Visibility.Collapsed;
                results.Children.Clear();
                if (searching)
                {
                    iconGeneration++;
                    heading.Text = "Результаты поиска";
                    results.Children.Add(Text("Поиск…", 14, Muted));
                    searchDelay.Start();
                }
                else render();
            };
            search.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Enter && e.Key != Key.Down) return;
                bool searching = !string.IsNullOrWhiteSpace(search.Text);
                var first = (searching ? results.Children : tiles.Children).OfType<Button>().FirstOrDefault();
                if (first == null)
                {
                    if (searching && e.Key == Key.Enter && (searchDelay.IsEnabled || activeSearch != null))
                    {
                        launchFirst = true;
                        if (searchDelay.IsEnabled) findResults();
                        e.Handled = true;
                    }
                    return;
                }
                if (e.Key == Key.Enter) first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else if (e.Key == Key.Down) first.Focus();
                else return;
                e.Handled = true;
            };
            menu.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (menuClosing) { e.Handled = true; return; }
                if (e.Key != Key.Escape) return;
                if (search.Text.Length != 0) { search.Clear(); search.Focus(); }
                else CloseMenu();
                e.Handled = true;
            };
            menu.Closing += delegate { menuClosing = true; };
            menu.Deactivated += delegate {
                if (startButton != null && startButton.IsMouseOver && Mouse.LeftButton == MouseButtonState.Pressed) return;
                if (!menuClosing && !editingLayout && !power.ContextMenu.IsOpen &&
                    !tiles.Children.OfType<Button>().Concat(results.Children.OfType<Button>())
                        .Any(button => button.ContextMenu != null && button.ContextMenu.IsOpen))
                    CloseMenu();
            };
            menu.Closed += delegate {
                searchDelay.Stop();
                if (activeSearch != null) { activeSearch.Cancel(); activeSearch = null; }
                iconGeneration++;
                if (widget != null) widget.Dispose();
                widget = null;
                menu = null;
                menuClosing = false;
            };
            menu.SizeChanged += delegate { PositionMenu(); };
            var menuFrame = Glass(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 28, true, true);
            menu.Content = menuFrame;
            if (MenuMotionEnabled)
            {
                menuFrame.Opacity = 0;
                menuFrame.RenderTransform = new TranslateTransform(0, 12);
                menu.ContentRendered += delegate { if (menu != null && !menuClosing) AnimateMenu(true); };
            }
            render();
            menu.Show();
            if (menu != null) { menu.Activate(); search.Focus(); }
        }

        private bool MenuMotionEnabled
        {
            get { return settings.Motion && SystemParameters.ClientAreaAnimation; }
        }

        private void CloseMenu()
        {
            if (menu == null || menuClosing) return;
            if (!MenuMotionEnabled) { menu.Close(); return; }
            menuClosing = true;
            iconGeneration++;
            menu.IsHitTestVisible = false;
            AnimateMenu(false);
        }

        private void AnimateMenu(bool opening)
        {
            Window window = menu;
            var frame = (FrameworkElement)window.Content;
            var slide = frame.RenderTransform as TranslateTransform;
            if (slide == null) { slide = new TranslateTransform(); frame.RenderTransform = slide; }
            int duration = opening ? 245 : 170;
            var fade = InterfaceMotion.To(opening ? 1 : 0, duration);
            fade.From = frame.Opacity;
            if (!opening)
                fade.Completed += delegate { if (menu == window && menuClosing) window.Close(); };
            var rise = InterfaceMotion.To(opening ? 0 : 10, duration);
            rise.From = slide.Y;
            slide.BeginAnimation(TranslateTransform.YProperty, rise);
            frame.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        internal static string[] ReadWindowsPins()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AeroDock-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                string powershell = System.IO.Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                var start = new ProcessStartInfo(powershell,
                    "-NoProfile -NonInteractive -Command \"Export-StartLayout -Path $env:AERODOCK_EXPORT -ErrorAction Stop\"") {
                    UseShellExecute = false, CreateNoWindow = true
                };
                start.EnvironmentVariables["AERODOCK_EXPORT"] = path;
                using (Process export = Process.Start(start))
                {
                    if (!export.WaitForExit(15000))
                    {
                        export.Kill();
                        export.WaitForExit();
                        throw new IOException("Windows не завершила экспорт меню «Пуск».");
                    }
                    if (export.ExitCode != 0 || !File.Exists(path))
                        throw new IOException("Windows не удалось экспортировать закреплённые приложения.");
                }
                var xml = new System.Xml.XmlDocument { XmlResolver = null };
                xml.Load(path);
                var targets = new List<string>();
                foreach (System.Xml.XmlElement tile in xml.SelectNodes("//*[local-name()='Group']/*"))
                {
                    string link = tile.GetAttribute("DesktopApplicationLinkPath");
                    if (link.Length > 0) { targets.Add(Environment.ExpandEnvironmentVariables(link)); continue; }
                    string id = tile.GetAttribute("AppUserModelID");
                    if (id.Length == 0) id = tile.GetAttribute("DesktopApplicationID");
                    if (id.Length > 0) targets.Add("shell:AppsFolder\\" + id);
                }
                return targets.ToArray();
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        private bool SavePins(Settings next)
        {
            try
            {
                next.Save();
                settings.Pins = next.Pins;
                settings.Recent = next.Recent;
                settings.DockPins = next.DockPins;
                settings.Folders = next.Folders;
                settings.SmallTiles = next.SmallTiles;
                settings.LargeTiles = next.LargeTiles;
                settingsStamp = File.GetLastWriteTimeUtc(Settings.Path);
                return true;
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Aero Dock"); return false; }
        }

        private ContextMenu CreatePowerMenu(Button owner)
        {
            var power = NewPopup();
            power.PlacementTarget = owner;
            power.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            AddPowerItem(power, "Блокировка", delegate { Desktop.LockWorkStation(); });
            AddPowerItem(power, "Сон", delegate { if (!Desktop.SetSuspendState(false, false, false)) throw new InvalidOperationException("Windows не удалось перейти в спящий режим."); });
            power.Items.Add(new Separator());
            AddPowerItem(power, "Выход из системы", delegate { RunPower("Выйти из системы?", "/l"); });
            AddPowerItem(power, "Выключение", delegate { RunPower("Выключить компьютер?", "/s /t 0"); });
            AddPowerItem(power, "Перезагрузка", delegate { RunPower("Перезагрузить компьютер?", "/r /t 0"); });
            return power;
        }

        private void AddPowerItem(ContextMenu power, string title, Action run)
        {
            var entry = new MenuItem { Header = title };
            entry.Click += delegate {
                CloseMenu();
                try { run(); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Aero Dock"); }
            };
            power.Items.Add(entry);
        }

        private static void RunPower(string question, string arguments)
        {
            if (MessageBox.Show(question, "Aero Dock", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe"), arguments) {
                    UseShellExecute = false, CreateNoWindow = true
                });
        }

        private void OpenSettings()
        {
            CloseMenu();
            try { Process.Start(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AeroDock.Settings.exe")); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Aero Dock"); }
        }

        private ContextMenu SearchApplicationMenu(StartSearchResult result, Action render)
        {
            var popup = NewPopup();
            popup.Opened += delegate {
                popup.Items.Clear();
                string path = result.FileLocation;
                if (path == null)
                {
                    string resolved = Desktop.ApplicationKey(result.Target);
                    if (File.Exists(resolved)) path = resolved;
                }
                string package = result.PackageFamily;
                if (string.IsNullOrEmpty(package) && result.Target.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase))
                {
                    string id = result.Target.Substring(@"shell:AppsFolder\".Length);
                    int separator = id.IndexOf('!');
                    if (separator > 0 && id.Substring(0, separator).Contains("_"))
                        package = id.Substring(0, separator);
                }
                AddSearchAction(popup, "Открыть", delegate { Launch(result.Target, fromStart: true); });
                if (path != null)
                {
                    string extension = Path.GetExtension(path);
                    if (string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(extension, ".lnk", StringComparison.OrdinalIgnoreCase))
                        AddSearchAction(popup, "Запуск от имени администратора",
                            delegate { RunSearchAction(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "runas" }); });
                    AddSearchAction(popup, "Открыть расположение файла",
                        delegate { RunSearchAction(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"")); });
                }
                string target = path ?? result.Target;
                string key = PinKey(target);
                Func<string, bool> matches = pin => string.Equals(pin, result.Target, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(PinKey(pin), key, StringComparison.OrdinalIgnoreCase);
                bool pinned = settings.Pins.Any(matches) || settings.Folders.Values.Any(folder => folder.Items.Any(matches));
                AddSearchAction(popup, pinned ? "Открепить от «Пуска»" : "Закрепить в «Пуске»", delegate {
                    var next = Settings.Load();
                    var existing = next.Pins.Concat(next.Folders.Values.SelectMany(folder => folder.Items))
                        .Where(matches).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    if (existing.Length == 0) next.Pins = next.Pins.Concat(new[] { target }).ToArray();
                    else
                    {
                        next.Pins = next.Pins.Where(pin => !matches(pin)).ToArray();
                        foreach (var folder in next.Folders.Values)
                            folder.Items = folder.Items.Where(pin => !matches(pin)).ToArray();
                        next.SmallTiles.ExceptWith(existing);
                        next.LargeTiles.ExceptWith(existing);
                    }
                    if (SavePins(next)) render();
                });
                popup.Items.Add(DockPinCommand(settings.DockPins.FirstOrDefault(matches) ?? target));
                if (!string.IsNullOrEmpty(package))
                    AddSearchAction(popup, "Параметры приложения",
                        delegate { Launch("ms-settings:appsfeatures-app?" + Uri.EscapeDataString(package)); });
                AddSearchAction(popup, "Удалить…", delegate { Launch("ms-settings:appsfeatures"); });
            };
            return popup;
        }

        private static void AddSearchAction(ContextMenu popup, string title, Action action)
        {
            var item = new MenuItem { Header = title };
            item.Click += delegate { action(); };
            popup.Items.Add(item);
        }

        private void RunSearchAction(ProcessStartInfo start)
        {
            CloseMenu();
            try { Process.Start(start); }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode != 1223) MessageBox.Show(ex.Message, "Aero Dock");
            }
        }

        private void Launch(string target, bool fromStart = false)
        {
            CloseMenu();
            try
            {
                if (target.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase) ||
                    target.StartsWith("shell:::", StringComparison.OrdinalIgnoreCase))
                    Process.Start("explorer.exe", target);
                else Process.Start(new ProcessStartInfo(Environment.ExpandEnvironmentVariables(target)) { UseShellExecute = true });
                if (fromStart) RememberStartLaunch(target);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Aero Dock"); }
        }
    }

    internal static class ActionButton
    {
        internal static Button Create(string label, bool light, bool primary = false)
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "Surface";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            border.SetValue(Border.BackgroundProperty, Brush(primary ? "#185BA6" : light ? "#FFFFFF" : "#3C3C3C"));
            border.SetValue(Border.BorderBrushProperty, Brush(primary ? "#185BA6" : light ? "#C9D6E4" : "#646464"));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.PaddingProperty, new Thickness(13, 7, 13, 7));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
            State(template, UIElement.IsMouseOverProperty, primary ? "#134D8F" : light ? "#E8F0F9" : "#505050");
            State(template, UIElement.IsKeyboardFocusedProperty, primary ? "#10437D" : light ? "#DBE9F8" : "#565656");
            State(template, Button.IsPressedProperty, primary ? "#103969" : light ? "#CDDEF1" : "#626262");
            State(template, UIElement.IsEnabledProperty, light ? "#EAEAEA" : "#383838", false);
            return new Button {
                Content = label, Template = template, Cursor = Cursors.Hand, FontWeight = FontWeights.SemiBold,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Foreground = Brush(primary ? "#FFFFFF" : light ? "#21344A" : "#F2F2F2"), MinHeight = 34
            };
        }

        private static void State(ControlTemplate template, DependencyProperty property, string color, bool value = true)
        {
            var trigger = new Trigger { Property = property, Value = value };
            trigger.Setters.Add(new Setter(Border.BackgroundProperty, Brush(color), "Surface"));
            template.Triggers.Add(trigger);
        }

        private static Brush Brush(string hex)
        {
            return (Brush)new BrushConverter().ConvertFromString(hex);
        }
    }

    internal static class DockAutostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Name = "AeroDock";

        internal static string RegisteredExecutable()
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
            {
                string value = key == null ? null : key.GetValue(Name) as string;
                if (string.IsNullOrWhiteSpace(value)) return null;
                value = value.Trim();
                if (value[0] != '"') return value;
                int end = value.IndexOf('"', 1);
                return end < 0 ? null : value.Substring(1, end - 1);
            }
        }

        internal static bool IsEnabled() { return DockInstallation.BuildTimestamp(RegisteredExecutable()).HasValue; }

        internal static void SetEnabled(bool enabled)
        {
            if (enabled)
            {
                string configured = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AeroDock.exe");
                string executable = DockInstallation.FindNewest(configured, null, RegisteredExecutable(), DockInstallation.ReadRemembered());
                if (executable == null) throw new FileNotFoundException("Не найдена установленная сборка Aero Dock.");
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                    key.SetValue(Name, "\"" + executable + "\"", Microsoft.Win32.RegistryValueKind.String);
            }
            else
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (key != null) key.DeleteValue(Name, false);
            }
        }
    }

    internal static class Configurator
    {
        internal static Window Create()
        {
            Settings current = Settings.Load();
            var view = new Window {
                Title = "Настройки Aero Dock", Width = 660, Height = 680, MinWidth = 480,
                MinHeight = Math.Min(460, SystemParameters.WorkArea.Height),
                MaxHeight = SystemParameters.WorkArea.Height, MaxWidth = SystemParameters.WorkArea.Width,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, UseLayoutRounding = true,
                Background = SettingsAppearance.Background, Foreground = SettingsAppearance.Ink, FontFamily = new FontFamily("Segoe UI"), FontSize = 13
            };
            var dockPage = new StackPanel();
            var appearance = SettingsAppearance.Section(dockPage, "Внешний вид");
            var movement = Toggle("Плавные анимации", current.Motion);
            var startFeedback = Toggle("Подсвечивать кнопку «Пуск» при наведении и нажатии", current.StartFeedback);
            var clock = Toggle("Показывать часы в меню «Пуск»", current.Clock);
            var light = Toggle("Светлое стекло панели", current.Light);
            var hoverLabel = SettingsAppearance.Label("Анимация при наведении", 13, true);
            hoverLabel.Margin = new Thickness(0, 12, 0, 5);
            appearance.Children.Add(hoverLabel);
            var hover = new ComboBox { HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 180, Padding = new Thickness(8, 4, 8, 4) };
            hover.Items.Add(new ComboBoxItem { Content = "Классика", Tag = DockHoverStyle.Classic });
            hover.Items.Add(new ComboBoxItem { Content = "В стиле macOS", Tag = DockHoverStyle.MacOS });
            hover.SelectedIndex = current.HoverStyle == DockHoverStyle.MacOS ? 1 : 0;
            System.Windows.Automation.AutomationProperties.SetName(hover, hoverLabel.Text);
            appearance.Children.Add(hover);
            var hoverHint = SettingsAppearance.Label("", 12);
            hoverHint.Margin = new Thickness(0, 6, 0, 0);
            Action describeHover = delegate {
                hoverHint.Text = hover.SelectedIndex == 1
                    ? "Значки плавно увеличиваются по мере приближения курсора."
                    : "При наведении значок приподнимается и увеличивается.";
            };
            hover.SelectionChanged += delegate { describeHover(); };
            describeHover();
            appearance.Children.Add(hoverHint);
            appearance.Children.Add(movement);
            appearance.Children.Add(startFeedback);
            var startOptions = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            var colorButtons = new List<Button>();
            string[] colorLabels = { "Цвет обычной иконки", "Цвет при наведении", "Цвет при нажатии" };
            string[] colorValues = { string.IsNullOrEmpty(current.StartNormalColor) ? (current.Light ? "#222222" : "#F4F4F4") : current.StartNormalColor,
                current.StartColor, string.IsNullOrEmpty(current.StartPressedColor) ? current.StartColor : current.StartPressedColor };
            for (int i = 0; i < colorLabels.Length; i++)
            {
                startOptions.Children.Add(SettingsAppearance.Label(colorLabels[i], 13, true));
                var colorButton = new Button { Content = colorValues[i], HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 4, 0, 8) };
                System.Windows.Automation.AutomationProperties.SetName(colorButton, colorLabels[i]);
                colorButton.Click += delegate {
                    var value = (Color)ColorConverter.ConvertFromString((string)colorButton.Content);
                    using (var picker = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(value.R, value.G, value.B) })
                        if (picker.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                            colorButton.Content = string.Format("#{0:X2}{1:X2}{2:X2}", picker.Color.R, picker.Color.G, picker.Color.B);
                };
                colorButtons.Add(colorButton);
                startOptions.Children.Add(colorButton);
            }
            var startIconFields = new List<TextBox>();
            string[] startIconLabels = { "Обычная иконка", "Иконка при наведении", "Иконка при нажатии" };
            string[] startIconValues = { current.StartIcon, current.StartHoverIcon, current.StartPressedIcon };
            for (int i = 0; i < startIconLabels.Length; i++)
            {
                startOptions.Children.Add(SettingsAppearance.Label(startIconLabels[i], 12, true));
                var line = new DockPanel { Margin = new Thickness(0, 4, 0, 8) };
                var choose = new Button { Content = "Выбрать…", Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(6, 0, 0, 0) };
                DockPanel.SetDock(choose, Dock.Right); line.Children.Add(choose);
                var field = new TextBox { Text = startIconValues[i], MinWidth = 160, ToolTip = "Путь к изображению. Очистите поле, чтобы вернуть стандартный вариант." };
                System.Windows.Automation.AutomationProperties.SetName(field, startIconLabels[i]);
                line.Children.Add(field); startIconFields.Add(field);
                choose.Click += delegate { var picker = new Microsoft.Win32.OpenFileDialog { Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.ico|Все файлы|*.*" }; if (picker.ShowDialog(view) == true) field.Text = picker.FileName; };
                startOptions.Children.Add(line);
            }
            appearance.Children.Add(startOptions);
            appearance.Children.Add(light);
            hover.IsEnabled = movement.IsChecked == true;
            movement.Checked += delegate { hover.IsEnabled = true; };
            movement.Unchecked += delegate { hover.IsEnabled = false; };
            var autostart = Toggle("Запускать Aero Dock при входе в Windows", DockAutostart.IsEnabled());
            var form = SettingsAppearance.Section(dockPage, "Поведение панели");
            var widgetSettings = new WidgetSettingsTab(current);
            light.Checked += delegate { widgetSettings.UpdatePreviews(true); };
            light.Unchecked += delegate { widgetSettings.UpdatePreviews(false); };
            const string revealTitle = "Показ панели поверх развёрнутых и полноэкранных окон";
            form.Children.Add(new TextBlock {
                Text = revealTitle, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 15, 0, 4)
            });
            var reveal = new ComboBox { HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 210, Padding = new Thickness(8, 4, 8, 4) };
            reveal.Items.Add(new ComboBoxItem { Content = "Нижний край или клик", Tag = DockRevealMode.EdgeAndClick });
            reveal.Items.Add(new ComboBoxItem { Content = "Только клик", Tag = DockRevealMode.Click });
            reveal.Items.Add(new ComboBoxItem { Content = "Только нижний край", Tag = DockRevealMode.Edge });
            reveal.SelectedItem = reveal.Items.Cast<ComboBoxItem>().First(item => (DockRevealMode)item.Tag == current.OverlayReveal);
            System.Windows.Automation.AutomationProperties.SetName(reveal, revealTitle);
            form.Children.Add(reveal);
            var gapLabel = new TextBlock { Margin = new Thickness(0, 15, 0, 4) };
            var gap = new Slider { Minimum = 0, Maximum = 36, TickFrequency = 1, IsSnapToTickEnabled = true, Value = current.Gap };
            gapLabel.Text = "Отступ от нижнего края · " + current.Gap;
            gap.ValueChanged += delegate { gapLabel.Text = "Отступ от нижнего края · " + (int)gap.Value; };
            System.Windows.Automation.AutomationProperties.SetName(gap, "Отступ от нижнего края");
            form.Children.Add(gapLabel);
            form.Children.Add(gap);
            form.Children.Add(autostart);
            var startPage = new StackPanel();
            SettingsAppearance.Section(startPage, "Виджеты меню «Пуск»").Children.Add(clock);
            form = SettingsAppearance.Section(startPage, "Закреплённые приложения");
            form.Children.Add(new TextBlock { Text = "Команды или пути к ярлыкам, по одному на строку.", Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap });
            var pins = new TextBox { AcceptsReturn = true, Height = 126, Padding = new Thickness(8), BorderBrush = SettingsAppearance.Edge, Text = string.Join(Environment.NewLine, current.Pins), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            System.Windows.Automation.AutomationProperties.SetName(pins, "Закреплённые приложения");
            form.Children.Add(pins);
            var add = ActionButton.Create("Добавить файл…", true);
            add.HorizontalAlignment = HorizontalAlignment.Left;
            add.Margin = new Thickness(0, 10, 0, 0);
            add.Click += delegate {
                var picker = new Microsoft.Win32.OpenFileDialog { Filter = "Приложения и ярлыки|*.exe;*.lnk;*.url|Все файлы|*.*" };
                if (picker.ShowDialog(view) == true)
                    pins.AppendText((pins.Text.Trim().Length > 0 ? Environment.NewLine : "") + picker.FileName);
            };
            form.Children.Add(add);
            var status = new TextBlock { Margin = new Thickness(0, 12, 0, 4), TextWrapping = TextWrapping.Wrap };
            var import = ActionButton.Create("Импорт из «Пуска» Windows", true);
            import.HorizontalAlignment = HorizontalAlignment.Left;
            import.Margin = new Thickness(0, 9, 0, 0);
            import.Click += delegate {
                import.IsEnabled = false;
                status.Text = "Читаю закрепления Windows…";
                ThreadPool.QueueUserWorkItem(delegate {
                    string[] imported = null;
                    string error = null;
                    try { imported = Surface.ReadWindowsPins(); }
                    catch (Exception ex) { error = ex.Message; }
                    view.Dispatcher.BeginInvoke(new Action(delegate {
                        import.IsEnabled = true;
                        if (error != null) { status.Text = error; return; }
                        var existing = pins.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                            .Select(entry => entry.Trim()).Where(entry => entry.Length > 0);
                        pins.Text = string.Join(Environment.NewLine, existing.Concat(imported).Distinct(StringComparer.OrdinalIgnoreCase));
                        status.Text = imported.Length == 0 ? "Закрепления Windows не найдены." : "Импорт завершён. Нажмите «Сохранить».";
                    }));
                });
            };
            form.Children.Add(import);
            var save = ActionButton.Create("Сохранить", true, primary: true);
            save.HorizontalAlignment = HorizontalAlignment.Right;
            save.Margin = new Thickness(0, 8, 0, 0);
            save.Click += delegate {
                string[] entries = pins.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(entry => entry.Trim()).Where(entry => entry.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (entries.Any(entry => entry.Contains("|")))
                {
                    status.Text = "Символ | в пути не поддерживается.";
                    return;
                }
                current.Motion = movement.IsChecked == true;
                current.StartFeedback = startFeedback.IsChecked == true;
                current.StartNormalColor = (string)colorButtons[0].Content;
                current.StartColor = (string)colorButtons[1].Content;
                current.StartPressedColor = (string)colorButtons[2].Content;
                current.StartIcon = startIconFields[0].Text.Trim();
                current.StartHoverIcon = startIconFields[1].Text.Trim();
                current.StartPressedIcon = startIconFields[2].Text.Trim();
                current.HoverStyle = (DockHoverStyle)((ComboBoxItem)hover.SelectedItem).Tag;
                current.Clock = clock.IsChecked == true;
                current.Light = light.IsChecked == true;
                current.Gap = (int)gap.Value;
                current.OverlayReveal = (DockRevealMode)((ComboBoxItem)reveal.SelectedItem).Tag;
                current.Pins = entries;
                try
                {
                    var latest = Settings.Load();
                    widgetSettings.SaveInto(current, latest);
                    current.DockPins = latest.DockPins;
                    current.Recent = latest.Recent;
                    current.Folders = latest.Folders;
                    current.SmallTiles = latest.SmallTiles;
                    current.LargeTiles = latest.LargeTiles;
                    current.Save();
                    widgetSettings.MarkSaved();
                    DockAutostart.SetEnabled(autostart.IsChecked == true);
                    status.Text = "Настройки сохранены.";
                }
                catch (Exception ex) { status.Text = ex.Message; }
            };

            var restart = ActionButton.Create("Перезапустить Aero Dock", true);
            restart.Margin = new Thickness(0, 8, 8, 0);
            restart.Click += async delegate {
                restart.IsEnabled = false;
                status.Text = "Перезапуск…";
                try
                {
                    string executable = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AeroDock.exe");
                    status.ToolTip = await System.Threading.Tasks.Task.Run(() => Desktop.RestartDock(executable));
                    status.Text = "Aero Dock запущен.";
                }
                catch (Exception ex) { status.Text = ex.Message; }
                finally { restart.IsEnabled = true; }
            };

            var tabs = SettingsAppearance.Tabs();
            tabs.Items.Add(new TabItem { Header = "Панель", Content = SettingsAppearance.Page(dockPage) });
            tabs.Items.Add(new TabItem { Header = "Виджеты", Content = SettingsAppearance.Page(widgetSettings.View) });
            tabs.Items.Add(new TabItem { Header = "Меню «Пуск»", Content = SettingsAppearance.Page(startPage) });
            tabs.SelectionChanged += delegate(object sender, SelectionChangedEventArgs e) {
                if (e.Source == tabs && tabs.IsLoaded && movement.IsChecked == true && tabs.SelectedContent is FrameworkElement)
                    InterfaceMotion.Enter((FrameworkElement)tabs.SelectedContent);
            };
            var footer = new DockPanel { Margin = new Thickness(23, 7, 23, 13) };
            DockPanel.SetDock(save, Dock.Right);
            footer.Children.Add(save);
            DockPanel.SetDock(restart, Dock.Right);
            footer.Children.Add(restart);
            status.Foreground = SettingsAppearance.Muted;
            status.VerticalAlignment = VerticalAlignment.Center;
            status.Margin = new Thickness(0, 5, 6, 0);
            footer.Children.Add(status);
            var footerFrame = new Border {
                BorderBrush = SettingsAppearance.Edge, BorderThickness = new Thickness(0, 1, 0, 0),
                Background = System.Windows.Media.Brushes.White, Child = footer
            };
            var heading = new StackPanel { Margin = new Thickness(23, 19, 23, 14) };
            heading.Children.Add(SettingsAppearance.Label("Настройки Aero Dock", 26, true));
            var layout = new DockPanel { Background = SettingsAppearance.Background };
            DockPanel.SetDock(heading, Dock.Top);
            DockPanel.SetDock(footerFrame, Dock.Bottom);
            layout.Children.Add(heading);
            layout.Children.Add(footerFrame);
            layout.Children.Add(tabs);
            view.Content = layout;
            view.ContentRendered += delegate { if (movement.IsChecked == true) InterfaceMotion.Enter(tabs); };
            return view;
        }

        private static CheckBox Toggle(string title, bool value)
        {
            return new CheckBox { Content = title, IsChecked = value, Margin = new Thickness(0, 12, 0, 0) };
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 3 && args[0] == "--restore-taskbar")
            {
                int pid, state;
                if (!int.TryParse(args[1], out pid) || !int.TryParse(args[2], out state)) return 1;
                try { using (Process parent = Process.GetProcessById(pid)) parent.WaitForExit(); }
                catch (ArgumentException) { }
                using (var guard = new Mutex(false, "Local\\AeroDock.False.False"))
                {
                    bool acquired;
                    try { acquired = guard.WaitOne(0); }
                    catch (AbandonedMutexException) { acquired = true; }
                    if (acquired)
                    {
                        try { AppBar.RestoreSystemTaskbar(state); }
                        finally { guard.ReleaseMutex(); }
                    }
                }
                return 0;
            }
            bool config = System.IO.Path.GetFileNameWithoutExtension(Process.GetCurrentProcess().MainModule.FileName)
                .EndsWith(".Settings", StringComparison.OrdinalIgnoreCase);
            bool smoke = args.Contains("--smoke");
            bool first;
            using (var mutex = new Mutex(true, "Local\\AeroDock." + config + "." + smoke, out first))
            {
                if (!first)
                {
                    if (config || !args.Contains("--after-restart")) return 0;
                    try { if (!mutex.WaitOne(3000)) return 1; }
                    catch (AbandonedMutexException) { }
                }
                var app = new Application();
                if (config)
                {
                    Window view = Configurator.Create();
                    if (smoke) CloseAfterCheck(app, view, null);
                    return app.Run(view);
                }
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                bool testReplacement = args.Contains("--test-replacement");
                var surface = new Surface(!smoke || testReplacement);
                surface.Show();
                if (smoke) CloseAfterCheck(app, null, surface, testReplacement);
                return app.Run();
            }
        }

        private static void CloseAfterCheck(Application app, Window window, Surface surface, bool testReplacement = false)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            timer.Tick += delegate {
                timer.Stop();
                if (surface != null)
                {
                    if (testReplacement && !surface.IsReplacementActive) { app.Shutdown(1); return; }
                    surface.OpenMenu();
                    if (!Application.Current.Windows.Cast<Window>().Any(candidate => candidate.IsVisible && candidate.Title.StartsWith("Пуск")))
                    {
                        app.Shutdown(1);
                        return;
                    }
                }
                else if (!window.IsVisible) { app.Shutdown(1); return; }
                var close = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                close.Tick += delegate { close.Stop(); app.Shutdown(); };
                close.Start();
            };
            timer.Start();
        }
    }
}
