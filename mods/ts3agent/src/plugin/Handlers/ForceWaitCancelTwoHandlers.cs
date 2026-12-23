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
    // Definition.CreateInstance; the waiting one is added and cancelled in one step. A switch with two cases runs both and needs both.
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

        static IEnumerable<string> WctBoard()
        {
            Sim a = WcfPick(), b = WcfPick();
            GameObject t = WcfMake("BoardBreaker", 0x9896AA, 0x08000000, null);
            Type order = WcfInner(typeof(BoardBreaker), "Practice");
            foreach (Sim s in new Sim[] { a, b })
            {
                Sim me = s;
                bool had = me.SkillManager.GetElement(SkillNames.MartialArts) != null;
                Skill art = me.SkillManager.AddElement(SkillNames.MartialArts);
                if (!had) sWcfBack.Add(delegate { if (!me.HasBeenDestroyed) me.SkillManager.RemoveElement(SkillNames.MartialArts); });
                WcfSet(art, typeof(MartialArts), "mbCanUseBoardBreaker", true);  // set by hand: the level that opens the board breaker
                WcfStand(me, t, 5f);
            }
            InteractionDefinition def = (InteractionDefinition)Activator.CreateInstance(WcfInner(order, "Definition"), kWcfAll & ~System.Reflection.BindingFlags.Static, null, new object[] { "board", new string[0], MartialArts.BoardType.FoamBoard }, null);
            Slot[] slots = (Slot[])WcfGet(null, typeof(BoardBreaker), "mRegularContainmentSlots");
            WcfCond boards = delegate { foreach (Slot s in slots) if (t.GetContainedObject(s) != null) return true; return false; };
            WcfCond calls = delegate { return WcfGet(t, typeof(BoardBreaker), "mWatchBroadcaster") != null; };
            return WcfKeep("board breaker", a, WcfOrder(def, t, a), delegate { return boards() && calls() && WcfUses(t, a); }, b, delegate { return WcfOrder(def, t, b); },
                delegate { return boards() && calls(); }, delegate { return !boards() && !calls(); }, 90f);
        }

        // ---- djsocialkeep ------------------------------------------------------------------------------------------------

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
                InteractionDefinition def = WcfDef(kinds[k]);
                WcfAddCancel(a, delegate { return WcfOrder(def, b, a); });
                if (all.ContainsKey(from) && all[from].ContainsKey(to)) noted++;
                all.Remove(from);
            }
            WcfTake();
            WcfMark();
            for (int k = 0; k < 3; k++)
            {
                // control: the same order with the start time set by hand, as if it had begun, still starts the wait time
                Dictionary<ulong, Dictionary<ulong, DateAndTime>> all = (Dictionary<ulong, Dictionary<ulong, DateAndTime>>)WcfGet(null, kinds[k], times[k]);
                InteractionInstance begun = WcfOrder(WcfDef(kinds[k]), b, a);
                begun.InteractionStartedAt = SimClock.CurrentTime();
                a.InteractionQueue.CancelInteraction(begun.Id);
                WcfControl(kinds[k].Name + " that had begun", all.ContainsKey(from) && all[from].ContainsKey(to));
                all.Remove(from);
            }
            sWcfBug = noted == 3;
            sWcfGood = noted == 0;
            sWcfWhat = "DJ socials: three waiting orders cancelled, wait time started for " + noted + ", started for all three when they had begun True";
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
