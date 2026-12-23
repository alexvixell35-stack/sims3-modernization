using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Small faults in household chores (docs/9603). Six switches, all ON by default. No tuning value changes. [verified,
    // decompiled]. Counters are would / fixed / errors.
    //
    //   freshforall   [83150-83152] the bonus of a delicate wash reaches every member of the family, not only the first
    //   binwait       [83153-83155] a Sim with a rubbish bag waits a moment for a busy outdoor bin instead of dropping the bag
    //   secondtrip    [83156-83158] a stack of dishes or a pile of clothes that did not fit into the hands is fetched next
    //   laundryskip   [83159-83161] one hamper or pile out of reach no longer ends the laundry order
    //   toyskip       [83162-83164] one pet toy out of reach no longer ends putting the toys away
    //   billaway      [83165-83167] a bill goes back to its place when the mailbox is busy
    public static partial class Fixes
    {
        const int kHfxFresh = 83150, kHfxBin = 83153, kHfxTrip = 83156, kHfxLaundry = 83159, kHfxToy = 83162, kHfxBill = 83165;
        const BindingFlags kHfxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HfxDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HfxTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HfxDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HfxHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sHfxPile = typeof(ClothingPileDry).GetNestedType("CleanUp", kHfxAll), sHfxPay = typeof(Bill).GetNestedType("PayBill", kHfxAll), sHfxPayAll = typeof(Bill).GetNestedType("PayAllBills", kHfxAll),
            sHfxMail = typeof(Sims3.Gameplay.Core.Mailbox).GetNestedType("PayAllBills", kHfxAll), sHfxOutBin = typeof(RecycleBin).Assembly.GetType(typeof(RecycleBin).Namespace + ".RecycleBinOutdoor", false);
        static readonly FieldInfo sHfxMood = typeof(LaundryManager).GetField("mMoodMultiplier", kHfxAll), sHfxExpDry = typeof(LaundryManager).GetField("mWasExpensiveDryerUsed", kHfxAll), sHfxExpWash = typeof(LaundryManager).GetField("mWasExpensiveWasherUsed", kHfxAll),
            sHfxIgnored = typeof(ServingContainer.ServingContainer_CleanUp).GetField("mIgnoreList", kHfxAll), sHfxHelper = typeof(ServingContainer.ServingContainer_CleanUp).GetField("mHelperClass", kHfxAll),
            sHfxRoomStage = typeof(ServingContainer.ServingContainer_CleanUp).GetField("mCleanDishesInRoomStage", kHfxAll), sHfxStages = typeof(InteractionInstance).GetField("mStages", kHfxAll), sHfxCapacity = typeof(ClothingPileDry).GetField("kCapacity", kHfxAll), sHfxIsBag = typeof(ClothingPileDry).GetField("mIsBag", kHfxAll);

        // simler90's core mod has its own version of the laundry order.
        static bool HfxSimlerCore()
        {
            foreach (AssemblyName an in typeof(Sim).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        static void ApplyChoreFixes()
        {
            if (ShortcutOn("freshforall") && HfxHave("freshforall", sHfxMood, "LaundryManager.mMoodMultiplier") && HfxHave("freshforall", sHfxExpDry, "LaundryManager.mWasExpensiveDryerUsed") && HfxHave("freshforall", sHfxExpWash, "LaundryManager.mWasExpensiveWasherUsed"))
                Patch(typeof(LaundryManager), "AddLaundryBuff", new Type[] { typeof(Sim) }, typeof(HfxFreshHook), "AddHook", "AddOrig");
            if (ShortcutOn("binwait"))
                Patch(typeof(Trashcan), "RouteToCan", new Type[] { typeof(Sim), typeof(IAcceptsGarbage), typeof(bool) }, typeof(HfxBinHook), "RouteHook", "RouteOrig");
            if (ShortcutOn("secondtrip"))
            {
                if (HfxHave("secondtrip", sHfxIgnored, "ServingContainer_CleanUp.mIgnoreList") && HfxHave("secondtrip", sHfxHelper, "ServingContainer_CleanUp.mHelperClass") && HfxHave("secondtrip", sHfxRoomStage, "ServingContainer_CleanUp.mCleanDishesInRoomStage"))
                    Patch(typeof(ServingContainer.ServingContainer_CleanUp), "DoCleanUp", new Type[] { typeof(bool) }, typeof(HfxDishHook), "CleanHook", "CleanOrig");
                if (HfxHave("secondtrip", sHfxPile, "ClothingPileDry.CleanUp") && HfxHave("secondtrip", sHfxCapacity, "ClothingPileDry.kCapacity") && HfxHave("secondtrip", sHfxIsBag, "ClothingPileDry.mIsBag"))
                {
                    World.OnWorldLoadFinishedEventHandler -= HfxWorldLoaded;
                    World.OnWorldLoadFinishedEventHandler += HfxWorldLoaded;
                    Patch(sHfxPile, "Run", Type.EmptyTypes, typeof(HfxPileHook), "RunHook", "RunOrig");
                }
            }
            if (ShortcutOn("laundryskip"))
            {
                if (HfxSimlerCore()) AppliedLog().Add("laundryskip: simler90's core mod has its own laundry order, not installed");
                else
                {
                    Patch(typeof(Hamper), "RouteToHamper", new Type[] { typeof(Sim) }, typeof(HfxHamperHook), "RouteHook", "RouteOrig");
                    Patch(typeof(ClothingPileDry), "PickUp", new Type[] { typeof(Sim) }, typeof(HfxPickHook), "PickHook", "PickOrig");
                }
            }
            if (ShortcutOn("toyskip"))
                Patch(typeof(PetToyCrate.PutAwayToys), "PutOneToyAway", new Type[] { typeof(PetToy) }, typeof(HfxToyHook), "PutHook", "PutOrig");
            if (ShortcutOn("billaway"))
            {
                if (HfxHave("billaway", sHfxPay, "Bill.PayBill")) Patch(sHfxPay, "AnimatePayBillAndUpdateFamilyFunds", new Type[] { typeof(Sims3.Gameplay.Core.Mailbox), typeof(bool) }, typeof(HfxPayHook), "PayHook", "PayOrig");
                if (HfxHave("billaway", sHfxPayAll, "Bill.PayAllBills")) Patch(sHfxPayAll, "AnimatePayAllBills", new Type[] { typeof(Sims3.Gameplay.Core.Mailbox), typeof(List<Bill>), typeof(bool) }, typeof(HfxPayAllHook), "PayHook", "PayOrig");
                if (HfxHave("billaway", sHfxMail, "Mailbox.PayAllBills")) Patch(sHfxMail, "PayBillsAnimationAndFundsUpdate", new Type[] { typeof(List<Bill>), typeof(int), typeof(Bill) }, typeof(HfxMailHook), "PayHook", "PayOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The mood of a "Fresh Clothing" moodlet that has not had the bonus yet, 0 = it has, or there is none.
        internal static int HfxRaised(int now, int plain, float bonus)
        {
            int up = (int)(plain * bonus);
            return bonus == 1f || now != plain || up == plain ? 0 : up;
        }

        // Is it worth waiting for this bin? Only for somebody with rubbish in his hands, and only because it is busy.
        internal static bool HfxWait(bool reached, bool asksForBusy, bool busy, bool holds, bool outdoor, bool cancelled) { return !reached && asksForBusy && busy && holds && outdoor && !cancelled; }

        // ---- freshforall -------------------------------------------------------------------------------------------------

        public class HfxFreshHook
        {
            public static void AddHook(Sim actor)
            {
                AddOrig(actor);
                try
                {
                    LaundryManager m = actor == null || actor.LotHome == null ? null : actor.LotHome.LaundryManager;
                    if (m == null) return;
                    BuffNames name = (bool)sHfxExpDry.GetValue(m) && (bool)sHfxExpWash.GetValue(m) ? BuffNames.VeryFreshClothing : BuffNames.FreshClothing;
                    BuffInstance b = actor.BuffManager.GetElement(name);
                    int up = b == null ? 0 : HfxRaised(b.mEffectValue, BuffManager.BuffDictionary[(ulong)name].EffectValue, (float)sHfxMood.GetValue(m));
                    if (up == 0 || !HfxTry("freshforall", kHfxFresh)) return;
                    actor.BuffManager.ChangeMoodValue(b, up);
                    HfxDone(b.mEffectValue == up, kHfxFresh);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHfxFresh + 2]++; }
            }
            public static void AddOrig(Sim actor) { }
        }

        // ---- binwait -----------------------------------------------------------------------------------------------------

        public class HfxBinHook
        {
            public static bool RouteHook(Sim sim, IAcceptsGarbage can, bool checkInUse)
            {
                bool r = RouteOrig(sim, can, checkInUse);
                if (r || sim == null || can == null || !HfxWait(r, checkInUse, can.InUse, sim.GetObjectInRightHand() is TrashPile, can is TrashcanOutside || sHfxOutBin != null && sHfxOutBin.IsInstanceOfType(can) || can is WasteChute, sim.HasExitReason(ExitReason.Canceled))
                    || !HfxTry("binwait", kHfxBin)) return r;
                sim.RemoveExitReason(ExitReason.RouteFailed | ExitReason.ObjectInUse | ExitReason.ObjectStateChanged);
                // as long as EA lets a Sim with dirty dishes in his hands wait for a busy dishwasher (20 game minutes in the shipped tuning)
                DateAndTime since = SimClock.CurrentTime();
                sim.LoopIdle();
                while (can.InUse && !sim.HasExitReason(ExitReason.Default) && SimClock.ElapsedTime(TimeUnit.Minutes, since) < Dishwasher.kTimeToWaitInLine) Simulator.Sleep(10u);
                if (can.InUse || sim.HasExitReason(ExitReason.Default)) return false;  // EA goes on as without the wait
                r = RouteOrig(sim, can, checkInUse);
                if (r) PatchCounters()[kHfxBin + 1]++;
                return r;
            }
            public static bool RouteOrig(Sim sim, IAcceptsGarbage can, bool checkInUse) { return false; }
        }

        // ---- secondtrip --------------------------------------------------------------------------------------------------

        // The rest of EA's round: does the queue have it already?
        static bool HfxGoesOn(Sim s, InteractionDefinition def)
        {
            foreach (InteractionInstance q in s.InteractionQueue.InteractionList)
                if (q != null && q != s.CurrentInteraction && q.InteractionDefinition.GetType() == def.GetType()) return true;
            return false;
        }

        static void HfxNextStack(InteractionInstance i)
        {
            try
            {
                Sim s = i.InstanceActor;
                IList left = sHfxIgnored.GetValue(i) as IList;
                if (s == null || left == null || left.Count == 0 || s.HasExitReason(ExitReason.Canceled) || HfxGoesOn(s, i.InteractionDefinition)) return;
                bool roomOnly = i.ActiveStage != null && i.ActiveStage == sHfxRoomStage.GetValue(i);
                object h = sHfxHelper.GetValue(i);
                FieldInfo rf = h == null ? null : h.GetType().GetField("mTargetRoomId", kHfxAll);
                if (rf == null) return;
                foreach (object o in left)
                {
                    ServingContainer c = o as ServingContainer;
                    // one plate always fits, so a single one was out of reach; EA's list has the parts of a stack one by one
                    if (c == null || c.HasBeenDestroyed || !c.InWorld || c.InUse || c.Parent is Sim || c.StackList.Count < 2 || c.StackList[0] != (object)c || !c.Washable || !c.IsSpoiled && c.HasFood || c.Parent is IBuffetTable || roomOnly && c.RoomId != (int)rf.GetValue(h)) continue;
                    if (!HfxTry("secondtrip", kHfxTrip)) return;
                    HfxDone(s.InteractionQueue.Add(i.InteractionDefinition.CreateInstance(c, s, i.GetPriority(), i.Autonomous, i.CancellableByPlayer)), kHfxTrip);
                    return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHfxTrip + 2]++; }
        }

        public class HfxDishHook
        {
            public bool CleanHook(bool fromInventory)
            {
                bool r = CleanOrig(fromInventory);
                if (r) HfxNextStack((InteractionInstance)(object)this);
                return r;
            }
            public bool CleanOrig(bool fromInventory) { return false; }
        }

        // Piles that this chain of orders has carried already, per Sim, with the order they are for. A hamper that is full or out of reach
        // makes the Sim put the clothes down again; without this note two such piles would send him to and fro for ever.
        class HfxChain { public ulong Order; public List<ObjectGuid> Piles; }
        static readonly Dictionary<ulong, HfxChain> sHfxChains = new Dictionary<ulong, HfxChain>();
        static void HfxWorldLoaded(object sender, EventArgs e) { sHfxChains.Clear(); }
        internal static List<ObjectGuid> HfxCarried(ulong sim, ulong order)
        {
            HfxChain c;
            bool ours = sHfxChains.TryGetValue(sim, out c) && c.Order == order;
            sHfxChains.Remove(sim);
            return ours ? c.Piles : new List<ObjectGuid>();
        }

        // The first pile is in the Sim's hands with all that fitted. Another one that is too large for the rest of the room in his arms is next.
        static void HfxNextPile(InteractionInstance i, Lot lot, int have)
        {
            try
            {
                Sim s = i.InstanceActor;
                if (s == null || lot == null || s.HasExitReason(ExitReason.Canceled) || HfxGoesOn(s, i.InteractionDefinition)) return;
                int cap = (int)sHfxCapacity.GetValue(null);
                ulong who = s.SimDescription.SimDescriptionId;
                List<ObjectGuid> carried = HfxCarried(who, i.Id);
                carried.Add(i.Target.ObjectId);
                ClothingPileDry best = null;
                foreach (ClothingPileDry p in lot.GetObjects<ClothingPileDry>())
                    if (!carried.Contains(p.ObjectId) && p.InWorld && !p.InUse && p.Parent == null && !(bool)sHfxIsBag.GetValue(p) && have + p.Count > cap && (best == null || s.GetDistanceToObject(p) < s.GetDistanceToObject(best))) best = p;
                if (best == null || !HfxTry("secondtrip", kHfxTrip)) return;
                InteractionInstance next = i.InteractionDefinition.CreateInstance(best, s, i.GetPriority(), i.Autonomous, i.CancellableByPlayer);
                bool added = s.InteractionQueue.Add(next);
                if (added) sHfxChains[who] = new HfxChain { Order = next.Id, Piles = carried };
                HfxDone(added, kHfxTrip);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHfxTrip + 2]++; }
        }

        public class HfxPileHook
        {
            public bool RunHook()
            {
                ClothingPileDry pile = ((InteractionInstance)(object)this).Target as ClothingPileDry;
                Lot lot = pile == null ? null : pile.LotCurrent;
                IList stages = sHfxStages == null ? null : sHfxStages.GetValue(this) as IList;
                bool wholeLot = stages == null || stages.Count < 2 || ((InteractionInstance)(object)this).ActiveStage == stages[1];  // EA's default
                bool r = RunOrig();
                if (r && wholeLot && pile != null && !pile.HasBeenDestroyed) HfxNextPile((InteractionInstance)(object)this, lot, pile.Count);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- laundryskip -------------------------------------------------------------------------------------------------

        // With empty hands EA leaves the reason of a failed walk standing, and the search for clothes ends. With clothes in his
        // hands EA takes the same two reasons away and goes on.
        static void HfxFirst(Sim s, bool ok)
        {
            if (ok || s == null || !(s.CurrentInteraction is WashingMachine.DoLaundry) || s.IsHoldingAnything() || !s.HasExitReason(ExitReason.RouteFailed) && !s.HasExitReason(ExitReason.ObjectInUse)) return;
            // Nothing else left to fetch: EA's ending stays. Without the reason the Sim would go to the washer with empty hands, and EA makes a load there out of nothing.
            if (s.CurrentInteraction.ActiveStage == null || s.CurrentInteraction.ActiveStage.IsComplete(s.CurrentInteraction) || !HfxTry("laundryskip", kHfxLaundry)) return;
            s.RemoveExitReason(ExitReason.RouteFailed | ExitReason.ObjectInUse);
            PatchCounters()[kHfxLaundry + 1]++;
        }

        public class HfxHamperHook
        {
            public bool RouteHook(Sim actor) { bool r = RouteOrig(actor); HfxFirst(actor, r); return r; }
            public bool RouteOrig(Sim actor) { return false; }
        }

        public class HfxPickHook
        {
            public bool PickHook(Sim actor) { bool r = PickOrig(actor); HfxFirst(actor, r); return r; }
            public bool PickOrig(Sim actor) { return false; }
        }

        // ---- toyskip -----------------------------------------------------------------------------------------------------

        public class HfxToyHook
        {
            public void PutHook(PetToy currentToy)
            {
                Sim s = ((InteractionInstance)(object)this).InstanceActor;
                bool was = s != null && s.HasExitReason();
                PutOrig(currentToy);
                // EA ends the round for every toy that was not put away. No toy at all is the real end; a toy out of reach is passed over
                // (EA's list does not offer it again).
                if (currentToy == null || s == null || was || !s.HasExitReason(ExitReason.Finished) || s.HasExitReason(ExitReason.Canceled) || !HfxTry("toyskip", kHfxToy)) return;
                s.RemoveExitReason(ExitReason.Finished | ExitReason.RouteFailed | ExitReason.ObjectInUse);
                PatchCounters()[kHfxToy + 1]++;
            }
            public void PutOrig(PetToy currentToy) { }
        }

        // ---- billaway ----------------------------------------------------------------------------------------------------

        // A bill that is still in the Sim's hand after a payment that did not begin.
        static void HfxBill(InteractionInstance i, bool paid, Bill bill, bool toInventory)
        {
            if (paid || i == null || bill == null || bill.HasBeenDestroyed || i.InstanceActor == null || bill.Parent != i.InstanceActor || !HfxTry("billaway", kHfxBill)) return;
            Sim s = i.InstanceActor;
            if (s.CarryStateMachine == null) CarrySystem.EnterWhileHolding(s, bill);  // the order at the mailbox has ended the carrying already
            bill.PutBillAway(s, toInventory);
            HfxDone(bill.HasBeenDestroyed || bill.Parent != s, kHfxBill);
        }

        public class HfxPayHook
        {
            public bool PayHook(Sims3.Gameplay.Core.Mailbox mailbox, bool fromInventory)
            {
                bool r = PayOrig(mailbox, fromInventory);
                HfxBill((InteractionInstance)(object)this, r, ((InteractionInstance)(object)this).Target as Bill, fromInventory);
                return r;
            }
            public bool PayOrig(Sims3.Gameplay.Core.Mailbox mailbox, bool fromInventory) { return false; }
        }

        public class HfxPayAllHook
        {
            public bool PayHook(Sims3.Gameplay.Core.Mailbox mailbox, List<Bill> allBills, bool fromInventory)
            {
                bool r = PayOrig(mailbox, allBills, fromInventory);
                HfxBill((InteractionInstance)(object)this, r, ((InteractionInstance)(object)this).Target as Bill, fromInventory);
                return r;
            }
            public bool PayOrig(Sims3.Gameplay.Core.Mailbox mailbox, List<Bill> allBills, bool fromInventory) { return false; }
        }

        public class HfxMailHook
        {
            public bool PayHook(List<Bill> allBills, int totalOfAllBills, Bill theCarriedBill)
            {
                bool r = PayOrig(allBills, totalOfAllBills, theCarriedBill);
                HfxBill((InteractionInstance)(object)this, r, theCarriedBill, false);
                return r;
            }
            public bool PayOrig(List<Bill> allBills, int totalOfAllBills, Bill theCarriedBill) { return false; }
        }
    }
}
