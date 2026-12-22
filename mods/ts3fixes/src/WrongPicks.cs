using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;
using Sims3.UI;

namespace Ts3Fixes
{
    // hugpotionpartner, peepshoopick (tunings kHugPotionPartner, kPeepShooPick, both ON by default, restore EA intent; docs/2204).
    // Two EA picks that take whoever comes first or at random from every Sim on the lot.
    //
    // (a) hugpotionpartner [verified, decompiled MagicCauldronRegency.CurioslyCompulsiveStore.BuffInstanceCurioslyCompulsive.PotionCallback]
    // The store cauldron's Warm Fuzzy potion repeats a callback that draws the hug partner at random from
    // Queries.GetObjects<Sim>(drinker's lot): every Sim on the lot, the drinker itself included, pets, babies and toddlers. The
    // only guard is "more than one Sim". The drinker is then pushed EA's "Friendly Hug" social on that Sim and the Sim is pushed
    // EA's CauldronWaitForHug (an hour's wait for the hug). EA's Friendly Hug takes a human child or older on both sides (its
    // social data: AGE x and y = C,T,Y,A,E), so a draw of the drinker, a pet, a baby or a toddler leaves a Sim waiting an hour
    // for a hug that cannot come (or the drinker queued to hug itself). Fix: for a Warm Fuzzy callback that reaches EA's draw,
    // the draw takes only humans child or older other than the drinker (EA's random pick, EA's two pushes, EA's 30 % notice);
    // with nobody left, nobody is pushed. Every other potion runs EA's body.
    //
    // (b) peepshoopick [verified, decompiled Windows.LookInWindow.Run, Windows.RunTowardsPeepingSimAndShooAway]
    // A Sim peeping through a window of a lot with a household is shooed, at kProbabilityOfSomeoneShooingAway, by list[0] of
    // Lot.GetSims() (every Sim on the lot) at user-directed priority. EA's tunable says the shooer is "a sim (from the intruded
    // household)", the push is only made when the lot has a household, and the shoo plays an adult-rig animation (a_neutral_shoo_x).
    // The shoo's own Test answers true for anyone, so a guest, the maid, a toddler, a baby or a pet was pushed to run at the
    // peeper. Fix: the shoo's Test (reached when EA queues the push) refuses a Sim who is not a human teen or older member of the
    // lot's household, or a sleeping member when an awake one is there, and pushes the same interaction (EA's priority, EA's
    // flags) on the awake teen-or-older member nearest the peeper; with no such member nobody comes. The shoo is only ever pushed
    // by LookInWindow, so no other caller is touched.
    //
    // Counters (block fixes-29600): [29672] hug would (a Warm Fuzzy draw that holds the drinker or a Sim the hug refuses, runtime
    // switch off: EA's draw), [29673] hug draws made from the filtered list, [29674] of those, nobody left (nobody pushed),
    // [29675] shoo would (a shooer this rule refuses, runtime switch off: EA's pick kept), [29676] shooer replaced, [29677] refused
    // with nobody to push, [29678] errors, 29679 spare. Check: WrongPicksChecks.cs.
    public static partial class Fixes
    {
        const int kWpHugWould = 29672, kWpHugFixed = 29673, kWpHugNone = 29674, kWpPeepWould = 29675, kWpPeepFixed = 29676,
            kWpPeepNone = 29677, kWpErrors = 29678;

        const BindingFlags kWpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sWpBuff = typeof(MagicCauldronRegency.CurioslyCompulsiveStore.BuffInstanceCurioslyCompulsive);
        static readonly FieldInfo sWpPotion = sWpBuff.GetField("mSelectedPotion", kWpAll);
        static readonly Type sWpWaitHug = typeof(MagicCauldronRegency).GetNestedType("CauldronWaitForHug", kWpAll);
        static readonly MethodInfo sWpLocalize = typeof(MagicCauldronRegency).GetMethod("LocalizeString", BindingFlags.Static | BindingFlags.NonPublic, null,
            new Type[] { typeof(bool), typeof(string), typeof(object[]) }, null);
        static readonly Type sWpShoo = typeof(Windows).GetNestedType("RunTowardsPeepingSimAndShooAway", kWpAll);
        static readonly Type sWpShooDef = sWpShoo == null ? null : sWpShoo.GetNestedType("Definition", kWpAll);
        static bool sWpPushing;  // our own shoo push re-enters the Test hook (the queue tests what it adds)

        // Pure (also used by the check): may EA's Friendly Hug take this Sim as the drinker's partner? (social data AGE C,T,Y,A,E)
        internal static bool WpHugPartnerOk(bool isDrinker, bool human, bool childOrAbove) { return !isDrinker && human && childOrAbove; }

        // Pure: may this Sim shoo the peeper? A human teen or older member of the lot's household, on the lot, not the peeper.
        internal static bool WpShooerOk(bool member, bool onLot, bool human, bool teenOrAbove, bool isPeeper) { return member && onLot && human && teenOrAbove && !isPeeper; }

        // Pure: is EA's pick refused? Not a shooer, or a sleeping one while an awake shooer is there.
        internal static bool WpShooRefused(bool ok, bool sleeping, bool awakeOther) { return !ok || (sleeping && awakeOther); }

        // True when the Warm Fuzzy callback was handled here (EA's body is not run).
        static bool WpHug(MagicCauldronRegency.CurioslyCompulsiveStore.BuffInstanceCurioslyCompulsive b)
        {
            if (b == null || sWpPotion == null || sWpWaitHug == null) return false;
            Sim drinker = b.mAffectedSim;
            if (drinker == null || drinker.HasBeenDestroyed || drinker.IsSleeping || drinker.IsAtWork || drinker.LotCurrent == null) return false;
            object p = sWpPotion.GetValue(b);
            if (!(p is MagicCauldronRegency.PotionType) || (MagicCauldronRegency.PotionType)p != MagicCauldronRegency.PotionType.WarmFuzzy) return false;
            Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>(drinker.LotCurrent);
            if (all == null || all.Length == 1) return false;  // EA pushes nothing for a lone drinker
            List<Sim> ok = new List<Sim>();
            foreach (Sim s in all)
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.InteractionQueue != null
                    && WpHugPartnerOk(s == drinker, s.SimDescription.IsHuman, s.SimDescription.ChildOrAbove)) ok.Add(s);
            int[] c = PatchCounters();
            if (!ShortcutOn("hugpotionpartner")) { if (ok.Count < all.Length) c[kWpHugWould]++; return false; }  // switch flipped off after load: EA's draw
            c[kWpHugFixed]++;
            if (ok.Count == 0) c[kWpHugNone]++;
            else
            {
                Sim partner = RandomUtil.GetRandomObjectFromList(ok);
                SocialInteractionA.Definition hug = new SocialInteractionA.Definition("Friendly Hug", new string[0], null, false);
                drinker.InteractionQueue.Add(hug.CreateInstance(partner, drinker, drinker.InheritedPriority(), false, false));
                InteractionDefinition wait = sWpWaitHug.GetField("Singleton", BindingFlags.Static | BindingFlags.Public).GetValue(null) as InteractionDefinition;
                if (wait != null) partner.InteractionQueue.Add(wait.CreateInstance(drinker, partner, partner.InheritedPriority(), false, false));
            }
            // EA's tail for this potion (its action list is empty): a 30 % notice
            if (sWpLocalize != null && RandomUtil.RandomChance(30f))
            {
                string text = sWpLocalize.Invoke(null, new object[] { drinker.IsFemale, "CallbackSpell" + MagicCauldronRegency.PotionType.WarmFuzzy, new object[] { drinker } }) as string;
                if (text != null) drinker.ShowTNSIfSelectable(text, StyledNotification.NotificationStyle.kGameMessagePositive);
            }
            return true;
        }

        static bool WpShooerOkFor(Sim s, Lot lot, Household h, Sim peeper)
        {
            return s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.InteractionQueue != null
                && WpShooerOk(s.Household == h, s.LotCurrent == lot, s.SimDescription.IsHuman, s.SimDescription.TeenOrAbove, s == peeper);
        }

        // False when EA's shooer a is refused (another one pushed, or nobody).
        static bool WpShoo(Sim a, Sim peeper)
        {
            if (sWpPushing || a == null || peeper == null || sWpShoo == null) return true;
            Lot lot = a.LotCurrent;
            Household h = lot == null ? null : lot.Household;
            if (h == null || h.Sims == null) return true;  // EA pushes only on a lot with a household
            bool ok = WpShooerOkFor(a, lot, h, peeper);
            Sim best = null;
            float bestD = float.MaxValue;
            foreach (Sim s in h.Sims)
            {
                if (s == a || !WpShooerOkFor(s, lot, h, peeper) || s.IsSleeping) continue;
                float d = s.GetDistanceToObjectSquared(peeper);
                if (d < bestD) { best = s; bestD = d; }
            }
            if (!WpShooRefused(ok, ok && a.IsSleeping, best != null)) return true;
            int[] c = PatchCounters();
            if (!ShortcutOn("peepshoopick")) { c[kWpPeepWould]++; return true; }  // switch flipped off after load: EA's pick kept
            if (best == null) { c[kWpPeepNone]++; return false; }
            InteractionDefinition shoo = sWpShoo.GetField("Singleton", BindingFlags.Static | BindingFlags.Public).GetValue(null) as InteractionDefinition;
            if (shoo == null) return true;
            sWpPushing = true;
            try { best.InteractionQueue.Add(shoo.CreateInstance(peeper, best, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true)); }
            finally { sWpPushing = false; }
            c[kWpPeepFixed]++;
            return false;
        }

        static void ApplyWrongPicks()
        {
            ApplyHugPotionPartner();
            ApplyPeepShooPick();
        }

        static void ApplyHugPotionPartner()
        {
            if (!ShortcutOn("hugpotionpartner")) return;
            Patch(typeof(MagicCauldronRegency.CurioslyCompulsiveStore.BuffInstanceCurioslyCompulsive), "PotionCallback", typeof(WpHugHook), "PotionCallbackHook", "PotionCallbackOrig");
        }

        static void ApplyPeepShooPick()
        {
            if (!ShortcutOn("peepshoopick")) return;
            if (sWpShooDef == null) { PatchCounters()[kWpErrors]++; return; }
            Patch(sWpShooDef, "Test", typeof(WpShooHook), "TestHook", "TestOrig");
        }

        public class WpHugHook
        {
            public void PotionCallbackHook()
            {
                try { if (WpHug((object)this as MagicCauldronRegency.CurioslyCompulsiveStore.BuffInstanceCurioslyCompulsive)) return; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWpErrors]++; }
                PotionCallbackOrig();
            }
            public void PotionCallbackOrig() { } // receives MagicCauldronRegency+CurioslyCompulsiveStore+BuffInstanceCurioslyCompulsive.PotionCallback's original body
        }

        public class WpShooHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (!r) return false;
                try { return WpShoo(a, target); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWpErrors]++; }
                return r;
            }
            // receives Windows+RunTowardsPeepingSimAndShooAway+Definition.Test's original body
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
    }
}
