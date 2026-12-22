using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Fish tanks and fish bowls (docs/11700). Six switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   tankstockfish    [104000-104002] the player's own fish that no longer fits into the tank goes back to the Sim
    //   tankdeadhungry   [104003-104005] a dead fish in the tank is not hungry and does not die again in place of a living one
    //   tankfeedonce     [104006-104008] nobody feeds a tank by his own choice that is fed, not his, or being fed (EA's rule for bowls)
    //   feedallgoeson    [104009-104011] "Feed All Fish" goes on after one container that cannot be reached
    //   bowldeadskip     [104012-104014] feeding goes past a bowl with a dead fish, and an empty bowl calls nobody
    //   tankwatchend     [104015-104017] the end of watching a tank does EA's shared clean-up too
    public static partial class Fixes
    {
        const int kFtkStock = 104000, kFtkDead = 104003, kFtkOnce = 104006, kFtkGo = 104009, kFtkBowl = 104012, kFtkWatch = 104015;
        const BindingFlags kFtkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FtkDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FtkTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FtkDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FtkHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static readonly Type sFtkItem = typeof(FishTank).GetNestedType("FishTankItem", kFtkAll), sFtkStock = typeof(FishTank).GetNestedType("Stock", kFtkAll), sFtkFeed = typeof(FishTank).GetNestedType("Feed", kFtkAll),
            sFtkWatch = typeof(FishTank).GetNestedType("Watch", kFtkAll), sFtkFeedDef = sFtkFeed == null ? null : sFtkFeed.GetNestedType("DefinitionBase", kFtkAll);
        static readonly FieldInfo sFtkItems = typeof(FishTank).GetField("mItems", kFtkAll), sFtkIsDead = sFtkItem == null ? null : sFtkItem.GetField("mIsDead", kFtkAll),
            sFtkIsHungry = sFtkItem == null ? null : sFtkItem.GetField("mIsHungry", kFtkAll), sFtkBowlFed = typeof(FishBowlBase).GetField("mHasBeenFedToday", kFtkAll);
        static readonly MethodInfo sFtkKill = sFtkItem == null ? null : sFtkItem.GetMethod("Kill", kFtkAll);

        static void ApplyFishTankFixes()
        {
            if (ShortcutOn("tankstockfish") && FtkHave("tankstockfish", sFtkStock, "FishTank.Stock"))
                Patch(sFtkStock, "OnAddedFish", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(FtkStockHook), "AddedHook", "AddedOrig");
            if (ShortcutOn("tankdeadhungry") && FtkHave("tankdeadhungry", sFtkItems, "FishTank.mItems") && FtkHave("tankdeadhungry", sFtkIsDead, "FishTankItem.mIsDead")
                && FtkHave("tankdeadhungry", sFtkIsHungry, "FishTankItem.mIsHungry") && FtkHave("tankdeadhungry", sFtkKill, "FishTankItem.Kill"))
            {
                Patch(typeof(FishTank), "HasHungryFish", Type.EmptyTypes, typeof(FtkHungryHook), "HungryHook", "HungryOrig");
                Patch(typeof(FishTank), "OnHungryFishShouldDie", Type.EmptyTypes, typeof(FtkStarveHook), "StarveHook", "StarveOrig");
                Patch(typeof(FishTank), "OnFilthyFishShouldDie", Type.EmptyTypes, typeof(FtkFilthHook), "FilthHook", "FilthOrig");
            }
            if (ShortcutOn("tankfeedonce") && FtkHave("tankfeedonce", sFtkFeedDef, "FishTank.Feed.DefinitionBase"))
                Patch(sFtkFeedDef, "Test", new Type[] { typeof(Sim), typeof(FishTank), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(FtkOnceHook), "TestHook", "TestOrig");
            if (ShortcutOn("feedallgoeson"))
                Patch(typeof(Fish.FeedAllFishOnLot), "Run", Type.EmptyTypes, typeof(FtkAllHook), "RunHook", "RunOrig");
            if (ShortcutOn("bowldeadskip") && FtkHave("bowldeadskip", sFtkBowlFed, "FishBowlBase.mHasBeenFedToday"))
            {
                Patch(typeof(FishBowlBase), "GetNextClosestUnfedFishBowl", Type.EmptyTypes, typeof(FtkNextHook), "NextHook", "NextOrig");
                Patch(typeof(FishBowlBase), "StartFeedAutonomouslyBroadcaster", Type.EmptyTypes, typeof(FtkCallHook), "CallHook", "CallOrig");
            }
            if (ShortcutOn("tankwatchend") && FtkHave("tankwatchend", sFtkWatch, "FishTank.Watch"))
                Patch(sFtkWatch, "Cleanup", Type.EmptyTypes, typeof(FtkWatchHook), "CleanupHook", "CleanupOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Has this fish of the player got lost? It was taken from the Sim and is in no inventory now.
        internal static bool FtkLost(bool wasMine, bool gone, bool inTank, bool backAgain) { return wasMine && !gone && !inTank && !backAgain; }

        // May a Sim feed the tank by his own choice? EA's rule for bowls: something is hungry, it is his household's, nobody is at it.
        internal static bool FtkMayFeed(bool hungry, bool mine, bool somebodyAtIt) { return hungry && mine && !somebodyAtIt; }

        // Does the order go on to the next container? Not when the player or something else has stopped the Sim.
        internal static bool FtkGoesOn(bool fed, bool stopped) { return fed || !stopped; }

        // ---- tankstockfish -----------------------------------------------------------------------------------------------

        public class FtkStockHook
        {
            public void AddedHook(StateMachineClient smc, IEvent evt)
            {
                List<Fish> mine = FtkMine((InteractionInstance)(object)this);
                AddedOrig(smc, evt);
                FtkGiveBack((InteractionInstance)(object)this, mine);
            }
            public void AddedOrig(StateMachineClient smc, IEvent evt) { }
        }

        // The Sim's own fish among the chosen rows.
        static List<Fish> FtkMine(InteractionInstance i)
        {
            List<Fish> mine = new List<Fish>();
            Sim a = i.InstanceActor;
            if (a == null || a.Inventory == null || i.SelectedObjects == null) return mine;
            foreach (object o in i.SelectedObjects)
            {
                Fish f = o as Fish;
                if (f != null && a.Inventory.Contains(f)) mine.Add(f);
            }
            return mine;
        }

        static void FtkGiveBack(InteractionInstance i, List<Fish> mine)
        {
            try
            {
                Sim a = i.InstanceActor;
                FishTank tank = i.Target as FishTank;
                foreach (Fish f in mine)
                {
                    if (tank == null || !FtkLost(true, f.HasBeenDestroyed, tank.Contains(f), f.InInventory) || !FtkTry("tankstockfish", kFtkStock)) continue;
                    FtkDone(a.Inventory.TryToAdd(f), kFtkStock);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFtkStock + 2]++; }
        }

        // ---- tankdeadhungry ----------------------------------------------------------------------------------------------

        // EA kills a fish without taking "hungry" off it, and asks "hungry" alone from then on.
        static void FtkDeadNotHungry(FishTank tank)
        {
            try
            {
                IList items = sFtkItems.GetValue(tank) as IList;
                if (items == null) return;
                foreach (object it in items)
                {
                    if (it == null || !(bool)sFtkIsDead.GetValue(it) || !(bool)sFtkIsHungry.GetValue(it) || !FtkTry("tankdeadhungry", kFtkDead)) continue;
                    sFtkIsHungry.SetValue(it, false);
                    FtkDone(!(bool)sFtkIsHungry.GetValue(it), kFtkDead);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFtkDead + 2]++; }
        }

        public class FtkHungryHook
        {
            public bool HungryHook()
            {
                FtkDeadNotHungry((FishTank)(object)this);
                return HungryOrig();
            }
            public bool HungryOrig() { return false; }
        }

        public class FtkStarveHook
        {
            public void StarveHook()
            {
                FtkDeadNotHungry((FishTank)(object)this);
                StarveOrig();
            }
            public void StarveOrig() { }
        }

        // The living fish of a tank that has dead ones in it; null: no dead one, or nothing to choose, so EA's method is right.
        static List<object> FtkLiving(FishTank tank)
        {
            IList items = sFtkItems.GetValue(tank) as IList;
            if (items == null) return null;
            List<object> living = new List<object>();
            foreach (object it in items) if (it != null && !(bool)sFtkIsDead.GetValue(it)) living.Add(it);
            return living.Count == items.Count ? null : living;
        }

        public class FtkFilthHook
        {
            public void FilthHook()
            {
                FishTank tank = (FishTank)(object)this;
                List<object> living = FtkLiving(tank);
                if (living == null || tank.Cleanable.DirtyLevel > (float)tank.CleanableTuning.ChangeToVeryDirtyState || !FtkTry("tankdeadhungry", kFtkDead)) { FilthOrig(); return; }
                PatchCounters()[kFtkDead + 1]++;
                if (living.Count > 0) ((FtkVoidFn)Bind(typeof(FtkVoidFn), RandomUtil.GetRandomObjectFromList(living), sFtkKill))();  // EA's choice, among the living
            }
            public void FilthOrig() { }
        }
        delegate void FtkVoidFn();

        // ---- tankfeedonce ------------------------------------------------------------------------------------------------

        static bool FtkSomebodyAtIt(FishTank tank, Sim me)
        {
            foreach (Sim s in tank.LotCurrent.GetSims())
            {
                if (s == me || s.InteractionQueue == null) continue;
                InteractionInstance i = s.CurrentInteraction;
                if (i != null && i.Target == tank && i.GetType() == sFtkFeed) return true;
            }
            return false;
        }

        public class FtkOnceHook
        {
            public bool TestHook(Sim a, FishTank target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool r = TestOrig(a, target, isAutonomous, ref tip);
                if (!r || !isAutonomous || a == null || target.LotCurrent == null) return r;
                if (FtkMayFeed(target.HasHungryFish(), a.Household == target.LotCurrent.Household, FtkSomebodyAtIt(target, a)) || !FtkTry("tankfeedonce", kFtkOnce)) return r;
                PatchCounters()[kFtkOnce + 1]++;
                return false;
            }
            public bool TestOrig(Sim a, FishTank target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- feedallgoeson -----------------------------------------------------------------------------------------------

        static bool FtkHungry(IGameObject o, ref float score)
        {
            IFishContainer c = o as IFishContainer;
            return c != null && c.HasHungryFish();
        }

        // EA's loop; a container that cannot be fed is passed over instead of ending the order. Each one is tried once, as in EA's.
        static bool FtkFeedAll(InteractionInstance i, Sim a)
        {
            List<IFishContainer> seen = new List<IFishContainer>();
            bool any = false, all = true;
            for (; ; )
            {
                IFishContainer c = GlobalFunctions.GetClosestObject<IFishContainer>(a, true, true, seen, FtkHungry);
                if (c == null) break;
                seen.Add(c);
                InteractionInstance f = c.GetFeedDefinition().CreateInstance(c, a, i.GetPriority(), i.Autonomous, i.CancellableByPlayer);
                bool fed;
                try { fed = f.RunInteractionWithoutCleanup(); }
                finally { f.Cleanup(); }
                any |= fed;
                if (fed) continue;
                if (!FtkGoesOn(false, a.HasExitReason(ExitReason.CancelExternal))) return false;
                all = false;
                a.ClearExitReasons();  // as the queue does before the next action
                PatchCounters()[kFtkGo + 1]++;
            }
            if (any && all) a.ShowTNSIfSelectable(Localization.LocalizeString("Gameplay/Objects/Decorations/FishBowlBase:AllFed"), StyledNotification.NotificationStyle.kGameMessagePositive, ObjectGuid.InvalidObjectGuid, a.ObjectId);
            return any;
        }

        public class FtkAllHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim a = i.InstanceActor;
                if (a != null && ShortcutOn("feedallgoeson")) return FtkFeedAll(i, a);
                bool r = RunOrig();
                if (!r && a != null && !a.HasExitReason(ExitReason.CancelExternal)) PatchCounters()[kFtkGo]++;
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- bowldeadskip ------------------------------------------------------------------------------------------------

        public class FtkNextHook
        {
            public FishBowlBase NextHook()
            {
                FishBowlBase r = NextOrig(), me = (FishBowlBase)(object)this;
                if (r == null || !r.FishIsDead || !FtkTry("bowldeadskip", kFtkBowl)) return r;
                PatchCounters()[kFtkBowl + 1]++;
                FishBowlBase best = null;
                float near = float.MaxValue;
                foreach (FishBowlBase b in me.LotCurrent.GetObjects<FishBowlBase>())
                {
                    if (b.FishInBowl == null || b.FishIsDead || (bool)sFtkBowlFed.GetValue(b)) continue;
                    float q = (me.Position - b.Position).LengthSqr();
                    if (q < near) { near = q; best = b; }
                }
                return best;
            }
            public FishBowlBase NextOrig() { return null; }
        }

        public class FtkCallHook
        {
            public void CallHook()
            {
                FishBowlBase b = (FishBowlBase)(object)this;
                if (b.FishInBowl != null && !b.FishIsDead || !FtkTry("bowldeadskip", kFtkBowl)) { CallOrig(); return; }
                PatchCounters()[kFtkBowl + 1]++;  // EA's test refuses everybody who answers, and the call would never end
            }
            public void CallOrig() { }
        }

        // ---- tankwatchend ------------------------------------------------------------------------------------------------

        public class FtkWatchHook : Interaction<Sim, FishTank>  // derives from EA's base, so base.Cleanup() is the call EA left out
        {
            public void CleanupHook()
            {
                CleanupOrig();
                if (!FtkTry("tankwatchend", kFtkWatch)) return;
                base.Cleanup();
                PatchCounters()[kFtkWatch + 1]++;
            }
            public void CleanupOrig() { }
            protected override bool Run() { return false; }
        }
    }
}
