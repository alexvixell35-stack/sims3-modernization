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
using Sims3.Gameplay.Objects.Misc;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/8600 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs without a job who take a show career for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceShowProps()
        {
            Dispatcher.Register("ringfirecancel_force", delegate (Args a) { return FspRun(a, 0); });
            Dispatcher.Register("ageswapyield_force", delegate (Args a) { return FspRun(a, 1); });
            Dispatcher.Register("stagekitlights_force", delegate (Args a) { return FspRun(a, 2); });
            Dispatcher.Register("boxwoohoostuck_force", delegate (Args a) { return FspRun(a, 3); });
            Dispatcher.Register("hiredsingerkit_force", delegate (Args a) { return FspRun(a, 4); });
        }

        static readonly string[] kFspSwitch = { "ringfirecancel", "ageswapyield", "stagekitlights", "boxwoohoostuck", "hiredsingerkit" };
        static readonly int[] kFspWould = { 73000, 73003, 73006, 73009, 73012 };
        const BindingFlags kFspAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFspBase;
        static bool sFspSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FspPick(params Sim[] not)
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
        static T FspObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFspMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFspMade = new List<GameObject>();
        delegate void FspVoidFn();
        static object FspGet(object o, Type t, string f) { return t.GetField(f, kFspAll).GetValue(o); }
        static void FspSet(object o, Type t, string f, object v) { t.GetField(f, kFspAll).SetValue(o, v); }
        static Delegate FspFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFspAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FspMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFspAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this show career for the test; undo ends it.
        static Sim sFspHired;
        static Sim FspPerf(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.OccupationAsPerformanceCareer == null) throw new McpException("the game refused the show career");
            sFspHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FspFire()
        {
            Sim s = sFspHired;
            sFspHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // The prop of this class that the career gives its performers.
        static T FspProp<T>(Sims3.Gameplay.Careers.Occupation job) where T : GameObject
        {
            for (int i = 1; i <= job.HighestLevel; i++)
            {
                Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData d = job.GetLevelStaticData(i) as Sims3.Gameplay.Careers.XpBasedCareerLevelStaticData;
                if (d == null || d.Rewards == null) continue;
                foreach (Sims3.Gameplay.Careers.XpBasedCareerReward w in d.Rewards)
                {
                    Type wt = typeof(Sims3.Gameplay.Careers.XpBasedCareerReward);  // its fields are internal
                    string v = (string)FspGet(w, wt, "Value"), kind = FspGet(w, wt, "Token").ToString();
                    if (v == null || kind != "Object" && kind != "SimObject") continue;
                    string[] n = v.Split('/');
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n[0], n.Length > 1 ? (ProductVersion)Enum.Parse(typeof(ProductVersion), n[1], true) : ProductVersion.BaseGame) as GameObject;
                    T t = g as T;
                    if (t != null) { sFspMade.Add(t); return t; }
                    if (g != null) g.Destroy();
                }
            }
            throw new McpException("the career has no prop of class " + typeof(T).Name);
        }
        static readonly Sim[] sFspSims = new Sim[1];
        static GiantRingOfFire sFspRing;
        static FrontStageKit sFspKit;
        static BoxOfMystery sFspBox;
        static bool sFspBug;
        static string sFspWhat;
        delegate void FspPartFn(StateMachineClient smc, IEvent evt);

        static object FspRun(Args a, int part)
        {
            RequireLive();
            string sw = kFspSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FspUndo(); sFspSet = true; FspSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFspSet; FspUndo(); return r; }
            if (!sFspSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 73014) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFspBase = (int[])c.Clone(); FspTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFspBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFspWould[part];
            int would = c[ws] - sFspBase[ws], fixd = c[ws + 1] - sFspBase[ws + 1], err = c[ws + 2] - sFspBase[ws + 2];
            bool bug;
            string detail = FspRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FspSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFspSwitch[part];
            switch (sw)
            {
                case "ringfirecancel":
                {
                    Sim s = FspPerf(OccupationNames.PerformanceArtistCareer, 8);
                    sFspRing = FspProp<GiantRingOfFire>(s.Occupation);
                    sFspRing.SimOwner = s.SimDescription;
                    Vector3 pos = s.Position, fwd = s.ForwardVector;
                    if (!GlobalFunctions.FindGoodLocationNearby(sFspRing, ref pos, ref fwd)) throw new McpException("ringfirecancel_force: no place for the ring near the Sim");
                    sFspRing.SetPosition(pos); sFspRing.SetForward(fwd); sFspRing.AddToWorld();
                    s.BuffManager.RemoveElement(BuffNames.Embarrassed);
                    s.BuffManager.RemoveElement(BuffNames.BornToDoThis);  // with it EA's loop would stop the game
                    break;
                }
                case "stagekitlights":
                {
                    Sim s = FspPerf(OccupationNames.SingerCareer, 1);
                    sFspKit = FspProp<FrontStageKit>(s.Occupation);
                    break;
                }
                case "boxwoohoostuck":
                {
                    Sim s = FspPerf(OccupationNames.MagicianCareer, 1);
                    sFspBox = FspProp<BoxOfMystery>(s.Occupation);
                    break;
                }
                case "hiredsingerkit":
                {
                    Sim s = FspPerf(OccupationNames.SingerCareer, 1);
                    sFspKit = FspProp<FrontStageKit>(s.Occupation);
                    FspFire();
                    if (Sims3.Gameplay.Services.Singer.Instance == null) throw new McpException("hiredsingerkit_force: no singer service in this world");
                    sFspSims[0] = FspPick();
                    if (sFspSims[0].Occupation is SingerCareer) throw new McpException("hiredsingerkit_force: the Sim is a singer by trade");
                    break;
                }
            }
        }

        static void FspTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFspSwitch[part];
            switch (sw)
            {
                case "ringfirecancel":
                {
                    Sim s = sFspHired;
                    InteractionInstance i = new GiantRingOfFire.PerformOn.Definition(PerformanceTricks.GiantRingOfFireTrick1).CreateInstance(sFspRing, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (!s.InteractionQueue.AddNext(i)) throw new McpException("ringfirecancel_force: the trick was not queued");
                    sFspWhat = "the trick did not begin";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 4000 && !i.StandardEntryCalled; n++) Simulator.Sleep(1u);
                        if (!i.StandardEntryCalled) return;
                        Simulator.Sleep((uint)Sims3.Gameplay.Utilities.SimClock.ConvertToTicks(12f, Sims3.Gameplay.Utilities.TimeUnit.Minutes) / 2u);  // into the loop
                        s.AddExitReason(ExitReason.UserCanceled);
                        for (int n = 0; n < 4000 && !i.StandardExitCalled; n++) Simulator.Sleep(1u);
                        sFspBug = s.BuffManager.HasElement(BuffNames.Embarrassed);
                        sFspWhat = "the trick was cancelled, forced failure " + sFspBug;
                    }));
                    break;
                }
                case "ageswapyield":
                {
                    throw new McpException("no forced repro: with the switch off this stops the game");
                    break;
                }
                case "stagekitlights":
                {
                    FieldInfo f = typeof(FrontStageKit).GetField("mVfxLightCone", kFspAll);
                    sFspKit.StartSpotLightFX("ep6KitStageLightStatic_main");  // the show starts
                    VisualEffect first = ((VisualEffect[])f.GetValue(sFspKit))[0];
                    if (first == null) throw new McpException("stagekitlights_force: no light effect");
                    sFspKit.StartSpotLightFX("ep6KitStageLightAnim_main");  // the first song
                    FieldInfo gone = first.GetType().GetField("mDisposed", kFspAll);
                    sFspBug = !(bool)gone.GetValue(first);
                    sFspWhat = "the first lights are still there under the second " + sFspBug;
                    if (sFspBug) { first.Stop(); first.Dispose(); }
                    sFspKit.StopSpotLightFX();
                    break;
                }
                case "boxwoohoostuck":
                {
                    Sim s = sFspHired;
                    InteractionInstance a = BoxOfMystery.WooHooInBoxOfMystery.Singleton.CreateInstance(sFspBox, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    BoxOfMystery.WooHooInBoxOfMystery one = (BoxOfMystery.WooHooInBoxOfMystery)a, two = (BoxOfMystery.WooHooInBoxOfMystery)BoxOfMystery.WooHooInBoxOfMystery.Singleton.CreateInstance(sFspBox, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    one.mLinkedInstance = two;
                    two.mAnimating = true;  // as in the middle of it
                    one.Cleanup();  // the first Sim is reset
                    sFspBug = two.mAnimating;
                    sFspWhat = "the partner still waits for the Sim who was reset " + sFspBug;
                    break;
                }
                case "hiredsingerkit":
                {
                    Sim s = sFspSims[0];
                    Sims3.Gameplay.Services.Singer service = Sims3.Gameplay.Services.Singer.Instance;
                    service.mLastPerformedSegment = PerformanceTricks.Intro;
                    FspSet(service, typeof(Sims3.Gameplay.Services.Singer), "mCurrentSong", SingerSongType.ThreeChordRock);
                    s.SimDescription.Service = service;
                    try
                    {
                        Type t = typeof(SingerCareer.PerformSong);
                        InteractionInstance i = SingerCareer.PerformSong.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        FspSet(i, t, "mSongIndex", SingerSongType.ThreeChordRock);
                        FspSet(i, t, "mFrontStageKit", sFspKit);
                        FspSet(i, t, "mStartTime", Sims3.Gameplay.Utilities.SimClock.CurrentTicks);
                        s.ClearExitReasons();
                        try { ((FspPartFn)FspFn(typeof(FspPartFn), i, t, "AnimationFinishedCallback"))(null, null); }
                        catch (NullReferenceException) { sFspBug = true; }
                    }
                    finally { s.SimDescription.Service = null; }
                    sFspWhat = "the first part of the song ended with a script error " + sFspBug;
                    break;
                }
            }
        }

        static string FspRead(int part, out bool bug)
        {
            bug = sFspBug;
            return sFspWhat;
        }

        static void FspUndo()
        {
            FspFire();
            foreach (GameObject g in sFspMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFspMade.Clear();
            sFspSims[0] = null; sFspRing = null; sFspKit = null; sFspBox = null; sFspWhat = null; sFspBug = false;
            sFspSet = false; sFspBase = null;
        }
    }
}
