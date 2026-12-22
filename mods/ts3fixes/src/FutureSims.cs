using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Time paradox, Bot Building skill, bot shop (docs/8406). Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   traveldeathvisible  [71190-71192] a Sim whom the time paradox cannot kill where he stands does not stay invisible
    //   chipchallengenotice [71193-71195] the "Chipping In" challenge is noticed when the last schematic is learned
    //   botbuypay           [71196-71198] a bought Plumbot is paid for also when it is slow to step off the pedestal
    public static partial class Fixes
    {
        const int kFspVisible = 71190, kFspChip = 71193, kFspPay = 71196;
        const BindingFlags kFspAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FspDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FspTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FspDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FspHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sFspLink = typeof(ServoBotPedestal.PurchaseBot).GetField("mLinkedInteraction", kFspAll);

        static void ApplyFutureSims()
        {
            if (ShortcutOn("traveldeathvisible"))
                Patch(typeof(BuffDoIEvenExist.DeathFromTravelSickness), "Run", Type.EmptyTypes, typeof(FspDeathHook), "RunHook", "RunOrig");
            if (ShortcutOn("chipchallengenotice"))
                Patch(typeof(BotBuildingSkill), "OnLearnedTraitChipSchematic", new Type[] { typeof(TraitChipName) }, typeof(FspChipHook), "LearnHook", "LearnOrig");
            if (ShortcutOn("botbuypay") && FspHave("botbuypay", sFspLink, "PurchaseBot.mLinkedInteraction"))
                Patch(typeof(ServoBotPedestal.PurchaseBot), "Run", Type.EmptyTypes, typeof(FspBuyHook), "RunHook", "RunOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Did this change of the funds pay the price? The funds never go below zero.
        internal static bool FspPaid(float delta, float left, int cost) { return cost > 0 && delta < 0f && (delta == -cost || left <= 0f); }

        // Is the challenge met by this schematic?
        internal static bool FspMet(bool before, bool after) { return !before && after; }

        // ---- traveldeathvisible ------------------------------------------------------------------------------------------

        public class FspDeathHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    // EA fades him out and asks for his death; Sim.Kill refuses on the street, for a pregnant Sim and for an NPC with
                    // no Sim of the player around, and nobody fades him in again
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (s != null && !s.HasBeenDestroyed && !s.IsDying() && !s.SimDescription.IsDead && !s.SimDescription.IsGhost && FspTry("traveldeathvisible", kFspVisible))
                    {
                        s.SetOpacity(1f, BuffDoIEvenExist.FadeInTime);
                        FspDone(true, kFspVisible);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFspVisible + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- chipchallengenotice -----------------------------------------------------------------------------------------

        public class FspChipHook
        {
            public void LearnHook(TraitChipName chip)
            {
                BotBuildingSkill k = (BotBuildingSkill)(object)this;
                bool was = k.IsChippingIn;
                LearnOrig(chip);
                try
                {
                    if (!FspMet(was, k.IsChippingIn) || !FspTry("chipchallengenotice", kFspChip)) return;
                    k.TestForNewLifetimeOpp();  // as after a nanite and a tune-up
                    FspDone(true, kFspChip);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFspChip + 2]++; }
            }
            public void LearnOrig(TraitChipName chip) { }
        }

        // ---- botbuypay ---------------------------------------------------------------------------------------------------

        // What EA's two early returns leave out once the bot is in the household: the price (first one only) and the event.
        // Public: the repro calls it.
        public static void FspSettle(Sim buyer, Sim bot, int cost, bool paid)
        {
            try
            {
                if (buyer == null || bot == null || buyer.HasBeenDestroyed || bot.HasBeenDestroyed || buyer.Household == null || bot.Household != buyer.Household || !FspTry("botbuypay", kFspPay)) return;
                int had = buyer.Household.FamilyFunds;
                if (!paid) buyer.Household.ModifyFamilyFunds(-cost);
                EventTracker.SendEvent(EventTypeId.kBoughtServoBot, buyer, bot);
                FspDone(paid || cost == 0 || buyer.Household.FamilyFunds < had || had == 0, kFspPay);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFspPay + 2]++; }
        }

        // Watches the funds of the buyer during one purchase.
        class FspTill
        {
            public int Cost;
            public bool Paid;
            public ListenerAction OnFunds(Event e)
            {
                FamilyFundsChangedEvent f = e as FamilyFundsChangedEvent;
                if (f != null && FspPaid(f.Delta, f.NewFunds, Cost)) Paid = true;
                return ListenerAction.Keep;
            }
        }

        public class FspBuyHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                FspTill till = new FspTill();
                EventListener l = null;
                try
                {
                    till.Cost = ((ServoBotPedestal)i.Target).ObjectCost;
                    l = EventTracker.AddListener(EventTypeId.kFamilyFundsChanged, till.OnFunds, i.InstanceActor);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFspPay + 2]++; }
                bool r;
                try { r = RunOrig(); }
                finally { if (l != null) EventTracker.RemoveListener(l); }
                if (r || l == null) return r;
                InteractionInstance bot = sFspLink.GetValue(this) as InteractionInstance;  // set only when the bot is in the household
                if (bot != null) FspSettle(i.InstanceActor, bot.InstanceActor, till.Cost, till.Paid);
                return r;
            }
            public bool RunOrig() { return false; }
        }
    }
}
