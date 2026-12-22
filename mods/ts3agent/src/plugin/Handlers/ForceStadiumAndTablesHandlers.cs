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
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/11702 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The tables and, away from the University world, the stadium are made for the test. Values of EA are changed for the test only.
    public static partial class Handlers
    {
        static void RegisterForceStadiumAndTables()
        {
            Dispatcher.Register("campusgame_force", delegate (Args a) { return FsgRun(a, 0); });
            Dispatcher.Register("campussound_force", delegate (Args a) { return FsgRun(a, 1); });
            Dispatcher.Register("concertopen_force", delegate (Args a) { return FsgRun(a, 2); });
            Dispatcher.Register("juicepongwin_force", delegate (Args a) { return FsgRun(a, 3); });
            Dispatcher.Register("arcadetablefx_force", delegate (Args a) { return FsgRun(a, 4); });
            Dispatcher.Register("arcadetabletime_force", delegate (Args a) { return FsgRun(a, 5); });
            Dispatcher.Register("poolblocked_force", delegate (Args a) { return FsgRun(a, 6); });
            Dispatcher.Register("poolrefused_force", delegate (Args a) { return FsgRun(a, 7); });
        }

        static readonly string[] kFsgSwitch = { "campusgame", "campussound", "concertopen", "juicepongwin", "arcadetablefx", "arcadetabletime", "poolblocked", "poolrefused" };
        static readonly int[] kFsgWould = { 104120, 104123, 104126, 104129, 104132, 104135, 104138, 104141 };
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

        static Sim sFsgSim, sFsgOther;
        static bool sFsgBug, sFsgDone;
        static string sFsgWhat;

        // Runs what may wait on a task of its own and then notes that it is over.
        delegate void FsgWork();
        static void FsgTask(FsgWork work)
        {
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { work(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFsgWhat = "stopped: " + e.GetType().Name + " " + e.Message; }
                sFsgDone = true;
            }));
        }

        static void FsgWaitEnd(Sim s, InteractionInstance i, int max)
        {
            for (int n = 0; n < max && s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
        }

        // An object with this script class and another object's model: enough for rules that need no model.
        static T FsgCls<T>() where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(T).FullName, null) as T;
            if (t == null) throw new McpException("no object of class " + typeof(T).Name);
            sFsgMade.Add(t);
            return t;
        }

        static readonly List<object[]> sFsgWas = new List<object[]>();
        static GameObject sFsgThing;
        delegate bool FsgTestFn(Sim a, Stadium target, bool hasMoney, ref GreyedOutTooltipCallback tip);
        delegate bool FsgOpenFn(float hours24);
        delegate void FsgStateFn(CocktailTableArcadeMachine.ScreenState state, Slot joint);
        delegate void FsgLoopFn(StateMachineClient smc, InteractionInstance.LoopData data);
        delegate bool FsgRunFn();

        // A static value of EA's for the length of the test; put back by undo.
        static void FsgHold(Type t, string name, object v)
        {
            FieldInfo f = t.GetField(name, kFsgAll);
            sFsgWas.Add(new object[] { f, f.GetValue(null) });
            f.SetValue(null, v);
        }

        static Stadium FsgStadium()
        {
            foreach (Stadium s in Sims3.Gameplay.Queries.GetObjects<Stadium>()) return s;
            return FsgCls<Stadium>();
        }

        // Tells the rule that this world is the University; the off arm counts with it.
        static void FsgUniversity(bool on)
        {
            Type t = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (t == null) t = a.GetType("Ts3Fixes.Fixes");
            FieldInfo f = t == null ? null : t.GetField("sGstTest");
            if (f == null) throw new McpException("Ts3Fixes.Fixes.sGstTest not found (ts3fixes not loaded, or an older package)");
            f.SetValue(null, on);
        }

        static Type FsgNest(Type t, string n) { return t.GetNestedType(n, kFsgAll); }

        static object FsgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsgUndo(); sFsgSet = true; FsgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsgSet; FsgUndo(); return r; }
            if (!sFsgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 104143) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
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
                case "campusgame":
                {
                    FsgUniversity(true);
                    sFsgSim = FsgPick();
                    sFsgThing = FsgStadium();
                    break;
                }
                case "campussound":
                {
                    sFsgSim = Household.ActiveHousehold == null || Household.ActiveHousehold.Sims.Count == 0 ? null : Household.ActiveHousehold.Sims[0];
                    if (sFsgSim == null) throw new McpException("campussound_force: no Sim of the player");
                    sFsgThing = FsgCls<Stadium>();
                    break;
                }
                case "concertopen":
                {
                    sFsgThing = FsgCls<Stadium>();
                    break;
                }
                case "juicepongwin":
                {
                    sFsgSim = FsgPick(); sFsgOther = FsgPick(sFsgSim);
                    sFsgThing = FsgCls<PingPongTable>();
                    break;
                }
                case "arcadetablefx":
                {
                    sFsgThing = FsgCls<ArcadeTableRobotsVsMonsters>();
                    break;
                }
                case "arcadetabletime":
                {
                    sFsgSim = FsgPick(); sFsgOther = FsgPick(sFsgSim);
                    sFsgThing = FsgCls<ArcadeTableRobotsVsMonsters>();
                    break;
                }
                case "poolblocked":
                {
                    sFsgSim = FsgPick();
                    sFsgThing = FsgCls<PoolTable>();
                    break;
                }
                case "poolrefused":
                {
                    sFsgSim = FsgPick(); sFsgOther = FsgPick(sFsgSim);
                    sFsgThing = FsgCls<PoolTable>();
                    break;
                }
            }
        }

        static void FsgTrigger(int part, Dictionary<string, object> r)
        {
            sFsgDone = false; sFsgBug = false; sFsgWhat = "the action has not ended";
            string sw = kFsgSwitch[part];
            switch (sw)
            {
                case "campusgame":
                {
                    // today is a day of the campus games only, and the time is an hour in which the doors are open
                    float now = SimClock.HoursPassedOfDay;
                    Type sport = FsgNest(typeof(Stadium), "PlayCollegiateSport");
                    FsgHold(sport, "kDaysToPlayGame", new DaysOfTheWeek[] { SimClock.CurrentDayOfWeek }); FsgHold(sport, "kGameStartTime", now);
                    FsgHold(typeof(ProSports), "kDaysToPlayGame", new DaysOfTheWeek[] { SimClock.DayAfter(SimClock.CurrentDayOfWeek) });
                    FsgTestFn test = (FsgTestFn)Delegate.CreateDelegate(typeof(FsgTestFn), typeof(Stadium.AttendGame).GetMethod("SharedAttendTest", kFsgAll));  // bind-ok: a static EA method
                    GreyedOutTooltipCallback tip = null;
                    bool may = test(sFsgSim, (Stadium)sFsgThing, true, ref tip);
                    sFsgBug = !may;
                    sFsgWhat = "a campus game begins now, \"Attend Game\" is open " + may + (tip == null ? "" : ", grey: " + tip().Replace("\"", ""));
                    break;
                }
                case "campussound":
                {
                    Stadium s = (Stadium)sFsgThing;
                    Type t = FsgNest(typeof(Stadium), "PlayCollegiateSport");
                    InteractionInstance i = FsgMake(t, s, sFsgSim);
                    FsgSet(i, t, "mInteractionName", "test");
                    sFsgSim.InteractionQueue.CancelAllInteractions();
                    FsgTask(delegate
                    {
                        sFsgSim.AddExitReason(ExitReason.UserCanceled);  // the training ends at once
                        ((FsgRunFn)FsgFn(typeof(FsgRunFn), i, t, "InRabbitHole"))();
                        i.Cleanup();
                        sFsgSim.ClearExitReasons();
                        bool noise = FsgGet(s, typeof(Stadium), "mGameSound2") != null;
                        sFsgBug = noise;
                        sFsgWhat = "the last player has left and no game is on, the crowd cheers " + noise;
                    });
                    break;
                }
                case "concertopen":
                {
                    Stadium s = (Stadium)sFsgThing;
                    FsgHold(typeof(ProSports), "kDaysToPlayGame", new DaysOfTheWeek[] { SimClock.DayAfter(SimClock.CurrentDayOfWeek) });
                    FieldInfo show = typeof(Stadium).GetField("mShowType", kFsgAll);
                    show.SetValue(s, Enum.Parse(show.FieldType, "kConcert"));
                    FsgOpenFn open = (FsgOpenFn)FsgFn(typeof(FsgOpenFn), s, typeof(Stadium), "IsOpenAt");
                    bool night = open(4f), evening = open(ShowVenue.EveningShowStartHour + 1f);
                    sFsgBug = night;
                    sFsgWhat = "a day with a concert: open at 4:00 " + night + ", in the evening " + evening;
                    break;
                }
                case "juicepongwin":
                {
                    Type t = FsgNest(typeof(PingPongTable), "PlayJuicePong");
                    int wrong = 0;
                    for (int n = 0; n < 4; n++)
                    {
                        bool host = (n & 1) == 0, hostThrew = (n & 2) == 0;
                        InteractionInstance i = FsgMake(t, sFsgThing, sFsgSim);
                        FsgSet(i, t, "ScoreX", host ? 6 : 3); FsgSet(i, t, "ScoreY", host ? 3 : 6);
                        FsgSet(i, t, "mSwapped", hostThrew);  // EA has changed the places after the last throw
                        i.FinishLinkedInteraction(true);
                        bool xWins = (int)FsgGet(i, t, "ScoreY") >= 6;  // EA's rule for the exit "x wins"
                        if (xWins != (hostThrew ? !host : host)) wrong++;  // x is the guest after a throw of the host
                    }
                    sFsgSim.ClearExitReasons();
                    sFsgBug = wrong > 0;
                    sFsgWhat = "four ends of a game, host or guest wins, host or guest threw last: the wrong one celebrates in " + wrong;
                    break;
                }
                case "arcadetablefx":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int was = c[104133];
                    CocktailTableArcadeMachine m = (CocktailTableArcadeMachine)sFsgThing;
                    ((FsgStateFn)FsgFn(typeof(FsgStateFn), m, typeof(CocktailTableArcadeMachine), "SetScreenState"))(CocktailTableArcadeMachine.ScreenState.Win, Slot.FXJoint_0);
                    bool shown = FsgGet(m, typeof(CocktailTableArcadeMachine), "mCurrentScreenState").ToString() == "Win";
                    sFsgBug = c[104133] == was;  // an effect that was fired cannot be read back
                    sFsgWhat = "a game was won, the screen is in the state for it " + shown + ", with the right effect " + !sFsgBug;
                    break;
                }
                case "arcadetabletime":
                {
                    Type m = typeof(CocktailTableArcadeMachine), t = FsgNest(m, "PlayGame");
                    Array seats = (Array)FsgGet(sFsgThing, m, "mPlayers");
                    FieldInfo who = seats.GetValue(0).GetType().GetField("Player", kFsgAll);
                    who.SetValue(seats.GetValue(0), sFsgSim); who.SetValue(seats.GetValue(1), sFsgOther);
                    FsgSet(sFsgThing, m, "mTotalGameTime", 1000f); FsgSet(sFsgThing, m, "mGameTimePassed", 0f);
                    InteractionInstance.LoopData d = new InteractionInstance.LoopData();
                    d.mDeltaTime = 10f;
                    foreach (Sim s in new Sim[] { sFsgSim, sFsgOther }) ((FsgLoopFn)FsgFn(typeof(FsgLoopFn), FsgMake(t, sFsgThing, s), t, "LoopCallback"))(null, d);
                    float passed = (float)FsgGet(sFsgThing, m, "mGameTimePassed");
                    who.SetValue(seats.GetValue(0), null); who.SetValue(seats.GetValue(1), null);
                    sFsgBug = passed > 10.5f;
                    sFsgWhat = "two players, 10 minutes later the clock of the game says " + passed.ToString("0");
                    break;
                }
                case "poolblocked":
                {
                    Type t = typeof(PoolTable);
                    FieldInfo state = t.GetField("mCurrentGameState", kFsgAll);
                    state.SetValue(sFsgThing, Enum.Parse(state.FieldType, "Playing"));
                    FsgSet(sFsgThing, t, "mCurrentShooter", sFsgSim); FsgSet(sFsgThing, t, "mFailedShots", 3);
                    System.Collections.IDictionary acts = (System.Collections.IDictionary)FsgGet(sFsgThing, t, "mPlayerActions");
                    acts[sFsgSim] = Activator.CreateInstance(acts.GetType().GetGenericArguments()[1]);
                    sFsgSim.ClearExitReasons();
                    ((PoolTable)sFsgThing).DoAction(sFsgSim, null);
                    bool ends = sFsgSim.HasExitReason(ExitReason.Finished);
                    sFsgSim.ClearExitReasons();
                    acts.Remove(sFsgSim);
                    state.SetValue(sFsgThing, Enum.Parse(state.FieldType, "None"));
                    sFsgBug = !ends;
                    sFsgWhat = "a pool player has failed to reach the ball three times, the game ends for him " + ends;
                    break;
                }
                case "poolrefused":
                {
                    PoolTable far = FsgCls<PoolTable>();
                    if (!sFsgOther.InteractionQueue.Add(FsgMake(FsgNest(typeof(PoolTable), "PlayPoolAlone"), far, sFsgOther))) throw new McpException("poolrefused_force: the guest takes no order");
                    Type t = FsgNest(typeof(PoolTable), "PlayPoolWith");
                    InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsgAll).GetValue(null);
                    InteractionInstance i = d.CreateInstance(sFsgThing, sFsgSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    i.SelectedObjects = new List<object>(new object[] { sFsgOther });
                    ((FsgRunFn)FsgFn(typeof(FsgRunFn), i, t, "Run"))();
                    bool waits = ((List<Sim>)FsgGet(sFsgThing, typeof(PoolTable), "mExpectedPlayers")).Contains(sFsgOther);
                    bool comes = false;
                    foreach (InteractionInstance q in sFsgOther.InteractionQueue.InteractionList) comes |= q.Target == sFsgThing;
                    sFsgBug = waits && !comes;
                    sFsgWhat = "the guest has an order of his own and does not come " + !comes + ", the table waits for him " + waits;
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
            FsgUniversity(false);
            for (int i = sFsgWas.Count - 1; i >= 0; i--) ((FieldInfo)sFsgWas[i][0]).SetValue(null, sFsgWas[i][1]);
            sFsgWas.Clear();
            if (sFsgOther != null && !sFsgOther.HasBeenDestroyed) sFsgOther.InteractionQueue.CancelAllInteractions();
            sFsgThing = null;
            if (sFsgSim != null && !sFsgSim.HasBeenDestroyed) sFsgSim.InteractionQueue.CancelAllInteractions();
            foreach (GameObject o in sFsgMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFsgMade.Clear();
            sFsgSim = null; sFsgOther = null; sFsgWhat = null; sFsgBug = false; sFsgDone = false;
            sFsgSet = false; sFsgBase = null;
        }
    }
}
