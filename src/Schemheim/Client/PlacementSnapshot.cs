using System.Globalization;
using System.Linq;

namespace PlanBuild.Client
{
    // Builds the save for one moment of a placement from plain values, so what gets saved, and
    // what counts as a change worth writing, can be tested without Unity.
    internal static class PlacementSnapshot
    {
        public static PlacementSave Build(string name, string[] blueprint, float x, float y, float z, float yaw,
            BlueprintLayers layers, bool previewOnly, bool enabled, string[] checkedMaterials, bool locked = false) => new PlacementSave
            {
                Version = 1,
                Name = name,
                Blueprint = blueprint,
                X = x,
                Y = y,
                Z = z,
                Yaw = yaw,
                LayerHeight = layers.Height,
                Layer = layers.Selected,
                LayerMode = (int)layers.Mode,
                LayerEnd = layers.RangeEnd,
                PreviewOnly = previewOnly,
                Disabled = !enabled,
                Locked = locked,
                CheckedMaterials = checkedMaterials
            };

        // Everything a player can change between saves. Name and Blueprint are left out: they only
        // change when a new document is loaded, which forgets the last signature anyway.
        public static string Signature(PlacementSave save) =>
            string.Join("/", new[] { save.X, save.Y, save.Z, save.Yaw, save.LayerHeight }
                .Select(number => number.ToString("R", CultureInfo.InvariantCulture))) +
            $"/{save.Layer}/{save.LayerMode}/{save.LayerEnd}/{save.PreviewOnly}/{save.Disabled}/{save.Locked}/{save.Mirrored}/" +
            SimpleJson.SimpleJson.SerializeObject(save.CheckedMaterials);
    }
}
