using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12345, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceGameWins()
        {
            Dispatcher.Register("gamewonevents_force", GmwfGames);
        }

        const BindingFlags kGmwfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool GmwfWant(Sim s);
        delegate void GmwfBack();

        static IEnumerator<string> sGmwfRun;
        static string sGmwfSwitch, sGmwfState, sGmwfError, sGmwfWhat;
        static bool sGmwfDone, sGmwfBug, sGmwfGood;
        static int[] sGmwfBase;
        static int sGmwfWould, sGmwfFixed;
        static readonly List<GmwfBack> sGmwfBack = new List<GmwfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sGmwfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object GmwfGames(Args a)
        {
            RequireLive();
            return GmwfOp(a, "gamewonevents");
        }

        static object GmwfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = GmwfUndo(); return r; }
            if (op == "start")
            {
                GmwfUndo();
                sGmwfSwitch = sw;
                sGmwfRun = GmwfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sGmwfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sGmwfRun != null)
                {
                    try
                    {
                        if (sGmwfRun.MoveNext()) sGmwfState = sGmwfRun.Current;
                        else { sGmwfRun = null; sGmwfDone = true; sGmwfState = "done"; }
                    }
                    catch (Exception e) { sGmwfRun = null; sGmwfError = sGmwfState + ": " + e.Message; }
                }
                r["done"] = sGmwfDone; r["state"] = sGmwfState;
                if (sGmwfError != null) r["error"] = sGmwfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sGmwfDone) throw new McpException(sw + "_force: the run is not finished: " + (sGmwfError ?? sGmwfState));
            string verdict = sGmwfBug && !sGmwfGood && sGmwfWould > 0 && sGmwfFixed == 0 ? "BROKEN" : sGmwfGood && !sGmwfBug && sGmwfFixed > 0 && sGmwfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sGmwfWhat + "; controls ok; would " + sGmwfWould + ", fixed " + sGmwfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> GmwfRunOf(string sw)
        {
            return GmwfGameRun();
        }

        static int GmwfUndo()
        {
            int n = sGmwfBack.Count;
            sGmwfRun = null; sGmwfSwitch = null; sGmwfState = null; sGmwfError = null; sGmwfWhat = null; sGmwfBase = null;
            sGmwfDone = sGmwfBug = sGmwfGood = false; sGmwfWould = sGmwfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sGmwfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("game wins undo: " + e.Message); }
            sGmwfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] GmwfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117836) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void GmwfMark() { sGmwfBase = (int[])GmwfCounters().Clone(); }

        static int GmwfMoved(int which)
        {
            string sw = sGmwfSwitch;
            int slot = (sw == "gamewonevents" ? 117831 : 117834) + which;
            return GmwfCounters()[slot] - sGmwfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void GmwfTake()
        {
            sGmwfWould = GmwfMoved(0); sGmwfFixed = GmwfMoved(1);
            if (GmwfMoved(2) != 0) throw new McpException("errors counted: " + GmwfMoved(2));
        }

        static void GmwfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (GmwfMoved(0) != 0 || GmwfMoved(1) != 0 || GmwfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static object GmwfGet(object o, Type t, string f) { return t.GetField(f, kGmwfAll).GetValue(o); }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim GmwfPick(GmwfWant want)
        {
            if (sGmwfPicked.Count == 0) sGmwfBack.Add(delegate { sGmwfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sGmwfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sGmwfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sGmwfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("no idle grown-up resident left");
        }

        static void GmwfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        // One from the catalogue by its resource key, on free ground near a Sim; undo takes it away.
        static GameObject GmwfReal(Type t, string hint, Sim near)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!t.IsInstanceOfType(o)) { o.Destroy(); continue; }
                sGmwfBack.Add(delegate { GmwfDestroy(o); });
                FrspPlace(o, near.Position, false);
                return o;
            }
            throw new McpException("setup: no " + t.Name + " in the catalogue (pack missing?)");
        }

        // ---- gamewonevents

        static readonly List<string> sGmwfHeard = new List<string>();

        // Writes down the events of these two: "won 0", "against 0>1", "lost 1>0", "played 0>1".
        static void GmwfListen(Sim a, Sim b)
        {
            foreach (KeyValuePair<EventTypeId, string> p in new Dictionary<EventTypeId, string> { { EventTypeId.kGameWon, "won" }, { EventTypeId.kWonGameAgainstSim, "against" }, { EventTypeId.kGameLost, "lost" }, { EventTypeId.kGamePlayed, "played" },
                { EventTypeId.kPlayPoolAlone, "alone" } })
            {
                string word = p.Value;
                EventListener l = EventTracker.AddListener(p.Key, delegate (Event e)
                {
                    int who = e.Actor == a ? 0 : e.Actor == b ? 1 : -1;
                    if (who >= 0) sGmwfHeard.Add(word + " " + who + (word == "won" || word == "alone" ? "" : ">" + (e.TargetObject == a ? "0" : e.TargetObject == b ? "1" : "?")));
                    return ListenerAction.Keep;
                });
                sGmwfBack.Add(delegate { EventTracker.RemoveListener(l); });
            }
            sGmwfBack.Add(delegate { sGmwfHeard.Clear(); });
        }

        static int GmwfTimes(string what) { return sGmwfHeard.FindAll(delegate (string s) { return s == what; }).Count; }

        // Every event of a finished game exactly once, for the right Sim: 1 = all, 0 = none, -1 = something else.
        static int GmwfCredited(int winner, bool played)
        {
            string w = winner.ToString(), l = (1 - winner).ToString();
            int all = played ? 5 : 3;
            if (sGmwfHeard.Count == 0) return 0;
            return sGmwfHeard.Count == all && GmwfTimes("won " + w) == 1 && GmwfTimes("against " + w + ">" + l) == 1 && GmwfTimes("lost " + l + ">" + w) == 1
                && (!played || GmwfTimes("played 0>1") == 1 && GmwfTimes("played 1>0") == 1) ? 1 : -1;
        }

        // The end of one game under test.
        static void GmwfGame(string name, int winner, bool played)
        {
            int c = GmwfCredited(winner, played);
            string heard = string.Join(", ", sGmwfHeard.ToArray());
            if (c < 0) throw new McpException(name + ": wrong events (winner " + winner + "): " + heard);
            if (c == 0) sGmwfGood = false; else sGmwfBug = false;
            sGmwfWhat = (sGmwfWhat == null ? "" : sGmwfWhat + "; ") + name + ": " + (c == 0 ? "no event" : heard);
            sGmwfHeard.Clear();
        }

        static void GmwfSet(object o, Type t, string f, object v) { t.GetField(f, kGmwfAll).SetValue(o, v); }

        static InteractionDefinition GmwfDef(Type owner, string order) { return (InteractionDefinition)GmwfGet(null, owner.GetNestedType(order, kGmwfAll), "Singleton"); }

        delegate bool GmwfShot();
        delegate void GmwfTurnOver();

        // SIMULATED: these players stand at the table in EA's own lists and the last shot of a game is due (or no game is laid out); then EA's code
        // after a shot is called, which ends the game. Returns the winner.
        static int GmwfLastShot(PoolTable t, bool game, params Sim[] players)
        {
            Type p = typeof(PoolTable);
            List<Sim> all = (List<Sim>)GmwfGet(t, p, "mPlayers"), one = (List<Sim>)GmwfGet(t, p, "mTeamA"), two = (List<Sim>)GmwfGet(t, p, "mTeamB");
            System.Collections.IDictionary acts = (System.Collections.IDictionary)GmwfGet(t, p, "mPlayerActions");
            all.Clear(); one.Clear(); two.Clear(); acts.Clear();
            foreach (Sim s in players)
            {
                (one.Count > two.Count ? two : one).Add(s);
                all.Add(s);
                acts[s] = Activator.CreateInstance(acts.GetType().GetGenericArguments()[1]);
            }
            PoolTable.GameSequence g = PoolTable.GameSequence.EightBallGamesA[0];
            GmwfSet(t, p, "mCurrentGameSequence", game ? g : null);
            GmwfSet(t, p, "mCurrentSequenceIndex", g.Sequences.Length - 1);
            GmwfSet(t, p, "mCurrentGameState", PoolTable.GameState.Playing);
            GmwfShot shot = (GmwfShot)Delegate.CreateDelegate(typeof(GmwfShot), t, p.GetMethod("AdvanceShot", kGmwfAll));  // bind-ok: PoolTable.AdvanceShot is concrete
            bool over;
            try { over = shot(); }
            finally { all.Clear(); one.Clear(); two.Clear(); acts.Clear(); GmwfSet(t, p, "mCurrentGameSequence", null); GmwfSet(t, p, "mCurrentSequenceIndex", 0); GmwfSet(t, p, "mCurrentGameState", PoolTable.GameState.None); }
            if (!over) throw new McpException("setup: the game of pool is not over after its last shot");
            return g.TeamAWins ? 0 : 1;
        }

        // The code after the last turn of a round, EA's own; it calls the end of the game when somebody has won.
        static void GmwfRoundOver(Type court, GameObject c, Sim last, params object[] args)
        {
            Type turn = court.GetNestedType("TakeTurn", kGmwfAll);
            InteractionInstance i = GmwfDef(court, "TakeTurn").CreateInstance(c, last, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            MethodInfo end = turn.GetMethod("DoEndOfTurnChecks", kGmwfAll);
            // Hopscotch (no arguments): hopscotchleave (docs/12724) swaps this one, and Invoke on a swapped method fails in the game.
            if (args.Length == 0) ((GmwfTurnOver)Delegate.CreateDelegate(typeof(GmwfTurnOver), i, end))();  // bind-ok: the order's own concrete method
            else end.Invoke(i, args);
        }

        static IEnumerable<string> GmwfGameRun()
        {
            sGmwfBack.Add(FrspBack);
            Sim a = GmwfPick(null), b = GmwfPick(null);
            sGmwfBug = sGmwfGood = true;
            GmwfListen(a, b);

            // control: darts, a sibling that works today
            GmwfMark();
            Dartboard d = GlobalFunctions.CreateObjectOutOfWorld("DartboardCheap", ProductVersion.EP3) as Dartboard;
            if (d == null) throw new McpException("setup: no dartboard (Late Night missing?)");
            sGmwfBack.Add(delegate { GmwfDestroy(d); });
            foreach (Sim s in new Sim[] { a, b })
            {
                Dartboard.Team team = new Dartboard.Team();
                team.AddPlayerToTeam(s, d);
                d.Teams.Add(team);
            }
            d.Teams[0].Score = 10;
            d.DoFinishGame(true);
            int winner = GmwfTimes("won 0") == 1 ? 0 : 1;
            GmwfControl("darts: " + string.Join(", ", sGmwfHeard.ToArray()), GmwfCredited(winner, true) == 1);
            sGmwfHeard.Clear();

            // control: rounds nobody has won
            GameObject shoes = GmwfReal(typeof(HorseshoeCourt), "horseshoe", a), hop = GmwfReal(typeof(HopscotchCourt), "hopscotch", a);
            Type ts = typeof(HorseshoeCourt), th = typeof(HopscotchCourt);
            int enough = (int)GmwfGet(null, ts, "kHorseshoesScoreToWin");
            Queue<Sim> throwers = (Queue<Sim>)GmwfGet(shoes, ts, "mPlayerQueue"), hoppers = (Queue<Sim>)GmwfGet(hop, th, "mPlayerQueue");
            throwers.Enqueue(a); throwers.Enqueue(b); hoppers.Enqueue(a); hoppers.Enqueue(b);
            List<Sim> thrown = (List<Sim>)GmwfGet(shoes, ts, "mPlayersWhoHaveThrown"), hopped = (List<Sim>)GmwfGet(hop, th, "mPlayersWhoHaveHopped");
            thrown.Add(a); thrown.Add(b); hopped.Add(a); hopped.Add(b);
            Dictionary<Sim, int> scores = (Dictionary<Sim, int>)GmwfGet(shoes, ts, "mScores");
            scores[a] = 0; scores[b] = 1;
            GmwfMark();
            GmwfRoundOver(ts, shoes, a, 0);
            GmwfRoundOver(th, hop, a);
            GmwfControl("a round nobody has won: " + string.Join(", ", sGmwfHeard.ToArray()), sGmwfHeard.Count == 0 && thrown.Count == 0 && hopped.Count == 0);

            // the pool table: alone, no game laid out (both controls), then a finished game
            PoolTable pool = (PoolTable)GmwfReal(typeof(PoolTable), "pool", a);
            GmwfMark();
            GmwfLastShot(pool, true, a);
            GmwfControl("pool alone: " + string.Join(", ", sGmwfHeard.ToArray()), sGmwfHeard.Count == 1 && GmwfTimes("alone 0") == 1);
            sGmwfHeard.Clear();
            GmwfLastShot(pool, false, a, b);
            GmwfControl("pool without a finished game: " + string.Join(", ", sGmwfHeard.ToArray()), sGmwfHeard.Count == 0);
            GmwfMark();
            winner = GmwfLastShot(pool, true, a, b);
            GmwfGame("SIMULATED: pool", winner, true);

            // both courts: "played with" is right today and sent elsewhere
            thrown.Add(a); thrown.Add(b);
            GmwfRoundOver(ts, shoes, a, enough);
            GmwfGame("horseshoes", 0, false);
            hopped.Add(a); hopped.Add(b);
            ((List<Sim>)GmwfGet(hop, th, "mWinningPlayers")).Add(a);
            GmwfRoundOver(th, hop, a);
            GmwfGame("hopscotch", 0, false);
            GmwfTake();
            if (sGmwfWould + sGmwfFixed != 3) throw new McpException("not one count per game: " + sGmwfWould + " + " + sGmwfFixed);
            yield break;
        }
    }
}
