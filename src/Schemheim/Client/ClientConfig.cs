using System.IO;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace PlanBuild.Client
{
    internal sealed class ClientConfig
    {
        public string DataDirectory { get; }
        public ConfigEntry<string> Directory { get; }
        public ConfigEntry<KeyCode> ToggleKey { get; }
        public ConfigEntry<KeyCode> AutoBuildKey { get; }
        public ConfigEntry<KeyCode> PlacementKey { get; }
        public ConfigEntry<KeyCode> HudKey { get; }
        public ConfigEntry<bool> ShowHud { get; }
        public ConfigEntry<bool> ShowVerification { get; }
        public ConfigEntry<bool> RestrictPlacement { get; }
        public ConfigEntry<float> HologramOpacity { get; }
        public ConfigEntry<bool> EstimateSupport { get; }
        public ConfigEntry<bool> PoolRows { get; }
        public ConfigEntry<KeyCode> MoveModifier { get; }
        public ConfigEntry<KeyCode> HeightModifier { get; }
        public ConfigEntry<KeyCode> SidewaysKey { get; }
        public ConfigEntry<KeyCode> LargeStepModifier { get; }
        private PositioningKeys? positioning;

        // The configured positioning keys, or the defaults when two are the same or one is unset.
        // Read inside input hooks many times a frame, so it is built once per settings change.
        public PositioningKeys Positioning => positioning ??= BuildPositioning();

        private PositioningKeys BuildPositioning()
        {
            var keys = new PositioningKeys(MoveModifier.Value, HeightModifier.Value, SidewaysKey.Value, LargeStepModifier.Value);
            if (!keys.Valid) Jotunn.Logger.LogWarning("Positioning keys must all be set and different (left and right Ctrl, Alt, Shift count as one). " +
                "Using Ctrl, Alt, X and Shift until they are fixed.");
            return keys.OrDefault();
        }

        public ClientConfig(ConfigFile config)
        {
            DataDirectory = ClientPaths.DataDirectory(Paths.ConfigPath);
            Directory = config.Bind("Client", "Blueprint directory",
                Path.Combine(DataDirectory, "blueprints"),
                "Local directory for .blueprint and .vbuild files. Nothing is uploaded to the server.");
            ToggleKey = config.Bind("Client", "Planner key", KeyCode.End, "Open or close the blueprint planner.");
            AutoBuildKey = config.Bind("Client", "Autobuild key", KeyCode.Home, "Toggle autobuild for the current blueprint while the planner is closed.");
            PlacementKey = config.Bind("Client", "Placement key", KeyCode.F7, "Enable or disable the current placement without clearing it. Disabling hides the hologram and stops build assistance.");
            HudKey = config.Bind("Client", "HUD key", KeyCode.F8, "Show or hide Schemheim's HUD while the planner is closed. Does not change placement or build mode.");
            ShowHud = config.Bind("Client", "Show HUD", true, "Show Schemheim's build status and shortcut hints. Hiding the HUD does not stop autobuild or hide the hologram.");
            ShowVerification = config.Bind("Client", "Verify overlay", true, "Tint hologram pieces that have the wrong piece (red) or rotation (orange) built at their spot, and show real pieces inside the blueprint that it does not contain (magenta). Missing pieces that would lack support once built are violet.");
            RestrictPlacement = config.Bind("Client", "Restrict placement", false, "Refuse ordinary hammer placements inside the loaded blueprint unless they match a missing blueprint piece. Pieces outside the blueprint are unaffected.");
            HologramOpacity = config.Bind("Client", "Hologram opacity", BlueprintProjection.DefaultOpacity,
                new ConfigDescription("Opacity of unbuilt hologram pieces. Lower values show more of the world behind them. Verifier tints keep their own opacity.",
                    new AcceptableValueRange<float>(0.05f, 0.9f)));
            EstimateSupport = config.Bind("Client", "Support estimate", true,
                "Estimate which hologram pieces would lack structural support once built: count them in the Build tab, tint them violet, and let autobuild build supports first. Turn off if it slows very large blueprints.");
            // PROPOSED: off by default until a playtest compares it with the full list.
            PoolRows = config.Bind("Client", "Pool blueprint rows", false,
                "Experimental: build only the rows on screen in the Blueprints tab. Faster for large libraries. " +
                "Takes effect within half a second while the tab is open (the list is rebuilt).");
            const string twins = " Ctrl, Alt, Shift and Cmd work from either side of the keyboard.";
            MoveModifier = config.Bind("Positioning", "Move modifier", KeyCode.LeftControl,
                "Hold with the mouse wheel to move the hologram forward and back. Hold with the height modifier to rotate it." + twins);
            HeightModifier = config.Bind("Positioning", "Height modifier", KeyCode.LeftAlt,
                "Hold with the mouse wheel to raise or lower the hologram." + twins);
            SidewaysKey = config.Bind("Positioning", "Sideways key", KeyCode.X,
                "Hold with the move modifier and the mouse wheel to move the hologram sideways.");
            LargeStepModifier = config.Bind("Positioning", "Large step modifier", KeyCode.LeftShift,
                "Hold while positioning for 1 m and 90° steps instead of 0.1 m and 22.5°." + twins);
            foreach (var entry in new[] { MoveModifier, HeightModifier, SidewaysKey, LargeStepModifier })
                entry.SettingChanged += (sender, args) => positioning = null;
        }
    }
}
