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
            Dispatcher.Register("hugheldpetwarm_force", GmwfHug);
        }

        const BindingFlags kGmwfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool GmwfCond();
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

        static object GmwfHug(Args a)
        {
            RequireLive();
            return GmwfOp(a, "hugheldpetwarm");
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
            return sw == "gamewonevents" ? GmwfGameRun() : GmwfHugRun();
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

        static IEnumerable<string> GmwfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object GmwfGet(object o, Type t, string f) { return t.GetField(f, kGmwfAll).GetValue(o); }

        static IEnumerable<string> GmwfUntil(string what, float minutes, GmwfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance GmwfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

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

        static bool GmwfQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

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

        static void GmwfTune(Type t, string f, object v)
        {
            FieldInfo i = t.GetField(f, kGmwfAll);
            if (i == null) throw new McpException("setup: " + t.Name + "." + f + " not found");
            object was = i.GetValue(null);
            i.SetValue(null, v);
            sGmwfBack.Add(delegate { i.SetValue(null, was); });
        }

        static void GmwfSet(object o, Type t, string f, object v) { t.GetField(f, kGmwfAll).SetValue(o, v); }

        static InteractionDefinition GmwfDef(Type owner, string order) { return (InteractionDefinition)GmwfGet(null, owner.GetNestedType(order, kGmwfAll), "Singleton"); }

        // EA's order "play with" of one Sim, the other one chosen.
        static InteractionInstance GmwfPlayWith(Type owner, string order, GameObject table, Sim a, Sim b)
        {
            InteractionInstance i = GmwfDef(owner, order).CreateInstance(table, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            i.SelectedObjects = new List<object> { b };
            if (!a.InteractionQueue.Add(i)) throw new McpException("setup: the order was not taken" + FrspWhy(i, a));
            return i;
        }

        static bool GmwfPlaying(PoolTable t, int players)
        {
            return ((List<Sim>)GmwfGet(t, typeof(PoolTable), "mPlayers")).Count == players && Convert.ToInt32(GmwfGet(t, typeof(PoolTable), "mCurrentGameState")) == (int)PoolTable.GameState.Playing;
        }

        // The next shot is the last one of EA's sequence. Returns the winner.
        static int GmwfLastShot(PoolTable t, Sim a)
        {
            PoolTable.GameSequence g = (PoolTable.GameSequence)GmwfGet(t, typeof(PoolTable), "mCurrentGameSequence");
            GmwfSet(t, typeof(PoolTable), "mCurrentSequenceIndex", g.Sequences.Length - 1);
            return ((List<Sim>)GmwfGet(t, typeof(PoolTable), g.TeamAWins ? "mTeamA" : "mTeamB")).Contains(a) ? 0 : 1;
        }

        static bool GmwfIdle(Sim a, Sim b) { return a.InteractionQueue.Count == 0 && b.InteractionQueue.Count == 0; }

        static IEnumerable<string> GmwfStop(Sim a, Sim b)
        {
            a.InteractionQueue.CancelAllInteractions(); b.InteractionQueue.CancelAllInteractions();
            foreach (string w in GmwfUntil("both have left the table", 90f, delegate { return GmwfIdle(a, b); })) yield return w;
        }

        // The code after the last turn of a round, EA's own; it calls the end of the game when somebody has won.
        static void GmwfRoundOver(Type court, GameObject c, Sim last, params object[] args)
        {
            Type turn = court.GetNestedType("TakeTurn", kGmwfAll);
            InteractionInstance i = GmwfDef(court, "TakeTurn").CreateInstance(c, last, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            turn.GetMethod("DoEndOfTurnChecks", kGmwfAll).Invoke(i, args);  // not hooked itself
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
            foreach (string f in new string[] { "mPlayerQueue" })
                foreach (Sim s in new Sim[] { a, b })
                {
                    ((Queue<Sim>)GmwfGet(shoes, ts, f)).Enqueue(s);
                    ((Queue<Sim>)GmwfGet(hop, th, f)).Enqueue(s);
                }
            List<Sim> thrown = (List<Sim>)GmwfGet(shoes, ts, "mPlayersWhoHaveThrown"), hopped = (List<Sim>)GmwfGet(hop, th, "mPlayersWhoHaveHopped");
            thrown.Add(a); thrown.Add(b); hopped.Add(a); hopped.Add(b);
            Dictionary<Sim, int> scores = (Dictionary<Sim, int>)GmwfGet(shoes, ts, "mScores");
            scores[a] = 0; scores[b] = 1;
            GmwfMark();
            GmwfRoundOver(ts, shoes, a, 0);
            GmwfRoundOver(th, hop, a);
            GmwfControl("a round nobody has won: " + string.Join(", ", sGmwfHeard.ToArray()), sGmwfHeard.Count == 0 && thrown.Count == 0 && hopped.Count == 0);

            // the pool table: alone, broken off (both controls)
            PoolTable pool = (PoolTable)GmwfReal(typeof(PoolTable), "pool", a);
            FrspStand(a, pool.Position); FrspStand(b, pool.Position);
            foreach (string w in GmwfRest("both stand at the pool table", 2)) yield return w;
            GmwfMark();
            GmwfOrder(GmwfDef(typeof(PoolTable), "PlayPoolAlone"), pool, a);
            foreach (string w in GmwfUntil("pool alone", 90f, delegate { return GmwfPlaying(pool, 1); })) yield return w;
            GmwfLastShot(pool, a);
            foreach (string w in GmwfUntil("the last shot alone", 90f, delegate { return a.InteractionQueue.Count == 0; })) yield return w;
            GmwfControl("pool alone: " + string.Join(", ", sGmwfHeard.ToArray()), sGmwfHeard.Count == 1 && GmwfTimes("alone 0") == 1);
            sGmwfHeard.Clear();
            GmwfPlayWith(typeof(PoolTable), "PlayPoolWith", pool, a, b);
            foreach (string w in GmwfUntil("the first game of pool", 120f, delegate { return GmwfPlaying(pool, 2); })) yield return w;
            foreach (string w in GmwfStop(a, b)) yield return w;
            GmwfControl("a broken-off game of pool: " + string.Join(", ", sGmwfHeard.ToArray()), sGmwfHeard.Count == 0);

            // the cases
            GmwfMark();
            GmwfPlayWith(typeof(PoolTable), "PlayPoolWith", pool, a, b);
            foreach (string w in GmwfUntil("the second game of pool", 120f, delegate { return GmwfPlaying(pool, 2); })) yield return w;
            winner = GmwfLastShot(pool, a);
            foreach (string w in GmwfUntil("the last shot of pool", 120f, delegate { return GmwfIdle(a, b); })) yield return w;
            GmwfGame("pool", winner, true);

            PingPongTable pong = (PingPongTable)GmwfReal(typeof(PingPongTable), "pong", a);
            FrspStand(a, pong.Position); FrspStand(b, pong.Position);
            foreach (string w in GmwfRest("both stand at the ping pong table", 2)) yield return w;
            GmwfTune(typeof(PingPongTable), "kWinScore", 1);  // a short game
            InteractionInstance match = GmwfPlayWith(typeof(PingPongTable), "PlayPingPong", pong, a, b);
            foreach (string w in GmwfUntil("ping pong", 180f, delegate { return GmwfIdle(a, b); })) yield return w;
            Type to = typeof(PingPongTable).GetNestedType("PlayPingPong", kGmwfAll);
            int x = (int)GmwfGet(match, to, "scoreX"), y = (int)GmwfGet(match, to, "scoreY");
            if (x + y != 1) throw new McpException("setup: the ping pong game did not end (" + x + ":" + y + ")");
            GmwfGame("ping pong", x == 1 ? 0 : 1, true);

            // both courts: "played with" is right today and sent elsewhere
            thrown.Add(a); thrown.Add(b);
            GmwfRoundOver(ts, shoes, a, enough);
            GmwfGame("horseshoes", 0, false);
            hopped.Add(a); hopped.Add(b);
            ((List<Sim>)GmwfGet(hop, th, "mWinningPlayers")).Add(a);
            GmwfRoundOver(th, hop, a);
            GmwfGame("hopscotch", 0, false);
            GmwfTake();
            if (sGmwfWould + sGmwfFixed != 4) throw new McpException("not one count per game: " + sGmwfWould + " + " + sGmwfFixed);
        }

        // ---- hugheldpetwarm

        static Sim GmwfCat(Sim owner)
        {
            SimDescription c = new AdoptCatCreator().CreatePet();
            if (c == null) throw new McpException("setup: EA made no cat (Pets missing?)");
            Household h = owner.Household;
            sGmwfBack.Add(delegate
            {
                if (c.CreatedSim != null) c.CreatedSim.Destroy();
                if (h.Contains(c)) h.Remove(c);
                c.Dispose();
            });
            h.Add(c);
            Sim s = c.Instantiate(owner.Position);
            if (s == null) throw new McpException("setup: the cat did not appear");
            s.Autonomy.IncrementAutonomyDisabled();
            Relationship.Get(owner, s, true).LTR.SetLiking(80f);
            return s;
        }

        static bool GmwfCold(Sim s) { return s.BuffManager.HasElement(BuffNames.SoCold); }

        static void GmwfChill(Sim s)
        {
            s.BuffManager.AddElement(BuffNames.SoCold, Origin.None);
            if (!GmwfCold(s)) throw new McpException("setup: he does not get So Cold (Seasons missing?)");
        }

        // EA's order "hug" for the pet in his arms, to its end.
        static IEnumerable<string> GmwfHugCat(Sim s, Sim cat, string name)
        {
            cat.BuffManager.RemoveElement(BuffNames.LovedPet);
            InteractionInstance i = GmwfOrder(GmwfDef(typeof(Sim), "HugHeldPet"), cat, s);
            foreach (string w in GmwfUntil(name, 60f, delegate { return !GmwfQueued(s, i); })) yield return w;
            if (!cat.BuffManager.HasElement(BuffNames.LovedPet)) throw new McpException("setup: the hug did not happen (" + name + ")");
        }

        static IEnumerable<string> GmwfHugRun()
        {
            sGmwfBack.Add(FrspBack);
            Sim s = GmwfPick(delegate (Sim x) { return x.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Cat); });
            Sim cat = GmwfCat(s);
            sGmwfBack.Add(delegate { if (!s.HasBeenDestroyed) { s.BuffManager.RemoveElement(BuffNames.SoCold); s.BuffManager.RemoveElement(BuffNames.Haunted); } });
            if (LotManager.GetLotAtPoint(s.Position) == null || LotManager.GetLotAtPoint(s.Position).IsWorldLot) FrspStand(s, s.LotHome.EntryPoint());
            FrspStand(cat, s.Position);
            foreach (string w in GmwfRest("both stand together", 2)) yield return w;

            // control: a big dog's hug, EA's own code after it, a sibling that works today
            GmwfMark();
            GmwfChill(s);
            SocialCallback.HugPetAfterCallback(s, cat, null, null, null);
            GmwfControl("after the hug of a big dog So Cold stays: " + GmwfCold(s), !GmwfCold(s));

            InteractionInstance up = GmwfOrder(Sim.PickUpPet.Singleton, cat, s);
            foreach (string w in GmwfUntil("he picks the cat up", 90f, delegate { return s.CarryingPetPosture != null || !GmwfQueued(s, up); })) yield return w;
            foreach (string w in GmwfUntil("the cat is in his arms", 30f, delegate { return !GmwfQueued(s, up); })) yield return w;
            if (s.CarryingPetPosture == null) throw new McpException("setup: the cat is not in his arms");

            // control: he is not cold
            GmwfMark();
            foreach (string w in GmwfHugCat(s, cat, "a hug without So Cold")) yield return w;
            GmwfControl("a hug without So Cold", !GmwfCold(s));

            // the case: cold, and haunted by a ghost that is out, when the world has a grave to take one from
            Urnstone grave = null;
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                if (u.InWorld && u.DeadSimsDescription != null && u.MyGhost == null && !u.DeadSimsDescription.IsPet) { grave = u; break; }
            BuffHaunted.BuffInstanceHaunted haunted = null;
            Sim ghost = null;
            if (grave != null && grave.GhostSpawn(false) && grave.MyGhost != null)
            {
                ghost = grave.MyGhost;
                sGmwfBack.Add(delegate { if (!ghost.HasBeenDestroyed && !GmwfGoing(ghost)) grave.GhostToGrave(); });
                s.BuffManager.AddElement(BuffNames.Haunted, Origin.FromSpell);
                haunted = s.BuffManager.GetElement(BuffNames.Haunted) as BuffHaunted.BuffInstanceHaunted;
                if (haunted != null) haunted.mUrnStone = grave;
                foreach (string w in GmwfUntil("he has shivered at the ghost", 60f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
                if (s.CarryingPetPosture == null) throw new McpException("setup: he has put the cat down");
            }
            GmwfMark();
            GmwfChill(s);
            foreach (string w in GmwfHugCat(s, cat, "the hug of a Sim who is cold")) yield return w;
            bool cold = GmwfCold(s), stays = haunted != null && !ghost.HasBeenDestroyed && !GmwfGoing(ghost);
            GmwfTake();
            sGmwfBug = cold && (haunted == null || stays);
            sGmwfGood = !cold && !stays;
            sGmwfWhat = "after the hug of the cat in his arms: So Cold " + cold + ", " + (haunted == null ? "ghost not tested (no grave or no moodlet)" : "the haunting ghost stays " + stays);
        }

        static bool GmwfGoing(Sim ghost)
        {
            foreach (InteractionInstance i in ghost.InteractionQueue.InteractionList) if (i is Urnstone.ReturnToGrave) return true;
            return false;
        }
    }
}
