using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace AeroDock
{
    internal static class SettingsAppearance
    {
        internal static readonly Brush Background = WidgetFace.ColorOf("#EEF3F9");
        internal static readonly Brush Ink = WidgetFace.ColorOf("#172534");
        internal static readonly Brush Muted = WidgetFace.ColorOf("#506178");
        internal static readonly Brush Edge = WidgetFace.ColorOf("#D3DEE9");

        internal static TextBlock Label(string text, double size, bool strong = false)
        {
            return new TextBlock {
                Text = text, FontSize = size, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = strong ? Ink : Muted, TextWrapping = TextWrapping.Wrap
            };
        }

        internal static Border Card(UIElement content, Thickness padding)
        {
            return new Border {
                Background = Brushes.White, BorderBrush = Edge, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14), Padding = padding, Child = content
            };
        }

        internal static StackPanel Section(Panel parent, string title)
        {
            var group = new StackPanel();
            group.Children.Add(Label(title, 17, true));
            var card = Card(group, new Thickness(17, 13, 17, 16));
            card.Margin = new Thickness(0, 0, 0, 12);
            parent.Children.Add(card);
            return group;
        }

        internal static TabControl Tabs()
        {
            var tabs = new TabControl { BorderThickness = new Thickness(0), Background = Brushes.Transparent };
            const string ns = " xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
            tabs.Template = (ControlTemplate)XamlReader.Parse("<ControlTemplate" + ns + " TargetType='TabControl'>" +
                "<Grid KeyboardNavigation.TabNavigation='Local'><Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition/></Grid.RowDefinitions>" +
                "<TabPanel IsItemsHost='True' Background='Transparent' Margin='23,0,23,11' KeyboardNavigation.TabIndex='0'/>" +
                "<ContentPresenter x:Name='PART_SelectedContentHost' Grid.Row='1' ContentSource='SelectedContent' KeyboardNavigation.TabIndex='1'/>" +
                "</Grid></ControlTemplate>");
            var item = new Style(typeof(TabItem));
            item.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)XamlReader.Parse(
                "<ControlTemplate" + ns + " TargetType='TabItem'>" +
                "<Border x:Name='Pill' Background='Transparent' CornerRadius='9' BorderBrush='Transparent' BorderThickness='1' Padding='13,7' Margin='0,0,4,0'>" +
                "<ContentPresenter ContentSource='Header' RecognizesAccessKey='True'/>" +
                "</Border><ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Pill' Property='Background' Value='#DDE8F6'/></Trigger>" +
                "<Trigger Property='IsSelected' Value='True'><Setter TargetName='Pill' Property='Background' Value='#FFFFFF'/>" +
                "<Setter TargetName='Pill' Property='BorderBrush' Value='#C8D8E9'/><Setter Property='Foreground' Value='#124D90'/>" +
                "<Setter Property='FontWeight' Value='SemiBold'/></Trigger>" +
                "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Pill' Property='BorderBrush' Value='#3074BA'/></Trigger>" +
                "</ControlTemplate.Triggers></ControlTemplate>")));
            item.Setters.Add(new Setter(Control.ForegroundProperty, Muted));
            tabs.Resources.Add(typeof(TabItem), item);
            return tabs;
        }

        internal static ScrollViewer Page(FrameworkElement content)
        {
            return new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(23, 0, 23, 10) };
        }

        private static ControlTemplate switchTemplate;

        internal static CheckBox Switch(string label, bool enabled)
        {
            if (switchTemplate == null)
            {
                string slide = SystemParameters.ClientAreaAnimation
                    ? "<Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='14' Duration='0:0:0.18'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.EnterActions>" +
                      "<Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='0' Duration='0:0:0.18'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.ExitActions>"
                    : "<Setter TargetName='Knob' Property='Margin' Value='17,0,0,0'/>";
                switchTemplate = (ControlTemplate)XamlReader.Parse(
                    "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'>" +
                    "<Border x:Name='Track' Width='34' Height='20' CornerRadius='10' Background='#A7B9CC' BorderBrush='Transparent' BorderThickness='1'>" +
                    "<Ellipse x:Name='Knob' Fill='White' Width='13' Height='13' Margin='3,0,0,0' HorizontalAlignment='Left'>" +
                    "<Ellipse.RenderTransform><TranslateTransform/></Ellipse.RenderTransform></Ellipse></Border>" +
                    "<ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'>" +
                    "<Setter TargetName='Track' Property='Background' Value='#185BA6'/>" + slide +
                    "</Trigger><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Track' Property='BorderBrush' Value='#5983AF'/></Trigger>" +
                    "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Track' Property='BorderBrush' Value='#143C67'/></Trigger>" +
                    "</ControlTemplate.Triggers></ControlTemplate>");
            }
            var toggle = new CheckBox {
                IsChecked = enabled, Template = switchTemplate, VerticalAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            System.Windows.Automation.AutomationProperties.SetName(toggle, label);
            return toggle;
        }
    }
}
