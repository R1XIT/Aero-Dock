using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Input;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AeroDock
{
    [Flags]
    internal enum DockWidgets
    {
        None = 0, Cpu = 1, Memory = 2, Network = 4, Battery = 8, Timer = 16, Codex = 32,
        DigitalClock = 64, AnalogClock = 128, Date = 256, Week = 512, Music = 1024, Notes = 2048,
        SystemClock = 4096, RecycleBin = 8192, MiniDate = 16384, MiniTime = 32768, TrayBoundary = 65536
    }

    internal enum WidgetZone { Left, Right, AfterTray }

    internal sealed class SystemStats
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            internal uint Size, Load;
            internal ulong Total, Available, PageTotal, PageAvailable, VirtualTotal, VirtualAvailable, ExtendedAvailable;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PowerStatus
        {
            internal byte Ac, Flags, Percent, Saver;
            internal uint Seconds, FullSeconds;
        }

        [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out PowerStatus status);
        private long previousIdle, previousTotal, previousReceive, previousSend;
        private long previousNetworkTick;
        private string networkRate = "—";

        internal string Cpu()
        {
            long idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return "—";
            long total = kernel + user, elapsed = total - previousTotal;
            double busy = elapsed > 0 ? 1 - (idle - previousIdle) / (double)elapsed : 0;
            bool available = previousTotal != 0 && elapsed > 0;
            previousIdle = idle;
            previousTotal = total;
            return available ? Math.Round(Math.Max(0, Math.Min(1, busy)) * 100) + "%" : "—";
        }

        internal static string Memory()
        {
            var status = new MemoryStatus { Size = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
            return GlobalMemoryStatusEx(ref status) ? status.Load + "%" : "—";
        }

        internal static string Battery()
        {
            PowerStatus status;
            if (!GetSystemPowerStatus(out status) || status.Flags == 255 || (status.Flags & 128) != 0) return null;
            return status.Percent > 100 ? "—" : status.Percent + "%" + (status.Ac == 1 ? " ⚡" : "");
        }

        internal string Network()
        {
            long now = Stopwatch.GetTimestamp();
            double elapsed = (now - previousNetworkTick) / (double)Stopwatch.Frequency;
            if (previousNetworkTick != 0 && elapsed < 2) return networkRate;
            long receive = 0, send = 0;
            try
            {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var traffic = adapter.GetIPStatistics();
                    receive += traffic.BytesReceived;
                    send += traffic.BytesSent;
                }
            }
            catch (NetworkInformationException) { return "—"; }
            networkRate = previousNetworkTick != 0 && elapsed > 0
                ? "↓" + Rate((receive - previousReceive) / elapsed) + " ↑" + Rate((send - previousSend) / elapsed)
                : "—";
            previousNetworkTick = now;
            previousReceive = receive;
            previousSend = send;
            return networkRate;
        }

        private static string Rate(double bytes)
        {
            bytes = Math.Max(0, bytes);
            if (bytes >= 1048576) return (bytes / 1048576).ToString("0.#", CultureInfo.CurrentCulture) + " МБ/с";
            return (bytes / 1024).ToString("0", CultureInfo.CurrentCulture) + " КБ/с";
        }
    }

    internal sealed partial class Surface
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct RecycleOperation
        {
            internal IntPtr hwnd;
            internal uint function;
            internal string from;
            internal string to;
            internal ushort flags;
            [MarshalAs(UnmanagedType.Bool)] internal bool aborted;
            internal IntPtr mappings;
            internal string title;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation(ref RecycleOperation operation);
        private readonly SystemStats widgetStats = new SystemStats();
        private readonly Dictionary<DockWidgets, WidgetFace> widgetValues = new Dictionary<DockWidgets, WidgetFace>();
        private TimeSpan timerRemaining = TimeSpan.FromMinutes(25);
        private DateTime? timerEnds;

        private int[] BuildLiveWidgets(StackPanel[] zones)
        {
            widgetValues.Clear();
            codexWidget = null;
            var widths = new int[zones.Length];
            WidgetZone zone = WidgetZone.Left;
            foreach (DockWidgets kind in settings.WidgetOrder)
            {
                if (kind == DockWidgets.None) { zone = WidgetZone.Right; continue; }
                if (kind == DockWidgets.TrayBoundary) { zone = WidgetZone.AfterTray; continue; }
                if ((settings.Widgets & kind) == 0 || (kind == DockWidgets.Battery && SystemStats.Battery() == null)) continue;
                StackPanel row = zones[(int)zone];
                WidgetDefinition definition = WidgetDefinition.For(kind);
                if (kind == DockWidgets.Codex) AddCodexWidget(row, definition.Width);
                else AddLiveWidget(row, definition);
                ((FrameworkElement)row.Children[row.Children.Count - 1]).Tag = kind;
                widths[(int)zone] += definition.Width + 8;
            }
            return widths;
        }

        private CodexQuotaSnapshot codexSnapshot = new CodexQuotaSnapshot("Загрузка…");
        private CodexQuotaWidget codexWidget;
        private DateTime nextCodexCheck;
        private bool codexCheckRunning;
        private bool networkCheckRunning;
        private DateTime nextNetworkCheck;

        private void UpdateCodexWidget()
        {

            if (codexCheckRunning || DateTime.UtcNow < nextCodexCheck) return;
            codexCheckRunning = true;
            ThreadPool.QueueUserWorkItem(delegate {
                CodexQuotaSnapshot snapshot = CodexLimits.Read();
                if (dock.Dispatcher.HasShutdownStarted) return;
                dock.Dispatcher.BeginInvoke(new Action(delegate {
                    codexCheckRunning = false;
                    nextCodexCheck = DateTime.UtcNow.AddMinutes(2);
                    codexSnapshot = snapshot;
                    if (codexWidget != null) codexWidget.Update(snapshot);
                }));
            });
        }

        private void AddCodexWidget(StackPanel row, int width)
        {
            codexWidget = new CodexQuotaWidget(settings.Light);
            row.Children.Add(WidgetFace.Frame(codexWidget.View, width, settings.Light));
        }

        private void AddLiveWidget(StackPanel row, WidgetDefinition definition)
        {
            DockWidgets kind = definition.Kind;
            Action open = null;
            if (kind == DockWidgets.Date || kind == DockWidgets.MiniDate || kind == DockWidgets.Week) open = OpenWidgetCalendar;
            if (kind == DockWidgets.Notes) open = OpenWidgetNotes;
            if (kind == DockWidgets.RecycleBin) open = delegate { Launch("shell:::{645FF040-5081-101B-9F08-00AA002F954E}"); };
            var widget = new WidgetFace(definition, settings.Light, DateTime.Now, open, ControlMusic);
            if (kind == DockWidgets.RecycleBin)
            {
                widget.View.AllowDrop = true;
                widget.View.DragOver += delegate(object sender, DragEventArgs e) {
                    if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                    e.Effects = DragDropEffects.Move; e.Handled = true;
                };
                widget.View.Drop += delegate(object sender, DragEventArgs e) {
                    var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files == null || files.Length == 0) return;
                    e.Handled = true;
                    var operation = new RecycleOperation { hwnd = dockHandle, function = 3, from = string.Join("\0", files) + "\0\0", flags = 0x40 };
                    int result = SHFileOperation(ref operation);
                    if (result != 0) MessageBox.Show("Не удалось переместить файлы в корзину (код " + result + ").", "Корзина");
                };
            }
            if (kind == DockWidgets.Notes) widget.SetText(NoteSummary(ReadNoteForPreview()));
            widgetValues.Add(kind, widget);
            if (kind == DockWidgets.Timer)
            {
                var button = new Button { Content = widget.View, Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0), Padding = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = "Начать или приостановить 25-минутный таймер. Правый клик — сброс." };
                System.Windows.Automation.AutomationProperties.SetName(button, "Таймер");
                button.Click += delegate {
                    if (timerEnds.HasValue) { timerRemaining = TimerLeft(); timerEnds = null; }
                    else
                    {
                        if (timerRemaining <= TimeSpan.Zero) timerRemaining = TimeSpan.FromMinutes(25);
                        timerEnds = DateTime.UtcNow + timerRemaining;
                    }
                    UpdateTimerWidget();
                };
                button.ContextMenu = NewPopup();
                var reset = new MenuItem { Header = "Сбросить таймер" };
                reset.Click += delegate { timerEnds = null; timerRemaining = TimeSpan.FromMinutes(25); UpdateTimerWidget(); };
                button.ContextMenu.Items.Add(reset);
                row.Children.Add(button);
            }
            else row.Children.Add(widget.View);
        }

        private TimeSpan TimerLeft()
        {
            return timerEnds.HasValue ? timerEnds.Value - DateTime.UtcNow : timerRemaining;
        }

        private void UpdateTimerWidget()
        {
            var remaining = TimerLeft();
            if (remaining <= TimeSpan.Zero)
            {
                bool wasRunning = timerEnds.HasValue;
                timerEnds = null;
                timerRemaining = TimeSpan.Zero;
                SetWidgetValue(DockWidgets.Timer, "Готово");
                if (wasRunning) System.Media.SystemSounds.Asterisk.Play();
                return;
            }
            int seconds = (int)Math.Ceiling(remaining.TotalSeconds);
            SetWidgetValue(DockWidgets.Timer, (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00"));
        }

        private void UpdateLiveWidgets()
        {
            if (codexWidget != null) UpdateCodexWidget();
            if (widgetValues.ContainsKey(DockWidgets.Cpu)) SetWidgetValue(DockWidgets.Cpu, widgetStats.Cpu());
            if (widgetValues.ContainsKey(DockWidgets.Memory)) SetWidgetValue(DockWidgets.Memory, SystemStats.Memory());
            if (widgetValues.ContainsKey(DockWidgets.Network)) UpdateNetworkWidget();
            if (widgetValues.ContainsKey(DockWidgets.Battery)) SetWidgetValue(DockWidgets.Battery, SystemStats.Battery() ?? "—");
            if (widgetValues.ContainsKey(DockWidgets.Timer)) UpdateTimerWidget();
            DateTime now = DateTime.Now;
            foreach (WidgetFace widget in widgetValues.Values) widget.Update(now);
        }

        private void UpdateNetworkWidget()
        {
            if (networkCheckRunning || DateTime.UtcNow < nextNetworkCheck) return;
            networkCheckRunning = true;
            ThreadPool.QueueUserWorkItem(delegate {
                string text;
                try { text = widgetStats.Network(); }
                catch (InvalidOperationException) { text = "—"; }
                if (dock.Dispatcher.HasShutdownStarted) return;
                dock.Dispatcher.BeginInvoke(new Action(delegate {
                    networkCheckRunning = false;
                    nextNetworkCheck = DateTime.UtcNow.AddSeconds(2);
                    SetWidgetValue(DockWidgets.Network, text);
                }));
            });
        }

        private void SetWidgetValue(DockWidgets kind, string text)
        {
            WidgetFace widget;
            if (widgetValues.TryGetValue(kind, out widget)) widget.SetText(text);
        }

        private void EnableDockWidgetDragging(StackPanel row, ScrollViewer[] scrolls, StackPanel[] zones)
        {
            for (int i = 0; i < zones.Length; i++)
                EnableWidgetDrop(scrolls[i], zones[i], (WidgetZone)i);
            FrameworkElement selected = null;
            Point start = new Point();
            row.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                selected = zones.SelectMany(zone => zone.Children.OfType<FrameworkElement>())
                    .FirstOrDefault(widget => widget.IsMouseOver);
                start = e.GetPosition(row);
            };
            row.PreviewMouseLeftButtonUp += delegate { selected = null; };
            row.PreviewMouseMove += delegate(object sender, MouseEventArgs e) {
                if (selected == null || e.LeftButton != MouseButtonState.Pressed) return;
                Vector distance = e.GetPosition(row) - start;
                if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                FrameworkElement source = selected;
                selected = null;
                var dropArea = BrushOf(settings.Light ? "#445C9FE4" : "#5477AEDC");
                foreach (ScrollViewer scroll in scrolls)
                {
                    scroll.MinWidth = 34;
                    scroll.MinHeight = 40;
                    scroll.Background = dropArea;
                }
                popupCount++;
                try
                {
                    DragDrop.DoDragDrop(source, new DataObject(typeof(DockWidgets), source.Tag), DragDropEffects.Move);
                }
                finally
                {
                    popupCount--;
                    lastDockInteraction = DateTime.UtcNow;
                    foreach (ScrollViewer scroll in scrolls)
                    {
                        scroll.MinWidth = 0;
                        scroll.MinHeight = 0;
                        scroll.Background = Brushes.Transparent;
                    }
                }
                e.Handled = true;
            };
        }

        private void EnableWidgetDrop(ScrollViewer scroll, StackPanel widgets, WidgetZone zone)
        {
            scroll.AllowDrop = true;
            scroll.Background = Brushes.Transparent;
            var dropArea = BrushOf(settings.Light ? "#445C9FE4" : "#5477AEDC");
            var currentArea = BrushOf(settings.Light ? "#695C9FE4" : "#8177AEDC");
            scroll.DragOver += delegate(object sender, DragEventArgs e) {
                bool widget = e.Data.GetDataPresent(typeof(DockWidgets));
                e.Effects = widget ? DragDropEffects.Move : DragDropEffects.None;
                e.Handled = true;
                if (!widget) return;
                scroll.Background = currentArea;
                double cursor = e.GetPosition(scroll).X;
                if (scroll.ScrollableWidth > 0 && cursor < 13) scroll.LineLeft();
                if (scroll.ScrollableWidth > 0 && cursor > scroll.ActualWidth - 13) scroll.LineRight();
            };
            scroll.DragLeave += delegate(object sender, DragEventArgs e) {
                if (e.Data.GetDataPresent(typeof(DockWidgets))) scroll.Background = dropArea;
            };
            scroll.Drop += delegate(object sender, DragEventArgs e) {
                if (!e.Data.GetDataPresent(typeof(DockWidgets))) return;
                e.Handled = true;
                var moved = (DockWidgets)e.Data.GetData(typeof(DockWidgets));
                double x = e.GetPosition(widgets).X;
                var nextWidget = widgets.Children.OfType<FrameworkElement>().FirstOrDefault(widget =>
                    x < widget.TranslatePoint(new Point(widget.ActualWidth / 2, 0), widgets).X);
                var before = nextWidget == null ? DockWidgets.None : (DockWidgets)nextWidget.Tag;
                try
                {
                    var next = Settings.Load();
                    var order = WidgetDefinition.Move(next.WidgetOrder, moved, zone, before);
                    if (order.SequenceEqual(next.WidgetOrder)) return;
                    next.WidgetOrder = order;
                    next.Save();
                    dock.Dispatcher.BeginInvoke(new Action(ReloadDockSettings));
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Aero Dock"); }
            };
        }

    }
}

namespace AeroDock
{
    internal sealed class WidgetDefinition
    {
        internal readonly DockWidgets Kind;
        internal readonly string Name;
        internal readonly int Width, Height;

        internal WidgetDefinition(DockWidgets kind, string name, int width, int height = 36)
        {
            Kind = kind; Name = name; Width = width; Height = height;
        }

        internal static readonly WidgetDefinition[] All = {
            new WidgetDefinition(DockWidgets.None, "Пуск и приложения", 0),
            new WidgetDefinition(DockWidgets.Cpu, "Процессор", 68),
            new WidgetDefinition(DockWidgets.Memory, "Память", 62),
            new WidgetDefinition(DockWidgets.Network, "Сеть", 144),
            new WidgetDefinition(DockWidgets.Battery, "Батарея", 64),
            new WidgetDefinition(DockWidgets.Timer, "Таймер", 64),
            new WidgetDefinition(DockWidgets.Codex, "Лимиты Codex", 196),
            new WidgetDefinition(DockWidgets.DigitalClock, "Цифровые часы", 96),
            new WidgetDefinition(DockWidgets.AnalogClock, "Стрелочные часы", 86),
            new WidgetDefinition(DockWidgets.Date, "Дата", 124),
            new WidgetDefinition(DockWidgets.Week, "Календарь на неделю", 164),
            new WidgetDefinition(DockWidgets.Music, "Музыка", 90),
            new WidgetDefinition(DockWidgets.Notes, "Мини-блокнот", 134),
            new WidgetDefinition(DockWidgets.SystemClock, "Стандартные часы", 70),
            new WidgetDefinition(DockWidgets.RecycleBin, "Корзина", 34, 34),
            new WidgetDefinition(DockWidgets.MiniDate, "Мини-дата", 34, 34),
            new WidgetDefinition(DockWidgets.MiniTime, "Мини-время", 34, 34),
            new WidgetDefinition(DockWidgets.TrayBoundary, "Трей и сеть", 0)
        };

        internal static readonly DockWidgets Available = All.Where(entry => !IsBoundary(entry.Kind))
            .Aggregate(DockWidgets.None, (flags, entry) => flags | entry.Kind);

        internal static bool IsBoundary(DockWidgets kind) { return kind == DockWidgets.None || kind == DockWidgets.TrayBoundary; }

        internal static WidgetDefinition For(DockWidgets kind) { return All.First(item => item.Kind == kind); }

        internal static DockWidgets[] ParseOrder(string value)
        {
            var order = new List<DockWidgets>();
            foreach (string part in value.Split(','))
            {
                int number;
                if (int.TryParse(part, out number) && Enum.IsDefined(typeof(DockWidgets), number))
                    order.Add((DockWidgets)number);
            }
            order = order.Concat(All.Select(item => item.Kind)).Distinct().ToList();
            if (order.IndexOf(DockWidgets.TrayBoundary) < order.IndexOf(DockWidgets.None))
            {
                order.Remove(DockWidgets.TrayBoundary);
                order.Add(DockWidgets.TrayBoundary);
            }
            return order.ToArray();
        }

        internal static DockWidgets[] Move(DockWidgets[] order, DockWidgets widget, WidgetZone zone, DockWidgets before)
        {
            if (IsBoundary(widget) || widget == before || !order.Contains(widget)) return order;
            var rearranged = order.Where(item => item != widget).ToList();
            int apps = rearranged.IndexOf(DockWidgets.None);
            int tray = rearranged.IndexOf(DockWidgets.TrayBoundary);
            int start = zone == WidgetZone.Left ? 0 : zone == WidgetZone.Right ? apps + 1 : tray + 1;
            int end = zone == WidgetZone.Left ? apps : zone == WidgetZone.Right ? tray : rearranged.Count;
            int target = rearranged.IndexOf(before);
            rearranged.Insert(target >= start && target < end ? target : end, widget);
            return rearranged.ToArray();
        }
    }

    internal sealed class WidgetSettingsTab
    {
        private readonly ListBox list = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent };
        private readonly List<ListBoxItem> rows = new List<ListBoxItem>();
        private readonly ComboBox category = new ComboBox { MinWidth = 160, Padding = new Thickness(8, 4, 8, 4) };
        private readonly TextBox search = new TextBox { Padding = new Thickness(8, 5, 8, 5), MinWidth = 110 };
        private readonly TextBlock noMatches = SettingsAppearance.Label("Нет подходящих виджетов", 13);
        private readonly Dictionary<DockWidgets, CheckBox> checks = new Dictionary<DockWidgets, CheckBox>();
        private readonly Dictionary<DockWidgets, Border> previews = new Dictionary<DockWidgets, Border>();
        private bool previewLight;
        private bool previewsDirty = true;
        private bool orderEdited;
        internal readonly StackPanel View = new StackPanel();

        internal WidgetSettingsTab(Settings settings)
        {
            View.Children.Add(SettingsAppearance.Label("Виджеты панели", 20, true));
            var help = SettingsAppearance.Label("Перетаскивайте виджеты на панели или здесь. Положение относительно строк «Пуск и приложения» и «Трей и сеть» определяет зону виджета.", 13);
            help.Margin = new Thickness(0, 5, 0, 5);
            View.Children.Add(help);
            AddFilters();
            var template = new ControlTemplate(typeof(ListBox));
            template.VisualTree = new FrameworkElementFactory(typeof(ItemsPresenter));
            list.Template = template;
            list.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            foreach (DockWidgets kind in settings.WidgetOrder)
            {
                var definition = WidgetDefinition.For(kind);
                var row = new StackPanel();
                if (WidgetDefinition.IsBoundary(kind))
                    row.Children.Add(SettingsAppearance.Label(definition.Name, 14, true));
                else
                {
                    var toggle = SettingsAppearance.Switch(definition.Name, (settings.Widgets & kind) != 0);
                    checks.Add(kind, toggle);
                    var header = new DockPanel();
                    DockPanel.SetDock(toggle, Dock.Right);
                    header.Children.Add(toggle);
                    header.Children.Add(SettingsAppearance.Label(definition.Name, 14, true));
                    row.Children.Add(header);
                    var preview = new Border {
                        HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0),
                        Padding = new Thickness(6, 3, 6, 3), CornerRadius = new CornerRadius(12),
                        IsHitTestVisible = false, Focusable = false
                    };
                    previews.Add(kind, preview);
                    row.Children.Add(preview);
                }

                var card = SettingsAppearance.Card(row, new Thickness(13, 9, 13, 9));
                card.Margin = new Thickness(0, 2, 0, 3);
                if (WidgetDefinition.IsBoundary(kind)) card.Background = SettingsAppearance.Background;
                var item = new ListBoxItem { Content = card, Tag = kind, Padding = new Thickness(2) };
                System.Windows.Automation.AutomationProperties.SetName(item, definition.Name);
                if (!WidgetDefinition.IsBoundary(kind))
                {
                    checks[kind].GotKeyboardFocus += delegate { list.SelectedItem = item; };
                }
                rows.Add(item);
            }
            previewLight = settings.Light;
            View.Loaded += delegate { RenderPreviews(); };
            list.AllowDrop = true;
            Point origin = new Point();
            ListBoxItem dragged = null;
            list.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                origin = e.GetPosition(list);
                dragged = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
                if (dragged != null && WidgetDefinition.IsBoundary((DockWidgets)dragged.Tag)) dragged = null;
            };
            list.PreviewMouseMove += delegate(object sender, MouseEventArgs e) {
                if (dragged == null || e.LeftButton != MouseButtonState.Pressed) return;
                Vector movement = e.GetPosition(list) - origin;
                if (Math.Abs(movement.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                var item = dragged;
                dragged = null;
                DragDrop.DoDragDrop(list, new DataObject(typeof(ListBoxItem), item), DragDropEffects.Move);
            };
            list.DragOver += delegate(object sender, DragEventArgs e) {
                if (e.Data.GetDataPresent(typeof(ListBoxItem)))
                {
                    var scroll = View.Parent as ScrollViewer;
                    if (scroll != null)
                    {
                        double y = e.GetPosition(scroll).Y;
                        if (y < 30) scroll.LineUp();
                        else if (y > scroll.ActualHeight - 30) scroll.LineDown();
                    }
                }
                e.Effects = e.Data.GetDataPresent(typeof(ListBoxItem)) ? DragDropEffects.Move : DragDropEffects.None;
                e.Handled = true;
            };
            list.Drop += delegate(object sender, DragEventArgs e) {
                var item = e.Data.GetData(typeof(ListBoxItem)) as ListBoxItem;
                var destination = ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) as ListBoxItem;
                if (item == null || !list.Items.Contains(item) || destination == null || item == destination) return;
                Move(item, list.Items.IndexOf(destination));
                e.Handled = true;
            };
            var arrows = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 10) };
            var up = ActionButton.Create("Выше", true);
            var down = ActionButton.Create("Ниже", true);
            down.Margin = new Thickness(8, 0, 0, 0);
            up.Click += delegate { Move(list.SelectedItem as ListBoxItem, list.SelectedIndex - 1); };
            down.Click += delegate { Move(list.SelectedItem as ListBoxItem, list.SelectedIndex + 1); };
            arrows.Children.Add(up);
            arrows.Children.Add(down);
            View.Children.Add(arrows);
            View.Children.Add(noMatches);
            View.Children.Add(list);
            list.SelectionChanged += delegate {
                var selected = list.SelectedItem as ListBoxItem;
                bool movable = selected != null && !WidgetDefinition.IsBoundary((DockWidgets)selected.Tag);
                up.IsEnabled = movable && list.SelectedIndex > 0;
                down.IsEnabled = movable && list.SelectedIndex < list.Items.Count - 1;
            };
            up.IsEnabled = down.IsEnabled = false;
            list.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (Keyboard.Modifiers != ModifierKeys.Alt || (e.SystemKey != Key.Up && e.SystemKey != Key.Down)) return;
                Move(list.SelectedItem as ListBoxItem, list.SelectedIndex + (e.SystemKey == Key.Up ? -1 : 1));
                e.Handled = true;
            };
            ApplyFilters();
        }

        private void AddFilters()
        {
            const DockWidgets dates = DockWidgets.SystemClock | DockWidgets.DigitalClock | DockWidgets.AnalogClock |
                DockWidgets.Week | DockWidgets.Date | DockWidgets.MiniDate | DockWidgets.MiniTime;
            const DockWidgets system = DockWidgets.Cpu | DockWidgets.Memory | DockWidgets.Network |
                DockWidgets.Battery | DockWidgets.RecycleBin;
            category.Items.Add(new ComboBoxItem { Content = "Все категории", Tag = WidgetDefinition.Available });
            category.Items.Add(new ComboBoxItem { Content = "Часы и дата", Tag = dates });
            category.Items.Add(new ComboBoxItem { Content = "Система", Tag = system });
            category.Items.Add(new ComboBoxItem { Content = "Инструменты", Tag = WidgetDefinition.Available & ~(dates | system) });
            category.SelectedIndex = 0;
            System.Windows.Automation.AutomationProperties.SetName(category, "Категория виджетов");
            System.Windows.Automation.AutomationProperties.SetName(search, "Фильтр по названию");

            var searchField = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
            searchField.Children.Add(SettingsAppearance.Label("Название виджета", 12, true));
            searchField.Children.Add(search);
            var categories = new StackPanel();
            categories.Children.Add(SettingsAppearance.Label("Категория", 12, true));
            categories.Children.Add(category);
            var filters = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
            DockPanel.SetDock(categories, Dock.Left);
            filters.Children.Add(categories);
            filters.Children.Add(searchField);
            View.Children.Add(filters);
            search.TextChanged += delegate { ApplyFilters(); };
            category.SelectionChanged += delegate { ApplyFilters(); };
        }

        private void ApplyFilters()
        {
            var selected = list.SelectedItem as ListBoxItem;
            var mask = (DockWidgets)((ComboBoxItem)category.SelectedItem).Tag;
            string query = search.Text.Trim();
            var visible = rows.Where(item => {
                var kind = (DockWidgets)item.Tag;
                return (mask & kind) != 0 && WidgetDefinition.For(kind).Name
                    .IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
            }).ToArray();
            var matches = new HashSet<ListBoxItem>(visible);
            list.Items.Clear();
            noMatches.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (matches.Count == 0) return;
            foreach (ListBoxItem item in rows)
                if (matches.Contains(item) || WidgetDefinition.IsBoundary((DockWidgets)item.Tag)) list.Items.Add(item);
            if (selected != null && list.Items.Contains(selected)) list.SelectedItem = selected;
        }

        internal void UpdatePreviews(bool light)
        {
            if (previewLight == light) return;
            previewLight = light;
            previewsDirty = true;
            if (View.IsLoaded) RenderPreviews();
        }

        private void RenderPreviews()
        {
            if (!previewsDirty) return;
            previewsDirty = false;
            bool light = previewLight;
            var date = new DateTime(2026, 9, 16, 10, 9, 36);
            foreach (var pair in previews)
            {
                DockWidgets kind = pair.Key;
                WidgetDefinition definition = WidgetDefinition.For(kind);
                pair.Value.Background = WidgetFace.ColorOf(light ? "#E3EDF8" : "#182131");
                if (kind == DockWidgets.Codex)
                {
                    var quota = new CodexQuotaWidget(light);
                    quota.Update(new CodexQuotaSnapshot(null, new CodexQuota("5 ч", 84, null), new CodexQuota("7 д", 62, null)));
                    pair.Value.Child = WidgetFace.Frame(quota.View, definition.Width, light);
                    continue;
                }
                var sample = new WidgetFace(definition, light, date);
                switch (kind)
                {
                    case DockWidgets.Cpu: sample.SetText("24%"); break;
                    case DockWidgets.Memory: sample.SetText("48%"); break;
                    case DockWidgets.Network: sample.SetText("↓2,4 МБ/с ↑320 КБ/с"); break;
                    case DockWidgets.Battery: sample.SetText("86%"); break;
                    case DockWidgets.Timer: sample.SetText("24:38"); break;
                }
                pair.Value.Child = sample.View;
            }
        }

        private void Move(ListBoxItem item, int index)
        {
            if (item == null || WidgetDefinition.IsBoundary((DockWidgets)item.Tag) || index < 0 || index >= list.Items.Count) return;
            var destination = (ListBoxItem)list.Items[index];
            if (item == destination) return;
            int position = rows.IndexOf(destination);
            rows.Remove(item);
            rows.Insert(position, item);
            ApplyFilters();
            orderEdited = true;
            list.SelectedItem = item;
            item.BringIntoView();
        }

        internal void SaveInto(Settings settings, Settings latest)
        {
            settings.WidgetOrder = orderEdited
                ? rows.Select(item => (DockWidgets)item.Tag).ToArray() : latest.WidgetOrder;
            settings.Widgets = DockWidgets.None;
            foreach (var option in checks)
                if (option.Value.IsChecked == true) settings.Widgets |= option.Key;
        }

        internal void MarkSaved() { orderEdited = false; }
    }
}

namespace AeroDock
{
    internal static class CodexBadge
    {
        private static readonly System.Windows.Media.ImageSource Icon = Load();

        internal static FrameworkElement Create(double size)
        {
            var image = new Image { Source = Icon, Stretch = System.Windows.Media.Stretch.UniformToFill };
            var badge = new Border {
                Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center,
                Clip = new System.Windows.Media.RectangleGeometry(new Rect(0, 0, size, size), 4, 4), Child = image
            };
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(image, System.Windows.Media.BitmapScalingMode.HighQuality);
            return badge;
        }

        private static System.Windows.Media.ImageSource Load()
        {
            using (var stream = typeof(CodexBadge).Assembly.GetManifestResourceStream("AeroDock.CodexSymbol.png"))
            {
                var png = System.Windows.Media.Imaging.BitmapFrame.Create(stream,
                    System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                var centered = new System.Windows.Media.Imaging.CroppedBitmap(png, new Int32Rect(56, 56, 48, 48));
                centered.Freeze();
                return centered;
            }
        }
    }

    internal sealed class CodexQuotaWidget
    {
        private readonly Meter primary, secondary;
        private readonly TextBlock status;
        private readonly StackPanel meters;
        internal readonly Grid View = new Grid { VerticalAlignment = VerticalAlignment.Center };

        internal CodexQuotaWidget(bool light)
        {
            View.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            View.ColumnDefinitions.Add(new ColumnDefinition());
            var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var badge = CodexBadge.Create(17);
            badge.HorizontalAlignment = HorizontalAlignment.Left;
            title.Children.Add(badge);
            var name = Label("Codex", 10, light ? "#171717" : "#F2F2F2");
            name.FontWeight = FontWeights.SemiBold;
            title.Children.Add(name);
            View.Children.Add(title);
            System.Windows.Automation.AutomationProperties.SetName(View, "Лимиты Codex");

            primary = new Meter(light);
            secondary = new Meter(light);
            meters = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            meters.Children.Add(primary.Row);
            meters.Children.Add(secondary.Row);
            Grid.SetColumn(meters, 1);
            View.Children.Add(meters);

            status = Label("", 11, light ? "#555555" : "#BDBDBD");
            status.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(status, 1);
            View.Children.Add(status);
        }

        internal void Update(CodexQuotaSnapshot snapshot)
        {
            status.Text = snapshot.Status ?? "";
            status.Visibility = snapshot.Status == null ? Visibility.Collapsed : Visibility.Visible;
            meters.Visibility = snapshot.Status == null ? Visibility.Visible : Visibility.Collapsed;
            primary.Update(snapshot.Primary);
            secondary.Update(snapshot.Secondary);
        }

        private static TextBlock Label(string text, int size, string color)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = ColorBrush(color) };
        }

        private static System.Windows.Media.Brush ColorBrush(string value)
        {
            var brush = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(value);
            brush.Freeze();
            return brush;
        }

        private sealed class Meter
        {
            internal readonly Grid Row = new Grid { Height = 16 };
            private readonly TextBlock window, amount;
            private readonly Border track, fill;
            private readonly System.Windows.Media.Brush normal, low, critical;
            private double remaining;

            internal Meter(bool light)
            {
                normal = ColorBrush(light ? "#087462" : "#79DBBB");
                low = ColorBrush(light ? "#8F5100" : "#F4C278");
                critical = ColorBrush(light ? "#B72D40" : "#FF9AA7");

                Row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(29) });
                Row.ColumnDefinitions.Add(new ColumnDefinition());
                Row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
                window = Label("", 10, light ? "#555555" : "#BDBDBD");
                amount = Label("", 10, light ? "#171717" : "#F2F2F2");
                amount.TextAlignment = TextAlignment.Right;
                amount.FontWeight = FontWeights.SemiBold;
                window.VerticalAlignment = amount.VerticalAlignment = VerticalAlignment.Center;
                Row.Children.Add(window);

                fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
                track = new Border {
                    Height = 5, CornerRadius = new CornerRadius(2), Child = fill,
                    Background = ColorBrush(light ? "#D5DDDA" : "#454B49"), VerticalAlignment = VerticalAlignment.Center
                };
                track.SizeChanged += delegate { SetFillWidth(); };
                Grid.SetColumn(track, 1);
                Row.Children.Add(track);
                Grid.SetColumn(amount, 2);
                Row.Children.Add(amount);
            }

            internal void Update(CodexQuota quota)
            {
                Row.Visibility = quota == null ? Visibility.Collapsed : Visibility.Visible;
                if (quota == null) return;
                remaining = quota.Remaining;
                window.Text = quota.Window;
                amount.Text = remaining.ToString("0.#", CultureInfo.CurrentCulture) + "%";
                fill.Background = remaining <= 10 ? critical : remaining <= 25 ? low : normal;
                SetFillWidth();
                string details = quota.Window + " — осталось " + amount.Text;
                if (quota.ResetAt.HasValue)
                    details += Environment.NewLine + "Сброс " + quota.ResetAt.Value.LocalDateTime.ToString("dd.MM в HH:mm");
                Row.ToolTip = details;
                System.Windows.Automation.AutomationProperties.SetName(Row, details);
            }

            private void SetFillWidth() { fill.Width = track.ActualWidth * remaining / 100; }
        }
    }
}
