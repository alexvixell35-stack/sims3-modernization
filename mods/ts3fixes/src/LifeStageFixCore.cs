using System;

// mutant: ["household Sim changed without the hh switch","return on && (hhOn || !player)","return on"]
// mutant: ["hh switch alone acts","return on && (hhOn","return (on || hhOn) && (hhOn"]
// mutant: ["Marryable given to a ghost","return !ghostAfter && !marryable","return !marryable"]
// mutant: ["teen counted stuck unmarryable","human && youngAdultOrOlder","human"]
// mutant: ["service Sim counted stuck unmarryable"," && !serviceSim",""]
// mutant: ["genie counted stuck unmarryable"," && !genie",""]
// mutant: ["vampire teen not re-added","(oldTeen || oldBaby) && vampire","oldBaby && vampire"]
// mutant: ["vampire teen gets the baby outfit","(oldBaby ? kVampireOutfit : 0)","kVampireOutfit"]
// mutant: ["mermaid toddler not re-added","if (newTeen || newToddler) f |= kMermaid;","if (newTeen) f |= kMermaid;"]
// mutant: ["twin draw not skipped","public static bool TwinSkip(bool genderSet) { return genderSet; }","public static bool TwinSkip(bool genderSet) { return false; }"]
// mutant: ["life fruit extension shrinks","ea < keep ? keep : ea","ea"]
// mutant: ["trip merge loses the gender","\"mGender\", ",""]
// mutant: ["super vampire teen kept","return elder && superVampire","return superVampire"]
// mutant: ["pet option 0 reported as rounded","days != 0 && ",""]
// mutant: ["lifespan text keeps the live chance","return ea - a + b;","return ea;"]
// mutant: ["half-life loop off","while (num < 0.5f);","while (num < 0.6f);"]
namespace Ts3Fixes
{
    // Game-independent rules of the life-stage fixes (LifeStageFix.cs, docs/2037). Self-check: tools/selftest/lifestagefix.
    public static class LifeStageFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. resurrectmarryable ----
        // After EA's Urnstone.GhostToSim: a Sim that is alive again gets Marryable back, as GhostToPlayableGhost gives it.
        public static bool MarryAfterGhost(bool ghostAfter, bool marryable) { return !ghostAfter && !marryable; }

        // The status count: a loaded, living human of young adult age or older with Contactable on and Marryable off.
        // Death clears both; GhostToSim puts back only Contactable. Service Sims (the Time Traveler sets the same two
        // flags) and genies (Marryable off while in the lamp) are left out. Counted, never repaired: nothing on a
        // resurrected Sim tells it apart (GhostToSim destroys the grave and clears the death type).
        public static bool StuckUnmarryable(bool alive, bool human, bool youngAdultOrOlder, bool marryable, bool contactable, bool serviceSim, bool genie)
        {
            return alive && human && youngAdultOrOlder && !marryable && contactable && !serviceSim && !genie;
        }

        // ---- 2. npcageoccult ----
        public const int kVampire = 1, kVampireOutfit = 2, kMermaid = 4, kTail = 8;

        // The occult block of EA's interactive AgeUp (after AgeTransitionCompleted), by the age before (oldBaby, oldTeen)
        // and after (newToddler, newTeen, newTeenOrAbove): a vampire baby or teen gets the vampire re-added (with its
        // outfit for a baby); a mermaid toddler or teen gets the mermaid re-added, a mermaid teen or older a new tail.
        public static int OccultSteps(bool oldBaby, bool oldTeen, bool newToddler, bool newTeen, bool newTeenOrAbove, bool vampire, bool mermaid)
        {
            int f = 0;
            if ((oldTeen || oldBaby) && vampire) f |= kVampire | (oldBaby ? kVampireOutfit : 0);
            if (mermaid)
            {
                if (newTeen || newToddler) f |= kMermaid;
                if (newTeenOrAbove) f |= kTail;
            }
            return f;
        }

        // ---- 3. twingenderdraw ----
        // Pregnancy.DetermineGenderOfBaby(Random) draws only while no gender is set. CreateNewborns makes a new
        // Random(mRandomGenSeed); after the doctor's reveal set the gender with the first draw of the same seed, baby 1
        // takes it without a draw and baby 2 gets that first draw again. One draw is used up when the gender is set.
        public static bool TwinSkip(bool genderSet) { return genderSet; }

        // EA's reveal and birth order for `babies` babies (true = female), with the fix or without it.
        public static bool[] Births(int seed, int babies, bool revealed, double offset, bool fix)
        {
            int g = 0;  // 0 none, 1 female, 2 male (mGender)
            if (revealed) g = new Random(seed).NextDouble() < 0.5 + offset ? 1 : 2;
            Random gen = new Random(seed);
            bool[] f = new bool[babies];
            for (int i = 0; i < babies; i++)
            {
                if (fix && TwinSkip(g != 0)) gen.NextDouble();
                if (g == 0) g = gen.NextDouble() < 0.5 + offset ? 1 : 2;
                f[i] = g == 1;
                g = 0;
            }
            return f;
        }

        // ---- 4. lifefruitextend ----
        // AgingState.ExtendElderLifeSpan past the elder minimum sets the extension to (days as elder - minimum), even
        // when the stored extension is larger, then adds. The extension never ends below the one before plus the days.
        public static float FruitExtension(float before, float ea, float days)
        {
            float keep = before + days;
            return ea < keep ? keep : ea;
        }

        // ---- 5. tripregnancymerge ----
        // Pregnancy fields EA's ExportContent carries that StartFromMerge / MergeData leave behind (the trip's values).
        public static readonly string[] kMergeCopy = { "mRandomGenSeed", "mGender", "mCurrentMoodScore", "mMultipleBabiesMultiplier",
            "mMomDeathType", "mForcedTrait", "mMomWasGhostFromPotion", "mDadWasGhostFromPotion" };

        // ---- 6. supervampelder ----
        // AgingManager.SimIsCloseToAging has no Super Vampire test for elders; its MiniSimDescription twin has.
        public static bool SuperVampKeep(bool elder, bool superVampire) { return elder && superVampire; }

        // ---- 7. petaginground ----
        // AgingManager.SetAgingLengthFromOptions rounds a pet's stage to 0.1 aging year; the human path and the options
        // panel do not. True when EA's rounded value differs from the exact one (an option of 0 keeps EA's default).
        public static bool PetRoundOff(uint days, float exactYears)
        {
            return days != 0 && (float)Math.Round(exactYears, 1) != exactYears;
        }

        // ---- 9. lifespantext ----
        // EA's loop of GetAverageSimLifespanInDays: days past the elder minimum until half the elders died; -1 when the
        // chance is not above 0 (EA's loop would not end).
        public static int DaysToHalf(float chancePct)
        {
            if (!(chancePct > 0f)) return -1;
            float q = chancePct / 100f;
            float num = 0f;
            int n = 0;
            do
            {
                num += q * (1f - num);
                n++;
            }
            while (num < 0.5f);
            return n;
        }

        // EA's answer for a lifespan level read the death chance of the live setting; this one uses the level's own.
        public static float LifespanDays(float ea, float liveChancePct, float levelChancePct)
        {
            int a = DaysToHalf(liveChancePct), b = DaysToHalf(levelChancePct);
            if (a < 0 || b < 0 || a == b) return ea;
            return ea - a + b;
        }
    }
}
