using System;
using System.Collections.Generic;
using UnityEngine;

namespace PlanBuild.Client
{
    // A top-down footprint of a blueprint, computed from piece positions only (no rendering).
    // Cells are row-major with row 0 at the lowest z (south) and column 0 at the lowest x (west),
    // the same order as Texture2D pixels. 0 is empty; 1 to 255 is the height of the highest piece
    // in the cell, scaled between the lowest and highest piece of the whole blueprint.
    internal sealed class BlueprintThumbnail
    {
        public const int DefaultSize = 48;
        public const int MinSize = 2;
        public const int MaxSize = 256;
        // Value of the lowest piece, so ground-level pieces stay visible against an empty cell.
        public const byte Lowest = 64;

        public int Size { get; }
        public byte[] Cells { get; }
        public int Occupied { get; private set; }
        // Metres per cell; 0 when there was nothing to draw or one spot only.
        public float MetresPerCell { get; private set; }

        private BlueprintThumbnail(int size)
        {
            Size = size;
            Cells = new byte[size * size];
        }

        public byte this[int column, int row] => Cells[row * Size + column];

        // Positions are world-style (x, y up, z); non-finite positions are skipped.
        public static BlueprintThumbnail From(IEnumerable<Vector3> positions, int size = DefaultSize)
        {
            size = Math.Max(MinSize, Math.Min(MaxSize, size));
            var thumbnail = new BlueprintThumbnail(size);
            var points = new List<Vector3>();
            if (positions != null)
                foreach (var point in positions)
                    if (Numbers.Finite(point.x) && Numbers.Finite(point.y) && Numbers.Finite(point.z)) points.Add(point);
            if (points.Count == 0) return thumbnail;

            // Doubles: extents of finite floats can overflow a float when subtracted.
            double minX = double.MaxValue, maxX = double.MinValue, minZ = double.MaxValue, maxZ = double.MinValue;
            double minY = double.MaxValue, maxY = double.MinValue;
            foreach (var point in points)
            {
                minX = Math.Min(minX, point.x); maxX = Math.Max(maxX, point.x);
                minZ = Math.Min(minZ, point.z); maxZ = Math.Max(maxZ, point.z);
                minY = Math.Min(minY, point.y); maxY = Math.Max(maxY, point.y);
            }
            double extent = Math.Max(maxX - minX, maxZ - minZ);
            // One scale for both axes keeps the aspect ratio; the longer side spans every cell.
            double scale = extent > 0 ? (size - 1) / extent : 0;
            thumbnail.MetresPerCell = extent > 0 ? (float)(extent / (size - 1)) : 0;
            // Centre the shorter side (and a single spot) in the grid.
            double offsetX = ((size - 1) - (maxX - minX) * scale) / 2;
            double offsetZ = ((size - 1) - (maxZ - minZ) * scale) / 2;
            double height = maxY - minY;
            foreach (var point in points)
            {
                int column = Clamp((int)Math.Round(offsetX + (point.x - minX) * scale), size);
                int row = Clamp((int)Math.Round(offsetZ + (point.z - minZ) * scale), size);
                double level = height > 0 ? (point.y - minY) / height : 1;
                byte value = (byte)Math.Round(Lowest + level * (255 - Lowest));
                int index = row * size + column;
                if (thumbnail.Cells[index] == 0) thumbnail.Occupied++;
                if (value > thumbnail.Cells[index]) thumbnail.Cells[index] = value;
            }
            return thumbnail;
        }

        private static int Clamp(int value, int size) => value < 0 ? 0 : value >= size ? size - 1 : value;
    }

    // Least recently used cache with a size cap; evicted values are handed to a callback
    // (the planner destroys thumbnail textures there).
    internal sealed class LruCache<TKey, TValue>
    {
        private readonly int capacity;
        private readonly Action<TKey, TValue> evicted;
        private readonly Dictionary<TKey, LinkedListNode<KeyValuePair<TKey, TValue>>> nodes;
        private readonly LinkedList<KeyValuePair<TKey, TValue>> order = new LinkedList<KeyValuePair<TKey, TValue>>();

        public LruCache(int capacity, Action<TKey, TValue> evicted = null, IEqualityComparer<TKey> comparer = null)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            this.capacity = capacity;
            this.evicted = evicted;
            nodes = new Dictionary<TKey, LinkedListNode<KeyValuePair<TKey, TValue>>>(comparer ?? EqualityComparer<TKey>.Default);
        }

        public int Count => nodes.Count;
        public int Capacity => capacity;

        public bool TryGet(TKey key, out TValue value)
        {
            if (nodes.TryGetValue(key, out var node))
            {
                order.Remove(node);
                order.AddFirst(node);
                value = node.Value.Value;
                return true;
            }
            value = default;
            return false;
        }

        public void Add(TKey key, TValue value)
        {
            if (nodes.TryGetValue(key, out var old))
            {
                order.Remove(old);
                nodes.Remove(key);
                if (!Equals(old.Value.Value, value)) evicted?.Invoke(key, old.Value.Value);
            }
            nodes[key] = order.AddFirst(new KeyValuePair<TKey, TValue>(key, value));
            while (nodes.Count > capacity)
            {
                var last = order.Last;
                order.RemoveLast();
                nodes.Remove(last.Value.Key);
                evicted?.Invoke(last.Value.Key, last.Value.Value);
            }
        }

        public void Clear()
        {
            var all = new List<KeyValuePair<TKey, TValue>>(order);
            order.Clear();
            nodes.Clear();
            foreach (var pair in all) evicted?.Invoke(pair.Key, pair.Value);
        }
    }
}
