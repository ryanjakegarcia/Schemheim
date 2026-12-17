using System;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PlanBuild.Client
{
    internal sealed class PlannerWindow : IDisposable
    {
        private enum Tab { Build, Blueprints, Materials, Capture }
        private readonly ClientPlanner planner;
        private readonly BlueprintMaterialsHud materialHud;
        private GameObject root;
        private PlannerPresentation presentation;
        private GameObject hud;
        private Text hudText;
        private readonly Vector3[] hudCorners = new Vector3[4];
        private GameObject[] pages;
        private Button[] tabs;
        private Button[] modes;
        private GameObject buildControls;
        private Text buildTitle, modeDescription, layerLabel, positionLabel, positionHints, status;
        private Text placementToggle, hudToggle, verifyToggle, restrictToggle, layerModeToggle;
        private Button rangeShrink, rangeGrow, undoMove;
        private Slider layerHeight;
        private ScrollRect library;
        // A parked placement is deleted on the second click, so one stray click cannot lose it.
        private string armedDelete;
        private InputField filter;
        private Text favouriteFilter;
        private Text recentToggle;
        // PROPOSED: the Recent order is a toggle for this game session, not a saved setting.
        private LibraryOrder order;
        private bool recentFirst => order == LibraryOrder.Recent;
        // Recent entries still in the library, as of the last list refresh; read by the detail line.
        private IReadOnlyList<RecentBlueprints.Entry> recentShown = Array.Empty<RecentBlueprints.Entry>();
        private readonly BlueprintBrowser browser = new BlueprintBrowser();
        private readonly List<LibraryRow> rows = new List<LibraryRow>();
        private readonly List<string> visiblePaths = new List<string>();
        private const float RowHeight = 56;
        private Text tagLabel;
        private InputField tagInput;
        private Button tagSave;
        private string tagTarget;
        private int shownTagsRevision = -1;
        // The row under the pointer, whose details replace the hint under the list.
        private string hoveredPath;
        private string shownHover;
        private static readonly Color BadgeColor = new Color(1f, 0.45f, 0.35f);
        private Text lockToggle;
        // Material swap: the chosen from/to pair in MaterialSwap.Directions.
        private Text swapLabel;
        private int swapDirection;
        private Text exportButton, saveButton;
        private MaterialsPanel materials;
        private CapturePanel capture;
        private string listedFiles;
        private string shownAges;
        // Labels of the parked rows on screen, updated in place as distances and ages change.
        private sealed class ParkedRow { public ClientPlanner.ParkedPlacement Parked; public Text Label; }
        private readonly List<ParkedRow> parkedRows = new List<ParkedRow>();
        // Pooled rows (config "Pool blueprint rows", experimental): a fixed set of row objects, rebound to
        // other blueprints as the list scrolls, instead of one set of objects per blueprint.
        // PROPOSED: 16 rows plus 2 above and 2 below the window; the 342 px viewport shows about 7.
        private const int PoolRows = 16, PoolOverscan = 2;
        private sealed class PooledRow
        {
            public GameObject Root;
            public RectTransform Rect;
            public RawImage Picture;
            public Text Name, Detail, Badge, Star;
            public Color StarColor;
            public int Item = RowPool.NoItem;
            // The bound blueprint; callbacks read these when clicked, so they never act on an older one.
            public string Path, FileName;
            // The pointer is over this row's name button, so the hover follows the row when it is rebound.
            public bool Inside;
            public int Revision = -1, TagsRevision = -1;
        }
        private RowPool pool;
        private GameObject poolHeader, poolBody;
        private readonly List<PooledRow> pooledRows = new List<PooledRow>();
        private string[] pooledPaths = Array.Empty<string>(), pooledNames = Array.Empty<string>();
        private bool[] pooledFavourite = Array.Empty<bool>();
        // Whether the list on screen was built pooled: the setting is read at each rebuild.
        private bool pooledList;
        private float nextRefresh;
        // Piece counts for the Build tab, recounted a few times a second instead of every frame.
        private float nextCount;
        private BlueprintProjection countedFor;
        private string countedLayer;
        private int builtCount, wrongPieceCount, wrongRotationCount, layerTotal, layerBuilt;
        private Tab selected = Tab.Build;
        public bool CaptureVisible => selected == Tab.Capture;
        public void SelectCapture() { if (root) Select(Tab.Capture); else selected = Tab.Capture; }

        public PlannerWindow(ClientPlanner planner)
        {
            this.planner = planner;
            materialHud = new BlueprintMaterialsHud(() => hud && hud.activeInHierarchy ? planner.HoveredPiece : null);
        }

        public void Update()
        {
            if (!GUIManager.CustomGUIFront) return;
            if (!root) Create();
            presentation.Update(planner.Visible, GUIManager.CustomGUIFront.GetComponent<RectTransform>().rect);
            bool showHud = planner.Config.ShowHud.Value && !presentation.Present && planner.HasHudActivity && Player.m_localPlayer.TakeInput();
            hud.SetActive(showHud);
            if (showHud)
            {
                if (planner.Selection.Editing)
                {
                    var selection = planner.Selection;
                    string size = selection.TryBounds(out var box) ? $" | {box.Width:0.0} × {box.Height:0.0} × {box.Depth:0.0} m" : "";
                    hudText.text = $"Capture | adjusting corner {selection.SelectedCorner}{size} | {planner.Config.ToggleKey.Value}: review and save\n{selection.Status}\n{CaptureSelection.Hints}";
                }
                else
                {
                    string mode = ModeName(planner.Mode);
                    string layer = planner.Projection.Layers.Describe();
                    string detail = planner.HoverDescription ?? (planner.Mode == BuildMode.Guide ? "Hologram only. Select and place pieces yourself." : planner.BuildStatus);
                    string restricted = planner.PlacementRestricted ? " | restricted" : "";
                    hudText.text = $"{detail}\n{mode}{restricted} | {layer} | {planner.Config.ToggleKey.Value}: planner";
                    if (ProjectionControls.Adjusting) hudText.text += "\n" + ProjectionControls.Hints;
                }
                PositionHud();
            }
            if (!planner.Visible) return;
            if (selected == Tab.Blueprints) UpdateRows();
            hudToggle.text = $"{(planner.Config.ShowHud.Value ? "Hide HUD" : "Show HUD")} ({planner.Config.HudKey.Value})";
            RefreshBuild();
            status.text = planner.Status;
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.5f;
            if (selected == Tab.Blueprints) RefreshLibrary();
            if (selected == Tab.Materials) materials.Refresh();
            if (selected == Tab.Capture) capture.Refresh();
        }

        private void PositionHud()
        {
            var canvas = GUIManager.CustomGUIFront.GetComponent<RectTransform>();
            var rect = hud.GetComponent<RectTransform>();
            float width = Mathf.Min(640, canvas.rect.width - 32);
            hudText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width - 24);
            float height = hudText.preferredHeight + 12;
            hudText.rectTransform.sizeDelta = new Vector2(width - 24, height - 8);
            rect.sizeDelta = new Vector2(width, height);

            float bottom = canvas.rect.yMin + 115;
            var vanilla = Hud.instance;
            if (vanilla && vanilla.m_buildHud.activeInHierarchy)
            {
                // Follow the real build UI so changes to UI scale or recipe layout
                // cannot put our status over the game's name, description or costs.
                Clear(vanilla.m_buildSelection.rectTransform);
                Clear(vanilla.m_pieceDescription.rectTransform);
                Clear(vanilla.m_buildIcon.rectTransform);
                foreach (var requirement in vanilla.m_requirementItems)
                    Clear(requirement.GetComponent<RectTransform>());
            }
            float horizontal = 0;
            if (vanilla && vanilla.m_staminaBar2Root && vanilla.m_staminaBar2Root.gameObject.activeInHierarchy)
            {
                // Reserve the bar's space even while it fades, keeping status steady as
                // stamina changes. Prefer moving beside it over moving toward the crosshair.
                vanilla.m_staminaBar2Root.GetWorldCorners(hudCorners);
                var lower = canvas.InverseTransformPoint(hudCorners[0]);
                var upper = canvas.InverseTransformPoint(hudCorners[2]);
                if (bottom < upper.y + 12 && bottom + height > lower.y - 12 &&
                    canvas.rect.center.x + width / 2 > lower.x - 12 && canvas.rect.center.x - width / 2 < upper.x + 12)
                {
                    float right = upper.x + 12 + width / 2;
                    if (right + width / 2 <= canvas.rect.xMax - 16)
                        horizontal = right - canvas.rect.center.x;
                    else
                        bottom = upper.y + 12;
                }
            }
            rect.anchoredPosition = new Vector2(horizontal, bottom - canvas.rect.yMin);

            void Clear(RectTransform occupied)
            {
                if (!occupied || !occupied.gameObject.activeInHierarchy) return;
                occupied.GetWorldCorners(hudCorners);
                foreach (var corner in hudCorners)
                    bottom = Mathf.Max(bottom, canvas.InverseTransformPoint(corner).y + 12);
            }
        }

        private void Create()
        {
            // Jotunn rebuilds CustomGUIFront on every scene change, destroying the old window and every
            // row in it: forget them so the new window builds its own (a stale pool threw every frame).
            ForgetPool();
            rows.Clear();
            parkedRows.Clear();
            var gui = GUIManager.Instance;
            root = gui.CreateWoodpanel(GUIManager.CustomGUIFront.transform, new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, 700, 680, false);
            root.name = "Schemheim planner";
            presentation = new PlannerPresentation(root);
            PlannerWidgets.Label(root.transform, "Schemheim", 28, 12, 360, 46, 32, true);
            hudToggle = PlannerWidgets.Button(root.transform, "Hide HUD", 396, 20, 164, planner.ToggleHud).GetComponentInChildren<Text>();
            PlannerWidgets.Button(root.transform, "Close", 572, 20, 100, () => planner.SetVisible(false));
            tabs = new Button[4];
            pages = new GameObject[4];
            for (int i = 0; i < tabs.Length; i++)
            {
                Tab tab = (Tab)i;
                tabs[i] = PlannerWidgets.Button(root.transform, tab.ToString(), 28 + i * 164, 70, 152, () => Select(tab));
                pages[i] = PlannerWidgets.Group(root.transform, 28, 124, PlannerWidgets.ContentWidth, 484);
            }
            CreateBuild(pages[0].transform);
            CreateLibrary(pages[1].transform);
            materials = new MaterialsPanel(planner, pages[2].transform);
            capture = new CapturePanel(planner, pages[3].transform);
            status = PlannerWidgets.Label(root.transform, "", 28, 620, PlannerWidgets.ContentWidth, 46, 16);
            hud = PlannerWidgets.Group(GUIManager.CustomGUIFront.transform, 0, 0, 820, 118);
            var rect = hud.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0);
            rect.anchoredPosition = new Vector2(0, 115);
            var background = hud.AddComponent<Image>();
            background.color = new Color(0, 0, 0, 0.72f);
            background.raycastTarget = false;
            hudText = PlannerWidgets.Label(hud.transform, "", 12, 4, 796, 110, 17);
            hudText.alignment = TextAnchor.MiddleCenter;
            listedFiles = null;
            Select(planner.Projection == null ? Tab.Blueprints : selected);
        }

        private void Select(Tab tab)
        {
            selected = tab;
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].SetActive(i == (int)tab);
                tabs[i].interactable = i != (int)tab;
            }
            nextRefresh = 0;
        }

        private static string ModeName(BuildMode mode) => mode == BuildMode.Guide ? "Preview only" :
            mode == BuildMode.Automatic ? "Autobuild ON" : "Click to build";

        private void CreateBuild(Transform parent)
        {
            buildTitle = PlannerWidgets.Label(parent, "", 0, 0, PlannerWidgets.ContentWidth, 48, 18, true);
            buildControls = PlannerWidgets.Group(parent, 0, 58, PlannerWidgets.ContentWidth, 426);
            var body = buildControls.transform;
            modes = new Button[3];
            for (int i = 0; i < 3; i++)
            {
                BuildMode mode = (BuildMode)i;
                modes[i] = PlannerWidgets.Button(body, mode == BuildMode.Automatic ? "Autobuild" : ModeName(mode),
                    i * 216, 0, 210, () => planner.SetMode(mode));
            }
            modeDescription = PlannerWidgets.Label(body, "", 0, 42, PlannerWidgets.ContentWidth, 48);
            layerLabel = PlannerWidgets.Label(body, "", 0, 100, PlannerWidgets.ContentWidth, 30, 18, true);
            PlannerWidgets.Button(body, "Bottom", 0, 138, 120, () => planner.Projection.Layers.Bottom());
            PlannerWidgets.Button(body, "Previous", 130, 138, 120, () => planner.Projection.Layers.Move(-1));
            PlannerWidgets.Button(body, "Next", 260, 138, 120, () => planner.Projection.Layers.Move(1));
            PlannerWidgets.Button(body, "All layers", 390, 138, 120, () => planner.Projection.Layers.All());
            layerModeToggle = PlannerWidgets.Button(body, "Single", 520, 138, 124, () => planner.Projection.Layers.NextMode()).GetComponentInChildren<Text>();
            PlannerWidgets.Label(body, "Layer height", 0, 184, 130, 30);
            layerHeight = PlannerWidgets.Slider(body, 140, 184, 340, BlueprintLayers.MinHeight, BlueprintLayers.MaxHeight, BlueprintLayers.DefaultHeight,
                value => planner.Projection?.Layers.SetHeight(Mathf.Round(value * 2) / 2));
            rangeShrink = PlannerWidgets.Button(body, "Top -", 490, 184, 74, () => planner.Projection.Layers.MoveEnd(-1));
            rangeGrow = PlannerWidgets.Button(body, "Top +", 570, 184, 74, () => planner.Projection.Layers.MoveEnd(1));
            positionLabel = PlannerWidgets.Label(body, "", 0, 224, 396, 30, 18, true);
            undoMove = PlannerWidgets.Button(body, "Undo move", 406, 220, 114, planner.UndoMove);
            lockToggle = PlannerWidgets.Button(body, "Unlocked", 530, 220, 114, planner.ToggleLock).GetComponentInChildren<Text>();
            positionHints = PlannerWidgets.Label(body, ProjectionControls.Hints, 0, 256, PlannerWidgets.ContentWidth, 42, 16);
            // Four to a row: their labels shrink to fit.
            var placement = PlannerWidgets.Button(body, "Disable placement", 0, 300, 155,
                () => planner.SetPlacementEnabled(!planner.PlacementEnabled));
            placementToggle = placement.GetComponentInChildren<Text>();
            foreach (var button in new[] { placement, PlannerWidgets.Button(body, "Move to my feet", 163, 300, 155, planner.MoveToFeet),
                PlannerWidgets.Button(body, "Fit to ground", 326, 300, 155, planner.FitToGround),
                PlannerWidgets.Button(body, "Clear hologram", 489, 300, 155, planner.Clear) })
                PlannerWidgets.ShrinkToFit(button);
            // PROPOSED: four to a row so Export and its format cycle (">") fit beside Save as blueprint.
            // The rows end at 420 of 426, so Save remaining shares the save button: its own ">" switches between
            // a full copy and only the pieces not built yet, the same way Export switches format.
            var export = PlannerWidgets.Button(body, "Export .vbuild", 326, 342, 109, () => planner.ExportBlueprint(planner.ExportFormat));
            exportButton = export.GetComponentInChildren<Text>();
            var save = PlannerWidgets.Button(body, "Save as blueprint", 163, 342, 109, () =>
            { if (planner.SaveRemainingOnly) planner.SaveRemaining(); else planner.SaveCopy(); });
            saveButton = save.GetComponentInChildren<Text>();
            foreach (var button in new[] { PlannerWidgets.Button(body, "Snap to target", 0, 342, 155, planner.SnapToTarget),
                save, PlannerWidgets.Button(body, ">", 278, 342, 40, planner.CycleSaveScope), export,
                PlannerWidgets.Button(body, ">", 441, 342, 40, planner.CycleExportFormat),
                PlannerWidgets.Button(body, "Mirror left/right", 489, 342, 155, planner.Mirror) })
                PlannerWidgets.ShrinkToFit(button);
            // PROPOSED layout: four to a row so material swap fits beside the overlay toggles. The colour
            // legend that sat here is in the status line Verify overlay writes when switched on.
            var verify = PlannerWidgets.Button(body, "Verify overlay: on", 0, 384, 155, planner.ToggleVerification);
            var restrict = PlannerWidgets.Button(body, "Restrict placement: off", 163, 384, 155, planner.ToggleRestriction);
            verifyToggle = verify.GetComponentInChildren<Text>();
            restrictToggle = restrict.GetComponentInChildren<Text>();
            var swapChoice = PlannerWidgets.Button(body, MaterialSwap.Directions[0].Label, 326, 384, 155, () =>
                swapDirection = (swapDirection + 1) % MaterialSwap.Directions.Count);
            swapLabel = swapChoice.GetComponentInChildren<Text>();
            var swap = PlannerWidgets.Button(body, "Swap & save", 489, 384, 155, () =>
                planner.SwapMaterials(MaterialSwap.Directions[swapDirection].From, MaterialSwap.Directions[swapDirection].To));
            foreach (var button in new[] { verify, restrict, swapChoice, swap }) PlannerWidgets.ShrinkToFit(button);
        }

        private void RefreshBuild()
        {
            var projection = planner.Projection;
            buildControls.SetActive(projection != null);
            if (projection == null)
            {
                buildTitle.text = "Choose a building from the Blueprints tab to start.";
                return;
            }
            var layers = projection.Layers;
            string layer = layers.Describe();
            if (projection != countedFor || layer != countedLayer || Time.unscaledTime >= nextCount)
            {
                countedFor = projection;
                countedLayer = layer;
                nextCount = Time.unscaledTime + 0.25f;
                builtCount = projection.Count(PieceState.Built);
                wrongPieceCount = projection.Count(PieceState.WrongPiece);
                wrongRotationCount = projection.Count(PieceState.WrongRotation);
                layerTotal = layerBuilt = 0;
                foreach (var piece in projection.Pieces)
                {
                    if (!layers.Contains(piece.Entry.posY)) continue;
                    layerTotal++;
                    if (piece.Completed) layerBuilt++;
                }
            }
            int wrongPiece = wrongPieceCount, wrongRotation = wrongRotationCount;
            // Two lines in a 48 px title: list only the counts that are not zero.
            string Count(int value, string label) => value > 0 ? $" | {value} {label}" : "";
            string verification = projection.ShowVerification
                ? Count(wrongPiece, "wrong piece") + Count(wrongRotation, "wrong rotation") + Count(projection.Extras.Count, "extra") : "";
            string ground = projection.GroundSummary.Length > 0 ? " | " + projection.GroundSummary : "";
            buildTitle.text = $"{projection.Name}{ground}\n{builtCount}/{projection.Pieces.Count} built{verification}" +
                Count(projection.MissingPrefabs, "unavailable") + Count(projection.UnsupportedCount, "unsupported");
            placementToggle.text = planner.PlacementEnabled ? "Disable placement" : "Enable placement";
            verifyToggle.text = planner.VerificationShown ? "Verify overlay: on" : "Verify overlay: off";
            restrictToggle.text = planner.PlacementRestricted ? "Restrict placement: on" : "Restrict placement: off";
            swapLabel.text = MaterialSwap.Directions[swapDirection].Label;
            for (int i = 0; i < modes.Length; i++) modes[i].interactable = planner.PlacementEnabled && i != (int)planner.Mode;
            modeDescription.text = !planner.PlacementEnabled
                ? $"Placement disabled: hologram and assistance are off. Press {planner.Config.PlacementKey.Value} or Enable placement to resume."
                : planner.Mode == BuildMode.Guide
                ? "Preview only: the hologram is a guide. Select and place hammer pieces yourself."
                : planner.AssistancePauseReason is string reason
                ? reason
                : planner.Mode == BuildMode.Automatic
                    ? $"Autobuild ON: walk with your hammer to place nearby pieces. {planner.Config.AutoBuildKey.Value} pauses it."
                    : "Click to build: aim at a hologram piece and click. Its recipe and position are selected for you.";
            layerLabel.text = $"{layer} | {layerBuilt}/{layerTotal} built | {layers.Height:0.0} m per layer";
            layerHeight.SetValueWithoutNotify(layers.Height);
            layerModeToggle.text = $"Mode: {BlueprintLayers.ModeName(layers.Mode)}";
            rangeShrink.interactable = rangeGrow.interactable = layers.Mode == LayerMode.Range && layers.Selected.HasValue;
            lockToggle.text = projection.Locked ? "Locked" : "Unlocked";
            saveButton.text = planner.SaveRemainingOnly ? "Save remaining" : "Save as blueprint";
            exportButton.text = planner.ExportFormat == ExportFormat.BuildShare ? "Export .vbuild" : "Export IH";
            positionHints.text = projection.Locked ? "Position locked. Click Locked to move the hologram again." : ProjectionControls.Hints;
            positionLabel.text = $"Height {projection.Position.y:0.0} m | rotation {projection.Yaw:0.#}°";
            undoMove.interactable = planner.CanUndoMove && !projection.Locked;
        }

        private void CreateLibrary(Transform parent)
        {
            PlannerWidgets.Label(parent, "Choose a blueprint", 0, 0, 330, 30, 22, true);
            PlannerWidgets.Button(parent, "New blueprint", 350, 0, 162, SelectCapture);
            PlannerWidgets.Button(parent, "Refresh", 524, 0, 120, planner.Refresh);
            PlannerWidgets.Button(parent, "Open folder", 0, 48, 162, planner.OpenBlueprintFolder);
            // PROPOSED: "Favourites only" types the search token tag:favourite (and removes it again) rather than
            // being a separate filter, so it combines with other words and the search box shows what is applied.
            // PROPOSED: the order button (was "Recent first") sits between the search box (narrowed from 338 to 254 px) and
            // "Favourites only": 174-428, 436-516 and 524-644, so the row still ends at 644.
            filter = PlannerWidgets.Input(parent, "Search name, folder or tag:wood", 174, 48, 254);
            filter.onValueChanged.AddListener(_ => { listedFiles = null; ShowFavouriteFilter(); });
            // The order button steps through LibraryOrder and names the order in use.
            var recent = PlannerWidgets.Button(parent, LibraryOrders.Name(order), 436, 48, 80, () =>
            {
                order = LibraryOrders.Next(order);
                ShowRecentToggle();
                if (tagTarget == null) ShowTagEditor(null);
                listedFiles = null;
                nextRefresh = 0;
            });
            PlannerWidgets.ShrinkToFit(recent);
            recentToggle = recent.GetComponentInChildren<Text>();
            var favourites = PlannerWidgets.Button(parent, "Favourites only", 524, 48, 120, () =>
            {
                filter.text = BlueprintFavourites.ToggleFilter(filter.text);
                nextRefresh = 0;
            });
            PlannerWidgets.ShrinkToFit(favourites);
            favouriteFilter = favourites.GetComponentInChildren<Text>();
            library = PlannerWidgets.Scroll(parent, 0, 96, PlannerWidgets.ContentWidth, 342);
            tagLabel = PlannerWidgets.Label(parent, "", 0, 446, 190, 36, 15);
            tagLabel.resizeTextForBestFit = true;
            tagLabel.resizeTextMinSize = 11;
            tagLabel.resizeTextMaxSize = 15;
            tagInput = PlannerWidgets.Input(parent, "Your tags, separated by spaces", 198, 446, 330);
            // Room for the most tags a blueprint can hold, so editing never cuts the list short.
            tagInput.characterLimit = BlueprintUserTags.MaxTagsPerBlueprint * (BlueprintTags.MaxTagLength + 1);
            tagSave = PlannerWidgets.Button(parent, "Save tags", 536, 446, 108, SaveTags);
            ShowTagEditor(null);
        }

        // One blueprint row: its thumbnail and the detail line are filled in as the browser reads the file.
        private sealed class LibraryRow
        {
            public string Path;
            public float Top;
            public RawImage Picture;
            public Text Detail;
            public Text Badge;
            public int Revision = -1, TagsRevision = -1;
        }

        // Reports the pointer entering and leaving a row. Only these two handlers, so scrolling and
        // dragging still reach the list (an EventTrigger would swallow them).
        private sealed class RowHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public Action<bool> Changed;
            public void OnPointerEnter(PointerEventData eventData) => Changed?.Invoke(true);
            public void OnPointerExit(PointerEventData eventData) => Changed?.Invoke(false);
        }

        private void Hover(string path, bool inside)
        {
            if (inside) hoveredPath = path;
            else if (hoveredPath == path) hoveredPath = null;
            ShowHover();
        }

        // The hovered blueprint's details in the line under the list, unless the tag editor is open there.
        private void ShowHover()
        {
            if (tagTarget != null || !tagLabel) return;
            var entry = hoveredPath == null ? null : browser.Get(hoveredPath);
            string key = entry == null ? null : $"{entry.Path}|{entry.Revision}";
            if (key == shownHover) return;
            shownHover = key;
            if (entry == null) { ShowTagEditor(null); return; }
            // Up to three lines; 48 px still ends above the status line at 620.
            tagLabel.rectTransform.sizeDelta = new Vector2(PlannerWidgets.ContentWidth, 48);
            tagLabel.text = entry.Details != null
                ? entry.Name + ": " + string.Join("\n", entry.Details.Lines())
                : entry.Name + ": " + Detail(entry);
        }

        private void ShowTagEditor(string name)
        {
            tagTarget = name;
            shownHover = null;
            bool editing = name != null;
            if (tagInput) { tagInput.gameObject.SetActive(editing); tagInput.text = editing ? string.Join(" ", browser.UserTags(name)) : ""; }
            if (tagSave) tagSave.gameObject.SetActive(editing);
            if (!tagLabel) return;
            tagLabel.rectTransform.sizeDelta = new Vector2(editing ? 190 : PlannerWidgets.ContentWidth, 36);
            tagLabel.text = editing ? "Tags for " + name
                : browser.UserTagsError.Length > 0 ? browser.UserTagsError
                : recentFirst && planner.Recent.Error.Length > 0 ? planner.Recent.Error
                : "Tags on a row adds your own tags; the star marks a favourite. Search tag:wood, piece:stone, pieces>100, by:name; -word hides.";
        }

        private void ShowFavouriteFilter()
        {
            if (favouriteFilter) favouriteFilter.text = BlueprintFavourites.Filtering(filter ? filter.text : "") ? "Show all" : "Favourites only";
        }

        private void ShowRecentToggle()
        {
            if (recentToggle) recentToggle.text = LibraryOrders.Name(order);
        }

        // The star on a row: adds or removes the user tag "favourite" through the tag sidecar.
        private void ToggleFavourite(string name)
        {
            var tags = BlueprintFavourites.Toggled(browser.UserTags(name));
            bool added = BlueprintFavourites.IsFavourite(tags);
            if (!browser.TrySetUserTags(name, string.Join(" ", tags), out var error))
            {
                if (!tagLabel) return;
                tagLabel.rectTransform.sizeDelta = new Vector2(tagTarget != null ? 190 : PlannerWidgets.ContentWidth, 36);
                tagLabel.text = error;
                return;
            }
            if (tagTarget == name) ShowTagEditor(name);
            else if (tagTarget == null && tagLabel)
            {
                shownHover = null;
                tagLabel.rectTransform.sizeDelta = new Vector2(PlannerWidgets.ContentWidth, 36);
                tagLabel.text = added ? $"{name} is a favourite: it is listed first." : $"{name} is no longer a favourite.";
            }
            shownTagsRevision = browser.UserTagsRevision;
            listedFiles = null;
            nextRefresh = 0;
        }

        // Star glyphs when the game font has them, otherwise plain text that still reads as on and off.
        private static string Star(Text label, bool favourite)
        {
            char glyph = favourite ? '\u2605' : '\u2606';
            if (label && label.font && label.font.HasCharacter(glyph)) return glyph.ToString();
            return favourite ? "*" : "+";
        }

        private void SaveTags()
        {
            if (tagTarget == null || !tagInput) return;
            string name = tagTarget;
            if (browser.TrySetUserTags(name, tagInput.text, out var error))
            {
                ShowTagEditor(null);
                if (tagLabel) tagLabel.text = $"Saved tags for {name}.";
                shownTagsRevision = browser.UserTagsRevision;
                listedFiles = null;
            }
            else if (tagLabel)
            {
                tagLabel.rectTransform.sizeDelta = new Vector2(190, 36);
                tagLabel.text = error;
            }
        }

        // Every frame on the Blueprints tab: read a few files, then fill in rows on screen.
        private void UpdateRows()
        {
            if (pooledList) { UpdatePooledRows(); return; }
            browser.Sync(planner.Config.Directory.Value, planner.Files, planner.FileNames);
            if (!library || !library.content || !library.viewport) return;
            float top = library.content.anchoredPosition.y;
            float bottom = top + library.viewport.rect.height;
            visiblePaths.Clear();
            foreach (var row in rows)
                if (row.Top + RowHeight >= top && row.Top <= bottom) visiblePaths.Add(row.Path);
            browser.Work(visiblePaths);
            if (tagTarget == null && shownTagsRevision != browser.UserTagsRevision) ShowTagEditor(null);
            shownTagsRevision = browser.UserTagsRevision;
            foreach (var row in rows)
            {
                var entry = browser.Get(row.Path);
                if (entry == null) continue;
                if (row.Detail && (row.Revision != entry.Revision || row.TagsRevision != browser.UserTagsRevision))
                {
                    row.Revision = entry.Revision;
                    row.TagsRevision = browser.UserTagsRevision;
                    row.Detail.text = Detail(entry);
                    if (row.Badge) row.Badge.text = entry.Details?.Badge ?? "";
                    // The file may have changed: drop the old picture so the new one is fetched.
                    if (row.Picture) row.Picture.texture = null;
                }
                if (!row.Picture) continue;
                bool visible = row.Top + RowHeight >= top && row.Top <= bottom;
                if (visible && !row.Picture.texture) row.Picture.texture = browser.Texture(entry);
                // A texture evicted from the cache is destroyed: hide it rather than draw a white square.
                row.Picture.enabled = row.Picture.texture;
            }
            if (hoveredPath != null) ShowHover();
        }

        private string Detail(BlueprintBrowser.Entry entry)
        {
            string tags = string.Join(", ", browser.Tags(entry.Path));
            string what = entry.State == BlueprintBrowser.State.Ready ? entry.Details?.RowLine ?? $"{entry.Pieces} pieces"
                : entry.State == BlueprintBrowser.State.TooLarge ? "Over 8 MB: no preview"
                : entry.State == BlueprintBrowser.State.Failed ? "Cannot read: no preview"
                : entry.State == BlueprintBrowser.State.Skipped ? "Library too large to preview"
                : "Reading...";
            if (recentFirst && RecentBlueprints.LoadedAt(recentShown, entry.Name) is DateTime loaded)
                what += " | loaded " + TimeAgo.Describe(DateTime.UtcNow - loaded);
            return tags.Length > 0 ? $"{what} | {tags}" : what;
        }

        private void RefreshLibrary()
        {
            string query = filter ? filter.text : "";
            browser.Sync(planner.Config.Directory.Value, planner.Files, planner.FileNames);
            ShowFavouriteFilter();
            bool Favourite(int i) => BlueprintFavourites.IsFavourite(browser.UserTags(planner.FileNames[i]));
            BlueprintDetails Details(int i) => browser.Get(planner.Files[i])?.Details;
            long? Ticks(int i) => browser.Get(planner.Files[i])?.Ticks;
            var matched = BlueprintFilter.Apply(Enumerable.Range(0, planner.Files.Length), i => planner.FileNames[i],
                i => browser.Tags(planner.Files[i]), Details, query);
            var files = BlueprintFavourites.SortFirst(LibraryOrders.Sort(matched, order, Details, Ticks), Favourite).ToList();
            var now = DateTime.UtcNow;
            // Recent blueprints, newest first, above the favourites; names gone from this library are left out here only.
            recentShown = recentFirst ? RecentBlueprints.Present(planner.Recent.Entries, planner.FileNames) : Array.Empty<RecentBlueprints.Entry>();
            if (recentFirst) files = RecentBlueprints.SortFirst(files, i => planner.FileNames[i], recentShown).ToList();
            string Loaded(int i) => recentFirst && RecentBlueprints.LoadedAt(recentShown, planner.FileNames[i]) is DateTime loaded
                ? "@" + TimeAgo.Describe(now - loaded) : "";
            var parkedShown = BlueprintFilter.Apply(planner.Parked, parked => parked.Name, query).ToList();
            var feet = Player.m_localPlayer ? Player.m_localPlayer.transform.position : (Vector3?)null;
            string Age(ClientPlanner.ParkedPlacement parked) => parked.SavedUtc.HasValue ? ", " + TimeAgo.Describe(now - parked.SavedUtc.Value) : "";
            string Away(ClientPlanner.ParkedPlacement parked) => parked.Position.HasValue && feet.HasValue
                ? $"{Vector3.Distance(feet.Value, parked.Position.Value):0} m away" : "";
            string Detail(ClientPlanner.ParkedPlacement parked)
            {
                string where = Away(parked), age = Age(parked);
                return where.Length > 0 ? $"  ({where}{age})" : age.Length > 0 ? $"  ({age.Substring(2)})" : "";
            }
            // Parked distances and ages change as the player walks, so they update their labels in place
            // instead of being in the signature, which would rebuild every row twice a second.
            // Recent ages change every minute, so they redraw the detail lines in place; only which rows
            // are recent (and so their order) goes in the signature.
            string ages = string.Join("\n", files.Select(Loaded));
            if (ages != shownAges)
            {
                shownAges = ages;
                foreach (var listed in rows) listed.Revision = -1;
                foreach (var pooled in pooledRows) pooled.Revision = -1;
            }
            string signature = string.Join("\n", files.Select(i => planner.Files[i] + (Favourite(i) ? "*" : "") + (Loaded(i).Length > 0 ? "@" : ""))) + "\n|" +
                string.Join("\n", parkedShown.Select(parked => parked.Path + (parked.Position.HasValue ? "@" : ""))) + "\n|" + armedDelete;
            bool pooling = planner.Config.PoolRows.Value;
            // Switching the setting rebuilds the list the other way within half a second.
            if (pooling) signature += "\n|pooled";
            if (signature == listedFiles)
            {
                foreach (var shown in parkedRows)
                {
                    if (!shown.Label) continue;
                    string text = "Resume " + shown.Parked.Name + Detail(shown.Parked);
                    if (shown.Label.text != text) shown.Label.text = text;
                }
                return;
            }
            listedFiles = signature;
            if (pooling) { RebuildPooled(files, Favourite, ParkedBlock, query); return; }
            ForgetPool();
            PlannerWidgets.Clear(library.content);
            rows.Clear();
            parkedRows.Clear();
            float y = ParkedBlock(library.content);
            float ParkedBlock(Transform content)
            {
                float at = 4;
                if (parkedShown.Count == 0) return at;
                PlannerWidgets.Label(content, "Parked placements: resume one to build it again", 8, at, 600, 30, 17, true);
                at += 36;
                foreach (var parked in parkedShown)
                {
                    var resume = PlannerWidgets.Button(content, "Resume " + parked.Name + Detail(parked), 4, at, 500,
                        () => { armedDelete = null; planner.Resume(parked); if (planner.Projection != null) Select(Tab.Build); });
                    resume.interactable = parked.Position.HasValue;
                    PlannerWidgets.ShrinkToFit(resume);
                    parkedRows.Add(new ParkedRow { Parked = parked, Label = resume.GetComponentInChildren<Text>() });
                    bool armed = armedDelete == parked.Path;
                    PlannerWidgets.Button(content, armed ? "Confirm" : "Delete", 512, at, 104, () =>
                    {
                        if (armedDelete == parked.Path) { armedDelete = null; planner.DeleteParked(parked); }
                        else armedDelete = parked.Path;
                    });
                    at += 44;
                }
                PlannerWidgets.Label(content, "Blueprints", 8, at + 4, 600, 30, 17, true);
                return at + 40;
            }
            int row = 0;
            foreach (int index in files)
            {
                string file = planner.Files[index];
                string name = planner.FileNames[index];
                float top = y + row++ * RowHeight;
                var picture = PlannerWidgets.Picture(library.content, 4, top + 4, 48);
                // PROPOSED: the star takes the right end of the name button (500 to 530), above the badge
                // line, so the Tags button and the 644 px width stay as they were.
                var open = PlannerWidgets.Button(library.content, name, 60, top + 2, 434,
                    () => { armedDelete = null; if (planner.Load(file)) Select(Tab.Build); }, 30);
                PlannerWidgets.ShrinkToFit(open);
                open.gameObject.AddComponent<RowHover>().Changed = inside => Hover(file, inside);
                var detail = PlannerWidgets.Label(library.content, "", 66, top + 32, 352, 22, 14);
                var badge = PlannerWidgets.Label(library.content, "", 422, top + 32, 108, 22, 14);
                detail.resizeTextForBestFit = true;
                detail.resizeTextMinSize = 11;
                detail.resizeTextMaxSize = 14;
                badge.alignment = TextAnchor.MiddleRight;
                badge.color = BadgeColor;
                bool favourite = Favourite(index);
                var star = PlannerWidgets.Button(library.content, "", 500, top + 2, 30, () => ToggleFavourite(name), 30);
                var starLabel = star.GetComponentInChildren<Text>();
                starLabel.text = Star(starLabel, favourite);
                if (favourite) starLabel.color = PlannerWidgets.Gold;
                PlannerWidgets.Button(library.content, "Tags", 538, top + 10, 78, () => ShowTagEditor(name));
                rows.Add(new LibraryRow { Path = file, Top = top, Picture = picture, Detail = detail, Badge = badge });
            }
            if (hoveredPath != null && !rows.Any(listed => listed.Path == hoveredPath)) Hover(hoveredPath, false);
            if (row == 0) EmptyMessage(library.content, y, query);
            library.content.sizeDelta = new Vector2(0, Math.Max(100, y + Math.Max(row * RowHeight, 94) + 4));
            if (tagTarget != null && !files.Any(i => planner.FileNames[i] == tagTarget)) ShowTagEditor(null);
        }

        private void EmptyMessage(Transform content, float y, string query) =>
            PlannerWidgets.Label(content, planner.Files.Length > 0
                ? $"No blueprints match \"{query.Trim()}\". Clear the filter to see all {planner.Files.Length}." +
                    (browser.Complete ? "" : " Tags are still being read.")
                : "No blueprints yet. Choose New blueprint to capture a building, or add .blueprint or .vbuild files to your blueprint folder and refresh.", 8, y + 4, 592, 90);

        // The list on screen is about to be built row by row: the pooled objects go with it.
        private void ForgetPool()
        {
            pooledList = false;
            pool = null;
            poolHeader = poolBody = null;
            pooledRows.Clear();
            pooledPaths = pooledNames = Array.Empty<string>();
            pooledFavourite = Array.Empty<bool>();
        }

        private void RebuildPooled(List<int> files, Func<int, bool> favourite, Func<Transform, float> parkedBlock, string query)
        {
            if (!pooledList || !poolBody || !poolHeader)
            {
                // First pooled build, or the list was built row by row: make the pooled rows once.
                PlannerWidgets.Clear(library.content);
                rows.Clear();
                pooledRows.Clear();
                poolHeader = PlannerWidgets.Group(library.content, 0, 0, PlannerWidgets.ContentWidth, 0);
                poolHeader.name = "Planner list header";
                poolBody = PlannerWidgets.Group(library.content, 0, 0, PlannerWidgets.ContentWidth, 0);
                poolBody.name = "Planner pooled rows";
                pool = new RowPool(PoolRows + 2 * PoolOverscan, RowHeight, PoolOverscan);
                for (int i = 0; i < pool.Size; i++) pooledRows.Add(CreatePooledRow(poolBody.transform));
                pooledList = true;
            }
            else PlannerWidgets.Clear(poolHeader.transform);
            parkedRows.Clear();
            float y = parkedBlock(poolHeader.transform);
            pooledPaths = files.Select(i => planner.Files[i]).ToArray();
            pooledNames = files.Select(i => planner.FileNames[i]).ToArray();
            pooledFavourite = files.Select(favourite).ToArray();
            pool.Reset(files.Count, y);
            if (files.Count == 0) EmptyMessage(poolHeader.transform, y, query);
            library.content.sizeDelta = new Vector2(0, pool.ContentHeight);
            if (hoveredPath != null && Array.IndexOf(pooledPaths, hoveredPath) < 0) Hover(hoveredPath, false);
            if (tagTarget != null && Array.IndexOf(pooledNames, tagTarget) < 0) ShowTagEditor(null);
            // Bind and fill now so the old rows never show for a frame under the new list.
            LayoutPool();
            FillPooledRows();
        }

        private PooledRow CreatePooledRow(Transform parent)
        {
            var row = new PooledRow { Root = PlannerWidgets.Group(parent, 0, 0, PlannerWidgets.ContentWidth, RowHeight) };
            row.Root.name = "Planner blueprint row";
            row.Rect = row.Root.GetComponent<RectTransform>();
            var at = row.Root.transform;
            // The same layout as a row built for one blueprint, measured from the row's top.
            row.Picture = PlannerWidgets.Picture(at, 4, 4, 48);
            var open = PlannerWidgets.Button(at, "", 60, 2, 434, () =>
            {
                if (row.Path == null) return;
                armedDelete = null;
                if (planner.Load(row.Path)) Select(Tab.Build);
            }, 30);
            PlannerWidgets.ShrinkToFit(open);
            row.Name = open.GetComponentInChildren<Text>();
            open.gameObject.AddComponent<RowHover>().Changed = inside =>
            {
                row.Inside = inside;
                if (row.Path != null) Hover(row.Path, inside);
            };
            row.Detail = PlannerWidgets.Label(at, "", 66, 32, 352, 22, 14);
            row.Badge = PlannerWidgets.Label(at, "", 422, 32, 108, 22, 14);
            row.Detail.resizeTextForBestFit = true;
            row.Detail.resizeTextMinSize = 11;
            row.Detail.resizeTextMaxSize = 14;
            row.Badge.alignment = TextAnchor.MiddleRight;
            row.Badge.color = BadgeColor;
            var star = PlannerWidgets.Button(at, "", 500, 2, 30, () => { if (row.FileName != null) ToggleFavourite(row.FileName); }, 30);
            row.Star = star.GetComponentInChildren<Text>();
            row.StarColor = row.Star.color;
            PlannerWidgets.Button(at, "Tags", 538, 10, 78, () => { if (row.FileName != null) ShowTagEditor(row.FileName); });
            row.Root.SetActive(false);
            return row;
        }

        // Rebinds only the pooled rows whose blueprint changed with the scroll position or the list.
        private void LayoutPool()
        {
            if (pool == null || !library || !library.content || !library.viewport) return;
            var changed = pool.Layout(library.content.anchoredPosition.y, library.viewport.rect.height);
            foreach (int slot in changed) Bind(pooledRows[slot], pool.ItemAt(slot));
        }

        private void Bind(PooledRow row, int item)
        {
            string previous = row.Path;
            row.Item = item;
            if (item == RowPool.NoItem || item >= pooledPaths.Length)
            {
                row.Item = RowPool.NoItem;
                row.Path = row.FileName = null;
                // A hidden row gets no pointer exit, so let go of its hover here.
                if (row.Inside && previous != null) Hover(previous, false);
                row.Inside = false;
                row.Root.SetActive(false);
                return;
            }
            row.Path = pooledPaths[item];
            row.FileName = pooledNames[item];
            row.Rect.anchoredPosition = new Vector2(0, -pool.ItemTop(item));
            row.Name.text = row.FileName;
            bool favourite = pooledFavourite[item];
            row.Star.text = Star(row.Star, favourite);
            row.Star.color = favourite ? PlannerWidgets.Gold : row.StarColor;
            row.Detail.text = "";
            row.Badge.text = "";
            row.Revision = row.TagsRevision = -1;
            row.Picture.texture = null;
            row.Picture.enabled = false;
            if (!row.Root.activeSelf) row.Root.SetActive(true);
            // The pointer stays put while the list scrolls under it: the hover moves to the new blueprint.
            if (row.Inside && previous != row.Path)
            {
                if (previous != null) Hover(previous, false);
                Hover(row.Path, true);
            }
        }

        // Every frame on the Blueprints tab with pooled rows: the same work as UpdateRows, for about 20 rows.
        private void UpdatePooledRows()
        {
            browser.Sync(planner.Config.Directory.Value, planner.Files, planner.FileNames);
            if (pool == null || !library || !library.content || !library.viewport) return;
            LayoutPool();
            visiblePaths.Clear();
            for (int item = pool.FirstVisible; item < pool.EndVisible && item < pooledPaths.Length; item++)
                visiblePaths.Add(pooledPaths[item]);
            browser.Work(visiblePaths);
            if (tagTarget == null && shownTagsRevision != browser.UserTagsRevision) ShowTagEditor(null);
            shownTagsRevision = browser.UserTagsRevision;
            FillPooledRows();
            if (hoveredPath != null) ShowHover();
        }

        // Detail, badge and thumbnail for the bound rows, refreshed when the file or the tags change.
        private void FillPooledRows()
        {
            foreach (var row in pooledRows)
            {
                if (row.Path == null) continue;
                var entry = browser.Get(row.Path);
                if (entry == null) continue;
                if (row.Revision != entry.Revision || row.TagsRevision != browser.UserTagsRevision)
                {
                    row.Revision = entry.Revision;
                    row.TagsRevision = browser.UserTagsRevision;
                    row.Detail.text = Detail(entry);
                    row.Badge.text = entry.Details?.Badge ?? "";
                    // The file may have changed: drop the old picture so the new one is fetched.
                    row.Picture.texture = null;
                }
                if (pool.Visible(row.Item) && !row.Picture.texture) row.Picture.texture = browser.Texture(entry);
                // A texture evicted from the cache is destroyed: hide it rather than draw a white square.
                row.Picture.enabled = row.Picture.texture;
            }
        }

        public void Hide() { presentation?.Hide(); if (hud) hud.SetActive(false); }
        public void Dispose()
        {
            materialHud.Dispose();
            browser.Dispose();
            if (root) UnityEngine.Object.Destroy(root);
            if (hud) UnityEngine.Object.Destroy(hud);
        }
    }
}
