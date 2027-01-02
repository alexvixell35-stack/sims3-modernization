using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // hairslices (docs/12772), ON by default (speed fault of EA). No tuning change, nothing new in a save.
    // When a Sim has a birthday, OutfitUtils looks for a new part for every worn kind (hair, clothes, shoes, ...) that does not fit the new age, and does so again in each outfit category.
    // Each pair of kind and category is a new question, for which GetCachedParts walks through all clothes of all packs. One walk is short (7 to 9 ms measured), but one outfit needs a
    // walk per kind and does them all in one picture: about 0.12 s in the log, once per outfit.
    // Here its sibling with a time limit is asked once per age, gender, species and body type for "any category" (0), and each category is picked from that list in the same order.
    // After each walk comes one pause. The time limit alone would not do: it is counted from the start of each walk, and a single walk does not reach it.
    // The sibling also stores its answer with Add after it has slept. When a second task asks for the same list meanwhile, the later one throws. Here the later one takes the list that is there.
    public static partial class Fixes
    {
        const int kBhs = 125490;     // lists that took a walk of their own in one go (off) / lists picked from the one walk (on) / errors / [3] two tasks made the same list
        const uint kBhsSlice = 20;   // ms in one go, for a walk that takes longer than that
        // Lists for "any category" that are kept. A birthday needs one for each worn kind of part that does not fit the new age (hair, clothes, shoes, socks, jewellery, ...),
        // and comes back to all of them in each outfit category. So lists of the Sim kind that asks now are never dropped, also above this number; there are 59 body types at most.
        const int kBhsMost = 32;
        static readonly FieldInfo sBhsParts = typeof(OutfitUtils).GetField("sCachedParts", kStaticAll);
        static readonly Type sBhsKeyType = typeof(OutfitUtils).GetNestedType("QueryKey", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly List<object> sBhsKept = new List<object>();  // the keys of those lists, oldest first
        static readonly List<uint> sBhsKeptWho = new List<uint>();  // the age, gender and species of each

        static void ApplyHairSlices()
        {
            if (sBhsParts == null || sBhsKeyType == null) { AppliedLog().Add("hairslices: not found: OutfitUtils.sCachedParts or QueryKey"); return; }
            Patch(typeof(OutfitUtils), "GetCachedParts", new Type[] { typeof(CASAgeGenderFlags), typeof(BodyTypes), typeof(uint) }, typeof(BhsHook), "WholeHook", "WholeOrig");
            Patch(typeof(OutfitUtils), "GetCachedParts", new Type[] { typeof(CASAgeGenderFlags), typeof(BodyTypes), typeof(uint), typeof(uint) }, typeof(BhsHook), "SliceHook", "SliceOrig");
            World.OnWorldQuitEventHandler += delegate { BhsForget(0, 0u); };
        }

        static IDictionary BhsStore() { return (IDictionary)sBhsParts.GetValue(null); }
        static object BhsKey(CASAgeGenderFlags who, BodyTypes type, uint category) { return Activator.CreateInstance(sBhsKeyType, new object[] { who, type, category }); }
        static bool BhsHas(CASAgeGenderFlags who, BodyTypes type, uint category) { return BhsStore().Contains(BhsKey(who, type, category)); }

        // Lets go of the oldest lists for "any category" until this many are left, but not of those for this kind of Sim (0: of all). The lists per category are EA's to keep.
        static void BhsForget(int left, uint but)
        {
            for (int i = 0; i < sBhsKept.Count && sBhsKept.Count > left; )
            {
                if (but != 0 && sBhsKeptWho[i] == but) { i++; continue; }
                object key = sBhsKept[i];
                sBhsKept.RemoveAt(i);
                sBhsKeptWho.RemoveAt(i);
                BhsStore().Remove(key);
            }
        }

        // Is this a question we answer? Pelt layers follow other rules, and a category with the top bit set never fits in EA's version.
        static bool BhsOurs(CASAgeGenderFlags who, BodyTypes type, uint category)
        {
            int[] c = PatchCounters();
            try
            {
                if (category == 0 || category > int.MaxValue || type == BodyTypes.PeltLayer || BhsHas(who, type, category)) return false;
                if (ShortcutOn("hairslices")) return true;
                c[kBhs]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBhs + 2]++; }
            return false;
        }

        // A caller that may not sleep, and Create A Sim, get the walk in one go as before.
        static uint BhsLimit() { return MayYield() && !GameStates.IsCasState ? kBhsSlice : uint.MaxValue; }

        // After a walk: lets the other tasks run, so that the walks of one outfit do not all fall into one picture.
        static void BhsPause() { if (BhsLimit() == kBhsSlice) Simulator.Sleep(0u); }

        // EA's version with a time limit. May sleep.
        static CASPart[] BhsAsk(CASAgeGenderFlags who, BodyTypes type, uint category, uint ms)
        {
            try { return BhsHook.SliceOrig(who, type, category, ms); }
            catch (ArgumentException)
            {
                if (!BhsHas(who, type, category)) throw;
            }
            PatchCounters()[kBhs + 3]++;
            return BhsHook.SliceOrig(who, type, category, ms);  // the other task's list, at once
        }

        // Picks the category from the list for "any category" and stores it where EA would. Null when that fails: then EA's own walk answers.
        static CASPart[] BhsPick(CASPart[] any, CASAgeGenderFlags who, BodyTypes type, uint category)
        {
            int[] c = PatchCounters();
            try
            {
                List<CASPart> fit = new List<CASPart>();
                for (int i = 0; i < any.Length; i++) if ((any[i].CategoryFlags & category) == category) fit.Add(any[i]);
                BhsStore()[BhsKey(who, type, category)] = fit;  // not Add: another task may have stored it while we slept
                object key = BhsKey(who, type, 0u);
                if (!sBhsKept.Contains(key)) { sBhsKept.Add(key); sBhsKeptWho.Add((uint)who); }
                BhsForget(kBhsMost, (uint)who);
                c[kBhs + 1]++;
                return fit.ToArray();
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBhs + 2]++; return null; }
        }

        public static class BhsHook
        {
            public static CASPart[] WholeHook(CASAgeGenderFlags ageGenderSpecies, BodyTypes type, uint category)
            {
                CASPart[] r = null;
                if (BhsOurs(ageGenderSpecies, type, category))
                {
                    bool walks = !BhsHas(ageGenderSpecies, type, 0u);
                    r = BhsPick(BhsAsk(ageGenderSpecies, type, 0u, BhsLimit()), ageGenderSpecies, type, category);
                    if (walks) BhsPause();
                }
                return r ?? WholeOrig(ageGenderSpecies, type, category);
            }
            public static CASPart[] WholeOrig(CASAgeGenderFlags ageGenderSpecies, BodyTypes type, uint category) { return null; } // receives OutfitUtils.GetCachedParts (no time limit)

            public static CASPart[] SliceHook(CASAgeGenderFlags ageGenderSpecies, BodyTypes type, uint category, uint maxTimeSliceInMilliseconds)
            {
                if (!ShortcutOn("hairslices")) return SliceOrig(ageGenderSpecies, type, category, maxTimeSliceInMilliseconds);
                return BhsAsk(ageGenderSpecies, type, category, maxTimeSliceInMilliseconds);
            }
            public static CASPart[] SliceOrig(CASAgeGenderFlags ageGenderSpecies, BodyTypes type, uint category, uint maxTimeSliceInMilliseconds) { return null; } // receives OutfitUtils.GetCachedParts (with a time limit)
        }
    }
}
