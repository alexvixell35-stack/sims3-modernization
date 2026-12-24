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

namespace Ts3Agent
{
    // Forced repros for docs/8601 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The performer is an NPC without a job who becomes a singer for the test; the venue is a community lot on which the bought
    // stage stands during the test. gigoldalarm needs neither: it calls EA's method on a career that no Sim has.
    public static partial class Handlers
    {
        static void RegisterForceShowGigs()
        {
            Dispatcher.Register("steadygigowner_force", delegate (Args a) { return FsgxRun(a, 0); });
            Dispatcher.Register("steadygigvenue_force", delegate (Args a) { return FsgxRun(a, 1); });
            Dispatcher.Register("steadygigday_force", delegate (Args a) { return FsgxRun(a, 2); });
            Dispatcher.Register("steadygigskip_force", delegate (Args a) { return FsgxRun(a, 3); });
            Dispatcher.Register("steadygigtime_force", delegate (Args a) { return FsgxRun(a, 4); });
            Dispatcher.Register("gigoldalarm_force", delegate (Args a) { return FsgxRun(a, 5); });
            Dispatcher.Register("stagelayoutown_force", delegate (Args a) { return FsgxRun(a, 6); });
        }

        static readonly string[] kFsgxSwitch = { "steadygigowner", "steadygigvenue", "steadygigday", "steadygigskip", "steadygigtime", "gigoldalarm", "stagelayoutown" };
        static readonly int[] kFsgxWould = { 73030, 73033, 73036, 73039, 73042, 73045, 73048 };
        const BindingFlags kFsgxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsgxBase;
        static bool sFsgxSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsgxPick(params Sim[] not)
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
        static T FsgxObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsgxMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsgxMade = new List<GameObject>();
        delegate void FsgxVoidFn();
        static object FsgxGet(object o, Type t, string f) { return t.GetField(f, kFsgxAll).GetValue(o); }
        static void FsgxSet(object o, Type t, string f, object v) { t.GetField(f, kFsgxAll).SetValue(o, v); }
        static Delegate FsgxFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsgxAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsgxMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsgxAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this show career for the test; undo ends it.
        static Sim sFsgxHired;
        static Sim FsgxPerf(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && c.SimDescription.IsValidDescription && object.ReferenceEquals(c.SimDescription.CreatedSim, c) && c.SkillManager != null  // EA's hiring asks the description for its Sim
                    && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.OccupationAsPerformanceCareer == null) throw new McpException("the game refused the show career");
            sFsgxHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FsgxFire()
        {
            Sim s = sFsgxHired;
            sFsgxHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // The prop of this class that the career gives its performers.
        static T FsgxProp<T>(Sims3.Gameplay.Careers.Occupation job) where T : GameObject
        {
            for (int i = 1; i <= job.HighestLevel; i++)
            {
                Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData d = job.GetLevelStaticData(i) as Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData;
                if (d == null || d.Rewards == null) continue;
                foreach (Sims3.Gameplay.Careers.XpBasedCareerReward w in d.Rewards)
                {
                    Type wt = typeof(Sims3.Gameplay.Careers.XpBasedCareerReward);  // its fields are internal
                    string v = (string)FsgxGet(w, wt, "Value"), kind = FsgxGet(w, wt, "Token").ToString();
                    if (v == null || kind != "Object" && kind != "SimObject") continue;
                    string[] n = v.Split('/');
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n[0], n.Length > 1 ? (ProductVersion)Enum.Parse(typeof(ProductVersion), n[1], true) : ProductVersion.BaseGame) as GameObject;
                    T t = g as T;
                    if (t != null) { sFsgxMade.Add(t); return t; }
                    if (g != null) g.Destroy();
                }
            }
            throw new McpException("the career has no prop of class " + typeof(T).Name);
        }
        // Runs a public static method of ts3fixes (the pass that a world load starts).
        static void FsgxOurs(string method)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(method, BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) { m.Invoke(null, null); return; }
            }
            throw new McpException("ts3fixes has no " + method);
        }
        // A show stage (made here if the home lot has none), moved to a community lot without one for the test; undo puts it back or destroys it.
        static Sims3.Gameplay.Objects.PerformanceObjects.ShowStage sFsgxStage;
        static Vector3 sFsgxStageWas;
        static Sim sFsgxHostWas;
        static Lot sFsgxVenue;
        static void FsgxStageUp(Dictionary<string, object> r)
        {
            foreach (Sims3.Gameplay.Objects.PerformanceObjects.ShowStage t in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.PerformanceObjects.ShowStage>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse && !t.ShowInProgress) { sFsgxStage = t; break; }
            if (sFsgxStage == null) sFsgxStage = ForceShowStageMake(sFsgxMade, false, r);
            sFsgxStageWas = sFsgxStage.Position;
            foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && (sFsgxJob == null || sFsgxJob.OwnerSim.LotCurrent != l) && l.GetObjects<Sims3.Gameplay.Interfaces.IShowController>().Length == 0) { sFsgxVenue = l; break; }
            if (sFsgxVenue == null) throw new McpException("no community lot without a stage");
            sFsgxHostWas = sFsgxVenue.mProprietor;
            sFsgxStage.SetPosition(sFsgxVenue.GetCenterPosition());
            if (sFsgxStage.LotCurrent != sFsgxVenue) throw new McpException("the stage did not move to the community lot");
        }

        static void FsgxStageDown()
        {
            if (sFsgxVenue != null) sFsgxVenue.mProprietor = sFsgxHostWas;
            if (sFsgxStage != null && !sFsgxStage.HasBeenDestroyed) sFsgxStage.SetPosition(sFsgxStageWas);
            sFsgxStage = null; sFsgxVenue = null; sFsgxHostWas = null;
        }
        static readonly Sim[] sFsgxSims = new Sim[1];
        static PerformanceCareer sFsgxJob;
        static Job sFsgxGig;
        static bool sFsgxBug;
        static string sFsgxWhat;
        delegate void FsgxMakeFn(Occupation o, SteadyGig g);

        static SteadyGig FsgxSteady(Lot venue, DaysOfTheWeek day, float hour)
        {
            SteadyGig g = new SteadyGig();
            g.Type = JobId.GigPark; g.Day = day; g.StartHour = hour; g.Duration = 3; g.Venue = venue;
            ((List<SteadyGig>)FsgxGet(sFsgxJob, typeof(PerformanceCareer), "mSteadyGigs")).Add(g);
            return g;
        }

        // A booked gig at the test venue that starts this many hours from now, with EA's own booking.
        static Gig FsgxGig(float hours)
        {
            JobCreationSpec spec = new JobCreationSpec(sFsgxJob, JobId.GigPark);
            spec.mLot = sFsgxVenue;
            spec.mHoursAvailable = 3;
            spec.mStartTime = new DateAndTime(SimClock.CurrentTicks + SimClock.ConvertToTicks(hours, TimeUnit.Hours));
            if (!sFsgxJob.CreateGigFromSpec(spec, false, out sFsgxGig)) throw new McpException("the gig was not booked");
            return (Gig)sFsgxGig;
        }

        static object FsgxRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsgxSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsgxUndo(); sFsgxSet = true; FsgxSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsgxSet; FsgxUndo(); return r; }
            if (!sFsgxSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 73050) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsgxBase = (int[])c.Clone(); FsgxTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsgxBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsgxWould[part];
            int would = c[ws] - sFsgxBase[ws], fixd = c[ws + 1] - sFsgxBase[ws + 1], err = c[ws + 2] - sFsgxBase[ws + 2];
            bool bug;
            string detail = FsgxRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsgxSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsgxSwitch[part];
            switch (sw)
            {
                case "steadygigowner":
                {
                    Sim s = FsgxPerf(OccupationNames.SingerCareer, 1);
                    sFsgxJob = s.OccupationAsPerformanceCareer;
                    FsgxStageUp(r);
                    sFsgxSims[0] = FsgxPick(s);
                    break;
                }
                case "steadygigvenue":
                {
                    Sim s = FsgxPerf(OccupationNames.SingerCareer, 1);
                    sFsgxJob = s.OccupationAsPerformanceCareer;
                    break;
                }
                case "steadygigday":
                {
                    Sim s = FsgxPerf(OccupationNames.SingerCareer, 1);
                    sFsgxJob = s.OccupationAsPerformanceCareer;
                    FsgxStageUp(r);
                    break;
                }
                case "steadygigskip":
                {
                    Sim s = FsgxPerf(OccupationNames.SingerCareer, 1);
                    sFsgxJob = s.OccupationAsPerformanceCareer;
                    FsgxStageUp(r);
                    break;
                }
                case "steadygigtime":
                {
                    Sim s = FsgxPerf(OccupationNames.SingerCareer, 1);
                    sFsgxJob = s.OccupationAsPerformanceCareer;
                    FsgxStageUp(r);
                    break;
                }
                case "gigoldalarm": break;  // the trigger makes all it needs
                case "stagelayoutown":
                {
                    Sim s = FsgxPerf(OccupationNames.SingerCareer, 1);
                    sFsgxJob = s.OccupationAsPerformanceCareer;
                    break;
                }
            }
        }

        static void FsgxTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsgxSwitch[part];
            switch (sw)
            {
                case "steadygigowner":
                {
                    FsgxSteady(sFsgxVenue, SimClock.CurrentDayOfWeek, 18f).ProprietorId = 1uL;  // booked by the one who had the venue before
                    sFsgxVenue.mProprietor = sFsgxSims[0];
                    bool named = sFsgxJob.GetSteadyGigProprietors().Contains(sFsgxSims[0]);  // the list of the phone
                    sFsgxJob.CancelSteadyGigOwnedBySim(sFsgxSims[0]);
                    int left = ((List<SteadyGig>)FsgxGet(sFsgxJob, typeof(PerformanceCareer), "mSteadyGigs")).Count;
                    sFsgxBug = left == 1;
                    sFsgxWhat = "the phone names the new proprietor " + named + ", steady gigs left after the call " + left;
                    break;
                }
                case "steadygigvenue":
                {
                    FsgxSteady(null, SimClock.CurrentDayOfWeek, 18f);  // as a save has it after the lot was deleted
                    FsgxOurs("SgsLoadPass");
                    int left = ((List<SteadyGig>)FsgxGet(sFsgxJob, typeof(PerformanceCareer), "mSteadyGigs")).Count;
                    string hover = "ok";
                    try { hover = sFsgxJob.DaysToWorkTooltip != null ? "ok" : "none"; } catch (NullReferenceException) { hover = "script error"; }
                    sFsgxBug = left == 1;
                    sFsgxWhat = "steady gigs without a venue " + left + ", work days of the career panel: " + hover;
                    break;
                }
                case "steadygigday":
                {
                    Gig g = FsgxGig(-12f);  // began yesterday evening, ends now
                    float[] chance = (float[])FsgxGet(null, typeof(PerformanceCareer), "kSteadyGigChances");
                    float was = chance[4];
                    chance[4] = 100f;
                    try { sFsgxJob.CompletedShowCallback(PerformanceMeter.PerformanceResult.Legendary, sFsgxVenue); }
                    finally { chance[4] = was; }
                    List<SteadyGig> list = (List<SteadyGig>)FsgxGet(sFsgxJob, typeof(PerformanceCareer), "mSteadyGigs");
                    if (list.Count != 1) throw new McpException("steadygigday_force: no steady gig was booked");
                    sFsgxBug = list[0].Day != g.StartTime.DayOfWeek;
                    sFsgxWhat = "a show of " + g.StartTime.DayOfWeek + " became a steady gig on " + list[0].Day;
                    break;
                }
                case "steadygigskip":
                {
                    SteadyGig g = FsgxSteady(sFsgxVenue, SimClock.CurrentDayOfWeek, 18f);
                    sFsgxStage.InSimFest = true;
                    try { ((FsgxMakeFn)FsgxFn(typeof(FsgxMakeFn), sFsgxJob, typeof(PerformanceCareer), "CreateGigFromSteadyGig"))(sFsgxJob, g); }
                    finally { sFsgxStage.InSimFest = false; }
                    sFsgxBug = !((List<SteadyGig>)FsgxGet(sFsgxJob, typeof(PerformanceCareer), "mSteadyGigs")).Contains(g);
                    sFsgxWhat = "a SimFest today ended the steady gig " + sFsgxBug;
                    break;
                }
                case "steadygigtime":
                {
                    FsgxSteady(sFsgxVenue, SimClock.CurrentDayOfWeek, 19.5f);
                    string text = null, want = SimClockUtils.GetText(19, 30);
                    foreach (Sims3.UI.HUD.UiGigInfo i in sFsgxJob.GetAllScheduledGigs()) if (i.IsSteady) text = i.GigStartTime;
                    sFsgxBug = text != want;
                    sFsgxWhat = "a steady gig at half past seven is shown with the half hour " + !sFsgxBug;
                    break;
                }
                case "gigoldalarm":
                {
                    // EA asks for a gig of today's weekday, and the clock may be at 16 when the test begins: the show stays on this side of midnight
                    float ahead = Math.Min(8f, 23.5f - SimClock.HoursPassedOfDay);
                    if (ahead < 3f) throw new McpException("setup: too late in the day for a show this evening (" + SimClock.HoursPassedOfDay.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " h)");
                    // SIMULATED: nobody is hired and nothing is booked. A career of the test's own that no Sim has, with one gig in its list; its owner is a
                    // Sim of the played household who is at the gig's lot already, so EA's method sends nobody and marks nothing on the map
                    Sim owner = null;
                    if (Household.ActiveHousehold != null) foreach (Sim m in Household.ActiveHousehold.Sims) if (m != null && !m.HasBeenDestroyed && m.LotCurrent != null && m.IsHuman) { owner = m; break; }
                    if (owner == null) throw new McpException("setup: nobody of the played household is in town");
                    Occupation shipped = CareerManager.GetStaticOccupation(OccupationNames.SingerCareer);
                    if (shipped == null) throw new McpException("setup: the game has no singer career (Showtime missing?)");
                    PerformanceCareer job = (PerformanceCareer)shipped.Clone();
                    job.OwnerDescription = owner.SimDescription;
                    JobCreationSpec spec = new JobCreationSpec(job, JobId.GigPark);
                    spec.mLot = owner.LotCurrent;
                    spec.mHoursAvailable = 3;
                    spec.mStartTime = new DateAndTime(SimClock.CurrentTicks + SimClock.ConvertToTicks(ahead, TimeUnit.Hours));
                    Gig gig = new Gig();  // EA's empty one: it sets no alarms
                    FsgxSet(gig, typeof(Job), "Specification", spec);
                    Dictionary<Lot, Job> jobs = new Dictionary<Lot, Job>();
                    jobs[owner.LotCurrent] = gig;
                    FsgxSet(job, typeof(Occupation), "mJobs", jobs);
                    if (job.GetTodaysGig() != gig) throw new McpException("setup: EA does not see the gig as today's");
                    AlarmHandle own = AlarmManager.Global.AddAlarm(ahead, TimeUnit.Hours, delegate { }, "Ts3Agent.gigoldalarm", AlarmType.NeverPersisted, null);  // stands for the alarm of this evening's gig
                    bool gone;
                    try
                    {
                        FsgxSet(job, typeof(PerformanceCareer), "mGotoGigAlarm", own);
                        job.PushToGigLocation();  // the alarm of a gig that was cancelled this morning
                        gone = (AlarmHandle)FsgxGet(job, typeof(PerformanceCareer), "mGotoGigAlarm") != own;  // the first thing EA's method does
                    }
                    finally { AlarmManager.Global.RemoveAlarm(own); }
                    sFsgxBug = gone;
                    sFsgxWhat = ahead.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " hours before the show the old alarm uses up the one of this evening's gig " + gone;
                    break;
                }
                case "stagelayoutown":
                {
                    PerformanceCareer one = (PerformanceCareer)sFsgxJob.Clone(), two = (PerformanceCareer)sFsgxJob.Clone();  // two Sims take the job
                    sFsgxBug = object.ReferenceEquals(one.StageLayouts, two.StageLayouts);
                    sFsgxWhat = "two performers share one saved stage set-up " + sFsgxBug;
                    break;
                }
            }
        }

        static string FsgxRead(int part, out bool bug)
        {
            bug = sFsgxBug;
            return sFsgxWhat;
        }

        static void FsgxUndo()
        {
            if (sFsgxJob != null && sFsgxGig != null) sFsgxJob.RemoveJob(sFsgxGig, true);
            if (sFsgxJob != null) ((List<SteadyGig>)FsgxGet(sFsgxJob, typeof(PerformanceCareer), "mSteadyGigs")).Clear();
            FsgxFire();
            FsgxStageDown();
            foreach (GameObject g in sFsgxMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFsgxMade.Clear();
            sFsgxSims[0] = null; sFsgxJob = null; sFsgxGig = null; sFsgxWhat = null; sFsgxBug = false;
            sFsgxSet = false; sFsgxBase = null;
        }
    }
}
