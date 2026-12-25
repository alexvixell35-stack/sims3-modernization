using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/12324, on the course of ForceWaitCancelHandlers.cs (ops start, step, read, undo). Every order is EA's own, made with
    // Definition.CreateInstance; the waiting one is added and cancelled in one step (boardkeep, djsocialkeep: SIMULATED, no queue). A switch with two cases runs both and needs both.
    public static partial class Handlers
    {
        static void RegisterForceWaitCancelTwo()
        {
            Dispatcher.Register("poolkeep_force", WctPoolkeep);
            Dispatcher.Register("sparkeep_force", WctSparkeep);
            Dispatcher.Register("pingpongkeep_force", WctPingpongkeep);
            Dispatcher.Register("boardkeep_force", WctBoardkeep);
            Dispatcher.Register("djsocialkeep_force", WctDjsocialkeep);
            Dispatcher.Register("icecreamkeep_force", WctIcecreamkeep);
        }

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object WctPoolkeep(Args a) { RequireLive(); return WcfOp(a, "poolkeep"); }
        static object WctSparkeep(Args a) { RequireLive(); return WcfOp(a, "sparkeep"); }
        static object WctPingpongkeep(Args a) { RequireLive(); return WcfOp(a, "pingpongkeep"); }
        static object WctBoardkeep(Args a) { RequireLive(); return WcfOp(a, "boardkeep"); }
        static object WctDjsocialkeep(Args a) { RequireLive(); return WcfOp(a, "djsocialkeep"); }
        static object WctIcecreamkeep(Args a) { RequireLive(); return WcfOp(a, "icecreamkeep"); }

        static readonly string[] sWctNames = { "poolkeep", "sparkeep", "pingpongkeep", "boardkeep", "djsocialkeep", "icecreamkeep" };  // three slots each from 116996

        // null: not one of this file
        static IEnumerable<string> WctRunOf(string sw)
        {
            switch (sw)
            {
                case "poolkeep": return WctBoth(WctGame(), WctTrick);
                case "sparkeep": return WctSpar();
                case "pingpongkeep": return WctPing();
                case "boardkeep": return WctBoard();
                case "djsocialkeep": return WctSocial();
                case "icecreamkeep": return WctBoth(WctServed(), WctHand);
                default: return null;
            }
        }

        delegate IEnumerable<string> WctRun();

        // Two cases one after the other; the verdict needs the same result in both.
        static IEnumerable<string> WctBoth(IEnumerable<string> one, WctRun two)
        {
            foreach (string w in one) yield return w;
            bool bug = sWcfBug, good = sWcfGood;
            int would = sWcfWould, done = sWcfFixed;
            string what = sWcfWhat;
            foreach (string w in two()) yield return w;
            if (would + done != 1 || sWcfWould + sWcfFixed != 1) throw new McpException("each case must be counted once: " + would + "/" + done + ", " + sWcfWould + "/" + sWcfFixed);
            sWcfBug &= bug; sWcfGood &= good; sWcfWould += would; sWcfFixed += done;
            sWcfWhat = what + "; " + sWcfWhat;
        }

        static PoolTable sWctTable;
        static Sim sWctA, sWctB;
        static IceCreamTruck sWctTruck;

        // ---- poolkeep ----------------------------------------------------------------------------------------------------

        static IEnumerable<string> WctGame()
        {
            Sim a = sWctA = WcfPick(), b = sWctB = WcfPick();
            PoolTable t = sWctTable = (PoolTable)WcfMake("PoolTable", 0x98D15E, 0x58000000, null);
            sWcfBack.Add(delegate { sWctTable = null; sWctA = sWctB = null; });
            Type game = WcfInner(typeof(PoolTable), "PlayPool");
            InteractionDefinition def = WcfDef(game);
            WcfStand(a, t, 5f); WcfStand(b, t, 5f);
            WcfOrder(def, t, a);
            InteractionInstance first = WcfOrder(def, t, b);
            List<Sim> players = null;
            WcfCond plays = delegate
            {
                players = (List<Sim>)WcfGet(t, typeof(PoolTable), "mPlayers");
                return players.Contains(b) && (PoolTable.GameState)WcfGet(t, typeof(PoolTable), "mCurrentGameState") == PoolTable.GameState.Playing;
            };
            foreach (string w in WcfKeep("pool game", b, first, delegate { return plays() && players.Contains(a); }, b, delegate { return WcfOrder(def, t, b); }, plays,
                delegate { return !((List<Sim>)WcfGet(t, typeof(PoolTable), "mPlayers")).Contains(b); }, 90f)) yield return w;
            a.InteractionQueue.CancelAllInteractions();
            foreach (string w in WcfUntil("pool game: the table gets free", 60f, delegate { return a.InteractionQueue.IsInteractionQueueEmpty() && !t.InUse; })) yield return w;
        }

        static IEnumerable<string> WctTrick()
        {
            PoolTable t = sWctTable;
            Type trick = WcfInner(typeof(PoolTable), "PracticeTrickShot");
            InteractionDefinition def = (InteractionDefinition)Activator.CreateInstance(WcfInner(trick, "Definition"), kWcfAll & ~System.Reflection.BindingFlags.Static, null, new object[] { PoolTable.TrickShot.AllTricks[0] }, null);
            InteractionDefinition play = WcfDef(WcfInner(typeof(PoolTable), "PlayPool"));
            WcfCond cup = delegate { return (ObjectGuid)WcfGet(t, typeof(PoolTable), "mCup") != ObjectGuid.InvalidObjectGuid; };
            Sim a = sWctA, b = sWctB;
            return WcfKeep("trick shots", a, WcfOrder(def, t, a), delegate { return cup() && WcfUses(t, a); }, b, delegate { return WcfOrder(play, t, b); }, cup, delegate { return !cup(); }, 90f);
        }

        // ---- sparkeep ----------------------------------------------------------------------------------------------------

        static IEnumerable<string> WctSpar()
        {
            Sim a = WcfPick(), b = WcfPick();
            GameObject dummy = WcfMake("TrainingDummy", 0x9896A8, 0x08000000, null);
            WcfStand(a, dummy, 5f); WcfStand(b, dummy, 8f);
            InteractionDefinition spar = WcfDef(WcfInner(typeof(MartialArts), "Spar"));
            WcfCond gains = delegate { Skill s = a.SkillManager.GetElement(SkillNames.Athletic); return s != null && s.SkillGainRate > 0f; };
            InteractionInstance first = WcfOrder(WcfDef(WcfInner(typeof(TrainingDummy), "Practice")), dummy, a);
            // the one who wants to spar is not the one who trains: EA's body stops the gain of both
            return WcfKeep("training dummy", a, first, gains, b, delegate { return WcfOrder(spar, a, b); }, gains, delegate { return !gains(); }, 90f);
        }

        // ---- pingpongkeep ------------------------------------------------------------------------------------------------

        static IEnumerable<string> WctPing()
        {
            Sim a = WcfPick(), b = WcfPick();
            PingPongTable t = (PingPongTable)WcfMake("PingPongTable", 0x98DAE4, 0x88000000, null);
            WcfStand(a, t, 5f); WcfStand(b, t, 5f);
            InteractionDefinition def = WcfDef(WcfInner(typeof(PingPongTable), "PlayPingPong"));
            InteractionInstance first = WcfOrder(def, t, a);
            first.SelectedObjects = new List<object>(new object[] { b });  // what the player picks in the list of Sims
            WcfCond score = delegate { return WcfGet(t, typeof(PingPongTable), "mXScoreVfxBack") != null; };
            return WcfKeep("ping pong", a, first, delegate { return score() && WcfUses(t, a) && WcfUses(t, b); }, a, delegate { return WcfOrder(def, t, a); },
                delegate { return score() && WcfUses(t, a); }, delegate { return !score() && !WcfUses(t, a) && !WcfUses(t, b); }, 90f);
        }

        // ---- boardkeep ---------------------------------------------------------------------------------------------------

        delegate void WctVoid();

        // EA's own order, never put into a queue: only its clean-up is called.
        static InteractionInstance WctOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null) throw new McpException("EA makes no instance of the order");
            return i;
        }

        // SIMULATED, all in one command: EA's queue takes no second order once the board breaker is in use, so the waiting order must be older than
        // the first strike. The running order is put at the head of its Sim's queue by hand, with a board and the call to watchers made by EA's own
        // methods; then the clean-up of the waiting one is called, as the queue does when an order is cancelled.
        static IEnumerable<string> WctBoard()
        {
            Sim a = WcfPick(), b = WcfPick();
            GameObject t = WcfMake("BoardBreaker", 0x9896AA, 0x08000000, null);
            InteractionDefinition def = WcfDef(WcfInner(typeof(BoardBreaker), "Practice"));
            Slot slot = ((Slot[])WcfGet(null, typeof(BoardBreaker), "mRegularContainmentSlots"))[0];
            WctVoid call = (WctVoid)Delegate.CreateDelegate(typeof(WctVoid), t, typeof(BoardBreaker).GetMethod("StartBroadcast", kWcfAll));  // bind-ok: EA's concrete method
            WcfCond calls = delegate { return WcfGet(t, typeof(BoardBreaker), "mWatchBroadcaster") != null; };
            InteractionInstance first = WctOrder(def, t, a), second = WctOrder(def, t, b);
            System.Reflection.FieldInfo list = typeof(InteractionQueue).GetField("mInteractionList", kWcfAll), active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kWcfAll);
            object listWas = list.GetValue(a.InteractionQueue), activeWas = active.GetValue(a.InteractionQueue);
            GameObject board = null;
            // EA takes a board off its slot at once; the game removes the object itself later
            WcfCond stands = delegate { return !board.HasBeenDestroyed && t.GetContainedObject(slot) == (IGameObject)board; };
            bool kept;
            try
            {
                list.SetValue(a.InteractionQueue, new List<InteractionInstance>(new InteractionInstance[] { first }));
                active.SetValue(a.InteractionQueue, true);
                t.AddToUseList(a);
                board = WctBoardOn(t, slot);
                call();
                if (!calls()) throw new McpException("EA started no call to watchers");
                WcfMark();
                second.Cleanup();
                WcfTake();
                kept = stands() && calls();
                if (!kept && (stands() || calls())) throw new McpException("only one of the two is gone: board there " + stands() + ", call to watchers " + calls());
                // control: the clean-up of the order that had begun takes both away in either arm
                if (!kept) { board = WctBoardOn(t, slot); call(); }
                WcfMark();
                first.InteractionStartedAt = SimClock.CurrentTime();
                first.Cleanup();
                WcfControl("the order that had begun clears the board breaker", !stands() && !calls());
            }
            finally
            {
                list.SetValue(a.InteractionQueue, listWas);
                active.SetValue(a.InteractionQueue, activeWas);
                t.RemoveFromUseList(a);
                WcfDestroy(board);
            }
            sWcfBug = !kept;
            sWcfGood = kept;
            sWcfWhat = "SIMULATED, board breaker: clean-up of a waiting order while another Sim's order runs, board and call to watchers kept " + kept + ", gone after the clean-up of the running one True";
            yield break;
        }

        static GameObject WctBoardOn(GameObject t, Slot slot)
        {
            GameObject o = GlobalFunctions.CreateObjectParentedToSlot("BoardBreakerBoard", t, slot) as GameObject;
            if (o == null || t.GetContainedObject(slot) != (IGameObject)o) throw new McpException("no board on the board breaker");
            return o;
        }

        // ---- djsocialkeep ------------------------------------------------------------------------------------------------

        // SIMULATED: the orders are EA's, but never in a queue (EA's menu test wants a DJ skill); their clean-up is called, as the queue does on a cancel.
        static IEnumerable<string> WctSocial()
        {
            Sim a = WcfPick(), b = WcfPick();
            Type[] kinds = { typeof(Sim.GiveTrackMix), typeof(Sim.SellRemixAlbum), typeof(Sim.TalkAboutDJSkill) };
            string[] times = { "mLastGiveTrackMixTimes", "mLastSellRemixAlbumTimes", "mLastTalkAboutDJSkillTimes" };
            ulong from = a.SimDescription.SimDescriptionId, to = b.SimDescription.SimDescriptionId;
            int noted = 0;
            WcfMark();
            for (int k = 0; k < 3; k++)
            {
                Dictionary<ulong, Dictionary<ulong, DateAndTime>> all = (Dictionary<ulong, Dictionary<ulong, DateAndTime>>)WcfGet(null, kinds[k], times[k]);
                if (all.ContainsKey(from)) throw new McpException("the test Sim has a time noted already");
                sWcfBack.Add(delegate { all.Remove(from); });
                WctOrder(WcfDef(kinds[k]), b, a).Cleanup();
                if (all.ContainsKey(from) && all[from].ContainsKey(to)) noted++;
                all.Remove(from);
            }
            WcfTake();
            WcfMark();
            for (int k = 0; k < 3; k++)
            {
                // control: the same order with the start time set by hand, as if it had begun, still starts the wait time
                Dictionary<ulong, Dictionary<ulong, DateAndTime>> all = (Dictionary<ulong, Dictionary<ulong, DateAndTime>>)WcfGet(null, kinds[k], times[k]);
                InteractionInstance begun = WctOrder(WcfDef(kinds[k]), b, a);
                begun.InteractionStartedAt = SimClock.CurrentTime();
                begun.Cleanup();
                WcfControl(kinds[k].Name + " that had begun", all.ContainsKey(from) && all[from].ContainsKey(to));
                all.Remove(from);
            }
            sWcfBug = noted == 3;
            sWcfGood = noted == 0;
            sWcfWhat = "SIMULATED, DJ socials: clean-up of three orders that never began, wait time started for " + noted + ", started for all three when they had begun True";
            yield break;
        }

        // ---- icecreamkeep ------------------------------------------------------------------------------------------------

        static IEnumerable<string> WctServed()
        {
            Sim a = sWctA = WcfPick(), b = sWctB = WcfPick();
            GameObject made = GlobalFunctions.CreateObjectOutOfWorld("carTruckIceCream", ProductVersion.EP5, "Sims3.Gameplay.Objects.Vehicles.IceCreamTruck", null) as GameObject;  // as EA's manager makes it
            if (made != null) sWcfBack.Add(delegate { WcfDestroy(made); });
            IceCreamTruck t = sWctTruck = made as IceCreamTruck;
            if (t == null) throw new McpException("the game makes no ice cream truck (Pets not installed)");
            sWcfBack.Add(delegate { sWctTruck = null; sWctA = sWctB = null; });
            WcfPut(t, "IceCreamTruck", null);
            WcfStand(a, t, 15f); WcfStand(b, t, 8f);  // our own numbers: the walk must last longer than the five minutes
            InteractionDefinition def = WcfDef(WcfInner(typeof(IceCreamTruck), "OrderIceCream"));
            WcfCond served = delegate { return t.Flagged; };
            return WcfKeep("another Sim served", a, WcfOrder(def, t, a), served, b, delegate { return WcfOrder(def, t, b); }, served, delegate { return !t.Flagged; }, 60f);
        }

        static IEnumerable<string> WctHand()
        {
            Sim a = sWctA;
            IceCreamTruck t = sWctTruck;
            InteractionDefinition def = WcfDef(WcfInner(typeof(IceCreamTruck), "OrderIceCream"));
            InteractionInstance buy = WcfOrder(def, t, a), eat = null;
            IGameObject ice = null;
            foreach (string w in WcfUntil("the Sim buys ice cream", 120f, delegate
            {
                foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i is IceCreamItem.EatIceCreamMorsel) eat = i;
                ice = a.GetObjectInRightHand();
                if (eat == null && !WcfQueued(a, buy)) throw new McpException("the Sim bought nothing");
                return eat != null && ice != null;
            })) yield return w;
            sWcfBack.Add(delegate { WcfDestroy(ice as GameObject); });
            GameObject cone = (GameObject)ice;
            // EA decides what a Sim does with the rest of his ice cream when "eat" is cancelled: the control asks only that the order ends
            foreach (string w in WcfKeep("ice cream in the hand", a, eat, delegate { return a.GetObjectInRightHand() == ice; }, a, delegate { return WcfOrder(def, t, a); },
                delegate { return !cone.HasBeenDestroyed && a.GetObjectInRightHand() == ice; }, delegate { return !WcfQueued(a, eat); }, 60f)) yield return w;
        }
    }
}
