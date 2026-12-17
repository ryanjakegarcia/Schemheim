using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;

namespace PlanBuild.Client
{
    internal sealed partial class ClientPlanner : IDisposable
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
        // Hover still finds a hologram piece this far behind the first real surface the crosshair hits.
        private const float HoverReachPastObstacle = 0.15f;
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
        // Blueprints loaded lately, for the Recent order in the Blueprints tab.
        public RecentBlueprints Recent { get; }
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
            // PROPOSED: positioning keys work only with a build tool out, so a restored placement does not
            // take Ctrl (crouch) and Ctrl/Alt + wheel (camera zoom) away everywhere else.
            controls = new ProjectionControls(() => !Visible && Player.m_localPlayer &&
                !Player.m_localPlayer.IsDead() && Player.m_localPlayer.InPlaceMode() && Player.m_localPlayer.TakeInput() &&
                !Hud.IsPieceSelectionVisible() ? ActiveProjection : null, () => Config.Positioning);
            chests = new ChestObservation(Materials);
            guard = new PlacementGuard(() => Config.RestrictPlacement.Value ? ActiveProjection : null);
            Recent = RecentBlueprints.Load(Config.DataDirectory);
            if (Recent.Error.Length > 0) Jotunn.Logger.LogWarning(Recent.Error);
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
                Console.IsVisible() || (Chat.instance && Chat.instance.HasFocus()) || Typing();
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

        // PROPOSED: at most one support estimate every 2 s; it costs about 50 to 100 ms on a 10,000-piece build.
        private const float SupportInterval = 2f;
        private float nextSupport;

        // Raycasts the bottom layer only when the hologram moves, and every few seconds for terrain edits.
        private void UpdateGround()
        {
            if (groundFor != Projection || groundPosition != Projection.Position || groundYaw != Projection.Yaw ||
                Time.time >= nextGroundCheck)
            {
                groundFor = Projection;
                groundPosition = Projection.Position;
                groundYaw = Projection.Yaw;
                nextGroundCheck = Time.time + TerrainRecheck;
                Projection.GroundSummary = GroundCheck.Describe(ProjectionProgress.Ground(Projection));
            }
            // The estimate costs far more than the ground probe, so rerun it only when something it reads changed.
            // The signature is checked on every tick, not only with the terrain probe, so a placement updates
            // what autobuild prefers within seconds (it lagged up to 5 s, 5 to 10 placements in Automatic).
            string signature = $"{Projection.GetHashCode()}|{Projection.Position.x:R}|{Projection.Position.y:R}|{Projection.Position.z:R}|{Projection.Yaw:R}|{Projection.Count(PieceState.Built)}|" +
                $"{Projection.Extras.Count}|{Projection.GroundSummary}|{Piece.s_allPieces.Count}|{Config.EstimateSupport.Value}";
            if (signature == supportSignature) return;
            supportSignature = signature;
            supportPending = true;
        }

        // The support estimate walks every piece, so it waits until the player stops positioning.
        private void UpdateSupport()
        {
            if (!supportPending || controls.Held || Time.time < nextSupport) return;
            supportPending = false;
            nextSupport = Time.time + SupportInterval;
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
            if (Physics.Raycast(ray, out var obstacle, closest, player.m_placeRayMask)) closest = obstacle.distance + HoverReachPastObstacle;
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
                Player.m_localPlayer.m_placePressedTime = HammerAssistance.NoPress;
                Player.m_localPlayer.m_removePressedTime = HammerAssistance.NoPress;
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
        // A focused text box (search, tags, capture name) owns the keyboard: End moves its cursor, a letter
        // bound as the planner key is typed, and neither closes the planner.
        private static bool Typing()
        {
            var selected = UnityEngine.EventSystems.EventSystem.current ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
            var field = selected ? selected.GetComponent<UnityEngine.UI.InputField>() : null;
            return field && field.isFocused;
        }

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
                if (error.Length > 0) Status = error;
            }
            else Status = error;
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
            Status += TerrainNotApplied(document);
            if (!document.TerrainKept)
                Status += $" It is also over {BlueprintDocument.MaxTerrainLines} lines or 1 MB, so copies and saved placements leave it out.";
            if (document.SkippedRows > 0)
                Status += $" {document.SkippedRows} {(document.SkippedRows == 1 ? "row" : "rows")} under unknown # headers were skipped; check the file if pieces are missing." +
                    (document.UnknownKept ? " Copies keep them as read." : string.Empty);
            if (parked) { Status += " The previous placement is parked in Blueprints."; RefreshParked(); }
            RecordRecent(file);
            SaveSession();
            return true;
        }

        // A failed write never stops the load: it is reported in the status and the log.
        private void RecordRecent(string file)
        {
            string name = BlueprintLibrary.DisplayName(Config.Directory.Value, file);
            if (Recent.TryRecord(name, DateTime.UtcNow, out var error)) return;
            Status += " " + error;
            Jotunn.Logger.LogWarning(error);
        }

        // Costs of the unfinished pieces in this view, with the crafting station each one needs and the
        // Build tab's layer number for it.
        private IEnumerable<ShoppingList.Piece> UnfinishedPieces(bool selectedLayer)
        {
            if (Projection == null) yield break;
            foreach (var planned in Projection.Pieces.Where(piece => !piece.Completed &&
                (!selectedLayer || Projection.Layers.Contains(piece.Entry.posY))))
            {
                var piece = planned.Prefab.GetComponent<Piece>();
                if (!piece) continue;
                var costs = piece.m_resources.Where(resource => resource.m_resItem)
                    .Select(resource => new KeyValuePair<string, int>(resource.m_resItem.m_itemData.m_shared.m_name, resource.GetAmount(0)))
                    .ToList();
                yield return new ShoppingList.Piece(piece.m_craftingStation ? piece.m_craftingStation.m_name : null, costs,
                    Projection.Layers.OrdinalOf(planned.Entry.posY));
            }
        }

        public IReadOnlyList<MaterialChecklist.Row> MaterialRows(bool selectedLayer) =>
            Materials.Rows(UnfinishedPieces(selectedLayer).SelectMany(piece => piece.Costs),
                ChestObservation.Items(Player.m_localPlayer.GetInventory()));

        public void CopyShoppingList(bool selectedLayer)
        {
            if (Projection == null) { Status = "Load a blueprint before copying its shopping list."; return; }
            GUIUtility.systemCopyBuffer = ShoppingList.Text(Projection.Name, selectedLayer, UnfinishedPieces(selectedLayer),
                token => Localization.instance.Localize(token), Projection.Layers.RangeOf);
            Status = $"Shopping list for {Projection.Name} copied to the clipboard.";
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

        public void ExportLayerMaterials(bool selectedLayer)
        {
            if (Projection == null) { Status = "Load a blueprint before exporting its materials."; return; }
            var layers = ShoppingList.Layers(UnfinishedPieces(selectedLayer), Projection.Layers.RangeOf,
                token => Localization.instance.Localize(token));
            string directory = Path.Combine(Config.DataDirectory, "exports");
            string name = MaterialExport.FileName(Projection.Name, selectedLayer, DateTime.Now, byLayer: true);
            Status = MaterialExport.TryWrite(directory, name, MaterialExport.LayerCsv(layers), out var path, out var error)
                ? $"Materials by layer exported to {path}." : error;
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
            if (flipped.TerrainRows > 0) Status += " Its terrain section is not mirrored, so it is dropped from this placement and its copies.";
            if (flipped.SkippedRows > 0) Status += " Its sections under unknown # headers cannot be mirrored either, so they are dropped too.";
            SaveSession();
        }

        public void SaveCopy()
        {
            if (document == null) { Status = "Load a blueprint before saving a copy."; return; }
            if (!BlueprintLibrary.TryWriteCopy(Config.Directory.Value, document, mirrored ? "mirrored" : "copy", out var name, out var error))
            { Status = error; return; }
            Refresh();
            Status = $"Saved {name}.blueprint in your blueprint folder." + TerrainNotCopied();
        }

        // Copies keep the terrain section as read, unless a mirror dropped it or it was too large to keep.
        // Rows under unknown # headers are kept the same way; when they could not be, the save says so too.
        private string TerrainNotCopied()
        {
            string skipped = !document.UnknownKept
                ? $" {document.SkippedRows} {(document.SkippedRows == 1 ? "row" : "rows")} under unknown # headers {(document.SkippedRows == 1 ? "was" : "were")} not copied."
                : string.Empty;
            if (document.TerrainKept) return skipped;
            return (mirrored ? " Its terrain section was dropped, since terrain is not mirrored."
                : $" Its terrain section was left out: it is over {BlueprintDocument.MaxTerrainLines} lines or 1 MB, or a mirror dropped it.") + skipped;
        }

        // PROPOSED: Save as blueprint and Save remaining share one button, switched with the ">" beside it,
        // because the Build tab has no free row for a fifth save-like button.
        public bool SaveRemainingOnly { get; private set; }

        public void CycleSaveScope()
        {
            SaveRemainingOnly = !SaveRemainingOnly;
            Status = SaveRemainingOnly
                ? "Save remaining: writes only the pieces not built yet as a new blueprint. Click > for a full copy."
                : "Save as blueprint: writes the whole loaded blueprint as a new copy. Click > to save only what is left to build.";
        }

        // Writes the pieces not built yet as "<name> remaining.blueprint", keeping snap points and metadata.
        public void SaveRemaining()
        {
            if (document == null || Projection == null) { Status = "Load a blueprint before saving what is left to build."; return; }
            ProjectionProgress.Refresh(Projection);
            var result = RemainingPieces.Select(document.Pieces,
                Projection.Pieces.Where(piece => piece.Completed).Select(piece => piece.Entry));
            if (result.Outcome == RemainingPieces.Outcome.AllBuilt) { Status = RemainingPieces.Describe(result, document.Name, null); return; }
            var remaining = document.With(document.Name, result.Pieces, document.SnapPoints);
            if (!BlueprintLibrary.TryWriteCopy(Config.Directory.Value, remaining, "remaining", out var name, out var error))
            { Status = error; return; }
            Refresh();
            Status = RemainingPieces.Describe(result, document.Name, name) + TerrainNotCopied();
        }

        // PROPOSED: exports go to the "exports" folder beside the blueprint folder (with the material CSVs),
        // not into the blueprint folder, so the library does not list a second copy of the building.
        public ExportFormat ExportFormat { get; private set; } = ExportFormat.BuildShare;

        public void CycleExportFormat()
        {
            ExportFormat = BlueprintExport.Next(ExportFormat);
            Status = $"Export format: {BlueprintExport.Label(ExportFormat)}. Click Export to write the file.";
        }

        public void ExportBlueprint(ExportFormat format)
        {
            if (document == null) { Status = "Load a blueprint before exporting it."; return; }
            var result = BlueprintExport.Serialize(document, format);
            if (result.Exported == 0) { Status = $"No piece of {document.Name} can be written as {BlueprintExport.Label(format)}."; return; }
            string directory = Path.Combine(Config.DataDirectory, "exports");
            Status = BlueprintExport.TryWrite(directory, document.Name, format, result.Lines, out var path, out var error)
                ? BlueprintExport.Describe(result, format, path) : error;
        }

        // Saves a copy of the loaded blueprint with its from-family pieces swapped for the to-family ones.
        // The hologram itself is untouched, so a locked position does not matter here.
        public void SwapMaterials(string from, string to)
        {
            if (document == null) { Status = "Load a blueprint before swapping its materials."; return; }
            string source = MaterialSwap.DisplayName(from).ToLowerInvariant(), target = MaterialSwap.DisplayName(to).ToLowerInvariant();
            var result = MaterialSwap.Swap(document.Pieces, from, to,
                name => ZNetScene.instance && ZNetScene.instance.GetPrefab(name));
            string unavailable = result.Unavailable > 0 ? $" {result.Unavailable} had no {target} piece in this game and stayed {source}." : "";
            if (result.Swapped == 0)
            {
                Status = $"No {source} pieces with a {target} match in {document.Name}; nothing was saved.{unavailable}";
                return;
            }
            var swapped = document.With(document.Name, result.Pieces, document.SnapPoints);
            if (!BlueprintLibrary.TryWriteCopy(Config.Directory.Value, swapped, to, out var name, out var error))
            { Status = error; return; }
            Refresh();
            Status = $"Saved {name}.blueprint: {result.Swapped} pieces swapped to {target}, {result.Unchanged} left as they were.{unavailable}" +
                TerrainNotCopied();
        }

        public void ForgetChests() => chests.Dispose();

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
