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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/8900 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sims are NPCs, the objects are made for the test. stallleader has no step: it needs a horse that is led by a Sim.
    public static partial class Handlers
    {
        // Runs the test's step as an order of the Sim. EA's Sim.LoopIdle throws in any task but the Sim's own.
        public class FpfOwn : Interaction<Sim, Sim>
        {
            public class Definition : InteractionDefinition<Sim, Sim, FpfOwn>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Wait (test)"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            internal FpfVoidFn mStep;
            protected override bool Run()
            {
                sFpfInStep = true;
                try { mStep(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFpfBug = false; sFpfWhat = "the step failed: " + e.GetType().Name + " " + e.Message; }
                sFpfInStep = false;
                return true;
            }
        }
        static bool sFpfInStep;

        static void FpfInOwnTask(Sim s, FpfVoidFn step)
        {
            FpfOwn i = (FpfOwn)FpfOwn.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            i.mStep = step;
            sFpfInStep = false;
            if (!s.InteractionQueue.Add(i)) throw new McpException("setup: the Sim refused the test order");
        }

        static void RegisterForcePetSmallFixes()
        {
            Dispatcher.Register("petbedghost_force", delegate (Args a) { return FpfRun(a, 0); });
            Dispatcher.Register("lookatsback_force", delegate (Args a) { return FpfRun(a, 1); });
            Dispatcher.Register("arkbuilder_force", delegate (Args a) { return FpfRun(a, 2); });
            Dispatcher.Register("minorpetwait_force", delegate (Args a) { return FpfRun(a, 3); });
            Dispatcher.Register("stallgateportal_force", delegate (Args a) { return FpfRun(a, 4); });
            Dispatcher.Register("stallleader_force", delegate (Args a) { return FpfRun(a, 5); });
            Dispatcher.Register("raceplaceshown_force", delegate (Args a) { return FpfRun(a, 6); });
            Dispatcher.Register("junglegymfull_force", delegate (Args a) { return FpfRun(a, 7); });
            Dispatcher.Register("jumpfootprint_force", delegate (Args a) { return FpfRun(a, 8); });
            Dispatcher.Register("exhibitionlate_force", delegate (Args a) { return FpfRun(a, 9); });
        }

        static readonly string[] kFpfSwitch = { "petbedghost", "lookatsback", "arkbuilder", "minorpetwait", "stallgateportal", "stallleader", "raceplaceshown", "junglegymfull", "jumpfootprint", "exhibitionlate" };
        static readonly int[] kFpfWould = { 76000, 76003, 76006, 76009, 76012, 76015, 76018, 76021, 76024, 76027 };
        const BindingFlags kFpfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpfBase;
        static bool sFpfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpfPick(params Sim[] not)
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
        static T FpfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFpfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFpfMade = new List<GameObject>();
        internal delegate void FpfVoidFn();
        static object FpfGet(object o, Type t, string f) { return t.GetField(f, kFpfAll).GetValue(o); }
        static void FpfSet(object o, Type t, string f, object v) { t.GetField(f, kFpfAll).SetValue(o, v); }
        // By the parameters of the delegate: a Definition has a second, inherited Test with other ones, and calling that one ends the game.
        static Delegate FpfFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] p = d.GetMethod("Invoke").GetParameters();
            Type[] want = new Type[p.Length];
            for (int i = 0; i < p.Length; i++) want[i] = p[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kFpfAll | BindingFlags.DeclaredOnly, null, want, null);
            if (f == null) f = t.GetMethod(m, kFpfAll, null, want, null);
            if (f == null) throw new McpException("setup: method not found: " + t.FullName + "." + m);
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }
        static InteractionInstance FpfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFpfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // An object with this script class and another object's model: enough for rules that need no model.
        static T FpfCls<T>() where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(T).FullName, null) as T;
            if (t == null) throw new McpException("no object of class " + typeof(T).Name);
            sFpfMade.Add(t);
            return t;
        }

        // A small pet that is not a bird, caught before, outside a tank.
        static MinorPet FpfPet()
        {
            foreach (KeyValuePair<MinorPetSpecies, MinorPetData> d in MinorPet.sData)
                if (d.Value.MinorPetType != MinorPetTypes.BirdLarge && d.Value.MinorPetType != MinorPetTypes.BirdSmall)
                {
                    MinorPet p = MinorPet.Make(d.Key, true, false) as MinorPet;
                    if (p != null) { sFpfMade.Add(p); return p; }
                }
            throw new McpException("no small pets (Pets is not installed)");
        }

        static ListenerAction FpfHeard(Event e) { sFpfHeard++; return ListenerAction.Keep; }
        static ListenerAction FpfCaught(Event e) { sFpfCaught = true; return ListenerAction.Keep; }
        static EventListener sFpfCatch;
        static bool sFpfCaught;

        static readonly Sim[] sFpfSims = new Sim[2];
        static PetBed sFpfBed;
        static MinorPet sFpfPet;
        static BoxStall sFpfStall;
        static HorseJump sFpfJump;
        static EventListener sFpfListener;
        static int sFpfHeard;
        static bool sFpfBug;
        static string sFpfWhat;
        delegate float FpfScoreFn(Sim actor, InteractionObjectPair pair);
        delegate bool FpfCarryFn(bool fromInventory);
        delegate bool FpfOutFn(Sim actor, InteractionInstance i);
        delegate int FpfPlaceFn(CompetitionType type, CompetitionLevel level);
        delegate bool FpfTestFn(Sim a, CatJungleGym target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate void FpfLoopFn(StateMachineClient smc, InteractionInstance.LoopData data);

        static object FpfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpfUndo(); sFpfSet = true; FpfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpfSet; FpfUndo(); return r; }
            if (!sFpfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 76029) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpfBase = (int[])c.Clone(); FpfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpfWould[part];
            int would = c[ws] - sFpfBase[ws], fixd = c[ws + 1] - sFpfBase[ws + 1], err = c[ws + 2] - sFpfBase[ws + 2];
            bool bug;
            string detail = FpfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpfSwitch[part];
            switch (sw)
            {
                case "petbedghost":
                {
                    sFpfSims[0] = FpfPick(); sFpfSims[1] = FpfPick(sFpfSims[0]);
                    sFpfBed = FpfCls<PetBed>();
                    break;
                }
                case "lookatsback":
                {
                    sFpfSims[0] = FpfPick();
                    break;
                }
                case "arkbuilder":
                {
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h.IsActive || h.IsSpecialHousehold) continue;
                        List<Sim> two = new List<Sim>();
                        foreach (Sim s in h.Sims) if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.InWorld && s.Service == null && !s.IsSleeping && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.Parent == null) two.Add(s);
                        if (two.Count < 2) continue;
                        if (sFpfPet == null) sFpfPet = FpfPet();
                        foreach (Sim s in two)
                        {
                            Vector3 at = s.Position, to = Vector3.UnitZ;
                            if (!(s.Posture is Sim.StandingPosture) || s.LotCurrent.IsWorldLot || !GlobalFunctions.FindGoodLocationNearby(sFpfPet, ref at, ref to)) continue;
                            Route way = s.CreateRoute();
                            float[] near = sFpfPet.MinorPetTuning.CaptureRouteRange;
                            if (!way.PlanToPointRadialRange(at, near[0], near[1], RouteDistancePreference.PreferNearestToRouteOrigin, RouteOrientationPreference.NoPreference, 0UL, null).Succeeded()) continue;
                            sFpfPet.SetPosition(at); sFpfPet.AddToWorld();  // it has run away, so the catch is certain
                            // just now, as EA's own escape notes it: without a time EA takes it for gone for days and removes it at its next look
                            foreach (string at2 in new string[] { "mTimeEscaped", "mLastEscapeMovement" }) typeof(MinorPet).GetField(at2, kFpfAll).SetValue(sFpfPet, SimClock.CurrentTime());
                            sFpfSims[0] = s; sFpfSims[1] = s == two[0] ? two[1] : two[0];
                            break;
                        }
                        if (sFpfSims[1] != null) break;
                    }
                    if (sFpfSims[1] == null) throw new McpException("arkbuilder_force: no other household with two adults in town, one of them standing where he can walk to a pet");
                    sFpfSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "minorpetwait":
                {
                    sFpfSims[0] = FpfPick();
                    sFpfPet = FpfPet();
                    break;
                }
                case "stallgateportal":
                {
                    sFpfSims[0] = FpfPick();
                    sFpfStall = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98A9B3, 0x319E4F1D, 0x48000000)) as BoxStall;  // out of the world, so no way leads to its gate
                    if (sFpfStall == null) throw new McpException("no box stall (Pets is not installed)");
                    sFpfMade.Add(sFpfStall);
                    break;
                }
                case "junglegymfull":
                {
                    sFpfSims[0] = FpfPick();
                    break;
                }
                case "jumpfootprint":
                {
                    sFpfSims[0] = FpfPick();
                    foreach (HorseJump j in Sims3.Gameplay.Queries.GetObjects<HorseJump>()) if (!j.IsCavaletti && !j.InUse) { sFpfJump = j; break; }
                    if (sFpfJump == null) sFpfJump = FpfCls<WallJump>();  // has no footprint of its own: then only the counters tell
                    break;
                }
                case "exhibitionlate":
                {
                    sFpfSims[0] = FpfPick(); sFpfSims[1] = FpfPick(sFpfSims[0]);
                    break;
                }
            }
        }

        static void FpfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpfSwitch[part];
            switch (sw)
            {
                case "petbedghost":
                {
                    PetBed b = sFpfBed;
                    b.SetActor(sFpfSims[0]);  // he sleeps in the bed
                    FpfScoreFn score = (FpfScoreFn)Delegate.CreateDelegate(typeof(FpfScoreFn), typeof(PetBed).GetMethod("PetBedSnuggleScoringFunction", kFpfAll));  // bind-ok: a static EA method
                    score(sFpfSims[1], new InteractionObjectPair(PetBed.LieDownPet.Singleton, b));  // the other one only thinks about it
                    b.ClearActor(sFpfSims[0]);  // and he gets up
                    sFpfBug = b.IsActor(sFpfSims[1]);
                    sFpfWhat = "after the sleeper has left, the bed is booked for the one who only thought about it " + sFpfBug;
                    break;
                }
                case "lookatsback":
                {
                    Sim s = sFpfSims[0];
                    float edge = (float)FpfGet(null, typeof(SimTemperature), "kTemperatureThresholdToRemoveFrozenSolid"), was = s.Motives.GetValue(CommodityKind.Temperature);
                    s.LookAtManager.EnableLookAts();
                    s.Motives.SetValue(CommodityKind.Temperature, edge - 1f);
                    InteractionInstance i = FpfMake(typeof(SimTemperature).GetNestedType("FreezeSolid", kFpfAll), s, s);
                    s.InteractionQueue.Add(i);
                    sFpfWhat = "the NPC did not freeze";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 600 && !i.StandardEntryCalled; n++) Simulator.Sleep(10u);
                        bool froze = i.StandardEntryCalled;
                        s.Motives.SetValue(CommodityKind.Temperature, was > edge ? was : 0f);  // and thaws at once
                        for (int n = 0; n < 600 && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
                        if (!froze) return;
                        sFpfBug = !s.LookAtManager.IsEnabled;
                        sFpfWhat = "after freezing solid and thawing the NPC looks around " + s.LookAtManager.IsEnabled;
                    }));
                    break;
                }
                case "arkbuilder":
                {
                    Sim s = sFpfSims[0];
                    sFpfHeard = 0;
                    sFpfCaught = false;
                    if (sFpfPet.HasBeenDestroyed) throw new McpException("setup: the game has taken the pet away again");
                    sFpfListener = EventTracker.AddListener(EventTypeId.kArkBuilder, FpfHeard, sFpfSims[1]);
                    // his pocket can't tell: the game may throw away what a Sim nobody plays is given
                    sFpfCatch = EventTracker.AddListener(EventTypeId.kCaughtMinorPet, FpfCaught, s);
                    InteractionInstance i = FpfMake(typeof(MinorPet).GetNestedType("Capture", kFpfAll), sFpfPet, s);
                    if (!s.InteractionQueue.Add(i)) throw new McpException("setup: the catch did not go into the queue");
                    sFpfWhat = "the catch has not begun";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 1200 && !i.StandardEntryCalled && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
                        if (!i.StandardEntryCalled) { sFpfWhat = "the NPC did not reach the pet (exit reason " + s.ExitReason + ", pet gone " + sFpfPet.HasBeenDestroyed + ", order still waiting " + s.InteractionQueue.HasInteraction(i) + ", current order " + (s.CurrentInteraction == null ? "none" : s.CurrentInteraction.GetType().Name) + ")"; return; }
                        for (int n = 0; n < 900 && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
                        bool caught = sFpfCaught;
                        sFpfBug = caught && sFpfHeard == 0;
                        sFpfWhat = "one Sim caught a small pet " + caught + ", the other one of the household heard of it " + sFpfHeard + " times";
                    }));
                    break;
                }
                case "minorpetwait":
                {
                    Sim s = sFpfSims[0];
                    InteractionInstance i = FpfMake(typeof(MinorPet.Carry), sFpfPet, s);
                    FpfCarryFn carry = (FpfCarryFn)FpfFn(typeof(FpfCarryFn), i, typeof(MinorPet.Carry), "RunCommon");
                    sFpfPet.Destroy();  // it answers no more
                    sFpfWhat = "the wait has not begun";
                    FpfInOwnTask(s, delegate
                    {
                        sFpfBug = true;
                        sFpfWhat = "a cancelled Carry came to its end False";
                        s.AddExitReason(ExitReason.UserCanceled);
                        carry(false);
                        s.ClearExitReasons();
                        sFpfBug = false;
                        sFpfWhat = "a cancelled Carry came to its end True";
                    });
                    break;
                }
                case "stallgateportal":
                {
                    Sim s = sFpfSims[0];
                    BoxStall b = sFpfStall;
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    s.Posture = (Posture)Activator.CreateInstance(typeof(BoxStall).GetNestedType("InBoxStallPosture", kFpfAll), new object[] { s, b, null });
                    InteractionInstance i = FpfMake(typeof(BoxStall).GetNestedType("Exit", kFpfAll), b, s);
                    FpfOutFn way = (FpfOutFn)FpfFn(typeof(FpfOutFn), b, typeof(BoxStall), "RouteOut");
                    sFpfWhat = "the way out has not ended";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        int was = c[76013];
                        bool ok = way(s, i);
                        s.Posture = s.Standing;
                        sFpfBug = !ok && c[76013] == was;  // the route planner does not tell which ways it holds
                        sFpfWhat = "the way out of the stall worked " + ok + ", the way through its gate was closed again " + !sFpfBug;
                    }));
                    break;
                }
                case "raceplaceshown":
                {
                    Type t = typeof(EquestrianCenter.EnterEquestrianCompetition);
                    object race = Activator.CreateInstance(t, true);
                    FpfPlaceFn place = (FpfPlaceFn)FpfFn(typeof(FpfPlaceFn), race, t, "GetCurrentPosition");
                    sFpfWhat = "no score where the wrong count changes the place";
                    for (int score = 1; score < 3000; score++)
                    {
                        FpfSet(race, t, "mCurrentScore", score);
                        FpfSet(race, t, "mCompetitionLegsCounter", 1);  // EA's sum for one leg
                        int right = place(CompetitionType.Racing, CompetitionLevel.Beginner);
                        FpfSet(race, t, "mCurrentScore", score / 2);
                        int half = place(CompetitionType.Racing, CompetitionLevel.Beginner);
                        if (right == half) continue;
                        FpfSet(race, t, "mCurrentScore", score);
                        FpfSet(race, t, "mCompetitionLegsCounter", 2);  // as EA has it after the first leg
                        int got = place(CompetitionType.Racing, CompetitionLevel.Beginner);
                        sFpfBug = got != right;
                        sFpfWhat = "after one leg the horse is in place " + right + ", the panel shows place " + got;
                        break;
                    }
                    break;
                }
                case "junglegymfull":
                {
                    Type d = typeof(CatJungleGym).GetNestedType("PlayIn", kFpfAll).GetNestedType("Definition", kFpfAll);
                    CatJungleGym g = FpfCls<CatJungleGym>();
                    FpfTestFn test = (FpfTestFn)FpfFn(typeof(FpfTestFn), Activator.CreateInstance(d, true), d, "Test");
                    int max = (int)FpfGet(null, typeof(CatJungleGym), "kMaxNumCats");
                    GreyedOutTooltipCallback tip = null;
                    bool may;
                    try
                    {
                        FpfSet(null, typeof(CatJungleGym), "kMaxNumCats", 0);  // full, for the length of this question
                        may = test(sFpfSims[0], g, false, ref tip);
                    }
                    finally { FpfSet(null, typeof(CatJungleGym), "kMaxNumCats", max); }
                    sFpfBug = may && tip != null;
                    sFpfWhat = "a full jungle gym says that there is no room " + (tip != null) + " and may be used " + may;
                    break;
                }
                case "jumpfootprint":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int was = c[76025];
                    InteractionInstance i = FpfMake(typeof(HorseJump).GetNestedType("KickDown", kFpfAll), sFpfJump, sFpfSims[0]);
                    i.Cleanup();  // the order is cancelled before it began
                    bool shut = sFpfJump.IsFootprintEnabled(ResourceUtils.HashString32("horsesJumpObstacle_ftp_pathingShape"));
                    sFpfBug = shut || c[76025] == was;
                    sFpfWhat = "after a cancelled Kick Down the way over the jump is closed " + sFpfBug;
                    uint shape = ResourceUtils.HashString32("horsesJumpObstacle_ftp_pathingShape");
                    Sim rider = FpfPick(sFpfSims[0]);
                    bool closed = false, kept = true;
                    sFpfJump.AddToUseList(rider);  // what EA does to every jump of the row a horse goes over
                    try
                    {
                        sFpfJump.EnableFootprint(shape);
                        closed = sFpfJump.IsFootprintEnabled(shape);
                        FpfMake(typeof(HorseJump).GetNestedType("KickDown", kFpfAll), sFpfJump, sFpfSims[0]).Cleanup();
                        kept = sFpfJump.IsFootprintEnabled(shape);
                    }
                    finally { sFpfJump.RemoveFromUseList(rider); sFpfJump.DisableFootprint(shape); }
                    if (closed && !kept) throw new McpException("jumpfootprint_force: a waiting Kick Down that was cancelled opened a jump of a row a horse goes over");
                    sFpfWhat += closed ? ", a jump in use stays closed True" : ", a jump in use: NOT tested (this one has no footprint)";
                    break;
                }
                case "exhibitionlate":
                {
                    Type w = typeof(Sim).GetNestedType("WatchExhibition", kFpfAll);
                    InteractionInstance show = FpfMake(typeof(Sim).GetNestedType("TrickExhibition", kFpfAll), sFpfSims[1], sFpfSims[1]), i = FpfMake(w, sFpfSims[1], sFpfSims[0]);
                    FpfSet(i, w, "mExhibitionInteraction", show);  // he has arrived when the show was over
                    FpfLoopFn loop = (FpfLoopFn)FpfFn(typeof(FpfLoopFn), i, w, "WatchLoop");
                    sFpfWhat = "the watcher has not looked";
                    FpfInOwnTask(sFpfSims[0], delegate
                    {
                        loop(null, default(InteractionInstance.LoopData));
                        sFpfSims[0].ClearExitReasons();
                        bool ends = (bool)FpfGet(i, w, "mTrickExhibitionFinished");
                        sFpfBug = !ends;
                        sFpfWhat = "a watcher who came after the end stops watching " + ends;
                    });
                    break;
                }
            }
        }

        static string FpfRead(int part, out bool bug)
        {
            bug = sFpfBug;
            return sFpfWhat;
        }

        static void FpfUndo()
        {
            if (sFpfInStep && sFpfSims[0] != null && !sFpfSims[0].HasBeenDestroyed) sFpfSims[0].SetObjectToReset();  // EA's wait has no other end
            sFpfInStep = false;
            if (sFpfCatch != null) { EventTracker.RemoveListener(sFpfCatch); sFpfCatch = null; }
            if (sFpfListener != null) EventTracker.RemoveListener(sFpfListener);
            sFpfListener = null;
            foreach (Sim s in sFpfSims)
                if (s != null && !s.HasBeenDestroyed)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    s.ClearExitReasons();
                    s.LookAtManager.EnableLookAts();
                }
            foreach (GameObject o in sFpfMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFpfMade.Clear();
            sFpfSims[0] = null; sFpfSims[1] = null;
            sFpfBed = null; sFpfPet = null; sFpfStall = null; sFpfJump = null; sFpfWhat = null; sFpfBug = false;
            sFpfSet = false; sFpfBase = null;
        }
    }
}
