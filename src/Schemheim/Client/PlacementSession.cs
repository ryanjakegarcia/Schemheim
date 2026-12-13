using System.Linq;

namespace PlanBuild.Client
{
    internal sealed class PlacementSession
    {
        private string path;
        private string name;
        private string[] blueprint;
        private string savedSignature;
        public bool Active => path != null;

        public bool Open(string directory, long world, long player, out PlacementSave save, out string error)
        {
            path = PlacementStore.PathFor(directory, world, player);
            return PlacementStore.TryRead(path, out save, out error);
        }

        public void SetDocument(BlueprintDocument document)
        {
            name = document.Name;
            blueprint = document.Serialize().ToArray();
            savedSignature = null;
        }

        public bool Save(BlueprintProjection projection, BuildMode mode, MaterialChecklist checklist, out string error)
        {
            error = string.Empty;
            if (!Active || projection == null || blueprint == null) return true;
            var position = projection.Position;
            var save = PlacementSnapshot.Build(name, blueprint, position.x, position.y, position.z, projection.Yaw,
                projection.Layers, mode == BuildMode.Guide, projection.Enabled, checklist.CheckedNames);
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
