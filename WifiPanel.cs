using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AeroDock
{
    internal sealed partial class Surface
    {
        private WifiFlyout wifiFlyout;
        private bool wifiConnectionRunning;

        private sealed class WifiFlyout
        {
            internal Window Window;
            internal Button Anchor, Refresh;
            internal StackPanel Networks, Credentials;
            internal TextBlock Feedback, PasswordLabel;
            internal PasswordBox Password;
            internal WifiNetwork Selected;
            internal bool Loading;
        }

        private void ToggleWifi(Button anchor)
        {
            if (wifiFlyout != null) { CloseWifi(); return; }
            if (!anchor.IsLoaded) return;
            lastDockInteraction = DateTime.UtcNow;
            SetDockHidden(false);

            var flyout = new WifiFlyout { Window = Floating(), Anchor = anchor };
            flyout.Window.Owner = dock;
            flyout.Window.Title = "Wi-Fi";
            flyout.Window.MaxWidth = SystemParameters.WorkArea.Width;
            flyout.Window.MaxHeight = SystemParameters.WorkArea.Height;
            var panel = new StackPanel { Width = Math.Min(340, Math.Max(0, flyout.Window.MaxWidth - 26)) };

            var header = new DockPanel();
            flyout.Refresh = ActionButton.Create("Обновить", settings.Light);
            flyout.Refresh.Click += delegate { RefreshWifi(flyout, true); };
            DockPanel.SetDock(flyout.Refresh, Dock.Right);
            header.Children.Add(flyout.Refresh);
            var title = Text("Wi-Fi", 21, Ink);
            title.FontWeight = FontWeights.SemiBold;
            title.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(title);
            panel.Children.Add(header);

            flyout.Feedback = Text("", 13, Muted);
            flyout.Feedback.TextTrimming = TextTrimming.None;
            flyout.Feedback.TextWrapping = TextWrapping.Wrap;
            flyout.Feedback.Margin = new Thickness(0, 10, 0, 0);
            flyout.Feedback.Visibility = Visibility.Collapsed;
            panel.Children.Add(flyout.Feedback);

            flyout.Networks = new StackPanel();
            panel.Children.Add(new ScrollViewer {
                Content = flyout.Networks, Margin = new Thickness(0, 9, 0, 0),
                MaxHeight = Math.Min(290, Math.Max(60, SystemParameters.WorkArea.Height - 235)),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            });

            flyout.Credentials = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 9, 0, 0) };
            flyout.PasswordLabel = Text("", 13, Ink);
            flyout.PasswordLabel.Margin = new Thickness(0, 0, 0, 5);
            flyout.Credentials.Children.Add(flyout.PasswordLabel);
            var passwordRow = new DockPanel();
            var connect = ActionButton.Create("Подключиться", settings.Light, primary: true);
            connect.Margin = new Thickness(6, 0, 0, 0);
            connect.Click += delegate { SubmitWifiPassword(flyout); };
            DockPanel.SetDock(connect, Dock.Right);
            passwordRow.Children.Add(connect);
            flyout.Password = new PasswordBox {
                MaxLength = 64, MinHeight = 34, Padding = new Thickness(7),
                VerticalContentAlignment = VerticalAlignment.Center, FontSize = 14, Foreground = Ink,
                Background = BrushOf(settings.Light ? "#FFFFFF" : "#333333"),
                BorderBrush = BrushOf(settings.Light ? "#BFCADA" : "#676767")
            };
            AutomationProperties.SetLabeledBy(flyout.Password, flyout.PasswordLabel);
            flyout.Password.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                SubmitWifiPassword(flyout);
            };
            passwordRow.Children.Add(flyout.Password);
            flyout.Credentials.Children.Add(passwordRow);
            panel.Children.Add(flyout.Credentials);

            var settingsButton = ActionButton.Create("Параметры сети Windows", settings.Light);
            settingsButton.Margin = new Thickness(0, 10, 0, 0);
            settingsButton.Click += delegate {
                CloseWifi();
                Launch("ms-settings:network-wifi");
            };
            panel.Children.Add(settingsButton);

            var frame = Glass(panel, 15, false, neutral: true);
            flyout.Window.Content = frame;
            flyout.Window.Loaded += delegate {
                PositionWifi();
                if (settings.Motion) InterfaceMotion.Enter(frame);
            };
            flyout.Window.SizeChanged += delegate { PositionWifi(); };
            flyout.Window.Deactivated += delegate { CloseWifi(); };
            flyout.Window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                CloseWifi();
            };
            MouseButtonEventHandler closeOnDockClick = delegate {
                if (!anchor.IsMouseOver) CloseWifi();
            };
            dock.PreviewMouseDown += closeOnDockClick;
            flyout.Window.Closed += delegate {
                dock.PreviewMouseDown -= closeOnDockClick;
                if (wifiFlyout == flyout) wifiFlyout = null;
                flyout.Password.Clear();
                popupCount = Math.Max(0, popupCount - 1);
                lastDockInteraction = DateTime.UtcNow;
            };
            wifiFlyout = flyout;
            popupCount++;
            flyout.Window.Show();
            RefreshWifi(flyout, false);
        }

        private void CloseWifi()
        {
            var flyout = wifiFlyout;
            if (flyout == null) return;
            wifiFlyout = null;
            flyout.Window.Close();
        }

        private void PositionWifi()
        {
            var flyout = wifiFlyout;
            if (flyout == null || !flyout.Anchor.IsLoaded || !dock.IsLoaded) return;
            Rect area = SystemParameters.WorkArea;
            double middle = dock.Left + flyout.Anchor.TranslatePoint(new Point(flyout.Anchor.ActualWidth / 2, 0), dock).X;
            double plateTop = dockPlate != null && dockPlate.IsLoaded ? dock.Top + dockPlate.TranslatePoint(new Point(), dock).Y : dock.Top;
            flyout.Window.Left = Math.Max(area.Left, Math.Min(area.Right - flyout.Window.ActualWidth, middle - flyout.Window.ActualWidth / 2));
            flyout.Window.Top = Math.Max(area.Top, Math.Min(area.Bottom, plateTop) - flyout.Window.ActualHeight - DockPopupGap);
        }

        private async void RefreshWifi(WifiFlyout flyout, bool scan)
        {
            if (wifiFlyout != flyout || flyout.Loading) return;
            flyout.Loading = true;
            UpdateWifiControls(flyout);
            SetWifiFeedback(flyout, wifiConnectionRunning ? "Подключение к сети…" : "Поиск сетей Wi-Fi…");
            WifiSnapshot snapshot = await Task.Run(delegate { return NativeWifi.List(scan); });
            if (wifiFlyout != flyout) return;
            if (!wifiConnectionRunning) SetWifiFeedback(flyout, snapshot.Message);
            RenderWifiNetworks(flyout, snapshot);

            // Windows provides the cached list immediately. A scan fills an empty cache on first open.
            if (!scan && !wifiConnectionRunning && snapshot.Networks.Length == 0 && snapshot.CanScan)
            {
                SetWifiFeedback(flyout, "Поиск сетей Wi-Fi…");
                snapshot = await Task.Run(delegate { return NativeWifi.List(true); });
                if (wifiFlyout != flyout) return;
                if (!wifiConnectionRunning) SetWifiFeedback(flyout, snapshot.Message);
                RenderWifiNetworks(flyout, snapshot);
            }
            flyout.Loading = false;
            UpdateWifiControls(flyout);
        }

        private void RenderWifiNetworks(WifiFlyout flyout, WifiSnapshot snapshot)
        {
            flyout.Networks.Children.Clear();
            bool multipleAdapters = snapshot.Networks.Select(n => n.InterfaceId).Distinct().Skip(1).Any();
            foreach (WifiNetwork network in snapshot.Networks)
            {
                string state = network.Connected ? "Подключено" : !network.Connectable ? "Недоступно" :
                    network.Security ? "Защищённая сеть" : "Открытая сеть";
                if (multipleAdapters) state += " · " + network.Adapter;
                string signal = network.Signal + "%";
                var row = new DockPanel { LastChildFill = true };
                var strength = Text(signal, 12, Muted);
                strength.VerticalAlignment = VerticalAlignment.Center;
                strength.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(strength, Dock.Right);
                row.Children.Add(strength);
                var labels = new StackPanel();
                var name = Text(network.Name, 14, Ink);
                name.FontWeight = FontWeights.SemiBold;
                labels.Children.Add(name);
                labels.Children.Add(Text(state, 12, Muted));
                row.Children.Add(labels);

                var button = ActionButton.Create("", settings.Light);
                button.Content = row;
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.Margin = new Thickness(0, 0, 0, 4);
                button.ToolTip = network.Name;
                AutomationProperties.SetName(button, network.Name + ", " + state + ", сигнал " + signal);
                if (network.Connected) button.IsEnabled = false;
                else button.Click += delegate { SelectWifi(flyout, network); };
                flyout.Networks.Children.Add(button);
            }
        }

        private void SelectWifi(WifiFlyout flyout, WifiNetwork network)
        {
            flyout.Selected = null;
            flyout.Password.Clear();
            flyout.Credentials.Visibility = Visibility.Collapsed;
            SetWifiFeedback(flyout, null);
            if (!network.Supported)
            {
                SetWifiFeedback(flyout, network.Connectable ?
                    "Для этой сети откройте параметры Wi-Fi в Windows." : "Эта сеть сейчас недоступна для подключения.");
                return;
            }
            if (!network.NeedsPassword) { ConnectWifi(flyout, network, null); return; }
            flyout.Selected = network;
            flyout.PasswordLabel.Text = "Пароль для «" + network.Name + "»";
            flyout.Credentials.Visibility = Visibility.Visible;
            flyout.Password.Focus();
        }

        private void SubmitWifiPassword(WifiFlyout flyout)
        {
            if (flyout.Selected == null || wifiConnectionRunning) return;
            string password = flyout.Password.Password;
            if (!NativeWifi.IsPasswordValid(flyout.Selected, password))
            {
                SetWifiFeedback(flyout, flyout.Selected.Authentication == 9 ?
                    "Введите пароль из 8–63 символов ASCII." :
                    "Введите пароль из 8–63 символов ASCII или ключ из 64 шестнадцатеричных цифр.");
                flyout.Password.Focus();
                return;
            }
            flyout.Password.Clear();
            ConnectWifi(flyout, flyout.Selected, password);
        }

        private async void ConnectWifi(WifiFlyout flyout, WifiNetwork network, string password)
        {
            if (wifiFlyout != flyout || wifiConnectionRunning) return;
            wifiConnectionRunning = true;
            UpdateWifiControls(flyout);
            SetWifiFeedback(flyout, "Подключение к «" + network.Name + "»…");
            string message = await Task.Run(delegate {
                try { return NativeWifi.Connect(network, password); }
                finally { password = null; }
            });
            WifiSnapshot snapshot = await Task.Run(delegate { return NativeWifi.List(false); });
            if (snapshot.Networks.Any(n => n.Connected && n.InterfaceId == network.InterfaceId &&
                n.Security == network.Security && n.Ssid.SequenceEqual(network.Ssid) &&
                (network.Ssid.Length != 0 || n.Profile == network.Profile))) message = null;
            wifiConnectionRunning = false;
            var current = wifiFlyout;
            if (current == null) return;
            if (message == null)
            {
                current.Selected = null;
                current.Password.Clear();
                current.Credentials.Visibility = Visibility.Collapsed;
            }
            RenderWifiNetworks(current, snapshot);
            UpdateWifiControls(current);
            SetWifiFeedback(current, message ?? "Подключено к «" + network.Name + "»");
        }

        private void UpdateWifiControls(WifiFlyout flyout)
        {
            flyout.Refresh.IsEnabled = !flyout.Loading && !wifiConnectionRunning;
            flyout.Networks.IsEnabled = !flyout.Loading && !wifiConnectionRunning;
            flyout.Credentials.IsEnabled = !flyout.Loading && !wifiConnectionRunning;
        }

        private static void SetWifiFeedback(WifiFlyout flyout, string text)
        {
            flyout.Feedback.Text = text ?? "";
            flyout.Feedback.Visibility = String.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
