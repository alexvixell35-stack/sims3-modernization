using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Scuba;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // mermaidgohome (tuning kMermaidGoHome, ON by default; docs/2164). Island Paradise NPC mermaids called to a dive lot.
    //
    // [verified, decompiled NPCMermaidManager / GoHereAndScubaDive / Sim.MakeSimGoHome / Sim.InternalOnSetLotCurrent]
    // When a selectable Sim dives, EA asks for NPC mermaids (RequestNPCMermaidToDiveLot); HandleNPCMermaidRequests then calls
    // BringMermaidTowniesToDiveLot, which instantiates members of the homeless Mermaid household outside the lot
    // (InstantiateMermaidOutsideLot) and queues GoHereAndScubaDive (RequiredNPCBehavior, not cancellable by the player) to
    // the lot's centre. Two ways leave the Sim standing there for good:
    //   (a) InteractionQueue.Add refuses the push: the else branch is empty (leads-late-eps-1221 #5);
    //   (b) the trip fails: GoHereAndScubaDive.Run pushes SwimHere / BoatHere with CreateInstanceWithCallbacks(..., null,
    //       Completed, null), so no failure callback; a failed or cancelled swim (or a failed push) just ends.
    // Nothing sends her away afterwards: she has no role or situation, and InternalOnSetLotCurrent sets the GoHome motive
    // to 100 for a Sim with no home lot, so autonomy never picks Go Home. The lot's request count also keeps the failed
    // trip: only ScubaDive.Run (on arrival) lowers it through ClearNPCMermaidToDiveLotRequest.
    // Fix: an outer hook on BringMermaidTowniesToDiveLot notes which Sims it instantiated (EA's GetValidMermaidVisitors
    // before and after) and their GoHereAndScubaDive in a per-Sim table; (a) a Sim without one is sent home at once; (b)
    // InteractionInstance.CallCallbackOnFailure, scoped by that table to exactly that GoHereAndScubaDive or the swim it
    // pushed (the IopWithCallbacks whose completion callback belongs to it), lowers the lot's count with EA's
    // ClearNPCMermaidToDiveLotRequest and sends the Sim home with EA's Sim.MakeSimGoHome (homeless: GoToVirtualHome,
    // EA's walk away and fade). Both run on the next tick (a LoopTask), outside the queue code that fired the failure.
    // NPC only: never a household, selected or unknown-scope Sim (IsPlayerSim). No teleport; the Sim walks or swims off.
    //
    // Counters: [28704] sent home after a failed trip (on), [28705] sent home after a refused queue add (on),
    // [28706] would send home (switch off), [28707] errors, [28708] trips noted. Check: MermaidGoHomeChecks.cs.
    public static partial class Fixes
    {
        const int kMghTrip = 28704, kMghAdd = 28705, kMghWould = 28706, kMghErrors = 28707, kMghNoted = 28708;

        sealed class MghTrip { public InteractionInstance GoHere; public ulong LotId; }
        static readonly Dictionary<Sim, MghTrip> sMghTrips = new Dictionary<Sim, MghTrip>();
        static FieldInfo sMghOnDone;  // IopWithCallbacks.mCallbackOnCompletion (protected)

        static void ApplyMermaidGoHome()
        {
            if (!Instantiator.kMermaidGoHome) { AppliedLog().Add("mermaidgohome: off at load, not swapped"); return; }
            sMghOnDone = typeof(IopWithCallbacks).GetField("mCallbackOnCompletion", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (sMghOnDone == null) { AppliedLog().Add("mermaidgohome: not found: IopWithCallbacks.mCallbackOnCompletion"); return; }
            if (!Patch(typeof(NPCMermaidManager), "BringMermaidTowniesToDiveLot", new Type[] { typeof(ulong) }, typeof(MghBringHook), "BringHook", "BringOrig")) return;
            Patch(typeof(InteractionInstance), "CallCallbackOnFailure", new Type[] { typeof(Sim) }, typeof(MghFailHook), "FailHook", "FailOrig");
        }

        // Pure (also used by the check): what to do for a Sim the trip left behind. 0 = nothing (player scope), 1 = would
        // (switch off), 2 = send home.
        internal static int MghDecide(bool on, bool playerScope)
        {
            if (playerScope) return 0;
            return on ? 2 : 1;
        }

        // Pure: is this failing interaction the noted trip or the swim it pushed?
        internal static bool MghIsTrip(object failing, object noted, object completionTarget)
        {
            return noted != null && (failing == noted || completionTarget == noted);
        }

        static void MghSendHome(Sim sim, ulong lotId, bool tripFailed)
        {
            int[] c = PatchCounters();
            int d = MghDecide(ShortcutOn("mermaidgohome"), IsPlayerSim(sim));
            if (d == 0) return;
            if (d == 1) { c[kMghWould]++; return; }
            Simulator.AddObject(new LoopTask(delegate
            {
                try
                {
                    if (sim.HasBeenDestroyed || !sim.InWorld) return;
                    if (tripFailed)
                    {
                        Lot lot = LotManager.GetLot(lotId);
                        if (lot != null) NPCMermaidManager.ClearNPCMermaidToDiveLotRequest(lot);
                    }
                    if (Sim.MakeSimGoHome(sim, false)) c[tripFailed ? kMghTrip : kMghAdd]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMghErrors]++; }
            }));
        }

        public class MghBringHook
        {
            public static int BringHook(ulong lotId)
            {
                List<SimDescription> before = null;
                try { before = NPCMermaidManager.GetValidMermaidVisitors(); }
                catch (Exception) { PatchCounters()[kMghErrors]++; }
                int n = BringOrig(lotId);
                if (before == null || before.Count == 0) return n;
                int[] c = PatchCounters();
                try
                {
                    // drop notes of Sims that left the world (bounded by the Mermaid household anyway)
                    List<Sim> gone = null;
                    foreach (KeyValuePair<Sim, MghTrip> kv in sMghTrips)
                        if (kv.Key == null || kv.Key.HasBeenDestroyed || !kv.Key.InWorld) { if (gone == null) gone = new List<Sim>(); gone.Add(kv.Key); }
                    if (gone != null) foreach (Sim s in gone) sMghTrips.Remove(s);
                    foreach (SimDescription d in before)
                    {
                        Sim sim = d == null ? null : d.CreatedSim;
                        if (sim == null || sim.HasBeenDestroyed || sim.InteractionQueue == null) continue;
                        InteractionInstance trip = null;
                        foreach (InteractionInstance ii in sim.InteractionQueue.InteractionList)
                            if (ii is GoHereAndScubaDive) { trip = ii; break; }
                        if (trip != null)
                        {
                            MghTrip t = new MghTrip();
                            t.GoHere = trip; t.LotId = lotId;
                            sMghTrips[sim] = t;
                            c[kMghNoted]++;
                        }
                        else MghSendHome(sim, lotId, false);  // EA's Add refused the trip (or it failed before the hook saw it)
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMghErrors]++; }
                return n;
            }
            public static int BringOrig(ulong lotId) { return 0; } // the original
        }

        public class MghFailHook
        {
            public void FailHook(Sim actor)
            {
                FailOrig(actor);
                if (sMghTrips.Count == 0 || actor == null) return;
                try
                {
                    MghTrip t;
                    if (!sMghTrips.TryGetValue(actor, out t)) return;
                    object self = this;
                    InteractionInstance ii = self as InteractionInstance;
                    if (ii == null) return;
                    object target = null;
                    IopWithCallbacks iop = ii.InteractionObjectPair as IopWithCallbacks;
                    if (iop != null)
                    {
                        Delegate done = sMghOnDone.GetValue(iop) as Delegate;
                        if (done != null) target = done.Target;
                    }
                    if (!MghIsTrip(ii, t.GoHere, target)) return;
                    sMghTrips.Remove(actor);
                    MghSendHome(actor, t.LotId, true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMghErrors]++; }
            }
            public void FailOrig(Sim actor) { } // the original
        }
    }
}
