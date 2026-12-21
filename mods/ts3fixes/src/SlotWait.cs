using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Beds;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // slotwait / slotwaithh (docs/2008, default off). Our bug in the obstacle stand-and-wait fixes, found at a household's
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
    // seen on the slot), 11 "timeout"; a replan with the child ignored failed 4 of 4.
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

        // The point a "Sim on the route's end" check of the obstacle wait looks at (shared by StandWait and ClipWait).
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

        // SlotWaitCheck "result": one line "slotwait result (switch on|off): would 9673=, fixed 9672=, errors 9675=, cases 9670=,
        // crib 9671=, exempt 9674=, slotwaithh on|off" (also to ts3native.log).
        // Test only (repro slotwait-force): "force setup" picks an NPC waiter, an object within 30 m (a crib first) whose
        // routing-slot plan ends more than 0.75 m from its centre, and a second NPC. "force trigger" plans the waiter's route
        // with EA's Route.PlanToSlot, sets the second NPC on the plan's end, begins a fresh obstacle-wait state with SlwBegin
        // and runs the blocker scan (SlwBlockers) once, as StandWait does at a blocked cycle. "force read": the verdict line
        // with the trigger's counter deltas (BROKEN = would, nothing at the destination; FIXED = the Sim on the slot counted).
        static Sim sSlwFW, sSlwFB;
        static GameObject sSlwFObj;
        static int[] sSlwFBase, sSlwFAfter;
        static string sSlwFText = "";
        static int sSlwFBlk;
        static readonly List<ulong> sSlwFUsed = new List<ulong>();

        public static string SlotWaitCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "force setup") return SlwForceSetup();
            if (what == "force trigger") return SlwForceTrigger();
            if (what == "force read")
            {
                if (sSlwFAfter == null) return "slotwait force: READ FAILED: run force trigger first";
                int would = sSlwFAfter[kSlwWould] - sSlwFBase[kSlwWould], used = sSlwFAfter[kSlwUsed] - sSlwFBase[kSlwUsed], err = sSlwFAfter[kSlwErrors] - sSlwFBase[kSlwErrors];
                string v = err > 0 ? "NOBUG" : would > 0 && used == 0 && sSlwFBlk == 0 ? "BROKEN" : used > 0 && would == 0 && sSlwFBlk > 0 ? "FIXED" : "NOBUG";
                return "slotwait force (switch " + (ShortcutOn("slotwait") ? "on" : "off") + "): " + sSlwFText + "; blockers " + sSlwFBlk
                    + "; Sim on the slot seen at the destination " + (used > 0 ? 1 : 0) + ", would 9673 +" + would + ", fixed 9672 +" + used + ", errors 9675 +" + err + "; verdict: " + v;
            }
            string line = "slotwait result (switch " + (ShortcutOn("slotwait") ? "on" : "off") + "): would 9673=" + c[kSlwWould] + ", fixed 9672=" + c[kSlwUsed]
                + ", errors 9675=" + c[kSlwErrors] + ", cases 9670=" + c[kSlwCases] + ", crib 9671=" + c[kSlwCrib] + ", exempt 9674=" + c[kSlwExempt]
                + ", slotwaithh " + (ShortcutOn("slotwaithh") ? "on" : "off");
            if (what == "result") DiagLine(line);
            return line;
        }

        static bool SlwFNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove
                && !IsPlayerSim(s) && s.Parent == null && !s.SimInRabbitHolePosture && !sSlwFUsed.Contains(s.ObjectId.Value);
        }

        static string SlwForceSetup()
        {
            sSlwFW = sSlwFB = null; sSlwFObj = null; sSlwFAfter = null; sSlwFBlk = 0; sSlwFText = "";
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!SlwFNpc(s)) continue;
                GameObject best = null;
                foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(s.Position, 30f))
                {
                    if (o == null || o is Sim || o.HasBeenDestroyed || !o.InWorld) continue;
                    Slot[] rs = o.GetRoutingSlots();
                    if (rs == null || rs.Length == 0) continue;
                    if (best == null || (o is Crib && !(best is Crib))) best = o;
                    if (best is Crib) break;
                }
                if (best == null) continue;
                sSlwFW = s; sSlwFObj = best;
                break;
            }
            if (sSlwFW == null) return "slotwait force: SETUP FAILED: no NPC with an object with routing slots within 30 m";
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != sSlwFW && SlwFNpc(s)) { sSlwFB = s; break; }
            if (sSlwFB == null) return "slotwait force: SETUP FAILED: no second NPC to stand on the slot";
            sSlwFUsed.Add(sSlwFW.ObjectId.Value);
            sSlwFUsed.Add(sSlwFB.ObjectId.Value);
            return "slotwait force: setup " + sSlwFW.FullName + " to " + sSlwFObj.GetType().Name + ", " + sSlwFB.FullName + " on its slot";
        }

        static string SlwForceTrigger()
        {
            Sim w = sSlwFW, b = sSlwFB;
            GameObject o = sSlwFObj;
            if (w == null || b == null || o == null || w.HasBeenDestroyed || b.HasBeenDestroyed || o.HasBeenDestroyed) return "slotwait force: TRIGGER FAILED: run force setup first";
            Route r = w.CreateRoute();
            r.PlanToSlot(o, o.GetRoutingSlots());
            Vector3 e;
            if (!r.PlanResult.Succeeded() || !r.GetDestPoint(out e)) return "slotwait force: TRIGGER FAILED: EA's PlanToSlot to " + o.GetType().Name + " failed";
            float far = (e - o.Position).Length();
            if (far <= 0.75f) return "slotwait force: TRIGGER FAILED: the slot plan ends " + far.ToString("0.00") + " m from the centre of " + o.GetType().Name;
            b.InteractionQueue.CancelAllInteractions();
            b.SetPosition(e);
            SwfState st = new SwfState();  // a fresh wait state, not put in the live table
            int[] c = PatchCounters();
            sSlwFBase = (int[])c.Clone();
            SlwBegin(st, r);
            sSlwFBlk = SlwBlockers(st, w, r, o.Position, 0);
            sSlwFAfter = (int[])c.Clone();
            sSlwFText = w.FullName + " to " + o.GetType().Name + " slot (end " + far.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m from the goal), " + b.FullName + " on the end";
            return "slotwait force: triggered " + sSlwFText + "; blockers " + sSlwFBlk;
        }

        static string SlwLine(SwfState st)
        {
            return st.SlwText.Length > 0 ? ", slotwait: " + st.SlwText : "";
        }
    }
}
