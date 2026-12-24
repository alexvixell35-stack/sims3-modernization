using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12276 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs; dartstie also puts one Sim of the household on the list of a board nobody sees.
    public static partial class Handlers
    {
        static void RegisterForceHomeGames()
        {
            Dispatcher.Register("consoletogether_force", delegate (Args a) { return FhgmRun(a, 0); });
            Dispatcher.Register("dartsaccuse_force", delegate (Args a) { return FhgmRun(a, 1); });
            Dispatcher.Register("dartswalk_force", delegate (Args a) { return FhgmRun(a, 2); });
            Dispatcher.Register("dartstie_force", delegate (Args a) { return FhgmRun(a, 3); });
            Dispatcher.Register("horseshoewalk_force", delegate (Args a) { return FhgmRun(a, 4); });
        }

        static readonly string[] kFhgmSwitch = { "consoletogether", "dartsaccuse", "dartswalk", "dartstie", "horseshoewalk" };
        static readonly int[] kFhgmWould = { 115913, 115916, 115919, 115922, 115925 };
        const BindingFlags kFhgmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhgmBase;
        static bool sFhgmSet, sFhgmBad;
        static string sFhgmLine;
        static readonly Sim[] sFhgmSims = new Sim[3];
        static readonly List<GameObject> sFhgmMade = new List<GameObject>();
        static readonly List<KeyValuePair<FieldInfo, object>> sFhgmOld = new List<KeyValuePair<FieldInfo, object>>();
        static int sFhgmWatch;           // number of the running watch; another number ends it
        static float sFhgmMinutes = -1f;  // Sim minutes the walk took, below 0: not back yet
        static bool sFhgmGoesOn, sFhgmNext;  // the other one's game, and his order, right after EA's call
        static string sFhgmFault;
        static readonly string[] kFhgmQueue = { "mInteractionList", "mRunningInteractions", "mCurrentTransitionInteraction", "mBabyOrToddlerTransitionTargetInteraction", "mIsHeadInteractionLocked", "mIsHeadInteractionActive" };
        delegate bool FhgmWalkFn(Sim s);
        delegate void FhgmAfterFn();
        delegate void FhgmPressFn(StateMachineClient smc, IEvent evt);

        // Idle adult human NPCs on a lot; their actions are cancelled.
        static void FhgmPick(int n)
        {
            int got = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (got < n && s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && !s.BuffManager.HasElement(BuffNames.Cheated))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    sFhgmSims[got++] = s;
                }
            if (got < n) throw new McpException("setup: only " + got + " of " + n + " idle adult NPCs on a lot");
        }

        static void FhgmTune(Type t, string f, object v)
        {
            FieldInfo i = t.GetField(f, kFhgmAll);
            if (i == null) throw new McpException("setup: " + t.Name + "." + f + " not found");
            sFhgmOld.Add(new KeyValuePair<FieldInfo, object>(i, i.GetValue(null)));
            i.SetValue(null, v);
        }

        // One from the catalogue, placed near a point (it needs its routing slots).
        static GameObject FhgmReal(Type t, string hint, Vector3 near)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!t.IsInstanceOfType(o) || o is TVWall || o is TVHolographic) { o.Destroy(); continue; }  // an ordinary set that stands
                sFhgmMade.Add(o);
                FrspPlace(o, near, false);
                return o;
            }
            throw new McpException("setup: no " + t.Name + " in the catalogue (pack missing?)");
        }

        static Dartboard FhgmBoard()
        {
            Dartboard d = GlobalFunctions.CreateObjectOutOfWorld("DartboardCheap", ProductVersion.EP3) as Dartboard;
            if (d == null) throw new McpException("setup: no dartboard (Late Night missing?)");
            sFhgmMade.Add(d);
            return d;
        }

        static void FhgmTeam(Dartboard d, Sim s)
        {
            Dartboard.Team t = new Dartboard.Team();
            t.AddPlayerToTeam(s, d);
            d.Teams.Add(t);
        }

        static InteractionInstance FhgmOrder(InteractionDefinition def, IGameObject target, Sim actor)
        {
            return def.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static object FhgmRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhgmSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhgmUndo(); sFhgmSet = true; FhgmPick(part == 1 ? 3 : part == 0 || part == 2 ? 2 : 1); return r; }
            if (op == "undo") { r["undone"] = sFhgmSet; FhgmUndo(); return r; }
            if (!sFhgmSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115927) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhgmBase = (int[])c.Clone(); sFhgmLine = null; sFhgmBad = false; FhgmTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhgmBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part == 0) FhgmPress();
            if (part == 2 || part == 4) FhgmWalked(part);
            int ws = kFhgmWould[part];
            int would = c[ws] - sFhgmBase[ws], fixd = c[ws + 1] - sFhgmBase[ws + 1], err = c[ws + 2] - sFhgmBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFhgmBad ? "BROKEN" : fixd > 0 && would == 0 && !sFhgmBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFhgmLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhgmTrigger(int part)
        {
            Sim one = sFhgmSims[0], two = sFhgmSims[1];
            switch (part)
            {
                case 0:
                {
                    GameObject tv = FhgmReal(typeof(TV), "tv", one.Position);
                    // EA wants the console in the TV's room and within 2 m: it is put down by hand, a metre beside it
                    GameObject box = FhgmReal(typeof(VideoGameSystemBase), "videogamesystem", tv.Position);
                    Vector3 f = tv.ForwardVector;
                    box.SetPosition(tv.Position + new Vector3(f.z, 0f, -f.x));
                    FrspStand(one, tv.Position + f * 2.5f);
                    InteractionInstance play = FhgmOrder(TV.PlayVideoGameSystemOnTV.Singleton, tv, one);
                    if (!one.InteractionQueue.Add(play)) throw new McpException("setup: the order for the console was not taken" + FrspWhy(play, one) + ", console " + (box.Position - tv.Position).Length().ToString("0.0") + " m off in room " + box.RoomId);
                    break;
                }
                case 1: FhgmAccuse(one, two, sFhgmSims[2]); break;
                case 2:
                {
                    Dartboard d = FhgmBoard();
                    d.SetPosition(one.Position + one.ForwardVector * 8f);  // a wall object: put there by hand
                    d.AddToWorld();
                    FhgmTeam(d, one);
                    FhgmTeam(d, two);
                    d.CurrentTeam = d.Teams[0];
                    d.CurrentPlayer = one;
                    FhgmCalledOff(one, d.RouteToThrow, delegate { FhgmEnd(d, one, two); });
                    break;
                }
                case 3: FhgmTie(one); break;
                case 4:
                {
                    GameObject court = FhgmReal(typeof(HorseshoeCourt), "horseshoe", one.Position);
                    Type turn = typeof(HorseshoeCourt).GetNestedType("TakeTurn", kFhgmAll);
                    InteractionInstance throws = FhgmOrder((InteractionDefinition)turn.GetField("Singleton", kFhgmAll).GetValue(null), court, one);
                    FhgmCalledOff(one, (FhgmWalkFn)Delegate.CreateDelegate(typeof(FhgmWalkFn), throws, turn.GetMethod("RouteToStart", kFhgmAll)), null);  // bind-ok: EA's concrete method
                    break;
                }
            }
        }

        // The second press of the remote: EA's own step, for a Sim who found the TV off while the first one was starting.
        static void FhgmPress()
        {
            Sim one = sFhgmSims[0], two = sFhgmSims[1];
            TV tv = (TV)sFhgmMade[0];
            List<Sim> list = (List<Sim>)typeof(TV).GetField("mSimsPlayingVideoGameSystem", kFhgmAll).GetValue(tv);
            if (!list.Contains(one) || !(one.CurrentInteraction is TV.PlayVideoGameSystemOnTV))
                throw new McpException("setup: the first Sim is not playing yet (no verdict), he does " + (one.CurrentInteraction == null ? "nothing" : one.CurrentInteraction.GetType().Name));
            ((FhgmPressFn)Delegate.CreateDelegate(typeof(FhgmPressFn), FhgmOrder(TV.PlayVideoGameSystemOnTV.Singleton, tv, two), typeof(TV.PlayVideoGameSystemOnTV).GetMethod("SwitchToVideoGameChannel", kFhgmAll)))(null, null);  // bind-ok: EA's concrete method
            sFhgmBad = !list.Contains(one);
            sFhgmLine = "a second Sim presses the remote for the console: the first one is still on the list of players " + !sFhgmBad;
            list.Remove(two);  // he does not really play
        }

        // Two teams with equal points at a rigged board, the rigger is somewhere else. Control: he plays and has thrown.
        static void FhgmAccuse(Sim one, Sim two, Sim rigger)
        {
            FhgmTune(typeof(Dartboard), "kChanceForCheatedBuff", 100f);
            FhgmTune(typeof(Dartboard), "kChanceForAccusationOfCheating", 0f);  // nobody is sent across the town
            Dartboard d = FhgmBoard();
            FhgmTeam(d, one); FhgmTeam(d, two);
            d.CheatingSim = rigger;
            d.CheatingHasOccurred = false;
            d.DoFinishGame(true);
            bool felt = one.BuffManager.HasElement(BuffNames.Cheated) || two.BuffManager.HasElement(BuffNames.Cheated);
            if (d.CheatingSim != rigger) throw new McpException("control: the board is no longer rigged");
            one.BuffManager.RemoveElement(BuffNames.Cheated); two.BuffManager.RemoveElement(BuffNames.Cheated);
            d.Players.Clear();
            FhgmTeam(d, one); FhgmTeam(d, rigger);
            d.CheatingHasOccurred = true;
            d.DoFinishGame(true);
            if (!one.BuffManager.HasElement(BuffNames.Cheated)) throw new McpException("control: with the rigger in the game nobody feels cheated");
            sFhgmBad = felt;
            sFhgmLine = "rigged dartboard, the rigger does not play: the players feel cheated " + felt + " (control, he plays: True)";
        }

        // A tie between a Sim of the household and an NPC: the NPC comes after the one who gets the message.
        static void FhgmTie(Sim npc)
        {
            Sim mine = null;
            foreach (Sim s in Household.ActiveHousehold.Sims) if (s != null && s.IsHuman && s.IsSelectable && s.SimDescription.YoungAdultOrAbove) { mine = s; break; }
            if (mine == null) throw new McpException("setup: no grown Sim of the household at home");
            Dartboard d = FhgmBoard();
            FhgmTeam(d, mine); FhgmTeam(d, npc);
            int first = 0, second = 0;
            EventListener e1 = EventTracker.AddListener(EventTypeId.kPlayDarts, delegate (Event e) { first++; return ListenerAction.Keep; }, mine);
            EventListener e2 = EventTracker.AddListener(EventTypeId.kPlayDarts, delegate (Event e) { second++; return ListenerAction.Keep; }, npc);
            try { d.DoFinishGame(true); }
            finally { EventTracker.RemoveListener(e1); EventTracker.RemoveListener(e2); }
            if (first != 1 || second > 1) throw new McpException("control: events of the first player " + first + ", of the second " + second + " (wanted 1, and 0 or 1)");
            sFhgmBad = second == 0;
            sFhgmLine = "a tie at darts, credited games: first player " + first + ", second player " + second;
        }

        // EA's own walk, called for a Sim who is cancelled. The call comes from a task of ours: there EA's DoRoute gives up at once, so
        // nobody walks, and only the tries and the pauses are left. after: what EA does when the walk has failed.
        static void FhgmCalledOff(Sim s, FhgmWalkFn walk, FhgmAfterFn after)
        {
            int me = ++sFhgmWatch;
            sFhgmMinutes = -1f; sFhgmGoesOn = false; sFhgmFault = null;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try
                {
                    s.AddExitReason(ExitReason.UserCanceled);
                    DateAndTime since = SimClock.CurrentTime();
                    bool there = walk(s);
                    float took = SimClock.ElapsedTime(TimeUnit.Minutes, since);
                    if (me != sFhgmWatch) return;
                    if (there) throw new McpException("the cancelled Sim got there");
                    if (after != null) after();
                    sFhgmMinutes = took;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { if (me == sFhgmWatch) sFhgmFault = e is McpException ? e.Message : e.GetType().Name; }
                finally { if (!s.HasBeenDestroyed) s.RemoveExitReason(ExitReason.UserCanceled); }
            }));
            // what he does by himself in the meantime would wipe the cancel out
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                while (me == sFhgmWatch && sFhgmMinutes < 0f && sFhgmFault == null && !s.HasBeenDestroyed)
                {
                    if (!s.HasExitReason(ExitReason.UserCanceled)) s.AddExitReason(ExitReason.UserCanceled);
                    Simulator.Sleep(0);
                }
            }));
        }

        // EA's call after a failed walk, while the order to throw counts as the one he is doing. The queues and exit reasons of both are laid
        // aside for the call (no pause in it) and put back, so the next thrower's order is not carried out either.
        static void FhgmEnd(Dartboard d, Sim one, Sim two)
        {
            Sim[] both = { one, two };
            FieldInfo why = typeof(Sim).GetField("mExitReason", kFhgmAll);
            FieldInfo[] f = new FieldInfo[kFhgmQueue.Length];
            for (int i = 0; i < f.Length; i++)
            {
                f[i] = typeof(InteractionQueue).GetField(kFhgmQueue[i], kFhgmAll);
                if (f[i] == null) throw new McpException("setup: InteractionQueue." + kFhgmQueue[i] + " not found");
            }
            if (why == null) throw new McpException("setup: Sim.mExitReason not found");
            object[,] had = new object[2, f.Length];
            object[] reason = new object[2];
            for (int k = 0; k < 2; k++)
            {
                reason[k] = why.GetValue(both[k]);
                for (int i = 0; i < f.Length; i++) had[k, i] = f[i].GetValue(both[k].InteractionQueue);
            }
            try
            {
                InteractionInstance turn = FhgmOrder(Dartboard.TakeTurnThrowingDarts.Singleton, d, one);
                for (int k = 0; k < 2; k++)
                {
                    InteractionQueue q = both[k].InteractionQueue;
                    List<InteractionInstance> list = new List<InteractionInstance>();
                    if (k == 0) list.Add(turn);
                    f[0].SetValue(q, list); f[1].SetValue(q, new Stack<InteractionInstance>()); f[2].SetValue(q, null); f[3].SetValue(q, null);
                    f[4].SetValue(q, k == 0); f[5].SetValue(q, k == 0);
                }
                if (one.CurrentInteraction != turn) throw new McpException("setup: the order to throw does not count as the one he is doing");
                d.DoFinishGame(false);
                sFhgmGoesOn = d.GetTeam(two) != null && d.GetTeam(one) == null && d.CurrentPlayer == two;
                sFhgmNext = ((List<InteractionInstance>)f[0].GetValue(two.InteractionQueue)).Count > 0;
            }
            finally
            {
                for (int k = 0; k < 2; k++)
                {
                    for (int i = 0; i < f.Length; i++) f[i].SetValue(both[k].InteractionQueue, had[k, i]);
                    why.SetValue(both[k], reason[k]);
                    both[k].InteractionQueue.FireQueueChanged();
                }
            }
        }

        static void FhgmWalked(int part)
        {
            if (sFhgmFault != null) throw new McpException("setup (no verdict): " + sFhgmFault);
            if (sFhgmMinutes < 0f) throw new McpException("setup: EA's walk has not come back yet (no verdict)");
            bool late = sFhgmMinutes >= 6f;  // EA waits three times three minutes
            sFhgmBad = late;
            sFhgmLine = "cancelled before the walk (simulated): held up for more than six minutes " + late + " (" + sFhgmMinutes.ToString("0.0") + ")";
            if (part != 2) return;
            bool on = sFhgmGoesOn;
            sFhgmBad = late && !on;
            sFhgmLine += ", the other one's game goes on " + on + (on ? ", his order to throw is queued " + sFhgmNext : "");
            if (late == on) throw new McpException("only one of the two: " + sFhgmLine);
        }

        static void FhgmUndo()
        {
            sFhgmWatch++;
            for (int k = sFhgmOld.Count - 1; k >= 0; k--) sFhgmOld[k].Key.SetValue(null, sFhgmOld[k].Value);
            sFhgmOld.Clear();
            foreach (GameObject o in sFhgmMade)
            {
                Dartboard d = o as Dartboard;
                if (d == null) continue;
                d.Teams.Clear(); d.Players.Clear(); d.CurrentTeam = null; d.CurrentPlayer = null; d.CheatingSim = null;
            }
            for (int k = 0; k < sFhgmSims.Length; k++)
            {
                Sim s = sFhgmSims[k];
                if (s != null && !s.HasBeenDestroyed)
                {
                    if (sFhgmMade.Count > 0) s.InteractionQueue.CancelAllInteractions();
                    s.BuffManager.RemoveElement(BuffNames.Cheated);  // only Sims without it are picked
                }
                sFhgmSims[k] = null;
            }
            foreach (GameObject o in sFhgmMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            FrspBack();
            sFhgmMade.Clear();
            sFhgmSet = false; sFhgmBase = null; sFhgmLine = null;
        }
    }
}
