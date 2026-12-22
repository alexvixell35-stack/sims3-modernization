using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // inserttraitorder (tuning kInsertTraitOrder, ON by default, EA logic order fix; docs/4403).
    //
    // [verified, decompiled InteractionQueue.InsertInteraction] the private insert runs, in this order: the telemetry event
    // for a selectable Sim's autonomous action, the 200-entry guard, mActor.Autonomy.AssignTraitDeterminingLastDecision(
    // entry.InteractionObjectPair), the (dead: entry was used above) null check, entry.Test(), and only then the insert.
    // AssignTraitDeterminingLastDecision (selectable Sims only) picks the trait the UI shows as the reason for the last
    // decision (TryToSetTraitToDisplay, from the outputs' trait commodities or the social's trait tips, which also bump
    // the trait tip counters). So a push that fails its Test and never enters the queue still changes the trait shown and
    // the trait tips.
    // Fix: the trait assignment for this entry waits until EA's insert succeeds and then runs EA's own method once; a
    // failed insert assigns nothing. A null entry returns false instead of EA's NullReferenceException on entry.Autonomous.
    // The queue, its order and every Test are EA's; the telemetry event is left where EA sends it. The hooks go in only
    // when the switch is on at load.
    //
    // Counters: [40030] assignment dropped for an entry whose insert failed (NPC: never, EA's assign is a no-op for them),
    // [40031] the same for a household or selected Sim, [40032] errors, [40033] would (switch off: EA assigned the trait
    // for an entry that then failed its Test).
    public static partial class Fixes
    {
        const int kItoFixed = 40030, kItoFixedHh = 40031, kItoErrors = 40032, kItoWould = 40033;
        // entries whose trait assignment is held while EA's insert runs (InsertInteraction can yield inside Test, so one
        // static slot is not enough); value = EA asked for the assignment
        static readonly Dictionary<InteractionObjectPair, bool> sItoHeld = new Dictionary<InteractionObjectPair, bool>();

        static void ApplyInsertTraitOrder()
        {
            if (!ShortcutOn("inserttraitorder")) return;
            if (!Patch(typeof(Sims3.Gameplay.Autonomy.Autonomy), "AssignTraitDeterminingLastDecision", new Type[] { typeof(InteractionObjectPair) }, typeof(ItoAssignHook), "AssignHook", "AssignOrig")) return;
            Patch(typeof(InteractionQueue), "InsertInteraction", new Type[] { typeof(InteractionInstance), typeof(int) }, typeof(ItoQueueHook), "InsertHook", "InsertOrig");
        }

        // Pure (also used by the check): run the held assignment after EA's insert?
        internal static bool ItoAssignAfter(bool inserted, bool asked) { return inserted && asked; }

        public class ItoAssignHook
        {
            public void AssignHook(InteractionObjectPair iop)
            {
                if (iop != null && sItoHeld.ContainsKey(iop) && ShortcutOn("inserttraitorder")) { sItoHeld[iop] = true; return; }  // held until the insert succeeds
                AssignOrig(iop);
            }
            public void AssignOrig(InteractionObjectPair iop) { } // the original
        }

        public class ItoQueueHook
        {
            public bool InsertHook(InteractionInstance entry, int index)
            {
                if (entry == null) { PatchCounters()[kItoErrors]++; return false; }  // EA throws NullReferenceException on entry.Autonomous
                InteractionObjectPair iop = entry.InteractionObjectPair;
                Sim actor = entry.InstanceActor;
                if (iop == null || actor == null || !actor.IsSelectable || sItoHeld.ContainsKey(iop))
                {
                    // EA's assign does nothing for a Sim that is not selectable; nothing to hold
                    bool plain = InsertOrig(entry, index);
                    if (!plain && iop != null && actor != null && actor.IsSelectable && !ShortcutOn("inserttraitorder")) PatchCounters()[kItoWould]++;
                    return plain;
                }
                sItoHeld[iop] = false;
                bool ok = false, asked = false;
                try { ok = InsertOrig(entry, index); }
                finally
                {
                    sItoHeld.TryGetValue(iop, out asked);
                    sItoHeld.Remove(iop);
                }
                if (!ShortcutOn("inserttraitorder")) { if (!ok) PatchCounters()[kItoWould]++; return ok; }  // switch off: the hook did not hold it
                if (asked && !ok) PatchCounters()[IsPlayerSim(actor) ? kItoFixedHh : kItoFixed]++;
                if (ItoAssignAfter(ok, asked))
                {
                    try { if (actor.Autonomy != null) actor.Autonomy.AssignTraitDeterminingLastDecision(iop); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kItoErrors]++; }
                }
                return ok;
            }
            public bool InsertOrig(InteractionInstance entry, int index) { return false; } // the original
        }

        // InsertTraitOrderCheck run|result (docs/4403). Read-only.
        public static object InsertTraitOrderCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("inserttraitorder");
            string line = "inserttraitorder result (switch " + (on ? "on" : "off") + "): would 40033=" + c[kItoWould] + ", fixed 40030=" + c[kItoFixed]
                + ", fixed hh 40031=" + c[kItoFixedHh] + ", errors 40032=" + c[kItoErrors];
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "inserttraitorder <run|result>";
            bool rows = ItoAssignAfter(true, true) && !ItoAssignAfter(false, true) && !ItoAssignAfter(true, false);
            return "inserttraitorder check: rows=" + rows + ", held " + sItoHeld.Count + "; " + line;
        }
    }
}
