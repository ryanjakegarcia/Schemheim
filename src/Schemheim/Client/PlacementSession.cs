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

        public void SetDocument(BlueprintDocument document)
        {
            name = document.Name;
            blueprint = document.Serialize().ToArray();
            savedSignature = null;
        }

        public string[] ParkedPaths() => Active ? PlacementStore.ParkedPaths(directory, world, player) : new string[0];

        // Write the current placement to a new parked file, leaving the active save untouched.
        public bool Park(BlueprintProjection projection, BuildMode mode, MaterialChecklist checklist, out string error)
        {
            error = string.Empty;
            if (!Active || projection == null || blueprint == null) return true;
            if (ParkedPaths().Length >= PlacementStore.MaxParked)
            {
                error = $"{PlacementStore.MaxParked} placements are already parked in this world. Resume or delete one in Blueprints first.";
                return false;
            }
            return PlacementStore.TryWrite(PlacementStore.NextParkedPath(directory, world, player),
                Snapshot(projection, mode, checklist), out error);
        }

        private PlacementSave Snapshot(BlueprintProjection projection, BuildMode mode, MaterialChecklist checklist)
        {
            var position = projection.Position;
            return PlacementSnapshot.Build(name, blueprint, position.x, position.y, position.z, projection.Yaw,
                projection.Layers, mode == BuildMode.Guide, projection.Enabled, checklist.CheckedNames, projection.Locked);
        }

        public bool Save(BlueprintProjection projection, BuildMode mode, MaterialChecklist checklist, out string error)
        {
            error = string.Empty;
            if (!Active || projection == null || blueprint == null) return true;
            var save = Snapshot(projection, mode, checklist);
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
