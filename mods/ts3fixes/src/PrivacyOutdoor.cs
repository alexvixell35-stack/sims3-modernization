using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // privacyoutdoor (default off, 2026-12-20, EA bug). A PrivacySituation (toilet, urinal, shower, bathtub, sponge bath)
    // takes its room from SyncTarget.RoomId when it starts (RegisterCallbacks) and, until it ends, locks every portal INTO that
    // room for another Sim (OnPortalPathPlan) and bars that Sim from the room (OnAllowedInRoomCheck through
    // Lot.RegisterRoomRestrictionCheckCallback). No creator checks for indoors. A Sim at an outdoor shower or toilet (a public
    // pool, a beach) is in room 0, the lot's whole outside, so while it washes every door and stair into the outside of that lot
    // is locked and the outside is barred: Sims inside a building or on an upper deck cannot leave and nobody can plan to an
    // outdoor goal there. Icopolis ico-1220r: two "Anybody" doors of the Riveside Public Pool (rooms 5>0, 4>0) were locked by a
    // script for Sims leaving the lot (RouteAway) and arriving (VisitCommunityLot); a privacy situation is the only vanilla
    // script lock that applies to such a door.
    // With the switch on, a privacy situation whose room is outside (LotManager.RoomIdIsOutside: 0 or -1) locks nothing and bars
    // nobody; its participants still wash, and EA's intrusion reactions are unchanged. One switch for every Sim: ts3native
    // shares a portal's script answer between Sims (docs/1024), and this only takes a lock away.
    // Counters: [4126] portal asks left open, [4127] room checks allowed, [4128] errors, [16360] would-fix (switch off at run
    // time, hooks installed): an outdoor situation's portal ask into the outside or room check seen, EA's answer kept.
    public static partial class Fixes
    {
        const int kPoPortal = 4126, kPoRoom = 4127, kPoErrors = 4128, kPoWould1279 = 16360;
        static bool sPoOn;

        static void ApplyPrivacyOutdoor()
        {
            if (!Instantiator.kPrivacyOutdoor) return;  // no hooks in a package built with the switch off
            sPoOn = true;
            Patch(typeof(PrivacySituation), "OnPortalPathPlan", new Type[] { typeof(PortalPlanEventArgs) }, typeof(PoHook), "PortalHook", "PortalOrig");
            Patch(typeof(PrivacySituation), "OnAllowedInRoomCheck", new Type[] { typeof(int), typeof(Sim) }, typeof(PoHook), "RoomHook", "RoomOrig");
        }

        // the switch table is read on the sim thread only; a worker's portal ask uses the last value read there
        static bool PoOutside(PrivacySituation p)
        {
            if (!OnWorker()) sPoOn = ShortcutOn("privacyoutdoor");
            return sPoOn && p != null && LotManager.RoomIdIsOutside(p.RoomId);
        }

        // off path (switch off at run time): the same detection, read-only
        static bool PoWould(PrivacySituation p) { return !sPoOn && p != null && LotManager.RoomIdIsOutside(p.RoomId); }

        public class PoHook
        {
            public void PortalHook(PortalPlanEventArgs args)
            {
                bool outside = false;
                try
                {
                    PrivacySituation p = (object)this as PrivacySituation;
                    outside = PoOutside(p);
                    if (!outside && PoWould(p) && args != null && args.RoomTo == p.RoomId) PatchCounters()[kPoWould1279]++;
                }
                catch (Exception) { PatchCounters()[kPoErrors]++; }
                if (outside)
                {
                    if (args != null && args.RoomTo == ((PrivacySituation)(object)this).RoomId) PatchCounters()[kPoPortal]++;
                    return;
                }
                PortalOrig(args);
            }
            public void PortalOrig(PortalPlanEventArgs args) { }  // receives PrivacySituation.OnPortalPathPlan's original body

            public bool RoomHook(int srcRoom, Sim sim)
            {
                bool outside = false;
                try
                {
                    PrivacySituation p = (object)this as PrivacySituation;
                    outside = PoOutside(p);
                    if (!outside && PoWould(p)) PatchCounters()[kPoWould1279]++;
                }
                catch (Exception) { PatchCounters()[kPoErrors]++; }
                if (outside) { PatchCounters()[kPoRoom]++; return true; }
                return RoomOrig(srcRoom, sim);
            }
            public bool RoomOrig(int srcRoom, Sim sim) { return true; }  // receives PrivacySituation.OnAllowedInRoomCheck's original body
        }
    }
}
