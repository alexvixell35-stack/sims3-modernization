using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Trait logic (docs/2913), two switches, both default ON.
    // Counters: randomtraitflag [30700] refused / [30701] would / [30702] errors; traitlookupfast [30703] fast answers /
    // [30704] shadow compares / [30705] mismatches (EA's answer used) / [30706] errors / [30707] would (switch off, EA's clones).
    // Check: TraitLogicChecks.cs.
    //
    // randomtraitflag (EA intent): TraitManager.AddRandomTrait and RandomizeTraitsDuringGameplay (random trait gifts, the trait
    // randomizing potion, generated townies and service Sims) draw from every visible trait and never read Trait.CanBeLearnedRandomly, while Genetics.AssignTraits and
    // GeneticsPet honour it. The visible traits marked false in EA's XML (NoSenseOfHumor, Shy, SupernaturalFan / Skeptic, Brooding,
    // Gatherer, Proper, LovesToSwim, Sailor, BotFan, Unstable and the EP5 pet traits) can come out of a gift roll. While one of the
    // two roll methods runs for a Sim (the scope TraitScan.cs's TrsGiftHook already opens), TraitManager.IsConflictingTrait answers
    // true for such a trait on that Sim's manager, so EA's loop skips it and draws again. Nothing else changes: CAS, the player's
    // picks and every other trait add are outside the scope; no Sim's existing traits change.
    //
    // traitlookupfast (efficiency, exact): the static TraitManager.DoTraitsConflict (every IsConflictingTrait over the Sim's traits,
    // relationship and MiniSimDescription conflict checks) clones both traits from EA's trait dictionary (TraitManager.
    // GetTraitFromDictionary) only to read AdditionalSetNumbers and IsSet, both from the shared non-persistable data the clone copies.
    // The hook reads the dictionary's own entries instead: the same arrays, so the same answer, without two allocations per call.
    // Every 256th call also runs EA's original and compares (a mismatch counts and EA's answer is used). Not applied to
    // GetDictionaryConflictingTraits: it compares trait objects by reference, so the dictionary entry would not be exact there.
    public static partial class Fixes
    {
        const int kTrfRefused = 30700, kTrfWould = 30701, kTrfErrors = 30702;
        const int kTlfqHits = 30703, kTlfqShadow = 30704, kTlfqMismatch = 30705, kTlfqErrors = 30706, kTlfqWould = 30707;

        static TraitManager sTrfGiftTm;  // the Sim whose random trait gift EA is rolling now (null: none)

        // Called by TrsGiftHook (TraitScan.cs) around EA's AddRandomTrait / RandomizeTraitsDuringGameplay.
        static TraitManager TrfGiftEnter(TraitManager tm) { TraitManager prev = sTrfGiftTm; sTrfGiftTm = tm; return prev; }
        static void TrfGiftExit(TraitManager prev) { sTrfGiftTm = prev; }

        static Dictionary<ulong, Trait> sTlfqDict;
        static bool sTlfqDictTried;

        // EA's trait dictionary itself (GenericManager<TraitNames, Trait, Trait>.sDictionary, protected; assigned once at type init).
        static Dictionary<ulong, Trait> TlfqDict()
        {
            if (sTlfqDict == null && !sTlfqDictTried)
            {
                sTlfqDictTried = true;
                FieldInfo f = typeof(GenericManager<TraitNames, Trait, Trait>).GetField("sDictionary", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                sTlfqDict = f == null ? null : f.GetValue(null) as Dictionary<ulong, Trait>;
            }
            return sTlfqDict;
        }

        // Pure rule: a gift roll refuses a trait EA marks as not learnable at random.
        internal static bool TrfRefuses(bool inScope, bool canBeLearnedRandomly) { return inScope && !canBeLearnedRandomly; }

        // In the gift scope, for the rolled Sim's manager: true when the trait must be refused (counts would with the switch off).
        static bool TrfRefuse(TraitManager tm, TraitNames traitName)
        {
            try
            {
                if (tm == null || tm != sTrfGiftTm) return false;
                Dictionary<ulong, Trait> d = TlfqDict();
                Trait t;
                if (d == null || !d.TryGetValue((ulong)traitName, out t) || t == null) return false;
                if (!TrfRefuses(true, t.CanBeLearnedRandomly)) return false;
                if (!ShortcutOn("randomtraitflag")) { PatchCounters()[kTrfWould]++; return false; }
                PatchCounters()[kTrfRefused]++;
                return true;
            }
            catch (Exception) { PatchCounters()[kTrfErrors]++; return false; }
        }

        static void ApplyTraitLogic()
        {
            if (!ShortcutOn("traitlookupfast")) return;
            if (TlfqDict() == null) { AppliedLog().Add("traitlookupfast: GenericManager<TraitNames, Trait, Trait>.sDictionary not found"); return; }
            Patch(typeof(TraitManager), "DoTraitsConflict", new Type[] { typeof(TraitNames), typeof(TraitNames) }, typeof(TlfqHook), "ConflictHook", "ConflictOrig");
        }

        // DoTraitsConflict on the dictionary's own entries: EA's body, without the clones.
        public static bool TlfqConflict(Dictionary<ulong, Trait> d, TraitNames t1, TraitNames t2)
        {
            Trait a, b;
            d.TryGetValue((ulong)t1, out a);
            d.TryGetValue((ulong)t2, out b);
            if (a == null || b == null) return false;
            int[] sets = a.AdditionalSetNumbers;
            if (sets == null) return false;
            for (int i = 0; i < sets.Length; i++) if (b.IsSet(sets[i])) return true;
            return false;
        }

        static int sTlfqCalls;

        public class TlfqHook
        {
            public static bool ConflictHook(TraitNames t1, TraitNames t2)
            {
                if (!ShortcutOn("traitlookupfast")) { PatchCounters()[kTlfqWould]++; return ConflictOrig(t1, t2); }
                int[] c = PatchCounters();
                bool fast;
                try { fast = TlfqConflict(sTlfqDict, t1, t2); }
                catch (Exception) { c[kTlfqErrors]++; return ConflictOrig(t1, t2); }
                if ((++sTlfqCalls & 255) == 0)
                {
                    c[kTlfqShadow]++;
                    bool ea = ConflictOrig(t1, t2);
                    if (ea != fast) { c[kTlfqMismatch]++; return ea; }
                }
                c[kTlfqHits]++;
                return fast;
            }
            public static bool ConflictOrig(TraitNames t1, TraitNames t2) { return false; } // receives TraitManager.DoTraitsConflict
        }
    }
}
