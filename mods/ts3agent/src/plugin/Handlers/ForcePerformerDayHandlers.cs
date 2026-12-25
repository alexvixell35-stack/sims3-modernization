using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/10600 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The performer is an NPC without a job who becomes a singer for the test; the stage is the one the repro buys, moved to a venue.
    public static partial class Handlers
    {
        static void RegisterForcePerformerDay()
        {
            Dispatcher.Register("gigendclean_force", delegate (Args a) { return FgdRun(a, 0); });
            Dispatcher.Register("giglatestart_force", delegate (Args a) { return FgdRun(a, 1); });
            Dispatcher.Register("engagingmeter_force", delegate (Args a) { return FgdRun(a, 2); });
            Dispatcher.Register("crowdwishown_force", delegate (Args a) { return FgdRun(a, 3); });
            Dispatcher.Register("singercarryon_force", delegate (Args a) { return FgdRun(a, 4); });  // no op setup
        }

        static readonly string[] kFgdSwitch = { "gigendclean", "giglatestart", "engagingmeter", "crowdwishown", "singercarryon" };
        static readonly int[] kFgdWould = { 93000, 93003, 93009, 93012, 93015 };
        const BindingFlags kFgdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgdBase;
        static bool sFgdSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FgdPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FgdObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFgdMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFgdMade = new List<GameObject>();
        delegate void FgdVoidFn();
        static object FgdGet(object o, Type t, string f) { return t.GetField(f, kFgdAll).GetValue(o); }
        static void FgdSet(object o, Type t, string f, object v) { t.GetField(f, kFgdAll).SetValue(o, v); }
        static Delegate FgdFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgdAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FgdMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFgdAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this show career for the test; undo ends it.
        static Sim sFgdHired;
        static Sim FgdPerf(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.OccupationAsPerformanceCareer == null) throw new McpException("the game refused the show career");
            sFgdHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FgdFire()
        {
            Sim s = sFgdHired;
            sFgdHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // The prop of this class that the career gives its performers.
        static T FgdProp<T>(Sims3.Gameplay.Careers.Occupation job) where T : GameObject
        {
            for (int i = 1; i <= job.HighestLevel; i++)
            {
                Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData d = job.GetLevelStaticData(i) as Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData;
                if (d == null || d.Rewards == null) continue;
                foreach (Sims3.Gameplay.Careers.XpBasedCareerReward w in d.Rewards)
                {
                    Type wt = typeof(Sims3.Gameplay.Careers.XpBasedCareerReward);  // its fields are internal
                    string v = (string)FgdGet(w, wt, "Value"), kind = FgdGet(w, wt, "Token").ToString();
                    if (v == null || kind != "Object" && kind != "SimObject") continue;
                    string[] n = v.Split('/');
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n[0], n.Length > 1 ? (ProductVersion)Enum.Parse(typeof(ProductVersion), n[1], true) : ProductVersion.BaseGame) as GameObject;
                    T t = g as T;
                    if (t != null) { sFgdMade.Add(t); return t; }
                    if (g != null) g.Destroy();
                }
            }
            throw new McpException("the career has no prop of class " + typeof(T).Name);
        }
        // A show stage (made here if the home lot has none), moved to a community lot without one for the test; undo puts it back or destroys it.
        static Sims3.Gameplay.Objects.PerformanceObjects.ShowStage sFgdStage;
        static Vector3 sFgdStageWas;
        static Sim sFgdHostWas;
        static Lot sFgdVenue;
        // Nobody plays there this week: EA books one gig per day and place, and a gig of the town would win.
        static bool FgdFree(Lot l)
        {
            foreach (DaysOfTheWeek d in new DaysOfTheWeek[] { DaysOfTheWeek.Sunday, DaysOfTheWeek.Monday, DaysOfTheWeek.Tuesday, DaysOfTheWeek.Wednesday, DaysOfTheWeek.Thursday, DaysOfTheWeek.Friday, DaysOfTheWeek.Saturday })
                if (l.GetScheduledGigOnSpecificDay(d) != null) return false;
            return true;
        }

        static void FgdStageUp(Dictionary<string, object> r)
        {
            foreach (Sims3.Gameplay.Objects.PerformanceObjects.ShowStage t in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.PerformanceObjects.ShowStage>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse && !t.ShowInProgress) { sFgdStage = t; break; }
            if (sFgdStage == null) sFgdStage = ForceShowStageMake(sFgdMade, false, r);
            sFgdStageWas = sFgdStage.Position;
            foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && (sFgdHired == null || l != sFgdHired.LotCurrent) && FgdFree(l) && l.GetObjects<Sims3.Gameplay.Interfaces.IShowController>().Length == 0) { sFgdVenue = l; break; }
            if (sFgdVenue == null) throw new McpException("no community lot without a stage and without a gig");
            sFgdHostWas = sFgdVenue.mProprietor;
            sFgdStage.SetPosition(sFgdVenue.GetCenterPosition());
            if (sFgdStage.LotCurrent != sFgdVenue) throw new McpException("the stage did not move to the community lot");
        }

        static void FgdStageDown()
        {
            if (sFgdVenue != null) sFgdVenue.mProprietor = sFgdHostWas;
            if (sFgdStage != null && !sFgdStage.HasBeenDestroyed) sFgdStage.SetPosition(sFgdStageWas);
            sFgdStage = null; sFgdVenue = null; sFgdHostWas = null;
        }
        static PerformanceCareer sFgdJob;
        static Gig sFgdGig;
        static bool sFgdBug;
        static string sFgdWhat;
        delegate bool FgdJobFn(Job j);

        // A booked gig at the test venue, with EA's own booking.
        static void FgdGig()
        {
            JobCreationSpec spec = new JobCreationSpec(sFgdJob, JobId.GigPark);
            spec.mLot = sFgdVenue;
            spec.mHoursAvailable = 3;
            spec.mStartTime = new DateAndTime(SimClock.CurrentTicks + SimClock.ConvertToTicks(2f, TimeUnit.Hours));
            Job made;
            if (!sFgdJob.CreateGigFromSpec(spec, false, out made))
            {
                // SIMULATED: EA's last two steps by hand, without its look at the stage on the lot (the stage came there a moment ago)
                Gig g = new Gig(spec, sFgdJob.GetDesiredAudienceSize(spec.mJobId));
                if (!sFgdVenue.ScheduleGig(g)) throw new McpException("the gig was not booked: the place has another one that day");
                ((FgdJobFn)Delegate.CreateDelegate(typeof(FgdJobFn), sFgdJob, typeof(PerformanceCareer).GetMethod("AddJob", kFgdAll, null, new Type[] { typeof(Job) }, null)))(g);  // bind-ok: EA's own step for a booked gig
                made = g;
            }
            sFgdGig = (Gig)made;
        }

        // Moves the gig in time: it began and ended this many minutes ago.
        static void FgdTimes(Gig g, float began, float ended)
        {
            FgdSet(FgdGet(g, typeof(Job), "Specification"), typeof(JobCreationSpec), "mStartTime", new DateAndTime(SimClock.CurrentTicks - SimClock.ConvertToTicks(began, TimeUnit.Minutes)));
            FgdSet(g, typeof(Gig), "mEndTime", new DateAndTime(SimClock.CurrentTicks - SimClock.ConvertToTicks(ended, TimeUnit.Minutes)));
        }

        static void FgdOnStage(bool on)
        {
            FgdSet(sFgdStage, typeof(ShowStage), "mPerformingSim", on ? sFgdHired : null);
            sFgdJob.SetShowStage(on ? sFgdStage : null);
        }

        static void FgdTo(Sim s, Vector3 at) { GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(at), false); }

        // From here on ts3fixes treats this NPC as a Sim of the player (null ends it).
        static void FgdTest(Sim s)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t != null ? t.GetField("sGdyTest", kFgdAll) : null;
                if (f != null) { f.SetValue(null, s); return; }
            }
        }

        const int kFgdPicks = 20;  // half of them with EA's chance for the refused act at 0, half at 100 (the shipped tuning has 5: too rare to wait for)
        static readonly string[] kFgdQueue = { "mInteractionList", "mRunningInteractions", "mCurrentTransitionInteraction", "mBabyOrToddlerTransitionTargetInteraction", "mIsHeadInteractionLocked", "mIsHeadInteractionActive" };

        // SIMULATED: EA's pick of the next act, asked many times for a singer who idles in a show. His queue is laid aside for the
        // command and holds the show alone before each pick, so no act is carried out and nobody walks.
        static void FgdPicks(Dictionary<string, object> r)
        {
            Sim s = FgdPerf(OccupationNames.SingerCareer, 1);
            sFgdJob = s.OccupationAsPerformanceCareer;
            sFgdStage = ForceShowStageMake(sFgdMade, false, r);
            sFgdStageWas = sFgdStage.Position;
            FgdOnStage(true);
            Type t = typeof(ShowStage).GetNestedType("PerformTheShow", kFgdAll);
            InteractionInstance show = FgdMake(t, sFgdStage, s);
            FgdSet(show, t, "mIdling", true);
            FgdVoidFn pick = (FgdVoidFn)FgdFn(typeof(FgdVoidFn), show, t, "QueueAutonomousStageInteraction");
            InteractionQueue q = s.InteractionQueue;
            FieldInfo[] f = new FieldInfo[kFgdQueue.Length];
            object[] had = new object[f.Length];
            for (int i = 0; i < f.Length; i++)
            {
                f[i] = typeof(InteractionQueue).GetField(kFgdQueue[i], kFgdAll);
                if (f[i] == null) throw new McpException("setup: InteractionQueue." + kFgdQueue[i] + " not found");
                had[i] = f[i].GetValue(q);
            }
            int none = 0, end = 0, songs = 0;
            FieldInfo chance = typeof(ShowStage).GetField("kChanceToEngageTheAudience", kFgdAll);
            if (chance == null) throw new McpException("setup: ShowStage.kChanceToEngageTheAudience not found");
            object chanceWas = chance.GetValue(null);
            try
            {
                for (int n = 0; n < kFgdPicks; n++)
                {
                    chance.SetValue(null, n < kFgdPicks / 2 ? 0 : 100);
                    List<InteractionInstance> list = new List<InteractionInstance>();
                    list.Add(show);
                    f[0].SetValue(q, list); f[1].SetValue(q, new Stack<InteractionInstance>()); f[2].SetValue(q, null); f[3].SetValue(q, null); f[4].SetValue(q, true); f[5].SetValue(q, true);
                    FgdSet(sFgdStage, typeof(ShowStage), "mShowAutonomyAlarm", AlarmHandle.kInvalidHandle);  // it has just rung
                    pick();
                    AlarmHandle next = (AlarmHandle)FgdGet(sFgdStage, typeof(ShowStage), "mShowAutonomyAlarm");
                    if (list.Count < 2) { none++; if (next == AlarmHandle.kInvalidHandle) end++; }
                    else if (list[1] is SingerCareer.PerformSong) songs++;
                    if (next != AlarmHandle.kInvalidHandle) sFgdStage.RemoveAlarm(next);
                }
            }
            finally
            {
                chance.SetValue(null, chanceWas);
                for (int i = 0; i < f.Length; i++) f[i].SetValue(q, had[i]);
                FgdSet(sFgdStage, typeof(ShowStage), "mShowAutonomyAlarm", AlarmHandle.kInvalidHandle);
                q.FireQueueChanged();
            }
            if (songs == 0) throw new McpException("setup: not one of " + kFgdPicks + " picks gave the singer a song (no verdict)");
            sFgdBug = none > 0;
            sFgdWhat = "SIMULATED, EA's pick asked " + kFgdPicks + " times, half of them at the act singers are refused (EA's chance " + chanceWas + " %): " + songs + " songs, " + none + " times no act for the singer, " + end + " of these without a further pick planned";
        }

        static object FgdRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgdUndo(); sFgdSet = true; FgdSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgdSet; FgdUndo(); return r; }
            if (op == "trigger" && part == 4) { FgdUndo(); sFgdSet = true; }  // everything in this one command
            if (!sFgdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 93017) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgdBase = (int[])c.Clone(); FgdTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFgdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgdWould[part];
            int would = c[ws] - sFgdBase[ws], fixd = c[ws + 1] - sFgdBase[ws + 1], err = c[ws + 2] - sFgdBase[ws + 2];
            bool bug;
            string detail = FgdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgdSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgdSwitch[part];
            switch (sw)
            {
                case "gigendclean":
                {
                    Sim s = FgdPerf(OccupationNames.SingerCareer, 1);
                    sFgdJob = s.OccupationAsPerformanceCareer;
                    FgdStageUp(r);
                    FgdGig();
                    break;
                }
                case "giglatestart":
                {
                    Sim s = FgdPerf(OccupationNames.SingerCareer, 1);
                    sFgdJob = s.OccupationAsPerformanceCareer;
                    FgdStageUp(r);
                    FgdGig();
                    break;
                }
                case "engagingmeter":
                {
                    Sim s = FgdPerf(OccupationNames.SingerCareer, 1);
                    sFgdJob = s.OccupationAsPerformanceCareer;
                    FgdStageUp(r);
                    s.TraitManager.AddElement(TraitNames.Engaging);
                    FgdOnStage(true);
                    PerformanceMeter.ShowPerformanceMeter(s, sFgdStage, 0f, JobId.Invalid);
                    break;
                }
                case "crowdwishown":
                {
                    Sim s = FgdPerf(OccupationNames.SingerCareer, 1);
                    sFgdJob = s.OccupationAsPerformanceCareer;
                    FgdStageUp(r);
                    FgdOnStage(true);
                    FgdTest(s);
                    break;
                }
            }
        }

        static void FgdTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgdSwitch[part];
            switch (sw)
            {
                case "gigendclean":
                {
                    Gig g = sFgdGig;
                    FgdTimes(g, 180f, 0f);  // it ends in this moment, and the singer is on stage
                    FgdOnStage(true);
                    FgdVoidFn end = (FgdVoidFn)FgdFn(typeof(FgdVoidFn), g, typeof(Gig), "OnJobTimeout");
                    end();
                    FgdOnStage(false);  // a reset takes him off the stage
                    FgdTimes(g, 200f, 20f);
                    end();  // the next look at the gig; EA has none
                    sFgdBug = sFgdJob.GetGigOnLot(sFgdVenue) == g;
                    sFgdWhat = "a gig that is over is still in the schedule " + sFgdBug;
                    break;
                }
                case "giglatestart":
                {
                    Sim s = sFgdHired;
                    // EA's one look, a minute after the start: the singer is not there yet
                    FgdTimes(sFgdGig, 1f, -179f);
                    bool town = NPCShowManager.isNPCShowScheduled;
                    if (sFgdGig.IsNPCGig) s.Autonomy.IncrementAutonomyDisabled();  // EA's look gives an NPC his autonomy back, which his way to the gig had taken
                    sFgdJob.ForceStartGig();
                    NPCShowManager.isNPCShowScheduled = town;
                    if (s.InteractionQueue.HasInteractionOfType(ShowStage.SetupStage.Singleton)) throw new McpException("giglatestart_force: the show started without the singer");
                    AlarmManager.Global.RemoveAlarm((AlarmHandle)FgdGet(sFgdJob, typeof(PerformanceCareer), "mStartGigAlarm"));  // the look of the fix is called here, not waited for
                    FgdTimes(sFgdGig, 10f, -170f);
                    FgdTo(s, sFgdStage.Position);
                    if (s.LotCurrent != sFgdVenue) s.SetPosition(sFgdStage.Position);  // no free place near the stage: only the lot counts here
                    if (s.LotCurrent != sFgdVenue) throw new McpException("giglatestart_force: the singer did not get to the venue (in the world " + s.InWorld + ", held by an object " + (s.Parent != null) + ")");
                    sFgdJob.ForceStartGig();  // SIMULATED: the look of the fix ten minutes after the start. EA has none; with the switch off the hook looks, counts and starts nothing
                    sFgdBug = !s.InteractionQueue.HasInteractionOfType(ShowStage.SetupStage.Singleton);
                    sFgdWhat = "SIMULATED, the look called: the performer was not there at EA's one look, came ten minutes late, and no show starts " + sFgdBug;
                    break;
                }
                case "engagingmeter":
                {
                    Sim s = sFgdHired;
                    if (!s.HasTrait(TraitNames.Engaging) || s.PerformanceMeter == null) throw new McpException("engagingmeter_force: no reward or no meter");
                    FgdSet(s.PerformanceMeter, typeof(PerformanceMeter), "mCurrentProgress", 0.5f);
                    PerformanceMeter.AddPerformanceProgress(s, -0.01f, PerformanceTricks.Intro, false);  // a small slip
                    float now = PerformanceMeter.GetCurrentPerformanceProgress(s);
                    r["meter"] = now;
                    sFgdBug = now > 0.5f;
                    sFgdWhat = "after a slip the meter went up " + sFgdBug;
                    break;
                }
                case "singercarryon": FgdPicks(r); break;
                case "crowdwishown":
                {
                    Sim s = sFgdHired;
                    s.InteractionQueue.CancelAllInteractions();
                    sFgdStage.TrickToPerformForReward = PerformanceTricks.ThreeChordRock;
                    sFgdStage.mMakeTrickSuggestion = true;  // the crowd asks for it
                    if (!sFgdJob.PushAutonomousShowInteraction(sFgdStage)) throw new McpException("crowdwishown_force: the singer found no act");
                    SingerCareer.PerformSong song = null;
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is SingerCareer.PerformSong) song = (SingerCareer.PerformSong)i;
                    sFgdBug = song == null || (SingerSongType)FgdGet(song, typeof(SingerCareer.PerformSong), "mSongIndex") != SingerSongType.ThreeChordRock;
                    sFgdWhat = "the singer chose something else than the crowd asked for " + sFgdBug;
                    s.InteractionQueue.CancelAllInteractions();
                    break;
                }
            }
        }

        static string FgdRead(int part, out bool bug)
        {
            bug = sFgdBug;
            return sFgdWhat;
        }

        static void FgdUndo()
        {
            FgdTest(null);
            Sim s = sFgdHired;
            if (s != null && !s.HasBeenDestroyed)
            {
                if (s.PerformanceMeter != null) PerformanceMeter.HidePerformanceMeter(s, false);
                s.TraitManager.RemoveElement(TraitNames.Engaging);
                s.InteractionQueue.CancelAllInteractions();
            }
            if (sFgdJob != null && sFgdGig != null && sFgdJob.GetGigOnLot(sFgdVenue) == sFgdGig) sFgdJob.RemoveJob(sFgdGig, true);
            if (sFgdJob != null && sFgdStage != null && !sFgdStage.HasBeenDestroyed) { FgdOnStage(false); sFgdStage.TrickToPerformForReward = PerformanceTricks.Invalid; sFgdStage.mMakeTrickSuggestion = false; }
            FgdFire();
            FgdStageDown();
            foreach (GameObject g in sFgdMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFgdMade.Clear();
            sFgdJob = null; sFgdGig = null; sFgdWhat = null; sFgdBug = false;
            sFgdSet = false; sFgdBase = null;
        }
    }
}
