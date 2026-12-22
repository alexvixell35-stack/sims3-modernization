using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Fewer clicks on an adventure (docs/10704). Two switches, both ON by default. No tuning value changes: the day's number of offers,
    // EA's own pick and EA's own orders. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   boardnext     [94120-94122] a refused offer at the adventure board (or the board at university) is followed by the next one
    //   treasuresweep [94123-94125] after a player's Collect in a tomb room the Sim takes the other loose treasure of that room too
    public static partial class Fixes
    {
        const int kTqsBoard = 94120, kTqsSweep = 94123;

        const BindingFlags kTqsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TqsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TqsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TqsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TqsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sTqsWa = typeof(PostBoxJobBoard).GetNestedType("CheckTheBoard", kTqsAll), sTqsUni = typeof(PostBoxJobBoard).GetNestedType("CheckTheBoardEP9", kTqsAll);
        static readonly FieldInfo sTqsOpen = typeof(PostBoxJobBoard).GetField("mAvailableJobs", kTqsAll), sTqsTaken = typeof(PostBoxJobBoard).GetField("mTakenJobs", kTqsAll), sTqsLast = typeof(PostBoxJobBoard).GetField("mIndexOfLastChosen", kTqsAll),
            sTqsOn = typeof(TreasureSpawnPoint).GetField("mSpawnedTreasure", kTqsAll);

        static void ApplyTripQuest()
        {
            if (ShortcutOn("boardnext") && TqsHave("boardnext", sTqsWa, "PostBoxJobBoard.CheckTheBoard") && TqsHave("boardnext", sTqsUni, "PostBoxJobBoard.CheckTheBoardEP9") && TqsHave("boardnext", sTqsOpen, "PostBoxJobBoard.mAvailableJobs")
                && TqsHave("boardnext", sTqsTaken, "PostBoxJobBoard.mTakenJobs") && TqsHave("boardnext", sTqsLast, "PostBoxJobBoard.mIndexOfLastChosen"))
            {
                Patch(sTqsWa, "Run", Type.EmptyTypes, typeof(TqsWaHook), "RunHook", "RunOrig");
                Patch(sTqsUni, "Run", Type.EmptyTypes, typeof(TqsUniHook), "RunHook", "RunOrig");
                Patch(typeof(OpportunityDialog), "OnButtonClick", new Type[] { typeof(WindowBase), typeof(UIButtonClickEventArgs) }, typeof(TqsClickHook), "ClickHook", "ClickOrig");
            }
            if (ShortcutOn("treasuresweep") && TqsHave("treasuresweep", sTqsOn, "TreasureSpawnPoint.mSpawnedTreasure"))
            {
                Patch(typeof(AncientCoinPile.Collect), "Run", Type.EmptyTypes, typeof(TqsCoinHook), "RunHook", "RunOrig");
                Patch(typeof(TreasureSpawnPoint.PickupTreasure), "Run", Type.EmptyTypes, typeof(TqsPickHook), "RunHook", "RunOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May one more offer come? refused: with the button, not by closing the window. shown: offers of this visit.
        internal static bool TqsMore(bool refused, bool stopped, int shown, int perDay) { return refused && !stopped && shown < perDay; }

        // Goes the Sim on? Only after a player's order that worked, with nothing else waiting.
        internal static bool TqsGoesOn(bool done, bool autonomous, bool played, bool stopped, int waiting) { return done && !autonomous && played && !stopped && waiting == 0; }

        // ---- boardnext --------------------------------------------------------------------------------------------------

        static bool sTqsRefused;  // the last offer was refused with its button

        public class TqsClickHook
        {
            public void ClickHook(WindowBase sender, UIButtonClickEventArgs eventArgs)
            {
                sTqsRefused = eventArgs != null && eventArgs.ButtonID == 3;  // 2 is accept; Esc ends the window without a click
                ClickOrig(sender, eventArgs);
            }
            public void ClickOrig(WindowBase sender, UIButtonClickEventArgs eventArgs) { }
        }

        public class TqsWaHook
        {
            public bool RunHook()
            {
                sTqsRefused = false;
                bool r = RunOrig();
                if (r && sTqsRefused) TqsOffers((InteractionInstance)(object)this, OpportunityAvailability.JobBoard, OpportunityCategory.None);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class TqsUniHook
        {
            public bool RunHook()
            {
                sTqsRefused = false;
                bool r = RunOrig();
                if (r && sTqsRefused) TqsOffers((InteractionInstance)(object)this, OpportunityAvailability.JobBoardAndPhone, TqsKind((InteractionInstance)(object)this));
                return r;
            }
            public bool RunOrig() { return false; }
        }

        static OpportunityCategory TqsKind(InteractionInstance i)
        {
            FieldInfo f = i.InteractionDefinition.GetType().GetField("mOppName", kTqsAll);
            return f != null ? (OpportunityCategory)f.GetValue(i.InteractionDefinition) : OpportunityCategory.None;
        }

        // The board's own pick: a new one while the day's number allows it, else the next of those already on the board.
        static OpportunityNames TqsPick(Sim s, PostBoxJobBoard board, OpportunityAvailability where, OpportunityCategory kind, int perDay, List<OpportunityNames> seen)
        {
            List<OpportunityNames> open = (List<OpportunityNames>)sTqsOpen.GetValue(board), taken = (List<OpportunityNames>)sTqsTaken.GetValue(board);
            if (taken.Count >= perDay) return OpportunityNames.Undefined;
            if (open.Count + taken.Count < perDay)
            {
                Opportunity o = OpportunityManager.GetRandomOpportunityForSim(s, where, open, kind);
                if (o != null && !seen.Contains(o.Guid))
                {
                    open.Add(o.Guid);
                    sTqsLast.SetValue(board, open.Count - 1);
                    return o.Guid;
                }
            }
            for (int i = 0; i < open.Count; i++)
            {
                int at = ((int)sTqsLast.GetValue(board) + 1 + i) % open.Count;
                if (seen.Contains(open[at]) || !s.OpportunityManager.IsOpportunityAvailable(open[at]) || (kind != OpportunityCategory.None && !s.OpportunityManager.IsOpportunityCategory(open[at], kind))) continue;
                sTqsLast.SetValue(board, at);
                return open[at];
            }
            return OpportunityNames.Undefined;
        }

        static void TqsOffers(InteractionInstance order, OpportunityAvailability where, OpportunityCategory kind)
        {
            try
            {
                Sim s = order.InstanceActor;
                PostBoxJobBoard board = order.Target as PostBoxJobBoard;
                if (s == null || board == null || order.Autonomous) return;
                int perDay = (int)order.GetType().GetField("kOpportunitiesPerDay", kTqsAll).GetValue(null);
                List<OpportunityNames> open = (List<OpportunityNames>)sTqsOpen.GetValue(board), taken = (List<OpportunityNames>)sTqsTaken.GetValue(board), seen = new List<OpportunityNames>();
                int last = (int)sTqsLast.GetValue(board);
                if (last >= 0 && last < open.Count) seen.Add(open[last]);  // the one just refused
                while (TqsMore(sTqsRefused, s.HasExitReason(ExitReason.Default) || !UIUtils.IsOkayToStartModalDialog(), Math.Max(1, seen.Count), perDay))
                {
                    OpportunityNames next = TqsPick(s, board, where, kind, perDay, seen);
                    if (next == OpportunityNames.Undefined || !TqsTry("boardnext", kTqsBoard)) return;
                    seen.Add(next);
                    sTqsRefused = false;
                    bool took = s.OpportunityManager.AddOpportunityNow(next, true, false);
                    TqsDone(true, kTqsBoard);
                    if (!took) continue;
                    sTqsLast.SetValue(board, 0);
                    open.Remove(next);
                    taken.Add(next);
                    if (taken.Count >= perDay) board.StopHelperEffect();
                    return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTqsBoard + 2]++; }
        }

        // ---- treasuresweep ----------------------------------------------------------------------------------------------

        public class TqsCoinHook
        {
            public bool RunHook()
            {
                int room;
                Lot lot = TqsRoom((InteractionInstance)(object)this, out room);
                bool r = RunOrig();
                if (lot != null) TqsNext((InteractionInstance)(object)this, r, lot, room);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class TqsPickHook
        {
            public bool RunHook()
            {
                int room;
                Lot lot = TqsRoom((InteractionInstance)(object)this, out room);
                bool r = RunOrig();
                if (lot != null) TqsNext((InteractionInstance)(object)this, r, lot, room);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // The tomb room of a player's order, read before the thing is in a pocket.
        static Lot TqsRoom(InteractionInstance order, out int room)
        {
            room = 0;
            try
            {
                if (order.Autonomous || order.Target == null || order.Target.InInventory || !TombRoomManager.IsObjectInATombRoom(order.Target)) return null;
                room = order.Target.RoomId;
                return order.Target.LotCurrent;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTqsSweep + 2]++; }
            return null;
        }

        // Taking it moves something in the tomb (a door, a trap): that is the player's decision.
        static bool TqsLinked(TreasureSpawnPoint p) { return p.TombObjectComponent != null && p.TombObjectComponent.IsTriggerLinkedToAnyActivatedBehavior(Trigger.RemovedItem); }

        static bool TqsFree(IGameObject o) { return o != null && !o.HasBeenDestroyed && o.InWorld && !o.InInventory && !o.InUse && o.GetHiddenFlags() == HiddenFlags.Nothing; }

        static void TqsNext(InteractionInstance order, bool done, Lot lot, int room)
        {
            try
            {
                Sim s = order.InstanceActor;
                if (s == null || !TqsGoesOn(done, order.Autonomous, s.IsSelectable, s.HasExitReason(ExitReason.Default), s.InteractionQueue.Count - 1) || s.RoomId != room) return;
                foreach (TombTrap t in lot.GetObjectsInRoom<TombTrap>(room)) if (t.IsArmed()) return;  // no walk past a trap the player did not order
                GameObject best = null;
                InteractionDefinition how = null;
                float near = float.MaxValue;
                foreach (AncientCoinPile c in lot.GetObjectsInRoom<AncientCoinPile>(room))
                    if (!c.IsOnSpawner && TqsFree(c) && (c.Position - s.Position).LengthSqr() < near) { best = c; how = AncientCoinPile.Collect.Singleton; near = (c.Position - s.Position).LengthSqr(); }
                foreach (TreasureSpawnPoint p in lot.GetObjectsInRoom<TreasureSpawnPoint>(room))
                {
                    GameObject g = sTqsOn.GetValue(p) as GameObject;
                    if (TqsFree(g) && !TqsLinked(p) && (g.Position - s.Position).LengthSqr() < near) { best = g; how = TreasureSpawnPoint.PickupTreasure.PickupTreasureSingleton; near = (g.Position - s.Position).LengthSqr(); }
                }
                if (best == null || !TqsTry("treasuresweep", kTqsSweep)) return;
                Route way = s.CreateRoute();
                if (!way.PlanToPointRadius(best.Position, 1.5f).Succeeded()) return;  // out of reach: no failed walk, no thought bubble
                InteractionInstance next = how.CreateInstance(best, s, order.GetPriority(), false, true);
                TqsDone(next != null && s.InteractionQueue.PushAsContinuation(next, false), kTqsSweep);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTqsSweep + 2]++; }
        }
    }
}
