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
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Lighting;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Objects.PerformanceObjects;

namespace Ts3Agent
{
    // Forced repros for docs/8604 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Stage, jukebox, DJ booth and stage light are the ones the repro buys for the home lot; the lamp is put back in undo.
    public static partial class Handlers
    {
        static void RegisterForceStageState()
        {
            Dispatcher.Register("stageabort_force", delegate (Args a) { return FstRun(a, 0); });
            Dispatcher.Register("djshowmusic_force", delegate (Args a) { return FstRun(a, 1); });
            Dispatcher.Register("stagelightrandom_force", delegate (Args a) { return FstRun(a, 2); });
            Dispatcher.Register("stagelayoutedit_force", delegate (Args a) { return FstRun(a, 3); });
            Dispatcher.Register("stageindoorroute_force", delegate (Args a) { return FstRun(a, 4); });
            Dispatcher.Register("stagepropsback_force", delegate (Args a) { return FstRun(a, 5); });
            Dispatcher.Register("houselights_force", delegate (Args a) { return FstRun(a, 6); });
        }

        static readonly string[] kFstSwitch = { "stageabort", "djshowmusic", "stagelightrandom", "stagelayoutedit", "stageindoorroute", "stagepropsback", "houselights" };
        static readonly int[] kFstWould = { 73120, 73123, 73126, 73129, 73132, 73135, 73138 };
        const BindingFlags kFstAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFstBase1750;
        static bool sFstSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FstPick(params Sim[] not)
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
        static T FstObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFstMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFstMade = new List<GameObject>();
        delegate void FstVoidFn();
        static object FstGet(object o, Type t, string f) { return t.GetField(f, kFstAll).GetValue(o); }
        static void FstSet(object o, Type t, string f, object v) { t.GetField(f, kFstAll).SetValue(o, v); }
        static Delegate FstFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFstAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FstMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFstAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this show career for the test; undo ends it.
        static Sim sFstHired;
        static Sim FstPerf(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.OccupationAsPerformanceCareer == null) throw new McpException("the game refused the show career");
            sFstHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FstFire()
        {
            Sim s = sFstHired;
            sFstHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // The prop of this class that the career gives its performers.
        static T FstProp<T>(Sims3.Gameplay.Careers.Occupation job) where T : GameObject
        {
            for (int i = 1; i <= job.HighestLevel; i++)
            {
                Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData d = job.GetLevelStaticData(i) as Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData;
                if (d == null || d.Rewards == null) continue;
                foreach (Sims3.Gameplay.Careers.XpBasedCareerReward w in d.Rewards)
                {
                    Type wt = typeof(Sims3.Gameplay.Careers.XpBasedCareerReward);  // its fields are internal
                    string v = (string)FstGet(w, wt, "Value"), kind = FstGet(w, wt, "Token").ToString();
                    if (v == null || kind != "Object" && kind != "SimObject") continue;
                    string[] n = v.Split('/');
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n[0], n.Length > 1 ? (ProductVersion)Enum.Parse(typeof(ProductVersion), n[1], true) : ProductVersion.BaseGame) as GameObject;
                    T t = g as T;
                    if (t != null) { sFstMade.Add(t); return t; }
                    if (g != null) g.Destroy();
                }
            }
            throw new McpException("the career has no prop of class " + typeof(T).Name);
        }
        // Runs a public static method of ts3fixes (the pass that a world load starts).
        static void FstOurs(string method)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(method, BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) { m.Invoke(null, null); return; }
            }
            throw new McpException("ts3fixes has no " + method);
        }
        static readonly Sim[] sFstSims = new Sim[1];
        static ShowStage sFstStage;
        static Sims3.Gameplay.Objects.Misc.FrontStageKit sFstKit;
        static Jukebox sFstBox;
        static DJTurntable sFstDj;
        static StageLightObject sFstLight;
        static LightGameObject sFstLamp;
        static bool sFstBug, sFstHeld, sFstLampOn, sFstLampOwn;
        static string sFstWhat;

        static void FstStage()
        {
            foreach (ShowStage t in Sims3.Gameplay.Queries.GetObjects<ShowStage>()) if (t.InWorld && !t.InUse && !t.ShowInProgress && !t.InSimFest && t.LotCurrent == Household.ActiveHousehold.LotHome) { sFstStage = t; return; }
            throw new McpException("no free show stage on the home lot (the repro's buy_object step buys one)");
        }

        static object FstRun(Args a, int part)
        {
            RequireLive();
            string sw = kFstSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FstUndo(); sFstSet = true; FstSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFstSet; FstUndo(); return r; }
            if (!sFstSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 73140) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFstBase1750 = (int[])c.Clone(); FstTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFstBase1750 == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFstWould[part];
            int would = c[ws] - sFstBase1750[ws], fixd = c[ws + 1] - sFstBase1750[ws + 1], err = c[ws + 2] - sFstBase1750[ws + 2];
            bool bug;
            string detail = FstRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FstSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFstSwitch[part];
            switch (sw)
            {
                case "stageabort":
                {
                    FstStage();
                    Sim s = FstPerf(OccupationNames.SingerCareer, 1);
                    sFstKit = FstProp<Sims3.Gameplay.Objects.Misc.FrontStageKit>(s.Occupation);
                    sFstStage.RegisterShowSlave(sFstKit);
                    FstSet(sFstStage, typeof(ShowStage), "mPerformingSim", sFstHired);
                    sFstHeld = true;
                    break;
                }
                case "djshowmusic":
                {
                    FstStage();
                    foreach (Jukebox j in sFstStage.LotCurrent.GetObjects<Jukebox>()) { sFstBox = j; break; }
                    foreach (DJTurntable d in sFstStage.LotCurrent.GetObjects<DJTurntable>()) { sFstDj = d; break; }
                    if (sFstBox == null || sFstDj == null) throw new McpException("djshowmusic_force: no jukebox or DJ booth on the lot of the stage (the repro buys them)");
                    sFstSims[0] = FstPick();
                    break;
                }
                case "stagelightrandom":
                {
                    foreach (StageLightObject l in Sims3.Gameplay.Queries.GetObjects<StageLightObject>()) if (l.InWorld) { sFstLight = l; break; }
                    if (sFstLight == null) throw new McpException("stagelightrandom_force: no stage light (the repro's buy_object step buys one)");
                    break;
                }
                case "stagelayoutedit":
                {
                    FstStage();
                    break;
                }
                case "stagepropsback":
                {
                    FstStage();
                    break;
                }
                case "houselights":
                {
                    FstStage();
                    foreach (LightGameObject l in sFstStage.LotCurrent.GetObjects<LightGameObject>()) if (!(l is LightInvisible)) { sFstLamp = l; break; }
                    if (sFstLamp == null) throw new McpException("houselights_force: no lamp on the lot of the stage");
                    sFstLampOn = sFstLamp.IsLightOn(); sFstLampOwn = sFstLamp.CurrentlyBeingControlled();
                    break;
                }
            }
        }

        static void FstTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFstSwitch[part];
            switch (sw)
            {
                case "stageabort":
                {
                    Type t = typeof(GenericPerformanceObject);
                    sFstKit.ProcessEvent(ShowEventType.kShowStart);
                    sFstStage.PostEvent(ShowEventType.kShowErrorReset);  // EA's reset of a stage in the middle of a show
                    sFstBug = !(bool)FstGet(sFstKit, t, "mCurrentlyPlaceable");
                    sFstWhat = "after a show that was cut off the prop is still locked and its lights are on " + sFstBug;
                    sFstKit.ProcessEvent(ShowEventType.kShowEnd);
                    sFstStage.UnregisterShowSlave(sFstKit);
                    break;
                }
                case "djshowmusic":
                {
                    Sim s = sFstSims[0];
                    sFstStage.SimsWithATurntable[s.SimDescription.SimDescriptionId] = sFstDj;
                    FstSet(sFstStage, typeof(ShowStage), "mPerformingSim", s);
                    sFstHeld = true;
                    sFstBox.TurnOff(false);
                    sFstBox.JukeBoxWasPlaying = true;  // as EA's setup of the stage leaves it
                    sFstStage.PostEvent(ShowEventType.kShowEnd);  // the DJ is done
                    sFstBug = !sFstBox.IsTurnedOn();
                    sFstWhat = "the jukebox that played before the DJ is silent " + sFstBug;
                    sFstBox.JukeBoxWasPlaying = false;
                    sFstBox.TurnOff(false);
                    sFstStage.SimsWithATurntable.Clear();
                    break;
                }
                case "stagelightrandom":
                {
                    sFstLight.RandomColor = true;
                    sFstLight.ProcessEvent(ShowEventType.kShowStart);
                    sFstBug = !sFstLight.RandomColor;
                    sFstLight.ProcessEvent(ShowEventType.kShowEnd);
                    sFstWhat = "a stage light lost Random when the show began " + sFstBug;
                    sFstLight.RandomColor = true;
                    break;
                }
                case "stagelayoutedit":
                {
                    Dictionary<Slot, ObjectWithOrientation> plan = (Dictionary<Slot, ObjectWithOrientation>)FstGet(sFstStage, typeof(ShowStage), "mVenueStageLayout");
                    if (plan.Count != 0) throw new McpException("stagelayoutedit_force: this stage has had a show");
                    GameObject prop = GlobalFunctions.CreateObjectOutOfWorld("BookWritten") as GameObject;
                    Slot place = sFstStage.GetContainmentSlots()[0];
                    ObjectWithOrientation e = new ObjectWithOrientation();
                    e.mGameObject = prop;
                    plan[place] = e;  // the picture of the first show
                    prop.Destroy();  // sold in Build/Buy
                    sFstStage.OnExitBuildBuyMode();
                    sFstBug = plan.ContainsKey(place);
                    sFstWhat = "a prop that was sold is still in the picture of the stage " + sFstBug;
                    plan.Clear();
                    break;
                }
                case "stageindoorroute":
                {
                    throw new McpException("no forced repro: it needs an indoor stage whose show floors cannot be reached by the first route");
                    break;
                }
                case "stagepropsback":
                {
                    Dictionary<Slot, ObjectWithOrientation> plan = (Dictionary<Slot, ObjectWithOrientation>)FstGet(sFstStage, typeof(ShowStage), "mVenueStageLayout");
                    if (plan.Count != 0) throw new McpException("stagepropsback_force: this stage has had a show");
                    GameObject prop = GlobalFunctions.CreateObjectOutOfWorld("BookWritten") as GameObject;
                    if (prop == null || prop.InWorld) throw new McpException("stagepropsback_force: no test prop");
                    sFstMade.Add(prop);
                    ObjectWithOrientation e = new ObjectWithOrientation();
                    e.mGameObject = prop;
                    e.mOrientation = Vector3.UnitZ;
                    plan[sFstStage.GetContainmentSlots()[0]] = e;  // put away for the last show
                    FstOurs("StgBackPass");  // an hour after it
                    sFstBug = prop.Parent != sFstStage;
                    sFstWhat = "an hour after the show the stage is still without its prop " + sFstBug;
                    if (!sFstBug) prop.UnParent();
                    plan.Clear();
                    break;
                }
                case "houselights":
                {
                    sFstLamp.SwitchLight(false, true);  // switched off by the player
                    sFstStage.PostEvent(ShowEventType.kShowStart);
                    sFstLamp.SwitchLight(true, false);  // EA's step for every lamp of the lot at the end of a show
                    sFstStage.PostEvent(ShowEventType.kShowCleanup);
                    sFstBug = sFstLamp.IsLightOn();
                    sFstWhat = "a lamp the player had switched off is lit after the show " + sFstBug;
                    break;
                }
            }
        }

        static string FstRead(int part, out bool bug)
        {
            bug = sFstBug;
            return sFstWhat;
        }

        static void FstUndo()
        {
            if (sFstHeld && sFstStage != null && !sFstStage.HasBeenDestroyed) FstSet(sFstStage, typeof(ShowStage), "mPerformingSim", null);
            if (sFstLamp != null && !sFstLamp.HasBeenDestroyed) sFstLamp.SwitchLight(sFstLampOn, sFstLampOwn);
            FstFire();
            foreach (GameObject g in sFstMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFstMade.Clear();
            sFstSims[0] = null; sFstStage = null; sFstKit = null; sFstBox = null; sFstDj = null; sFstLight = null; sFstLamp = null; sFstWhat = null; sFstBug = false; sFstHeld = false;
            sFstSet = false; sFstBase1750 = null;
        }
    }
}
