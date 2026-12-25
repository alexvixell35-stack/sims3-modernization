using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // The day of a singer, acrobat or magician (docs/10600). Seven switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   gigendclean      [93000-93002] a gig whose show was cut off after its end time is closed, also one that is in the save already
    //   giglatestart     [93003-93005] a performer who comes late to the gig still starts the show
    //   singagramdays    [93006-93008] sing-a-grams stop only on the day of a gig, not for every gig in the schedule
    //   engagingmeter    [93009-93011] the Engaging reward changes gains and losses of the crowd meter, not the whole meter
    //   crowdwishown     [93012-93014] a performer of the household who acts on his own does what the crowd asks for
    //   singercarryon    [93015-93017] a singer who acts on his own sings on, as acrobats and magicians do
    //   savedstagego     [93018-93020] "use my saved stage" starts the show without a stop in Buy mode
    public static partial class Fixes
    {
        const int kGdyEnd = 93000, kGdyLate = 93003, kGdySing = 93006, kGdyMeter = 93009, kGdyWish = 93012, kGdyOn = 93015, kGdyStage = 93018;
        const BindingFlags kGdyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). GdyDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool GdyTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GdyDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool GdyHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        const float kGdyLook = 5f;  // minutes between two looks at a gig that is not where it should be

        static readonly MethodInfo sGdyTimer = typeof(Job).GetMethod("SetTimeoutAlarm", kGdyAll), sGdyForce = typeof(PerformanceCareer).GetMethod("ForceStartGig", kGdyAll);
        static readonly FieldInfo sGdyStart = typeof(PerformanceCareer).GetField("mStartGigAlarm", kGdyAll), sGdyMinutes = typeof(PerformanceCareer).GetField("kForceStartGigMinutes", kGdyAll);
        static readonly FieldInfo sGdyJob = typeof(Job).GetField("Specification", kGdyAll), sGdySpec = typeof(SingagramSpawner).GetField("mSpec", kGdyAll);
        static readonly FieldInfo sGdyPart = typeof(PerformanceMeter).GetField("kNaturalPerformancePercentModifier", kGdyAll);
        static readonly Type sGdyShow = typeof(ShowStage).GetNestedType("PerformTheShow", kGdyAll), sGdyFinish = typeof(ShowStage).GetNestedType("FinishTheShow", kGdyAll);
        static readonly MethodInfo sGdyQueue = sGdyShow == null ? null : sGdyShow.GetMethod("QueueAutonomousStageInteraction", kGdyAll);
        static readonly FieldInfo sGdyAsked = typeof(ShowStage).GetField("mMakeTrickSuggestion", kGdyAll);
        delegate void GdyHoursFn(float hours);
        delegate void GdyVoidFn();

        static void ApplyPerformerDay()
        {
            if (ShortcutOn("gigendclean") && GdyHave("gigendclean", sGdyTimer, "Job.SetTimeoutAlarm") && GdyHave("gigendclean", sGdyJob, "Job.Specification"))
            {
                Patch(typeof(Gig), "OnJobTimeout", Type.EmptyTypes, typeof(GdyEndHook), "EndHook", "EndOrig");
                World.OnWorldLoadFinishedEventHandler -= GdyWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += GdyWorldLoaded;
            }
            if (ShortcutOn("giglatestart") && GdyHave("giglatestart", sGdyJob, "Job.Specification") && GdyHave("giglatestart", sGdyStart, "PerformanceCareer.mStartGigAlarm") && GdyHave("giglatestart", sGdyMinutes, "PerformanceCareer.kForceStartGigMinutes"))
                Patch(typeof(PerformanceCareer), "ForceStartGig", Type.EmptyTypes, typeof(GdyLateHook), "StartHook", "StartOrig");
            if (ShortcutOn("singagramdays") && GdyHave("singagramdays", sGdyJob, "Job.Specification") && GdyHave("singagramdays", sGdySpec, "SingagramSpawner.mSpec"))
                Patch(typeof(SingagramSpawner), "Spawn", Type.EmptyTypes, typeof(GdySingHook), "SpawnHook", "SpawnOrig");
            if (ShortcutOn("engagingmeter") && GdyHave("engagingmeter", sGdyPart, "PerformanceMeter.kNaturalPerformancePercentModifier")
                && Patch(typeof(PerformanceMeter), "AudienceReaction", new Type[] { typeof(float) }, typeof(GdyCrowdHook), "CrowdHook", "CrowdOrig")
                && Patch(typeof(PerformanceMeter), "Update", new Type[] { typeof(float) }, typeof(GdyMeterHook), "MeterHook", "MeterOrig"))
                Patch(typeof(PerformanceMeter), "AddPerformanceProgress", new Type[] { typeof(Sim), typeof(float), typeof(PerformanceTricks), typeof(bool) }, typeof(GdyAddHook), "AddHook", "AddOrig");
            if (ShortcutOn("crowdwishown"))
                Patch(typeof(PerformanceCareer), "PushAutonomousShowInteraction", new Type[] { typeof(IGameObject) }, typeof(GdyWishHook), "PushHook", "PushOrig");
            if (ShortcutOn("singercarryon") && GdyHave("singercarryon", sGdyQueue, "PerformTheShow.QueueAutonomousStageInteraction") && GdyHave("singercarryon", sGdyAsked, "ShowStage.mMakeTrickSuggestion"))
                // one line: check-live-map.ts finds a hook only in a Patch statement, not in a condition of its own line
                if (Patch(sGdyShow, "QueueAutonomousStageInteraction", Type.EmptyTypes, typeof(GdyPickHook), "PickHook", "PickOrig")) Patch(sGdyShow, "PerformLoop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(GdyLoopHook), "LoopHook", "LoopOrig");
            if (ShortcutOn("savedstagego") && Patch(typeof(ShowStage.SetupStage), "RunSavedTemplateSetup", Type.EmptyTypes, typeof(GdySavedHook), "SavedHook", "SavedOrig"))
                Patch(typeof(ShowStage.SetupStage), "RunManualSetup", Type.EmptyTypes, typeof(GdyManualHook), "ManualHook", "ManualOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Minutes since the end of a gig: is it over, and not just ending in this moment?
        internal static bool GdyOver(float minutesSinceEnd) { return minutesSinceEnd > 3f; }

        // Does a call of "start the show" come after EA's own moment, while the gig is still open?
        internal static bool GdyIsLate(float minutesSinceStart, float lead, float minutesUntilEnd) { return minutesSinceStart > lead + 2f && minutesUntilEnd > 0f; }

        // The meter after one act. ea: what EA made of it, with the part taken of the whole meter; the part belongs to the change.
        internal static float GdyMeter(float before, float ea, float part)
        {
            if (ea == before) return ea;  // the act did not count
            float d = (ea > 0f ? ea / (1f + part) : ea / (1f - part)) - before;
            return before + d * (d > 0f ? 1f + part : 1f - part);
        }

        // ---- gigendclean ---------------------------------------------------------------------------------------------------

        static float GdySince(DateAndTime t) { return SimClock.ConvertFromTicks(SimClock.CurrentTicks - t.Ticks, TimeUnit.Minutes); }

        static Lot GdyLot(Gig g) { JobCreationSpec p = (JobCreationSpec)sGdyJob.GetValue(g); return p != null ? p.mLot : null; }

        static List<Gig> GdyGigs(PerformanceCareer c)
        {
            List<Gig> l = new List<Gig>();
            IEnumerable<Job> jobs = c != null ? c.Jobs : null;
            if (jobs != null) foreach (Job j in jobs) { Gig g = j as Gig; if (g != null && GdyLot(g) != null) l.Add(g); }
            return l;
        }

        static void GdyLookAgain(Gig g) { ((GdyHoursFn)Bind(typeof(GdyHoursFn), g, sGdyTimer))(kGdyLook / 60f); }

        static void GdyClose(PerformanceCareer c, Gig g)
        {
            if (!GdyTry("gigendclean", kGdyEnd)) return;
            g.OnGigTimeoutDelegate = null;  // it would stop whatever the Sim does now
            g.Cleanup();  // EA's own; no pay, and no missed gig: the show was given
            GdyDone(!GdyGigs(c).Contains(g), kGdyEnd);
        }

        public class GdyEndHook
        {
            public void EndHook()
            {
                Gig g = (Gig)(object)this;
                PerformanceCareer c = null;
                bool mine = false;
                try
                {
                    c = g.Occupation as PerformanceCareer;
                    mine = c != null && !Sims3.Gameplay.Passport.Passport.IsPassportSim(c.OwnerSim);
                    if (mine && GdyOver(GdySince(g.EndTime)))
                    {
                        if (c.IsPerformingAShow) GdyLookAgain(g); else GdyClose(c, g);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdyEnd + 2]++; }
                EndOrig();
                try { if (mine && GdyGigs(c).Contains(g)) GdyLookAgain(g); }  // the show is still on: EA has asked for its end and forgets the gig
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdyEnd + 2]++; }
            }
            public void EndOrig() { }
        }

        static void GdyWorldLoaded(object sender, EventArgs e) { GdyLoadPass(); }

        // Once per load (also from the forced repro): gigs that are over and whose performer is not on stage.
        public static void GdyLoadPass()
        {
            try
            {
                if (GameUtils.IsOnVacation() || GameUtils.IsFutureWorld()) return;
                foreach (SimDescription d in Household.EverySimDescription())
                {
                    PerformanceCareer c = d != null ? d.Occupation as PerformanceCareer : null;
                    if (c == null) continue;
                    foreach (Gig g in GdyGigs(c))
                        if (GdyOver(GdySince(g.EndTime))) { if (c.IsPerformingAShow) GdyLookAgain(g); else GdyClose(c, g); }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGdyEnd + 2]++; }
        }

        // ---- giglatestart --------------------------------------------------------------------------------------------------

        // The gig that is on right now, also after midnight.
        static Gig GdyNow(PerformanceCareer c)
        {
            foreach (Gig g in GdyGigs(c)) if (GdySince(g.StartTime) >= 0f && GdySince(g.EndTime) < 0f) return g;
            return null;
        }

        static void GdyAsk(PerformanceCareer c)
        {
            if ((AlarmHandle)sGdyStart.GetValue(c) != AlarmHandle.kInvalidHandle) return;
            sGdyStart.SetValue(c, AlarmManager.Global.AddAlarm(kGdyLook, TimeUnit.Minutes, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), c, sGdyForce), "Force start gig", AlarmType.AlwaysPersisted, c));
        }

        // Later looks: 0 nothing to do any more, 1 look again, 2 the show can start.
        static int GdyArrived(PerformanceCareer c, Gig g, Sim s, out IShowController stage)
        {
            stage = null;
            if (s.HasBeenDestroyed || s.InteractionQueue == null || c.IsPerformingAShow || c.HasPerformingInteractions || s.InteractionQueue.HasInteractionOfType(ShowStage.SetupStage.Singleton)) return 0;
            if (s.LotCurrent == null || s.LotCurrent.LotId != GdyLot(g).LotId) return 1;
            IShowController[] all = GdyLot(g).GetObjects<IShowController>();
            if (all.Length == 0) return 0;
            stage = all[0];
            if (stage.PerformingSim != null) return 1;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GetInteractionParameters().UserDirected) return 1;  // an order of the player comes first
            return 2;
        }

        public class GdyLateHook
        {
            public void StartHook()
            {
                PerformanceCareer c = (PerformanceCareer)(object)this;
                Sim s = null;
                Gig g = null;
                try
                {
                    s = c.OwnerSim;
                    if (s != null && !Sims3.Gameplay.Passport.Passport.IsPassportSim(s)) g = GdyNow(c);
                    if (g != null && GdyIsLate(GdySince(g.StartTime), (float)sGdyMinutes.GetValue(null), 0f - GdySince(g.EndTime)))
                    {
                        sGdyStart.SetValue(c, AlarmHandle.kInvalidHandle);
                        IShowController stage;
                        int what = GdyArrived(c, g, s, out stage);
                        if (what == 1) GdyAsk(c);
                        if (what != 2 || !GdyTry("giglatestart", kGdyLate)) return;
                        stage.StartAutonomousShow(s);  // as EA does for those who are there in time
                        GdyDone(s.InteractionQueue.HasInteractionOfType(ShowStage.SetupStage.Singleton), kGdyLate);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdyLate + 2]++; }
                StartOrig();
                try { if (g != null && s.LotCurrent != null && s.LotCurrent.LotId != GdyLot(g).LotId) GdyAsk(c); }  // not there yet
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdyLate + 2]++; }
            }
            public void StartOrig() { }
        }

        // ---- singagramdays -------------------------------------------------------------------------------------------------

        // EA's Spawn, for a singer whose gigs are all on other days. False: EA's own way.
        static bool GdySpawn(SingagramSpawner me)
        {
            SingagramCreationSpec spec = (SingagramCreationSpec)sGdySpec.GetValue(me);
            SingerCareer c = spec != null ? spec.mOccupation as SingerCareer : null;
            List<Gig> gigs = GdyGigs(c);
            if (gigs.Count == 0) return false;
            foreach (Gig g in gigs) if (SimClock.IsSameDay(g.StartTime, SimClock.CurrentTime()) || GdySince(g.StartTime) > 0f && GdySince(g.EndTime) < 0f) return false;  // today
            Sim to = spec.Target.CreatedSim;
            if (to == null || to.SimInRabbitHolePosture || !c.IsAllowedToWork() || to.Household == Household.ActiveHousehold) return false;
            int own = 0;
            bool home = false;
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                SingerCareer o = s.Occupation as SingerCareer;
                bool me2 = s.SimDescription.SimDescriptionId == c.OwnerDescription.SimDescriptionId;
                home |= me2;
                if (o == null || o.Jobs == null) continue;
                foreach (Job j in o.Jobs)
                {
                    SingagramJob q = j as SingagramJob;
                    if (q == null) continue;
                    if (q.Target.SimDescription.SimDescriptionId == spec.Target.SimDescriptionId) return false;
                    if (me2) own++;
                }
            }
            int[] most = c.GetCurrentLevelStaticData().RandomJobCounts;
            if (!home || most == null || most.Length < 3 || own >= most[2] || c.HasJobAtLot(spec.mLot)) return false;
            if (!GdyTry("singagramdays", kGdySing)) return false;
            Job made;
            if (!c.TryCreateJobForCustomer(spec, c.GetCurrentLevelStaticData(), out made)) return true;  // EA's own tests say no
            ((SingagramJob)made).ShowSingagramAvailableTNS();
            c.UpdateMapTagManager();
            GdyDone(c.HasJobAtLot(spec.mLot), kGdySing);
            return true;
        }

        public class GdySingHook
        {
            public void SpawnHook()
            {
                bool done = false;
                try { done = GdySpawn((SingagramSpawner)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdySing + 2]++; }
                if (!done) SpawnOrig();
            }
            public void SpawnOrig() { }
        }

        // ---- engagingmeter -------------------------------------------------------------------------------------------------

        static PerformanceMeter sGdyActing;  // the meter of a Sim with the Engaging reward while EA counts one act
        static Sim sGdyWho;

        static float GdyValue(PerformanceMeter m, float v, bool count)
        {
            try
            {
                float before = PerformanceMeter.GetCurrentPerformanceProgress(sGdyWho), want = GdyMeter(before, v, (float)sGdyPart.GetValue(null));
                if (want == v || count && !GdyTry("engagingmeter", kGdyMeter) || !ShortcutOn("engagingmeter")) return v;
                if (count) GdyDone(true, kGdyMeter);
                return want;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGdyMeter + 2]++; }
            return v;
        }

        public class GdyAddHook
        {
            public static void AddHook(Sim sim, float additiveProgress, PerformanceTricks performanceTrick, bool isAutonomous)
            {
                sGdyWho = sim;
                sGdyActing = sim != null && sim.HasTrait(TraitNames.Engaging) ? sim.PerformanceMeter : null;
                try { AddOrig(sim, additiveProgress, performanceTrick, isAutonomous); }
                finally { sGdyActing = null; sGdyWho = null; }
            }
            public static void AddOrig(Sim sim, float additiveProgress, PerformanceTricks performanceTrick, bool isAutonomous) { }
        }

        public class GdyCrowdHook
        {
            public void CrowdHook(float newProgress)
            {
                CrowdOrig(sGdyActing != null && sGdyActing == (object)this ? GdyValue(sGdyActing, newProgress, false) : newProgress);
            }
            public void CrowdOrig(float newProgress) { }
        }

        public class GdyMeterHook
        {
            public void MeterHook(float currentProgress)
            {
                MeterOrig(sGdyActing != null && sGdyActing == (object)this ? GdyValue(sGdyActing, currentProgress, true) : currentProgress);
            }
            public void MeterOrig(float currentProgress) { }
        }

        public static Sim sGdyTest;  // forced repro: this NPC counts as a Sim of the player

        // ---- crowdwishown --------------------------------------------------------------------------------------------------

        public class GdyWishHook
        {
            public bool PushHook(IGameObject target)
            {
                try
                {
                    PerformanceCareer c = (PerformanceCareer)(object)this;
                    ShowStage s = target as ShowStage;
                    // only the acts he picks himself come through here; EA asks the crowd's wish of NPCs only
                    if (s != null && s.mMakeTrickSuggestion && s.TrickToPerformForReward != PerformanceTricks.Invalid && c.OwnerSim != null && (c.OwnerSim.IsSelectable || c.OwnerSim == sGdyTest) && AutonomyRestrictions.IsAnyAutonomyEnabled(c.OwnerSim)
                        && GdyTry("crowdwishown", kGdyWish) && c.RequestAutonomousShowInteraction(s.TrickToPerformForReward, s))
                    {
                        s.mMakeTrickSuggestion = false;
                        GdyDone(true, kGdyWish);
                        return true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdyWish + 2]++; }
                return PushOrig(target);
            }
            public bool PushOrig(IGameObject target) { return false; }
        }

        // ---- singercarryon -------------------------------------------------------------------------------------------------

        public class GdyLoopHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                InteractionInstance me = (InteractionInstance)(object)this, act = null;
                Sim s = me.InstanceActor;
                try { if (s != null && s.Occupation is SingerCareer) act = s.InteractionQueue.GetNextInteraction(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdyOn + 2]++; }
                LoopOrig(smc, loopData);
                if (act == null) return;
                try
                {
                    // the act he chose himself is over: EA goes on at once with acrobats and magicians
                    if (!act.Autonomous || act.Cancelled || act.GetType() == sGdyFinish || s.InteractionQueue.HasInteraction(act) || s.HasExitReason(ExitReason.Finished | ExitReason.CanceledByScript)
                        || s.InteractionQueue.GetNextInteraction() != null || !GdyTry("singercarryon", kGdyOn)) return;
                    ((GdyVoidFn)Bind(typeof(GdyVoidFn), this, sGdyQueue))();
                    GdyDone(s.InteractionQueue.GetNextInteraction() != null, kGdyOn);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdyOn + 2]++; }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        // Is the show all this Sim has in his queue? EA asks the same before it picks an act.
        static bool GdyPicks(InteractionInstance show, Sim s) { return s.InteractionQueue.GetHeadInteraction() == show && s.InteractionQueue.Count <= 1; }

        // EA picks "engage the audience" at 5 % (kChanceToEngageTheAudience, shipped tuning), and that act's own test refuses every singer. Nothing is
        // queued then, and EA plans no further pick. A song is the only other act a singer has, so he sings.
        public class GdyPickHook
        {
            public void PickHook()
            {
                InteractionInstance me = (InteractionInstance)(object)this;
                Sim s = me.InstanceActor;
                bool free = false;
                try
                {
                    ShowStage stage = me.Target as ShowStage;
                    // a request of the crowd that an NPC cannot fulfil is not this case
                    free = stage != null && s != null && s.Occupation is SingerCareer && stage.PerformingSim == s && GdyPicks(me, s) && (s.IsSelectable || !(bool)sGdyAsked.GetValue(stage));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdyOn + 2]++; }
                PickOrig();
                if (!free) return;
                try
                {
                    if (!GdyPicks(me, s) || !GdyTry("singercarryon", kGdyOn)) return;
                    GdyDone(s.OccupationAsPerformanceCareer.PushAutonomousShowInteraction(me.Target), kGdyOn);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdyOn + 2]++; }
            }
            public void PickOrig() { }
        }

        // ---- savedstagego --------------------------------------------------------------------------------------------------

        static object sGdySaved;  // the set-up action that has just put up a complete saved stage

        // Things in the saved stage of this performer.
        static int GdyProps(InteractionInstance setup)
        {
            object stage = setup.Target;
            IDictionary d = stage == null ? null : (IDictionary)BodyOn(stage.GetType(), typeof(ShowStage).GetMethod("GetStageLayout", kGdyAll)).Invoke(stage, new object[] { setup.InstanceActor });
            return d == null ? 0 : d.Count;
        }

        public class GdySavedHook
        {
            public bool SavedHook()
            {
                int had = 0;
                sGdySaved = null;
                try { had = GdyProps((InteractionInstance)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdyStage + 2]++; }
                bool r = SavedOrig();
                try { if (r && had > 0 && GdyProps((InteractionInstance)(object)this) == had) sGdySaved = this; }  // something missing: the player gets his look at it
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGdyStage + 2]++; }
                return r;
            }
            public bool SavedOrig() { return false; }
        }

        public class GdyManualHook
        {
            public bool ManualHook()
            {
                bool saved = sGdySaved == (object)this;
                sGdySaved = null;
                if (saved && GdyTry("savedstagego", kGdyStage))
                {
                    GdyDone(true, kGdyStage);
                    return true;
                }
                return ManualOrig();
            }
            public bool ManualOrig() { return false; }
        }
    }
}
