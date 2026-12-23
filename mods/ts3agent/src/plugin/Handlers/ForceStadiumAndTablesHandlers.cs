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
            Dispatcher.Register("campusgame_force", delegate (Args a) { return FsgwRun(a, 0); });
            Dispatcher.Register("campussound_force", delegate (Args a) { return FsgwRun(a, 1); });
            Dispatcher.Register("concertopen_force", delegate (Args a) { return FsgwRun(a, 2); });
            Dispatcher.Register("juicepongwin_force", delegate (Args a) { return FsgwRun(a, 3); });
            Dispatcher.Register("arcadetablefx_force", delegate (Args a) { return FsgwRun(a, 4); });
            Dispatcher.Register("arcadetabletime_force", delegate (Args a) { return FsgwRun(a, 5); });
            Dispatcher.Register("poolblocked_force", delegate (Args a) { return FsgwRun(a, 6); });
            Dispatcher.Register("poolrefused_force", delegate (Args a) { return FsgwRun(a, 7); });
        }

        static readonly string[] kFsgwSwitch = { "campusgame", "campussound", "concertopen", "juicepongwin", "arcadetablefx", "arcadetabletime", "poolblocked", "poolrefused" };
        static readonly int[] kFsgwWould = { 104120, 104123, 104126, 104129, 104132, 104135, 104138, 104141 };
        const BindingFlags kFsgwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsgwBase;
        static bool sFsgwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsgwPick(params Sim[] not)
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
        static T FsgwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFsgwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFsgwMade = new List<GameObject>();
        delegate void FsgwVoidFn();
        static object FsgwGet(object o, Type t, string f) { return t.GetField(f, kFsgwAll).GetValue(o); }
        static void FsgwSet(object o, Type t, string f, object v) { t.GetField(f, kFsgwAll).SetValue(o, v); }
        static Delegate FsgwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsgwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FsgwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsgwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static Sim sFsgwSim, sFsgwOther;
        static bool sFsgwBug, sFsgwDone;
        static string sFsgwWhat;

        // Runs what may wait on a task of its own and then notes that it is over.
        delegate void FsgwWork();
        static void FsgwTask(FsgwWork work)
        {
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { work(); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFsgwWhat = "stopped: " + e.GetType().Name + " " + e.Message; }
                sFsgwDone = true;
            }));
        }

        static void FsgwWaitEnd(Sim s, InteractionInstance i, int max)
        {
            for (int n = 0; n < max && s != null && !s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
        }

        // An object with this script class and another object's model: enough for rules that need no model.
        static T FsgwCls<T>() where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, typeof(T).FullName, null) as T;
            if (t == null) throw new McpException("no object of class " + typeof(T).Name);
            sFsgwMade.Add(t);
            return t;
        }

        static readonly List<object[]> sFsgwWas = new List<object[]>();
        static GameObject sFsgwThing;
        delegate bool FsgwTestFn(Sim a, Stadium target, bool hasMoney, ref GreyedOutTooltipCallback tip);
        delegate bool FsgwOpenFn(float hours24);
        delegate void FsgwStateFn(CocktailTableArcadeMachine.ScreenState state, Slot joint);
        delegate void FsgwLoopFn(StateMachineClient smc, InteractionInstance.LoopData data);
        delegate bool FsgwRunFn();

        // A static value of EA's for the length of the test; put back by undo.
        static void FsgwHold(Type t, string name, object v)
        {
            FieldInfo f = t.GetField(name, kFsgwAll);
            sFsgwWas.Add(new object[] { f, f.GetValue(null) });
            f.SetValue(null, v);
        }

        static Stadium FsgwStadium()
        {
            foreach (Stadium s in Sims3.Gameplay.Queries.GetObjects<Stadium>()) return s;
            return FsgwCls<Stadium>();
        }

        // Tells the rule that this world is the University; the off arm counts with it.
        static void FsgwUniversity(bool on)
        {
            Type t = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (t == null) t = a.GetType("Ts3Fixes.Fixes");
            FieldInfo f = t == null ? null : t.GetField("sGstqTest");
            if (f == null) throw new McpException("Ts3Fixes.Fixes.sGstqTest not found (ts3fixes not loaded, or an older package)");
            f.SetValue(null, on);
        }

        static Type FsgwNest(Type t, string n) { return t.GetNestedType(n, kFsgwAll); }

        static object FsgwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsgwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsgwUndo(); sFsgwSet = true; FsgwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsgwSet; FsgwUndo(); return r; }
            if (!sFsgwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 104143) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsgwBase = (int[])c.Clone(); FsgwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsgwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsgwWould[part];
            int would = c[ws] - sFsgwBase[ws], fixd = c[ws + 1] - sFsgwBase[ws + 1], err = c[ws + 2] - sFsgwBase[ws + 2];
            bool bug;
            string detail = FsgwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsgwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsgwSwitch[part];
            switch (sw)
            {
                case "campusgame":
                {
                    FsgwUniversity(true);
                    sFsgwSim = FsgwPick();
                    sFsgwThing = FsgwStadium();
                    break;
                }
                case "campussound":
                {
                    sFsgwSim = Household.ActiveHousehold == null || Household.ActiveHousehold.Sims.Count == 0 ? null : Household.ActiveHousehold.Sims[0];
                    if (sFsgwSim == null) throw new McpException("campussound_force: no Sim of the player");
                    sFsgwThing = FsgwCls<Stadium>();
                    break;
                }
                case "concertopen":
                {
                    sFsgwThing = FsgwCls<Stadium>();
                    break;
                }
                case "juicepongwin":
                {
                    sFsgwSim = FsgwPick(); sFsgwOther = FsgwPick(sFsgwSim);
                    sFsgwThing = FsgwCls<PingPongTable>();
                    break;
                }
                case "arcadetablefx":
                {
                    sFsgwThing = FsgwCls<ArcadeTableRobotsVsMonsters>();
                    break;
                }
                case "arcadetabletime":
                {
                    sFsgwSim = FsgwPick(); sFsgwOther = FsgwPick(sFsgwSim);
                    sFsgwThing = FsgwCls<ArcadeTableRobotsVsMonsters>();
                    break;
                }
                case "poolblocked":
                {
                    sFsgwSim = FsgwPick();
                    sFsgwThing = FsgwCls<PoolTable>();
                    break;
                }
                case "poolrefused":
                {
                    sFsgwSim = FsgwPick(); sFsgwOther = FsgwPick(sFsgwSim);
                    sFsgwThing = FsgwCls<PoolTable>();
                    break;
                }
            }
        }

        static void FsgwTrigger(int part, Dictionary<string, object> r)
        {
            sFsgwDone = false; sFsgwBug = false; sFsgwWhat = "the action has not ended";
            string sw = kFsgwSwitch[part];
            switch (sw)
            {
                case "campusgame":
                {
                    // today is a day of the campus games only, and the time is an hour in which the doors are open
                    float now = SimClock.HoursPassedOfDay;
                    Type sport = FsgwNest(typeof(Stadium), "PlayCollegiateSport");
                    FsgwHold(sport, "kDaysToPlayGame", new DaysOfTheWeek[] { SimClock.CurrentDayOfWeek }); FsgwHold(sport, "kGameStartTime", now);
                    FsgwHold(typeof(ProSports), "kDaysToPlayGame", new DaysOfTheWeek[] { SimClock.DayAfter(SimClock.CurrentDayOfWeek) });
                    FsgwTestFn test = (FsgwTestFn)Delegate.CreateDelegate(typeof(FsgwTestFn), typeof(Stadium.AttendGame).GetMethod("SharedAttendTest", kFsgwAll));  // bind-ok: a static EA method
                    GreyedOutTooltipCallback tip = null;
                    bool may = test(sFsgwSim, (Stadium)sFsgwThing, true, ref tip);
                    sFsgwBug = !may;
                    sFsgwWhat = "a campus game begins now, \"Attend Game\" is open " + may + (tip == null ? "" : ", grey: " + tip().Replace("\"", ""));
                    break;
                }
                case "campussound":
                {
                    Stadium s = (Stadium)sFsgwThing;
                    Type t = FsgwNest(typeof(Stadium), "PlayCollegiateSport");
                    InteractionInstance i = FsgwMake(t, s, sFsgwSim);
                    FsgwSet(i, t, "mInteractionName", "test");
                    sFsgwSim.InteractionQueue.CancelAllInteractions();
                    FsgwTask(delegate
                    {
                        sFsgwSim.AddExitReason(ExitReason.UserCanceled);  // the training ends at once
                        ((FsgwRunFn)FsgwFn(typeof(FsgwRunFn), i, t, "InRabbitHole"))();
                        i.Cleanup();
                        sFsgwSim.ClearExitReasons();
                        bool noise = FsgwGet(s, typeof(Stadium), "mGameSound2") != null;
                        sFsgwBug = noise;
                        sFsgwWhat = "the last player has left and no game is on, the crowd cheers " + noise;
                    });
                    break;
                }
                case "concertopen":
                {
                    Stadium s = (Stadium)sFsgwThing;
                    FsgwHold(typeof(ProSports), "kDaysToPlayGame", new DaysOfTheWeek[] { SimClock.DayAfter(SimClock.CurrentDayOfWeek) });
                    FieldInfo show = typeof(Stadium).GetField("mShowType", kFsgwAll);
                    show.SetValue(s, Enum.Parse(show.FieldType, "kConcert"));
                    FsgwOpenFn open = (FsgwOpenFn)FsgwFn(typeof(FsgwOpenFn), s, typeof(Stadium), "IsOpenAt");
                    bool night = open(4f), evening = open(ShowVenue.EveningShowStartHour + 1f);
                    sFsgwBug = night;
                    sFsgwWhat = "a day with a concert: open at 4:00 " + night + ", in the evening " + evening;
                    break;
                }
                case "juicepongwin":
                {
                    Type t = FsgwNest(typeof(PingPongTable), "PlayJuicePong");
                    int wrong = 0;
                    for (int n = 0; n < 4; n++)
                    {
                        bool host = (n & 1) == 0, hostThrew = (n & 2) == 0;
                        InteractionInstance i = FsgwMake(t, sFsgwThing, sFsgwSim);
                        FsgwSet(i, t, "ScoreX", host ? 6 : 3); FsgwSet(i, t, "ScoreY", host ? 3 : 6);
                        FsgwSet(i, t, "mSwapped", hostThrew);  // EA has changed the places after the last throw
                        i.FinishLinkedInteraction(true);
                        bool xWins = (int)FsgwGet(i, t, "ScoreY") >= 6;  // EA's rule for the exit "x wins"
                        if (xWins != (hostThrew ? !host : host)) wrong++;  // x is the guest after a throw of the host
                    }
                    sFsgwSim.ClearExitReasons();
                    sFsgwBug = wrong > 0;
                    sFsgwWhat = "four ends of a game, host or guest wins, host or guest threw last: the wrong one celebrates in " + wrong;
                    break;
                }
                case "arcadetablefx":
                {
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int was = c[104133];
                    CocktailTableArcadeMachine m = (CocktailTableArcadeMachine)sFsgwThing;
                    ((FsgwStateFn)FsgwFn(typeof(FsgwStateFn), m, typeof(CocktailTableArcadeMachine), "SetScreenState"))(CocktailTableArcadeMachine.ScreenState.Win, Slot.FXJoint_0);
                    bool shown = FsgwGet(m, typeof(CocktailTableArcadeMachine), "mCurrentScreenState").ToString() == "Win";
                    sFsgwBug = c[104133] == was;  // an effect that was fired cannot be read back
                    sFsgwWhat = "a game was won, the screen is in the state for it " + shown + ", with the right effect " + !sFsgwBug;
                    break;
                }
                case "arcadetabletime":
                {
                    Type m = typeof(CocktailTableArcadeMachine), t = FsgwNest(m, "PlayGame");
                    Array seats = (Array)FsgwGet(sFsgwThing, m, "mPlayers");
                    FieldInfo who = seats.GetValue(0).GetType().GetField("Player", kFsgwAll);
                    who.SetValue(seats.GetValue(0), sFsgwSim); who.SetValue(seats.GetValue(1), sFsgwOther);
                    FsgwSet(sFsgwThing, m, "mTotalGameTime", 1000f); FsgwSet(sFsgwThing, m, "mGameTimePassed", 0f);
                    InteractionInstance.LoopData d = new InteractionInstance.LoopData();
                    d.mDeltaTime = 10f;
                    foreach (Sim s in new Sim[] { sFsgwSim, sFsgwOther }) ((FsgwLoopFn)FsgwFn(typeof(FsgwLoopFn), FsgwMake(t, sFsgwThing, s), t, "LoopCallback"))(null, d);
                    float passed = (float)FsgwGet(sFsgwThing, m, "mGameTimePassed");
                    who.SetValue(seats.GetValue(0), null); who.SetValue(seats.GetValue(1), null);
                    sFsgwBug = passed > 10.5f;
                    sFsgwWhat = "two players, 10 minutes later the clock of the game says " + passed.ToString("0");
                    break;
                }
                case "poolblocked":
                {
                    Type t = typeof(PoolTable);
                    FieldInfo state = t.GetField("mCurrentGameState", kFsgwAll);
                    state.SetValue(sFsgwThing, Enum.Parse(state.FieldType, "Playing"));
                    FsgwSet(sFsgwThing, t, "mCurrentShooter", sFsgwSim); FsgwSet(sFsgwThing, t, "mFailedShots", 3);
                    System.Collections.IDictionary acts = (System.Collections.IDictionary)FsgwGet(sFsgwThing, t, "mPlayerActions");
                    acts[sFsgwSim] = Activator.CreateInstance(acts.GetType().GetGenericArguments()[1]);
                    sFsgwSim.ClearExitReasons();
                    ((PoolTable)sFsgwThing).DoAction(sFsgwSim, null);
                    bool ends = sFsgwSim.HasExitReason(ExitReason.Finished);
                    sFsgwSim.ClearExitReasons();
                    acts.Remove(sFsgwSim);
                    state.SetValue(sFsgwThing, Enum.Parse(state.FieldType, "None"));
                    sFsgwBug = !ends;
                    sFsgwWhat = "a pool player has failed to reach the ball three times, the game ends for him " + ends;
                    break;
                }
                case "poolrefused":
                {
                    PoolTable far = FsgwCls<PoolTable>();
                    if (!sFsgwOther.InteractionQueue.Add(FsgwMake(FsgwNest(typeof(PoolTable), "PlayPoolAlone"), far, sFsgwOther))) throw new McpException("poolrefused_force: the guest takes no order");
                    Type t = FsgwNest(typeof(PoolTable), "PlayPoolWith");
                    InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsgwAll).GetValue(null);
                    InteractionInstance i = d.CreateInstance(sFsgwThing, sFsgwSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    i.SelectedObjects = new List<object>(new object[] { sFsgwOther });
                    ((FsgwRunFn)FsgwFn(typeof(FsgwRunFn), i, t, "Run"))();
                    bool waits = ((List<Sim>)FsgwGet(sFsgwThing, typeof(PoolTable), "mExpectedPlayers")).Contains(sFsgwOther);
                    bool comes = false;
                    foreach (InteractionInstance q in sFsgwOther.InteractionQueue.InteractionList) comes |= q.Target == sFsgwThing;
                    sFsgwBug = waits && !comes;
                    sFsgwWhat = "the guest has an order of his own and does not come " + !comes + ", the table waits for him " + waits;
                    break;
                }
            }
        }

        static string FsgwRead(int part, out bool bug)
        {
            bug = sFsgwBug;
            return sFsgwWhat;
        }

        static void FsgwUndo()
        {
            FsgwUniversity(false);
            for (int i = sFsgwWas.Count - 1; i >= 0; i--) ((FieldInfo)sFsgwWas[i][0]).SetValue(null, sFsgwWas[i][1]);
            sFsgwWas.Clear();
            if (sFsgwOther != null && !sFsgwOther.HasBeenDestroyed) sFsgwOther.InteractionQueue.CancelAllInteractions();
            sFsgwThing = null;
            if (sFsgwSim != null && !sFsgwSim.HasBeenDestroyed) sFsgwSim.InteractionQueue.CancelAllInteractions();
            foreach (GameObject o in sFsgwMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFsgwMade.Clear();
            sFsgwSim = null; sFsgwOther = null; sFsgwWhat = null; sFsgwBug = false; sFsgwDone = false;
            sFsgwSet = false; sFsgwBase = null;
        }
    }
}
