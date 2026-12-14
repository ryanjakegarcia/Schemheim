using System;
using System.Collections.Generic;
using System.Globalization;

namespace PlanBuild.Client
{
    // Compares the bottom layer of a hologram with the terrain under it, so the player knows whether
    // to raise the ground, dig, or move the hologram before building.
    internal static class GroundCheck
    {
        public const float Tolerance = 0.3f;
        // Pieces whose origin is this close to the lowest one count as the bottom layer.
        public const float BottomBand = 0.5f;
        public const int MaxSamples = 500;

        public readonly struct Result
        {
            public int Checked { get; }
            public int Floating { get; }
            public int Buried { get; }
            public float MaxGap { get; }
            public float MaxDepth { get; }

            public Result(int @checked, int floating, int buried, float maxGap, float maxDepth)
            {
                Checked = @checked;
                Floating = floating;
                Buried = buried;
                MaxGap = maxGap;
                MaxDepth = maxDepth;
            }
        }

        public static bool InBottomBand(float originHeight, float lowestOrigin) => originHeight <= lowestOrigin + BottomBand;

        // Each sample is a bottom piece's origin height and the terrain height under it.
        public static Result Measure(IEnumerable<(float bottom, float ground)> samples, float tolerance = Tolerance)
        {
            int count = 0, floating = 0, buried = 0;
            float gap = 0, depth = 0;
            foreach (var (bottom, ground) in samples)
            {
                if (float.IsNaN(bottom) || float.IsInfinity(bottom) || float.IsNaN(ground) || float.IsInfinity(ground)) continue;
                count++;
                float difference = bottom - ground;
                if (difference > tolerance) { floating++; gap = Math.Max(gap, difference); }
                else if (difference < -tolerance) { buried++; depth = Math.Max(depth, -difference); }
            }
            return new Result(count, floating, buried, gap, depth);
        }

        // Height change that rests the bottom layer on the terrain: the piece highest above its ground ends up
        // exactly on it, so nothing floats and the rest sink in. Null when no sample is usable.
        public static float? FitLift(IEnumerable<(float bottom, float ground)> samples)
        {
            float? highest = null;
            foreach (var (bottom, ground) in samples)
            {
                if (float.IsNaN(bottom) || float.IsInfinity(bottom) || float.IsNaN(ground) || float.IsInfinity(ground)) continue;
                float difference = bottom - ground;
                if (!highest.HasValue || difference > highest.Value) highest = difference;
            }
            return -highest;
        }

        // Every stride-th index so at most max samples cover the whole bottom layer evenly.
        public static int Stride(int count, int max = MaxSamples) => count <= max ? 1 : (count + max - 1) / max;

        // Short form for the Build tab title, e.g. "ground: 4 float ≤1.2 m, 2 buried ≤0.5 m". Empty when nothing was checked.
        public static string Describe(Result result)
        {
            if (result.Checked == 0) return string.Empty;
            if (result.Floating == 0 && result.Buried == 0) return "ground OK";
            var parts = new List<string>();
            if (result.Floating > 0) parts.Add($"{result.Floating} float ≤{Meters(result.MaxGap)} m");
            if (result.Buried > 0) parts.Add($"{result.Buried} buried ≤{Meters(result.MaxDepth)} m");
            return "ground: " + string.Join(", ", parts);
        }

        private static string Meters(float value) => value.ToString("0.0", CultureInfo.InvariantCulture);
    }
}
