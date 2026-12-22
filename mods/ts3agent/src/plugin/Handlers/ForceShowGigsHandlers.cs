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
    // stage stands during the test.
    public static partial class Handlers
    {
        static void RegisterForceShowGigs()
        {
            Dispatcher.Register("steadygigowner_force", delegate (Args a) { return FsgRun(a, 0); });
            Dispatcher.Register("steadygigvenue_force", delegate (Args a) { return FsgRun(a, 1); });
            Dispatcher.Register("steadygigday_force", delegate (Args a) { return FsgRun(a, 2); });
            Dispatcher.Register("steadygigskip_force", delegate (Args a) { return FsgRun(a, 3); });
            Dispatcher.Register("steadygigtime_force", delegate (Args a) { return FsgRun(a, 4); });
            Dispatcher.Register("gigoldalarm_force", delegate (Args a) { return FsgRun(a, 5); });
            Dispatcher.Register("stagelayoutown_force", delegate (Args a) { return FsgRun(a, 6); });
            Dispatcher.Register("gigtravelkeep_force", delegate (Args a) { return FsgRun(a, 7); });
        }

        static readonly string[] kFsgSwitch = { "steadygigowner", "steadygigvenue", "steadygigday", "steadygigskip", "steadygigtime", "gigoldalarm", "stagelayoutown", "gigtravelkeep" };
        static readonly int[] kFsgWould = { 73030, 73033, 73036, 73039, 73042, 73045, 73048, 73051 };
        const BindingFlags kFsgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsgBase;
        static bool sFsgSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsgPick(params Sim[] not)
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
        static T FsgObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsgMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsgMade = new List<GameObject>();
        delegate void FsgVoidFn();
        static object FsgGet(object o, Type t, string f) { return t.GetField(f, kFsgAll).GetValue(o); }
        static void FsgSet(object o, Type t, string f, object v) { t.GetField(f, kFsgAll).SetValue(o, v); }
        static Delegate FsgFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsgAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsgMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsgAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this show career for the test; undo ends it.
        static Sim sFsgHired;
        static Sim FsgPerf(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.OccupationAsPerformanceCareer == null) throw new McpException("the game refused the show career");
            sFsgHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FsgFire()
        {
            Sim s = sFsgHired;
            sFsgHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // The prop of this class that the career gives its performers.
        static T FsgProp<T>(Sims3.Gameplay.Careers.Occupation job) where T : GameObject
        {
            for (int i = 1; i <= job.HighestLevel; i++)
            {
                Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData d = job.GetLevelStaticData(i) as Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData;
                if (d == null || d.Rewards == null) continue;
                foreach (Sims3.Gameplay.Careers.XpBasedCareerReward w in d.Rewards)
                {
                    Type wt = typeof(Sims3.Gameplay.Careers.XpBasedCareerReward);  // its fields are internal
                    string v = (string)FsgGet(w, wt, "Value"), kind = FsgGet(w, wt, "Token").ToString();
                    if (v == null || kind != "Object" && kind != "SimObject") continue;
                    string[] n = v.Split('/');
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n[0], n.Length > 1 ? (ProductVersion)Enum.Parse(typeof(ProductVersion), n[1], true) : ProductVersion.BaseGame) as GameObject;
                    T t = g as T;
                    if (t != null) { sFsgMade.Add(t); return t; }
                    if (g != null) g.Destroy();
                }
            }
            throw new McpException("the career has no prop of class " + typeof(T).Name);
        }
        // Runs a public static method of ts3fixes (the pass that a world load starts).
        static void FsgOurs(string method)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(method, BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) { m.Invoke(null, null); return; }
            }
            throw new McpException("ts3fixes has no " + method);
        }
        // The bought show stage, moved to a community lot without one for the test; undo puts it back.
        static Sims3.Gameplay.Objects.PerformanceObjects.ShowStage sFsgStage;
        static Vector3 sFsgStageWas;
        static Sim sFsgHostWas;
        static Lot sFsgVenue;
        static void FsgStageUp()
        {
            foreach (Sims3.Gameplay.Objects.PerformanceObjects.ShowStage t in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.PerformanceObjects.ShowStage>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse && !t.ShowInProgress) { sFsgStage = t; break; }
            if (sFsgStage == null) throw new McpException("no show stage on the home lot (the repro's buy_object step buys one)");
            sFsgStageWas = sFsgStage.Position;
            foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && l.GetObjects<Sims3.Gameplay.Interfaces.IShowController>().Length == 0) { sFsgVenue = l; break; }
            if (sFsgVenue == null) throw new McpException("no community lot without a stage");
            sFsgHostWas = sFsgVenue.mProprietor;
            sFsgStage.SetPosition(sFsgVenue.GetCenterPosition());
            if (sFsgStage.LotCurrent != sFsgVenue) throw new McpException("the stage did not move to the community lot");
        }

        static void FsgStageDown()
        {
            if (sFsgVenue != null) sFsgVenue.mProprietor = sFsgHostWas;
            if (sFsgStage != null && !sFsgStage.HasBeenDestroyed) sFsgStage.SetPosition(sFsgStageWas);
            sFsgStage = null; sFsgVenue = null; sFsgHostWas = null;
        }
        static readonly Sim[] sFsgSims = new Sim[1];
        static PerformanceCareer sFsgJob;
        static Job sFsgGig;
        static int sFsgCount;
        static bool sFsgBug;
        static string sFsgWhat;
        delegate void FsgMakeFn(Occupation o, SteadyGig g);

        static SteadyGig FsgSteady(Lot venue, DaysOfTheWeek day, float hour)
        {
            SteadyGig g = new SteadyGig();
            g.Type = JobId.GigPark; g.Day = day; g.StartHour = hour; g.Duration = 3; g.Venue = venue;
            ((List<SteadyGig>)FsgGet(sFsgJob, typeof(PerformanceCareer), "mSteadyGigs")).Add(g);
            return g;
        }

        // A booked gig at the test venue that starts this many hours from now, with EA's own booking.
        static Gig FsgGig(float hours)
        {
            JobCreationSpec spec = new JobCreationSpec(sFsgJob, JobId.GigPark);
            spec.mLot = sFsgVenue;
            spec.mHoursAvailable = 3;
            spec.mStartTime = new DateAndTime(SimClock.CurrentTicks + SimClock.ConvertToTicks(hours, TimeUnit.Hours));
            if (!sFsgJob.CreateGigFromSpec(spec, false, out sFsgGig)) throw new McpException("the gig was not booked");
            return (Gig)sFsgGig;
        }

        static object FsgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsgUndo(); sFsgSet = true; FsgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsgSet; FsgUndo(); return r; }
            if (!sFsgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 73053) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsgBase = (int[])c.Clone(); FsgTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsgBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsgWould[part];
            int would = c[ws] - sFsgBase[ws], fixd = c[ws + 1] - sFsgBase[ws + 1], err = c[ws + 2] - sFsgBase[ws + 2];
            bool bug;
            string detail = FsgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsgSwitch[part];
            switch (sw)
            {
                case "steadygigowner":
                {
                    Sim s = FsgPerf(OccupationNames.SingerCareer, 1);
                    sFsgJob = s.OccupationAsPerformanceCareer;
                    FsgStageUp();
                    sFsgSims[0] = FsgPick(s);
                    break;
                }
                case "steadygigvenue":
                {
                    Sim s = FsgPerf(OccupationNames.SingerCareer, 1);
                    sFsgJob = s.OccupationAsPerformanceCareer;
                    break;
                }
                case "steadygigday":
                {
                    Sim s = FsgPerf(OccupationNames.SingerCareer, 1);
                    sFsgJob = s.OccupationAsPerformanceCareer;
                    FsgStageUp();
                    break;
                }
                case "steadygigskip":
                {
                    Sim s = FsgPerf(OccupationNames.SingerCareer, 1);
                    sFsgJob = s.OccupationAsPerformanceCareer;
                    FsgStageUp();
                    break;
                }
                case "steadygigtime":
                {
                    Sim s = FsgPerf(OccupationNames.SingerCareer, 1);
                    sFsgJob = s.OccupationAsPerformanceCareer;
                    FsgStageUp();
                    break;
                }
                case "gigoldalarm":
                {
                    Sim s = FsgPerf(OccupationNames.SingerCareer, 1);
                    sFsgJob = s.OccupationAsPerformanceCareer;
                    FsgStageUp();
                    break;
                }
                case "stagelayoutown":
                {
                    Sim s = FsgPerf(OccupationNames.SingerCareer, 1);
                    sFsgJob = s.OccupationAsPerformanceCareer;
                    break;
                }
                case "gigtravelkeep":
                {
                    Sim s = FsgPerf(OccupationNames.SingerCareer, 1);
                    sFsgJob = s.OccupationAsPerformanceCareer;
                    FsgStageUp();
                    break;
                }
            }
        }

        static void FsgTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsgSwitch[part];
            switch (sw)
            {
                case "steadygigowner":
                {
                    FsgSteady(sFsgVenue, SimClock.CurrentDayOfWeek, 18f).ProprietorId = 1uL;  // booked by the one who had the venue before
                    sFsgVenue.mProprietor = sFsgSims[0];
                    bool named = sFsgJob.GetSteadyGigProprietors().Contains(sFsgSims[0]);  // the list of the phone
                    sFsgJob.CancelSteadyGigOwnedBySim(sFsgSims[0]);
                    int left = ((List<SteadyGig>)FsgGet(sFsgJob, typeof(PerformanceCareer), "mSteadyGigs")).Count;
                    sFsgBug = left == 1;
                    sFsgWhat = "the phone names the new proprietor " + named + ", steady gigs left after the call " + left;
                    break;
                }
                case "steadygigvenue":
                {
                    FsgSteady(null, SimClock.CurrentDayOfWeek, 18f);  // as a save has it after the lot was deleted
                    FsgOurs("SgsLoadPass");
                    int left = ((List<SteadyGig>)FsgGet(sFsgJob, typeof(PerformanceCareer), "mSteadyGigs")).Count;
                    string hover = "ok";
                    try { hover = sFsgJob.DaysToWorkTooltip != null ? "ok" : "none"; } catch (NullReferenceException) { hover = "script error"; }
                    sFsgBug = left == 1;
                    sFsgWhat = "steady gigs without a venue " + left + ", work days of the career panel: " + hover;
                    break;
                }
                case "steadygigday":
                {
                    Gig g = FsgGig(-12f);  // began yesterday evening, ends now
                    float[] chance = (float[])FsgGet(null, typeof(PerformanceCareer), "kSteadyGigChances");
                    float was = chance[4];
                    chance[4] = 100f;
                    try { sFsgJob.CompletedShowCallback(PerformanceMeter.PerformanceResult.Legendary, sFsgVenue); }
                    finally { chance[4] = was; }
                    List<SteadyGig> list = (List<SteadyGig>)FsgGet(sFsgJob, typeof(PerformanceCareer), "mSteadyGigs");
                    if (list.Count != 1) throw new McpException("steadygigday_force: no steady gig was booked");
                    sFsgBug = list[0].Day != g.StartTime.DayOfWeek;
                    sFsgWhat = "a show of " + g.StartTime.DayOfWeek + " became a steady gig on " + list[0].Day;
                    break;
                }
                case "steadygigskip":
                {
                    SteadyGig g = FsgSteady(sFsgVenue, SimClock.CurrentDayOfWeek, 18f);
                    sFsgStage.InSimFest = true;
                    try { ((FsgMakeFn)FsgFn(typeof(FsgMakeFn), sFsgJob, typeof(PerformanceCareer), "CreateGigFromSteadyGig"))(sFsgJob, g); }
                    finally { sFsgStage.InSimFest = false; }
                    sFsgBug = !((List<SteadyGig>)FsgGet(sFsgJob, typeof(PerformanceCareer), "mSteadyGigs")).Contains(g);
                    sFsgWhat = "a SimFest today ended the steady gig " + sFsgBug;
                    break;
                }
                case "steadygigtime":
                {
                    FsgSteady(sFsgVenue, SimClock.CurrentDayOfWeek, 19.5f);
                    string text = null, want = SimClockUtils.GetText(19, 30);
                    foreach (Sims3.UI.HUD.UiGigInfo i in sFsgJob.GetAllScheduledGigs()) if (i.IsSteady) text = i.GigStartTime;
                    sFsgBug = text != want;
                    sFsgWhat = "a steady gig at half past seven is shown with the half hour " + !sFsgBug;
                    break;
                }
                case "gigoldalarm":
                {
                    FsgGig(8f);  // this evening
                    sFsgCount = sFsgJob.OwnerSim.InteractionQueue.Count;
                    sFsgJob.PushToGigLocation();  // the alarm of a gig that was cancelled this morning
                    sFsgBug = sFsgJob.OwnerSim.InteractionQueue.Count > sFsgCount;
                    sFsgWhat = "eight hours before the show the performer is sent to the venue " + sFsgBug;
                    break;
                }
                case "stagelayoutown":
                {
                    PerformanceCareer one = (PerformanceCareer)sFsgJob.Clone(), two = (PerformanceCareer)sFsgJob.Clone();  // two Sims take the job
                    sFsgBug = object.ReferenceEquals(one.StageLayouts, two.StageLayouts);
                    sFsgWhat = "two performers share one saved stage set-up " + sFsgBug;
                    break;
                }
                case "gigtravelkeep":
                {
                    FsgSteady(sFsgVenue, SimClock.CurrentDayOfWeek, 19.5f);
                    PerformanceCareer back = (PerformanceCareer)sFsgJob.Clone();
                    FsgSet(sFsgJob, typeof(PerformanceCareer), "mSteadyGigs", new List<SteadyGig>());
                    FsgSteady(sFsgVenue, SimClock.CurrentDayOfWeek, 19.5f);
                    FsgSet(back, typeof(PerformanceCareer), "mSteadyGigs", new List<SteadyGig>());
                    System.IO.MemoryStream m = new System.IO.MemoryStream();
                    PropertyStreamWriter pw = new PropertyStreamWriter();
                    pw.Open(new System.IO.BinaryWriter(m));
                    try { sFsgJob.ExportContent(null, null, pw); }  // EA's export and import, as a trip does
                    finally { pw.Close(); }
                    PropertyStreamReader pr = new PropertyStreamReader();
                    pr.Open(new System.IO.BinaryReader(new System.IO.MemoryStream(m.ToArray())));
                    back.ImportContent(null, null, pr);
                    int got = ((List<SteadyGig>)FsgGet(back, typeof(PerformanceCareer), "mSteadyGigs")).Count;
                    sFsgBug = got == 0;
                    sFsgWhat = "steady gigs after export and import " + got;
                    break;
                }
            }
        }

        static string FsgRead(int part, out bool bug)
        {
            bug = sFsgBug;
            return sFsgWhat;
        }

        static void FsgUndo()
        {
            if (sFsgJob != null && sFsgGig != null) sFsgJob.RemoveJob(sFsgGig, true);
            if (sFsgJob != null) ((List<SteadyGig>)FsgGet(sFsgJob, typeof(PerformanceCareer), "mSteadyGigs")).Clear();
            FsgFire();
            FsgStageDown();
            foreach (GameObject g in sFsgMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFsgMade.Clear();
            sFsgSims[0] = null; sFsgJob = null; sFsgGig = null; sFsgWhat = null; sFsgBug = false;
            sFsgSet = false; sFsgBase = null;
        }
    }
}
