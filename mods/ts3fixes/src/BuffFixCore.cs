namespace Ts3Fixes
{
    // Game-independent rules of the buff and moodlet fixes (BuffFix.cs, docs/2041). Self-check: tools/selftest/bufffix.
    public static class BuffFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // EA's MoodAxis numbers: None 0, Happy 1, Stressed 2, Uncomfortable 3, Angry 4, Fulfilled 5.
        public const int kAxisNone = 0, kAxisHappy = 1, kAxisFulfilled = 5;

        // ---- 1. fulfilledaxis ----
        // The axis BuffManager.AddBuff gives the new instance: the caller's when it passes one, else the buff data's.
        public static int EffectiveAxis(int passed, int data) { return passed != kAxisNone ? passed : data; }

        // The axis to hand to EA's AddBuff: Happy when the buff would land on Fulfilled (MoodManager's sums stop at 5).
        public static int AddAxis(int passed, int data) { return EffectiveAxis(passed, data) == kAxisFulfilled ? kAxisHappy : passed; }

        // EA's MoodManager.UpdateMoodLerp end state: the mood value is the sum of axes 0 to 4.
        public static int MoodValue(int[] target)
        {
            int s = 0;
            for (int i = 0; i < 5 && i < target.Length; i++) s += target[i];
            return s;
        }

        // ---- 2. zeromoodbuffs ----
        // The mood to hand to EA's AddBuff: EA's own value for the source when the caller asked for the data default
        // (int.MaxValue) and the data has none (0). Anything else is the caller's.
        public static int ZeroMood(int moodValue, int dataValue, int eaValue)
        {
            if (moodValue != int.MaxValue || dataValue != 0 || eaValue <= 0) return moodValue;
            return eaValue;
        }

        // ---- 3. meditatementalcat ----
        // EA's filter of GetRandomBuffOfGivenCategoryAndPolarity with "listed as Mental" for "category == Mental".
        public static bool MentalPick(bool perma, bool negative, bool listed) { return !perma && negative && listed; }

        // ---- 4. cozyfirerestore ----
        public const int kCozyEa = 0, kCozyDrop = 1, kCozyReAdd = 2, kCozyReAddPaused = 3;

        // What Warmed's removal does with the fireplace's ref-count entry: EA's method (switch off, no entry), drop the
        // entry (the Sim is being stored for travel), or EA's own re-add from the list (RemoveElement(guid, id)'s branch).
        public static int CozyMode(bool applies, int activeCount, bool storingForTravel, int countOther)
        {
            if (!applies || activeCount <= 0) return kCozyEa;
            if (storingForTravel) return kCozyDrop;
            return countOther > 0 ? kCozyReAdd : kCozyReAddPaused;
        }

        // ---- 5. singedreact ----
        // A witness EA's loop in BuffSinged.OnAddition skips (it asks for Service != null) and the fix adds: EA's other
        // tests, a Sim that is not a service Sim, humans only (EA's set never had a pet).
        public static bool SingedWitness(bool self, bool sameRoom, bool childOrAbove, bool human, bool service)
        {
            return !self && sameRoom && childOrAbove && human && !service;
        }

        // ---- 6. travelbuffsideeffects ----
        // A buff's removal side effect is skipped only inside StoreBuffsForTravel of the same buff manager.
        public static bool TravelSkip(bool storingThisManager, bool applies) { return storingThisManager && applies; }
    }
}
// mutant: ["hh gate open to household Sims", "return on && (hhOn || !player);", "return on;"]
// mutant: ["zero mood set over the caller's own value", "if (moodValue != int.MaxValue || dataValue != 0 || eaValue <= 0) return moodValue;", "if (dataValue != 0 || eaValue <= 0) return moodValue;"]
// mutant: ["perma moodlet picked", "return !perma && negative && listed;", "return negative && listed;"]
// mutant: ["service Sim reacts twice", "return !self && sameRoom && childOrAbove && human && !service;", "return !self && sameRoom && childOrAbove && human;"]
// mutant: ["normal removal skipped", "return storingThisManager && applies;", "return applies;"]
// mutant: ["switch off still skips on travel", "return storingThisManager && applies;", "return storingThisManager;"]
