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
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Agent
{
    // Forced repros for docs/8205 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceHobbyGames()
        {
            Dispatcher.Register("chessrankstale_force", delegate (Args a) { return FhgRun(a, 0); });
            Dispatcher.Register("bowlingturn_force", delegate (Args a) { return FhgRun(a, 1); });
            Dispatcher.Register("tattoolate_force", delegate (Args a) { return FhgRun(a, 2); });
            Dispatcher.Register("muralstartover_force", delegate (Args a) { return FhgRun(a, 3); });
        }

        static readonly string[] kFhgSwitch = { "chessrankstale", "bowlingturn", "tattoolate", "muralstartover" };
        static readonly int[] kFhgWould = { 69130, 69133, 69136, 69139 };
        const BindingFlags kFhgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhgBase;
        static bool sFhgSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FhgPick(params Sim[] not)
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
        static T FhgObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFhgMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFhgMade = new List<GameObject>();
        delegate void FhgVoidFn();
        static object FhgGet(object o, Type t, string f) { return t.GetField(f, kFhgAll).GetValue(o); }
        static void FhgSet(object o, Type t, string f, object v) { t.GetField(f, kFhgAll).SetValue(o, v); }
        static Delegate FhgFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhgAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhgMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhgAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFhgSims = new Sim[4];
        static readonly InteractionInstance[] sFhgGames = new InteractionInstance[2];
        static ChessTable sFhgTable;
        static GameObject sFhgLane;
        static bool sFhgBug;
        static string sFhgWhat;
        delegate void FhgCleanFn(StateMachineClient smc, InteractionInstance.LoopData ld);
        delegate void FhgLoseFn(Sim opponent);
        delegate ChessTablePiece FhgPieceFn();
        static readonly List<TraitNames> sFhgTaken = new List<TraitNames>();

        static void FhgFour()
        {
            for (int i = 0; i < 4; i++) sFhgSims[i] = FhgPick(sFhgSims);
        }

        static int FhgWins(Sim s)
        {
            LogicSkill k = s.SkillManager.GetSkill<LogicSkill>(SkillNames.Logic);
            return k != null ? k.NumberOfChessTournamentWins + k.NumberOfChessTournamentLosses : 0;
        }

        // chessrankstale: Sim 0 loses a normal game against Sim 1 with EA's own ending.
        static void FhgEndGame()
        {
            try
            {
                for (int i = 2; i < 4; i++) sFhgSims[i].SkillManager.AddElement(SkillNames.Logic);
                int had = FhgWins(sFhgSims[2]) + FhgWins(sFhgSims[3]);
                Type t = typeof(ChessTable).GetNestedType("PracticeChess", kFhgAll);
                InteractionInstance g = FhgMake(t, sFhgTable, sFhgSims[0]);
                object piece = ((FhgPieceFn)FhgFn(typeof(FhgPieceFn), sFhgTable, typeof(ChessTable), "CreateChessPiece"))();
                FhgSet(g, t, "mChessPiece", piece);
                g.EnterStateMachine("chess", "Enter", "x", "chesstable");  // as EA's Run: chair, piece, side, idle
                g.SetActor("chairdining", FhgObj<Sims3.Gameplay.Objects.Seating.ChairDining>());
                g.SetActor("chesstablepiece", (GameObject)piece);
                g.SetParameter("IsOnWhiteSide", true);
                g.AnimateSim("Chess_Idle");
                sFhgSims[0].SynchronizationTarget = sFhgSims[1]; sFhgSims[1].SynchronizationTarget = sFhgSims[0];
                sFhgSims[0].SynchronizationLevel = Sim.SyncLevel.Completed; sFhgSims[1].SynchronizationLevel = Sim.SyncLevel.Completed;
                ((FhgLoseFn)FhgFn(typeof(FhgLoseFn), g, t, "ActorLosesTheGame"))(sFhgSims[1]);
                sFhgBug = FhgWins(sFhgSims[2]) + FhgWins(sFhgSims[3]) != had;
                sFhgWhat = "a normal game was booked as the ranked match of two others " + sFhgBug;
            }
            catch (Exception e) { sFhgWhat = "the game ended with " + e.GetType().Name + " " + e.Message; }
        }

        // bowlingturn: once both bowl, Sim 0 is made done and given the turn, as when the other quits before the last throw.
        static void FhgBowl()
        {
            Type gt = sFhgGames[0].GetType(), lt = gt.DeclaringType;
            FieldInfo frame = gt.GetField("mFrame", kFhgAll), frames = gt.GetField("mNumFrames", kFhgAll), score = gt.GetField("mFrameScore", kFhgAll), turn = lt.GetField("mCurrentSimID", kFhgAll);
            for (int i = 0; i < 4000 && sFhgLane != null && !(score.GetValue(sFhgGames[0]) != null && score.GetValue(sFhgGames[1]) != null && (ulong)turn.GetValue(sFhgLane) == sFhgSims[1].SimDescription.SimDescriptionId); i++) Simulator.Sleep(1u);
            if (sFhgLane == null || score.GetValue(sFhgGames[1]) == null) return;
            int all = (int)frames.GetValue(sFhgGames[0]);
            frame.SetValue(sFhgGames[0], all);
            turn.SetValue(sFhgLane, sFhgSims[0].SimDescription.SimDescriptionId);
            sFhgWhat = "no more turn for a bowler who is done";
            for (int i = 0; i < 1500 && sFhgLane != null; i++)
            {
                Simulator.Sleep(1u);
                if ((int)frame.GetValue(sFhgGames[0]) <= all) continue;  // EA counts the frame up, then the index is out of range
                sFhgBug = true;
                sFhgWhat = "a bowler who is done threw again, past his last frame";
                return;
            }
        }

        static object FhgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhgUndo(); sFhgSet = true; FhgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhgSet; FhgUndo(); return r; }
            if (!sFhgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 69141) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhgBase = (int[])c.Clone(); FhgTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhgBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhgWould[part];
            int would = c[ws] - sFhgBase[ws], fixd = c[ws + 1] - sFhgBase[ws + 1], err = c[ws + 2] - sFhgBase[ws + 2];
            bool bug;
            string detail = FhgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhgSwitch[part];
            switch (sw)
            {
                case "chessrankstale":
                {
                    FhgFour();
                    foreach (ChessTable t in Sims3.Gameplay.Queries.GetObjects<ChessTable>()) if (t.InWorld && !t.InUse) { sFhgTable = t; break; }
                    if (sFhgTable == null) throw new McpException("chessrankstale_force: no free chess table (the repro's buy_object step buys one)");
                    break;
                }
                case "bowlingturn":
                {
                    FhgFour();
                    Type lt = typeof(ChessTable).Assembly.GetType("Sims3.Gameplay.Objects.HobbiesSkills.BowlingLane");
                    foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>()) if (lt != null && lt.IsInstanceOfType(o) && o.InWorld && !o.InUse) { sFhgLane = o; break; }
                    if (sFhgLane == null) throw new McpException("bowlingturn_force: no free bowling lane (the repro's buy_object step buys one)");
                    for (int i = 0; i < 2; i++)  // beside the lane: a walk through town takes longer than the test
                    {
                        Vector3 at = sFhgLane.Position, fwd = Vector3.UnitZ;
                        GlobalFunctions.FindGoodLocationNearby(sFhgSims[i], ref at, ref fwd);
                        sFhgSims[i].SetPosition(at);
                        sFhgSims[i].SetForward(fwd);
                        sFhgSims[i].GreetSimOnLot(sFhgLane.LotCurrent);
                        sFhgSims[i].Autonomy.IncrementAutonomyDisabled();
                    }
                    break;
                }
                case "tattoolate":
                {
                    sFhgSims[0] = FhgPick();
                    sFhgSims[0].BuffManager.RemoveElement(BuffNames.SellOut);
                    TraitManager tm = sFhgSims[0].TraitManager;  // EA gives the moodlet to Rebellious Sims only
                    bool fits = tm.HasElement(TraitNames.Rebellious) || tm.AddElement(TraitNames.Rebellious);
                    foreach (Trait x in new List<Trait>(tm.List))
                    {
                        if (fits) break;
                        if (!x.IsVisible || x.IsReward) continue;
                        tm.RemoveElement(x.Guid);
                        sFhgTaken.Add(x.Guid);
                        fits = tm.AddElement(TraitNames.Rebellious);
                    }
                    if (!fits) throw new McpException("tattoolate_force: the NPC did not get the Rebellious trait");
                    break;
                }
                case "muralstartover":
                {
                    sFhgSims[0] = FhgPick();
                    break;
                }
            }
        }

        static void FhgTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhgSwitch[part];
            switch (sw)
            {
                case "chessrankstale":
                {
                    Type t = typeof(ChessTable);
                    FhgSet(sFhgTable, t, "mbPlayingForChessRank", true);  // two and three were challenged and never played
                    Sim[] pair = (Sim[])FhgGet(sFhgTable, t, "mSimsPlayingForChessRank");
                    pair[0] = sFhgSims[2]; pair[1] = sFhgSims[3];
                    Array seats = (Array)FhgGet(sFhgTable, t, "mChessPlayers");
                    for (int i = 0; i < 2; i++) FhgSet(seats.GetValue(i), seats.GetValue(i).GetType(), "GrandMaster", sFhgSims[i]);
                    sFhgWhat = "the game did not end";
                    Simulator.AddObject(new OneShotFunctionTask(FhgEndGame));
                    break;
                }
                case "bowlingturn":
                {
                    Type lt = sFhgLane.GetType();
                    while (lt.Name != "BowlingLane") lt = lt.BaseType;
                    Type gt = lt.GetNestedType("BowlInBowlingLane", kFhgAll);
                    for (int i = 0; i < 2; i++)
                    {
                        lt.GetMethod("RegisterBowler").Invoke(sFhgLane, new object[] { sFhgSims[i] });  // not hooked
                        sFhgGames[i] = FhgMake(gt, sFhgLane, sFhgSims[i]);
                        if (!sFhgSims[i].InteractionQueue.AddNext(sFhgGames[i])) throw new McpException("bowlingturn_force: bowling was not queued");
                    }
                    sFhgWhat = "the game did not start";
                    Simulator.AddObject(new OneShotFunctionTask(FhgBowl));
                    break;
                }
                case "tattoolate":
                {
                    TattooChair chair = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.HobbiesSkills.TattooChairReal", null) as TattooChair;  // any model will do
                    if (chair == null) chair = FhgObj<TattooChair>("tattooChair");
                    else sFhgMade.Add(chair);
                    Type t = typeof(TattooChair).GetNestedType("RemoveTattoos", kFhgAll);
                    InteractionInstance i = FhgMake(t, chair, sFhgSims[0]);  // the action a reset has ended; its alarm still fires
                    ((FhgVoidFn)FhgFn(typeof(FhgVoidFn), i, t, "OnRemoveTattoos"))();
                    sFhgBug = sFhgSims[0].BuffManager.HasElement(BuffNames.SellOut);
                    sFhgWhat = "tattoos removed by the alarm of an action that was cut off " + sFhgBug;
                    break;
                }
                case "muralstartover":
                {
                    GraffitiSurface g = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.HobbiesSkills.GraffitiSurface", null) as GraffitiSurface;  // any model will do
                    if (g == null) g = FhgObj<GraffitiSurface>("streetArtMural");
                    else sFhgMade.Add(g);
                    Type t = typeof(GraffitiSurface).GetNestedType("CleanupStreetArt", kFhgAll);
                    InteractionInstance i = FhgMake(t, g, sFhgSims[0]);
                    FhgSet(i, t, "mIsStartOver", true);
                    FhgSet(i, t, "mTimeToChangeMaterialState", 1000f);
                    float full = ((float[])FhgGet(null, typeof(GraffitiSurface), "kDurationCleanup"))[Convert.ToInt32(FhgGet(g, typeof(GraffitiSurface), "mSize"))];
                    InteractionInstance.LoopData ld = (InteractionInstance.LoopData)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(InteractionInstance.LoopData));
                    object box = ld;
                    typeof(InteractionInstance.LoopData).GetField("mLifeTime", kFhgAll).SetValue(box, full * 0.75f);
                    sFhgSims[0].ClearExitReasons();
                    ((FhgCleanFn)FhgFn(typeof(FhgCleanFn), i, t, "CleanLoop"))(null, (InteractionInstance.LoopData)box);
                    sFhgBug = !sFhgSims[0].HasExitReason(ExitReason.Finished);
                    sFhgSims[0].ClearExitReasons();
                    sFhgWhat = "start over still cleans after three quarters of the full time " + sFhgBug;
                    break;
                }
            }
        }

        static string FhgRead(int part, out bool bug)
        {
            bug = sFhgBug;
            return sFhgWhat;
        }

        static void FhgUndo()
        {
            if (sFhgTable != null && !sFhgTable.HasBeenDestroyed)
            {
                FhgSet(sFhgTable, typeof(ChessTable), "mbPlayingForChessRank", false);
                sFhgTable.SetObjectToReset();
            }
            if (sFhgLane != null) for (int i = 0; i < 2; i++) if (sFhgSims[i] != null && !sFhgSims[i].HasBeenDestroyed) { sFhgSims[i].InteractionQueue.CancelAllInteractions(); sFhgSims[i].Autonomy.DecrementAutonomyDisabled(); }
            if (sFhgTaken.Count > 0 && sFhgSims[0] != null && !sFhgSims[0].HasBeenDestroyed)
            {
                sFhgSims[0].TraitManager.RemoveElement(TraitNames.Rebellious);
                foreach (TraitNames x in sFhgTaken) sFhgSims[0].TraitManager.AddElement(x);
            }
            sFhgTaken.Clear();
            foreach (GameObject g in sFhgMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFhgMade.Clear();
            for (int i = 0; i < 4; i++) sFhgSims[i] = null;
            sFhgGames[0] = null; sFhgGames[1] = null;
            sFhgTable = null; sFhgLane = null; sFhgWhat = null; sFhgBug = false;
            sFhgSet = false; sFhgBase = null;
        }
    }
}
