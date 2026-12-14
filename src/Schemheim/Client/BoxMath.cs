using UnityEngine;

namespace PlanBuild.Client
{
    internal static class BoxMath
    {
        // Axis-aligned box around a local box after moving, turning and scaling it by matrix.
        public static Bounds Transform(Bounds local, Matrix4x4 matrix)
        {
            var box = new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                var offset = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
                box.Encapsulate(matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, offset)));
            }
            return box;
        }
    }
}
