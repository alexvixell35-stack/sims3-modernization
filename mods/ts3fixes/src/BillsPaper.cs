using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Bills, mail and the newspaper (docs/12273). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   billgone     [115823-115825] "Pay all bills" does not charge a bill that was paid or taken away while the Sim was on his way
    //   billputaway  [115826-115828] a payment that ends early puts the bill away instead of leaving it in the hand
    //   paperback    [115829-115831] a newspaper from the pocket goes back there when the Sim can't get to his reading spot
    //   mailempty    [115832-115834] a Sim sent for the mail turns away when the mailbox is empty by the time he is there
    public static partial class Fixes
    {
        const int kBpqGone = 115823, kBpqAway = 115826, kBpqPaper = 115829, kBpqMail = 115832;
        const BindingFlags kBpqAll = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sBpqPayOne = typeof(Bill).GetNestedType("PayBill", kBpqAll), sBpqPayAll = typeof(Bill).GetNestedType("PayAllBills", kBpqAll),
            sBpqBoxPay = typeof(Mailbox).GetNestedType("PayAllBills", kBpqAll), sBpqGetMail = typeof(Mailbox).GetNestedType("GetMail", kBpqAll);

        static bool BpqHave(string sw, Type t, string name)
        {
            if (t != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplyBillsPaper()
        {
            if (ShortcutOn("billgone") && BpqHave("billgone", sBpqPayOne, "Bill.PayBill") && BpqHave("billgone", sBpqPayAll, "Bill.PayAllBills") && BpqHave("billgone", sBpqBoxPay, "Mailbox.PayAllBills"))
                Patch(typeof(Bill), "DestroyBill", new Type[] { typeof(bool) }, typeof(BpqGoneHook), "DestroyHook", "DestroyOrig");
            if (ShortcutOn("billputaway"))
            {
                if (BpqHave("billputaway", sBpqPayOne, "Bill.PayBill"))
                    Patch(typeof(Bill).GetNestedType("PayBill", kBpqAll), "TryMakingBillPayment", new Type[] { typeof(bool) }, typeof(BpqOneHook), "PayHook", "PayOrig");
                if (BpqHave("billputaway", sBpqPayAll, "Bill.PayAllBills"))
                    Patch(typeof(Bill).GetNestedType("PayAllBills", kBpqAll), "TryMakingPaymentOfAllBills", new Type[] { typeof(bool) }, typeof(BpqAllHook), "PayHook", "PayOrig");
                if (BpqHave("billputaway", sBpqBoxPay, "Mailbox.PayAllBills"))
                    Patch(typeof(Mailbox).GetNestedType("PayAllBills", kBpqAll), "PayBillsAnimationAndFundsUpdate", new Type[] { typeof(List<Bill>), typeof(int), typeof(Bill) }, typeof(BpqBoxHook), "PayHook", "PayOrig");
            }
            if (ShortcutOn("paperback"))
                Patch(typeof(Newspaper), "StartUsingNewspaper", new Type[] { typeof(bool), typeof(bool), typeof(Sim), typeof(StateMachineClient) }, typeof(BpqPaperHook), "StartHook", "StartOrig");
            if (ShortcutOn("mailempty") && BpqHave("mailempty", sBpqGetMail, "Mailbox.GetMail"))
                Patch(typeof(Mailbox).GetNestedType("GetMail", kBpqAll), "Run", Type.EmptyTypes, typeof(BpqMailHook), "RunHook", "RunOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is somebody else about to charge this bill? all: he pays all bills; one: he pays a single bill; his: it is this one; self: it is he who takes the bill away now.
        internal static bool BpqPending(bool all, bool one, bool his, bool self) { return !self && (all || one && his); }

        // Is the paper lost? It was in the pocket, the start failed, and now it is nowhere. EA's own caller that puts it back is left to it.
        internal static bool BpqLost(bool had, bool ok, bool nowhere, bool callerDoes) { return had && !ok && nowhere && !callerDoes; }

        // ---- billgone ----------------------------------------------------------------------------------------------------

        // Another Sim of the household whose payment is under way: his list of bills may hold this one.
        static Sim BpqPayer(Bill b, out bool selfPaysOne)
        {
            selfPaysOne = false;
            Sim found = null;
            if (b.OriginatingHousehold == null || b.OriginatingHousehold.Sims == null) return null;
            foreach (Sim s in b.OriginatingHousehold.Sims)
            {
                InteractionInstance i = s == null || s.InteractionQueue == null ? null : s.InteractionQueue.GetCurrentInteraction();
                if (i == null) continue;
                Type t = i.GetType();
                bool one = t == sBpqPayOne, his = object.ReferenceEquals(i.Target, b), self = s.ObjectId == Simulator.CurrentTask;
                if (self && one && his) selfPaysOne = true;
                if (BpqPending(t == sBpqPayAll || t == sBpqBoxPay, one, his, self)) found = s;
            }
            return found;
        }

        // The charging loops skip a bill that somebody uses, except the one the Sim carries himself. So a bill that is taken away while a payment is
        // under way gets a user, and its amount is set to nothing for the one who carries it. EA's PayBill takes its bill away first
        // and reads the amount afterwards: there the amount stays.
        public class BpqGoneHook
        {
            public void DestroyHook(bool playEffect)
            {
                Bill b = (Bill)(object)this;
                Sim payer = null;
                bool keep = false;
                try { payer = BpqPayer(b, out keep); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBpqGone + 2]++; }
                DestroyOrig(playEffect);
                if (payer == null) return;
                if (!ShortcutOn("billgone")) { PatchCounters()[kBpqGone]++; return; }
                b.ActorsUsingMe.Add(payer);
                if (!keep) b.Amount = 0u;
                PatchCounters()[kBpqGone + 1]++;
            }
            public void DestroyOrig(bool playEffect) { } // receives Bill.DestroyBill(bool)'s original body
        }

        // ---- billputaway -------------------------------------------------------------------------------------------------

        // After a payment that did not go through. EA's own exits have put the bill away already, then the hand is empty.
        static void BpqAway(InteractionInstance ii, Bill b, bool toPocket)
        {
            try
            {
                Sim s = ii.InstanceActor;
                if (s == null || s.HasBeenDestroyed || b == null || b.HasBeenDestroyed || !object.ReferenceEquals(s.GetObjectInRightHand(), b)) return;
                if (!ShortcutOn("billputaway")) { PatchCounters()[kBpqAway]++; return; }
                if (s.CarryStateMachine == null) b.GetRidOfBillInHand(s, toPocket);
                else b.PutBillAway(s, toPocket);
                PatchCounters()[object.ReferenceEquals(s.GetObjectInRightHand(), b) ? kBpqAway + 2 : kBpqAway + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBpqAway + 2]++; }
        }

        public class BpqOneHook
        {
            public bool PayHook(bool fromPocket)
            {
                if (PayOrig(fromPocket)) return true;
                InteractionInstance ii = (InteractionInstance)(object)this;
                BpqAway(ii, ii.Target as Bill, fromPocket);
                return false;
            }
            public bool PayOrig(bool fromPocket) { return false; } // receives Bill.PayBill.TryMakingBillPayment's original body
        }

        public class BpqAllHook
        {
            public bool PayHook(bool fromPocket)
            {
                if (PayOrig(fromPocket)) return true;
                InteractionInstance ii = (InteractionInstance)(object)this;
                BpqAway(ii, ii.Target as Bill, fromPocket);
                return false;
            }
            public bool PayOrig(bool fromPocket) { return false; } // receives Bill.PayAllBills.TryMakingPaymentOfAllBills's original body
        }

        public class BpqBoxHook
        {
            public bool PayHook(List<Bill> bills, int total, Bill carried)
            {
                if (PayOrig(bills, total, carried)) return true;
                BpqAway((InteractionInstance)(object)this, carried, true);  // the pocket, as in EA's own exit of this method for "not enough money"
                return false;
            }
            public bool PayOrig(List<Bill> bills, int total, Bill carried) { return false; } // receives Mailbox.PayAllBills.PayBillsAnimationAndFundsUpdate's original body
        }

        // ---- paperback ---------------------------------------------------------------------------------------------------

        static void BpqPaper(Newspaper n, Sim s, bool ok, bool ended)
        {
            try
            {
                if (s == null || s.HasBeenDestroyed || s.Inventory == null) return;
                // CheckTheChocolateReport puts the paper back itself; twice would list it twice. A reset ends it before it gets there.
                InteractionInstance now = ended && s.InteractionQueue != null ? s.InteractionQueue.GetCurrentInteraction() : null;
                bool callerDoes = now != null && now.GetType().Name == "CheckTheChocolateReport";
                if (!BpqLost(true, ok, !n.HasBeenDestroyed && !n.InInventory && n.Parent == null, callerDoes)) return;
                if (!ShortcutOn("paperback")) { PatchCounters()[kBpqPaper]++; return; }
                // "temporary": the plain call destroys the item when the Sim is an NPC. He had it before, so it stays his.
                PatchCounters()[s.Inventory.TryToAddTemporary(n) && s.Inventory.Contains(n) ? kBpqPaper + 1 : kBpqPaper + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBpqPaper + 2]++; }
        }

        public class BpqPaperHook
        {
            public bool StartHook(bool inInventory, bool trySitting, Sim actor, StateMachineClient smc)
            {
                Newspaper n = (Newspaper)(object)this;
                bool had = inInventory && actor != null && actor.Inventory != null && actor.Inventory.Contains(n);
                bool ok = false, ended = false;
                try { ok = StartOrig(inInventory, trySitting, actor, smc); ended = true; }
                finally { if (had && !ok) BpqPaper(n, actor, ok, ended); }  // also when the Sim is reset on the way
                return ok;
            }
            public bool StartOrig(bool inInventory, bool trySitting, Sim actor, StateMachineClient smc) { return false; } // receives Newspaper.StartUsingNewspaper's original body
        }

        // ---- mailempty ---------------------------------------------------------------------------------------------------

        // Switch off: did he open an empty box? It was empty already when he set off, or the first thing that lay in it was taken by somebody else. A letter or present is used up when it is taken, so a destroyed one says nothing.
        static bool BpqTaken(IGameObject first, Mailbox box, Sim s)
        {
            if (first == null) return !box.FlagUp;
            if (box.Inventory.Contains(first) || s.Inventory.Contains(first)) return false;
            return first is Bill || !first.HasBeenDestroyed;
        }

        public class BpqMailHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                Mailbox box = ii.Target as Mailbox;
                Sim s = ii.InstanceActor;
                // Townies go to an empty box on purpose (Lot, FakeSingleton).
                if (box == null || s == null || ii.InteractionDefinition.GetType().Name == "FakeGetMailDefinition") return RunOrig();
                if (!ShortcutOn("mailempty"))
                {
                    IGameObject first = null;
                    foreach (IGameObject o in box.Inventory.FindAll<IGameObject>(false)) { first = o; break; }
                    bool ran = RunOrig();
                    if (ran && BpqTaken(first, box, s)) PatchCounters()[kBpqMail]++;
                    return ran;
                }
                // The same walk EA's body begins with. When he has arrived, that body finds him on the spot already, as in EA's own bill payment.
                MailboxDoor door = box.GetDoorOfSim(s);
                if (door == null || !s.RouteToSlotAndCheckInUse(box, door.Slot)) return false;
                if (box.FlagUp) return RunOrig();
                PatchCounters()[kBpqMail + 1]++;
                return false;
            }
            public bool RunOrig() { return false; } // receives Mailbox.GetMail.Run's original body
        }
    }
}
