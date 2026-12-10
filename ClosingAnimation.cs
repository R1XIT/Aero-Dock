using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AeroDock
{
    internal sealed class WindowCloseEvents : IDisposable
    {
        private delegate void EventCallback(IntPtr hook, uint type, IntPtr window, int objectId, int childId, uint thread, uint time);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, EventCallback callback, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        private readonly EventCallback callback;
        private readonly IntPtr hook;

        internal WindowCloseEvents(Dispatcher dispatcher, Action<IntPtr> closed)
        {
            const uint objectDestroy = 0x8001, objectShow = 0x8002, skipOwnProcess = 2;
            callback = delegate(IntPtr eventHook, uint type, IntPtr window, int objectId, int childId, uint thread, uint time) {
                if (window != IntPtr.Zero && objectId == 0 && childId == 0)
                    dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { closed(window); }));
            };
            hook = SetWinEventHook(objectDestroy, objectShow, IntPtr.Zero, callback, 0, 0, skipOwnProcess);
        }

        public void Dispose()
        {
            if (hook != IntPtr.Zero) UnhookWinEvent(hook);
        }
    }

    internal sealed partial class Surface
    {
        private WindowCloseEvents windowEvents;
        private readonly Dictionary<IntPtr, Point> closingOrigins = new Dictionary<IntPtr, Point>();

        private void TrackActiveWindow()
        {
            IntPtr active = Desktop.GetForegroundWindow();
            if (running.ContainsKey(active)) RememberWindow(active);
        }

        private void RememberWindow(IntPtr handle)
        {
            Point center;
            if (Desktop.TryReadWindowCenter(handle, out center)) closingOrigins[handle] = center;
        }

        private void OnApplicationClosed(IntPtr handle)
        {
            Button button;
            if (running.TryGetValue(handle, out button) && !Desktop.WindowExists(handle))
            {
                AnimateClosingWindow(handle, ClosingTarget(handle, button));
                RefreshWindows();
            }
        }

        private void AnimateClosingWindow(IntPtr handle, Button target)
        {
            Point origin;
            if (!closingOrigins.TryGetValue(handle, out origin)) return;
            closingOrigins.Remove(handle);
            if (Desktop.WindowExists(handle) || appBar == null || !settings.Motion ||
                !SystemParameters.ClientAreaAnimation || !target.IsLoaded) return;

            SetDockHidden(false);
            lastDockInteraction = DateTime.UtcNow;
            var dpi = PresentationSource.FromVisual(dock).CompositionTarget.TransformFromDevice;
            Point destination = dpi.Transform(target.PointToScreen(new Point(target.ActualWidth / 2, target.ActualHeight / 2)));
            var slide = ((FrameworkElement)dock.Content).RenderTransform as TranslateTransform;
            if (slide != null) destination.Y -= slide.Y;
            origin = dpi.Transform(origin);
            var monitor = new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
            // The replacement panel covers the primary monitor.
            if (origin.X < 0 || origin.X >= monitor.Right || origin.Y < 0 || origin.Y >= monitor.Bottom) return;
            const double size = 58;
            Rect bounds = ClosingAnimationBounds(origin, destination, size, monitor);

            var preview = Floating();
            preview.Title = "Aero Dock — Закрытие окна";
            preview.ShowActivated = false;
            preview.SourceInitialized += delegate { Desktop.MakeAnimationClickThrough(new WindowInteropHelper(preview).Handle); };
            preview.IsHitTestVisible = false;
            preview.Focusable = false;
            preview.SizeToContent = SizeToContent.Manual;
            preview.Left = bounds.Left;
            preview.Top = bounds.Top;
            preview.Width = bounds.Width;
            preview.Height = bounds.Height;
            preview.Owner = dock;

            var content = (StackPanel)target.Content;
            var sourceIcon = content.Children[0] as Image;
            var icon = sourceIcon == null
                ? (FrameworkElement)new TextBlock { Text = "\uE737", FontFamily = new FontFamily("Segoe MDL2 Assets"),
                    FontSize = 23, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center }
                : new Image { Source = sourceIcon.Source, Width = 27, Height = 27 };

            var badge = new Border {
                Width = size, Height = size, CornerRadius = new CornerRadius(14),
                Background = BrushOf(settings.Light ? "#EAEDEDED" : "#E6323232"),
                BorderBrush = BrushOf("#70BDBDBD"), BorderThickness = new Thickness(1),
                RenderTransformOrigin = new Point(0.5, 0.5), Child = icon
            };
            var transforms = new TransformGroup();
            var scale = new ScaleTransform();
            var move = new TranslateTransform();
            transforms.Children.Add(scale);
            transforms.Children.Add(move);
            badge.RenderTransform = transforms;
            var canvas = new Canvas { IsHitTestVisible = false };
            Canvas.SetLeft(badge, origin.X - bounds.Left - size / 2);
            Canvas.SetTop(badge, origin.Y - bounds.Top - size / 2);
            canvas.Children.Add(badge);
            preview.Content = canvas;
            preview.Show();

            var duration = TimeSpan.FromMilliseconds(250);
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(destination.X - origin.X, duration) { EasingFunction = ease });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(destination.Y - origin.Y, duration) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.32, duration) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.32, duration) { EasingFunction = ease });
            var fade = new DoubleAnimation(1, 0, duration) { EasingFunction = ease };
            fade.Completed += delegate { if (preview.IsLoaded) preview.Close(); };
            badge.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        internal static Rect ClosingAnimationBounds(Point origin, Point destination, double size, Rect monitor)
        {
            // The badge only shrinks along the path. Include a gutter for antialiasing.
            double gutter = size / 2 + 2;
            var path = new Rect(origin, destination);
            var bounds = new Rect(new Point(Math.Floor(path.Left - gutter), Math.Floor(path.Top - gutter)),
                new Point(Math.Ceiling(path.Right + gutter), Math.Ceiling(path.Bottom + gutter)));
            bounds.Intersect(monitor);
            return bounds;
        }
    }
}
