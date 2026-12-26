using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lifeguardrelist (tuning kLifeguardRelist, ON by default; docs/2257). Lifeguard beach shifts keep finding Sims to rescue.
    //
    // [verified, decompiled Lifeguard.BeachSurvey] Every kLifeguardEventRepeat minutes CheckLifeguardEvents picks a random
    // candidate from GetLifeguardEventCandidates (Sims on the job lot that pass IsValidSim) and pushes a PanicAttack or a
    // FakeInjury on it; OnSuccessfullInteractionPush then puts the Sim's id into mSimsPushed, and IsValidSim refuses every id
    // in that list. The only removal is OnFailedToNeedRescue, the failure callback of the pushed interaction. But PanicAttack.Run
    // returns true on its no-panic path (the Sim swims 15-45 minutes and panics with kChanceToPanic 0.4, so 60% of the time
    // it never needs a rescue) and after a rescue; FakeInjury.Run returns true when a teen's coin flip skips the injury and
    // when the loop ends. So nearly every Sim the job ever pushed stays "used" until the shift ends, and on a beach with few
    // NPCs GetLifeguardEventCandidates soon returns null: no more events, the active career stalls. The callback's name
    // ("failed to need rescue") says what EA meant: a Sim who did not end up needing the lifeguard is free again.
    // Fix (EA's chances and timings untouched, no Sim is pushed or moved by this code):
    //   1. after EA's PanicAttack.Cleanup / FakeInjury.Cleanup (which already unregisters the Sim from mSimsToHelp), the Sim's
    //      id leaves its job's mSimsPushed unless the Sim still waits for a rescue (in mSimsToHelp) or has another PanicAttack /
    //      FakeInjury queued;
    //   2. when GetLifeguardEventCandidates finds nobody although Sims on the lot pass every other IsValidSim test, the ids
    //      in mSimsPushed whose Sim has no PanicAttack / FakeInjury queued are dropped and EA's search runs again (covers
    //      ids that no Cleanup ever cleared: a reset Sim, a save made mid-event).
    // IsValidSim already refuses selectable Sims, so the events still go only to NPCs; the lifeguard (often the player's
    // Sim) just gets the events EA's alarm asks for. The hooks go in only when the switch is on at load; flipped off at
    // runtime they keep EA's list and count "would".
    // Overlap: lifeguardsurvey (Batch582Logic.cs, docs/582 §7) hooks Job.OnCompletion and removes the orphaned event alarm;
    // lifeguardquit (Batch590Logic.cs, docs/590 B4) hooks Terrain.SurveyBeach.SurveyLot. Neither touches these three
    // methods; with lifeguardsurvey on, CheckLifeguardEvents stops after the job ends, so this list work only runs during a
    // live shift.
    //
    // Counters: [29160] ids dropped at the end of an event (on), [29161] times the spent list was pruned (on),
    // [29162] would drop (switch off), [29163] would prune (switch off), [29164] errors. Check: LifeguardRelistChecks.cs.
    public static partial class Fixes
    {
        const int kLgrDropped = 29160, kLgrPruned = 29161, kLgrWouldDrop = 29162, kLgrWouldPrune = 29163, kLgrErrors = 29164;

        static readonly FieldInfo sLgrPushed = typeof(Lifeguard.BeachSurvey).GetField("mSimsPushed", kInstAll);
        static readonly FieldInfo sLgrHelp = typeof(Lifeguard.BeachSurvey).GetField("mSimsToHelp", kInstAll);

        static void ApplyLifeguardRelist()
        {
            if (!ShortcutOn("lifeguardrelist")) return;
            string missing = ((sLgrPushed == null ? "BeachSurvey.mSimsPushed " : "")
                + (sLgrHelp == null ? "BeachSurvey.mSimsToHelp" : "")).Trim();
            if (missing.Length > 0) { AppliedLog().Add("lifeguardrelist: not found: " + missing); return; }
            Patch(typeof(Lifeguard.PanicAttack), "Cleanup", Type.EmptyTypes, typeof(LgrPanicHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(Lifeguard.FakeInjury), "Cleanup", Type.EmptyTypes, typeof(LgrInjuryHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(Lifeguard.BeachSurvey), "GetLifeguardEventCandidates", Type.EmptyTypes, typeof(LgrCandHook), "CandHook", "CandOrig");
        }

        // Pure (also used by the check): drop the id at the end of its event? Listed, not waiting for a rescue, no other event queued.
        internal static bool LgrDrop(bool listed, bool awaitsRescue, bool inEvent)
        {
            return listed && !awaitsRescue && !inEvent;
        }

        // Pure: prune the spent list? EA found nobody, yet Sims pass every other test and at least one listed id is free.
        internal static bool LgrPrune(bool eaFoundNone, int otherwiseValid, int freeListed)
        {
            return eaFoundNone && otherwiseValid > 0 && freeListed > 0;
        }

        // Has the Sim a PanicAttack or a FakeInjury running or queued (EA's own queue test)?
        internal static bool LgrInEvent(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return false;
            return s.InteractionQueue.HasInteractionOfType(typeof(Lifeguard.PanicAttack)) || s.InteractionQueue.HasInteractionOfType(typeof(Lifeguard.FakeInjury));
        }

        static bool LgrIdInEvent(ulong id)
        {
            SimDescription sd = SimDescription.Find(id);
            return sd != null && LgrInEvent(sd.CreatedSim);
        }

        // After EA's Cleanup of the event the job pushed on this Sim.
        internal static void LgrEnded(object job, Sim actor)
        {
            if (job == null || actor == null || actor.SimDescription == null) return;
            int[] c = PatchCounters();
            try
            {
                List<ulong> pushed = sLgrPushed.GetValue(job) as List<ulong>;
                ulong id = actor.SimDescription.SimDescriptionId;
                if (pushed == null || !pushed.Contains(id)) return;  // EA's failure callback already took it out, or the job ended
                List<ulong> help = sLgrHelp.GetValue(job) as List<ulong>;
                if (!LgrDrop(true, help != null && help.Contains(id), LgrInEvent(actor))) return;
                if (!ShortcutOn("lifeguardrelist")) { c[kLgrWouldDrop]++; return; }
                pushed.Remove(id);
                c[kLgrDropped]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kLgrErrors]++; }
        }

        public class LgrPanicHook
        {
            public void CleanupHook()
            {
                try { CleanupOrig(); }
                finally { Lifeguard.PanicAttack pa = (Lifeguard.PanicAttack)(object)this; LgrEnded(pa.mSurveyJob, pa.Actor); }
            }
            public void CleanupOrig() { } // receives Lifeguard.PanicAttack.Cleanup's original body
        }

        public class LgrInjuryHook
        {
            public void CleanupHook()
            {
                try { CleanupOrig(); }
                finally { Lifeguard.FakeInjury fi = (Lifeguard.FakeInjury)(object)this; LgrEnded(fi.mSurveyJob, fi.Actor); }
            }
            public void CleanupOrig() { } // receives Lifeguard.FakeInjury.Cleanup's original body
        }

        public class LgrCandHook
        {
            public List<Sim> CandHook()
            {
                List<Sim> r = CandOrig();
                if (r != null) return r;
                object job = this;
                List<ulong> pushed = sLgrPushed.GetValue(job) as List<ulong>;
                if (pushed == null || pushed.Count == 0) return r;
                int[] c = PatchCounters();
                try
                {
                    // EA's own search with the pushed list out of the way: who passes every other IsValidSim test?
                    List<Sim> others;
                    sLgrPushed.SetValue(job, null);
                    try { others = CandOrig(); }
                    finally { sLgrPushed.SetValue(job, pushed); }
                    int free = 0;
                    foreach (ulong id in pushed) if (!LgrIdInEvent(id)) free++;
                    if (!LgrPrune(true, others != null ? others.Count : 0, free)) return r;
                    if (!ShortcutOn("lifeguardrelist")) { c[kLgrWouldPrune]++; return r; }
                    pushed.RemoveAll(LgrIdFree);
                    c[kLgrPruned]++;
                    return CandOrig();
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kLgrErrors]++; }
                return r;
            }
            public List<Sim> CandOrig() { return null; } // receives BeachSurvey.GetLifeguardEventCandidates' original body
        }

        static bool LgrIdFree(ulong id) { return !LgrIdInEvent(id); }
    }
}
