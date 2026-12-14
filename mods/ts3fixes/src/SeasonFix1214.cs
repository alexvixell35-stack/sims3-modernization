using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Seasons fixes (docs/2045). Seven EA defects in Seasons code (and the gift pile's empty-list throw), each behind a base
    // switch (never a household, selected or unknown-scope Sim) and an `...hh` switch that widens it to those Sims;
    // vaccinationfill has no hh switch (it only routes NPCs, by EA's own test). simler90's core has the same code in every
    // place [verified, decompiled]. Rules: SeasonFix1214Core.cs, tools/selftest/seasonfix1214. No counters, nothing saved;
    // the numbers are statics read by SeasonFix1214Check.
    //
    // 1. kissboothpay (on): KissingBooth.AskToBeKissed.Run, selectable attendant and NPC customer: EA calls
    //    Actor.ModifyFunds(+cost), so the customer is paid and the attendant's "you earned" total never reaches the
    //    household. Sim.ModifyFunds already has a hook (BPhHook, photofunds); it asks SfxKissPayee and hands that credit
    //    to the attendant through EA's ModifyFunds.
    // 2. lovetesteroccult (on): LoveTesterMachine.UseWith.IsOccultWithHigh/LowChemistry test HasOccultType(None), which is
    //    never true: the vampire + human (high) and witch + human (low) rules never fire. After EA's false, the rule is
    //    asked with "no occult type".
    // 3. giftodds (OFF, design): GiftPile.CreateGift's shipped shares (bad 0.15, age 0.9, trait 0.25) sum to 1.3, so the
    //    general gifts are never reached for a Sim with an age or trait list. EA's method runs with the three shares scaled
    //    to sum 1, then they are put back.
    //    giftpileempty (on): GiftPile.OpenNextGift indexes mSimsReady[0] with the list empty (GetGift.Cleanup after the last
    //    ready Sim cancels, or the 30-minute alarm with nobody arrived): ArgumentOutOfRangeException. With the list empty
    //    EA's first lines run (the start alarm is removed) and the pick is skipped.
    // 4. snowdayoff (on): School's snow day sets IsSnowDay only: the day is not a day off, so the end alarm sends "skipped
    //    school", and the flag stays set until the next school morning (the "Snow day" HUD text and the get-out-of-bed
    //    cheer on the next school morning and the weekend). After EA's two-hour handler decides a snow day, EA's holiday
    //    day off is taken; after EA's end-of-day handler the flag is cleared.
    // 5. snowballhitchance (on): SnowWaterFightThrow.DetermineHitChance reads the negative traits and Exhausted on the
    //    target, so a Clumsy target is harder to hit. EA's result is moved as if they were read on the thrower.
    // 6. insideoutsidespam (on): SimUpdate sends kChangedInsideOutsideStatus every update while a Sim is protected from
    //    the sun (umbrella, car, shelter); HealthManager's listener rolls the spring allergy each time. The listener skips
    //    an event that finds the Sim in the state of its last event (one dictionary look-up per event).
    // 7. vaccinationfill (on, no hh): VaccinationSessionSituation.BringRandomSimsToSession routes num more NPCs when the
    //    sick ones did not fill the request, not the rest. EA's body with the second count fixed.
    public static partial class Fixes
    {
        const BindingFlags kSfxNested = BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sSfxKissAsk = typeof(KissingBooth).GetNestedType("AskToBeKissed", kSfxNested);
        static readonly Type sSfxKissPosture = typeof(KissingBooth).GetNestedType("AttendingKissingBooth", kSfxNested);
        static readonly Type sSfxUseWith = typeof(LoveTesterMachine).GetNestedType("UseWith", kSfxNested);
        static readonly FieldInfo sSfxLoveOther = sSfxUseWith == null ? null : sSfxUseWith.GetField("mOtherSim", kInstAll);
        static readonly FieldInfo sSfxGiftBad = typeof(GiftPile).GetField("kBadGiftOdds", kStaticAll);
        static readonly FieldInfo sSfxGiftAge = typeof(GiftPile).GetField("kAgeGiftOdds", kStaticAll);
        static readonly FieldInfo sSfxGiftTrait = typeof(GiftPile).GetField("kTraitGiftOdds", kStaticAll);
        static readonly FieldInfo sSfxGiftReady = typeof(GiftPile).GetField("mSimsReady", kInstAll);
        static readonly FieldInfo sSfxGiftCurrent = typeof(GiftPile).GetField("mCurrentSim", kInstAll);
        static readonly FieldInfo sSfxGiftAlarm = typeof(GiftPile).GetField("mStartOpeningAlarm", kInstAll);
        static readonly FieldInfo sSfxBallTraits = typeof(SnowWaterFight).GetField("kNegativeTraits", kStaticAll);
        static readonly FieldInfo sSfxBallBuffs = typeof(SnowWaterFight).GetField("kNegativeBuffs", kStaticAll);
        static readonly FieldInfo sSfxBallModTrait = typeof(SnowWaterFight).GetField("kModifierPerNegativeTrait", kStaticAll);
        static readonly FieldInfo sSfxBallModBuff = typeof(SnowWaterFight).GetField("kModifierPerNegativeBuff", kStaticAll);
        static readonly MethodInfo sSfxVacCount = typeof(VaccinationSessionSituation).GetMethod("GetNumSimsCurrentlyInSession", kInstAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sSfxVacSick = typeof(VaccinationSessionSituation).GetMethod("BringRandomSickSimTest", kInstAll, null, new Type[] { typeof(Sim), typeof(Lot) }, null);
        static readonly MethodInfo sSfxVacAny = typeof(VaccinationSessionSituation).GetMethod("BringRandomSimTest", kInstAll, null, new Type[] { typeof(Sim), typeof(Lot) }, null);
        static readonly MethodInfo sSfxVacFail = typeof(VaccinationSessionSituation).GetMethod("OnVaccinateeRouteFail", kInstAll, null, new Type[] { typeof(Sim), typeof(float) }, null);
        static readonly Dictionary<ulong, bool> sSfxIoLast = new Dictionary<ulong, bool>();  // Sim object id -> inside at its last event
        static int sSfxKiss, sSfxLove, sSfxGift, sSfxGiftOpen, sSfxSnowOff, sSfxSnowClear, sSfxBall, sSfxIo, sSfxVac, sSfxErrors;

        static string SfxMissing()
        {
            string m = "";
            if (sSfxKissAsk == null) m += " KissingBooth.AskToBeKissed";
            if (sSfxKissPosture == null) m += " KissingBooth.AttendingKissingBooth";
            if (sSfxUseWith == null) m += " LoveTesterMachine.UseWith";
            if (sSfxLoveOther == null) m += " UseWith.mOtherSim";
            if (sSfxGiftBad == null || sSfxGiftAge == null || sSfxGiftTrait == null) m += " GiftPile.k*GiftOdds";
            if (sSfxGiftReady == null || sSfxGiftCurrent == null || sSfxGiftAlarm == null) m += " GiftPile.mSimsReady/mCurrentSim/mStartOpeningAlarm";
            if (sSfxBallTraits == null || sSfxBallBuffs == null || sSfxBallModTrait == null || sSfxBallModBuff == null) m += " SnowWaterFight.kNegative*/kModifierPerNegative*";
            if (sSfxVacCount == null || sSfxVacSick == null || sSfxVacAny == null || sSfxVacFail == null) m += " VaccinationSessionSituation members";
            return m.Trim();
        }

        static void ApplySeasonFix1214()
        {
            string missing = SfxMissing();
            if (missing.Length != 0) AppliedLog().Add("seasonfix1214: not found: " + missing);
            if (sSfxUseWith != null) Patch(sSfxUseWith, "IsOccultWithHighChemistry", Type.EmptyTypes, typeof(SfxLoveHook), "HighHook", "HighOrig");
            if (sSfxUseWith != null) Patch(sSfxUseWith, "IsOccultWithLowChemistry", Type.EmptyTypes, typeof(SfxLoveHook), "LowHook", "LowOrig");
            Patch(typeof(GiftPile), "CreateGift", new Type[] { typeof(Sim), typeof(bool).MakeByRefType() }, typeof(SfxGiftHook), "GiftHook", "GiftOrig");
            Patch(typeof(GiftPile), "OpenNextGift", Type.EmptyTypes, typeof(SfxGiftOpenHook), "OpenHook", "OpenOrig");
            Patch(typeof(School), "RegularWorkDayTwoHourBeforeStartAlarmHandler", Type.EmptyTypes, typeof(SfxSnowHook), "BeforeHook", "BeforeOrig");
            Patch(typeof(School), "RegularWorkDayEndAlarmHandler", Type.EmptyTypes, typeof(SfxSnowHook), "EndHook", "EndOrig");
            Patch(typeof(SnowWaterFight.SnowWaterFightThrow), "DetermineHitChance", new Type[] { typeof(Sim) }, typeof(SfxBallHook), "HitHook", "HitOrig");
            Patch(typeof(HealthManager), "OnSimInsideOutside", new Type[] { typeof(Sims3.Gameplay.EventSystem.Event) }, typeof(SfxIoHook), "IoHook", "IoOrig");
            Patch(typeof(VaccinationSessionSituation), "BringRandomSimsToSession", new Type[] { typeof(int) }, typeof(SfxVacHook), "BringHook", "BringOrig");
        }

        // ---- 1. kissboothpay (called from BPhHook.FundsHook, the one Sim.ModifyFunds hook) ---------------------------------
        // The Sim to pay instead of `customer`, or null for EA's own ModifyFunds. A plain type compare on the customer's
        // current interaction first: every ModifyFunds passes here.
        internal static Sim SfxKissPayee(Sim customer, int delta)
        {
            if (sSfxKissAsk == null || customer == null) return null;
            InteractionInstance i = customer.CurrentInteraction;
            if (i == null || i.GetType() != sSfxKissAsk || !ShortcutOn("kissboothpay")) return null;
            Sim attendant = i.Target as Sim;
            if (attendant == null || attendant.Posture == null) return null;
            if (!SeasonFix1214Core.KissRedirect(true, customer.IsSelectable, attendant.IsSelectable, attendant.Posture.GetType() == sSfxKissPosture, delta)) return null;
            if (!SeasonFix1214Core.Applies(ShortcutOn("kissboothpay"), ShortcutOn("kissboothpayhh"), IsPlayerSim(customer) || IsPlayerSim(attendant))) return null;
            sSfxKiss++;
            return attendant;
        }

        // ---- 2. lovetesteroccult -------------------------------------------------------------------------------------------
        static bool SfxLove(object useWith, OccultTypes occult)
        {
            if (sSfxLoveOther == null || !ShortcutOn("lovetesteroccult")) return false;
            Sim a = ((InteractionInstance)useWith).InstanceActor;
            Sim b = sSfxLoveOther.GetValue(useWith) as Sim;
            if (a == null || b == null || a.SimDescription == null || b.SimDescription == null) return false;
            OccultManager oa = a.SimDescription.OccultManager, ob = b.SimDescription.OccultManager;
            if (oa == null || ob == null) return false;
            if (!SeasonFix1214Core.OccultWithHuman((int)oa.CurrentOccultTypes, (int)ob.CurrentOccultTypes, (int)occult)) return false;
            if (!SeasonFix1214Core.Applies(ShortcutOn("lovetesteroccult"), ShortcutOn("lovetesterocculthh"), IsPlayerSim(a) || IsPlayerSim(b))) return false;
            sSfxLove++;
            return true;
        }

        public class SfxLoveHook
        {
            public bool HighHook()
            {
                if (HighOrig()) return true;
                bool r = false;
                try { r = SfxLove(this, OccultTypes.Vampire); } catch (Exception) { sSfxErrors++; r = false; }
                return r;
            }
            public bool HighOrig() { return false; } // receives LoveTesterMachine.UseWith.IsOccultWithHighChemistry's original header

            public bool LowHook()
            {
                if (LowOrig()) return true;
                bool r = false;
                try { r = SfxLove(this, OccultTypes.Witch); } catch (Exception) { sSfxErrors++; r = false; }
                return r;
            }
            public bool LowOrig() { return false; } // receives LoveTesterMachine.UseWith.IsOccultWithLowChemistry's original header
        }

        // ---- 3. giftodds / giftpileempty -----------------------------------------------------------------------------------
        static bool SfxGiftScale(Sim actor, out float bad, out float age, out float trait, out float scale)
        {
            bad = 0f; age = 0f; trait = 0f; scale = 1f;
            if (sSfxGiftBad == null || sSfxGiftAge == null || sSfxGiftTrait == null || !ShortcutOn("giftodds")) return false;
            bad = (float)sSfxGiftBad.GetValue(null);
            age = (float)sSfxGiftAge.GetValue(null);
            trait = (float)sSfxGiftTrait.GetValue(null);
            scale = SeasonFix1214Core.GiftScale(bad, age, trait);
            if (scale == 1f) return false;
            if (!SeasonFix1214Core.Applies(ShortcutOn("giftodds"), ShortcutOn("giftoddshh"), IsPlayerSim(actor))) return false;
            sSfxGift++;
            return true;
        }

        public class SfxGiftHook
        {
            public IGameObject GiftHook(Sim actor, out bool isGoodGift)
            {
                float bad = 0f, age = 0f, trait = 0f, scale = 1f;
                bool set = false;
                try { set = SfxGiftScale(actor, out bad, out age, out trait, out scale); } catch (Exception) { sSfxErrors++; set = false; }
                if (!set) return GiftOrig(actor, out isGoodGift);
                try
                {
                    sSfxGiftBad.SetValue(null, bad * scale); sSfxGiftAge.SetValue(null, age * scale); sSfxGiftTrait.SetValue(null, trait * scale);
                    return GiftOrig(actor, out isGoodGift);
                }
                finally { sSfxGiftBad.SetValue(null, bad); sSfxGiftAge.SetValue(null, age); sSfxGiftTrait.SetValue(null, trait); }
            }
            public IGameObject GiftOrig(Sim actor, out bool isGoodGift) { isGoodGift = false; return null; } // receives GiftPile.CreateGift's original header
        }

        // True: mSimsReady is empty, EA's lines before the pick have run (the start alarm is removed), skip the rest.
        static bool SfxGiftOpenSkip(GiftPile pile)
        {
            if (sSfxGiftReady == null || sSfxGiftCurrent == null || sSfxGiftAlarm == null || !ShortcutOn("giftpileempty")) return false;
            List<Sim> ready = sSfxGiftReady.GetValue(pile) as List<Sim>;
            if (ready == null || !SeasonFix1214Core.GiftOpenSkip(ready.Count)) return false;
            Sim cur = sSfxGiftCurrent.GetValue(pile) as Sim;
            if (!SeasonFix1214Core.Applies(ShortcutOn("giftpileempty"), ShortcutOn("giftpileemptyhh"), IsPlayerSim(cur))) return false;
            AlarmHandle h = (AlarmHandle)sSfxGiftAlarm.GetValue(pile);
            if (h != AlarmHandle.kInvalidHandle)
            {
                pile.RemoveAlarm(h);
                sSfxGiftAlarm.SetValue(pile, AlarmHandle.kInvalidHandle);
            }
            sSfxGiftOpen++;
            return true;
        }

        public class SfxGiftOpenHook
        {
            public void OpenHook()
            {
                bool skip = false;
                try { skip = SfxGiftOpenSkip((GiftPile)(object)this); } catch (Exception) { sSfxErrors++; skip = false; }
                if (!skip) OpenOrig();
            }
            public void OpenOrig() { } // receives GiftPile.OpenNextGift's original header
        }

        // ---- 4. snowdayoff -------------------------------------------------------------------------------------------------
        // EA's own early returns of the two-hour handler, asked before it runs (TakePaidTimeOff changes IsWorkHour).
        static bool SfxSnowReach(School s)
        {
            if (!ShortcutOn("snowdayoff") || s.OwnerDescription == null || s.OwnerDescription.CreatedSim == null) return false;
            DateAndTime t = SimClock.CurrentTime();
            t.Ticks += SimClock.ConvertToTicks(2.1f, TimeUnit.Hours);
            return s.IsWorkHour(t);
        }

        static void SfxSnowDayOff(School s)
        {
            if (!SeasonFix1214Core.SnowDayOff(true, s.IsSnowDay, s.HasVacationOrLeave)) return;
            if (!SeasonFix1214Core.Applies(ShortcutOn("snowdayoff"), ShortcutOn("snowdayoffhh"), IsPlayerDesc(s.OwnerDescription))) return;
            s.TakePaidTimeOff(1);  // EA's holiday branch: the start alarm takes the day off, the end alarm sees no work hour
            sSfxSnowOff++;
        }

        static void SfxSnowClear(School s)
        {
            if (!s.IsSnowDay || !ShortcutOn("snowdayoff")) return;
            if (!SeasonFix1214Core.Applies(ShortcutOn("snowdayoff"), ShortcutOn("snowdayoffhh"), IsPlayerDesc(s.OwnerDescription))) return;
            s.IsSnowDay = false;
            sSfxSnowClear++;
        }

        public class SfxSnowHook
        {
            public void BeforeHook()
            {
                School s = (School)(object)this;
                bool reach = false;
                try { reach = SfxSnowReach(s); } catch (Exception) { sSfxErrors++; reach = false; }
                BeforeOrig();
                if (!reach) return;
                try { SfxSnowDayOff(s); } catch (Exception) { sSfxErrors++; }
            }
            public void BeforeOrig() { } // receives School.RegularWorkDayTwoHourBeforeStartAlarmHandler's original header

            public void EndHook()
            {
                EndOrig();
                try { SfxSnowClear((School)(object)this); } catch (Exception) { sSfxErrors++; }
            }
            public void EndOrig() { } // receives School.RegularWorkDayEndAlarmHandler's original header
        }

        // ---- 5. snowballhitchance ------------------------------------------------------------------------------------------
        static int SfxCountTraits(Sim s, TraitNames[] list)
        {
            int n = 0;
            if (s == null || s.TraitManager == null || list == null) return 0;
            for (int i = 0; i < list.Length; i++) if (s.TraitManager.HasElement(list[i])) n++;
            return n;
        }

        static int SfxCountBuffs(Sim s, BuffNames[] list)
        {
            int n = 0;
            if (s == null || s.BuffManager == null || list == null) return 0;
            for (int i = 0; i < list.Length; i++) if (s.BuffManager.HasElement(list[i])) n++;
            return n;
        }

        static float SfxHit(Sim actor, Sim target, float ea)
        {
            if (actor == null || target == null || sSfxBallTraits == null || sSfxBallBuffs == null || sSfxBallModTrait == null || sSfxBallModBuff == null || !ShortcutOn("snowballhitchance")) return ea;
            TraitNames[] traits = sSfxBallTraits.GetValue(null) as TraitNames[];
            BuffNames[] buffs = sSfxBallBuffs.GetValue(null) as BuffNames[];
            int ta = SfxCountTraits(actor, traits), tt = SfxCountTraits(target, traits), ba = SfxCountBuffs(actor, buffs), bt = SfxCountBuffs(target, buffs);
            if (ta == tt && ba == bt) return ea;
            if (!SeasonFix1214Core.Applies(ShortcutOn("snowballhitchance"), ShortcutOn("snowballhitchancehh"), IsPlayerSim(actor) || IsPlayerSim(target))) return ea;
            sSfxBall++;
            return SeasonFix1214Core.HitChance(ea, (float)sSfxBallModTrait.GetValue(null), ta, tt, (float)sSfxBallModBuff.GetValue(null), ba, bt);
        }

        public class SfxBallHook
        {
            public float HitHook(Sim targetSim)
            {
                float ea = HitOrig(targetSim);
                float r = ea;
                try { r = SfxHit(((SnowWaterFight.SnowWaterFightThrow)(object)this).Actor, targetSim, ea); } catch (Exception) { sSfxErrors++; r = ea; }
                return r;
            }
            public float HitOrig(Sim targetSim) { return 0f; } // receives SnowWaterFight.SnowWaterFightThrow.DetermineHitChance's original header
        }

        // ---- 6. insideoutsidespam ------------------------------------------------------------------------------------------
        static bool SfxIoSkip(Sims3.Gameplay.EventSystem.Event e)
        {
            if (e == null || !ShortcutOn("insideoutsidespam")) return false;
            Sim sim = e.Actor as Sim;
            if (sim == null) return false;
            bool inside = sim.SimInRabbitHolePosture || sim.RoomId != 0;  // HealthManager.UpdateInsideOutside's test (its pool case aside)
            ulong id = sim.ObjectId.Value;
            bool last = false;
            bool seen = sSfxIoLast.TryGetValue(id, out last);
            if (!seen && sSfxIoLast.Count > 4096) sSfxIoLast.Clear();  // ids of Sims long gone
            sSfxIoLast[id] = inside;
            if (!SeasonFix1214Core.IoSkip(seen, last, inside)) return false;
            if (!SeasonFix1214Core.Applies(ShortcutOn("insideoutsidespam"), ShortcutOn("insideoutsidespamhh"), IsPlayerSim(sim))) return false;
            sSfxIo++;
            return true;
        }

        public class SfxIoHook
        {
            public static ListenerAction IoHook(Sims3.Gameplay.EventSystem.Event e)
            {
                bool skip = false;
                try { skip = SfxIoSkip(e); } catch (Exception) { sSfxErrors++; skip = false; }
                if (skip) return ListenerAction.Keep;  // EA's listener always keeps itself
                return IoOrig(e);
            }
            public static ListenerAction IoOrig(Sims3.Gameplay.EventSystem.Event e) { return ListenerAction.Keep; } // receives HealthManager.OnSimInsideOutside's original header
        }

        // ---- 7. vaccinationfill --------------------------------------------------------------------------------------------
        // EA's three delegates, bound to the situation; false (EA's method runs) when one cannot be made.
        static bool SfxVacPrep(VaccinationSessionSituation v, out Lot.RouteRandomNPCSimsToLotTest sick, out Lot.RouteRandomNPCSimsToLotTest any, out Sims3.Gameplay.Autonomy.Callback fail)
        {
            sick = null; any = null; fail = null;
            if (v == null || sSfxVacCount == null || sSfxVacSick == null || sSfxVacAny == null || sSfxVacFail == null || !ShortcutOn("vaccinationfill")) return false;
            sick = (Lot.RouteRandomNPCSimsToLotTest)Delegate.CreateDelegate(typeof(Lot.RouteRandomNPCSimsToLotTest), v, sSfxVacSick);
            any = (Lot.RouteRandomNPCSimsToLotTest)Delegate.CreateDelegate(typeof(Lot.RouteRandomNPCSimsToLotTest), v, sSfxVacAny);
            fail = (Sims3.Gameplay.Autonomy.Callback)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Autonomy.Callback), v, sSfxVacFail);
            return sick != null && any != null && fail != null;
        }

        public class SfxVacHook
        {
            public void BringHook(int numSimsRequested)
            {
                VaccinationSessionSituation v = (VaccinationSessionSituation)(object)this;
                Lot.RouteRandomNPCSimsToLotTest sick = null, any = null;
                Sims3.Gameplay.Autonomy.Callback fail = null;
                bool mine = false;
                try { mine = SfxVacPrep(v, out sick, out any, out fail); } catch (Exception) { sSfxErrors++; mine = false; }
                if (!mine) { BringOrig(numSimsRequested); return; }
                // EA's body (VaccinationSessionSituation.cs:625-645); only the second count differs
                int numSimsCurrentlyInSession = (int)sSfxVacCount.Invoke(v, null);
                if (numSimsCurrentlyInSession < v.MaxSimsInSessionAtAnyOneTime)
                {
                    int num = numSimsRequested;
                    if (numSimsRequested + numSimsCurrentlyInSession > v.MaxSimsInSessionAtAnyOneTime) num = v.MaxSimsInSessionAtAnyOneTime - numSimsCurrentlyInSession;
                    int num2 = 0;
                    if (GameUtils.IsInstalled(ProductVersion.EP8)) num2 = v.Lot.RouteRandomNPCSimsHere(num, sick, fail);
                    if (num2 != num)
                    {
                        int rest = SeasonFix1214Core.VacSecond(num, num2);
                        if (rest != num) sSfxVac++;
                        num2 = v.Lot.RouteRandomNPCSimsHere(rest, any, fail);
                    }
                }
            }
            public void BringOrig(int numSimsRequested) { } // receives VaccinationSessionSituation.BringRandomSimsToSession's original header
        }

        // ---- check ---------------------------------------------------------------------------------------------------------
        static string SfxSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        static int SfxFundsHook()
        {
            MethodInfo mf = typeof(Sim).GetMethod("ModifyFunds", BindingFlags.Instance | BindingFlags.Public, null, new Type[] { typeof(int) }, null);
            List<Type> on = null;
            return mf != null && sHooksOn.TryGetValue(mf.MethodHandle.Value, out on) && on.Contains(typeof(BPhHook)) ? 1 : 0;
        }

        // 'status': hooks in place (10 on a full install: 9 here plus BPhHook on Sim.ModifyFunds) and, per fix, how often it
        // acted this session: credits moved to the attendant, love-test rules that fired, gift rolls with scaled shares,
        // empty-list opens skipped, snow days off / flags cleared, hit chances moved, inside/outside events skipped,
        // vaccination calls with the second count cut.
        public static string SeasonFix1214Check(string op)
        {
            if (op != "status") return "seasonfix1214 <status>";
            int hooks = EpSwapCount(typeof(SfxLoveHook)) + EpSwapCount(typeof(SfxGiftHook)) + EpSwapCount(typeof(SfxGiftOpenHook)) + EpSwapCount(typeof(SfxSnowHook))
                + EpSwapCount(typeof(SfxBallHook)) + EpSwapCount(typeof(SfxIoHook)) + EpSwapCount(typeof(SfxVacHook)) + SfxFundsHook();
            string missing = SfxMissing();
            return "seasonfix1214: status hooks=" + hooks + "/10 kissboothpay=" + sSfxKiss + " lovetesteroccult=" + sSfxLove + " giftodds=" + sSfxGift
                + " giftpileempty=" + sSfxGiftOpen + " snowdayoff=" + sSfxSnowOff + " snowdayclear=" + sSfxSnowClear + " snowballhitchance=" + sSfxBall
                + " insideoutsidespam=" + sSfxIo + " vaccinationfill=" + sSfxVac + " errors=" + sSfxErrors + " not-found=" + (missing.Length == 0 ? "none" : missing)
                + " switches=" + SfxSw("kissboothpay") + SfxSw("lovetesteroccult") + SfxSw("giftodds") + SfxSw("giftpileempty") + SfxSw("snowdayoff")
                + SfxSw("snowballhitchance") + SfxSw("insideoutsidespam") + (ShortcutOn("vaccinationfill") ? "1" : "0");
        }
    }
}
