namespace Ts3Fixes
{
    // Game-independent rules of fairywingsnull, ghostreturnalarm and rewardoccultswap (OccultGuards.cs, docs/2095).
    // Self-check: tools/selftest/occultguards.
    public static class OccultGuardsCore
    {
        public const int kEa = 0;     // EA's body unchanged
        public const int kFix = 1;    // switch on: the guarded path
        public const int kWould = 2;  // switch off: EA's body, counted

        // fairywingsnull: EA's OccultFairy.ShowHumanAndHideTrueForm calls mWings.Start() with no null test.
        // mutant: ["guard with wings","if (!wingsNull) return kEa;",""]
        public static int Wings(bool on, bool wingsNull)
        {
            if (!wingsNull) return kEa;
            return on ? kFix : kWould;
        }

        // ghostreturnalarm: Urnstone.GhostToSim; the held mGhostAlarm is the ghost's "Return To Grave" alarm when the
        // global alarm manager knows it (the urn's own alarms live in its lot's manager).
        // mutant: ["any handle","if (!valid || !inGlobal) return kEa;","if (!valid) return kEa;"]
        public static int GhostAlarm(bool on, bool valid, bool inGlobal)
        {
            if (!valid || !inGlobal) return kEa;
            return on ? kFix : kWould;
        }

        // rewardoccultswap: EA's RewardsManager.GiveRewards AddOccult case removes every occult, then calls AddOccultType.
        // True when that add must fail for a reason the removal does not change (EA's CanAdd chain: OccultBaseClass.CanAdd,
        // OccultVampire.CanBecomeVampire, the EP7 test of the werewolf / witch / fairy CanAdd). Types this rule does not
        // know: false (EA unchanged).
        // type: OccultTypes value; ep7: Supernatural installed; stylee: the Sim is a stylist's job target; proprietor: has the
        // Proprietor role; alien; ghost; pregnant.
        public const int kVampire = 4, kWerewolf = 0x40, kFairy = 0x100, kWitch = 0x200;
        // mutant: ["base test dropped","if (stylee || proprietor || alien) return true;",""]
        // mutant: ["pregnant werewolf refused","if (type == kVampire) return ghost || pregnant;","return ghost || pregnant;"]
        // mutant: ["ep7 ignored","return !ep7;","return false;"]
        public static bool AddWillFail(int type, bool ep7, bool stylee, bool proprietor, bool alien, bool ghost, bool pregnant)
        {
            if (type != kVampire && type != kWerewolf && type != kFairy && type != kWitch) return false;
            if (stylee || proprietor || alien) return true;
            if (type == kVampire) return ghost || pregnant;
            return !ep7;
        }
    }
}
