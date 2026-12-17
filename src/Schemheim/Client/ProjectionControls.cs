using System;
using HarmonyLib;
using UnityEngine;

namespace PlanBuild.Client
{
    // Consume the same wheel sample for both hammer rotation and camera zoom, regardless of Update order.
    internal sealed class ProjectionControls : IDisposable
    {
        private static ProjectionControls instance;
        private readonly Harmony harmony = new Harmony(PlanBuildPlugin.PluginGUID + ".positioning");
        private readonly Func<BlueprintProjection> activeProjection;
        private readonly Func<PositioningKeys> keys;
        private int lastFrame = -1;
        public static string Hints => (instance?.keys() ?? PositioningKeys.Default).Hints;
        public static bool Adjusting => instance != null && instance.Held;
        public bool Held => activeProjection() is BlueprintProjection projection && !projection.Locked && (Control || Alt);
        private bool Control => Pressed(keys().Move);
        private bool Alt => Pressed(keys().Height);
        private static bool Pressed(KeyCode key) => PositioningKeys.Held(key, Input.GetKey);

        public ProjectionControls(Func<BlueprintProjection> activeProjection, Func<PositioningKeys> keys)
        {
            this.activeProjection = activeProjection;
            this.keys = keys;
            instance = this;
            harmony.PatchAll(typeof(ProjectionControls));
        }

        // Read even when vanilla skips camera zoom and hammer rotation. The postfix below
        // handles this sample once; all later consumers in the frame receive zero.
        public void Update() { if (Held) ZInput.GetMouseScrollWheel(); }

        [HarmonyPostfix, HarmonyPatch(typeof(ZInput), nameof(ZInput.GetMouseScrollWheel))]
        private static void Scroll(ref float __result)
        {
            if (instance == null || !instance.Held) return;
            float wheel = __result;
            __result = 0;
            if (wheel == 0 || instance.lastFrame == Time.frameCount) return;
            instance.lastFrame = Time.frameCount;
            var projection = instance.activeProjection();
            float direction = Mathf.Sign(wheel);
            var keys = instance.keys();
            bool coarse = Pressed(keys.Coarse);
            bool control = instance.Control, alt = instance.Alt;
            if (control && alt) projection.Yaw = BlueprintRotation.Turn(projection.Yaw, (int)direction, coarse);
            else
            {
                var axis = Vector3.up;
                if (!alt && GameCamera.instance)
                {
                    var forward = Quaternion.Euler(0, GameCamera.instance.transform.eulerAngles.y, 0);
                    axis = forward * (Pressed(keys.Sideways) ? Vector3.right : Vector3.forward);
                }
                projection.Position += axis * direction * (coarse ? 1f : 0.1f);
            }
            ProjectionProgress.Refresh(projection);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ZInput), nameof(ZInput.GetButtonDown))]
        private static bool PreventModifierActions(string name, ref bool __result)
        {
            // Vanilla binds crouch to Ctrl and sit to X, the default move and sideways keys.
            // Runs for every button vanilla asks about, several times a frame: the name test goes first.
            if (name != "Crouch" && name != "Sit") return true;
            if (instance == null || !instance.Control || !instance.Held) return true;
            if (name == "Sit" && !Pressed(instance.keys().Sideways)) return true;
            __result = false;
            return false;
        }

        public void Dispose() { harmony.UnpatchSelf(); instance = null; }
    }
}
