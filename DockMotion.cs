using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AeroDock
{
    internal enum DockHoverStyle { Classic, MacOS }

    internal sealed class DockIconLift
    {
        private readonly Button button;
        private readonly ScaleTransform scale;
        private readonly AdornerLayer layer;
        private ScrollContentPresenter viewport;
        private FrameworkElement original;
        private LiftedIcon adorner;
        private double originalOpacity;

        private DockIconLift(Button button, ScaleTransform scale, AdornerLayer layer)
        {
            this.button = button;
            this.scale = scale;
            this.layer = layer;
            scale.Changed += Update;
            button.Unloaded += delegate { Hide(); viewport = null; };
        }

        internal static void Track(Button button, ScaleTransform scale, AdornerLayer layer)
        {
            new DockIconLift(button, scale, layer);
        }

        private void Update(object sender, EventArgs e)
        {
            if (scale.ScaleX < 1.002 || !button.IsLoaded || !button.IsVisible || !IsInViewport())
            {
                Hide();
                return;
            }

            var slot = (StackPanel)button.Content;
            var icon = (FrameworkElement)slot.Children[0];
            if (icon == original || icon.ActualWidth <= 0 || icon.ActualHeight <= 0) return;
            Hide();
            original = icon;
            originalOpacity = icon.Opacity;
            adorner = new LiftedIcon(slot, icon, button);
            layer.Add(adorner);
            icon.Opacity = 0;
            button.LayoutUpdated += Update;
        }

        private bool IsInViewport()
        {
            if (viewport == null)
            {
                for (DependencyObject parent = VisualTreeHelper.GetParent(button); parent != null; parent = VisualTreeHelper.GetParent(parent))
                {
                    viewport = parent as ScrollContentPresenter;
                    if (viewport != null) break;
                }
            }
            if (viewport == null || button.IsMouseOver) return true;
            // WPF's IsVisible stays true for items scrolled out of the viewport.
            double x = button.TranslatePoint(new Point(button.ActualWidth / 2, 0), viewport).X;
            return x >= 0 && x < viewport.ActualWidth;
        }

        private void Hide()
        {
            if (adorner == null) return;
            button.LayoutUpdated -= Update;
            layer.Remove(adorner);
            original.Opacity = originalOpacity;
            original = null;
            adorner = null;
        }

        private sealed class LiftedIcon : Adorner
        {
            private readonly FrameworkElement source, mirror;

            internal LiftedIcon(FrameworkElement slot, FrameworkElement source, Button button) : base(slot)
            {
                this.source = source;
                IsHitTestVisible = false;
                ClipToBounds = false;
                var image = source as Image;
                if (image != null)
                {
                    mirror = new Image { Source = image.Source, Stretch = image.Stretch, StretchDirection = image.StretchDirection };
                    RenderOptions.SetBitmapScalingMode(mirror, RenderOptions.GetBitmapScalingMode(image));
                }
                else
                {
                    var glyph = (TextBlock)source;
                    mirror = new TextBlock { Text = glyph.Text, Foreground = glyph.Foreground, FontFamily = glyph.FontFamily,
                        FontSize = glyph.FontSize, FontWeight = glyph.FontWeight, TextAlignment = glyph.TextAlignment };
                }
                mirror.SnapsToDevicePixels = source.SnapsToDevicePixels;
                // Match the source layout size before measuring. Otherwise WPF can
                // retain the bitmap's natural size and install a layout clip on
                // the smaller arranged mirror (visible at its right/bottom edges).
                mirror.Width = source.ActualWidth;
                mirror.Height = source.ActualHeight;
                mirror.HorizontalAlignment = HorizontalAlignment.Left;
                mirror.VerticalAlignment = VerticalAlignment.Top;
                mirror.RenderTransform = source.RenderTransform;
                mirror.RenderTransformOrigin = source.RenderTransformOrigin;
                mirror.SetBinding(OpacityProperty, new Binding("Opacity") { Source = button });
                AddVisualChild(mirror);
            }

            protected override int VisualChildrenCount { get { return 1; } }
            protected override Geometry GetLayoutClip(Size layoutSlotSize) { return null; }
            protected override Visual GetVisualChild(int index) { return mirror; }

            protected override Size MeasureOverride(Size constraint)
            {
                mirror.Measure(source.RenderSize);
                return base.MeasureOverride(constraint);
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                mirror.Arrange(new Rect((Point)VisualTreeHelper.GetOffset(source), source.RenderSize));
                return finalSize;
            }
        }
    }

    internal static class InterfaceMotion
    {
        internal static DoubleAnimation To(double target, int milliseconds)
        {
            return new DoubleAnimation(target, TimeSpan.FromMilliseconds(milliseconds)) {
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut }
            };
        }

        internal static void Enter(FrameworkElement element)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            var slide = new TranslateTransform();
            element.RenderTransform = slide;
            var fade = To(1, 200);
            fade.From = 0;
            var rise = To(0, 230);
            rise.From = 8;
            element.BeginAnimation(UIElement.OpacityProperty, fade);
            slide.BeginAnimation(TranslateTransform.YProperty, rise);
        }
    }

    internal sealed class DockMagnifier
    {
        private readonly FrameworkElement row;
        private readonly Dictionary<Button, TransformGroup> icons = new Dictionary<Button, TransformGroup>();
        private readonly Stopwatch frameTime = new Stopwatch();
        private bool moving;

        internal DockMagnifier(FrameworkElement row)
        {
            this.row = row;
            row.MouseMove += delegate { Wake(); };
            row.MouseLeave += delegate { Wake(); };
            row.Unloaded += delegate { Stop(); };
        }

        internal void Add(Button button, TransformGroup icon) { icons.Add(button, icon); }
        internal void Remove(Button button) { icons.Remove(button); }

        private void Wake()
        {
            if (moving || !SystemParameters.ClientAreaAnimation) return;
            moving = true;
            frameTime.Restart();
            CompositionTarget.Rendering += Step;
        }

        private void Stop()
        {
            if (!moving) return;
            moving = false;
            CompositionTarget.Rendering -= Step;
        }

        internal static double Influence(double distance)
        {
            const double radius = 92;
            double proximity = Math.Max(0, 1 - Math.Abs(distance) / radius);
            return proximity * proximity * (3 - 2 * proximity);
        }

        private void Step(object sender, EventArgs e)
        {
            Point pointer = System.Windows.Input.Mouse.GetPosition(row);
            double elapsed = frameTime.Elapsed.TotalSeconds;
            if (elapsed < 0.001) return;
            frameTime.Restart();
            double blend = 1 - Math.Exp(-Math.Min(elapsed, 0.05) * 22);
            bool overIcons = false;
            foreach (Button button in icons.Keys)
                overIcons |= button.IsMouseOver;

            bool unsettled = false;
            foreach (var icon in icons)
            {
                Button button = icon.Key;
                var scale = (ScaleTransform)icon.Value.Children[0];
                var shift = (TranslateTransform)icon.Value.Children[1];
                double distance = button.IsVisible
                    ? button.TranslatePoint(new Point(button.ActualWidth / 2, 0), row).X - pointer.X : 0;
                double weight = overIcons && button.IsVisible ? Influence(distance) : 0;
                double nextScale = Approach(scale.ScaleX, 1 + 0.59 * weight, blend, ref unsettled);
                scale.ScaleX = scale.ScaleY = nextScale;
                shift.X = Approach(shift.X, distance * 0.20 * weight, blend, ref unsettled);
                shift.Y = Approach(shift.Y, -13 * weight, blend, ref unsettled);
            }
            if (!unsettled) Stop();
        }

        private static double Approach(double current, double target, double blend, ref bool unsettled)
        {
            if (Math.Abs(current - target) < 0.008) return target;
            unsettled = true;
            return current + (target - current) * blend;
        }
    }
}
