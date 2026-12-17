using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace PlanBuild.Client
{
    internal sealed class HammerAssistance : IDisposable
    {
        private static HammerAssistance instance;
        private static HammerTarget ghostTarget;
        private readonly Harmony harmony = new Harmony(PlanBuildPlugin.PluginGUID + ".hammer");
        private readonly AutoBuilder autoBuilder = new AutoBuilder();
        private BuildMode mode;
        private BlueprintProjection projection;
        private BlueprintSelection selection;
        private HammerTarget target => (selection as BlueprintSelection.Hammer)?.Target;
        // Omit a hologram mesh only when the game's own placement preview represents it.
        public BlueprintProjection.ProjectedPiece AimedPiece => Active(Player.m_localPlayer) &&
            Player.m_localPlayer.TakeInput() && !Hud.IsPieceSelectionVisible() ? selection?.Planned : null;
        public BlueprintProjection.ProjectedPiece PreviewPiece => target != null && target.RecipeKnown &&
            target.Player.m_placementGhost &&
            target.Player.GetSelectedPiece() == target.Piece ? target.Planned : null;
        private string status = HammerTool.Equip;
        // The hammer's own state comes first: see HammerTool.
        public string Status { get => (Ready ? ToolNote(Player.m_localPlayer) : null) ?? status; private set => status = value; }

        private static string ToolNote(Player player)
        {
            if (!player || player != Player.m_localPlayer) return null;
            var held = player.GetRightItem();
            bool holding = held?.m_dropPrefab?.name == "Hammer";
            bool wornHammer(ItemDrop.ItemData item) => item?.m_dropPrefab?.name == "Hammer" &&
                item.m_shared.m_useDurability && item.m_durability <= 0f;
            return HammerTool.Note(holding, holding && wornHammer(held),
                !holding && player.GetInventory() != null && player.GetInventory().GetAllItems().Any(wornHammer));
        }
        public bool Ready { get; private set; }

        // A press time long past, so Valheim sees no recent place or remove click.
        internal const float NoPress = -9999f;

        // The world's free-build key; false while the world is torn down.
        internal static bool FreeBuild(Piece piece) => ZoneSystem.instance && ZoneSystem.instance.GetGlobalKey(piece.FreeBuildKey());

        public HammerAssistance()
        {
            instance = this;
            try
            {
                harmony.PatchAll(typeof(HammerAssistance));
                Ready = true;
            }
            catch (Exception ex)
            {
                try { harmony.UnpatchSelf(); }
                catch (Exception unpatch) { Jotunn.Logger.LogError($"Cannot undo partial hammer patches: {unpatch}"); }
                Status = "Hammer assistance could not load for this game version. Holograms still work; check the BepInEx log.";
                Jotunn.Logger.LogError($"Cannot patch hammer placement: {ex}");
            }
        }

        public void SetProjection(BlueprintProjection value, BuildMode buildMode = BuildMode.Assisted)
        {
            if (projection == value && mode == buildMode) return;
            projection = value;
            mode = buildMode;
            selection = null;
            autoBuilder.Reset();
            HideGhost(Player.m_localPlayer);
        }

        // A placement the player is nowhere near must not take the hammer. See AssistanceRange.
        private static bool InRange(BlueprintProjection projection, Player player) => projection != null && player && AssistanceRange.InRange(
            player.transform.position, projection.Position, projection.Radius, player.m_maxPlaceDistance);

        private bool Holding(Player player) => player && player == Player.m_localPlayer && !player.IsDead() &&
            player.GetRightItem()?.m_dropPrefab?.name == "Hammer";

        // A finished blueprint has nothing to target and draws nothing, so assistance must stand
        // down rather than hold the hammer on Repair. See AssistanceWork.
        private bool Active(Player player) => Ready && projection != null && Holding(player) &&
            InRange(projection, player) && projection.HasWork;

        // The planner suspends assistance while open, so describe its placement directly.
        public string PauseReason(BlueprintProjection placement, Player player)
        {
            if (!Ready) return Status;
            if (placement == null || !Holding(player)) return null;
            if (!InRange(placement, player))
                return "Out of range. Move closer to use hammer assistance.";
            if (!placement.HasWork)
                return placement.Layers.Selected.HasValue
                    ? "Selected layers are built. Choose Next or All layers to continue."
                    : "Blueprint is built. Hammer assistance is off; disable the placement when done.";
            return null;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Player), "UpdatePlacement")]
        private static bool SelectPiece(Player __instance, bool takeInput, out bool __state)
        {
            __state = false;
            if (instance == null || __instance != Player.m_localPlayer) return true;
            if (ProjectionControls.Adjusting)
            {
                instance.selection = null;
                __instance.m_placePressedTime = HammerAssistance.NoPress;
                __instance.m_removePressedTime = HammerAssistance.NoPress;
                if (__instance.m_placementGhost) __instance.m_placementGhost.SetActive(false);
                if (__instance.m_placementMarkerInstance) __instance.m_placementMarkerInstance.SetActive(false);
                return false;
            }
            if (!instance.Active(__instance) || !takeInput || Hud.IsPieceSelectionVisible())
            {
                instance.selection = null;
                return true;
            }
            if (instance.mode == BuildMode.Automatic && (ZInput.GetButton("Remove") ||
                ZInput.GetButton("JoyRemove") || ZInput.GetButton("JoyAltKeys")))
            {
                instance.selection = null;
                return true;
            }
            if (instance.mode == BuildMode.Automatic)
            {
                var next = instance.autoBuilder.Find(instance.projection, __instance);
                instance.selection = next == null ? null : new BlueprintSelection.Hammer(next);
            }
            else instance.selection = HammerTarget.Find(instance.projection, __instance);
            if (instance.selection is BlueprintSelection.Guide guide)
            {
                instance.Status = guide.Reason;
                SelectRepair(__instance);
                return true;
            }
            var selected = instance.target;
            if (selected == null)
            {
                instance.Status = instance.mode == BuildMode.Automatic
                    ? (instance.autoBuilder.IdleReason ?? "Waiting for a nearby buildable piece, materials or stamina.") + (instance.autoBuilder.GaveUp > 0
                        ? $" Left {instance.autoBuilder.GaveUp} {(instance.autoBuilder.GaveUp == 1 ? "piece" : "pieces")} alone that fell after {AutoBuildQueue.MaxPlacements} placements; build what holds {(instance.autoBuilder.GaveUp == 1 ? "it" : "them")} first."
                        : "")
                    : "Aim at a missing piece within hammer reach.";
                SelectRepair(__instance);
                return true;
            }
            string recipeError = selected.RecipeError();
            if (recipeError != null)
            {
                instance.Status = recipeError;
                SelectRepair(__instance);
                return true;
            }
            if (!selected.HasInventoryResources())
            {
                instance.Status = Localization.instance.Localize(selected.Piece.m_name) + ": missing materials in your inventory.";
                SelectRepair(__instance);
                return true;
            }
            if (HammerAssistance.FreeBuild(selected.Piece) || !selected.RequirementsMet)
            {
                instance.Status = Localization.instance.Localize(selected.Piece.m_name) + ": " +
                    (HammerAssistance.FreeBuild(selected.Piece)
                        ? "disable the world's free-build setting to use hammer assistance."
                        : "check the required crafting station and recipe requirements.");
                SelectRepair(__instance);
                return true;
            }
            if (__instance.GetSelectedPiece() != selected.Piece && !__instance.SetSelectedPiece(selected.Piece))
            {
                instance.Status = Localization.instance.Localize(selected.Piece.m_name) +
                    ": the hammer could not select this recipe. Reopen its build menu and try again.";
                SelectRepair(__instance);
                return true;
            }
            instance.Status = "Click to build " + Localization.instance.Localize(selected.Piece.m_name);
            if (instance.mode != BuildMode.Automatic) return true;
            instance.Status = "Next: " + Localization.instance.Localize(selected.Piece.m_name);
            if (!instance.autoBuilder.TryAttempt(__instance)) return true;
            // Validate first, then queue one ordinary hammer click. UpdatePlacement remains
            // responsible for placement, materials, stamina, durability and the tool cooldown.
            __instance.UpdatePlacementGhost(false);
            if (__instance.m_placementStatus != Player.PlacementStatus.Valid)
            {
                instance.Status = PlacementFeedback.Describe(__instance.m_placementStatus);
                return true;
            }
            __instance.m_placePressedTime = Time.time;
            __state = true;
            instance.Status = "Autobuilding " + Localization.instance.Localize(selected.Piece.m_name);
            return true;
        }

        private static void SelectRepair(Player player)
        {
            // Update vanilla's selected recipe as well as hiding its old preview. Avoid
            // recreating the repair selection every frame while a target stays blocked.
            if (player.GetSelectedPiece()?.m_repairPiece != true && player.m_buildPieces)
            {
                var repair = player.m_buildPieces.m_pieces.Where(prefab => prefab)
                    .Select(prefab => prefab.GetComponent<Piece>()).FirstOrDefault(piece => piece && piece.m_repairPiece);
                if (repair && !player.SetSelectedPiece(repair))
                    Jotunn.Logger.LogWarning("The hammer could not select Repair after clearing a blueprint recipe.");
            }
            HideGhost(player);
        }

        private static void HideGhost(Player player)
        {
            if (!player) return;
            player.m_placePressedTime = HammerAssistance.NoPress;
            if (player.m_placementGhost) player.m_placementGhost.SetActive(false);
            if (player.m_placementMarkerInstance) player.m_placementMarkerInstance.SetActive(false);
        }

        [HarmonyTranspiler, HarmonyPatch(typeof(Player), "UpdatePlacement")]
        private static IEnumerable<CodeInstruction> GuardSelectedRecipe(IEnumerable<CodeInstruction> instructions)
        {
            var getPiece = AccessTools.Method(typeof(PieceTable), nameof(PieceTable.GetSelectedPiece));
            var code = instructions.ToList();
            if (code.Count(instruction => instruction.Calls(getPiece)) != 1)
                throw new InvalidOperationException("UpdatePlacement no longer reads one build recipe; assistance was disabled.");
            foreach (var instruction in code)
            {
                yield return instruction;
                if (!instruction.Calls(getPiece)) continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(HammerAssistance), nameof(BuildRecipe)));
            }
        }

        private static Piece BuildRecipe(Piece recipe, Player player)
        {
            if (instance == null || !instance.Active(player)) return recipe;
            // A blocked blueprint click must not repair a real piece behind it.
            // Restore ordinary repair clicks once no blueprint object is targeted.
            if (recipe && recipe.m_repairPiece) return instance.selection == null ? recipe : null;
            var selected = instance.target;
            return selected != null && selected.RecipeKnown && selected.Piece == recipe && !selected.Planned.Completed &&
                instance.projection.Layers.Contains(selected.Planned.Entry.posY) ? recipe : null;
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(Player), "UpdatePlacement")]
        private static void ClearAutoClick(Player __instance, bool __state)
        {
            // An early return (for example, opening the hammer menu) must not leave a queued click.
            if (__state) __instance.m_placePressedTime = HammerAssistance.NoPress;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece))]
        private static bool CheckBuild(Player __instance, Piece piece, ref bool __result)
        {
            if (instance == null || !instance.Active(__instance)) return true;
            var selected = instance.target;
            ProjectionProgress.Refresh(instance.projection);
            string error = null;
            if (selected == null || selected.Piece != piece || selected.Planned.Completed ||
                !instance.projection.Layers.Contains(selected.Planned.Entry.posY))
                error = "Aim at a missing blueprint piece to build it.";
            else if (selected.RecipeError() is string recipeError)
                error = recipeError;
            else if (HammerAssistance.FreeBuild(piece))
                error = "Hammer assistance requires resource costs. Disable the world's free-build setting first.";
            else if (selected.MissingMaterialsError() is string missingMaterials)
                error = missingMaterials;
            else if (!selected.RequirementsMet)
                error = "Check the required crafting station and recipe requirements.";
            if (error == null) return true;
            __result = false;
            __instance.Message(MessageHud.MessageType.Center, error);
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece))]
        private static void Built(Player __instance, bool __result)
        {
            if (__result && instance != null && instance.Active(__instance) && instance.target != null)
                instance.target.Planned.State = PieceState.Built;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Player), "UpdatePlacementGhost")]
        private static void BeginGhost(Player __instance, out HammerTarget __state)
        {
            __state = ghostTarget;
            ghostTarget = null;
            if (instance == null || !instance.Active(__instance)) return;
            var selected = instance.target;
            if (selected == null || !selected.RecipeKnown || selected.Planned.Completed || !instance.projection.Layers.Contains(selected.Planned.Entry.posY) ||
                __instance.GetSelectedPiece() != selected.Piece ||
                !__instance.m_placementGhost) return;
            ghostTarget = selected;
            __instance.m_placementGhost.transform.SetPositionAndRotation(selected.Position, selected.Rotation);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Player), "UpdatePlacementGhost")]
        private static void EndGhost(Player __instance)
        {
            if (instance == null || !instance.Active(__instance)) return;
            if (ghostTarget == null)
            {
                __instance.m_placementStatus = Player.PlacementStatus.Invalid;
                if (__instance.m_placementGhost) __instance.m_placementGhost.SetActive(false);
                return;
            }
            // Vanilla hides the ghost on a ray miss. Keep the selected blueprint visible,
            // retaining its invalid status and native invalid-placement material.
            __instance.m_placementGhost.SetActive(true);
            __instance.m_placementGhost.transform.SetPositionAndRotation(ghostTarget.Position, ghostTarget.Rotation);
            string name = Localization.instance.Localize(ghostTarget.Piece.m_name);
            if (__instance.m_placementStatus != Player.PlacementStatus.Valid)
                instance.Status = name + ": " + PlacementFeedback.Describe(__instance.m_placementStatus);
            else if (HammerAssistance.FreeBuild(ghostTarget.Piece))
                instance.Status = name + ": disable the world's free-build setting to use hammer assistance.";
            else if (!ghostTarget.HasInventoryResources())
                instance.Status = name + ": missing materials in your inventory.";
            else if (!ghostTarget.RequirementsMet)
                instance.Status = name + ": check the required crafting station and recipe requirements.";
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(Player), "UpdatePlacementGhost")]
        private static void ClearGhost(HammerTarget __state) => ghostTarget = __state;

        [HarmonyPrefix, HarmonyPatch(typeof(Player), "PieceRayTest")]
        private static bool BlueprintSurface(Player __instance, bool water, ref Vector3 point, ref Vector3 normal,
            ref Piece piece, ref Heightmap heightmap, ref Collider waterSurface, ref bool __result)
        {
            if (ghostTarget == null || ghostTarget.Player != __instance) return true;
            point = Vector3.zero;
            normal = Vector3.zero;
            piece = null;
            heightmap = null;
            waterSurface = null;
            __result = ghostTarget.TrySurface(water, out var hit);
            if (__result)
            {
                point = hit.point;
                normal = hit.normal;
                piece = hit.collider.GetComponentInParent<Piece>();
                heightmap = hit.collider.GetComponent<Heightmap>();
                if (hit.collider.gameObject.layer == LayerMask.NameToLayer("Water")) waterSurface = hit.collider;
            }
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Player), "PieceRayTest")]
        private static void CheckSurface(Player __instance, ref Vector3 point, ref bool __result)
        {
            if (ghostTarget == null || ghostTarget.Player != __instance || !__result) return;
            // Preserve vanilla's real surface normal, terrain, water and support piece. Only move
            // the placement point when the hit surface actually touches the projected geometry.
            if (!ghostTarget.NearSurface(point) || Vector3.Distance(__instance.m_eye.position, point) >=
                __instance.m_maxPlaceDistance + ghostTarget.Piece.m_extraPlacementDistance)
            {
                __result = false;
                instance.Status = "No reachable surface touches this piece. Move closer or build its foundation first.";
                return;
            }
            point = ghostTarget.Position;
        }

        [HarmonyTranspiler, HarmonyPatch(typeof(Player), "UpdatePlacementGhost")]
        private static IEnumerable<CodeInstruction> AlignGhost(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var position = AccessTools.PropertySetter(typeof(Transform), nameof(Transform.position));
            var rotation = AccessTools.PropertySetter(typeof(Transform), nameof(Transform.rotation));
            int positions = 0, rotations = 0;
            foreach (var instruction in code)
            {
                if (instruction.operand is MethodInfo method && method.DeclaringType == typeof(Transform) &&
                    (method.Name == "SetPositionAndRotation" || method.Name == "SetLocalPositionAndRotation" ||
                     method.Name == "set_localPosition" || method.Name == "set_localRotation"))
                    throw new InvalidOperationException("UpdatePlacementGhost uses unsupported transform writes; assistance was disabled.");
                if (instruction.Calls(position))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(HammerAssistance), nameof(SetPosition));
                    positions++;
                }
                else if (instruction.Calls(rotation))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(HammerAssistance), nameof(SetRotation));
                    rotations++;
                }
            }
            if (positions == 0 || rotations == 0)
                throw new InvalidOperationException("UpdatePlacementGhost no longer sets position and rotation as expected; assistance was disabled.");
            return code;
        }

        // Keep the ghost aligned throughout the ORIGINAL validation routine, including checks
        // that happen before final snapping. Marker transforms and ordinary building are untouched.
        private static void SetPosition(Transform transform, Vector3 position)
        {
            transform.position = ghostTarget != null && transform == ghostTarget.Player.m_placementGhost.transform
                ? ghostTarget.Position : position;
        }

        private static void SetRotation(Transform transform, Quaternion rotation)
        {
            transform.rotation = ghostTarget != null && transform == ghostTarget.Player.m_placementGhost.transform
                ? ghostTarget.Rotation : rotation;
        }

        public void Dispose()
        {
            harmony.UnpatchSelf();
            projection = null;
            selection = null;
            ghostTarget = null;
            instance = null;
        }
    }
}
