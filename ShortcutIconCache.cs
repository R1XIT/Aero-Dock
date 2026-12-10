using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AeroDock
{
    internal sealed class ShortcutIconCache
    {
        private sealed class Entry
        {
            internal string Target;
            internal BitmapSource Image;
            internal long Bytes;
        }

        private readonly Dictionary<string, LinkedListNode<Entry>> entries =
            new Dictionary<string, LinkedListNode<Entry>>(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<Entry> lastUsed = new LinkedList<Entry>();
        private readonly int maxEntries;
        private readonly long maxBytes;
        private long bytes;

        internal ShortcutIconCache(int maxEntries, long maxBytes)
        {
            this.maxEntries = maxEntries;
            this.maxBytes = maxBytes;
        }

        internal ImageSource Find(string target)
        {
            lock (entries)
            {
                LinkedListNode<Entry> node;
                if (!entries.TryGetValue(target, out node)) return null;
                lastUsed.Remove(node);
                lastUsed.AddFirst(node);
                return node.Value.Image;
            }
        }

        internal void Store(string target, ImageSource image)
        {
            var bitmap = image as BitmapSource;
            if (bitmap == null) return;
            // WPF can promote decoded icons to 32-bit surfaces during composition.
            long size = (long)bitmap.PixelWidth * bitmap.PixelHeight * Math.Max(32, bitmap.Format.BitsPerPixel) / 8;
            if (maxEntries == 0 || size > maxBytes) return;

            lock (entries)
            {
                LinkedListNode<Entry> old;
                if (entries.TryGetValue(target, out old)) Remove(old);
                while (entries.Count >= maxEntries || bytes + size > maxBytes) Remove(lastUsed.Last);
                entries.Add(target, lastUsed.AddFirst(new Entry { Target = target, Image = bitmap, Bytes = size }));
                bytes += size;
            }
        }

        private void Remove(LinkedListNode<Entry> node)
        {
            entries.Remove(node.Value.Target);
            lastUsed.Remove(node);
            bytes -= node.Value.Bytes;
        }
    }
}
