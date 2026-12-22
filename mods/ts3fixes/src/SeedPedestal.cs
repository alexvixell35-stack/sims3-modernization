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
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Tutorial;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Seed and pedestal follow-ups (docs/8980). Two switches, both ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   plantedseed      [76100-76102] a planted seed leaves the inventory also while its stack is being dragged, and is not dropped back into one
    //   pedestalcancel   [76103-76105] a cancelled "Purchase Custom Outfit" does not count as an outfit bought
    public static partial class Fixes
    {
        const int kSdgSeed = 76100, kSdgBuy = 76103;
        const BindingFlags kSdgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SdgDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SdgTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SdgDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SdgHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sSdgPurchase = typeof(ClothingPedestal).GetNestedType("PurchaseCustomOutfit", kSdgAll);
        static readonly FieldInfo sSdgTook = sSdgPurchase == null ? null : sSdgPurchase.GetField("mTookSemaphore", kSdgAll), sSdgOrder = sSdgPurchase == null ? null : sSdgPurchase.GetField("Singleton", kSdgAll),
            sSdgCost = typeof(ClothingPedestal).GetField("kCostToPlanPurchaseOutfit", kSdgAll);

        static void ApplySeedPedestal()
        {
            if (ShortcutOn("plantedseed"))
            {
                Patch(typeof(DoPlant), "UnreservePlantablePlantingSucceeded", Type.EmptyTypes, typeof(SdgPlantHook), "PlantHook", "PlantOrig");
                Patch(typeof(InventoryModel), "TryInsertNewStackAt", new Type[] { typeof(List<ObjectGuid>), typeof(int), typeof(bool) }, typeof(SdgInsertHook), "InsertHook", "InsertOrig");
                Patch(typeof(InventoryModel), "TryAddNewStackToInventory", new Type[] { typeof(List<ObjectGuid>) }, typeof(SdgAddHook), "AddHook", "AddOrig");
            }
            if (ShortcutOn("pedestalcancel") && SdgHave("pedestalcancel", sSdgTook, "PurchaseCustomOutfit.mTookSemaphore") && SdgHave("pedestalcancel", sSdgOrder, "PurchaseCustomOutfit.Singleton") && SdgHave("pedestalcancel", sSdgCost, "ClothingPedestal.kCostToPlanPurchaseOutfit"))
                Patch(sSdgPurchase, "Run", Type.EmptyTypes, typeof(SdgBuyHook), "RunHook", "RunOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is a seed in the hand planted by now? It is in no inventory, and a plant has grown out of it.
        internal static bool SdgInGround(bool seed, bool inInventory, bool plantOfIt) { return seed && !inInventory && plantOfIt; }

        // Was an outfit bought? The player was in Create a Sim and accepted.
        internal static bool SdgBought(bool went, bool cancelled) { return went && !cancelled; }

        // ---- plantedseed -------------------------------------------------------------------------------------------------

        public class SdgPlantHook
        {
            public void PlantHook()
            {
                PlantOrig();
                DoPlant p = (DoPlant)(object)this;
                try
                {
                    Sim a = p.InstanceActor;
                    // the next line of EA's method makes the plant out of it, whatever the answer was
                    if (p.CurrentTarget == null || a == null || a.Inventory == null || !a.Inventory.Contains(p.CurrentTarget) || !SdgTry("plantedseed", kSdgSeed)) return;
                    a.Inventory.RemoveByForce(p.CurrentTarget);
                    SdgDone(!a.Inventory.Contains(p.CurrentTarget), kSdgSeed);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSdgSeed + 2]++; }
            }
            public void PlantOrig() { }
        }

        static bool SdgPlanted(IGameObject o)
        {
            if (o == null || o.HasBeenDestroyed || o.Plantable == null || o.ItemComp != null && o.ItemComp.InventoryParent != null) return false;
            foreach (Plant p in Sims3.Gameplay.Queries.GetObjects<Plant>()) if (SdgInGround(true, false, p.Seed == o)) return true;
            return false;
        }

        // Once per drop: the held items without the seeds that a Sim has planted since the drag began.
        static List<ObjectGuid> SdgHeld(List<ObjectGuid> ids)
        {
            try
            {
                if (ids == null) return ids;
                List<ObjectGuid> left = ids.FindAll(delegate(ObjectGuid id) { return !SdgPlanted(GameObject.GetObject<IGameObject>(id)); });
                if (left.Count == ids.Count || !SdgTry("plantedseed", kSdgSeed)) return ids;
                PatchCounters()[kSdgSeed + 1]++;
                return left;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSdgSeed + 2]++; }
            return ids;
        }

        public class SdgInsertHook
        {
            public bool InsertHook(List<ObjectGuid> objectGuids, int index, bool combineStack)
            {
                List<ObjectGuid> ids = SdgHeld(objectGuids);
                return (ids.Count > 0 || objectGuids.Count == 0) && InsertOrig(ids, index, combineStack);  // nothing left: refused, as when there is no room
            }
            public bool InsertOrig(List<ObjectGuid> objectGuids, int index, bool combineStack) { return false; }
        }

        public class SdgAddHook
        {
            public bool AddHook(List<ObjectGuid> objectGuids) { return AddOrig(SdgHeld(objectGuids)); }  // EA refuses an empty list
            public bool AddOrig(List<ObjectGuid> objectGuids) { return false; }
        }

        // ---- pedestalcancel ----------------------------------------------------------------------------------------------

        // EA's Run with one change: the event "outfit bought" at the end is sent only when the player accepted. (The answer of Create a Sim is
        // cleared in the middle of the method, so a hook around it cannot know it.)
        public class SdgBuyHook : Interaction<Sim, ClothingPedestal>
        {
            protected override bool Run() { return false; }

            public bool RunHook()
            {
                if (IntroTutorial.IsRunning && !IntroTutorial.AreYouExitingTutorial()) return false;
                if (!Target.RouteToPedestal(Actor, true)) return false;
                if (Sims3.Gameplay.UI.Responder.Instance.OptionsModel.SaveGameInProgress) return false;
                bool took = GameStates.WaitForInteractionStateChangeSemaphore(Actor, ExitReason.Default);
                sSdgTook.SetValue(this, took);
                if (!took || !Actor.IsSelectable) return false;
                while (Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Pause || MoveDialog.InProgress()) Simulator.Sleep(0u);
                StandardEntry();
                BeginCommodityUpdates();
                EnterStateMachine("ShoppingPedestal", "Enter", "x");
                SetParameter("x:Age", Actor.SimDescription.Age);
                AnimateSim("Change Item");
                SimDescription sim = Actor.SimDescription;
                int cost = (int)sSdgCost.GetValue(null);
                bool went = false, cancelled = false;
                if (Actor.FamilyFunds >= cost)
                {
                    CASChangeReporter.Instance.ClearChanges();
                    GameStates.TransitionToCASDresserMode();
                    float years = sim.AgingYearsSinceLastAgeTransition;
                    try
                    {
                        CASLogic.GetSingleton().LoadSim(sim, Target.DisplayCategory, 0);
                        while (GameStates.NextInWorldStateId != InWorldState.SubState.LiveMode) Simulator.Sleep(0u);
                        CASChangeReporter.Instance.SendChangedEvents(Actor);
                        went = true;
                        cancelled = CASChangeReporter.Instance.CasCancelled;
                        if (!cancelled && !Actor.IsOnHomeLot(Target)) sim.Household.ModifyFamilyFunds(-cost);
                        CASChangeReporter.Instance.ClearChanges();
                        Actor.InteractionQueue.CancelAllInteractionsByType((InteractionDefinition)sSdgOrder.GetValue(null));
                    }
                    finally { sim.AgingYearsSinceLastAgeTransition = years; }
                }
                AnimateSim("Exit");
                EndCommodityUpdates(true);
                StandardExit();
                if (Actor.CurrentOutfitIndex > sim.GetOutfitCount(Actor.CurrentOutfitCategory)) Actor.UpdateOutfitInfo();
                Actor.RecreateOccupationOutfits();
                ((Sims3.Gameplay.UI.HudModel)Sims3.UI.Responder.Instance.HudModel).NotifySimChanged(Actor.ObjectId);
                if (!SdgBought(went, cancelled) && SdgTry("pedestalcancel", kSdgBuy)) { PatchCounters()[kSdgBuy + 1]++; return true; }
                EventTracker.SendEvent(EventTypeId.kBoughtOutfitFromPedestal, Actor, Target);
                return true;
            }
            public bool RunOrig() { return false; }
        }
    }
}
