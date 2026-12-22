using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // storeslowdance (tuning kStoreSlowDance, ON by default, restores EA intent; docs/2206) and storeslowdanceromance
    // (tuning kStoreSlowDanceRomance, ON by default, a clear improvement beyond EA's code; docs/2206 sec 3).
    //
    // [verified, decompiled Sims3.Store.Objects.DanceFloorStore] GetBestSlowDancePartner (a Sim with no partner on the lot)
    // takes EA's candidates (GetSimsAvailableForSlowDance: human, teen or older, not a zombie, any actor on the lot), keeps
    // those on the floor (Parent set), then builds a second list of the ones whose gender and gender preference match the
    // actor's both ways, and returns a random Sim of the first list: the second list is never read. So a slow dance asked
    // by autonomy pulls any dancer, whatever EA's own preference filter says.
    // Fix: after EA's method, a pick outside that gender filter is replaced by a random Sim of the filtered list, or nobody
    // when it is empty (EA's own answer for an empty list; the caller then dances alone). A pick that passes is kept, so
    // the pick stays uniform over the filtered list. The partner branch (actor.Partner set) is EA's answer, untouched.
    // Improvement (storeslowdanceromance, on): the filter also asks EA's SimDescription.CanHaveRomanceWith (teen with
    // teen, adult with young adult or older, not closely related) and leaves out Sims with a service or a role (on duty).
    // Only read when storeslowdance's hook is in.
    //
    // Counters: [29656] would (EA's pick fails the gender filter, runtime switch off: EA's pick kept), [29657] picks
    // replaced, [29658] of those, nobody left (no partner), [29659] errors, [29660] picks replaced only for the romance
    // rule (improvement on), [29661] would for the romance rule (improvement off), 29662-29663 spare.
    // Check: StoreSlowDanceChecks.cs.
    public static partial class Fixes
    {
        const int kSsdWould = 29656, kSsdFixed = 29657, kSsdNobody = 29658, kSsdErrors = 29659, kSsdRomFixed = 29660, kSsdRomWould = 29661;

        static readonly MethodInfo sSsdAvailable = typeof(DanceFloorStore).GetMethod("GetSimsAvailableForSlowDance",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Sim) }, null);

        static void ApplyStoreSlowDance()
        {
            if (!ShortcutOn("storeslowdance")) return;
            if (sSsdAvailable == null) { AppliedLog().Add("storeslowdance: not found: DanceFloorStore.GetSimsAvailableForSlowDance"); return; }
            Patch(typeof(DanceFloorStore), "GetBestSlowDancePartner", new Type[] { typeof(Sim) }, typeof(SsdHook), "PickHook", "PickOrig");
        }

        // Pure (also used by the check): EA's gender filter (the candidate's sex is the actor's preference and the actor's
        // sex is the candidate's preference), then, with the romance rule on, EA's romance eligibility and not on duty.
        internal static bool SsdGenderOk(bool actorFemale, bool actorPrefersFemale, bool candFemale, bool candPrefersFemale)
        {
            return candFemale == actorPrefersFemale && candPrefersFemale == actorFemale;
        }

        internal static bool SsdKeep(bool genderOk, bool romanceOk, bool romanceRule)
        {
            return genderOk && (!romanceRule || romanceOk);
        }

        static bool SsdGender(Sim actor, Sim c)
        {
            return SsdGenderOk(actor.IsFemale, actor.SimDescription.GenderPreferenceIsFemale(), c.IsFemale, c.SimDescription.GenderPreferenceIsFemale());
        }

        static bool SsdRomance(Sim actor, Sim c)
        {
            return actor.SimDescription.CanHaveRomanceWith(c.SimDescription) && c.Service == null && c.SimDescription.AssignedRole == null;
        }

        static Sim SsdAfter(DanceFloorStore floor, Sim actor, Sim pick)
        {
            if (floor == null || actor == null || pick == null || actor.Partner != null || actor.SimDescription == null) return pick;
            bool rule = ShortcutOn("storeslowdanceromance");
            bool g = pick.SimDescription != null && SsdGender(actor, pick);
            bool rom = g && SsdRomance(actor, pick);
            int[] c = PatchCounters();
            if (g && !rule && !rom) c[kSsdRomWould]++;
            if (SsdKeep(g, rom, rule)) return pick;
            if (!ShortcutOn("storeslowdance")) { c[kSsdWould]++; return pick; } // switch flipped off after load: EA's pick kept
            List<Sim> all = sSsdAvailable.Invoke(floor, new object[] { actor }) as List<Sim>;
            List<Sim> keep = new List<Sim>();
            if (all != null)
                foreach (Sim s in all)
                    if (s != null && s.Parent != null && s.SimDescription != null && SsdGender(actor, s) && (!rule || SsdRomance(actor, s))) keep.Add(s);
            c[kSsdFixed]++;
            if (g) c[kSsdRomFixed]++;
            if (keep.Count == 0) { c[kSsdNobody]++; return null; }
            return RandomUtil.GetRandomObjectFromList(keep);
        }

        public class SsdHook
        {
            public Sim PickHook(Sim actor)
            {
                Sim pick = PickOrig(actor);
                try { return SsdAfter((object)this as DanceFloorStore, actor, pick); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSsdErrors]++; return pick; }
            }
            public Sim PickOrig(Sim actor) { return null; } // receives DanceFloorStore.GetBestSlowDancePartner's original body
        }
    }
}
