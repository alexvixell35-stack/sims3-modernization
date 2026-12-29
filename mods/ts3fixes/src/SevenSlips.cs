using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Seven slips in EA's code (docs/12602), each with its own switch, all on. [verified, decompiled]
    //   makeoverodds: Styling.GetCustomerReactionType adds the customer's trait bonus INTO the tuned tables: every later makeover of the session is judged with the odds of all customers before.
    //   desirealarm: TraitManager.AddDesireAlarm runs at every trait change and takes the alarm OFF when it is on: after every second change the Sim never thinks of things their traits want.
    //   harvestbest: Collecting.CollectedFromHarvest keeps the best quality of a plant and then overwrites it with the last one.
    //   halfpipeturn: UseHalfPipe takes the whole time since the start off the turn again and again, so a turn with others in line ends far too early.
    //   gnomeposse: MagicGnome.PosseUp sets its next alarm to the CHANCE (0.1) in days instead of the cooldown (1).
    //   jukeboxstay: a jukebox on a community lot goes off as soon as anybody leaves, whoever is still there.
    //   romanceperk: Player -> Don Juan (and Manipulator <-> Casanova) use the same list of better romantic socials: it is taken away again right after it was given.
    // Counters: makeoverodds [120857] would / [120858] put right / [120859] errors, then three each for desirealarm, harvestbest, halfpipeturn, gnomeposse, jukeboxstay, romanceperk [120875-120877].
    public static partial class Fixes
    {
        const int kSvLook = 120857, kSvWish = 120860, kSvPlant = 120863, kSvBoard = 120866, kSvGnome = 120869, kSvMusic = 120872, kSvPerk = 120875;
        const BindingFlags kSvInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, kSvStat = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly string[] sSvTables = { "GoodMakeover", "NormalFailureMakeover", "EpicFailureMakeover", "GoodMakeoverNPC", "NormalFailureMakeoverNPC", "EpicFailureMakeoverNPC" };
        static readonly FieldInfo sSvWishAlarm = typeof(TraitManager).GetField("mTraitDesiredItemsAlarm", kSvInst);
        static readonly FieldInfo sSvWishSim = typeof(TraitManager).GetField("mSimDescription", kSvInst);
        static readonly FieldInfo sSvPerks = typeof(SocialComponent).GetField("IncreasedEffectiveness", kSvInst);
        static readonly FieldInfo sSvPlants = typeof(Collecting).GetField("mHarvestData", kSvInst);
        static readonly Type sSvStats = typeof(Collecting).GetNestedType("HarvestStats", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sSvQuality = sSvStats == null ? null : sSvStats.GetField("quality", kSvInst);
        static readonly Type sSvRide = typeof(HalfPipe).GetNestedType("UseHalfPipe", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sSvStart = sSvRide == null ? null : sSvRide.GetField("mStartTime", kSvInst);
        static readonly FieldInfo sSvTurn = sSvRide == null ? null : sSvRide.GetField("mMaxTimeIfTakingTurns", kSvInst);
        static readonly FieldInfo sSvPosse = typeof(MagicGnome).GetField("sPosseUpAlarm", kSvStat);
        static readonly FieldInfo sSvPosseDays = typeof(MagicGnome).GetField("kPosseUpCooldown", kSvStat);

        static void ApplySevenSlips()
        {
            Patch(typeof(Styling), "GetCustomerReactionType", new Type[] { typeof(Sim), typeof(Sim), typeof(Styling.MakeoverOutcome), typeof(bool), typeof(float[]) }, typeof(SvLookHook), "JudgeHook", "JudgeOrig");
            Patch(typeof(Jukebox), "OnLotChanged", new Type[] { typeof(Sim), typeof(Lot), typeof(Lot) }, typeof(SvMusicHook), "LeaveHook", "LeaveOrig");
            if (sSvPerks != null) Patch(typeof(ReputationStatistics), "SetReputation", new Type[] { typeof(SimDescription), typeof(Reputation) }, typeof(SvPerkHook), "RepHook", "RepOrig");
            else AppliedLog().Add("romanceperk: SocialComponent.IncreasedEffectiveness not found, not patched");
            if (sSvWishAlarm != null && sSvWishSim != null) Patch(typeof(TraitManager), "AddDesireAlarm", Type.EmptyTypes, typeof(SvWishHook), "AlarmHook", "AlarmOrig");
            else AppliedLog().Add("desirealarm: TraitManager.mTraitDesiredItemsAlarm not found, not patched");
            if (sSvPlants != null && sSvQuality != null) Patch(typeof(Collecting), "CollectedFromHarvest", new Type[] { typeof(Ingredient) }, typeof(SvPlantHook), "PickHook", "PickOrig");
            else AppliedLog().Add("harvestbest: Collecting.mHarvestData not found, not patched");
            if (sSvStart != null && sSvTurn != null) Patch(sSvRide, "LoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(SvBoardHook), "RideHook", "RideOrig");
            else AppliedLog().Add("halfpipeturn: UseHalfPipe.mStartTime not found, not patched");
            if (sSvPosse != null && sSvPosseDays != null) Patch(typeof(MagicGnome), "PosseUp", Type.EmptyTypes, typeof(SvGnomeHook), "PosseHook", "PosseOrig");
            else AppliedLog().Add("gnomeposse: MagicGnome.sPosseUpAlarm not found, not patched");
        }

        static float[] SvTable(int i) { return (float[])typeof(Styling).GetField("kCustomerReactionWeights" + sSvTables[i], kSvStat).GetValue(null); }

        public class SvLookHook
        {
            // EA's method does not wait: the tuned numbers are kept beside it and put back after it
            public static SkillLevel JudgeHook(Sim stylee, Sim styler, Styling.MakeoverOutcome outcome, bool forceNonNegative, float[] bonus)
            {
                if (!ShortcutOn("makeoverodds")) { PatchCounters()[kSvLook]++; return JudgeOrig(stylee, styler, outcome, forceNonNegative, bonus); }
                float[][] kept = new float[sSvTables.Length][];
                for (int i = 0; i < kept.Length; i++) kept[i] = (float[])SvTable(i).Clone();
                try { return JudgeOrig(stylee, styler, outcome, forceNonNegative, bonus); }
                finally
                {
                    bool changed = false;
                    for (int i = 0; i < kept.Length; i++)
                    {
                        float[] t = SvTable(i);
                        for (int k = 0; k < t.Length; k++) if (t[k] != kept[i][k]) { t[k] = kept[i][k]; changed = true; }
                    }
                    if (changed) PatchCounters()[kSvLook + 1]++;
                }
            }

            public static SkillLevel JudgeOrig(Sim stylee, Sim styler, Styling.MakeoverOutcome outcome, bool forceNonNegative, float[] bonus) { return SkillLevel.normal; } // receives Styling.GetCustomerReactionType
        }

        public class SvWishHook
        {
            // on: the old alarm goes first, so EA's own code always comes to the part that sets one when a trait wants something
            public void AlarmHook()
            {
                TraitManager m = (TraitManager)(object)this;
                SimDescription who = (SimDescription)sSvWishSim.GetValue(m);
                Sim sim = who == null ? null : who.CreatedSim;
                AlarmHandle old = (AlarmHandle)sSvWishAlarm.GetValue(m);
                if (sim != null && old != AlarmHandle.kInvalidHandle)
                {
                    if (ShortcutOn("desirealarm"))
                    {
                        sim.RemoveAlarm(old);
                        sSvWishAlarm.SetValue(m, AlarmHandle.kInvalidHandle);
                        PatchCounters()[kSvWish + 1]++;
                    }
                    else PatchCounters()[kSvWish]++;
                }
                AlarmOrig();
            }

            public void AlarmOrig() { } // receives TraitManager.AddDesireAlarm
        }

        public class SvPlantHook
        {
            static object Stats(Collecting c, Ingredient item)
            {
                IDictionary all = (IDictionary)sSvPlants.GetValue(c);
                return all == null || !all.Contains(item.Data.mStringKey) ? null : all[item.Data.mStringKey];
            }

            public void PickHook(Ingredient item)
            {
                Collecting c = (Collecting)(object)this;
                object stats = Stats(c, item);
                int best = stats == null ? 0 : (int)sSvQuality.GetValue(stats);
                PickOrig(item);
                if (stats == null || (int)sSvQuality.GetValue(stats) >= best) return;
                if (!ShortcutOn("harvestbest")) { PatchCounters()[kSvPlant]++; return; }
                sSvQuality.SetValue(stats, best);
                PatchCounters()[kSvPlant + 1]++;
            }

            public void PickOrig(Ingredient item) { } // receives Collecting.CollectedFromHarvest(Ingredient)
        }

        public class SvBoardHook
        {
            // on: the time since the last round is taken off here and the start moves on, so EA's own subtraction right after it is 0
            public void RideHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                if (ShortcutOn("halfpipeturn"))
                {
                    DateAndTime now = SimClock.CurrentTime();
                    float passed = (now - (DateAndTime)sSvStart.GetValue(this)).Minute;
                    sSvTurn.SetValue(this, (float)sSvTurn.GetValue(this) - passed);
                    sSvStart.SetValue(this, now);
                    PatchCounters()[kSvBoard + 1]++;
                }
                else PatchCounters()[kSvBoard]++;
                RideOrig(smc, ld);
            }

            public void RideOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { } // receives HalfPipe.UseHalfPipe.LoopCallback
        }

        public class SvGnomeHook
        {
            public static void PosseHook()
            {
                PosseOrig();
                if (!ShortcutOn("gnomeposse")) { PatchCounters()[kSvGnome]++; return; }
                Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
                if (home == null) return;
                home.RemoveAlarm((AlarmHandle)sSvPosse.GetValue(null));
                float days = (float)sSvPosseDays.GetValue(null) + RandomUtil.GetFloat(-0.5f, 0.5f);
                // the alarm is saved with EA's own method in it, exactly like EA's
                AlarmTimerCallback again = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), typeof(MagicGnome).GetMethod("PosseUp", kSvStat)); // bind-ok
                sSvPosse.SetValue(null, home.AddAlarm(days, TimeUnit.Days, again, "PosseUpAlarm", AlarmType.AlwaysPersisted));
                PatchCounters()[kSvGnome + 1]++;
            }

            public static void PosseOrig() { } // receives MagicGnome.PosseUp
        }

        static bool SvPlays(Lot lot)
        {
            foreach (Jukebox j in lot.GetObjects<Jukebox>()) if (j.IsTurnedOn()) return true;
            return false;
        }

        static bool SvOthers(Lot lot, Sim leaver)
        {
            foreach (Sim s in lot.GetAllActors()) if (s != leaver && s.IsHuman) return true;
            return false;
        }

        public class SvMusicHook
        {
            // on: while somebody else is still on the lot, EA's code does not hear of the lot that was left
            public void LeaveHook(Sim sim, Lot oldLot, Lot newLot)
            {
                if (oldLot != null && oldLot != newLot && oldLot.IsCommunityLot && SvPlays(oldLot) && SvOthers(oldLot, sim))
                {
                    if (ShortcutOn("jukeboxstay")) { oldLot = null; PatchCounters()[kSvMusic + 1]++; }
                    else PatchCounters()[kSvMusic]++;
                }
                LeaveOrig(sim, oldLot, newLot);
            }

            public void LeaveOrig(Sim sim, Lot oldLot, Lot newLot) { } // receives Jukebox.OnLotChanged
        }

        static List<SocialManager.SocialEffectiveness> SvPerks(SocialComponent s) { return (List<SocialManager.SocialEffectiveness>)sSvPerks.GetValue(s); }

        public class SvPerkHook
        {
            public void RepHook(SimDescription who, Reputation rep)
            {
                RepOrig(who, rep);
                string list = rep == Reputation.Manipulator || rep == Reputation.Casanova ? "kRomancerReputationTrackIncreasedSocialEffectiveness"
                    : rep == Reputation.Player || rep == Reputation.DonJuan ? "kExperiencedReputationTrackIncreasedSocialEffectiveness" : null;
                SocialComponent social = list == null || who == null || who.CreatedSim == null ? null : who.CreatedSim.SocialComponent;
                if (social == null) return;
                bool on = ShortcutOn("romanceperk"), lost = false;
                foreach (SocialManager.SocialEffectiveness e in (SocialManager.SocialEffectiveness[])typeof(RomanceVisibilityState).GetField(list, kSvStat).GetValue(null))
                {
                    if (SvPerks(social).Contains(e)) continue;
                    lost = true;
                    if (on) social.AddIncreasedEffectiveness(e);
                }
                if (lost) PatchCounters()[on ? kSvPerk + 1 : kSvPerk]++;
            }

            public void RepOrig(SimDescription who, Reputation rep) { } // receives ReputationStatistics.SetReputation
        }
    }
}
