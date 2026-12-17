using System.Linq;

namespace PlanBuild.Client
{
    internal sealed class PlacementSession
    {
        private string path;
        private string name;
        private string[] blueprint;
        private string savedSignature;
        private string directory;
        private long world, player;
        public bool Active => path != null;

        public bool Open(string directory, long world, long player, out PlacementSave save, out string error)
        {
            this.directory = directory;
            this.world = world;
            this.player = player;
            path = PlacementStore.PathFor(directory, world, player);
            return PlacementStore.TryRead(path, out save, out error);
        }

        // The save exists but cannot be used now (unreadable, or its pieces' mod is off): keep the file under
        // another name, since the next placement would write over it.
        public string SetAside()
        {
            if (path == null) return string.Empty;
            if (!PlacementStore.TrySetAside(path, out var movedTo, out var error)) return " " + error;
            return movedTo == null ? string.Empty : $" It was kept as {System.IO.Path.GetFileName(movedTo)} in the placements folder.";
        }

        public void SetDocument(BlueprintDocument document)
        {
            name = document.Name;
            blueprint = document.Serialize().ToArray();
            savedSignature = null;
        }

        public string[] ParkedPaths() => Active ? PlacementStore.ParkedPaths(directory, world, player) : new string[0];

        // Write the current placement to a new parked file, leaving the active save untouched.
        // freeing: parked files about to be removed, such as the one being resumed.
        public bool Park(BlueprintProjection projection, BuildMode mode, MaterialChecklist checklist, bool mirrored,
            out string error, int freeing = 0)
        {
            error = string.Empty;
            if (!Active || projection == null || blueprint == null) return true;
            if (!PlacementStore.CanPark(directory, world, player, freeing, out error)) return false;
            return PlacementStore.TryWrite(PlacementStore.NextParkedPath(directory, world, player),
                Snapshot(projection, mode, checklist, mirrored), out error);
        }

        private PlacementSave Snapshot(BlueprintProjection projection, BuildMode mode, MaterialChecklist checklist, bool mirrored)
        {
            var position = projection.Position;
            var save = PlacementSnapshot.Build(name, blueprint, position.x, position.y, position.z, projection.Yaw,
                projection.Layers, mode == BuildMode.Guide, projection.Enabled, checklist.CheckedNames, projection.Locked);
            save.Mirrored = mirrored;
            return save;
        }

        public bool Save(BlueprintProjection projection, BuildMode mode, MaterialChecklist checklist, bool mirrored, out string error)
        {
            error = string.Empty;
            if (!Active || projection == null || blueprint == null) return true;
            var save = Snapshot(projection, mode, checklist, mirrored);
            string signature = PlacementSnapshot.Signature(save);
            if (signature == savedSignature) return true;
            if (!PlacementStore.TryWrite(path, save, out error)) return false;
            savedSignature = signature;
            return true;
        }

        public bool Clear(out string error)
        {
            blueprint = null;
            savedSignature = null;
            error = string.Empty;
            return path == null || PlacementStore.TryClear(path, out error);
        }

        public void Reset() { path = null; blueprint = null; savedSignature = null; }
    }
}
