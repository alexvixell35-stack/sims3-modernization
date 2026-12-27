namespace Ts3Fixes
{
    // Rules of inventorybuffsweep / inventorybuffsweephh (InvBuffSweep.cs, docs/793), pure so tools/selftest/invbuffsweep
    // checks them offline. A buff EA adds paused while an item is in a Sim's inventory times out only after EA's remove
    // handler for that item ran; these rules decide what that handler would have done when the item is gone.
    public static class InvBuffSweepCore
    {
        // How EA's own remove handler releases the buff (one mode per table row in InvBuffSweep.cs).
        public const int kModeLatch = 0;      // Tiberium.OnRemoveFromInventory: no live buff -> RemoveElement(guid) (drops the pending
                                              // delayed add), live -> UnpauseBuff(guid) (its tuned timeout runs)
        public const int kModeUnpause = 1;    // Inventory.UpdateBuffCounters (DryingUp, no id): UnpauseBuff only; a pending add is left
        public const int kModeRemove = 2;     // store GoldenEgg / PvZSun: RemoveElement(guid), live or pending
        public const int kModeSrcUnpause = 3; // UpdateBuffCounters, per object id, inventory: true: UnpauseBuff(guid, id, true)
        public const int kModeSrcRemove = 4;  // UpdateBuffCounters CozyFire: RemoveElement(guid, id, true)
        public const int kModeHeldRemove = 5; // store LuckyCoin (WishingWell): added RUNNING (plain AddElement) on the add event,
                                              // RemoveElement(guid) on the remove event when no coin is left; live or pending

        public const int kNone = 0, kUnpause = 1, kDrop = 2, kKeep = 3;

        public static bool PerSource(int mode) { return mode == kModeSrcUnpause || mode == kModeSrcRemove; }

        // A live buff the row's item holds: paused, or for the plain-add row any live buff of the row (EA's remove handler
        // takes it whether its timeout runs or not).
        public static bool HoldsLive(int mode, bool livePaused) { return livePaused || mode == kModeHeldRemove; }

        // Whole-buff rows. live = the buff is on the Sim; liveOurs = its origin is the row's (a buff of the same guid from
        // another source is never touched); pending = a delayed add of the row's origin; present = an item of the row's
        // type is in an inventory the Sim carries or in its hands; near = another live source of the same buff is close
        // (PvZ sunflower broadcaster). Only a buff that is held paused by the item counts (any live one for kModeHeldRemove).
        public static int Decide(int mode, bool live, bool liveOurs, bool livePaused, bool pending, bool present, bool near)
        {
            if (PerSource(mode)) return kNone;
            if (live && !liveOurs) return kNone;
            if (mode == kModeUnpause && !live) return kNone;
            bool held = live ? HoldsLive(mode, livePaused) : pending;
            if (!held) return kNone;
            if (present || near) return kKeep;
            if (mode == kModeRemove || mode == kModeHeldRemove) return kDrop;
            return live ? kUnpause : kDrop;
        }

        // Per-source rows (EA's ref-counted inventory sources). inInventory / originOurs: the source was added by EA's
        // inventory path for this row; idPresent = the object with the source's id is in an inventory the Sim carries;
        // unaccounted = an item of the row's type is there whose id is not among the buff's sources (the same item may
        // hold the source under another id, e.g. after travel), so nothing is released.
        public static int DecideSource(int mode, bool inInventory, bool originOurs, bool idPresent, bool unaccounted)
        {
            if (!PerSource(mode) || !inInventory || !originOurs) return kNone;
            if (idPresent || unaccounted) return kKeep;
            return mode == kModeSrcRemove ? kDrop : kUnpause;
        }

        public const int kScopeNone = 0, kScopeGo = 2;
        // player = household or selected Sim: only with the hh variant, which acts only with the base.
        public static int Scope(bool player, bool on, bool hhOn)
        {
            if (!on) return kScopeNone;
            if (player) return hhOn ? kScopeGo : kScopeNone;
            return kScopeGo;
        }
    }
}
// mutant: ["foreign buff released","if (live && !liveOurs) return kNone;",""]
// mutant: ["item present ignored","if (present || near) return kKeep;","if (near) return kKeep;"]
// mutant: ["another source ignored","if (idPresent || unaccounted) return kKeep;","if (idPresent) return kKeep;"]
// mutant: ["household without the hh switch","if (player) return hhOn ? kScopeGo : kScopeNone;","if (player) return kScopeGo;"]
// mutant: ["hh switch alone acts","if (!on) return kScopeNone;","if (!on && !hhOn) return kScopeNone;"]
