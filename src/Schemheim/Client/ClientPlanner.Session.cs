using System.IO;
using UnityEngine;

namespace PlanBuild.Client
{
    // Saving the placement for this world and character, and restoring it on join.
    internal sealed partial class ClientPlanner
    {
        private void RestoreSession()
        {
            string directory = Path.Combine(Config.DataDirectory, "placements");
            if (!session.Open(directory, ZNet.instance.GetWorldUID(), Player.m_localPlayer.GetPlayerID(), out var save, out var error))
            { if (error.Length > 0) Status = error + session.SetAside(); return; }
            if (!TryPrepare(save, out var document, out var restored, out error))
            { Status = "Saved hologram could not be restored. " + error + session.SetAside(); return; }
            Apply(save, document, restored, out bool restoredLayer);
            session.SetDocument(document);
            RefreshParked();
            Status = (restoredLayer ? "Saved hologram restored. Autobuild is off." : "Saved hologram restored with all layers; its saved layer was invalid. Autobuild is off.") +
                Unavailable(Projection) + TerrainNotApplied(document);
            if (!PlacementEnabled) Status += $" Placement is disabled. Press {Config.PlacementKey.Value} or enable it in Build.";
        }

        private static string Unavailable(BlueprintProjection projection)
        {
            if (projection.MissingPrefabs == 0) return string.Empty;
            MissingPieces.Log(projection.Name, projection.MissingNames);
            return " " + MissingPieces.Status(projection.MissingNames, projection.Pieces.Count + projection.MissingPrefabs);
        }

        // Saved placements keep the terrain section, so this shows again after a restore or a resume.
        private static string TerrainNotApplied(BlueprintDocument document) =>
            document.TerrainRows > 0 ? " Its terrain section is not applied; level the ground yourself." : string.Empty;

        private static bool TryPrepare(PlacementSave save, out BlueprintDocument document, out BlueprintProjection projection, out string error)
        {
            projection = null;
            return BlueprintDocument.TryParse(save.Name, save.Blueprint, false, out document, out error) &&
                BlueprintProjection.TryCreate(document, out projection, out error);
        }

        private void Apply(PlacementSave save, BlueprintDocument document, BlueprintProjection projection, out bool restoredLayer)
        {
            Projection = projection;
            this.document = document;
            Projection.Position = new Vector3(save.X, save.Y, save.Z);
            Projection.Yaw = save.Yaw;
            Projection.Enabled = !save.Disabled;
            Projection.Locked = save.Locked;
            mirrored = save.Mirrored;
            Projection.Layers.SetHeight(save.LayerHeight);
            restoredLayer = Projection.Layers.Restore(save.Layer, (LayerMode)save.LayerMode, save.LayerEnd);
            Mode = save.PreviewOnly ? BuildMode.Guide : BuildMode.Assisted;
            foreach (string material in save.CheckedMaterials) Materials.Check(material, true);
            ProjectionProgress.Refresh(Projection);
            UpdateAssistance();
        }

        private void SaveSession()
        {
            if (session.Save(Projection, Mode, Materials, mirrored, out var error)) return;
            if (Status != error) Jotunn.Logger.LogError(error);
            Status = error;
        }
    }
}
