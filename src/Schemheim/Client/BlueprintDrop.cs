using System.Collections.Generic;
using UnityEngine;

namespace PlanBuild.Client
{
    // Where to put a blueprint's origin so its lowest piece stands at the player's feet, after
    // Litematica placing a schematic's lowest block at the player. Corner A stays the file origin;
    // only the drop moves. Rotation is yaw only, so the vertical offset does not depend on it.
    internal static class BlueprintDrop
    {
        public static float LowestOrigin(IEnumerable<float> originHeights)
        {
            bool any = false;
            float lowest = 0;
            foreach (float height in originHeights)
            {
                if (float.IsNaN(height) || float.IsInfinity(height)) continue;
                if (!any || height < lowest) lowest = height;
                any = true;
            }
            return any ? lowest : 0;
        }

        public static Vector3 OriginAtFeet(Vector3 feet, float lowestOrigin) => feet - new Vector3(0, lowestOrigin, 0);
    }
}
