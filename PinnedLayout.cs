using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AeroDock
{
    internal sealed class PinFolder
    {
        internal string Name;
        internal string[] Items = new string[0];
    }

    internal sealed partial class Settings
    {
        internal Dictionary<string, PinFolder> Folders = new Dictionary<string, PinFolder>();
        internal HashSet<string> SmallTiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal HashSet<string> LargeTiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static string Encode(string value) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(value)); }
        private static string Decode(string value) { return Encoding.UTF8.GetString(Convert.FromBase64String(value)); }
    }

    internal sealed class TilePlacement
    {
        private readonly Canvas canvas;
        private readonly int columns;
        private readonly HashSet<int> occupied = new HashSet<int>();
        private double origin, bottom;
        internal readonly double Cell;

        internal TilePlacement(Canvas canvas, double width)
        {
            this.canvas = canvas;
            columns = width < 360 ? 6 : 8;
            Cell = width / columns;
        }

        internal void Heading(string label, Brush ink)
        {
            double top = bottom == 0 ? 0 : bottom + 12;
            var text = new TextBlock { Text = label, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = ink };
            Canvas.SetLeft(text, 3);
            Canvas.SetTop(text, top);
            canvas.Children.Add(text);
            origin = top + 28;
            occupied.Clear();
        }

        internal void Add(Button tile, int size)
        {
            int row = 0, column = 0;
            bool placed = false;
            while (!placed)
            {
                for (column = 0; column <= columns - size; column++)
                {
                    bool free = true;
                    for (int y = 0; y < size; y++)
                        for (int x = 0; x < size; x++)
                            if (occupied.Contains((row + y) * columns + column + x)) free = false;
                    if (!free) continue;
                    placed = true;
                    break;
                }
                if (!placed) row++;
            }
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    occupied.Add((row + y) * columns + column + x);
            Canvas.SetLeft(tile, column * Cell);
            Canvas.SetTop(tile, origin + row * Cell);
            canvas.Children.Add(tile);
            bottom = Math.Max(bottom, origin + (row + size) * Cell);
        }

        internal void Finish() { canvas.Height = bottom; }
    }

    internal sealed partial class Surface
    {
        private bool editingLayout;
        private const string TileDragFormat = "AeroDock.PinnedTile";

        private MenuItem TileSizeCommand(string target, string label, int cells, Action render)
        {
            var command = new MenuItem { Header = label };
            command.Click += delegate {
                var next = Settings.Load();
                next.SmallTiles.Remove(target);
                next.LargeTiles.Remove(target);
                if (cells == 1) next.SmallTiles.Add(target);
                if (cells == 4) next.LargeTiles.Add(target);
                if (SavePins(next) && menu != null)
                    render();
            };
            return command;
        }

        private LaunchItem PinnedItem(string target)
        {
            PinFolder folder;
            return settings.Folders.TryGetValue(target, out folder)
                ? new LaunchItem(folder.Name, target, "\uE8B7")
                : LaunchItem.FromTarget(target);
        }

        private static string AlphabetLetter(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "#";
            char first = name.TrimStart()[0];
            return char.IsLetter(first) ? char.ToUpper(first, System.Globalization.CultureInfo.CurrentCulture).ToString() : "#";
        }

        private void ChooseFolder(string target, Action render, string renameKey = null)
        {
            editingLayout = true;
            var dialog = new Window {
                Title = renameKey != null ? "Переименовать папку" : target == null ? "Новая папка" : "Переместить в папку",
                Owner = menu, Width = 350, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = BrushOf(settings.Light ? "#FFF5F5F5" : "#FF292929"), Foreground = Ink,
                FontFamily = new FontFamily("Segoe UI")
            };
            var form = new StackPanel { Margin = new Thickness(20) };
            var choose = new ComboBox { Margin = new Thickness(0, 0, 0, 12) };
            choose.Items.Add(new ComboBoxItem { Content = "Создать новую папку", Tag = "" });
            foreach (var folder in settings.Folders)
                choose.Items.Add(new ComboBoxItem { Content = folder.Value.Name, Tag = folder.Key });
            choose.SelectedIndex = 0;
            if (target != null) form.Children.Add(choose);
            var name = new TextBox { Text = renameKey == null ? "Новая папка" : settings.Folders[renameKey].Name, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 16) };
            form.Children.Add(name);
            choose.SelectionChanged += delegate { name.IsEnabled = choose.SelectedIndex == 0; };
            var save = ActionButton.Create(renameKey != null ? "Сохранить" : target == null ? "Создать" : "Переместить", settings.Light);
            save.HorizontalAlignment = HorizontalAlignment.Right;
            save.IsDefault = true;
            dialog.ContentRendered += delegate { name.Focus(); name.SelectAll(); };
            save.Click += delegate {
                string key = (string)((ComboBoxItem)choose.SelectedItem).Tag;
                var next = Settings.Load();
                if (renameKey != null)
                {
                    PinFolder folder;
                    if (string.IsNullOrWhiteSpace(name.Text) || !next.Folders.TryGetValue(renameKey, out folder)) return;
                    folder.Name = name.Text.Trim();
                    if (SavePins(next)) dialog.DialogResult = true;
                    return;
                }
                if (key.Length == 0)
                {
                    if (string.IsNullOrWhiteSpace(name.Text)) { name.Focus(); return; }
                    key = "folder:" + Guid.NewGuid().ToString("N");
                    next.Folders.Add(key, new PinFolder { Name = name.Text.Trim() });
                    next.Pins = next.Pins.Concat(new[] { key }).ToArray();
                }
                if (target != null)
                {
                    foreach (var folder in next.Folders.Values)
                        folder.Items = folder.Items.Where(item => item != target).ToArray();
                    next.Folders[key].Items = next.Folders[key].Items.Concat(new[] { target }).ToArray();
                    next.Pins = next.Pins.Where(item => item != target).ToArray();
                }
                if (SavePins(next)) dialog.DialogResult = true;
            };
            form.Children.Add(save);
            dialog.Content = form;
            try { dialog.ShowDialog(); }
            finally { editingLayout = false; }
            if (menu != null) { menu.Activate(); render(); }
        }

        private void RemoveStartFolder(string key, Action render)
        {
            var next = Settings.Load();
            PinFolder folder;
            if (!next.Folders.TryGetValue(key, out folder)) return;
            next.Pins = next.Pins.SelectMany(item => item == key ? folder.Items : new[] { item })
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            next.Folders.Remove(key);
            next.SmallTiles.Remove(key);
            next.LargeTiles.Remove(key);
            if (SavePins(next)) render();
        }

        private void RememberStartLaunch(string target)
        {
            var next = Settings.Load();
            if (next.Recent.Length > 0 && string.Equals(next.Recent[0], target, StringComparison.OrdinalIgnoreCase)) return;
            next.Recent = new[] { target }.Concat(next.Recent)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToArray();
            SavePins(next);
        }

        private void ConfigureTileDrag(Button tile, string target, string folderView, Action render)
        {
            Point origin = new Point();
            tile.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { origin = e.GetPosition(tile); };
            tile.MouseMove += delegate(object sender, MouseEventArgs e) {
                if (!tile.AllowDrop || e.LeftButton != MouseButtonState.Pressed) return;
                Vector distance = e.GetPosition(tile) - origin;
                if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                DragDrop.DoDragDrop(tile, new DataObject(TileDragFormat, target), DragDropEffects.Move);
            };
            tile.DragOver += delegate(object sender, DragEventArgs e) {
                e.Effects = e.Data.GetDataPresent(TileDragFormat) ? DragDropEffects.Move : DragDropEffects.None;
                e.Handled = true;
            };
            tile.Drop += delegate(object sender, DragEventArgs e) {
                if (!e.Data.GetDataPresent(TileDragFormat)) return;
                string source = (string)e.Data.GetData(TileDragFormat);
                if (source == target) return;
                var next = Settings.Load();
                string[] entries = folderView == null ? next.Pins : next.Folders[folderView].Items;
                if (!entries.Contains(source) || !entries.Contains(target)) return;
                var reordered = entries.Where(item => item != source).ToList();
                reordered.Insert(reordered.IndexOf(target), source);
                if (folderView == null) next.Pins = reordered.ToArray();
                else next.Folders[folderView].Items = reordered.ToArray();
                if (SavePins(next)) render();
                e.Handled = true;
            };
        }
    }
}
