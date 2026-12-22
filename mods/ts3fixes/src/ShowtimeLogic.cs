using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Showtime logic fixes (docs/571 §9-11), each off by default.
    //
    // steadygigmiss (kSteadyGigMiss, docs/571 §9) [verified, PerformanceCareer.cs / Gig.cs / Job.cs / EventTracker.cs]:
    //   SetAttributesForNewJob registers PerformanceCareer.OnJobMissed for kOccupationJobMissed with no actor filter.
    //   OnJobMissed counts a miss on the performer's steady gig of today, and two misses cancel it. The event is sent for
    //   ANY Sim's missed job (Gig/Job.OnJobTimeout, AcademicCourse), so every performer with a steady gig today is charged
    //   for other Sims' missed gigs, jobs and classes and can lose a steady gig they performed. The listener is also not
    //   registered again after a load (EventTracker starts empty each world), so in a loaded save missed steady gigs are
    //   never counted. Fix: OnJobMissed counts only a missed job of the same career; at world load each performance
    //   career's listener is registered again (once per world). Counters [2597] other Sims' misses ignored,
    //   [2598] listeners registered at load, [2599] errors.
    // npcshowstuck (kNpcShowStuck, docs/571 §10) [verified, NPCShowManager.cs / PerformanceCareer.cs]: the daily 1:00
    //   CreateNPCShow returns at once while the [PersistableStatic] isNPCShowScheduled is true; only ForceStartGig clears
    //   it, and that returns early when the NPC's gig is gone (a household performer booked the same venue and day,
    //   which removes the NPC gig; the gig was cancelled; the townie was culled). The flag then stays true for the rest of
    //   the save: no NPC shows and no NPC tip performers ever again, and the newspaper / map tag keep the old show.
    //   Fix: at 1:00, a flag whose show started more than 12 sim hours ago (or has no time) is cleared with EA's
    //   ClearShowTags before EA's code runs. (The booked NPC's disabled autonomy is not touched: docs/571 §10.)
    //   Counters [2600] stale flags cleared, [2601] errors.
    // npcshowautonomy / npcshowautonomyhh (docs/973 §3, default off) [verified, NPCShowManager.cs / PerformanceCareer.cs /
    //   Autonomy.cs]: CreateNPCShow switches the booked NPC's autonomy off (IncrementAutonomyDisabled; the count is saved
    //   with the Sim) and keeps no reference to the Sim. The one matching decrement is in ForceStartGig's NPC branch, which
    //   is skipped when the gig is gone by then (a household booking replaced it, it was cancelled), the Sim is not in
    //   the world at the start, or the Sim became selectable (IsNPCGig false). That NPC then never acts on its own again
    //   (no local or meta autonomy), in this session and in the save: the gap docs/571 §10 left open.
    //   Fix: after EA's CreateNPCShow books a show, the booked Sim is found from its gig (venue lot + start time) and
    //   remembered for the session. At a later 1:00 pass, more than 2 sim hours after the show's start, a
    //   still-set isNPCShowScheduled means ForceStartGig's NPC branch never ran (that branch is the only code that clears
    //   the flag, and this check runs before npcshowstuck clears it), so the Sim gets the one decrement EA owed. A cleared
    //   flag means EA released the Sim: the record is dropped, never a second decrement. Rule: EpCareerCore.NpcDecide.
    //   Lives in the CreateNPCShow hook that is already installed; nothing new is hooked. A leak from an earlier session
    //   whose gig is gone cannot be traced to a Sim and stays.
    //   Counters [7010] NPCs remembered, [7011] released, [7012] would release (off), [7013] EA released (record dropped),
    //   [7014] household left (hh off), [7015] Sim gone / autonomy already on, [7016] booked Sim not identified, [7017] errors.
    // gigpullaudience (kGigPullAudience, docs/571 §11) [verified, Gig.cs / PerformanceCareer.cs / Occupation.cs]: the Gig
    //   constructor adds the always-persisted "PullAudience" alarm (one hour before start) and keeps no handle; ShutDown
    //   does not remove it. A gig removed or never scheduled (a booking that replaced an NPC gig, a cancelled steady gig,
    //   quitting the career, CreateGigFromSpec failing after the constructor ran) still resets the venue's show floors,
    //   spawns crowd monsters and routes NPC audiences to a venue with no show. Fix: PrepareVenueForShow does nothing for
    //   a gig that is not among its career's jobs, or whose career its Sim no longer has. Counters [2602] stale pulls
    //   skipped, [2603] errors.
    // Checks: ShowtimeLogicChecks.cs.
    public static partial class Fixes
    {
        static readonly List<PerformanceCareer> sSgRegistered = new List<PerformanceCareer>();
        static bool sSgHooked;

        static void ApplyShowtimeLogic()
        {
            Patch(typeof(PerformanceCareer), "OnJobMissed", typeof(SteadyGigHook), "MissedHook", "MissedOrig");
            Patch(typeof(NPCShowManager), "CreateNPCShow", typeof(NpcShowHook), "CreateHook", "CreateOrig");
            if (sFtcSpec == null) AppliedLog().Add("gigpullaudience: Job.Specification not found, not patched");
            else Patch(typeof(Gig), "PrepareVenueForShow", typeof(GigPullHook), "PullHook", "PullOrig");
            if (!sSgHooked)
            {
                sSgHooked = true;
                World.OnWorldQuitEventHandler += delegate { sSgRegistered.Clear(); sNsaSim = 0; };
            }
        }

        // ---- steadygigmiss ----
        // Count the miss for this career? EA: always. Fixed: only a missed job of this same career.
        internal static bool SgCount(bool on, bool jobOfThisCareer)
        {
            return !on || jobOfThisCareer;
        }

        public class SteadyGigHook
        {
            public ListenerAction MissedHook(Sims3.Gameplay.EventSystem.Event e)
            {
                try
                {
                    // docs/990 5d: a career whose description was disposed is gone for good; its listener (EA's, or ours
                    // from SteadyGigMissWorldLoad) is dropped instead of staying for the session with that description
                    PerformanceCareer me = (PerformanceCareer)(object)this;
                    if (ListenerOwnersCore.OwnerGoneForGood(me.OwnerDescription == null, me.OwnerDescription != null && me.OwnerDescription.IsValidDescription))
                    {
                        sSgRegistered.Remove(me);
                        PatchCounters()[5862]++;
                        return ListenerAction.Remove;
                    }
                    if (ShortcutOn("steadygigmiss"))
                    {
                        OccupationJobEvent oe = e as OccupationJobEvent;
                        Sims3.Gameplay.Careers.Job j = oe == null ? null : oe.Job;
                        bool mine = j != null && sFtcSpec != null && sFtcSpec.GetValue(j) is JobCreationSpec && ((JobCreationSpec)sFtcSpec.GetValue(j)).mOccupation == (object)this;
                        if (!SgCount(true, mine)) { PatchCounters()[2597]++; return ListenerAction.Keep; }
                    }
                }
                catch (Exception) { PatchCounters()[2599]++; }
                return MissedOrig(e);
            }

            // MissedHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public ListenerAction MissedHook_v036(Sims3.Gameplay.EventSystem.Event e)
            {
                try
                {
                    if (ShortcutOn("steadygigmiss"))
                    {
                        OccupationJobEvent oe = e as OccupationJobEvent;
                        Sims3.Gameplay.Careers.Job j = oe == null ? null : oe.Job;
                        bool mine = j != null && sFtcSpec != null && sFtcSpec.GetValue(j) is JobCreationSpec && ((JobCreationSpec)sFtcSpec.GetValue(j)).mOccupation == (object)this;
                        if (!SgCount(true, mine)) { PatchCounters()[2597]++; return ListenerAction.Keep; }
                    }
                }
                catch (Exception) { PatchCounters()[2599]++; }
                return MissedOrig(e);
            }
            public ListenerAction MissedOrig(Sims3.Gameplay.EventSystem.Event e) { return ListenerAction.Keep; }
        }

        // World load finished (Instantiator): register each performance career's missed-job listener, as
        // SetAttributesForNewJob did when the career began (EventTracker is empty after a load).
        public static void SteadyGigMissWorldLoad()
        {
            try
            {
                if (!ShortcutOn("steadygigmiss")) return;
                foreach (SimDescription d in Household.EveryHumanSimDescription())
                {
                    PerformanceCareer pc = d == null ? null : d.Occupation as PerformanceCareer;
                    if (pc == null || sSgRegistered.Contains(pc)) continue;
                    EventTracker.AddListener(EventTypeId.kOccupationJobMissed, pc.OnJobMissed);
                    sSgRegistered.Add(pc);
                    PatchCounters()[2598]++;
                }
            }
            catch (Exception) { PatchCounters()[2599]++; }
        }

        // ---- npcshowstuck ----
        internal static bool NsStale(bool on, bool flag, bool hasTime, float hoursSinceStart)
        {
            return on && flag && (!hasTime || hoursSinceStart > 12f);
        }

        public class NpcShowHook
        {
            public static void CreateHook()
            {
                NsaSettle();  // before npcshowstuck: it reads the flag that fix clears
                try
                {
                    if (ShortcutOn("npcshowstuck") && NPCShowManager.isNPCShowScheduled)
                    {
                        DateAndTime t = NPCShowManager.DataTime;
                        bool hasTime = t != DateAndTime.Invalid;
                        if (NsStale(true, true, hasTime, hasTime ? SimClock.ElapsedTime(TimeUnit.Hours, t) : 0f))
                        {
                            NPCShowManager.isNPCShowScheduled = false;
                            NPCShowManager.ClearShowTags();
                            PatchCounters()[2600]++;
                        }
                    }
                }
                catch (Exception) { PatchCounters()[2601]++; }
                // EA's body throws now and then (docs/651 §1); uncaught, AlarmManager drops the daily alarm for good
                bool before = NPCShowManager.isNPCShowScheduled;
                try { CreateOrig(); }
                catch (ResetException) { throw; }
                catch (Exception e) { EaAlarmThrew("NPCShowManager.CreateNPCShow", 4110, e); }
                if (!before && NPCShowManager.isNPCShowScheduled) NsaRemember(true);
            }
            public static void CreateOrig() { }
        }

        // ---- npcshowautonomy ----
        const int kNsaRemembered = 7010, kNsaReleased = 7011, kNsaWould = 7012, kNsaEa = 7013, kNsaLeft = 7014, kNsaGone = 7015, kNsaUnknown = 7016, kNsaErrors = 7017;
        static ulong sNsaSim;            // SimDescriptionId of the NPC CreateNPCShow booked (session only), 0 = none
        static DateAndTime sNsaStart;    // that show's start time

        // The Sim whose performance career holds the NPC show's gig (venue lot + start time) with its autonomy switched off.
        // null when none or more than one Sim fits.
        static Sim NsaFind()
        {
            Lot lot = NPCShowManager.TargetLot;
            DateAndTime t = NPCShowManager.DataTime;
            if (lot == null || t == DateAndTime.Invalid) return null;
            Sim found = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Autonomy == null || !s.Autonomy.AutonomyDisabled) continue;
                PerformanceCareer pc = s.OccupationAsPerformanceCareer;
                if (pc == null || pc.Jobs == null) continue;
                bool has = false;
                foreach (Sims3.Gameplay.Careers.Job j in pc.Jobs)
                {
                    Gig g = j as Gig;
                    JobCreationSpec spec = g == null || sFtcSpec == null ? null : sFtcSpec.GetValue(g) as JobCreationSpec;  // Job.Specification
                    if (spec != null && spec.mLot == lot && spec.mStartTime.Ticks == t.Ticks) { has = true; break; }
                }
                if (!has) continue;
                if (found != null) return null;
                found = s;
            }
            return found;
        }

        static void NsaRemember(bool count)
        {
            try
            {
                Sim s = NsaFind();
                if (s == null) { if (count) PatchCounters()[kNsaUnknown]++; return; }
                sNsaSim = s.SimDescription.SimDescriptionId;
                sNsaStart = NPCShowManager.DataTime;
                PatchCounters()[kNsaRemembered]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNsaErrors]++; }
        }

        // The daily pass: gives the remembered NPC the decrement EA owed, or drops the record.
        static void NsaSettle()
        {
            int[] c = PatchCounters();
            try
            {
                bool flag = NPCShowManager.isNPCShowScheduled;
                if (sNsaSim == 0)
                {
                    if (flag) NsaRemember(false);  // a show booked before this session whose gig still exists
                    if (sNsaSim == 0) return;
                }
                Sim sim = null;
                foreach (Sim s in LotManager.Actors)
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.SimDescriptionId == sNsaSim) { sim = s; break; }
                bool off = sim != null && sim.Autonomy != null && sim.Autonomy.AutonomyDisabled;
                int d = EpCareerCore.NpcDecide(ShortcutOn("npcshowautonomy"), ShortcutOn("npcshowautonomyhh"), true, SimClock.ElapsedTime(TimeUnit.Hours, sNsaStart),
                    flag, sim != null, off, false);  // docs/1024: EA bug fix for every Sim
                if (d == EpCareerCore.kNpcWait) return;
                sNsaSim = 0;
                if (d == EpCareerCore.kNpcRelease) { sim.Autonomy.DecrementAutonomyDisabled(); c[kNsaReleased]++; }
                else if (d == EpCareerCore.kNpcWould) c[kNsaWould]++;
                else if (d == EpCareerCore.kNpcEaReleased) c[kNsaEa]++;
                else if (d == EpCareerCore.kNpcHousehold) c[kNsaLeft]++;
                else c[kNsaGone]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kNsaErrors]++; }
        }

        // NpcShowAutonomyCheck 'run': the rule on an NPC whose show start passed with the flag still set (EA's release
        // never ran), with the controls (EA released, inside the grace, nothing recorded). 'result': the counters and the
        // remembered Sim.
        public static object NpcShowAutonomyCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "npcshowautonomy: remembered 7010=" + c[kNsaRemembered] + ", released 7011=" + c[kNsaReleased] + ", would 7012=" + c[kNsaWould] + ", EA released 7013=" + c[kNsaEa]
                + ", household left 7014=" + c[kNsaLeft] + ", gone 7015=" + c[kNsaGone] + ", not identified 7016=" + c[kNsaUnknown] + ", errors 7017=" + c[kNsaErrors]
                + "; remembered now=" + (sNsaSim != 0) + ", show flag=" + NPCShowManager.isNPCShowScheduled;
            if (what == "result") return counters;
            if (what != "run") return "npcshowautonomy <run|result>";
            bool on = ShortcutOn("npcshowautonomy"), onHh = ShortcutOn("npcshowautonomyhh");
            int leak = EpCareerCore.NpcDecide(on, onHh, true, 5f, true, true, true, false);
            bool controls = EpCareerCore.NpcDecide(on, onHh, true, 5f, false, true, true, false) == EpCareerCore.kNpcEaReleased
                && EpCareerCore.NpcDecide(on, onHh, true, 1f, true, true, true, false) == EpCareerCore.kNpcWait
                && EpCareerCore.NpcDecide(on, onHh, false, 5f, true, true, true, false) == EpCareerCore.kNpcWait
                && EpCareerCore.NpcDecide(on, onHh, true, 5f, true, true, false, false) == EpCareerCore.kNpcGone;
            string verdict = !controls ? "UNEXPECTED" : !on ? (leak == EpCareerCore.kNpcWould ? "BROKEN" : "UNEXPECTED") : (leak == EpCareerCore.kNpcRelease ? "FIXED" : "UNEXPECTED");
            return "npcshowautonomy check (switch " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + "): NPC left with autonomy off is released=" + (leak == EpCareerCore.kNpcRelease)
                + ", controls ok=" + controls + "; verdict: " + verdict + "; " + counters;
        }

        // ---- gigpullaudience ----
        internal static bool GpSkip(bool on, bool live)
        {
            return on && !live;
        }

        // Is the gig still one of its career's jobs, held by the career's Sim?
        internal static bool GpLive(Sims3.Gameplay.Careers.Job gig)
        {
            JobCreationSpec spec = gig == null ? null : sFtcSpec.GetValue(gig) as JobCreationSpec;
            Occupation occ = spec == null ? null : spec.mOccupation;
            if (occ == null || occ.OwnerDescription == null || occ.OwnerDescription.Occupation != occ || occ.Jobs == null) return false;
            foreach (Sims3.Gameplay.Careers.Job j in occ.Jobs) if (j == gig) return true;
            return false;
        }

        public class GigPullHook
        {
            public void PullHook()
            {
                try
                {
                    if (ShortcutOn("gigpullaudience") && GpSkip(true, GpLive((object)this as Sims3.Gameplay.Careers.Job))) { PatchCounters()[2602]++; return; }
                }
                catch (Exception) { PatchCounters()[2603]++; }
                PullOrig();
            }
            public void PullOrig() { }
        }
    }
}
