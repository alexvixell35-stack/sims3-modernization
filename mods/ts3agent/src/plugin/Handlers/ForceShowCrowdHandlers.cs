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
    // Forced repros for docs/8603 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The performer is an NPC without a job who takes a show career for the test; the stage and the guitar are the ones the
    // repro buys.
    public static partial class Handlers
    {
        static void RegisterForceShowCrowd()
        {
            Dispatcher.Register("crowdsong_force", delegate (Args a) { return FcrRun(a, 0); });
            Dispatcher.Register("crowdmime_force", delegate (Args a) { return FcrRun(a, 1); });
            Dispatcher.Register("levitatemeter_force", delegate (Args a) { return FcrRun(a, 2); });
            Dispatcher.Register("heckleonce_force", delegate (Args a) { return FcrRun(a, 3); });
            Dispatcher.Register("singerguitar_force", delegate (Args a) { return FcrRun(a, 4); });
            Dispatcher.Register("singagramkids_force", delegate (Args a) { return FcrRun(a, 5); });
            Dispatcher.Register("tipsjig_force", delegate (Args a) { return FcrRun(a, 6); });
            Dispatcher.Register("showidle_force", delegate (Args a) { return FcrRun(a, 7); });
        }

        static readonly string[] kFcrSwitch = { "crowdsong", "crowdmime", "levitatemeter", "heckleonce", "singerguitar", "singagramkids", "tipsjig", "showidle" };
        static readonly int[] kFcrWould = { 73090, 73093, 73096, 73099, 73102, 73105, 73108, 73111 };
        const BindingFlags kFcrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcrBase;
        static bool sFcrSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcrPick(params Sim[] not)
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
        static T FcrObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcrMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcrMade = new List<GameObject>();
        delegate void FcrVoidFn();
        static object FcrGet(object o, Type t, string f) { return t.GetField(f, kFcrAll).GetValue(o); }
        static void FcrSet(object o, Type t, string f, object v) { t.GetField(f, kFcrAll).SetValue(o, v); }
        static Delegate FcrFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcrAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FcrMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcrAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this show career for the test; undo ends it.
        static Sim sFcrHired;
        static Sim FcrPerf(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.OccupationAsPerformanceCareer == null) throw new McpException("the game refused the show career");
            sFcrHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FcrFire()
        {
            Sim s = sFcrHired;
            sFcrHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // The prop of this class that the career gives its performers.
        static T FcrProp<T>(Sims3.Gameplay.Careers.Occupation job) where T : GameObject
        {
            for (int i = 1; i <= job.HighestLevel; i++)
            {
                Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData d = job.GetLevelStaticData(i) as Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData;
                if (d == null || d.Rewards == null) continue;
                foreach (Sims3.Gameplay.Careers.XpBasedCareerReward w in d.Rewards)
                {
                    Type wt = typeof(Sims3.Gameplay.Careers.XpBasedCareerReward);  // its fields are internal
                    string v = (string)FcrGet(w, wt, "Value"), kind = FcrGet(w, wt, "Token").ToString();
                    if (v == null || kind != "Object" && kind != "SimObject") continue;
                    string[] n = v.Split('/');
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n[0], n.Length > 1 ? (ProductVersion)Enum.Parse(typeof(ProductVersion), n[1], true) : ProductVersion.BaseGame) as GameObject;
                    T t = g as T;
                    if (t != null) { sFcrMade.Add(t); return t; }
                    if (g != null) g.Destroy();
                }
            }
            throw new McpException("the career has no prop of class " + typeof(T).Name);
        }
        static readonly Sim[] sFcrSims = new Sim[1];
        static PerformanceCareer sFcrJob;
        static ShowStage sFcrStage;
        static GameObject sFcrGuitar;
        static bool sFcrBug, sFcrHeld;
        static string sFcrWhat;

        static void FcrStage(Dictionary<string, object> r)
        {
            foreach (ShowStage t in Sims3.Gameplay.Queries.GetObjects<ShowStage>()) if (t.InWorld && !t.InUse && !t.ShowInProgress && !t.InSimFest) { sFcrStage = t; return; }
            sFcrStage = ForceShowStageMake(sFcrMade, false, r);
        }

        static GameObject FcrGuitar()
        {
            foreach (string n in new string[] { "GuitarAcoustic", "guitarAcoustic", "Guitar", "GuitarElectric" })
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                if (g is Sims3.Gameplay.Interfaces.IGuitar) { sFcrMade.Add(g); return g; }
                if (g != null) g.Destroy();
            }
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>()) if (g is Sims3.Gameplay.Interfaces.IGuitar && !g.InUse && !g.InInventory) { sFcrMade.Add(g); return g; }
            throw new McpException("no guitar (the repro's buy_object step buys one)");
        }

        // How far a counter of the running step has moved (0 would, 1 fixed, 2 errors).
        static int FcrCount(int which)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            return c[kFcrWould[Array.IndexOf(kFcrSwitch, "singagramkids")] + which] - sFcrBase[kFcrWould[Array.IndexOf(kFcrSwitch, "singagramkids")] + which];
        }

        static object FcrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcrUndo(); sFcrSet = true; FcrSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcrSet; FcrUndo(); return r; }
            if (!sFcrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 73113) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcrBase = (int[])c.Clone(); FcrTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcrBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcrWould[part];
            int would = c[ws] - sFcrBase[ws], fixd = c[ws + 1] - sFcrBase[ws + 1], err = c[ws + 2] - sFcrBase[ws + 2];
            bool bug;
            string detail = FcrRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcrSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcrSwitch[part];
            switch (sw)
            {
                case "crowdsong":
                {
                    Sim s = FcrPerf(OccupationNames.SingerCareer, 1);
                    sFcrJob = s.OccupationAsPerformanceCareer;
                    FcrStage(r);
                    FcrSet(sFcrStage, typeof(ShowStage), "mPerformingSim", sFcrHired);
                    sFcrHeld = true;
                    break;
                }
                case "crowdmime":
                {
                    Sim s = FcrPerf(OccupationNames.PerformanceArtistCareer, 1);
                    sFcrJob = s.OccupationAsPerformanceCareer;
                    FcrStage(r);
                    FcrSet(sFcrStage, typeof(ShowStage), "mPerformingSim", sFcrHired);
                    sFcrHeld = true;
                    break;
                }
                case "levitatemeter":
                {
                    Sim s = FcrPerf(OccupationNames.MagicianCareer, 10);
                    sFcrJob = s.OccupationAsPerformanceCareer;
                    FcrStage(r);
                    FcrSet(sFcrStage, typeof(ShowStage), "mPerformingSim", sFcrHired);
                    sFcrHeld = true;
                    sFcrJob.SetShowStage(sFcrStage);
                    PerformanceMeter.ShowPerformanceMeter(sFcrHired, sFcrStage, 0f, JobId.Invalid);
                    sFcrSims[0] = FcrPick(sFcrHired);
                    // Both stand beside the stage already: only the last steps onto it are EA's own
                    foreach (Sim who in new Sim[] { sFcrHired, sFcrSims[0] }) { TstgHold(who, true); TstgBeside(who, sFcrStage, 12f); }
                    break;
                }
                case "heckleonce":
                {
                    Sim s = FcrPerf(OccupationNames.SingerCareer, 1);
                    sFcrJob = s.OccupationAsPerformanceCareer;
                    break;
                }
                case "singerguitar":
                {
                    Sim s = FcrPerf(OccupationNames.SingerCareer, 1);
                    sFcrJob = s.OccupationAsPerformanceCareer;
                    sFcrGuitar = FcrGuitar();
                    break;
                }
                case "singagramkids":
                {
                    Sim s = FcrPerf(OccupationNames.SingerCareer, 1);
                    sFcrJob = s.OccupationAsPerformanceCareer;
                    foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (c.IsHuman && c.InWorld && !c.IsSelectable && c.SimDescription.Child && c.Inventory != null) { sFcrSims[0] = c; break; }
                    if (sFcrSims[0] == null) throw new McpException("singagramkids_force: no child who is an NPC");
                    break;
                }
                case "tipsjig":
                {
                    Sim s = FcrPerf(OccupationNames.SingerCareer, 1);
                    sFcrJob = s.OccupationAsPerformanceCareer;
                    break;
                }
                case "showidle":
                {
                    Sim s = FcrPerf(OccupationNames.SingerCareer, 1);
                    sFcrJob = s.OccupationAsPerformanceCareer;
                    FcrStage(r);
                    FcrSet(sFcrStage, typeof(ShowStage), "mPerformingSim", sFcrHired);
                    sFcrHeld = true;
                    break;
                }
            }
        }

        static void FcrTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcrSwitch[part];
            switch (sw)
            {
                case "crowdsong":
                {
                    FcrSet(sFcrJob, typeof(SingerCareer), "mCurrentSong", SingerSongType.ThreeChordRock);
                    sFcrStage.TrickToPerformForReward = PerformanceTricks.ThreeChordRock;  // the crowd asks for it
                    sFcrStage.PerformanceTrickPerformed(PerformanceTricks.Intro);  // the first part of that song is over, as the meter reports it
                    sFcrBug = sFcrStage.TrickToPerformForReward != PerformanceTricks.Invalid;
                    sFcrWhat = "the crowd still waits for the song that is being sung " + sFcrBug;
                    break;
                }
                case "crowdmime":
                {
                    sFcrStage.TrickToPerformForReward = PerformanceTricks.PerformMimeHumanStatue;
                    sFcrStage.PerformanceTrickPerformed(PerformanceTricks.TheHumanStatue);  // what the mime's action reports
                    sFcrBug = sFcrStage.TrickToPerformForReward != PerformanceTricks.Invalid;
                    sFcrWhat = "the crowd still waits for the human statue it has seen " + sFcrBug;
                    break;
                }
                case "levitatemeter":
                {
                    Sim s = sFcrHired;
                    PerformanceMeter meter = s.PerformanceMeter;
                    if (meter == null) throw new McpException("levitatemeter_force: no meter");
                    int before = (int)FcrGet(meter, typeof(PerformanceMeter), "mNumSamples");
                    // The order EA's show gives; the one from the Sim's own menu is refused during a show
                    InteractionInstance i = new MagicianCareer.MagicianSocialTricks.Definition(PerformanceTricks.LevitateOther).CreateInstance(sFcrSims[0], s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (!s.InteractionQueue.AddNext(i)) throw new McpException("levitatemeter_force: the trick was not queued");
                    sFcrWhat = "the trick did not take place";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 6000 && !i.StandardExitCalled; n++) Simulator.Sleep(1u);
                        if (!i.StandardExitCalled || meter.HasBeenDestroyed) return;
                        Simulator.Sleep(5u);
                        sFcrBug = (int)FcrGet(meter, typeof(PerformanceMeter), "mNumSamples") == before;
                        sFcrWhat = "a volunteer was levitated and the crowd meter did not move " + sFcrBug;
                    }));
                    break;
                }
                case "heckleonce":
                {
                    sFcrJob.FeelingHeckled = true;
                    sFcrHired.Heckled = false;  // the cooldown of the heckle is over
                    float more = sFcrJob.ChanceOfHeckleFail;
                    sFcrBug = more > 0f;
                    sFcrWhat = "long after the heckle the performer still fails more often " + sFcrBug;
                    break;
                }
                case "singerguitar":
                {
                    Sim s = sFcrHired;
                    Type t = typeof(SingerCareer.PerformSong);
                    InteractionInstance i = SingerCareer.PerformSong.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    FcrSet(i, t, "mGuitar", sFcrGuitar);
                    i.StandardEntry(false);
                    i.Cleanup();  // the singer is reset in the middle of the song, the guitar is out of the inventory
                    sFcrBug = !s.Inventory.Contains(sFcrGuitar);
                    sFcrWhat = "the guitar did not come back to the singer " + sFcrBug;
                    if (!sFcrBug) s.Inventory.TryToRemove(sFcrGuitar);
                    break;
                }
                case "singagramkids":
                {
                    Sim child = sFcrSims[0];
                    Type t = typeof(SingerCareer.SingAGram);
                    XmlDbTable gifts = (XmlDbTable)FcrGet(null, typeof(SingerCareer), "mGifts");
                    List<string> kids = new List<string>();
                    foreach (XmlDbRow w in gifts.Rows) if (w["Target"] == "Kids") kids.Add(w["ObjectList"]);
                    if (kids.Count == 0) throw new McpException("singagramkids_force: no gifts for children in the data");
                    InteractionInstance i = FcrMake(t, child, sFcrHired);
                    FcrSet(i, t, "mListener", child);
                    List<IGameObject> had = new List<IGameObject>(child.Inventory.FindAll<IGameObject>(false));
                    FcrVoidFn give = (FcrVoidFn)FcrFn(typeof(FcrVoidFn), i, t, "PutGiftInTargetInventory");
                    int toys = 0;
                    for (int n = 0; n < 40; n++) give();
                    foreach (IGameObject g in child.Inventory.FindAll<IGameObject>(false))
                    {
                        if (had.Contains(g)) continue;
                        if (g is GameObject && kids.Contains(((GameObject)g).ObjectInstanceName)) toys++;
                        child.Inventory.TryToRemove(g);
                        g.Destroy();
                    }
                    int fixd = FcrCount(1);
                    sFcrBug = toys == 0 && fixd == 0;
                    sFcrWhat = "a child got gifts for children in 40 sing-a-grams " + !sFcrBug;
                    break;
                }
                case "tipsjig":
                {
                    Sim s = sFcrHired;
                    s.AddExitReason(ExitReason.UserCanceled);  // the walk to the place is cut off
                    SocialJigOnePerson jig;
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        bool ok = PerformanceCareer.CareerRouteToPerformanceJig(out jig, s, "singer_playForTips_jig", SocialJigOnePerson.RoutingSlots.SimA);
                        s.ClearExitReasons();
                        if (ok) { sFcrWhat = "the performer got to the place"; if (jig != null) jig.Destroy(); return; }
                        sFcrBug = jig != null && !jig.HasBeenDestroyed;
                        sFcrWhat = "the performer did not get there and the invisible place stays " + sFcrBug;
                        if (sFcrBug) jig.Destroy();
                    }));
                    break;
                }
                case "showidle":
                {
                    Type t = typeof(ShowStage).GetNestedType("PerformTheShow", kFcrAll);
                    InteractionInstance i = FcrMake(t, sFcrStage, sFcrHired);
                    FcrSet(i, t, "mIdling", true);  // the performer stands idle and the look for an act has come
                    FcrSet(sFcrStage, typeof(ShowStage), "mShowAutonomyAlarm", AlarmHandle.kInvalidHandle);
                    ((FcrVoidFn)FcrFn(typeof(FcrVoidFn), i, t, "QueueAutonomousStageInteraction"))();  // finds nothing: the show is not in the queue here
                    AlarmHandle next = (AlarmHandle)FcrGet(sFcrStage, typeof(ShowStage), "mShowAutonomyAlarm");
                    sFcrBug = next == AlarmHandle.kInvalidHandle;
                    sFcrWhat = "no further look for an act is planned " + sFcrBug;
                    if (!sFcrBug) sFcrStage.RemoveAlarm(next);
                    FcrSet(sFcrStage, typeof(ShowStage), "mShowAutonomyAlarm", AlarmHandle.kInvalidHandle);
                    break;
                }
            }
        }

        static string FcrRead(int part, out bool bug)
        {
            bug = sFcrBug;
            return sFcrWhat;
        }

        static void FcrUndo()
        {
            if (sFcrHired != null && !sFcrHired.HasBeenDestroyed && sFcrHired.PerformanceMeter != null) PerformanceMeter.HidePerformanceMeter(sFcrHired, false);
            if (sFcrJob != null) sFcrJob.SetShowStage(null);
            if (sFcrHeld && sFcrStage != null && !sFcrStage.HasBeenDestroyed) { FcrSet(sFcrStage, typeof(ShowStage), "mPerformingSim", null); sFcrStage.TrickToPerformForReward = PerformanceTricks.Invalid; }
            if (sFcrSims[0] != null && !sFcrSims[0].HasBeenDestroyed && !sFcrSims[0].SimDescription.Child) sFcrSims[0].InteractionQueue.CancelAllInteractions();
            TstgBack();
            FcrFire();
            foreach (GameObject g in sFcrMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFcrMade.Clear();
            sFcrSims[0] = null; sFcrJob = null; sFcrStage = null; sFcrGuitar = null; sFcrWhat = null; sFcrBug = false; sFcrHeld = false;
            sFcrSet = false; sFcrBase = null;
        }
    }
}
