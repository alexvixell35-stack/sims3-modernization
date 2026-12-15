namespace Ts3Fixes
{
    // Game-independent rules of PlumbotFix1215.cs (docs/2058). Self-check: tools/selftest/botfix1215.
    public static class PlumbotFix1215Core
    {
        // botmovechip: a slot chip that is not the object installed under its name is a ghost (EA's AddTraitChip drops the old
        // same-name chip from the name table but leaves it in its slot).
        public static bool IsGhost(object slotChip, object installed) { return slotChip != null && !object.ReferenceEquals(slotChip, installed); }

        // EA's move fix-up adds a fresh Ability To Learn chip; skip it when one is installed already (ResetAllInstalledChips re-applied it).
        public static bool SkipAdd(bool on, bool installed) { return on && installed; }

        // brokeemotionmode: after EA's OnRemoval the Happy mode trait pair is set only when EA itself added the Happy mode buff now.
        public static bool SetHappyTrait(bool happyBefore, bool happyAfter) { return !happyBefore && happyAfter; }
    }
}
