using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;

namespace PlanBuild.Client
{
    internal sealed class ClientPlanner : IDisposable
    {
        private readonly HammerAssistance assistance = new HammerAssistance();
        private readonly PlacementGuard guard;
        private readonly ProjectionControls controls;
        private readonly ChestObservation chests;
        private readonly PlannerWindow view;
        private readonly PlacementSession session = new PlacementSession();
        private ZNetScene scene;
        private float nextProgressCheck;
        private BlueprintProjection groundFor;
        private Vector3 groundPosition;
        private float groundYaw, nextGroundCheck;
        private bool supportPending;
        private string supportSignature;
        // Seconds between progress, ground and support checks and session saves; and between terrain probes
        // when the hologram stands still, so hoe and pickaxe edits show up.
        private const float ProgressInterval = 0.5f, TerrainRecheck = 5f;
        private readonly PoseHistory poses = new PoseHistory();
        private BlueprintProjection posesFor;
        private BlueprintDocument document;
        private bool mirrored;
        public ClientConfig Config { get; }
        public BlueprintProjection Projection { get; private set; }
        public CaptureSelection Selection { get; }
        public bool PlacementEnabled => Projection != null && Projection.Enabled;
        private BlueprintProjection ActiveProjection => PlacementEnabled && !Selection.Editing ? Projection : null;
        public BuildMode Mode { get; private set; } = BuildMode.Assisted;
        public MaterialChecklist Materials { get; } = new MaterialChecklist();
        public string[] Files { get; private set; } = Array.Empty<string>();
        // Files as listed in the Blueprints tab, path under the blueprint folder; same order as Files.
        public string[] FileNames { get; private set; } = Array.Empty<string>();
        public IReadOnlyList<ParkedPlacement> Parked { get; private set; } = Array.Empty<ParkedPlacement>();
        public string Status { get; private set; } = "Choose a blueprint or select a box to capture a building.";
        public bool Visible { get; private set; }
        public string BuildStatus => controls.Held ? "Positioning hologram. Release modifiers to build." : assistance.Status;
        public string AssistancePauseReason => assistance.PauseReason(ActiveProjection, Player.m_localPlayer);
        public bool HasHudActivity => Selection.Editing || controls.Held || assistance.AimedPiece != null || HoverDescription != null;
        public Piece HoveredPiece => (assistance.AimedPiece ?? HoveredPlanned)?.Prefab.GetComponent<Piece>();
        // Litematica-style info overlay: what the crosshair rests on, hammer or not.
        public BlueprintProjection.ProjectedPiece HoveredPlanned { get; private set; }
        public BlueprintProjection.ExtraPiece HoveredExtra { get; private set; }
        public string HoverDescription { get; private set; }
        public bool VerificationShown => Config.ShowVerification.Value;
        public bool PlacementRestricted => Config.RestrictPlacement.Value;

        public ClientPlanner(ClientConfig config)
        {
            Config = config;
            Selection = new CaptureSelection(() => !Visible && Player.m_localPlayer &&
                !Player.m_localPlayer.IsDead() && Player.m_localPlayer.TakeInput() && !Hud.IsPieceSelectionVisible(),
                () => Config.Positioning);
            controls = new ProjectionControls(() => !Visible && Player.m_localPlayer &&
                !Player.m_localPlayer.IsDead() && Player.m_localPlayer.TakeInput() && !Hud.IsPieceSelectionVisible()
                ? ActiveProjection : null, () => Config.Positioning);
            chests = new ChestObservation(Materials);
            guard = new PlacementGuard(() => Config.RestrictPlacement.Value ? ActiveProjection : null);
            view = new PlannerWindow(this);
        }

        public void Update()
        {
            if (scene != ZNetScene.instance)
            {
                SaveSession();
                ResetProjection();
                session.Reset();
                chests.Dispose();
                Selection.Clear();
                SetVisible(false, false);
                view.Hide();
                scene = ZNetScene.instance;
            }
            if (!Player.m_localPlayer || Player.m_localPlayer.IsDead())
            {
                SaveSession();
                if (Mode == BuildMode.Automatic) Mode = BuildMode.Assisted;
                Selection.End();
                SetVisible(false, false);
                assistance.SetProjection(null);
                view.Hide();
                return;
            }
            if (!session.Active && ZNet.instance && ZNet.instance.GetWorld() != null && Player.m_localPlayer.GetPlayerID() != 0) RestoreSession();
            if (Projection != null)
            {
                Projection.ShowVerification = Config.ShowVerification.Value;
                Projection.Opacity = Config.HologramOpacity.Value;
                chests.Update();
                if (Time.time >= nextProgressCheck)
                {
                    if (PlacementEnabled) { ProjectionProgress.Refresh(Projection); UpdateGround(); UpdateSupport(); }
                    nextProgressCheck = Time.time + ProgressInterval;
                    SaveSession();
                }
            }
            bool otherInput = (Settings.instance && Settings.instance.isActiveAndEnabled) ||
                Console.IsVisible() || (Chat.instance && Chat.instance.HasFocus());
            if (!otherInput)
            {
                if (!Visible && Player.m_localPlayer.TakeInput())
                {
                    if (Input.GetKeyDown(Config.PlacementKey.Value)) SetPlacementEnabled(!PlacementEnabled);
                    if (Input.GetKeyDown(Config.HudKey.Value)) ToggleHud();
                    if (!Selection.Editing && PlacementEnabled && Input.GetKeyDown(Config.AutoBuildKey.Value))
                        SetMode(Mode == BuildMode.Automatic ? BuildMode.Assisted : BuildMode.Automatic);
                }
                if (Input.GetKeyDown(Config.ToggleKey.Value))
                {
                    if (Visible) SetVisible(false);
                    else if (Player.m_localPlayer.TakeInput()) { Refresh(); SetVisible(true); }
                }
                if (Visible && Input.GetKeyDown(KeyCode.Escape)) SetVisible(false);
            }
            controls.Update();
            ObservePose();
            Selection.Update();
            UpdateAssistance();
            UpdateHover();
            view.Update();
        }

        // Raycasts the bottom layer only when the hologram moves, and every few seconds for terrain edits.
        private void UpdateGround()
        {
            if (groundFor == Projection && groundPosition == Projection.Position && groundYaw == Projection.Yaw &&
                Time.time < nextGroundCheck) return;
            groundFor = Projection;
            groundPosition = Projection.Position;
            groundYaw = Projection.Yaw;
            nextGroundCheck = Time.time + TerrainRecheck;
            Projection.GroundSummary = GroundCheck.Describe(ProjectionProgress.Ground(Projection));
            // The estimate costs far more than the ground probe, so rerun it only when something it reads changed.
            string signature = $"{Projection.GetHashCode()}|{Projection.Position.x:R}|{Projection.Position.y:R}|{Projection.Position.z:R}|{Projection.Yaw:R}|{Projection.Count(PieceState.Built)}|" +
                $"{Projection.Extras.Count}|{Projection.GroundSummary}|{Piece.s_allPieces.Count}|{Config.EstimateSupport.Value}";
            if (signature == supportSignature) return;
            supportSignature = signature;
            supportPending = true;
        }

        // The support estimate walks every piece, so it waits until the player stops positioning.
        private void UpdateSupport()
        {
            if (!supportPending || controls.Held) return;
            supportPending = false;
            if (Config.EstimateSupport.Value) ProjectionProgress.EstimateSupport(Projection);
            else ProjectionProgress.ClearSupport(Projection);
        }

        private void UpdateHover()
        {
            HoveredPlanned = null;
            HoveredExtra = null;
            HoverDescription = null;
            var projection = ActiveProjection;
            var player = Player.m_localPlayer;
            if (projection == null || Visible || controls.Held || !player.TakeInput() || Hud.IsPieceSelectionVisible() || !GameCamera.instance) return;
            var camera = GameCamera.instance.transform;
            var ray = new Ray(camera.position, camera.forward);
            float closest = 50f;
            if (Physics.Raycast(ray, out var obstacle, closest, player.m_placeRayMask)) closest = obstacle.distance + 0.15f;
            foreach (var planned in projection.Pieces)
            {
                if (planned.Completed || !projection.Layers.Contains(planned.Entry.posY)) continue;
                if (!projection.Intersect(planned, ray, out float distance, out _) || distance >= closest) continue;
                closest = distance;
                HoveredPlanned = planned;
            }
            if (HoveredPlanned != null)
            {
                HoverDescription = Describe(projection, HoveredPlanned);
                return;
            }
            if (!projection.ShowVerification) return;
            var hovered = player.GetHoverObject() ? player.GetHoverObject().GetComponentInParent<Piece>() : null;
            if (!hovered) return;
            foreach (var extra in projection.Extras)
            {
                if (extra.Piece != hovered) continue;
                HoveredExtra = extra;
                HoverDescription = Localization.instance.Localize(hovered.m_name) + ": not in the blueprint. Remove it or leave it.";
                return;
            }
        }

        private string Describe(BlueprintProjection projection, BlueprintProjection.ProjectedPiece planned)
        {
            var piece = planned.Prefab.GetComponent<Piece>();
            string name = piece ? Localization.instance.Localize(piece.m_name) : planned.Entry.name;
            string layer = projection.Layers.ShowsOneLayer ? "" : $" | layer {projection.Layers.OrdinalOf(planned.Entry.posY)}";
            switch (planned.State)
            {
                case PieceState.WrongPiece:
                    var actual = planned.Actual ? Localization.instance.Localize(planned.Actual.m_name) : "another piece";
                    return $"{name}: wrong piece built here ({actual}). Remove it to continue.{layer}";
                case PieceState.WrongRotation:
                    float off = planned.Actual ? Quaternion.Angle(projection.PieceRotation(planned), planned.Actual.transform.rotation) : 0;
                    return $"{name}: built with the wrong rotation ({off:0}° off). Remove it and rebuild.{layer}";
                default:
                    // Assistance already names a buildable missing piece in its own status line.
                    if (assistance.AimedPiece == planned) return null;
                    string weak = planned.Unsupported
                        ? $" | would lack support ({planned.Support:0}/{SupportEstimate.For((int)planned.Wear.m_materialType).Min:0})"
                        : planned.ReadyNow ? "" : " | build what holds it first";
                    return $"{name}: missing{weak}{layer}";
            }
        }

        public void ToggleVerification()
        {
            Config.ShowVerification.Value = !Config.ShowVerification.Value;
            Status = Config.ShowVerification.Value
                ? "Verify overlay on: red = wrong piece, orange = wrong rotation, magenta = not in blueprint, violet = would lack support."
                : "Verify overlay off: the hologram shows only pieces left to build.";
        }

        public void ToggleRestriction()
        {
            Config.RestrictPlacement.Value = !Config.RestrictPlacement.Value;
            Status = Config.RestrictPlacement.Value
                ? "Restrict placement on: inside the blueprint, the hammer only places matching blueprint pieces."
                : "Restrict placement off: the hammer builds anything anywhere.";
        }

        public void SetVisible(bool value, bool playSound = true)
        {
            if (Visible == value) return;
            Visible = value;
            if (value) Hud.HidePieceSelection();
            if (playSound) PlannerPresentation.PlaySound(value);
            if (value && Selection.Editing) { Selection.End(); view.SelectCapture(); }
            UpdateAssistance();
            GUIManager.BlockInput(value);
            if (Player.m_localPlayer)
            {
                Player.m_localPlayer.m_placePressedTime = -9999f;
                Player.m_localPlayer.m_removePressedTime = -9999f;
                ZInput.ResetButtonStatus("Attack");
                ZInput.ResetButtonStatus("JoyPlace");
            }
        }

        public void SetPlacementEnabled(bool enabled)
        {
            if (Projection == null || Projection.Enabled == enabled) return;
            Projection.Enabled = enabled;
            if (!enabled && Mode == BuildMode.Automatic) Mode = BuildMode.Assisted;
            if (enabled) ProjectionProgress.Refresh(Projection);
            UpdateAssistance();
            Status = enabled ? "Placement enabled. Autobuild is off." :
                "Placement disabled. Its position, layers and checklist are preserved.";
            SaveSession();
        }

        public void SetMode(BuildMode mode)
        {
            if (!PlacementEnabled) return;
            Mode = mode;
            UpdateAssistance();
        }
        public void ToggleHud() => Config.ShowHud.Value = !Config.ShowHud.Value;
        private void UpdateAssistance() => assistance.SetProjection(!Visible && !controls.Held && Mode != BuildMode.Guide ? ActiveProjection : null, Mode);
        public void DrawProjection()
        {
            if (Player.m_localPlayer && !Player.m_localPlayer.IsDead() && scene == ZNetScene.instance)
            {
                ActiveProjection?.Draw(assistance.PreviewPiece, assistance.AimedPiece ?? HoveredPlanned);
                Selection.Draw(Visible && view.CaptureVisible);
            }
        }

        public void Refresh()
        {
            string folder = Config.Directory.Value;
            if (BlueprintLibrary.TryList(folder, out var found, out var error))
            {
                var names = Array.ConvertAll(found, file => BlueprintLibrary.DisplayName(folder, file));
                Files = found;
                FileNames = names;
            }
            else Status = error;
            RefreshParked();
        }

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
                (restoredLayer ? "" : " Its saved layer was invalid, so all layers show.") + removal + Unavailable(Projection);
        }

        public void DeleteParked(ParkedPlacement placement)
        {
            Status = PlacementStore.TryClear(placement.Path, out var error) ? $"Deleted the parked placement {placement.Name}." : error;
            RefreshParked();
        }

        public void OpenBlueprintFolder()
        {
            try
            {
                string directory = Path.GetFullPath(Config.Directory.Value);
                Directory.CreateDirectory(directory);
                using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(directory)
                {
                    UseShellExecute = true,
                    Verb = "open"
                })) { }
                Status = "Folder open requested. Add .blueprint or .vbuild files, then click Refresh.";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                ex is ArgumentException || ex is NotSupportedException || ex is System.ComponentModel.Win32Exception ||
                ex is System.Security.SecurityException || ex is InvalidOperationException)
            {
                Status = "Cannot open the blueprint folder. Check the game log for its path and open it manually.";
                Jotunn.Logger.LogWarning($"Cannot open blueprint folder '{Config.Directory.Value}': {ex.Message} " +
                    "Check the directory setting, permissions, and default file manager.");
            }
        }

        public void BeginCapture()
        {
            if (Mode == BuildMode.Automatic) Mode = BuildMode.Assisted;
            Selection.Begin();
            SetVisible(false);
            Status = $"Select corners A and B, then press {Config.ToggleKey.Value} to review and save.";
        }

        public void Capture(string name)
        {
            if (!Selection.TryBounds(out var bounds) || !Selection.First.HasValue)
            { Status = "Select both corners before saving a blueprint."; return; }
            if (BlueprintCapture.TryCapture(Config.Directory.Value, name, bounds, Selection.First.Value, out var error))
            { Refresh(); Selection.End(); Status = $"Saved {name}.blueprint. Corner A defines its origin."; }
            else Status = error;
        }

        public bool Load(string file)
        {
            if (!BlueprintLibrary.TryLoad(file, out var document, out var error) ||
                !BlueprintProjection.TryCreate(document, out var next, out error)) { Status = error; return false; }
            if (!ParkCurrent(out bool parked)) { next.Dispose(); return false; }
            ResetProjection();
            session.SetDocument(document);
            this.document = document;
            Projection = next;
            Projection.DropAt(Player.m_localPlayer.transform.position);
            ProjectionProgress.Refresh(Projection);
            Status = Projection.MissingPrefabs > 0 ? "Blueprint loaded." + Unavailable(Projection)
                : "Blueprint loaded. Close the planner to position it with modifier keys and the wheel.";
            if (parked) { Status += " The previous placement is parked in Blueprints."; RefreshParked(); }
            SaveSession();
            return true;
        }

        public IReadOnlyList<MaterialChecklist.Row> MaterialRows(bool selectedLayer)
        {
            var costs = new List<KeyValuePair<string, int>>();
            if (Projection != null)
                foreach (var planned in Projection.Pieces.Where(piece => !piece.Completed &&
                    (!selectedLayer || Projection.Layers.Contains(piece.Entry.posY))))
                {
                    var piece = planned.Prefab.GetComponent<Piece>();
                    if (!piece) continue;
                    foreach (var resource in piece.m_resources.Where(resource => resource.m_resItem))
                        costs.Add(new KeyValuePair<string, int>(resource.m_resItem.m_itemData.m_shared.m_name, resource.GetAmount(0)));
                }
            return Materials.Rows(costs, ChestObservation.Items(Player.m_localPlayer.GetInventory()));
        }

        public void ExportMaterials(bool selectedLayer)
        {
            if (Projection == null) { Status = "Load a blueprint before exporting its materials."; return; }
            var rows = MaterialRows(selectedLayer)
                .Select(row => new KeyValuePair<string, MaterialChecklist.Row>(Localization.instance.Localize(row.Name), row))
                .OrderBy(pair => pair.Key, StringComparer.CurrentCultureIgnoreCase);
            string directory = Path.Combine(Config.DataDirectory, "exports");
            string name = MaterialExport.FileName(Projection.Name, selectedLayer, DateTime.Now);
            Status = MaterialExport.TryWrite(directory, name, MaterialExport.Csv(rows), out var path, out var error)
                ? $"Materials exported to {path}." : error;
        }

        public void Mirror()
        {
            if (Projection == null || document == null) { Status = "Load a blueprint before mirroring it."; return; }
            if (RefuseLocked()) return;
            var flipped = BlueprintMirror.Apply(document);
            if (!BlueprintProjection.TryCreate(flipped, out var next, out var error)) { Status = error; return; }
            var old = Projection;
            // Shift the origin so the footprint stays where it was instead of flipping across corner A.
            next.Position = old.Position + old.Rotation * new Vector3(BlueprintMirror.OriginShift(document), 0, 0);
            next.Yaw = old.Yaw;
            next.Enabled = old.Enabled;
            next.Layers.SetHeight(old.Layers.Height);
            next.Layers.Restore(old.Layers.Selected, old.Layers.Mode, old.Layers.RangeEnd);
            if (Mode == BuildMode.Automatic) Mode = BuildMode.Assisted;
            assistance.SetProjection(null);
            HoveredPlanned = null;
            HoveredExtra = null;
            HoverDescription = null;
            old.Dispose();
            Projection = next;
            document = flipped;
            this.mirrored = !this.mirrored;
            session.SetDocument(flipped);
            ProjectionProgress.Refresh(Projection);
            UpdateAssistance();
            Status = "Blueprint mirrored left to right. Mirror again to undo it. Corner and other one-sided pieces may need a manual turn.";
            SaveSession();
        }

        public void SaveCopy()
        {
            if (document == null) { Status = "Load a blueprint before saving a copy."; return; }
            if (!BlueprintLibrary.TryWriteCopy(Config.Directory.Value, document, mirrored ? "mirrored" : "copy", out var name, out var error))
            { Status = error; return; }
            Refresh();
            Status = $"Saved {name}.blueprint in your blueprint folder.";
        }

        public void ForgetChests() => chests.Dispose();
        public void ToggleLock()
        {
            if (Projection == null) return;
            Projection.Locked = !Projection.Locked;
            Status = Projection.Locked
                ? "Position locked: the positioning keys, Move to my feet, Fit to ground, Snap to target, Mirror and Undo move leave the hologram alone."
                : "Position unlocked. Hold the positioning keys and use the wheel to move it.";
            SaveSession();
        }

        public bool CanUndoMove => Projection != null && Projection == posesFor && poses.CanUndo;

        // A new hologram, including a mirrored copy, starts with no earlier poses.
        private void ObservePose()
        {
            if (Projection != posesFor) { poses.Reset(); posesFor = Projection; }
            if (Projection != null) poses.Observe(new PoseHistory.Pose(Projection.Position, Projection.Yaw), Time.time);
        }

        public void UndoMove()
        {
            if (Projection == null || RefuseLocked()) return;
            if (!CanUndoMove)
            {
                Status = "Nothing to undo: the hologram has not moved since it was loaded.";
                return;
            }
            var pose = poses.Undo();
            Projection.Position = pose.Position;
            Projection.Yaw = pose.Yaw;
            ProjectionProgress.Refresh(Projection);
            SaveSession();
            Status = poses.CanUndo ? $"Moved the hologram back. {poses.Count} earlier moves can be undone." : "Moved the hologram back to where it started.";
        }

        private bool RefuseLocked()
        {
            if (Projection == null || !Projection.Locked) return false;
            Status = "The hologram's position is locked. Click Locked in Build to unlock it first.";
            return true;
        }

        public void MoveToFeet()
        {
            if (Projection == null || RefuseLocked()) return;
            poses.Break();
            Projection.DropAt(Player.m_localPlayer.transform.position);
            ProjectionProgress.Refresh(Projection);
            SaveSession();
        }

        public void FitToGround()
        {
            if (Projection == null || RefuseLocked()) return;
            var lift = GroundCheck.FitLift(ProjectionProgress.GroundSamples(Projection, false));
            if (!lift.HasValue)
            {
                Status = "No loaded terrain under the hologram. Walk closer and try again.";
                return;
            }
            poses.Break();
            Projection.Position += Vector3.up * lift.Value;
            ProjectionProgress.Refresh(Projection);
            SaveSession();
            Status = Math.Abs(lift.Value) < 0.05f ? "The bottom layer already rests on the ground."
                : $"Moved the hologram {(lift.Value > 0 ? "up" : "down")} {Math.Abs(lift.Value):0.0} m so its bottom layer rests on the ground.";
        }

        public void SnapToTarget()
        {
            if (Projection == null || RefuseLocked()) return;
            if (Projection.SnapPoints.Count == 0)
            {
                Status = "This blueprint has no snap points. Its position is unchanged; use manual positioning.";
                return;
            }
            if (!TryFindTargetSnapPoint(out var target, out var error))
            {
                Status = error;
                return;
            }
            poses.Break();
            Projection.SnapTo(target);
            ProjectionProgress.Refresh(Projection);
            Status = "Blueprint snapped to the aimed building point.";
            SaveSession();
        }

        private static bool TryFindTargetSnapPoint(out Vector3 position, out string error)
        {
            position = Vector3.zero;
            error = "Aim at a building snap point before opening the planner, then try again.";
            if (!Player.m_localPlayer || !GameCamera.instance) return false;
            var camera = GameCamera.instance.GetComponent<Camera>();
            if (!camera) return false;
            if (!Physics.Raycast(camera.ViewportPointToRay(new Vector3(0.5f, 0.5f)), out var hit, 100f,
                Player.m_localPlayer.m_placeRayMask, QueryTriggerInteraction.Ignore)) return false;
            var piece = hit.collider.GetComponentInParent<Piece>();
            if (!piece)
            {
                error = "Aim at a building with snap points, then try again.";
                return false;
            }
            var point = piece.GetComponentsInChildren<Transform>(true)
                .Where(transform => transform.CompareTag("snappoint"))
                .OrderBy(transform => (transform.position - hit.point).sqrMagnitude)
                .FirstOrDefault();
            if (!point)
            {
                error = "The aimed building has no snap points. Aim at another building or use manual positioning.";
                return false;
            }
            position = point.position;
            return true;
        }

        private void RestoreSession()
        {
            string directory = Path.Combine(Config.DataDirectory, "placements");
            if (!session.Open(directory, ZNet.instance.GetWorldUID(), Player.m_localPlayer.GetPlayerID(), out var save, out var error))
            { if (error.Length > 0) Status = error; return; }
            if (!TryPrepare(save, out var document, out var restored, out error))
            { Status = "Saved hologram could not be restored. " + error; return; }
            Apply(save, document, restored, out bool restoredLayer);
            session.SetDocument(document);
            RefreshParked();
            Status = (restoredLayer ? "Saved hologram restored. Autobuild is off." : "Saved hologram restored with all layers; its saved layer was invalid. Autobuild is off.") +
                Unavailable(Projection);
            if (!PlacementEnabled) Status += $" Placement is disabled. Press {Config.PlacementKey.Value} or enable it in Build.";
        }

        private static string Unavailable(BlueprintProjection projection)
        {
            if (projection.MissingPrefabs == 0) return string.Empty;
            MissingPieces.Log(projection.Name, projection.MissingNames);
            return " " + MissingPieces.Status(projection.MissingNames);
        }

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

        public void Clear()
        {
            ResetProjection();
            Status = session.Clear(out var error) ? "Hologram cleared, including its saved placement." : error;
        }

        private void ResetProjection()
        {
            Mode = BuildMode.Assisted;
            assistance.SetProjection(null);
            Projection?.Dispose();
            Projection = null;
            document = null;
            mirrored = false;
            Materials.ClearChecks();
        }
        public void Dispose() { SaveSession(); ResetProjection(); SetVisible(false, false); chests.Dispose(); view.Dispose(); guard.Dispose(); assistance.Dispose(); controls.Dispose(); Selection.Dispose(); }
    }
}
