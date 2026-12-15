using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PlanBuild.Client
{
    // Parked placements: set aside, listed in Blueprints, resumed or deleted.
    internal sealed partial class ClientPlanner
    {
        public sealed class ParkedPlacement
        {
            public string Path { get; }
            public string Name { get; }
            public Vector3? Position { get; }
            public DateTime? SavedUtc { get; }
            public ParkedPlacement(string path, string name, Vector3? position, DateTime? savedUtc)
            { Path = path; Name = name; Position = position; SavedUtc = savedUtc; }
        }

        private void RefreshParked()
        {
            var parked = new List<ParkedPlacement>();
            foreach (string path in session.ParkedPaths())
            {
                DateTime? saved = null;
                try { saved = File.GetLastWriteTimeUtc(path); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
                parked.Add(PlacementStore.TryRead(path, out var save, out _)
                    ? new ParkedPlacement(path, save.Name, new Vector3(save.X, save.Y, save.Z), saved)
                    : new ParkedPlacement(path, Path.GetFileNameWithoutExtension(path) + " (unreadable)", null, saved));
            }
            Parked = parked;
        }

        // Set the current placement aside so loading or resuming another one does not discard it.
        private bool ParkCurrent(out bool parked, int freeing = 0)
        {
            parked = false;
            if (Projection == null || !session.Active) return true;
            if (!session.Park(Projection, Mode, Materials, mirrored, out var error, freeing)) { Status = error; return false; }
            parked = true;
            return true;
        }

        public void Resume(ParkedPlacement placement)
        {
            if (!session.Active) { Status = "Join a world before resuming a parked placement."; return; }
            if (!PlacementStore.TryRead(placement.Path, out var save, out var error) ||
                !TryPrepare(save, out var document, out var projection, out error))
            {
                Status = (error.Length > 0 ? error : "That parked placement no longer exists.") + " Delete it or refresh the list.";
                RefreshParked();
                return;
            }
            if (!ParkCurrent(out bool parked, freeing: 1)) { projection.Dispose(); return; }
            ResetProjection();
            Apply(save, document, projection, out bool restoredLayer);
            session.SetDocument(document);
            SaveSession();
            string removal = PlacementStore.TryClear(placement.Path, out error) ? "" : " " + error;
            RefreshParked();
            Status = $"Resumed {save.Name}." + (parked ? " The previous placement is parked." : "") +
                (restoredLayer ? "" : " Its saved layer was invalid, so all layers show.") + removal + Unavailable(Projection) +
                TerrainNotApplied(document);
        }

        public void DeleteParked(ParkedPlacement placement)
        {
            Status = PlacementStore.TryClear(placement.Path, out var error) ? $"Deleted the parked placement {placement.Name}." : error;
            RefreshParked();
        }
    }
}
