using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Player orders wait their turn (docs/12170). Three switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   evictwait       [112000-112002] a second Sim ordered to a busy shower, bath or computer waits for EA's limit, then takes a free one
    //   cookwait        [112003-112005] an ordered cook waits for a stove or grill before the half-made dish is put down
    //   cookotherstove  [112006-112008] an ordered cook takes another free stove or grill when the clicked one is busy
    public static partial class Fixes
    {
        const int kWtuEvict = 112000, kWtuCook = 112003, kWtuOther = 112006;
        const int kWtuEa = 0, kWtuClicked = 1, kWtuFree = 2, kWtuWait = 3;
        const int kWtuTop = 0, kWtuOven = 1, kWtuGrill = 2;
        const BindingFlags kWtuAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). WtuDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool WtuTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WtuDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool WtuHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static FieldInfo sWtuLimit, sWtuNear, sWtuFar;

        // After ApplyShareLanes: the line hook goes around the one that is there.
        static void ApplyWaitTurn()
        {
            if (ShortcutOn("evictwait"))
                Patch(typeof(SimQueue), "WaitForTurn", new Type[] { typeof(InteractionInstance), typeof(IGameObject), typeof(SimQueue.WaitBehavior), typeof(ExitReason), typeof(float) }, typeof(WtuLineHook), "TurnHook", "TurnOrig");
            if (!ShortcutOn("cookwait") && !ShortcutOn("cookotherstove")) return;
            // Tunables of EA's, read when they are used: the shipped XML is in them then.
            sWtuLimit = typeof(Microwave).GetField("kTimeToWaitInLine", kWtuAll);
            sWtuNear = typeof(SimQueue).GetField("kMinimumRadialDistanceFromObject", kWtuAll);
            sWtuFar = typeof(SimQueue).GetField("kMaximumRadialDistanceFromObject", kWtuAll);
            if (!WtuHave("cookwait", sWtuLimit, "Microwave.kTimeToWaitInLine") || !WtuHave("cookwait", sWtuNear, "SimQueue.kMinimumRadialDistanceFromObject")
                || !WtuHave("cookwait", sWtuFar, "SimQueue.kMaximumRadialDistanceFromObject")) return;
            const string ns = "Sims3.Gameplay.Objects.CookingObjects.";
            Assembly asm = typeof(FryingPan).Assembly;
            Type pan = asm.GetType(ns + "FryingPan_Prepare", false), pot = asm.GetType(ns + "Pot_Prepare", false), dish = asm.GetType(ns + "BakingDish_Prepare", false), tray = asm.GetType(ns + "FoodTray_Prepare", false);
            if (WtuHave("cookwait", pan, "FryingPan_Prepare")) Patch(pan, "PutFryingPanOnStove", Type.EmptyTypes, typeof(WtuPanHook), "PanHook", "PanOrig");
            if (WtuHave("cookwait", pot, "Pot_Prepare")) Patch(pot, "PutPotOnStove", Type.EmptyTypes, typeof(WtuPotHook), "PotHook", "PotOrig");
            if (WtuHave("cookwait", dish, "BakingDish_Prepare")) Patch(dish, "PutBakingDishInOven", Type.EmptyTypes, typeof(WtuDishHook), "DishHook", "DishOrig");
            if (WtuHave("cookwait", tray, "FoodTray_Prepare")) Patch(tray, "BringTrayToGrill", Type.EmptyTypes, typeof(WtuTrayHook), "TrayHook", "TrayOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // A line that gives up at once, asked by a player's order of normal rank for one of the three kinds.
        internal static bool WtuAsks(bool givesUp, bool order, bool normalRank, bool kind) { return givesUp && order && normalRank && kind; }

        // What an ordered cook does next. No clicked stove: any free one, as EA. A clicked one: the other one only with cookotherstove.
        internal static int WtuNext(bool clicked, bool clickedFree, bool otherFree, bool busyOne, bool limitOver, bool wait, bool other)
        {
            if (clicked && clickedFree) return kWtuClicked;
            if (otherFree && (!clicked || other)) return kWtuFree;
            return wait && busyOne && !limitOver ? kWtuWait : kWtuEa;
        }

        // ---- evictwait ---------------------------------------------------------------------------------------------------

        static Type WtuKind(GameObject t, InteractionInstance ia)
        {
            if (t is AllInOneBathroom) return typeof(AllInOneBathroom);
            if (t is SonicShower) return typeof(SonicShower);
            Type k = t == null ? null : LswKind(t, ia);
            return k == typeof(IShowerable) || k == typeof(Bathtub) || k == typeof(Computer) ? k : null;
        }

        static bool WtuLine(InteractionInstance ia, IGameObject target, SimQueue.WaitBehavior b)
        {
            return ia != null && object.ReferenceEquals(ia.Target, target)
                && WtuAsks((b & SimQueue.WaitBehavior.GiveUpIfSimCannotBeKickedOut) != 0, HhPlayerOrder(ia), ia.GetPriority().Level <= InteractionPriorityLevel.UserDirected, WtuKind(target as GameObject, ia) != null);
        }

        // `this` is EA's SimQueue.
        public class WtuLineHook : SimQueue
        {
            public bool TurnHook(InteractionInstance interaction, IGameObject target, WaitBehavior behavior, ExitReason exitReasons, float timeoutInMinutes)
            {
                bool mine = false, busy = false;
                try
                {
                    mine = WtuLine(interaction, target, behavior);
                    busy = mine && MemberCount() > 0 && !object.ReferenceEquals(FirstSim, interaction.InstanceActor);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtuEvict + 2]++; }
                if (!mine || !busy) return TurnOrig(interaction, target, behavior, exitReasons, timeoutInMinutes);
                bool got;
                if (!ShortcutOn("evictwait"))
                {
                    got = TurnOrig(interaction, target, behavior, exitReasons, timeoutInMinutes);
                    if (!got && WtuOnlyBusy(interaction.InstanceActor)) PatchCounters()[kWtuEvict]++;
                    return got;
                }
                got = TurnOrig(interaction, target, (behavior & ~WaitBehavior.GiveUpIfSimCannotBeKickedOut) | WaitBehavior.DontPlayRouteFail, exitReasons, timeoutInMinutes);
                if (got) { PatchCounters()[kWtuEvict + 1]++; return true; }
                try { WtuLineOver(interaction, (GameObject)target, (behavior & WaitBehavior.DontPlayRouteFail) == 0); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtuEvict + 2]++; }
                return false;
            }
            public bool TurnOrig(InteractionInstance interaction, IGameObject target, WaitBehavior behavior, ExitReason exitReasons, float timeoutInMinutes) { return true; }
        }

        // EA's line adds both reasons when it ends without a turn; any other reason beside them ended it early.
        static bool WtuOnlyBusy(Sim s) { return s.OnlyHasExitReason(ExitReason.ObjectInUse | ExitReason.TimedOut); }

        static void WtuLineOver(InteractionInstance ia, GameObject t, bool shake)
        {
            Sim s = ia.InstanceActor;
            if (s == null || s.HasBeenDestroyed || s.HasExitReason(ExitReason.Canceled)) return;  // the player's cancel: nothing more
            if (WtuOnlyBusy(s) && !ia.WasInUse)  // one change per order: no walking to and fro between two busy tubs
            {
                InteractionInstance repl = WtuFindTwin(s, ia, t);
                if (s.HasExitReason(ExitReason.Canceled)) return;
                if (repl != null && WtuOnlyBusy(s))
                {
                    s.InteractionQueue.PushAsContinuation(repl, false);
                    repl.WasInUse = true;
                    s.AddExitReason(ExitReason.FailedToStart);
                    WtuDone(s.InteractionQueue.HasInteraction(repl), kWtuEvict);
                    return;
                }
            }
            if (!shake) return;
            // EA's own shake, which the line left out
            if (t.ActorsUsingMe.Count > 0) s.PlayRouteFailure(t.ActorsUsingMe[0].GetThoughtBalloonThumbnailKey());
            else s.PlayRouteFailure();
        }

        // Closed to this Sim: a door lock anywhere on the way (EA's own room table), or somebody else's privacy in there.
        static bool WtuClosed(Sim s, GameObject o)
        {
            Lot lot = o.LotCurrent;
            if (lot == null || !s.IsAllowedInRoom(lot.LotId, o.RoomId) || HhDoorLockedAgainst(s, lot, o.RoomId)) return true;
            foreach (PrivacySituation p in lot.GetRoomPrivacySituations(o.RoomId))
                if (!p.SimIsInPrivacySituation(s)) return true;
            return false;
        }

        // Without the question whether another Sim has it in his queue: that one walks over every Sim of the world.
        static bool WtuTwinFree(Sim s, GameObject o)
        {
            if (o == null || o.HasBeenDestroyed || !o.InWorld || o.Charred || o.InUse || o.ActorsUsingMe.Count > 0) return false;
            if (o.SimLine != null && o.SimLine.HasMembers() || o.Repairable != null && o.Repairable.Broken) return false;
            return !WtuClosed(s, o);
        }

        // LswClaimed for the whole list: one walk over the Sims takes out everything that is a target in somebody else's queue.
        static void WtuDropClaimed(List<GameObject> free, Sim self)
        {
            if (free.Count == 0) return;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s == self || s.InteractionQueue == null) continue;
                foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                    if (ii != null && ii.Target != null)
                        for (int i = free.Count - 1; i >= 0; i--) if (object.ReferenceEquals(ii.Target, free[i])) free.RemoveAt(i);
                if (free.Count == 0) return;
            }
        }

        static List<GameObject> WtuFreeTwins(Sim s, GameObject t, GameObject[] all)
        {
            List<GameObject> free = new List<GameObject>();
            foreach (GameObject o in all) if (!object.ReferenceEquals(o, t) && WtuTwinFree(s, o)) free.Add(o);
            WtuDropClaimed(free, s);
            return free;
        }

        // The nearest free one of the same kind on the lot whose own test passes and whose route plan succeeds.
        static InteractionInstance WtuFindTwin(Sim s, InteractionInstance ia, GameObject t)
        {
            Lot lot = t.LotCurrent;
            GameObject[] all = lot == null || lot.IsWorldLot ? null : LswObjects(lot, WtuKind(t, ia));
            if (all == null) return null;
            List<GameObject> free = WtuFreeTwins(s, t, all);
            free.Sort(delegate (GameObject a, GameObject b) { return WtuRank(s, t, a).CompareTo(WtuRank(s, t, b)); });
            foreach (GameObject o in free)
            {
                InteractionInstance ni = ia.InteractionDefinition.CreateInstance(o, s, ia.GetPriority(), false, ia.CancellableByPlayer);
                if (ni == null || !ni.Test()) continue;
                Route r = s.CreateRoute();
                r.DoRouteFail = false;
                r.PlanToPointRadialRange(o, o.PositionOnFloor, 0f, 1.5f, RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.TowardsObject, lot.LotId, new int[] { o.RoomId });
                if (s.HasExitReason(ExitReason.Canceled)) return null;
                if (r.PlanResult.Succeeded() && WtuTwinFree(s, o) && !LswClaimed(o, s)) return ni;  // asked again: the plan takes time
            }
            return null;
        }

        static float WtuRank(Sim s, GameObject near, GameObject o) { return LineSwitchCore.Rank(o.RoomId == near.RoomId, o.Level == near.Level, (o.Position - s.Position).Length()); }

        // ---- cookwait, cookotherstove ------------------------------------------------------------------------------------

        static CookingProcess WtuDish(InteractionInstance ii)
        {
            IPartOfCookingProcess p = ii.Target as IPartOfCookingProcess;
            return p == null ? null : p.CookingProcess;
        }

        static bool WtuIsKind(int kind, GameObject o) { return kind == kWtuGrill ? o is Grill : o is Stove; }

        // EA's own test of the step. Grill.TestUseGrill is private: the same two questions.
        static bool WtuUsable(int kind, GameObject o)
        {
            float score = 1f;
            if (o == null || o.HasBeenDestroyed || !o.InWorld) return false;
            if (kind == kWtuGrill) return !o.InUse && o.GetContainedObject(Grill.kContainmentSlot) == null;
            return (kind == kWtuTop ? Stove.sStoveTopUseTestDelegate : Stove.sInOvenUseTestDelegate)(o, ref score);
        }

        static bool WtuWalk(int kind, Sim s, GameObject o)
        {
            if (kind == kWtuGrill) return ((Grill)o).RouteAndCheckInUse(s);
            return kind == kWtuTop ? ((Stove)o).RouteAndCheckInUse(s, Slot.ContainmentSlot_3, Stove.sStoveTopUseTestDelegate)
                : ((Stove)o).RouteAndCheckInUse(s, Slot.ContainmentSlot_2, Stove.sInOvenUseTestDelegate);
        }

        // The nearest other free one (free), or any other busy one, on the lot; bad = cannot be reached.
        static GameObject WtuStove(int kind, Sim s, GameObject not, List<GameObject> bad, bool free)
        {
            Lot lot = s.LotCurrent;
            if (lot == null || lot.IsWorldLot) return null;
            GameObject[] all = kind == kWtuGrill ? (GameObject[])lot.GetObjects<Grill>() : lot.GetObjects<Stove>();
            GameObject best = null;
            foreach (GameObject o in all)
            {
                if (o == null || o.Charred || object.ReferenceEquals(o, not) || bad != null && bad.Contains(o) || WtuUsable(kind, o) != free || WtuClosed(s, o)) continue;
                if (best == null || WtuRank(s, s, o) < WtuRank(s, s, best)) best = o;
            }
            return best;
        }

        // Before EA's step. Walks to the stove first, so two cooks who arrive together are covered too, and leaves it as the clicked one.
        // Returns what is counted when EA's step then works: 1 waited, 2 another one than the clicked, 4 the field was empty.
        static int WtuBefore(InteractionInstance ii, int kind)
        {
            bool wait = ShortcutOn("cookwait"), other = ShortcutOn("cookotherstove");
            CookingProcess cp = WtuDish(ii);
            Sim s = ii.InstanceActor;
            if (!wait && !other || cp == null || s == null || !HhPlayerOrder(ii)) return 0;
            GameObject clicked = cp.ObjectClickedOn;
            if (!WtuIsKind(kind, clicked)) clicked = null;  // the fridge: EA takes any stove
            if (clicked == null && !wait) return 0;
            float limit = (float)sWtuLimit.GetValue(null);
            long start = SimClock.CurrentTicks;
            List<GameObject> bad = new List<GameObject>();
            int seen = 0;
            while (!s.HasExitReason())
            {
                bool dead = clicked != null && (clicked.HasBeenDestroyed || bad.Contains(clicked));
                GameObject free = WtuStove(kind, s, clicked, bad, true);
                bool busy = clicked != null && !dead && !WtuUsable(kind, clicked) || (clicked == null || other) && WtuStove(kind, s, clicked, bad, false) != null;
                int next = WtuNext(clicked != null, !dead && WtuUsable(kind, clicked), free != null, busy, OjsMinutes(start) >= limit, wait, other);
                if (next == kWtuEa) return 0;
                if (next == kWtuWait)
                {
                    seen |= 1;
                    s.LoopIdle();
                    if (s.WaitForExitReason(1f, ExitReason.Default)) return 0;
                    continue;
                }
                GameObject to = next == kWtuClicked ? clicked : free;
                if (WtuWalk(kind, s, to))
                {
                    if (!WtuIsKind(kind, cp.ObjectClickedOn)) seen |= 4;
                    if (next == kWtuFree && clicked != null) seen |= 2;
                    cp.ObjectClickedOn = to;
                    return seen;
                }
                if (s.HasExitReason() && !s.OnlyHasExitReason(ExitReason.RouteFailed)) return 0;
                s.RemoveExitReason(ExitReason.RouteFailed);
                if (WtuUsable(kind, to)) { bad.Add(to); continue; }  // no way to it
                // somebody was faster: not in front of it, at the distance EA's lines keep
                if (wait && WtuStove(kind, s, null, bad, true) == null && (to.Position - s.Position).Length() < (float)sWtuNear.GetValue(null))
                {
                    s.RouteToObjectRadialRange(to, (float)sWtuNear.GetValue(null), (float)sWtuFar.GetValue(null));
                    if (s.HasExitReason() && !s.OnlyHasExitReason(ExitReason.RouteFailed)) return 0;
                    s.RemoveExitReason(ExitReason.RouteFailed);
                }
            }
            return 0;
        }

        static int WtuBeforeSafe(InteractionInstance ii, int kind)
        {
            try { return WtuBefore(ii, kind); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWtuCook + 2]++; }
            return 0;
        }

        // After EA's step. cp and clicked are from before it: the step may move the dish on and destroy its pan.
        static bool WtuAfter(InteractionInstance ii, CookingProcess cp, GameObject clicked, int kind, int seen, bool worked)
        {
            try
            {
                Sim s = ii.InstanceActor;
                if ((seen & 4) != 0 && cp != null) cp.ObjectClickedOn = null;  // as EA had it: the next step chooses freely
                if (worked)
                {
                    if ((seen & 1) != 0) PatchCounters()[kWtuCook + 1]++;
                    if ((seen & 2) != 0) PatchCounters()[kWtuOther + 1]++;
                }
                else if (s != null && cp != null && HhPlayerOrder(ii) && !s.HasExitReason(ExitReason.Canceled))
                {
                    if (!WtuIsKind(kind, clicked)) clicked = null;
                    if (clicked != null && WtuUsable(kind, clicked)) return worked;
                    if (WtuStove(kind, s, clicked, null, true) != null) { if (clicked != null && !ShortcutOn("cookotherstove")) PatchCounters()[kWtuOther]++; }
                    else if (!ShortcutOn("cookwait") && (clicked != null || WtuStove(kind, s, null, null, false) != null)) PatchCounters()[kWtuCook]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWtuCook + 2]++; }
            return worked;
        }

        public class WtuPanHook
        {
            public bool PanHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                CookingProcess cp = WtuDish(ii);
                GameObject clicked = cp == null ? null : cp.ObjectClickedOn;
                int seen = WtuBeforeSafe(ii, kWtuTop);
                return WtuAfter(ii, cp, clicked, kWtuTop, seen, PanOrig());
            }
            public bool PanOrig() { return false; }
        }

        public class WtuPotHook
        {
            public bool PotHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                CookingProcess cp = WtuDish(ii);
                GameObject clicked = cp == null ? null : cp.ObjectClickedOn;
                int seen = WtuBeforeSafe(ii, kWtuTop);
                return WtuAfter(ii, cp, clicked, kWtuTop, seen, PotOrig());
            }
            public bool PotOrig() { return false; }
        }

        public class WtuDishHook
        {
            public bool DishHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                CookingProcess cp = WtuDish(ii);
                GameObject clicked = cp == null ? null : cp.ObjectClickedOn;
                int seen = WtuBeforeSafe(ii, kWtuOven);
                return WtuAfter(ii, cp, clicked, kWtuOven, seen, DishOrig());
            }
            public bool DishOrig() { return false; }
        }

        public class WtuTrayHook
        {
            public bool TrayHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                CookingProcess cp = WtuDish(ii);
                GameObject clicked = cp == null ? null : cp.ObjectClickedOn;
                int seen = WtuBeforeSafe(ii, kWtuGrill);
                return WtuAfter(ii, cp, clicked, kWtuGrill, seen, TrayOrig());
            }
            public bool TrayOrig() { return false; }
        }

    }
}
