using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Calendar = System.Windows.Controls.Calendar;
using Path = System.IO.Path;

namespace AeroDock
{
    internal sealed class WidgetFace
    {
        private readonly Brush ink, muted, accent, tint;
        private readonly TextBlock caption, value;
        private readonly Line hourHand, minuteHand;
        private readonly Border[] weekCells = new Border[7];
        private readonly TextBlock[] weekDays = new TextBlock[7];
        private DateTime displayedDate;
        internal readonly FrameworkElement View;
        internal readonly DockWidgets Kind;

        internal WidgetFace(WidgetDefinition definition, bool light, DateTime date, Action open = null, Action<byte> media = null)
        {
            Kind = definition.Kind;
            if (Kind == DockWidgets.SystemClock)
            {
                value = Label("", 12, ColorOf(light ? "#FF252525" : "#FFF4F4F4"));
                value.TextAlignment = TextAlignment.Right;
                value.VerticalAlignment = VerticalAlignment.Center;
                value.Margin = new Thickness(4, 0, 5, 0);
                View = value;
                Update(date);
                return;
            }
            ink = ColorOf(light ? "#172333" : "#F2F5FB");
            muted = ColorOf(light ? "#445467" : "#BCC8D8");
            accent = ColorOf(light ? "#1659A4" : "#9FCEFF");
            tint = ColorOf(light ? "#D5E8FB" : "#264B73");
            caption = Label(definition.Name, 9, muted);
            value = Label("—", 12, ink, true);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(caption);
            text.Children.Add(value);
            FrameworkElement content = text;

            switch (Kind)
            {
                case DockWidgets.AnalogClock:
                    caption.Visibility = Visibility.Collapsed;
                    var dial = new Canvas { Width = 33, Height = 33, Margin = new Thickness(0, 0, 7, 0) };
                    dial.LayoutTransform = new ScaleTransform(0.78, 0.78);
                    dial.Children.Add(new Ellipse { Width = 33, Height = 33, Stroke = muted, StrokeThickness = 1 });
                    for (int i = 0; i < 12; i++)
                    {
                        double angle = i * Math.PI / 6;
                        var tick = new Ellipse { Width = 2, Height = 2, Fill = i % 3 == 0 ? ink : muted };
                        Canvas.SetLeft(tick, 15.5 + 13 * Math.Sin(angle));
                        Canvas.SetTop(tick, 15.5 - 13 * Math.Cos(angle));
                        dial.Children.Add(tick);
                    }
                    hourHand = Hand(ink, 2.2);
                    minuteHand = Hand(accent, 1.7);
                    dial.Children.Add(hourHand);
                    dial.Children.Add(minuteHand);
                    var analog = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
                    analog.Children.Add(dial);
                    analog.Children.Add(text);
                    content = analog;
                    break;
                case DockWidgets.DigitalClock:
                    caption.Visibility = Visibility.Collapsed;
                    value.FontSize = 17;
                    value.TextAlignment = TextAlignment.Center;
                    break;
                case DockWidgets.MiniTime:
                    caption.Visibility = Visibility.Collapsed;
                    value.FontSize = 11;
                    value.TextAlignment = TextAlignment.Center;
                    break;
                case DockWidgets.MiniDate:
                    caption.FontSize = 8.5;
                    caption.FontWeight = FontWeights.SemiBold;
                    caption.Foreground = accent;
                    caption.TextAlignment = TextAlignment.Center;
                    value.FontSize = 14;
                    value.TextAlignment = TextAlignment.Center;
                    break;
                case DockWidgets.Date:
                    value.FontSize = 14;
                    break;
                case DockWidgets.Week:
                    var week = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                    caption.HorizontalAlignment = HorizontalAlignment.Center;
                    text.Children.Remove(value);
                    text.Children.Add(week);
                    for (int i = 0; i < weekCells.Length; i++)
                    {
                        weekDays[i] = Label("", 10, ink, true);
                        weekDays[i].TextAlignment = TextAlignment.Center;
                        weekCells[i] = new Border {
                            Width = 19, Margin = new Thickness(1, 1, 1, 0), Padding = new Thickness(0, 1, 0, 1),
                            CornerRadius = new CornerRadius(5), Child = weekDays[i]
                        };
                        week.Children.Add(weekCells[i]);
                    }
                    break;
                case DockWidgets.Music:
                    var controls = new StackPanel {
                        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    controls.Children.Add(MediaButton("\uE892", "Предыдущий трек", 0xB1, media));
                    controls.Children.Add(MediaButton("\uE768", "Воспроизвести или поставить на паузу", 0xB3, media));
                    controls.Children.Add(MediaButton("\uE893", "Следующий трек", 0xB0, media));
                    content = controls;
                    break;
                case DockWidgets.Notes:
                    caption.Foreground = ColorOf(light ? "#805015" : "#F6D99A");
                    value.Text = open == null ? "Купить кофе" : "Открыть заметку";
                    break;
                case DockWidgets.RecycleBin:
                    content = new TextBlock {
                        Text = "\uE74D", Foreground = accent, FontFamily = new FontFamily("Segoe MDL2 Assets"),
                        FontSize = 19, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
                    };
                    break;
            }

            var frame = Frame(content, definition.Width, light, definition.Height);
            if (open == null)
            {
                View = frame;
            }
            else
            {
                var button = new Button {
                    Content = frame, Template = BareButton(), Cursor = Cursors.Hand, ToolTip = definition.Name
                };
                System.Windows.Automation.AutomationProperties.SetName(button, definition.Name);
                button.Click += delegate { open(); };
                View = button;
            }
            Update(date);
        }

        internal void SetText(string text)
        {
            if (value.Text != text) value.Text = text;
        }

        internal void Update(DateTime date)
        {
            var culture = CultureInfo.CurrentCulture;
            switch (Kind)
            {
                case DockWidgets.DigitalClock:
                    SetText(date.ToString("HH:mm:ss", culture));
                    break;
                case DockWidgets.MiniTime:
                    SetText(date.ToString("HH:mm", culture));
                    break;
                case DockWidgets.MiniDate:
                    if (displayedDate == date.Date) return;
                    caption.Text = date.ToString("MMM", culture).TrimEnd('.');
                    SetText(date.ToString("dd", culture));
                    break;
                case DockWidgets.SystemClock:
                    SetText(date.ToString("HH:mm" + Environment.NewLine + "dd.MM.yyyy", culture));
                    break;
                case DockWidgets.AnalogClock:
                    SetText(date.ToString("HH:mm", culture));
                    PointHand(hourHand, (date.Hour + date.Minute / 60.0) / 12, 8);
                    PointHand(minuteHand, (date.Minute + date.Second / 60.0) / 60, 11);
                    break;
                case DockWidgets.Date:
                    if (displayedDate == date.Date) return;
                    caption.Text = date.ToString("dddd", culture);
                    SetText(date.ToString("d MMMM", culture));
                    break;
                case DockWidgets.Week:
                    if (displayedDate == date.Date) return;
                    caption.Text = date.ToString("MMMM yyyy", culture);
                    int daysSinceStart = (7 + (int)date.DayOfWeek - (int)culture.DateTimeFormat.FirstDayOfWeek) % 7;
                    DateTime first = date.Date.AddDays(-daysSinceStart);
                    for (int i = 0; i < weekCells.Length; i++)
                    {
                        weekDays[i].Text = first.AddDays(i).ToString("dd", culture);
                        weekDays[i].Foreground = i == daysSinceStart ? accent : ink;
                        weekCells[i].Background = i == daysSinceStart ? tint : Brushes.Transparent;
                        weekCells[i].ToolTip = first.AddDays(i).ToString("D", culture);
                    }
                    break;
            }
            displayedDate = date.Date;
        }

        internal static Border Frame(UIElement child, int width, bool light, int height = 36)
        {
            bool square = width == height;
            return new Border {
                Width = width, Height = height, CornerRadius = new CornerRadius(square ? 8 : 10), Margin = new Thickness(2),
                Padding = square ? new Thickness(2) : new Thickness(7, 1, 7, 1),
                Background = ColorOf(light ? "#F7FAFE" : "#232C39"),
                BorderBrush = ColorOf(light ? "#CAD7E7" : "#465368"), BorderThickness = new Thickness(1), Child = child
            };
        }

        private Button MediaButton(string glyph, string title, byte key, Action<byte> media)
        {
            var button = new Button {
                Content = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11 },
                Width = 24, Height = 26, Template = BareButton(), Foreground = ink, Cursor = Cursors.Hand,
                ToolTip = title, Focusable = media != null
            };
            System.Windows.Automation.AutomationProperties.SetName(button, title);
            if (media != null) button.Click += delegate { media(key); };
            return button;
        }

        private static ControlTemplate BareButton()
        {
            var plate = new FrameworkElementFactory(typeof(Border), "Hit");
            plate.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            plate.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            plate.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            plate.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            plate.AppendChild(content);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = plate };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, ColorOf("#849AB4"), "Hit"));
            template.Triggers.Add(hover);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, ColorOf("#408DEC"), "Hit"));
            template.Triggers.Add(focus);
            var pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.65, "Hit"));
            template.Triggers.Add(pressed);
            return template;
        }

        private static TextBlock Label(string text, double size, Brush color, bool bold = false)
        {
            return new TextBlock {
                Text = text, FontSize = size, Foreground = color, TextTrimming = TextTrimming.CharacterEllipsis,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
            };
        }

        private static Line Hand(Brush color, double width)
        {
            return new Line { X1 = 16.5, Y1 = 16.5, Stroke = color, StrokeThickness = width, StrokeEndLineCap = PenLineCap.Round };
        }

        private static void PointHand(Line hand, double turn, double length)
        {
            double angle = turn * 2 * Math.PI;
            hand.X2 = 16.5 + Math.Sin(angle) * length;
            hand.Y2 = 16.5 - Math.Cos(angle) * length;
        }

        internal static Brush ColorOf(string hex)
        {
            var brush = (Brush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return brush;
        }
    }

    internal sealed partial class Surface
    {
        private Window calendarWindow, notesWindow;

        [DllImport("user32.dll", EntryPoint = "keybd_event")]
        private static extern void SendMediaKey(byte key, byte scan, uint flags, UIntPtr extra);

        private static void ControlMusic(byte key)
        {
            const uint extendedKey = 1, keyUp = 2;
            SendMediaKey(key, 0, extendedKey, UIntPtr.Zero);
            SendMediaKey(key, 0, extendedKey | keyUp, UIntPtr.Zero);
        }

        private void OpenWidgetCalendar()
        {
            if (calendarWindow != null) { calendarWindow.Activate(); return; }
            var culture = CultureInfo.CurrentCulture;
            var calendar = new Calendar {
                SelectionMode = CalendarSelectionMode.SingleDate, SelectedDate = DateTime.Today,
                FirstDayOfWeek = culture.DateTimeFormat.FirstDayOfWeek,
                Language = System.Windows.Markup.XmlLanguage.GetLanguage(culture.IetfLanguageTag)
            };
            calendar.LayoutTransform = new ScaleTransform(1.25, 1.25);
            calendarWindow = ShowWidgetWindow("Календарь", calendar, delegate { calendarWindow = null; });
        }

        private static string NotePath { get { return Path.Combine(Path.GetDirectoryName(Settings.Path), "note.txt"); } }

        private static string ReadNoteForPreview()
        {
            try { return File.Exists(NotePath) ? File.ReadAllText(NotePath) : ""; }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }

        private static string NoteSummary(string note)
        {
            string text = note.Trim();
            int newline = text.IndexOfAny(new[] { '\r', '\n' });
            if (newline >= 0) text = text.Substring(0, newline);
            return text.Length == 0 ? "Открыть заметку" : text;
        }

        private void OpenWidgetNotes()
        {
            if (notesWindow != null) { notesWindow.Activate(); return; }
            string path = NotePath;
            var editor = new TextBox {
                Foreground = WidgetFace.ColorOf(settings.Light ? "#172333" : "#F2F5FB"),
                Background = WidgetFace.ColorOf(settings.Light ? "#FFFFFF" : "#182131"),
                BorderBrush = WidgetFace.ColorOf(settings.Light ? "#CAD7E7" : "#465368"),
                Width = 292, Height = 166, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(9),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = 20000, FontSize = 14
            };
            System.Windows.Automation.AutomationProperties.SetName(editor, "Текст заметки");
            var feedback = new TextBlock { Foreground = Muted, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
            string saved = "";
            try { if (File.Exists(path)) saved = File.ReadAllText(path); }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Мини-блокнот");
                return;
            }
            editor.Text = saved;
            var save = ActionButton.Create("Сохранить заметку", settings.Light, primary: true);
            save.HorizontalAlignment = HorizontalAlignment.Right;
            save.Margin = new Thickness(0, 10, 0, 0);
            save.Click += delegate {
                string temporary = path + ".tmp";
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(temporary, editor.Text);
                    if (File.Exists(path)) File.Replace(temporary, path, null);
                    else File.Move(temporary, path);
                    saved = editor.Text;
                    SetWidgetValue(DockWidgets.Notes, NoteSummary(saved));
                    feedback.Text = "Заметка сохранена";
                }
                catch (Exception ex) { feedback.Text = ex.Message; }
            };
            editor.TextChanged += delegate { feedback.Text = ""; };
            var panel = new StackPanel();
            panel.Children.Add(editor);
            panel.Children.Add(feedback);
            panel.Children.Add(save);
            notesWindow = ShowWidgetWindow("Мини-блокнот", panel, delegate { notesWindow = null; });
            notesWindow.InputBindings.Add(new KeyBinding(ApplicationCommands.Save, Key.S, ModifierKeys.Control));
            notesWindow.CommandBindings.Add(new CommandBinding(ApplicationCommands.Save,
                delegate { save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }));
            notesWindow.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                if (editor.Text == saved) return;
                e.Cancel = MessageBox.Show(notesWindow, "Закрыть заметку без сохранения?", "Мини-блокнот",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes;
            };
            editor.Focus();
        }

        private Window ShowWidgetWindow(string title, FrameworkElement content, Action closed)
        {
            var frame = new Border {
                Padding = new Thickness(16), Child = content,
                Background = WidgetFace.ColorOf(settings.Light ? "#F2F6FC" : "#252E3D")
            };
            var window = new Window {
                Title = title, Owner = dock, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.Manual,
                FontFamily = new FontFamily("Segoe UI"), Content = frame
            };
            window.Loaded += delegate {
                Rect area = SystemParameters.WorkArea;
                window.Left = Math.Max(area.Left, Math.Min(area.Right - window.ActualWidth,
                    dock.Left + (dock.ActualWidth - window.ActualWidth) / 2));
                window.Top = Math.Max(area.Top, dock.Top - window.ActualHeight + 4);
                if (settings.Motion) InterfaceMotion.Enter(frame);
            };
            window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { e.Handled = true; window.Close(); }
            };
            window.Closed += delegate {
                popupCount = Math.Max(0, popupCount - 1);
                lastDockInteraction = DateTime.UtcNow;
                closed();
            };
            popupCount++;
            window.Show();
            return window;
        }
    }
}
