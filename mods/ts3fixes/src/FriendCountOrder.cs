using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // friendcountorder (docs/12576, on): the friend count behind the wishes for cat, dog, horse and human friends asks "are they friends?" first and looks
    // the other Sim up only then, and not at all when the relationship holds a Sim with a household. EA looks up everyone the Sim has ever met,
    // and makes a list and a table of them for every count. The number is the same.
    // Every 64th count is compared with EA's; one that differs ends the shortcut for the session.
    // Counters [120633-120638]: would (off) / fixed (on) / errors / compared / differed / look-ups left out.
    public static partial class Fixes
    {
        const int kFcoSlot = 120633;
        static readonly int kSwFco = SwSlot("friendcountorder");
        static bool sFcoOff;
        static int sFcoCounts;

        static void ApplyFriendCountOrder()
        {
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "FriendFeedbackCounter", new Type[] { typeof(Sim), typeof(CASAGSAvailabilityFlags) }, typeof(FcoHook), "CountHook", "CountOrig");
        }

        static int FcoCount(SimDescription me, CASAGSAvailabilityFlags flags, out int left)
        {
            int n = 0;
            left = 0;
            // Relationship.GetMiniRelationships makes a list and a table of everyone the Sim knows; for a number both can stay out
            Dictionary<SimDescription, Relationship> live;
            if (Relationship.sAllRelationships.TryGetValue(me, out live))
                foreach (KeyValuePair<SimDescription, Relationship> kv in live)
                {
                    Relationship r = kv.Value;
                    if (!r.AreFriends()) { left++; continue; }
                    SimDescription d = r.GetOtherSimDescription(me);
                    IMiniSimDescription o;
                    if (d != null && d.IsValidDescription && d.Household != null && !d.Household.IsPreviousTravelerHousehold) { o = d; left++; }  // the relationship holds the Sim itself: the walk through the households would end at the same one
                    else o = SimDescription.GetIMiniSimDescription(r.GetOtherSimDescriptionId(me));
                    if (FcoFits(o, flags)) n++;
                }
            MiniSimDescription mini = MiniSimDescription.Find(me.SimDescriptionId);
            if (mini != null)
                foreach (MiniRelationship r in mini.MiniRelationships)
                {
                    if (!r.AreFriends()) { left++; continue; }
                    if (FcoLive(live, r.SimDescriptionId)) continue;  // counted above
                    if (FcoFits(SimDescription.GetIMiniSimDescription(r.GetOtherSimDescriptionId(me)), flags)) n++;
                }
            return n;
        }
        static bool FcoLive(Dictionary<SimDescription, Relationship> live, ulong id)
        {
            if (live != null) foreach (SimDescription d in live.Keys) if (d.SimDescriptionId == id) return true;
            return false;
        }
        static bool FcoFits(IMiniSimDescription o, CASAGSAvailabilityFlags flags)
        {
            return o != null && 0 != (CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags(o.Age | o.Species) & flags);
        }

        public class FcoHook
        {
            public static int CountHook(Sim sim, CASAGSAvailabilityFlags flags)
            {
                if (sFcoOff) return CountOrig(sim, flags);
                int[] c = PatchCounters();
                if (!SwOn(kSwFco)) { c[kFcoSlot]++; return CountOrig(sim, flags); }
                int n, left;
                try { n = FcoCount(sim.SimDescription, flags, out left); }
                catch (Exception) { c[kFcoSlot + 2]++; return CountOrig(sim, flags); }
                c[kFcoSlot + 1]++;
                c[kFcoSlot + 5] += left;
                if ((++sFcoCounts & 63) != 0) return n;
                int ea = CountOrig(sim, flags);
                c[kFcoSlot + 3]++;
                if (ea != n) { c[kFcoSlot + 4]++; sFcoOff = true; }
                return ea;
            }
            public static int CountOrig(Sim sim, CASAGSAvailabilityFlags flags) { return 0; } // DreamsAndPromisesDelegateFunctions.FriendFeedbackCounter
        }
    }
}
