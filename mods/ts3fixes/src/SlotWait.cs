using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Beds;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // slotwait / slotwaithh (docs/703 §8, default off). Our bug in the obstacle stand-and-wait fixes, found at the Collins
    // crib on Isla Paradiso: a Sim standing on a slot route's end is never seen as "at the destination".
    //
    // [verified, decompiled] Crib.Hold / PutCarriedChildInCrib route with RouteToSlot(crib, RoutingSlot_0 or _1): one slot
    // per age, no in-use check, no reservation (Hold: StandardEntry(addToUseList: false)). The plan's end is the slot,
    // about 1 m from the crib's centre; Route.GetApproximateOriginalDestination answers the crib's centre. When the walk
    // meets an obstacle, ObstacleEncounteredRouteInterruptAction replans with "blocked by people"; a Sim standing on the
    // slot (another parent taking or putting a child, a social jig placed there, an idle Sim) leaves the slot list empty:
    // FailedBecauseNoDestinationSpecified, blocker None, so the plan names nobody. EA's sibling
    // DestinationObstructedRouteInterruptAction pushes Sims within 0.6 m of the route's end point (GetDestPoint) every
    // cycle; standwaitfix (StandWait.cs) scans 0.6 m around the approximate destination instead, so the Sim on the slot
    // is neither pushed nor seen, and standwaitfix's people-free pass walks the waiter onto it.
    // [measured, IP soaks 12-10..12-12] 3,968 "Replan ... NoDestinationSpecified" to the crib goal 927.4,58.0,1208.0
    // (also 31 for PutCarriedChildInCrib to the EMPTY crib: the child is not the cause); the NoPath replans of the same
    // walks name the blocker: a household Sim at 928.4,58.0,1208.4 / 928.4,58.0,1207.6 (the two routing slots) 266 times,
    // a SocialJigTwoPerson on the slot 88 times. Of 66 standwait lines of walks to the crib, 18 ended "pass" (8 with a Sim
    // seen on the slot), 11 "timeout"; cribwait's replan without the child failed 4 of 4 (s2801).
    //
    // Fix, in a blocked cycle (StandWait.cs SwfBlockers): the route's end point is read when the wait begins (the plan
    // being followed was good); when it lies more than the game's 0.6 m from the approximate destination, the Sims within
    // 0.6 m of it count as standing at the destination, as in EA's sibling: standwaitfix pushes them with EA's push rules
    // (a Sim in a conversation or an interaction that takes no push stays), and makes no people-free pass into them. The
    // same end point is used by the other "Sim on the route's end" checks of the wait (ClipWait, standwaitdead's clip).
    // Nothing teleports or clips; no goal changes; a player's order keeps its slot. Scope: slotwait for NPC waiters,
    // slotwaithh for household and selected waiters (the pushed Sims keep standwaitfix's own scope, standwaitfixhh).
    // Off = compare mode (would). Counters 9670-9675. The standwait line gets a `slotwait:` part (standwaitlog). No swap.
    public static partial class Fixes
    {
        const int kSlwCases = 9670, kSlwCrib = 9671, kSlwUsed = 9672, kSlwWould = 9673, kSlwExempt = 9674, kSlwErrors = 9675;

        // When the wait begins: the end of the plan being followed.
        static void SlwBegin(SwfState st, Route path)
        {
            try
            {
                Vector3 e;
                if (path != null && path.PlanResult.Succeeded() && path.GetDestPoint(out e) && e != Vector3.Invalid && e != Vector3.Origin)
                {
                    st.End = e;
                    st.HasEnd = true;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSlwErrors]++; }
        }

        // The point a "Sim on the route's end" check of the obstacle wait looks at (shared by StandWait, ClipWait, StandWaitDead).
        static Vector3 SlwRouteEnd(Sim sim, Route path)
        {
            Vector3 e = Vector3.Invalid;
            bool planOk = path.PlanResult.Succeeded();
            bool read = planOk && path.GetDestPoint(out e);
            SwfState st = null;
            bool kept = sim != null && sSwf.TryGetValue(sim.ObjectId.Value, out st) && st.HasEnd;
            switch (SlotWaitCore.EndSource(planOk, read, kept, ShortcutOn("slotwait"), sim != null && SwfInScope(sim, ShortcutOn("slotwaithh"))))
            {
                case 0: return e;
                case 1: return st.End;
                default: return path.GetApproximateOriginalDestination();
            }
        }

        // SwfBlockers: the Sims on the kept end point, added as "at the destination" when the switch is on.
        static int SlwBlockers(SwfState st, Sim sim, Route path, Vector3 goal, int n)
        {
            if (!st.HasEnd) return n;
            try
            {
                float far = goal == Vector3.Invalid || goal == Vector3.Origin ? float.MaxValue : (st.End - goal).Length();
                if (far <= SlotWaitCore.kDestRadius) return n;
                Sim[] near = Sims3.Gameplay.Queries.GetObjects<Sim>(st.End, SlotWaitCore.kDestRadius);
                int occ = 0;
                string who = "";
                foreach (Sim s in near)
                {
                    if (s == null || s == sim || s.HasBeenDestroyed || s.SimDescription == null) continue;
                    occ++;
                    if (who.Length < 120) who += (who.Length > 0 ? "; " : "") + s.FullName + " (" + SwfIa(s) + ")";
                }
                int d = SlotWaitCore.Decide(true, far, occ, ShortcutOn("slotwait"), SwfInScope(sim, ShortcutOn("slotwaithh")));
                if (d == SlotWaitCore.kKeep) return n;
                int[] c = PatchCounters();
                if (!st.SlwSeen)
                {
                    st.SlwSeen = true;
                    c[kSlwCases]++;
                    if (path.DestObj is Crib) c[kSlwCrib]++;
                    c[d == SlotWaitCore.kUse ? kSlwUsed : d == SlotWaitCore.kWould ? kSlwWould : kSlwExempt]++;
                    st.SlwText = "end " + far.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m from the goal, on it at cycle "
                        + st.Blocked + ": " + who + (d == SlotWaitCore.kUse ? ", at the destination" : d == SlotWaitCore.kWould ? ", would count at the destination" : ", exempt (household)");
                }
                if (d != SlotWaitCore.kUse) return n;
                foreach (Sim s in near)
                    if (s != null && s != sim && !s.HasBeenDestroyed && s.SimDescription != null) n = SwfAdd(sim, s, true, n);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSlwErrors]++; }
            return n;
        }

        static string SlwLine(SwfState st)
        {
            return st.SlwText.Length > 0 ? ", slotwait: " + st.SlwText : "";
        }
    }
}
