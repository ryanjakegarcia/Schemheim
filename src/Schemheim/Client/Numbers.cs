namespace PlanBuild
{
    internal static class Numbers
    {
        // Neither NaN nor infinite: safe to store, compare and position with.
        public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
