namespace Ts3Fixes
{
    // Game-independent rules of the occult fixes (OccultFix.cs, docs/2036). Self-check: tools/selftest/occultfix.
    public static class OccultFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. vampcuretrait ----
        // After EA's RemoveOccultType(Vampire): the hidden trait goes when the Sim is no vampire any more and still has it
        // (EA's OnRemoval keeps it for a Sim that is not instantiated and for a child or teen).
        public static bool DropVampTrait(bool removedVampire, bool stillVampire, bool hasTrait)
        {
            return removedVampire && !stillVampire && hasTrait;
        }

        // ---- 4. werewolfvoice ----
        // When the Werewolf buff goes: the pitch EA saved is written back only while the Sim still has EA's wolf pitch (0,
        // set by the transformation that saved it) and EA did save one.
        public static bool RestorePitch(float pitch, float saved)
        {
            return pitch == 0f && saved != 0f && !float.IsNaN(saved) && !float.IsInfinity(saved);
        }

        // Transformation to human: EA writes its saved pitch back. A wolf form that never set EA's wolf pitch (Practice
        // Fight's) saved none, so the write is skipped.
        public static bool SkipEaPitch(float pitchAtRevert) { return pitchAtRevert != 0f; }

        // After EA's RemoveWerewolfFormEffects (armed by SkipEaPitch): the pitch held before it goes back when EA's write
        // changed it.
        public static bool PutPitchBack(bool armed, float before, float after) { return armed && after != before; }

        // ---- 5. zombiegohomehh ----
        // The go-home push after zombification is skipped for a selectable or active-household Sim only; every other Sim,
        // a household-less one included, keeps EA's push.
        public static bool SpareGoHome(bool on, bool selectable, bool activeHousehold) { return on && (selectable || activeHousehold); }

        // ---- 6. brainfreezechance ----
        // BuffZombieFreeze reads its two chances as percent (RandomChance: 0-100). A shipped value in (0, 1] is read as a
        // 0-1 fraction; any other value stays as shipped.
        public static float Percent(float shipped) { return shipped > 0f && shipped <= 1f ? shipped * 100f : shipped; }

        // ---- 9. mermaidtimer ----
        // SetupSimHandlers keeps the Diving Deficiency alarm when it is still pending and is this mermaid's own.
        public static bool KeepAlarm(bool valid, float minutesLeft, bool own) { return valid && minutesLeft > 0f && own; }

        // After EA's SetupSimHandlers ran with the field cleared (armed by KeepAlarm): the kept alarm goes back when it is
        // still pending, and EA's fresh alarm is then removed (a valid handle other than the kept one).
        public static bool PutAlarmBack(bool armed, bool oldPending) { return armed && oldPending; }
        public static bool RemoveFresh(bool putBack, bool freshValid, bool freshIsOld) { return putBack && freshValid && !freshIsOld; }
    }
}
// mutant: ["EA's wolf-pitch write kept", "public static bool PutPitchBack(bool armed, float before, float after) { return armed && after != before; }", "public static bool PutPitchBack(bool armed, float before, float after) { return false; }"]
// mutant: ["pitch written back unarmed", "public static bool PutPitchBack(bool armed, float before, float after) { return armed && after != before; }", "public static bool PutPitchBack(bool armed, float before, float after) { return after != before; }"]
// mutant: ["a gone alarm put back", "public static bool PutAlarmBack(bool armed, bool oldPending) { return armed && oldPending; }", "public static bool PutAlarmBack(bool armed, bool oldPending) { return armed; }"]
// mutant: ["EA's fresh alarm left beside the kept one", "return putBack && freshValid && !freshIsOld;", "return false;"]
// mutant: ["the kept alarm removed when EA hands it back", "return putBack && freshValid && !freshIsOld;", "return putBack && freshValid;"]
