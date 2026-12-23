using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Both Sims of a couple get the credit, and nobody pays for what did not take place (docs/12250). All ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   woohoobathboth  [115190-115192] WooHoo in the all-in-one bathroom counts for the partner too
    //   photoboothboth  [115193-115195] a photo for two and Try for Baby in the photo booth count for the partner too
    //   fireworkcancel  [115196-115198] a firework show whose order is cancelled is not booked and not paid
    //   routinegnome    [115199-115201] the Egyptian gnome from the routine machine is really made
    //   boothrefund     [115202-115204] the fee comes back when the partner does not join in (photo booth, love tester)
    //
    // The partner's event is sent after EA's Run has ended well, and only when the partner's own part was not reset on the way.
    public static partial class Fixes
    {
        const int kShcrBath = 115190, kShcrBooth = 115193, kShcrShow = 115196, kShcrGnome = 115199, kShcrRefund = 115202;
        const string kShcrWrong = "MagicGnomeEypt", kShcrRight = "MagicGnomeEgypt";
        const BindingFlags kShcrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ShcrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ShcrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ShcrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ShcrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static readonly Type sShcrWoo = typeof(PhotoBooth).GetNestedType("WooHoo", kShcrAll), sShcrTester = typeof(LoveTesterMachine).GetNestedType("UseWith", kShcrAll);
        static readonly FieldInfo sShcrHooer = sShcrWoo != null ? sShcrWoo.GetField("WooHooer", kShcrAll) : null, sShcrHooee = sShcrWoo != null ? sShcrWoo.GetField("WooHooee", kShcrAll) : null;
        static readonly FieldInfo sShcrMaster = sShcrTester != null ? sShcrTester.GetField("IsMaster", kShcrAll) : null, sShcrCost = typeof(LoveTesterMachine).GetField("kCost", kShcrAll);
        static readonly Type sShcrMind = ShcrOwner(typeof(RoutineMachine), "GetRareItem");
        static readonly FieldInfo sShcrGnomes = sShcrMind != null ? sShcrMind.GetField("kGnomeList", kShcrAll) : null;

        // The nested class that declares this method.
        static Type ShcrOwner(Type outer, string method)
        {
            foreach (Type t in outer.GetNestedTypes(kShcrAll))
                if (!t.ContainsGenericParameters && t.GetMethod(method, kShcrAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null) != null) return t;
            return null;
        }

        static void ApplySharedCredit()
        {
            if (ShortcutOn("woohoobathboth"))
                Patch(typeof(AllInOneBathroom.WoohooInAllInOneBathroom), "Run", Type.EmptyTypes, typeof(ShcrBathHook), "RunHook", "RunOrig");
            bool both = ShortcutOn("photoboothboth"), refund = ShortcutOn("boothrefund");
            if (both || refund) Patch(typeof(PhotoBooth.TakePhotoWith), "Run", Type.EmptyTypes, typeof(ShcrPhotoHook), "RunHook", "RunOrig");
            if (both && ShcrHave("photoboothboth", sShcrHooer, "PhotoBooth+WooHoo.WooHooer") && ShcrHave("photoboothboth", sShcrHooee, "PhotoBooth+WooHoo.WooHooee"))
                Patch(sShcrWoo, "Run", Type.EmptyTypes, typeof(ShcrWooHook), "RunHook", "RunOrig");
            if (refund && ShcrHave("boothrefund", sShcrMaster, "LoveTesterMachine+UseWith.IsMaster") && ShcrHave("boothrefund", sShcrCost, "LoveTesterMachine.kCost"))
                Patch(sShcrTester, "DeductFundsIfMaster", Type.EmptyTypes, typeof(ShcrTesterHook), "PayHook", "PayOrig");
            if (ShortcutOn("fireworkcancel"))
                Patch(typeof(CityHall.ScheduleFireworkShow), "InRabbitHole", Type.EmptyTypes, typeof(ShcrShowHook), "InsideHook", "InsideOrig");
            if (ShortcutOn("routinegnome") && ShcrHave("routinegnome", sShcrGnomes, "RoutineMachine: kGnomeList"))
                Patch(sShcrMind, "GetRareItem", Type.EmptyTypes, typeof(ShcrGnomeHook), "RareHook", "RareOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the partner get the event too? EA's run ended well, and the partner is still at it or has ended his own part well.
        internal static bool ShcrCredits(bool ranWell, bool partnerThere, bool partnerAtIt, bool partnerEnded) { return ranWell && partnerThere && (partnerAtIt || partnerEnded); }

        // Is the fee given back? It was taken, and nothing came of it.
        internal static bool ShcrRefunds(bool paid, bool ranWell) { return paid && !ranWell; }

        // The list with the misspelled name put right, or null when there is nothing to do.
        internal static string[] ShcrNames(string[] list)
        {
            if (list == null || Array.IndexOf(list, kShcrWrong) < 0) return null;
            string[] r = (string[])list.Clone();
            for (int i = 0; i < r.Length; i++) if (r[i] == kShcrWrong) r[i] = kShcrRight;
            return r;
        }

        // ---- the partner's part ----------------------------------------------------------------------------------------------

        // Partners in the photo booth who are through while the one who asked still waits for the strip.
        static readonly List<InteractionInstance> sShcrEnded = new List<InteractionInstance>();

        // Is the Sim of this order still busy with it?
        static bool ShcrAtIt(InteractionInstance i)
        {
            Sim s = i != null ? i.InstanceActor : null;
            return s != null && !s.HasBeenDestroyed && s.CurrentInteraction == i;
        }

        // The partner's Run ended well: remembered until the one who asked is through.
        static void ShcrPartnerEnd(InteractionInstance me, bool ranWell)
        {
            for (int i = sShcrEnded.Count - 1; i >= 0; i--) if (!ShcrAtIt(sShcrEnded[i].LinkedInteractionInstance)) sShcrEnded.RemoveAt(i);  // broken off by a reset
            if (ranWell && ShcrAtIt(me.LinkedInteractionInstance)) sShcrEnded.Add(me);
        }

        static void ShcrCredit(InteractionInstance me, bool ranWell, Sim partner, string sw, int would, EventTypeId id, IGameObject with)
        {
            InteractionInstance his = me.LinkedInteractionInstance;
            bool ended = his != null && sShcrEnded.Remove(his);
            if (!ShcrCredits(ranWell, partner != null && !partner.HasBeenDestroyed && his != null && his.InstanceActor == partner, ShcrAtIt(his), ended) || !ShcrTry(sw, would)) return;
            EventTracker.SendEvent(id, partner, with);
            ShcrDone(true, would);
        }

        // ---- woohoobathboth: EA sends the event for the one who started, the partner's own order sends none --------------------

        public class ShcrBathHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    ShcrCredit(i, r, i.Target as Sim, "woohoobathboth", kShcrBath, EventTypeId.kWooHooInAllInOneBathroom, i.InstanceActor);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShcrBath + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- photoboothboth and boothrefund in the photo booth ---------------------------------------------------------------

        public class ShcrPhotoHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    PhotoBooth.TakePhotoWith i = (PhotoBooth.TakePhotoWith)(object)this;
                    if (i.PhotoMaster != i.Actor) ShcrPartnerEnd(i, r);
                    else
                    {
                        ShcrCredit(i, r, i.PhotoSlave, "photoboothboth", kShcrBooth, EventTypeId.kTakenPhotoInPhotoBooth, i.PhotoMaster);
                        // EA takes the fee right before StandardEntry, and only on a community lot
                        if (ShcrRefunds(i.StandardEntryCalled && i.Target != null && i.Target.LotCurrent != null && i.Target.LotCurrent.IsCommunityLot, r)) ShcrRefund(i.Actor, PhotoBooth.TakePhotoWith.kCostToUsePhotoBooth);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShcrBooth + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // Try for Baby is the one branch in which EA leaves the partner out: WooHoo sends the event for both.
        public class ShcrWooHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    if (!ReferenceEquals(sShcrHooer.GetValue(this), i.InstanceActor)) { ShcrPartnerEnd(i, r); return r; }
                    FieldInfo kind = i.InteractionDefinition.GetType().GetField("RomanticType", kShcrAll);
                    bool baby = kind != null && (PhotoBooth.PhotoBoothRomanticType)kind.GetValue(i.InteractionDefinition) == PhotoBooth.PhotoBoothRomanticType.TryForBaby;
                    ShcrCredit(i, r && baby, sShcrHooee.GetValue(this) as Sim, "photoboothboth", kShcrBooth, EventTypeId.kWoohooInPhotoBooth, i.Target);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShcrBooth + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        static void ShcrRefund(Sim payer, int fee)
        {
            if (payer == null || payer.HasBeenDestroyed || fee <= 0 || !ShcrTry("boothrefund", kShcrRefund)) return;
            int before = payer.FamilyFunds;
            payer.ModifyFunds(fee);
            ShcrDone(payer.FamilyFunds > before, kShcrRefund);
        }

        // ---- boothrefund at the love tester: the fee is taken, then EA waits for the partner -----------------------------------

        public class ShcrTesterHook
        {
            public bool PayHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                int fee = 0;
                bool paid = false;
                try
                {
                    fee = (int)sShcrCost.GetValue(null);
                    paid = (bool)sShcrMaster.GetValue(this) && i.InstanceActor.FamilyFunds >= fee;  // EA's own test
                }
                catch (Exception) { PatchCounters()[kShcrRefund + 2]++; }
                bool r = PayOrig();
                try { if (ShcrRefunds(paid, r)) ShcrRefund(i.InstanceActor, fee); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShcrRefund + 2]++; }
                return r;
            }
            public bool PayOrig() { return false; }
        }

        // ---- fireworkcancel ---------------------------------------------------------------------------------------------------
        // EA's wait is done here first. Cancelled: nothing else runs. Otherwise EA's own body follows; its wait ends at once, because
        // the reason that ended this one is still set, and the changes that have begun are not begun twice.

        public class ShcrShowHook
        {
            public bool InsideHook()
            {
                if (!ShortcutOn("fireworkcancel"))
                {
                    bool r = InsideOrig();
                    if (!r) PatchCounters()[kShcrShow]++;
                    return r;
                }
                Interaction<Sim, CityHall> i = (Interaction<Sim, CityHall>)(object)this;
                i.BeginCommodityUpdates();
                i.StartStages();
                if (i.DoLoop(ExitReason.Default)) return InsideOrig();
                i.EndCommodityUpdates(false);
                PatchCounters()[kShcrShow + 1]++;
                return false;
            }
            public bool InsideOrig() { return false; }
        }

        // ---- routinegnome -----------------------------------------------------------------------------------------------------

        public class ShcrGnomeHook
        {
            public IGameObject RareHook()
            {
                try
                {
                    string[] right = ShcrNames((string[])sShcrGnomes.GetValue(null));
                    if (right != null && ShcrTry("routinegnome", kShcrGnome))
                    {
                        sShcrGnomes.SetValue(null, right);  // the object is named MagicGnomeEgypt in the game's data and everywhere else in EA's code
                        ShcrDone(ShcrNames((string[])sShcrGnomes.GetValue(null)) == null, kShcrGnome);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShcrGnome + 2]++; }
                return RareOrig();
            }
            public IGameObject RareOrig() { return null; }
        }
    }
}
