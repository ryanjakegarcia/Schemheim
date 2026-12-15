using System;
using System.Collections.Generic;

namespace PlanBuild.Client
{
    // Which list item each of a fixed number of pooled rows shows, for a list scrolled vertically.
    // Items are RowHeight tall and start Header below the top of the content. Slot s always shows an
    // item i with i % Size == s, so scrolling by one row rebinds one slot, not all of them.
    // No Unity types, so it is tested headless.
    internal sealed class RowPool
    {
        public const int NoItem = -1;
        // Tolerance for scroll positions that land on a row boundary give or take float rounding.
        private const float Epsilon = 1e-3f;
        private readonly int[] items;
        private readonly List<int> changed = new List<int>();
        private bool dirty = true;

        public int Size => items.Length;
        public int Overscan { get; }
        public float RowHeight { get; }
        public int Count { get; private set; }
        public float Header { get; private set; }
        // The items on screen after the last Layout, first inclusive, last exclusive.
        public int FirstVisible { get; private set; }
        public int EndVisible { get; private set; }

        public RowPool(int size, float rowHeight, int overscan)
        {
            if (size < 1) throw new ArgumentOutOfRangeException(nameof(size));
            if (!(rowHeight > 0)) throw new ArgumentOutOfRangeException(nameof(rowHeight));
            if (overscan < 0) throw new ArgumentOutOfRangeException(nameof(overscan));
            items = new int[size];
            for (int i = 0; i < size; i++) items[i] = NoItem;
            RowHeight = rowHeight;
            Overscan = overscan;
        }

        // The list changed (filtered, sorted, rebuilt): every slot is reported by the next Layout,
        // since the same index may now be a different item.
        public void Reset(int count, float header)
        {
            Count = Math.Max(0, count);
            Header = header;
            dirty = true;
        }

        public int ItemAt(int slot) => items[slot];

        public float SlotTop(int slot) => items[slot] == NoItem ? Header : ItemTop(items[slot]);

        public float ItemTop(int item) => Header + item * RowHeight;

        // The scroll content's height, matching the list built row by row: room for the "No blueprints"
        // message when empty, 4 px below the last row and never under 100 px.
        public float ContentHeight => Math.Max(100, Header + Math.Max(Count * RowHeight, 94) + 4);

        public bool Visible(int item) => item >= FirstVisible && item < EndVisible;

        // Maps slots to items for a viewport whose top is `top` px below the content's top. Returns
        // the slots whose item changed since the last call (or all of them after Reset), in slot order;
        // the list is reused by the next call.
        public IReadOnlyList<int> Layout(float top, float height)
        {
            changed.Clear();
            if (float.IsNaN(top) || float.IsInfinity(top)) top = 0;
            if (float.IsNaN(height) || height < 0 || float.IsInfinity(height)) height = 0;
            top = Math.Max(0, top);
            int first = Clamp(FloorRow(top - Header), 0, Count);
            int end = Clamp(CeilRow(top + height - Header), first, Count);
            FirstVisible = first;
            EndVisible = end;
            int start = Clamp(first - Overscan, 0, Math.Max(0, Count - Size));
            int stop = Math.Min(Count, start + Size);
            for (int slot = 0; slot < Size; slot++)
            {
                // The one item in [start, start + Size) that falls on this slot.
                int item = start + Modulo(slot - start, Size);
                if (item >= stop) item = NoItem;
                if (dirty || items[slot] != item) changed.Add(slot);
                items[slot] = item;
            }
            dirty = false;
            return changed;
        }

        private int FloorRow(float offset) => ToInt(Math.Floor(offset / RowHeight + Epsilon));

        private int CeilRow(float offset) => ToInt(Math.Ceiling(offset / RowHeight - Epsilon));

        // A huge scroll position must not wrap around when cast.
        private static int ToInt(double value) => value >= int.MaxValue ? int.MaxValue : value <= int.MinValue ? int.MinValue : (int)value;

        private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;

        private static int Modulo(int value, int size) => ((value % size) + size) % size;
    }
}
