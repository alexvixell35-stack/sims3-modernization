using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // followveh / followvehhh (docs/886, default off). Known script error ea-follower-vehicle-nre.
    //
    // [verified, decompiled] SimRoutingComponent.DoRouteWithFollowers -> CreateGoHereWithInteractionInstance -> GetProperLeader:
    // when the leading Sim has no car, GetProperLeader asks every follower CanBePreferredLeader, which calls the follower's
    // GetOwnedAndUsableVehicle. With simler90's core mod (bAddPending false skips the career branches) the only reference that
    // method uses without a check is `Inventory.FindAll(...)`; GameObject.Inventory is `InventoryComp?.Inventory`, and the
    // components list is cleared only in GameObject.Dispose. So the NRE means a follower in the list is a Sim object that was
    // already deleted. [inferred] The trip (VisitCommunityLot, GoHome, mod visits) gathers its followers first and plans the
    // route after; a follower removed from the world in between (an NPC sent off-world, a description disposed) stays in the
    // list. The script error ends the whole trip interaction of the leader.
    //
    // Fix: at the start of DoRouteWithFollowers, a copy of the list without the deleted Sims goes to the game's code. Nothing
    // else changes: a live follower is never dropped, nobody is moved or teleported, the order (and its priority) runs as
    // queued. With no live follower left, the game's own `followers.Count == 0` branch (DoRoute) runs. NPC leaders with NPC
    // followers only; a trip with a household or selectable Sim needs followvehhh as well.
    // After the route, the same rule drops deleted Sims from the caller's own list in place (as EA's Lot.ValidateFollowers
    // does): [verified, decompiled] VisitLot.Run's virtual-home branch hands mFollowers to SimArrivedInApartment
    // (VisitSituation.Create per follower) and TravelUtil.SitInMovingVanToTriggerTravelHome.Run loops mAdditionalTravelingSims
    // (IsDroppingOut, HandleEarlySingleDeparture), both with no ValidateFollowers after DoRouteWithFollowers. Same switches.
    // Counters 5250-5259: [5250] deleted followers dropped, [5251] trips fixed, [5252] trips left with no follower (the game's
    // DoRoute), [5253] trips with a deleted follower seen while the switch is off, [5254] household trips left alone
    // (followvehhh off), [5255] errors, [5256] deleted Sims dropped from the caller's list after the route. Check: FollowVehCheck.
    public static partial class Fixes
    {
        static void ApplyFollowVeh()
        {
            Patch(typeof(SimRoutingComponent), "DoRouteWithFollowers",
                new Type[] { typeof(Route), typeof(List<Sim>), typeof(GoHereWithSituation.OnFailBehavior), typeof(Vector3) },
                typeof(FvRouteHook), "DrwHook", "DrwOrig");
        }

        public class FvRouteHook : SimRoutingComponent
        {
            public bool DrwHook(Route r, List<Sim> followers, GoHereWithSituation.OnFailBehavior failBehavior, Vector3 teleportLocation)
            {
                bool ok = DrwOrig(r, FvLive(OwnerSim, followers), failBehavior, teleportLocation);
                FvDropAfter(OwnerSim, followers);
                return ok;
            }

            // DrwHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool DrwHook_v036(Route r, List<Sim> followers, GoHereWithSituation.OnFailBehavior failBehavior, Vector3 teleportLocation)
            {
                return DrwOrig(r, FvLive(OwnerSim, followers), failBehavior, teleportLocation);
            }
            public bool DrwOrig(Route r, List<Sim> followers, GoHereWithSituation.OnFailBehavior failBehavior, Vector3 teleportLocation) { return false; } // receives SimRoutingComponent.DoRouteWithFollowers' original body
        }

        // The deleted state GetOwnedAndUsableVehicle trips on (components gone) or the object's own deleted flag.
        static bool FvGone(Sim s)
        {
            return s == null || s.HasBeenDestroyed || s.InventoryComp == null;
        }

        // The list the game gets: the caller's own list unless the switch is on and a follower was deleted. One pass, no
        // allocation on the common path.
        static List<Sim> FvLive(Sim leader, List<Sim> followers)
        {
            try
            {
                if (followers == null || followers.Count == 0) return followers;
                int gone = 0;
                for (int i = 0; i < followers.Count; i++) if (FvGone(followers[i])) gone++;
                if (gone == 0) return followers;
                int[] c = PatchCounters();
                if (!ShortcutOn("followveh")) { c[5253]++; return followers; }
                if (!ShortcutOn("followvehhh") && FvHousehold(leader, followers)) { c[5254]++; return followers; }
                List<Sim> live = new List<Sim>(followers.Count - gone);
                for (int i = 0; i < followers.Count; i++) if (!FvGone(followers[i])) live.Add(followers[i]);
                c[5250] += gone;
                c[5251]++;
                if (live.Count == 0) c[5252]++;
                return live;
            }
            catch (Exception) { PatchCounters()[5255]++; return followers; }
        }

        // After the route: deleted Sims (gone before or during it) leave the caller's own list, so callers that loop it with no
        // Lot.ValidateFollowers never reach them. Only where FvLive would act (followveh on; followvehhh for household trips).
        static int FvDropAfter(Sim leader, List<Sim> followers)
        {
            try
            {
                if (followers == null || followers.Count == 0) return 0;
                int gone = 0;
                for (int i = 0; i < followers.Count; i++) if (FvGone(followers[i])) gone++;
                if (gone == 0 || !ShortcutOn("followveh")) return 0;
                if (!ShortcutOn("followvehhh") && FvHousehold(leader, followers)) return 0;
                for (int i = followers.Count - 1; i >= 0; i--) if (FvGone(followers[i])) followers.RemoveAt(i);
                PatchCounters()[5256] += gone;
                return gone;
            }
            catch (Exception) { PatchCounters()[5255]++; return 0; }
        }

        static bool FvHousehold(Sim leader, List<Sim> followers)
        {
            if (IsPlayerSim(leader)) return true;
            for (int i = 0; i < followers.Count; i++)
                if (!FvGone(followers[i]) && IsPlayerSim(followers[i])) return true;
            return false;
        }

        // ---- check (forced repro) ----
        static Sim sFvDead;

        // FollowVehCheck prep: makes a throwaway NPC (SimCreationSpec, as BakeSaleCheck does) next to an NPC leader with no car,
        // then deletes it (description disposed). The delete finishes after this task yields, so call "run" a few seconds later.
        // run: the game's GetProperLeader with [deleted Sim] (BROKEN when it throws the NullReferenceException), then with the
        // list FvLive gives (switch off: the same list, throws again; on: the deleted Sim is dropped, the leader leads).
        public static object FollowVehCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "followveh: dropped 5250=" + c[5250] + ", trips 5251=" + c[5251] + ", no follower left 5252=" + c[5252]
                + ", seen off 5253=" + c[5253] + ", household left 5254=" + c[5254] + ", errors 5255=" + c[5255]
                + ", caller's list 5256=" + c[5256];
            if (what == "result")
            {
                string line = "followveh result (switch " + (ShortcutOn("followveh") ? "on" : "off") + "): would 5253=" + c[5253] + ", fixed 5250=" + c[5250]
                    + ", fixed 5251=" + c[5251] + ", fixed 5256=" + c[5256] + ", errors 5255=" + c[5255] + ", no follower left 5252=" + c[5252]
                    + ", household left 5254=" + c[5254];
                DiagLine(line);
                return line;
            }
            if (what == "prep")
            {
                Household home = null;
                foreach (Household h in Household.sHouseholdList)
                    if (!h.IsActive && !h.IsSpecialHousehold && h.LotHome != null) { home = h; break; }
                if (home == null) return "no non-active household with a home lot";
                Sim leader = FvLeader();
                if (leader == null) return "no NPC leader without a car";
                SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
                spec.Age = CASAgeGenderFlags.YoungAdult | CASAgeGenderFlags.Adult;
                spec.Normalize();
                SimDescription sd = spec.Instantiate();
                home.Add(sd);
                Sim s = sd.Instantiate(leader.Position);
                home.Remove(sd);
                sd.Dispose(true, false, true);
                if (s == null) return "test Sim not instantiated";
                sFvDead = s;
                return "prepared: deleted follower " + s.ObjectId + "; leader " + leader.FullName + "; call run after a few seconds";
            }
            if (what != "run") return "followveh <prep|run|result>";
            if (sFvDead == null) return "prep first";
            Sim lead = FvLeader();
            if (lead == null || lead.SimRoutingComponent == null) return "no NPC leader without a car (N/A)";
            string state = "follower destroyed " + sFvDead.HasBeenDestroyed + ", inventory " + (sFvDead.InventoryComp == null ? "gone" : "set");
            List<Sim> raw = new List<Sim>();
            raw.Add(sFvDead);
            string ea = FvLeaderTry(lead, raw);
            List<Sim> fixedList = FvLive(lead, raw);
            string fx = FvLeaderTry(lead, fixedList);
            FvDropAfter(lead, raw);  // what the caller's own list holds after the route (VisitLot apartment, move-out loops)
            string verdict = ea.StartsWith("ok") ? "N/A (the game's path did not throw)" : fx.StartsWith("ok") && raw.Count == 0 ? "FIXED" : "BROKEN";
            return "followveh check (switch " + (ShortcutOn("followveh") ? "on" : "off") + "): leader " + lead.FullName + "; " + state
                + "; game's list: " + ea + "; list given to the game: " + fixedList.Count + " follower(s), " + fx
                + "; caller's list after the route: " + raw.Count + " follower(s); verdict: " + verdict + "; " + counters;
        }

        static string FvLeaderTry(Sim lead, List<Sim> followers)
        {
            try
            {
                Sim p = lead.SimRoutingComponent.GetProperLeader(lead, followers);
                return "ok, leader " + (p == lead ? "the Sim" : p == null ? "null" : p.FullName);
            }
            catch (Exception e) { return "threw " + e.GetType().Name; }
        }

        // An instantiated NPC teen-or-older human whose own vehicle answer is not a car (so GetProperLeader asks the followers).
        static Sim FvLeader()
        {
            foreach (Sim s in LotManager.Actors)
            {
                try
                {
                    if (FvGone(s) || !s.IsHuman || !s.SimDescription.TeenOrAbove || IsPlayerSim(s) || s.SimRoutingComponent == null) continue;
                    Vehicle v = s.GetOwnedAndUsableVehicle(s.LotCurrent);
                    bool car = v is Car;
                    if (v != null && v.DestroyOnRelease) v.Destroy();
                    if (!car) return s;
                }
                catch (Exception) { }
            }
            return null;
        }
    }
}
