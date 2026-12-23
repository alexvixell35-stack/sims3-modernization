using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Food and tips that go wrong when an order ends early (docs/12257). All ON by default. No tuning value changes, no numbers of our own.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   catstealshare   [115400-115402] a cat stopped while stealing from a platter gets only what it ate, and no serving is gone
    //   gourmetused     [115403-115405] a portion of gourmet pet food fills one bowl and is destroyed when it is used
    //   babybowlagain   [115406-115408] a full baby bowl left after a cancelled order can be served
    //   tipgone         [115409-115411] nobody tips a pool player or street painter who stopped during the walk to the jar
    //
    // catstealshare: EA gives a whole serving from a platter as hunger + max, and counts a single plate (StealFoodLoop) in food units, one each
    //   kTimeToStealFoodPet / FoodUnitsFullServing. A stopped theft gets that part of the serving's hunger. The platter branch asks for no end
    //   of its loop. The start of the loop is seen through a stage: EA asks the active stage once a tick, only inside the loop.
    //   A core whose Run takes the serving only after a full loop never calls DecrementServings here: then this fix does nothing and gives no share.
    public static partial class Fixes
    {
        const int kPfdSteal = 115400, kPfdUsed = 115403, kPfdBowl = 115406, kPfdTip = 115409;
        const BindingFlags kPfdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sPfdServe = typeof(HighChairBase).GetNestedType("ServeFood", kPfdAll);
        static readonly FieldInfo sPfdStage = typeof(InteractionInstance).GetField("mActiveStage", kPfdAll),
            sPfdContainer = sPfdServe == null ? null : sPfdServe.GetField("mContainer", kPfdAll),
            sPfdPool = typeof(PoolTable).GetField("mCurrentGameState", kPfdAll),
            sPfdPainter = typeof(GraffitiSurface).GetField("mPainter", kPfdAll);
        static readonly MethodInfo sPfdPickUp = sPfdServe == null ? null : sPfdServe.GetMethod("PickUpFood", kPfdAll);
        delegate bool PfdPick();

        static void ApplyPetFoodBowls()
        {
            if (ShortcutOn("catstealshare"))
            {
                if (sPfdStage == null) AppliedLog().Add("catstealshare: not found: InteractionInstance.mActiveStage");
                else
                {
                    Patch(typeof(ServingContainerGroup), "DecrementServings", Type.EmptyTypes, typeof(PfdGroupHook), "GroupHook", "GroupOrig");
                    Patch(typeof(PizzaBox), "DecrementServings", Type.EmptyTypes, typeof(PfdPizzaHook), "PizzaHook", "PizzaOrig");
                    Patch(typeof(Cake), "DecrementServings", Type.EmptyTypes, typeof(PfdCakeHook), "CakeHook", "CakeOrig");
                    Patch(typeof(ServingContainer.StealFoodPet), "Run", Type.EmptyTypes, typeof(PfdStealHook), "StealHook", "StealOrig");
                }
            }
            if (ShortcutOn("gourmetused"))
            {
                Patch(typeof(PetBowl.FeedPetGourmet), "DoFoodCost", Type.EmptyTypes, typeof(PfdCostHook), "CostHook", "CostOrig");
                Patch(typeof(PetBowl.FeedPetGourmet), "PlayFillPetBowlAnims", new Type[] { typeof(Quality) }, typeof(PfdFillHook), "FillHook", "FillOrig");
            }
            if (ShortcutOn("babybowlagain"))
            {
                if (sPfdContainer == null || sPfdPickUp == null) AppliedLog().Add("babybowlagain: not found: HighChairBase+ServeFood.mContainer or PickUpFood");
                else
                {
                    Patch(sPfdServe, "Run", Type.EmptyTypes, typeof(PfdServeHook), "ServeHook", "ServeOrig");
                    Patch(sPfdServe, "CanBeFedToBabyTest", new Type[] { typeof(ServingContainer), typeof(bool) }, typeof(PfdListHook), "ListHook", "ListOrig");
                }
            }
            if (ShortcutOn("tipgone"))
            {
                if (sPfdPool == null || sPfdPainter == null) AppliedLog().Add("tipgone: not found: PoolTable.mCurrentGameState or GraffitiSurface.mPainter");
                else
                {
                    Patch(typeof(PoolTable), "RouteToTipJar", new Type[] { typeof(Sim) }, typeof(PfdPoolHook), "PoolHook", "PoolOrig");
                    Patch(typeof(GraffitiSurface), "RouteToTipJar", new Type[] { typeof(Sim) }, typeof(PfdMuralHook), "MuralHook", "MuralOrig");
                }
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Food units eaten in this time by EA's rule for a single plate: one each time/units, counted when it is over.
        internal static int PfdUnits(float eaten, float time, int units)
        {
            if (eaten <= 0f || time <= 0f || units <= 0) return 0;
            return Math.Min(units, (int)(eaten * units / time));
        }

        // Hunger after so many units of a serving from a platter: that part of the max EA adds for the whole serving, so never more than for all of it.
        internal static float PfdFed(float hunger, float max, int eaten, int units) { return units <= 0 ? hunger : Math.Min(max, hunger + max * eaten / units); }

        // The walk to the jar has worked: is there still somebody to tip?
        internal static bool PfdNoTip(bool atJar, bool performs) { return atJar && !performs; }

        // EA's list for "serve food", without its line about the baby bowl.
        internal static bool PfdFeeds(bool cooked, bool left, bool spoiled, bool used, bool learnable, bool petFood) { return cooked && left && !spoiled && !used && learnable && !petFood; }

        static void PfdError(int slot, string sw, Exception e)
        {
            int[] c = PatchCounters();
            if (c[slot]++ < 5) DiagLine(sw + ": " + e.GetType().Name + ": " + e.Message);
        }

        // ---- catstealshare --------------------------------------------------------------------------------------------------

        // Never complete, not in the order's list of stages, never saved.
        [Persistable(false)]
        public class PfdStage : Stage
        {
            readonly string mName;
            internal float mStart = -1f, mHunger;
            internal bool mCut;
            public PfdStage() { }
            public PfdStage(string name) { mName = name; }
            public override string Name { get { return mName; } }
            public override bool Selectable { get { return false; } }
            public override bool VisibleProgress { get { return false; } }
            public override float TotalTime() { return 0f; }
            public override float TimeRemaining(InteractionInstance instance) { return 0f; }
            public override float PortionComplete(InteractionInstance instance) { return 0f; }
            public override void Start() { }
            public override bool IsComplete(InteractionInstance instance)
            {
                if (mStart < 0f) mStart = SimClock.ElapsedTime(TimeUnit.Minutes);
                return false;
            }
        }

        // EA takes the serving right after the cat's loop, in the cat's own task. True: the loop was broken off, leave the serving.
        static bool PfdCut(ServingContainerGroup food)
        {
            try
            {
                Sim cat = GameObject.GetObject<Sim>(Simulator.CurrentTask);
                InteractionInstance i = cat == null ? null : cat.CurrentInteraction;
                if (i == null || i.Target != food || !(i is ServingContainer.StealFoodPet)) return false;
                PfdStage s = sPfdStage.GetValue(i) as PfdStage;
                if (s == null || s.mCut || !cat.HasExitReason(ExitReason.Default)) return false;
                int[] c = PatchCounters();
                if (!ShortcutOn("catstealshare")) { c[kPfdSteal]++; return false; }
                float eaten = s.mStart < 0f ? 0f : SimClock.ElapsedTime(TimeUnit.Minutes) - s.mStart;
                int units = Food.FoodUnitsFullServing;
                s.mHunger = PfdFed(cat.Motives.GetValue(CommodityKind.Hunger), cat.Motives.GetMax(CommodityKind.Hunger),
                    PfdUnits(eaten, ServingContainer.StealFoodPet.kTimeToStealFoodPet, units), units);
                s.mCut = true;
                c[kPfdSteal + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PfdError(kPfdSteal + 2, "catstealshare", e); return false; }
        }

        public class PfdGroupHook
        {
            public void GroupHook() { if (!PfdCut((ServingContainerGroup)(object)this)) GroupOrig(); }
            public void GroupOrig() { }
        }

        public class PfdPizzaHook
        {
            public void PizzaHook() { if (!PfdCut((ServingContainerGroup)(object)this)) PizzaOrig(); }
            public void PizzaOrig() { }
        }

        public class PfdCakeHook
        {
            public void CakeHook() { if (!PfdCut((ServingContainerGroup)(object)this)) CakeOrig(); }
            public void CakeOrig() { }
        }

        public class PfdStealHook
        {
            public bool StealHook()
            {
                InteractionInstance me = (InteractionInstance)(object)this;
                PfdStage s = null;
                if (me.Target is ServingContainerGroup && sPfdStage.GetValue(me) == null)
                {
                    s = new PfdStage(me.GetInteractionName());
                    sPfdStage.SetValue(me, s);
                }
                try { return StealOrig(); }
                finally
                {
                    if (s != null)
                    {
                        if (sPfdStage.GetValue(me) == s) sPfdStage.SetValue(me, null);
                        Sim cat = me.InstanceActor;
                        // EA has filled the stomach in the line after the serving
                        if (s.mCut && cat != null && !cat.HasBeenDestroyed && cat.Motives != null) cat.Motives.SetValue(CommodityKind.Hunger, s.mHunger);
                    }
                }
            }
            public bool StealOrig() { return false; }
        }

        // ---- gourmetused ----------------------------------------------------------------------------------------------------

        // The order's portion is gone. Two portions of one dish are no choice in EA's menu, so both orders hold the first one: take the other.
        static ServingContainer PfdOther(Sim s, ServingContainer gone)
        {
            string key = gone == null || gone.CookingProcess == null ? null : gone.CookingProcess.RecipeKey;
            foreach (PetFood f in s.Inventory.FindAll<PetFood>(true))
                if (f != gone && key != null && f.CookingProcess != null && f.CookingProcess.RecipeKey == key) return f;
            return null;
        }

        public class PfdCostHook
        {
            public bool CostHook()
            {
                try
                {
                    PetBowl.FeedPetGourmet me = (PetBowl.FeedPetGourmet)(object)this;
                    if (me.mFoodToUse != null && !me.Actor.Inventory.Contains(me.mFoodToUse))
                    {
                        int[] c = PatchCounters();
                        if (!ShortcutOn("gourmetused")) c[kPfdUsed]++;
                        else
                        {
                            c[kPfdUsed + 1]++;
                            ServingContainer other = PfdOther(me.Actor, me.mFoodToUse);
                            if (other == null) return false;  // as when the money for dry food is missing
                            me.mFoodToUse = other;
                            me.Actor.Inventory.SetInUse(other);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PfdError(kPfdUsed + 2, "gourmetused", e); }
                return CostOrig();
            }
            public bool CostOrig() { return false; }
        }

        // EA reads the quality before the animation, and nothing needs the food after it.
        public class PfdFillHook
        {
            public void FillHook(Quality quality)
            {
                try { FillOrig(quality); }
                finally { PfdEaten(((PetBowl.FeedPetGourmet)(object)this).mFoodToUse); }
            }
            public void FillOrig(Quality quality) { }
        }

        static void PfdEaten(ServingContainer f)
        {
            try
            {
                if (f == null || f.HasBeenDestroyed || f.InInventory || f.Parent != null || f.InWorld) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("gourmetused")) { c[kPfdUsed]++; return; }
                f.Destroy();
                c[kPfdUsed + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PfdError(kPfdUsed + 2, "gourmetused", e); }
        }

        // ---- babybowlagain --------------------------------------------------------------------------------------------------

        // EA leaves the bowl out of the list because its order takes every dish to the food processor, and the bowl has been there. The rest
        // of EA's test stays: cooked, not spoiled, not in use, a dish that can be learned, no pet food. A bowl in a chair or in a hand is taken:
        // after a reset the toddler may no longer count as its user, but the chair still holds it.
        static bool PfdBowlServes(HighChairBase.BabyBowl b, bool inInventory)
        {
            CookingProcess p = b.CookingProcess;
            if (b.Parent is HighChairBase || b.Parent is Sim) return false;
            if (p == null || p.Recipe == null || !PfdFeeds(p.IsDoneCooking, b.HasFoodLeft(), b.IsSpoiled, b.InUse, p.Recipe.Learnable, p.Recipe.IsPetFood)) return false;
            return inInventory || b.ItemComp != null && b.ItemComp.InventoryParent == null;
        }

        public class PfdListHook
        {
            public static bool ListHook(ServingContainer container, bool bAllowInInventory)
            {
                HighChairBase.BabyBowl b = container as HighChairBase.BabyBowl;
                if (b == null) return ListOrig(container, bAllowInInventory);
                try
                {
                    if (!PfdBowlServes(b, bAllowInInventory)) return false;
                    int[] c = PatchCounters();
                    if (!ShortcutOn("babybowlagain")) { c[kPfdBowl]++; return false; }
                    c[kPfdBowl + 1]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PfdError(kPfdBowl + 2, "babybowlagain", e); return false; }
            }
            public static bool ListOrig(ServingContainer container, bool bAllowInInventory) { return false; }
        }

        // The bowl is picked up as EA picks up any dish, then follows the order that EA gives after the food processor.
        public class PfdServeHook
        {
            public bool ServeHook()
            {
                HighChairBase.BabyBowl b = sPfdContainer.GetValue(this) as HighChairBase.BabyBowl;
                if (b == null) return ServeOrig();
                InteractionInstance me = (InteractionInstance)(object)this;
                Sim a = me.InstanceActor;
                PfdPick pick = (PfdPick)Bind(typeof(PfdPick), this, sPfdPickUp);
                if (!pick()) return false;
                b = a.GetObjectInRightHand() as HighChairBase.BabyBowl;
                if (b == null) return false;
                HighChairBase.ServeHeldFood next = HighChairBase.ServeHeldFood.Singleton.CreateInstance(me.Target, a, a.InheritedPriority(), false, true) as HighChairBase.ServeHeldFood;
                if (next == null) return false;
                next.FoodBowl = b;
                return a.InteractionQueue.PushAsContinuation(next, true);
            }
            public bool ServeOrig() { return false; }
        }

        // ---- tipgone: the walk counts as failed when nobody performs at its end ----------------------------------------------

        static bool PfdTip(bool there, bool performs)
        {
            if (!PfdNoTip(there, performs)) return there;
            int[] c = PatchCounters();
            if (!ShortcutOn("tipgone")) { c[kPfdTip]++; return there; }
            c[kPfdTip + 1]++;
            return false;
        }

        public class PfdPoolHook
        {
            public bool PoolHook(Sim sim)
            {
                bool there = PoolOrig(sim);
                return PfdTip(there, (PoolTable.GameState)sPfdPool.GetValue(this) == PoolTable.GameState.PerformingForTips);
            }
            public bool PoolOrig(Sim sim) { return false; }
        }

        public class PfdMuralHook
        {
            public bool MuralHook(Sim sim)
            {
                bool there = MuralOrig(sim);
                return PfdTip(there, sPfdPainter.GetValue(this) != null);
            }
            public bool MuralOrig(Sim sim) { return false; }
        }
    }
}
