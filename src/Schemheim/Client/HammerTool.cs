namespace PlanBuild.Client
{
    // What to say about the hammer itself. Hammer assistance runs inside the hammer's own placement
    // update, which stops when the hammer leaves the hand (Valheim puts a worn-out tool away), so the
    // last status would otherwise stay on screen, still saying "Autobuilding", with nothing happening.
    internal static class HammerTool
    {
        public const string Equip = "Equip a hammer and aim at a missing piece.";
        public const string WornInHand = "Your hammer is worn out. Repair it at a workbench to keep building.";
        public const string WornPutAway = "Your hammer wore out and was put away. Repair it at a workbench, then equip it.";

        // null: the hammer is in hand and usable, so the assistance's own status applies.
        public static string Note(bool holdingHammer, bool heldWorn, bool wornHammerInInventory)
        {
            if (holdingHammer) return heldWorn ? WornInHand : null;
            return wornHammerInInventory ? WornPutAway : Equip;
        }
    }
}
