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
    // place [verified, decompiled]. Rules: SeasonFix1214Core.cs, tools/selftest/seasonfix1214. Nothing saved.
    //
    // Counters (block 23160-23199, 23185-23199 spare). Per fix: would (the case was seen with the runtime switch off and
    // EA's code ran; the detection is read-only and the same on and off), fixed (the fix acted), errors (its catches):
    //   kissboothpay 23160-23162, lovetesteroccult 23163-23165, giftodds 23166-23168, giftpileempty 23169-23171,
    //   snowdayoff 23172 would (day off or flag) / 23173 day off taken / 23174 errors / 23175 flag cleared,
    //   snowballhitchance 23176-23178, insideoutsidespam 23179-23181, vaccinationfill 23182-23184.
    // SeasonFix1214Check "status" and "result [<switch>]" read them; forced repros: tools/harness/repros.json <switch>-force.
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
    //    day off is taken; the flag is cleared once EA's
    //    own text about it has ended (kAfterschoolActivityLength after school: until then the text is what keeps a child with a
    //    club from being shown as missing it).
    // 5. snowballhitchance (on): SnowWaterFightThrow.DetermineHitChance reads the negative traits and Exhausted on the
    //    target, so a Clumsy target is harder to hit. EA's result is moved as if they were read on the thrower.
    // 6. insideoutsidespam (on): SimUpdate sends kChangedInsideOutsideStatus every update while a Sim is protected from
    //    the sun (umbrella, car, shelter); HealthManager's listener rolls the spring allergy each time. The listener skips
    //    an event that finds the Sim in the state of its last event (one dictionary look-up per event).
    // 7. vaccinationfill (on, no hh): VaccinationSessionSituation.BringRandomSimsToSession routes num more NPCs when the
    //    sick ones did not fill the request, not the rest. EA's method runs; while it runs, its second
    //    Lot.RouteRandomNPCSimsHere call (a scoped hook that counts the calls) asks for the rest.
    public static partial class Fixes
    {
        static int sSfxErrors;  // of v0.3.6, used only by the kept released bodies
        static int sSfxVac;  // of v0.3.6, used only by the kept released bodies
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
        static readonly MethodInfo sSfxVacSick = typeof(VaccinationSessionSituation).GetMethod("BringRandomSickSimTest", kInstAll, null, new Type[] { typeof(Sim), typeof(Lot) }, null);
        static readonly MethodInfo sSfxVacAny = typeof(VaccinationSessionSituation).GetMethod("BringRandomSimTest", kInstAll, null, new Type[] { typeof(Sim), typeof(Lot) }, null);
        static readonly Dictionary<ulong, bool> sSfxIoLast = new Dictionary<ulong, bool>();  // Sim object id -> inside at its last event
        internal const int kSfxKissWould = 23160, kSfxKissFixed = 23161, kSfxKissErr = 23162;
        const int kSfxLoveWould = 23163, kSfxLoveFixed = 23164, kSfxLoveErr = 23165;
        const int kSfxGiftWould = 23166, kSfxGiftFixed = 23167, kSfxGiftErr = 23168;
        const int kSfxOpenWould = 23169, kSfxOpenFixed = 23170, kSfxOpenErr = 23171;
        const int kSfxSnowWould = 23172, kSfxSnowOff = 23173, kSfxSnowErr = 23174, kSfxSnowClear = 23175;
        const int kSfxBallWould = 23176, kSfxBallFixed = 23177, kSfxBallErr = 23178;
        const int kSfxIoWould = 23179, kSfxIoFixed = 23180, kSfxIoErr = 23181;
        const int kSfxVacWould = 23182, kSfxVacFixed = 23183, kSfxVacErr = 23184;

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
            if (sSfxVacSick == null || sSfxVacAny == null) m += " VaccinationSessionSituation.BringRandomSickSimTest/BringRandomSimTest";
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
            if (!sSfxSnowLoad) { sSfxSnowLoad = true; World.OnWorldLoadFinishedEventHandler += delegate { SfxSnowLoad(); }; }
            Patch(typeof(SnowWaterFight.SnowWaterFightThrow), "DetermineHitChance", new Type[] { typeof(Sim) }, typeof(SfxBallHook), "HitHook", "HitOrig");
            Patch(typeof(HealthManager), "OnSimInsideOutside", new Type[] { typeof(Sims3.Gameplay.EventSystem.Event) }, typeof(SfxIoHook), "IoHook", "IoOrig");
            Patch(typeof(VaccinationSessionSituation), "BringRandomSimsToSession", new Type[] { typeof(int) }, typeof(SfxVacHook), "BringHook", "BringOrig");
            Patch(typeof(Lot), "RouteRandomNPCSimsHere", new Type[] { typeof(int), typeof(Lot.RouteRandomNPCSimsToLotTest), typeof(Sims3.Gameplay.Autonomy.Callback) }, typeof(SfxVacRouteHook), "RouteHook", "RouteOrig");
        }

        // ---- 1. kissboothpay (called from BPhHook.FundsHook, the one Sim.ModifyFunds hook) ---------------------------------
        // The Sim to pay instead of `customer`, or null for EA's own ModifyFunds. A plain type compare on the customer's
        // current interaction first: every ModifyFunds passes here.
        internal static Sim SfxKissPayee(Sim customer, int delta)
        {
            if (sSfxKissAsk == null || customer == null) return null;
            InteractionInstance i = customer.CurrentInteraction;
            if (i == null || i.GetType() != sSfxKissAsk) return null;
            Sim attendant = i.Target as Sim;
            if (attendant == null || attendant.Posture == null) return null;
            if (!SeasonFix1214Core.KissRedirect(true, customer.IsSelectable, attendant.IsSelectable, attendant.Posture.GetType() == sSfxKissPosture, delta)) return null;
            if (!ShortcutOn("kissboothpay")) { PatchCounters()[kSfxKissWould]++; return null; }  // switch off: EA pays the customer
            if (!SeasonFix1214Core.Applies(true, ShortcutOn("kissboothpayhh"), IsPlayerSim(customer) || IsPlayerSim(attendant))) return null;
            PatchCounters()[kSfxKissFixed]++;
            return attendant;
        }

        // ---- 2. lovetesteroccult -------------------------------------------------------------------------------------------
        static bool SfxLove(object useWith, OccultTypes occult)
        {
            if (sSfxLoveOther == null) return false;
            Sim a = ((InteractionInstance)useWith).InstanceActor;
            Sim b = sSfxLoveOther.GetValue(useWith) as Sim;
            if (a == null || b == null || a.SimDescription == null || b.SimDescription == null) return false;
            OccultManager oa = a.SimDescription.OccultManager, ob = b.SimDescription.OccultManager;
            if (oa == null || ob == null) return false;
            if (!SeasonFix1214Core.OccultWithHuman((int)oa.CurrentOccultTypes, (int)ob.CurrentOccultTypes, (int)occult)) return false;
            if (!ShortcutOn("lovetesteroccult")) { PatchCounters()[kSfxLoveWould]++; return false; }  // switch off: EA's false kept
            if (!SeasonFix1214Core.Applies(true, ShortcutOn("lovetesterocculthh"), IsPlayerSim(a) || IsPlayerSim(b))) return false;
            PatchCounters()[kSfxLoveFixed]++;
            return true;
        }

        public class SfxLoveHook
        {
            public bool HighHook()
            {
                if (HighOrig()) return true;
                bool r = false;
                try { r = SfxLove(this, OccultTypes.Vampire); } catch (Exception) { PatchCounters()[kSfxLoveErr]++; r = false; }
                return r;
            }

            // HighHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool HighHook_v036()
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
                try { r = SfxLove(this, OccultTypes.Witch); } catch (Exception) { PatchCounters()[kSfxLoveErr]++; r = false; }
                return r;
            }

            // LowHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool LowHook_v036()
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
            if (sSfxGiftBad == null || sSfxGiftAge == null || sSfxGiftTrait == null) return false;
            bad = (float)sSfxGiftBad.GetValue(null);
            age = (float)sSfxGiftAge.GetValue(null);
            trait = (float)sSfxGiftTrait.GetValue(null);
            scale = SeasonFix1214Core.GiftScale(bad, age, trait);
            if (scale == 1f) return false;
            if (!ShortcutOn("giftodds")) { PatchCounters()[kSfxGiftWould]++; return false; }  // switch off: EA's shares (sum != 1) kept
            if (!SeasonFix1214Core.Applies(true, ShortcutOn("giftoddshh"), IsPlayerSim(actor))) return false;
            PatchCounters()[kSfxGiftFixed]++;
            return true;
        }

        public class SfxGiftHook
        {
            public IGameObject GiftHook(Sim actor, out bool isGoodGift)
            {
                float bad = 0f, age = 0f, trait = 0f, scale = 1f;
                bool set = false;
                try { set = SfxGiftScale(actor, out bad, out age, out trait, out scale); } catch (Exception) { PatchCounters()[kSfxGiftErr]++; set = false; }
                if (!set) return GiftOrig(actor, out isGoodGift);
                try
                {
                    sSfxGiftBad.SetValue(null, bad * scale); sSfxGiftAge.SetValue(null, age * scale); sSfxGiftTrait.SetValue(null, trait * scale);
                    return GiftOrig(actor, out isGoodGift);
                }
                finally { sSfxGiftBad.SetValue(null, bad); sSfxGiftAge.SetValue(null, age); sSfxGiftTrait.SetValue(null, trait); }
            }

            // GiftHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public IGameObject GiftHook_v036(Sim actor, out bool isGoodGift)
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
            if (sSfxGiftReady == null || sSfxGiftCurrent == null || sSfxGiftAlarm == null) return false;
            List<Sim> ready = sSfxGiftReady.GetValue(pile) as List<Sim>;
            if (ready == null || !SeasonFix1214Core.GiftOpenSkip(ready.Count)) return false;
            if (!ShortcutOn("giftpileempty")) { PatchCounters()[kSfxOpenWould]++; return false; }  // switch off: EA indexes the empty list
            Sim cur = sSfxGiftCurrent.GetValue(pile) as Sim;
            if (!SeasonFix1214Core.Applies(true, ShortcutOn("giftpileemptyhh"), IsPlayerSim(cur))) return false;
            AlarmHandle h = (AlarmHandle)sSfxGiftAlarm.GetValue(pile);
            if (h != AlarmHandle.kInvalidHandle)
            {
                pile.RemoveAlarm(h);
                sSfxGiftAlarm.SetValue(pile, AlarmHandle.kInvalidHandle);
            }
            PatchCounters()[kSfxOpenFixed]++;
            return true;
        }

        public class SfxGiftOpenHook
        {
            public void OpenHook()
            {
                bool skip = false;
                try { skip = SfxGiftOpenSkip((GiftPile)(object)this); } catch (Exception) { PatchCounters()[kSfxOpenErr]++; skip = false; }
                if (!skip) OpenOrig();
            }

            // OpenHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void OpenHook_v036()
            {
                bool skip = false;
                try { skip = SfxGiftOpenSkip((GiftPile)(object)this); } catch (Exception) { sSfxErrors++; skip = false; }
                if (!skip) OpenOrig();
            }
            public void OpenOrig() { } // receives GiftPile.OpenNextGift's original header
        }

        // ---- 4. snowdayoff -------------------------------------------------------------------------------------------------
        static bool sSfxSnowLoad;

        // EA's own early returns of the two-hour handler, asked before it runs (TakePaidTimeOff changes IsWorkHour).
        static bool SfxSnowReach(School s)
        {
            if (s.OwnerDescription == null || s.OwnerDescription.CreatedSim == null) return false;  // read-only, once a school day: asked on and off
            DateAndTime t = SimClock.CurrentTime();
            t.Ticks += SimClock.ConvertToTicks(2.1f, TimeUnit.Hours);
            return s.IsWorkHour(t);
        }

        static void SfxSnowDayOff(School s)
        {
            if (!SeasonFix1214Core.SnowDayOff(true, s.IsSnowDay, s.HasVacationOrLeave)) return;
            if (!ShortcutOn("snowdayoff")) { PatchCounters()[kSfxSnowWould]++; return; }  // switch off: the snow day stays a school day
            if (!SeasonFix1214Core.Applies(true, ShortcutOn("snowdayoffhh"), IsPlayerDesc(s.OwnerDescription))) return;
            s.TakePaidTimeOff(1);  // EA's holiday branch: the start alarm takes the day off, the end alarm sees no work hour
            PatchCounters()[kSfxSnowOff]++;
        }

        // At the end of the school day: the flag goes when EA's snow day text has ended, not before (GetHoursUntilWorkString falls
        // through to "missing the after-school activity" without it). The alarm is not saved; SfxSnowLoad takes it up again.
        static void SfxSnowEnd(School s)
        {
            if (!s.IsSnowDay) return;
            float left = SeasonFix1214Core.SnowFlagHours(SimClock.HoursPassedOfDay, s.FinishTime, AfterschoolActivity.kAfterschoolActivityLength);
            if (left <= 0f) { SfxSnowClear(s); return; }
            AlarmManager.Global.AddAlarm(left, TimeUnit.Hours, delegate
            {
                try { SfxSnowClear(s); } catch (Exception) { PatchCounters()[kSfxSnowErr]++; }
            }, "Ts3Fixes snowdayoff flag", AlarmType.NeverPersisted, null);
        }

        // After a load: a flag of an earlier day goes now, one of today when its text has ended.
        static void SfxSnowLoad()
        {
            foreach (Sim sim in Sims3.Gameplay.Queries.GetObjects<Sim>())
                try
                {
                    School s = sim == null || sim.CareerManager == null ? null : sim.CareerManager.School;
                    if (s == null || !s.IsSnowDay) continue;
                    if (SeasonFix1214Core.SnowFlagToday(s.IsWorkDay, SimClock.HoursPassedOfDay, s.StartTime, s.FinishTime, AfterschoolActivity.kAfterschoolActivityLength))
                    {
                        if (SimClock.HoursPassedOfDay >= s.FinishTime) SfxSnowEnd(s);  // before that EA's end of day comes
                    }
                    else SfxSnowClear(s);
                }
                catch (Exception) { PatchCounters()[kSfxSnowErr]++; }
        }

        static void SfxSnowClear(School s)
        {
            if (!s.IsSnowDay) return;
            if (!ShortcutOn("snowdayoff")) { PatchCounters()[kSfxSnowWould]++; return; }  // switch off: the flag stays set
            if (!SeasonFix1214Core.Applies(true, ShortcutOn("snowdayoffhh"), IsPlayerDesc(s.OwnerDescription))) return;
            s.IsSnowDay = false;
            PatchCounters()[kSfxSnowClear]++;
        }

        public class SfxSnowHook
        {
            public void BeforeHook()
            {
                School s = (School)(object)this;
                bool reach = false;
                try { reach = SfxSnowReach(s); } catch (Exception) { PatchCounters()[kSfxSnowErr]++; reach = false; }
                BeforeOrig();
                if (!reach) return;
                try { SfxSnowDayOff(s); } catch (Exception) { PatchCounters()[kSfxSnowErr]++; }
            }

            // BeforeHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void BeforeHook_v036()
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
                try { SfxSnowEnd((School)(object)this); } catch (Exception) { PatchCounters()[kSfxSnowErr]++; }
            }

            // EndHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void EndHook_v036()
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
            if (actor == null || target == null || sSfxBallTraits == null || sSfxBallBuffs == null || sSfxBallModTrait == null || sSfxBallModBuff == null) return ea;
            TraitNames[] traits = sSfxBallTraits.GetValue(null) as TraitNames[];
            BuffNames[] buffs = sSfxBallBuffs.GetValue(null) as BuffNames[];
            int ta = SfxCountTraits(actor, traits), tt = SfxCountTraits(target, traits), ba = SfxCountBuffs(actor, buffs), bt = SfxCountBuffs(target, buffs);
            if (ta == tt && ba == bt) return ea;
            if (!ShortcutOn("snowballhitchance")) { PatchCounters()[kSfxBallWould]++; return ea; }  // switch off: EA reads the target's
            if (!SeasonFix1214Core.Applies(true, ShortcutOn("snowballhitchancehh"), IsPlayerSim(actor) || IsPlayerSim(target))) return ea;
            PatchCounters()[kSfxBallFixed]++;
            return SeasonFix1214Core.HitChance(ea, (float)sSfxBallModTrait.GetValue(null), ta, tt, (float)sSfxBallModBuff.GetValue(null), ba, bt);
        }

        public class SfxBallHook
        {
            public float HitHook(Sim targetSim)
            {
                float ea = HitOrig(targetSim);
                float r = ea;
                try { r = SfxHit(((SnowWaterFight.SnowWaterFightThrow)(object)this).Actor, targetSim, ea); } catch (Exception) { PatchCounters()[kSfxBallErr]++; r = ea; }
                return r;
            }

            // HitHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public float HitHook_v036(Sim targetSim)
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
            if (e == null) return false;  // the map is kept on and off (one look-up per event, the same cost) so "would" counts
            Sim sim = e.Actor as Sim;
            if (sim == null) return false;
            bool inside = sim.SimInRabbitHolePosture || sim.RoomId != 0;  // HealthManager.UpdateInsideOutside's test (its pool case aside)
            ulong id = sim.ObjectId.Value;
            bool last = false;
            bool seen = sSfxIoLast.TryGetValue(id, out last);
            if (!seen && sSfxIoLast.Count > 4096) sSfxIoLast.Clear();  // ids of Sims long gone
            sSfxIoLast[id] = inside;
            if (!SeasonFix1214Core.IoSkip(seen, last, inside)) return false;
            if (!ShortcutOn("insideoutsidespam")) { PatchCounters()[kSfxIoWould]++; return false; }  // switch off: EA re-rolls
            if (!SeasonFix1214Core.Applies(true, ShortcutOn("insideoutsidespamhh"), IsPlayerSim(sim))) return false;
            PatchCounters()[kSfxIoFixed]++;
            return true;
        }

        public class SfxIoHook
        {
            public static ListenerAction IoHook(Sims3.Gameplay.EventSystem.Event e)
            {
                bool skip = false;
                try { skip = SfxIoSkip(e); } catch (Exception) { PatchCounters()[kSfxIoErr]++; skip = false; }
                if (skip) return ListenerAction.Keep;  // EA's listener always keeps itself
                return IoOrig(e);
            }

            // IoHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static ListenerAction IoHook_v036(Sims3.Gameplay.EventSystem.Event e)
            {
                bool skip = false;
                try { skip = SfxIoSkip(e); } catch (Exception) { sSfxErrors++; skip = false; }
                if (skip) return ListenerAction.Keep;  // EA's listener always keeps itself
                return IoOrig(e);
            }
            public static ListenerAction IoOrig(Sims3.Gameplay.EventSystem.Event e) { return ListenerAction.Keep; } // receives HealthManager.OnSimInsideOutside's original header
        }

        // ---- 7. vaccinationfill --------------------------------------------------------------------------------------------
        // EA's BringRandomSimsToSession always runs. It calls Lot.RouteRandomNPCSimsHere for the sick Sims (only with Seasons)
        // and, when they did not fill the request, once more for anybody: the second call for the session's lot asks for its count
        // less what the first one routed. Without Seasons there is one call only and nothing to lower. Switch off: EA's count
        // stays and the case is counted as "would". Every other call is EA's.
        // The calls are counted, the test is not looked at: another fix that swaps the same method later (audiencehuman,
        // LncLotHook) runs first and may hand on a test of its own around EA's.
        static VaccinationSessionSituation sSfxVacOn;  // the session whose BringRandomSimsToSession runs now, else null
        static int sSfxVacRouted;                      // NPCs its first pass routed
        static int sSfxVacCalls;                       // route calls for its lot so far

        public class SfxVacHook
        {
            public void BringHook(int numSimsRequested)
            {
                VaccinationSessionSituation v = (VaccinationSessionSituation)(object)this;
                bool on = false;
                try { on = v != null && sSfxVacSick != null && sSfxVacAny != null; } catch (Exception) { PatchCounters()[kSfxVacErr]++; on = false; }
                if (!on) { BringOrig(numSimsRequested); return; }
                VaccinationSessionSituation was = sSfxVacOn;
                int wasRouted = sSfxVacRouted, wasCalls = sSfxVacCalls;  // a refused interaction asks for one Sim more from within a pass
                sSfxVacOn = v; sSfxVacRouted = 0; sSfxVacCalls = 0;
                try { BringOrig(numSimsRequested); }
                finally { sSfxVacOn = was; sSfxVacRouted = wasRouted; sSfxVacCalls = wasCalls; }
            }

            // BringHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void BringHook_v036(int numSimsRequested)
            {
                VaccinationSessionSituation v = (VaccinationSessionSituation)(object)this;
                bool on = false;
                try { on = v != null && sSfxVacSick != null && sSfxVacAny != null && ShortcutOn("vaccinationfill"); } catch (Exception) { sSfxErrors++; on = false; }
                if (!on) { BringOrig(numSimsRequested); return; }
                VaccinationSessionSituation was = sSfxVacOn;
                int wasRouted = sSfxVacRouted;
                sSfxVacOn = v; sSfxVacRouted = 0;
                try { BringOrig(numSimsRequested); }
                finally { sSfxVacOn = was; sSfxVacRouted = wasRouted; }
            }
            public void BringOrig(int numSimsRequested) { } // receives VaccinationSessionSituation.BringRandomSimsToSession's original header
        }

        // 1 = the session's first pass, 2 = the one for the Sims still missing, 0 = any other call (EA's)
        static int SfxVacCall(Lot lot)
        {
            if (!ReferenceEquals(lot, sSfxVacOn.Lot)) return 0;
            return SeasonFix1214Core.VacCall(++sSfxVacCalls);
        }

        // of v0.3.6, used only by the kept released body
        static int SfxVacPass(Lot.RouteRandomNPCSimsToLotTest test)
        {
            VaccinationSessionSituation v = sSfxVacOn;
            if (v == null || test == null || test.Method == null) return 0;
            return SeasonFix1214Core.VacPass(ReferenceEquals(test.Target, v), test.Method.Name == sSfxVacSick.Name, test.Method.Name == sSfxVacAny.Name);
        }

        public class SfxVacRouteHook
        {
            public int RouteHook(int numSims, Lot.RouteRandomNPCSimsToLotTest test, Sims3.Gameplay.Autonomy.Callback routeFailedCallback)
            {
                int pass = 0, n = numSims;
                if (sSfxVacOn != null)
                {
                    try { pass = SfxVacCall((Lot)(object)this); if (pass == 2) n = SeasonFix1214Core.VacSecond(numSims, sSfxVacRouted); }
                    catch (Exception) { PatchCounters()[kSfxVacErr]++; pass = 0; n = numSims; }
                }
                if (n != numSims)
                {
                    if (ShortcutOn("vaccinationfill")) PatchCounters()[kSfxVacFixed]++;
                    else { PatchCounters()[kSfxVacWould]++; n = numSims; }  // switch off: EA's count
                }
                int routed = RouteOrig(n, test, routeFailedCallback);
                if (pass == 1) sSfxVacRouted = routed;
                return routed;
            }

            // RouteHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public int RouteHook_v036(int numSims, Lot.RouteRandomNPCSimsToLotTest test, Sims3.Gameplay.Autonomy.Callback routeFailedCallback)
            {
                int pass = 0, n = numSims;
                if (sSfxVacOn != null)
                {
                    try { pass = SfxVacPass(test); if (pass == 2) n = SeasonFix1214Core.VacSecond(numSims, sSfxVacRouted); }
                    catch (Exception) { sSfxErrors++; pass = 0; n = numSims; }
                }
                if (n != numSims) sSfxVac++;
                int routed = RouteOrig(n, test, routeFailedCallback);
                if (pass == 1) sSfxVacRouted = routed;
                return routed;
            }
            public int RouteOrig(int numSims, Lot.RouteRandomNPCSimsToLotTest test, Sims3.Gameplay.Autonomy.Callback routeFailedCallback) { return 0; } // receives Lot.RouteRandomNPCSimsHere's original header
        }

        // ---- check ---------------------------------------------------------------------------------------------------------
        static string SfxSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        static int SfxFundsHook()
        {
            MethodInfo mf = typeof(Sim).GetMethod("ModifyFunds", BindingFlags.Instance | BindingFlags.Public, null, new Type[] { typeof(int) }, null);
            List<Type> on = null;
            return mf != null && sHooksOn.TryGetValue(mf.MethodHandle.Value, out on) && on.Contains(typeof(BPhHook)) ? 1 : 0;
        }

        // 'status': hooks in place (11 on a full install: 10 here plus BPhHook on Sim.ModifyFunds) and, per fix, how often it
        // acted this session (the fixed counters): credits moved to the attendant, love-test rules that fired, gift rolls with
        // scaled shares, empty-list opens skipped, snow days off / flags cleared, hit chances moved, inside/outside events
        // skipped, vaccination calls with the second count cut; errors = all fixes' error counters.
        // 'result' / 'result <switch>': one line per fix (or the one named), also written to ts3native.log for the queues'
        //   logRequire: "<switch> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n"
        //   (snowdayoff: "fixed 23173=n (day off), fixed 23175=n (flag cleared)").
        public static string SeasonFix1214Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result" || op.StartsWith("result "))
            {
                string only = op.Length > 7 ? op.Substring(7).Trim() : "";
                string[] sws = { "kissboothpay", "lovetesteroccult", "giftodds", "giftpileempty", "snowdayoff", "snowballhitchance", "insideoutsidespam", "vaccinationfill" };
                int[] baseSlot = { kSfxKissWould, kSfxLoveWould, kSfxGiftWould, kSfxOpenWould, kSfxSnowWould, kSfxBallWould, kSfxIoWould, kSfxVacWould };
                string all = "";
                for (int i = 0; i < sws.Length; i++)
                {
                    if (only.Length != 0 && only != sws[i]) continue;
                    int w = baseSlot[i];
                    string line = sws[i] + " result (switch " + (ShortcutOn(sws[i]) ? "on" : "off") + "): would " + w + "=" + c[w] + ", ";
                    if (sws[i] == "snowdayoff")
                        line += "fixed " + kSfxSnowOff + "=" + c[kSfxSnowOff] + " (day off), fixed " + kSfxSnowClear + "=" + c[kSfxSnowClear] + " (flag cleared), errors " + kSfxSnowErr + "=" + c[kSfxSnowErr];
                    else
                        line += "fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
                    DiagLine(line);
                    all += (all.Length == 0 ? "" : "\n") + line;
                }
                return all.Length == 0 ? "seasonfix1214: no switch " + only : all;
            }
            if (op != "status") return "seasonfix1214 <status|result [switch]>";
            int hooks = EpSwapCount(typeof(SfxLoveHook)) + EpSwapCount(typeof(SfxGiftHook)) + EpSwapCount(typeof(SfxGiftOpenHook)) + EpSwapCount(typeof(SfxSnowHook))
                + EpSwapCount(typeof(SfxBallHook)) + EpSwapCount(typeof(SfxIoHook)) + EpSwapCount(typeof(SfxVacHook)) + EpSwapCount(typeof(SfxVacRouteHook)) + SfxFundsHook();
            string missing = SfxMissing();
            int errors = c[kSfxKissErr] + c[kSfxLoveErr] + c[kSfxGiftErr] + c[kSfxOpenErr] + c[kSfxSnowErr] + c[kSfxBallErr] + c[kSfxIoErr] + c[kSfxVacErr];
            return "seasonfix1214: status hooks=" + hooks + "/11 kissboothpay=" + c[kSfxKissFixed] + " lovetesteroccult=" + c[kSfxLoveFixed] + " giftodds=" + c[kSfxGiftFixed]
                + " giftpileempty=" + c[kSfxOpenFixed] + " snowdayoff=" + c[kSfxSnowOff] + " snowdayclear=" + c[kSfxSnowClear] + " snowballhitchance=" + c[kSfxBallFixed]
                + " insideoutsidespam=" + c[kSfxIoFixed] + " vaccinationfill=" + c[kSfxVacFixed] + " errors=" + errors + " not-found=" + (missing.Length == 0 ? "none" : missing)
                + " switches=" + SfxSw("kissboothpay") + SfxSw("lovetesteroccult") + SfxSw("giftodds") + SfxSw("giftpileempty") + SfxSw("snowdayoff")
                + SfxSw("snowballhitchance") + SfxSw("insideoutsidespam") + (ShortcutOn("vaccinationfill") ? "1" : "0");
        }
    }
}
