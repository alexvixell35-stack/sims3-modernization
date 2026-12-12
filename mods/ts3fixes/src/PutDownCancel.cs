using System;
using System.Collections.Generic;
using System.Text;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;

namespace Ts3Fixes
{
    // A cancelled put-down tries every surface on the lot, then drops the object on the floor (docs/686 §52).
    // [verified, decompiled EA and simler90 UPDATE242 alike] CarrySystem.PutDownOnNearestSurface tries the nearest surface
    // and, when that put-down fails, drops it from the list and tries the next; it never looks at the Sim's exit reasons.
    // CarrySystem.PutDown runs it on the room's surfaces, then on every valid surface of the lot, then PutDownOnFloor, which
    // leaves the object at the Sim's feet when its own walk fails. A put-down that runs as the posture transition of the
    // next interaction (InteractionQueue.ProcessOneInteraction: mCurrentTransitionInteraction) gets a cancel reason when
    // that interaction is cancelled meanwhile (CancelNthInteraction adds the reason to the actor while a transition runs;
    // RemoveLowerPriorityInteractions cancels with HigherPriorityNext); so does the put-down the queue then runs as its
    // head when it is cancelled in turn. Each walk then stops as soon as it is planned.
    // Log 2026-12-12 (a birthday, 8 household Sims at one cake): two Sims holding plates planned 25 and 26 such routes,
    // each ended HigherPriorityNext within 0.1 s. After the failed transition the queue's own code (ProcessOneInteraction,
    // CancelExternal branch) queues the posture's standing transition, a new put-down that starts with the reasons cleared.
    //
    // putdowncancel (Sims the player does not control) / putdowncancelhh (household and selected Sims too) / putdowncancellog
    //   Only a CarrySystem.PutDownHeldObject that runs as a posture transition, or as the queue's head without MustRun
    //   (the carry posture's standing transition the queue adds after a cancelled transition), while the Sim has a cancel
    //   reason (ExitReason.CancelExternal):
    //   - each further surface is refused at once (no route is planned);
    //   - the floor drop that follows is skipped: the object stays in the hand, in the carry posture. The next action
    //   puts it down first, as its posture transition (PutDownCarriedObjects queues nothing while the carry posture holds).
    //   The queue's MustRun put-down (PutDownCarriedObjects, with a failure callback) and put-downs inside other
    //   interactions keep the game's code; they are counted apart.
    //   Run pdc-1212a (Bunch house, orders cancelled twice while plates were carried): every looping put-down was the
    //   head kind (PutDownHeldObject, UserDirected, cancelled UserCanceled), 18 surfaces each, then the floor.
    // Off = compare mode: counted (one log line per put-down with putdowncancellog), nothing changed. Counters 9430-9437.
    public static partial class Fixes
    {
        const int kPdcTries = 9430, kPdcRefused = 9431, kPdcTriedOk = 9432, kPdcFloor = 9433, kPdcKept = 9434,
            kPdcOther = 9435, kPdcErrors = 9436, kPdcLines = 9437;
        const ExitReason kPdcCancel = ExitReason.CancelExternal;

        // Kind: 0 not looked at yet, 1 posture transition, 2 the queue's head without MustRun, 3 other (MustRun, or inside
        // another interaction): 1 and 2 may be changed.
        sealed class PdcRun { public int Tries, Refused, Ok, Kind; public bool Logged; }
        static readonly Dictionary<ulong, PdcRun> sPdcRuns = new Dictionary<ulong, PdcRun>();

        // CarrySystem.PutDown(Sim, SurfaceType, bool) starts / ends (BookHandPutDownHook): one run per Sim.
        static void PdcBegin(Sim sim) { if (sim != null) sPdcRuns[sim.ObjectId.Value] = new PdcRun(); }
        static void PdcEnd(Sim sim) { if (sim != null) sPdcRuns.Remove(sim.ObjectId.Value); }

        static int PdcKind(Sim sim)
        {
            InteractionQueue q = sim.InteractionQueue;
            if (q == null) return 3;
            if (q.TransitionInteraction is CarrySystem.PutDownHeldObject) return 1;
            if (q.TransitionInteraction != null) return 3;
            InteractionInstance h = q.GetHeadInteraction();
            return h is CarrySystem.PutDownHeldObject && !h.MustRun ? 2 : 3;
        }

        static bool PdcAct(Sim sim, int kind)
        {
            return (kind == 1 || kind == 2) && ShortcutOn("putdowncancel") && (ShortcutOn("putdowncancelhh") || !IsPlayerSim(sim));
        }

        // B12PpHook.PutHook, before each surface: 0 = no cancel reason (the game's put-down), 1 = a try with a cancel reason
        // left to the game, 2 = refused (no route).
        static int PdcSurface(Sim sim)
        {
            try
            {
                if (sim == null || (sim.ExitReason & kPdcCancel) == 0 || sim.GetObjectInRightHand() == null) return 0;
                PdcRun r;
                if (!sPdcRuns.TryGetValue(sim.ObjectId.Value, out r)) return 0;  // not inside CarrySystem.PutDown
                int[] c = PatchCounters();
                r.Tries++; c[kPdcTries]++;
                if (r.Kind == 0) r.Kind = PdcKind(sim);
                if (r.Kind == 3) { c[kPdcOther]++; return 1; }
                if (!PdcAct(sim, r.Kind)) return 1;
                r.Refused++; c[kPdcRefused]++;
                return 2;
            }
            catch (Exception) { PatchCounters()[kPdcErrors]++; return 0; }
        }

        // B12PpHook.PutHook, after a surface tried with a cancel reason (PdcSurface 1): did the game's put-down still succeed?
        static void PdcSurfaceResult(Sim sim, bool ok)
        {
            PdcRun r;
            if (ok && sim != null && sPdcRuns.TryGetValue(sim.ObjectId.Value, out r)) { r.Ok++; PatchCounters()[kPdcTriedOk]++; }
        }

        // CarrySystem.PutDownOnFloor(Sim): true = skip the drop (the object stays in the hand).
        static bool PdcFloor(Sim sim)
        {
            try
            {
                PdcRun r;
                if (sim == null || !sPdcRuns.TryGetValue(sim.ObjectId.Value, out r)) return false;
                if ((sim.ExitReason & kPdcCancel) == 0 || sim.GetObjectInRightHand() == null) return false;
                if (r.Kind == 0) r.Kind = PdcKind(sim);  // no surface was tried with the reason (none on the lot, or the cancel came later)
                int[] c = PatchCounters();
                c[kPdcFloor]++;
                bool act = PdcAct(sim, r.Kind);
                if (act) c[kPdcKept]++;
                PdcLog(sim, r, act);
                return act;
            }
            catch (Exception) { PatchCounters()[kPdcErrors]++; return false; }
        }

        static void PdcLog(Sim sim, PdcRun r, bool act)
        {
            if (r.Logged || !ShortcutOn("putdowncancellog")) return;
            r.Logged = true;
            PatchCounters()[kPdcLines]++;
            InteractionQueue q = sim.InteractionQueue;
            StringBuilder b = new StringBuilder("putdowncancel: ").Append(sim.FullName).Append(IsPlayerSim(sim) ? " household" : " npc")
                .Append(", holds ").Append(sim.GetObjectInRightHand().GetType().Name).Append(", exit ").Append(sim.ExitReason)
                .Append(", put-down ").Append(r.Kind == 1 ? "transition" : r.Kind == 2 ? "queue head" : "MustRun or inside another interaction").Append(", surfaces tried ").Append(r.Tries)
                .Append(" (refused ").Append(r.Refused).Append(", walked ok ").Append(r.Ok).Append("), floor: ")
                .Append(act ? "kept in hand" : "dropped").Append("; queue");
            if (q != null)
                foreach (InteractionInstance i in q.InteractionList)
                    b.Append(' ').Append(i.GetType().Name).Append('(').Append(i.GetPriority().Level).Append(i.MustRun ? ",mustrun" : "")
                        .Append(i.Cancelled ? ",cancelled " + i.CancelledReason : "").Append(')');
            DiagLine(b.ToString());
        }

        public static class PdcFloorHook
        {
            public static void FloorHook(Sim sim)
            {
                if (PdcFloor(sim)) return;
                FloorOrig(sim);
            }
            public static void FloorOrig(Sim sim) { }  // receives CarrySystem.PutDownOnFloor(Sim)'s original body
        }

        static void ApplyPutDownCancel()
        {
            Patch(typeof(CarrySystem), "PutDownOnFloor", new Type[] { typeof(Sim) }, typeof(PdcFloorHook), "FloorHook", "FloorOrig");
        }

        // Where the plates are: in a Sim's hand, on an object (a surface), or on the floor (no parent).
        static string PdcPlates()
        {
            int hand = 0, surface = 0, floor = 0;
            foreach (ServingContainerSingle s in Sims3.Gameplay.Queries.GetObjects<ServingContainerSingle>())
            {
                if (s == null || !s.InWorld) continue;
                if (s.Parent is Sim) hand++; else if (s.Parent != null) surface++; else floor++;
            }
            return "in hand " + hand + ", on a surface " + surface + ", on the floor " + floor;
        }

        public static string PutDownCancelCheck()
        {
            int[] c = PatchCounters();
            return "putdowncancel " + (ShortcutOn("putdowncancel") ? "on" : "off") + (ShortcutOn("putdowncancelhh") ? " +hh" : "")
                + ": surfaces tried with a cancel reason " + c[kPdcTries] + " (refused " + c[kPdcRefused] + ", EA's walk still ok " + c[kPdcTriedOk]
                + ", MustRun or inside another interaction " + c[kPdcOther] + "), floor drops after a cancel " + c[kPdcFloor] + " (kept in hand " + c[kPdcKept]
                + "), lines " + c[kPdcLines] + ", errors " + c[kPdcErrors] + ", runs open " + sPdcRuns.Count + "; plates " + PdcPlates();
        }
    }
}
