using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Sims carry on with the job the player gave them (docs/9203). Four switches, all ON by default, one per career. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   doctorcarryon     [79180-79182] a doctor takes the next patient, comes back from a break, and goes back to the hospital
    //   filmcarryon       [79183-79185] a film star promotes to or auditions the next Sim, and comes back from a break
    //   stylistcarryon    [79186-79188] a stylist comes back to the client after a break
    //   jobfrommap        [79189-79191] "go to the job" on the map starts at once, also during the shift at the workplace
    //
    // Rules for all of them. The Sim does nothing here that the player did not begin: the job is accepted, set up and not done. An
    // order of the player always wins: nothing is added while one is in the queue, what is added has a lower priority than an
    // order (EA then takes it off by itself), and after an order or a click on the cross of the queue (PlayerClick.cs) the Sim is left
    // alone until the player sends him to the job again. What the game itself puts in the queue (a reaction, the walk to the job) only
    // has to end first. A step that came to nothing for another reason is no cancel: that person is left out for a few minutes and the
    // next one is taken; after three such steps in a row it ends. Nothing
    // happens while a need is in EA's red range, or while the Sim takes care of one. Money, style, talk and the choice of the job
    // stay with the player.
    public static partial class Fixes
    {
        const int kCryDoctor = 79180, kCryFilm = 79183, kCryStylist = 79186, kCryMap = 79189;
        const BindingFlags kCryAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CryDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CryTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CryDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CryHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sCrySpec = typeof(Job).GetField("Specification", kCryAll);
        static bool sCryWorld;

        // What the driver knows about one Sim.
        class CryState
        {
            public Job Job;
            public ulong Group;          // the last action we added (and what it led to)
            public ulong Trip;           // the walk to the job that somebody else began, the player or EA (and what it led to)
            public InteractionInstance Mine;  // ... the last of them that was seen in the queue
            public Sim Target;           // ... on whom
            public InteractionInstance ByHand;  // the work of the job that the player ordered himself, seen in the queue
            public int Progress = -1;    // ... and how many were done then
            public bool Stop, Away, Went;
            public bool Clicked;         // the player clicked our step away: also when he leaves the lot and comes back by himself
            public int Missed;           // steps in a row that came to nothing
            public float TripFrom;       // the next try of the way back, after one that failed
            public readonly Dictionary<Sim, float> Out = new Dictionary<Sim, float>();  // left out until this minute
        }
        const int kCryMisses = 3;    // our own numbers: steps in a row without success, and the minutes that a person is left out
        const float kCryOut = 5f;
        const float kCryBeside = 5f;
        public static float sCryAhead;  // forced repro: so many minutes later
        static float CryNow() { return SimClock.ElapsedTime(TimeUnit.Minutes) + sCryAhead; }
        static readonly Dictionary<Sim, CryState> sCryStates = new Dictionary<Sim, CryState>();

        static void ApplyJobCarryOn()
        {
            if (!CryHave("doctorcarryon", sCrySpec, "Job.Specification")) return;
            if (ShortcutOn("doctorcarryon") || ShortcutOn("filmcarryon") || ShortcutOn("stylistcarryon"))
            {
                ApplyPlayerClick();
                Patch(typeof(Job), "SetupTasks", Type.EmptyTypes, typeof(CryJobHook), "SetupHook", "SetupOrig");
                if (!sCryWorld)
                {
                    sCryWorld = true;
                    World.OnWorldLoadFinishedEventHandler += delegate { sCryStates.Clear(); CryStart(); };
                    World.OnWorldQuitEventHandler += delegate { sCryStates.Clear(); sCryPulse = AlarmHandle.kInvalidHandle; };
                }
            }
            if (ShortcutOn("doctorcarryon") || ShortcutOn("filmcarryon"))
                Patch(typeof(Job), "OnCompletion", Type.EmptyTypes, typeof(CryJobHook), "DoneHook", "DoneOrig");
            if (ShortcutOn("jobfrommap"))
                Patch(typeof(GoToOccupationJobLocation), "Init", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType() }, typeof(CryMapHook), "InitHook", "InitOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May the Sim be given the next step now?
        internal static bool CryMay(bool stopped, bool order, bool busyWithNeed, bool distress, bool asleep) { return !stopped && !order && !busyWithNeed && !distress && !asleep; }

        // Our last step is out of the queue and nothing came of it: no more done than before, and EA has not settled with that person in
        // another way (its list of those to leave alone). Whether he is still on EA's list of the waiting does not tell: a patient is off it
        // from the moment he stops asking, before the talk has begun.
        internal static bool CryGivenUp(bool added, bool queued, int before, int now, bool settled) { return added && !queued && now <= before && !settled; }

        // EA's queue took it off for something more important (RemoveLowerPriorityInteractions). That is no cancel by the player.
        internal static bool CryPushedOut(bool cancelled, ExitReason why) { return cancelled && why == ExitReason.HigherPriorityNext; }

        // Is the help over after so many steps in a row that came to nothing?
        internal static bool CryOver(int missed) { return missed >= kCryMisses; }

        // ---- the driver ------------------------------------------------------------------------------------------------------

        static AlarmHandle sCryPulse = AlarmHandle.kInvalidHandle;

        static void CryStart()
        {
            try { if (sCryPulse == AlarmHandle.kInvalidHandle && AlarmManager.Global != null) sCryPulse = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, CryPulse, 1f, TimeUnit.Minutes, "Ts3Fixes.carryon", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCryDoctor + 2]++; }
        }

        // 0: not one of ours
        static int CrySlot(Sim s)
        {
            return s.Occupation is Medical ? kCryDoctor : s.Occupation is Film ? kCryFilm : s.Occupation is Stylist ? kCryStylist : 0;
        }
        static string CrySwitch(int slot) { return slot == kCryDoctor ? "doctorcarryon" : slot == kCryFilm ? "filmcarryon" : "stylistcarryon"; }

        static bool CryBegun(Job job) { return job != null && job.HasBeenSetup && job.PendingTasks != null && job.PendingTasks.Count > 0 && !(job is GenericRabbitHoleJob) && ((JobCreationSpec)sCrySpec.GetValue(job)).mJobDestinationType != JobDestinaitonType.RabbitHole; }

        public static void CryPulse()
        {
            int busy = 0;
            if (Household.ActiveHousehold != null)
                foreach (Sim s in new List<Sim>(Household.ActiveHousehold.Sims))
                {
                    int slot = s == null || s.HasBeenDestroyed || !s.IsSelectable ? 0 : CrySlot(s);
                    if (slot == 0 || !CryBegun(s.Occupation.CurrentJob)) { if (s != null) sCryStates.Remove(s); continue; }
                    busy++;
                    CryStep(s);
                }
            if (busy == 0 && sCryPulse != AlarmHandle.kInvalidHandle) { AlarmManager.Global.RemoveAlarm(sCryPulse); sCryPulse = AlarmHandle.kInvalidHandle; }
        }

        // An order of the player? EA's flag UserDirected is on all he picks in a pie menu (objects, "go here", the map, the phone) and
        // on what follows from it. The home button, a yes to an invitation and a number dialled on the smartphone lack it, but have the
        // level UserDirected. The reactions of EA have neither: not autonomous, without the flag, and mostly of the level High.
        // A talk that another Sim begins gives him the other half of it, of the same level.
        internal static bool CryPlayers(bool autonomous, bool flag, bool level, bool otherHalf) { return !autonomous && (flag || level && !otherHalf); }

        static bool CryPlayers(InteractionInstance i)
        {
            return CryPlayers(i.Autonomous, i.GetInteractionParameters().UserDirected, i.GetPriority().Level == InteractionPriorityLevel.UserDirected, i is SocialInteractionB);
        }

        // The walk to this job: the click on its map tag or message, and EA's trip to the lot that follows.
        static bool CryTrip(Sim s, InteractionInstance i, Job job, Lot lot)
        {
            if (i is ITakeSimToWorkLocation) return lot != null && (object)i.Target == (object)lot;
            GoToOccupationJobLocation.Definition go = i.InteractionDefinition as GoToOccupationJobLocation.Definition;
            return go != null && go.GetJobForLot(s, i.GetInteractionParameters()) == job;
        }

        // What is in the queue that the Sim did not choose himself and we did not add. The most important one counts.
        const int kCryNothing = 0, kCryWait = 1, kCryTrip = 2, kCryOrder = 3;
        static int CryLook(Sim s, CryState st, Job job, Lot lot)
        {
            int found = kCryNothing;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i.Autonomous || st.Group != 0uL && i.GroupId == st.Group) continue;
                if (CryTrip(s, i, job, lot)) st.Trip = i.GroupId;
                found = Math.Max(found, st.Trip != 0uL && i.GroupId == st.Trip ? kCryTrip : CryPlayers(i) ? kCryOrder : kCryWait);
            }
            return found;
        }

        // The player does the work of the job by hand.
        static bool CryJobOrder(Sim s, CryState st)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                SocialInteractionA.Definition d = i.InteractionDefinition as SocialInteractionA.Definition;
                if (d != null && i.GroupId != st.Group && CryPlayers(i) && (d.ActionKey == "Vaccinate" || d.ActionKey == "Diagnose" || d.ActionKey == "Promote Movie" || d.ActionKey == "Hold Audition")) { st.ByHand = i; return true; }
            }
            return false;
        }

        // He sees to a need, also to one that an occult or a robot has instead of ours (UrgentNeeds.cs).
        static bool CryNeed(Sim s) { return SeesToNeed(s.InteractionQueue.GetCurrentInteraction()); }

        static bool CryQueued(Sim s, CryState st)
        {
            if (st.Group == 0uL) return false;
            bool queued = false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GroupId == st.Group) { st.Mine = i; queued = true; }
            return queued;
        }

        // Nothing of ours is under way any more.
        static void CryClear(CryState st)
        {
            st.Mine = null;
            st.Group = 0uL;
            st.Target = null;
            st.Went = false;
        }

        // Our step has left the queue: did the player click it away? Asked first and by itself. EA counts a patient when the talk begins, so a
        // talk that he ends in the middle looks like one that was done; and a reaction that comes before the Sim has stopped overwrites the reason.
        // The same for the work that he ordered by hand: the help that it began ends with it. Another order of his that is in the queue by now
        // changes nothing; one to do the work again is seen right after this (CryAtJob).
        static void CryAskClick(Sim s, CryState st, int look, bool queued)
        {
            bool byHand = st.ByHand != null && !s.InteractionQueue.HasInteraction(st.ByHand);
            bool clicked = !queued && PlcByPlayer(st.Mine) || byHand && PlcByPlayer(st.ByHand);
            if (byHand) st.ByHand = null;
            if (clicked)
            {
                st.Stop = st.Clicked = true;
                if (!queued) CryClear(st);
            }
            else if (look == kCryTrip && st.Clicked) st.Stop = st.Clicked = false;  // sent to the job again
        }

        // A reaction came in the middle of our step: as if it had not been there, the next look tries again. An order that pushed it
        // out is seen in the queue (CryLook): our step is over then, and no failure.
        static void CryForget(CryState st, int look, bool queued)
        {
            if (!queued && (look == kCryOrder || st.Mine != null && CryPushedOut(st.Mine.Cancelled, st.Mine.CancelledReason))) CryClear(st);
        }

        // Our step came to nothing, and not by the player: a failed walk, a partner who did not answer, or a test of EA that refused it.
        static void CryMissed(CryState st)
        {
            st.Missed++;
            if (CryOver(st.Missed)) st.Stop = true;
            if (st.Target != null) st.Out[st.Target] = CryNow() + kCryOut;
            else st.TripFrom = CryNow() + kCryOut;
            CryClear(st);
        }

        static bool CryLeftOut(CryState st, Sim o)
        {
            float until;
            if (!st.Out.TryGetValue(o, out until)) return false;
            if (CryNow() < until) return true;
            st.Out.Remove(o);
            return false;
        }

        // The nearest person here whom the situation wants and who can be talked to now.
        static Sim CryNearest(Sim s, CryState st, Predicate<Sim> wanted)
        {
            Sim next = null;
            float near = float.MaxValue;
            foreach (Sim o in s.LotCurrent.GetSims())
            {
                if (o == null || o == s || !wanted(o) || !o.InWorld || o.IsSleeping || CryLeftOut(st, o)) continue;
                float d = s.GetDistanceToObject(o);
                if (d < near) { near = d; next = o; }
            }
            if (next != null) return next;
            // Somebody who waits just outside the lot, on the pavement: EA does not send him closer once he is within its tether (5).
            foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>(s.Position, kCryBeside))
            {
                if (o == null || o == s || o.LotCurrent == s.LotCurrent || !wanted(o) || !o.InWorld || o.IsSleeping || CryLeftOut(st, o)) continue;
                float d = s.GetDistanceToObject(o);
                if (d < near) { near = d; next = o; }
            }
            return next;
        }

        // Something else that the player wants, apart from what he does now. What we added ourselves is not.
        public static bool CryPlans(Sim s)
        {
            CryState st;
            ulong ours = sCryStates.TryGetValue(s, out st) ? st.Group : 0uL;
            InteractionInstance head = s.InteractionQueue.GetCurrentInteraction();
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != head && (ours == 0uL || i.GroupId != ours) && CryPlayers(i)) return true;
            return false;
        }

        // One look at one Sim (public: the forced repro calls it for its test Sim).
        public static void CryStep(Sim s)
        {
            int slot = CrySlot(s);
            if (slot == 0) return;
            try
            {
                Job job = s.Occupation.CurrentJob;
                if (!CryBegun(job) || s.InteractionQueue == null) return;
                CryState st;
                if (!sCryStates.TryGetValue(s, out st) || st.Job != job) { st = new CryState(); st.Job = job; sCryStates[s] = st; }
                Lot lot = ((JobCreationSpec)sCrySpec.GetValue(job)).mLot;
                int look = CryLook(s, st, job, lot);
                bool queued = CryQueued(s, st);
                CryAskClick(s, st, look, queued);
                CryForget(st, look, queued);
                if (s.LotCurrent == lot)
                {
                    if (st.Away)  // arrived, but our trip may still be on its way from the border to the door
                    {
                        if (!queued || st.Went)  // else it is a talk that led him over the edge of the lot, and it goes on
                        {
                            st.Target = null;
                            st.Progress = -1;
                            st.Missed = 0;
                        }
                        if (!queued) st.Group = 0uL;
                        st.Away = st.Went = false;
                        st.Stop = st.Clicked;
                    }
                    CryAtJob(s, st, slot, job, look, queued);
                    return;
                }
                // he left: on an order, he is left alone; also when an order comes later. The player's own trip to the job counts here
                // (he may cancel it); the arrival ends that.
                bool order = look >= kCryTrip;
                if (!st.Away)
                {
                    st.Away = true;
                    st.Stop = order || st.Clicked;
                    st.Missed = 0;
                    st.TripFrom = 0f;
                    if (!queued) CryClear(st);  // else our talk led him over the edge of the lot: it stays ours, and no order of the player
                    return;
                }
                st.Stop |= order;
                if (st.Went && !queued) { CryMissed(st); return; }  // our trip failed
                if (queued || CryNow() < st.TripFrom || !s.Occupation.IsWorkHour(SimClock.CurrentTime()) || !CryMay(st.Stop, look != kCryNothing, CryNeed(s), s.Motives.InMotiveDistress, s.IsSleeping)) return;
                InteractionDefinition def;
                GameObject target;
                job.GetInteractionDefinitionAndTargetToGoToWork(out def, out target);
                if (def == null || target == null || !CryTry(CrySwitch(slot), slot)) return;
                InteractionInstance trip = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected, -1f), false, true);
                TerrainInteraction ground = trip as TerrainInteraction;
                if (ground != null) ground.SetTargetPosition(lot.GetEntraceTargetPoint());
                st.Target = null;
                st.Went = true;  // once each time he leaves, again after a reaction pushed it out, and some minutes after it failed
                CryPush(s, st, slot, trip);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[slot + 2]++; }
        }

        static bool CryPush(Sim s, CryState st, int slot, InteractionInstance i)
        {
            st.Group = i.GroupId;
            st.Mine = i;
            bool ok = s.InteractionQueue.Add(i);
            if (!ok) CryMissed(st);  // EA's test refuses this one now
            else CryDone(true, slot);
            return ok;
        }

        static void CryAtJob(Sim s, CryState st, int slot, Job job, int look, bool queued)
        {
            if (look == kCryOrder) { st.Stop = !CryJobOrder(s, st); st.Clicked &= st.Stop; return; }
            if (queued || look != kCryNothing) return;  // first the walk or the reaction ends
            int done = 0;
            Sim next = null;
            string social = null;
            bool settled = true;  // nobody here whom our last step was for
            VaccinationSessionSituation v = slot == kCryDoctor ? VaccinationSessionSituation.GetVaccinationSessionSituation(s) : null;
            FilmCareerSituation f = slot != kCryFilm ? null : (FilmCareerSituation)PromoteMovieSituation.GetPromoteMovieSituation(s) ?? HoldAuditionSituation.GetHoldAuditionSituation(s);
            if (v != null)
            {
                if (!v.VaccinatorArrived) return;
                done = v.NumVaccinations;
                social = v is FreeClinicSessionSituation ? "Diagnose" : "Vaccinate";
                // not EA's GetNearestVaccinationSeeker (nothing calls it): it also names one who sleeps or is not on the lot yet. Those further away EA sends here itself.
                next = CryNearest(s, st, delegate(Sim o) { return v.IsInSeekersList(o); });
                settled = st.Target == null || v.IsInIgnoreList(st.Target);
            }
            else if (f != null)
            {
                done = f.NumSucessfulInteractions;
                social = f is HoldAuditionSituation ? "Hold Audition" : "Promote Movie";
                next = CryNearest(s, st, delegate(Sim o) { return f.IsInTargetsList(o) && !f.IsInIgnoreList(o); });
                settled = st.Target == null || f.IsInIgnoreList(st.Target);
            }
            else if (slot == kCryDoctor && job.Id == JobId.HouseCall)
            {
                Sim p = ((MedicalJob)job).TargetSim;
                if (p != null && !p.HasBeenDestroyed && p.LotCurrent == s.LotCurrent && p.InWorld && !p.IsSleeping) next = p;
                settled = next == null || st.Target == null;
                if (next != null && st.Group == 0uL && CryLeftOut(st, next)) next = null;
            }
            if (done > st.Progress) st.Missed = 0;
            if (CryGivenUp(st.Group != 0uL, queued, st.Progress, done, settled)) { CryMissed(st); return; }  // the next look takes the next one
            CryClear(st);  // judged once
            if (next == null || !CryMay(st.Stop, false, CryNeed(s), s.Motives.InMotiveDistress, s.IsSleeping) || !CryTry(CrySwitch(slot), slot)) return;
            InteractionDefinition what = social == null ? Medical.GiveFollowUpExamInteraction.Singleton : new SocialInteractionA.Definition(social, new string[0], null, false);
            st.Target = next;
            st.Progress = done;
            CryPush(s, st, slot, what.CreateInstance(next, s, new InteractionPriority(InteractionPriorityLevel.UserDirected, -1f), false, true));
        }

        public class CryJobHook
        {
            public bool SetupHook()
            {
                bool r = SetupOrig();
                Job job = (Job)(object)this;
                if (r && job.Occupation != null && job.Occupation.OwnerSim != null && CrySlot(job.Occupation.OwnerSim) != 0) CryStart();
                return r;
            }
            public bool SetupOrig() { return false; }

            public void DoneHook()
            {
                DoneOrig();
                int slot = 0;
                try
                {
                    Career m = ((Job)(object)this).Occupation as Career;
                    Sim s = m == null ? null : m.OwnerSim;
                    slot = s == null ? 0 : CrySlot(s);
                    if (slot != kCryDoctor && slot != kCryFilm || !s.IsSelectable || !m.ShouldBeAtWork()) return;
                    // EA does this for the film career (FilmJob.OnCompletion), but takes a Sim who comes out of an errand for one on the way to work
                    bool errand = s.CurrentInteraction is ITakeSimToWorkLocation;
                    if (!errand && (slot == kCryFilm || m.IsSimGoingToWork())) return;
                    if (CryPlans(s)) return;
                    if (s.Motives.InMotiveDistress || !CryTry(CrySwitch(slot), slot)) return;
                    InteractionInstance work = m.GetInteractionToTakeSimToWork();
                    if (work == null) return;
                    // in front of a waiting reaction EA's queue would take it off again at once
                    bool behind = false;
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GetPriority() > work.GetPriority()) behind = true;
                    CryDone(behind ? s.InteractionQueue.Add(work) : s.InteractionQueue.AddNext(work), slot);
                }
                catch (ResetException) { throw; }
                catch (Exception) { if (slot != 0) PatchCounters()[slot + 2]++; }
            }
            public void DoneOrig() { }
        }

        // ---- jobfrommap ------------------------------------------------------------------------------------------------------

        public class CryMapHook
        {
            public void InitHook(ref InteractionInstanceParameters parameters)
            {
                InitOrig(ref parameters);
                try
                {
                    GoToOccupationJobLocation go = (GoToOccupationJobLocation)(object)this;
                    Sim s = go.Actor;
                    if (s == null || go.Autonomous || !(s.Occupation is Career) || go.GetPriority().Level != InteractionPriorityLevel.UserDirected || !(s.CurrentInteraction is WorkInRabbitHole)) return;
                    Simulator.AddObject(new OneShotFunctionTask(delegate { CryLeaveWork(s, go); }));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCryMap + 2]++; }
            }
            public void InitOrig(ref InteractionInstanceParameters parameters) { }
        }

        // The order is in the queue behind the shift: the button of the message ends the shift for it, the map does not.
        public static void CryLeaveWork(Sim s, InteractionInstance go)
        {
            try
            {
                if (s.HasBeenDestroyed || !(s.CurrentInteraction is WorkInRabbitHole) || s.CurrentInteraction == go || !s.InteractionQueue.HasInteraction(go) || s.HasExitReason(ExitReason.CancelExternal) || !CryTry("jobfrommap", kCryMap)) return;
                s.InteractionQueue.CancelAllInteractionsByType(WorkInRabbitHole.Singleton);
                CryDone(true, kCryMap);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCryMap + 2]++; }
        }
    }
}
