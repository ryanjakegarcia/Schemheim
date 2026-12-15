using System;
using System.Linq;

namespace PlanBuild.Client
{
    // How a selected layer limits what the hologram shows, after Litematica's render layer modes.
    // Saved as an integer: Single is 0 so placements written before modes existed keep their meaning.
    internal enum LayerMode { Single = 0, Above = 1, Below = 2, Range = 3 }

    // Bands are measured from the blueprint origin and select whole pieces by their origin height.
    // Selected is the anchor band; null shows every layer whatever the mode. Range runs from
    // Selected up to RangeEnd.
    internal sealed class BlueprintLayers
    {
        private readonly float[] origins;
        private int[] available;
        public const float MinHeight = 0.5f, MaxHeight = 4f, DefaultHeight = 2f;
        public float Height { get; private set; } = DefaultHeight;
        public int? Selected { get; private set; }
        public LayerMode Mode { get; private set; } = LayerMode.Single;
        public int? RangeEnd { get; private set; }
        public int Count => available.Length;
        public int Ordinal => Selected.HasValue ? Array.IndexOf(available, Selected.Value) + 1 : 0;
        public int EndOrdinal => RangeEnd.HasValue ? Array.IndexOf(available, RangeEnd.Value) + 1 : 0;
        // True when exactly one band is visible, so a piece's own layer number adds nothing.
        public bool ShowsOneLayer => Selected.HasValue && (Mode == LayerMode.Single ||
            (Mode == LayerMode.Range && RangeEnd == Selected) ||
            (Mode == LayerMode.Above && Ordinal == Count) || (Mode == LayerMode.Below && Ordinal == 1));
        // 1-based layer number a piece at this origin height belongs to.
        public int OrdinalOf(float originHeight) => Array.IndexOf(available, Index(originHeight)) + 1;
        // Height range of a 1-based layer, measured from the blueprint origin, like "0.0–2.0 m".
        // Null for a layer number this blueprint does not have.
        public string RangeOf(int ordinal)
        {
            if (ordinal < 1 || ordinal > available.Length) return null;
            double bottom = (double)available[ordinal - 1] * Height, top = bottom + Height;
            return $"{Metres(bottom)}–{Metres(top)} m";
        }

        private static string Metres(double value) =>
            (value == 0 ? 0 : value).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

        public BlueprintLayers(System.Collections.Generic.IEnumerable<float> origins)
        {
            this.origins = origins.ToArray();
            available = GetAvailable();
        }

        private int Index(float height) => (int)Math.Floor((double)height / Height);
        private int[] GetAvailable() => origins.Select(Index).Distinct().OrderBy(index => index).ToArray();

        public bool Contains(float originHeight)
        {
            if (!Selected.HasValue) return true;
            int index = Index(originHeight), anchor = Selected.Value;
            return Mode switch
            {
                LayerMode.Above => index >= anchor,
                LayerMode.Below => index <= anchor,
                LayerMode.Range => index >= anchor && index <= (RangeEnd ?? anchor),
                _ => index == anchor
            };
        }

        public void All() => Selected = null;
        public void Bottom()
        {
            if (available.Length == 0) return;
            Selected = available[0];
            if (Mode == LayerMode.Range) RangeEnd = Selected;
        }

        public bool Select(int? layer)
        {
            if (layer.HasValue && Array.IndexOf(available, layer.Value) < 0) return false;
            Selected = layer;
            if (Mode == LayerMode.Range) RangeEnd = layer;
            return true;
        }

        // Restores a saved selection. Anything that no longer fits these bands is refused and leaves
        // the current selection alone.
        public bool Restore(int? layer, LayerMode mode, int? end)
        {
            if (!Enum.IsDefined(typeof(LayerMode), mode)) return false;
            if (layer.HasValue && Array.IndexOf(available, layer.Value) < 0) return false;
            if (mode == LayerMode.Range && layer.HasValue &&
                (!end.HasValue || end.Value < layer.Value || Array.IndexOf(available, end.Value) < 0)) return false;
            Mode = mode;
            Selected = layer;
            RangeEnd = mode == LayerMode.Range ? (layer.HasValue ? end : null) : null;
            return true;
        }

        // Switching modes keeps the anchor. Choosing a mode while every layer shows starts at the bottom,
        // because a mode without an anchor would look exactly like All.
        public void SetMode(LayerMode mode)
        {
            Mode = mode;
            if (!Selected.HasValue) Bottom();
            RangeEnd = mode == LayerMode.Range ? Selected : null;
        }

        public LayerMode NextMode() { SetMode((LayerMode)(((int)Mode + 1) % 4)); return Mode; }

        // Moves the anchor one available band. In Range mode the whole range moves and keeps its width
        // in bands, stopping when either end reaches the edge.
        public void Move(int direction)
        {
            if (available.Length == 0) return;
            if (!Selected.HasValue) { Bottom(); return; }
            int step = Math.Sign(direction);
            int start = Array.IndexOf(available, Selected.Value);
            if (Mode == LayerMode.Range)
            {
                int end = Array.IndexOf(available, RangeEnd ?? Selected.Value);
                if (start + step < 0 || end + step >= available.Length) return;
                Selected = available[start + step];
                RangeEnd = available[end + step];
                return;
            }
            Selected = available[Math.Max(0, Math.Min(available.Length - 1, start + step))];
        }

        // Grows or shrinks a range from its top. The top never drops below the anchor.
        public bool MoveEnd(int direction)
        {
            if (Mode != LayerMode.Range || !Selected.HasValue) return false;
            int start = Array.IndexOf(available, Selected.Value);
            int end = Array.IndexOf(available, RangeEnd ?? Selected.Value);
            int next = Math.Max(start, Math.Min(available.Length - 1, end + Math.Sign(direction)));
            if (next == end) return false;
            RangeEnd = available[next];
            return true;
        }

        public bool SetHeight(float height)
        {
            if (!Numbers.Finite(height) || height < MinHeight || height > MaxHeight) return false;
            if (height == Height) return true;
            Height = height;
            available = GetAvailable();
            if (Selected.HasValue) Bottom();
            return true;
        }

        public string Describe()
        {
            if (!Selected.HasValue) return "All layers";
            return Mode switch
            {
                LayerMode.Above => $"Layers {Ordinal}-{Count} (above)",
                LayerMode.Below => $"Layers 1-{Ordinal} (below)",
                LayerMode.Range => EndOrdinal == Ordinal ? $"Layer {Ordinal}/{Count} (range)" : $"Layers {Ordinal}-{EndOrdinal}/{Count}",
                _ => $"Layer {Ordinal}/{Count}"
            };
        }

        public static string ModeName(LayerMode mode) => mode switch
        {
            LayerMode.Above => "Above",
            LayerMode.Below => "Below",
            LayerMode.Range => "Range",
            _ => "Single"
        };
    }
}
