using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace AeroDock
{
    internal static class PopupMenu
    {
        private static readonly System.Collections.Generic.Dictionary<bool, Style> Themes =
            new System.Collections.Generic.Dictionary<bool, Style>();

        internal static ContextMenu Create(bool light)
        {
            Style style;
            if (!Themes.TryGetValue(light, out style))
            {
                style = BuildStyle(light);
                Themes.Add(light, style);
            }
            return new ContextMenu { Style = style };
        }

        private static Style BuildStyle(bool light)
        {
            string background = light ? "#F5F5F5" : "#292929";
            string ink = light ? "#202020" : "#F2F2F2";
            string hover = light ? "#E3E3E3" : "#424242";
            string outline = light ? "#C9C9C9" : "#595959";
            var menu = new Style(typeof(ContextMenu));
            menu.Setters.Add(new Setter(Control.BackgroundProperty, Brush(background)));
            menu.Setters.Add(new Setter(Control.ForegroundProperty, Brush(ink)));
            menu.Setters.Add(new Setter(Control.BorderBrushProperty, Brush(outline)));
            menu.Setters.Add(new Setter(Control.FontFamilyProperty, new FontFamily("Segoe UI")));
            menu.Setters.Add(new Setter(Control.FontSizeProperty, 13.0));
            menu.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 224.0));
            menu.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(5)));
            menu.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            menu.Setters.Add(new Setter(UIElement.SnapsToDevicePixelsProperty, true));
            menu.Setters.Add(new Setter(FrameworkElement.UseLayoutRoundingProperty, true));
            menu.Setters.Add(new Setter(ContextMenu.PlacementProperty, System.Windows.Controls.Primitives.PlacementMode.MousePoint));
            menu.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ContextMenu'>" +
                "<Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' " +
                "BorderThickness='1' CornerRadius='12' Padding='5'>" +
                "<StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></Border></ControlTemplate>")));
            var item = new Style(typeof(MenuItem));
            item.Setters.Add(new Setter(Control.ForegroundProperty, Brush(ink)));
            item.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 9, 12, 9)));
            item.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 36.0));
            item.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 1, 0, 1)));
            item.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='MenuItem'>" +
                "<Border x:Name='Item' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' CornerRadius='7' " +
                "Background='Transparent' Padding='{TemplateBinding Padding}'>" +
                "<ContentPresenter ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>" +
                "</Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'>" +
                "<Setter TargetName='Item' Property='Background' Value='" + hover + "'/>" +
                "</Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/>" +
                "</Trigger></ControlTemplate.Triggers></ControlTemplate>")));
            menu.Resources.Add(typeof(MenuItem), item);
            var separator = new Style(typeof(Separator));
            separator.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Separator'>" +
                "<Border Height='1' Margin='9,5' Background='" + outline + "'/></ControlTemplate>")));
            menu.Resources.Add(typeof(Separator), separator);
            return menu;
        }

        private static Brush Brush(string value)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(value);
            brush.Freeze();
            return brush;
        }
    }
}
