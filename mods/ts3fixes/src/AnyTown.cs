using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Towns that EA's tests leave out (docs/12141). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   simfestwishtown  [112800-112802] ON   the SimFest wishes are offered in every town that can hold a SimFest
    //   wishplaceexists  [112803-112805] ON   no new wish to visit or use a place this town does not have
    //   petgnomedowntown [112806-112808] off  the cat and dog gnomes can appear in Bridgeport too
    public static partial class Fixes
    {
        const int kAtwFest = 112800, kAtwPlace = 112803, kAtwGnome = 112806;
        const BindingFlags kAtwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // Set by the forced repros only: 1 = the place is there, 0 = it is not, -1 = look in the town.
        public static int AtwTestPlace = -1;

        static FieldInfo sAtwShown, sAtwPromised;
        static AlarmHandle sAtwCat = AlarmHandle.kInvalidHandle, sAtwDog = AlarmHandle.kInvalidHandle;
        static AlarmManager sAtwOwner;  // the manager both belong to: after the load of another save the same handle can be an alarm of EA's

        static void ApplyAnyTown()
        {
            if (ShortcutOn("simfestwishtown"))
                Patch(typeof(DreamsAndPromisesDelegateFunctions), "SimFestVenueExistsInWorldForJobIdType", new Type[] { typeof(JobId) }, typeof(AtwFestHook), "FestHook", "FestOrig");
            if (ShortcutOn("wishplaceexists"))
            {
                sAtwShown = typeof(DreamsAndPromisesManager).GetField("mDreamNodes", kAtwAll);
                sAtwPromised = typeof(DreamsAndPromisesManager).GetField("mPromiseNodes", kAtwAll);
                if (sAtwShown == null || sAtwPromised == null) AppliedLog().Add("wishplaceexists: not found: the lists of shown and promised wishes");
                else Patch(typeof(ActiveDreamNode), "RunCheckFunction", Type.EmptyTypes, typeof(AtwCheckHook), "CheckHook", "CheckOrig");
            }
            World.OnWorldLoadFinishedEventHandler -= AtwLoaded;
            World.OnWorldLoadFinishedEventHandler += AtwLoaded;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The lots on which each SimFest wish comes true, as EA's own completion tests ask it.
        internal static bool AtwFestLot(JobId job, Lot.MetaAutonomyType lot)
        {
            switch (job)
            {
                case JobId.GigPark: return Array.IndexOf(Lot.ParkTypes, lot) >= 0;
                case JobId.GigBistro: return lot == Lot.MetaAutonomyType.Bistro;
                case JobId.GigHangout: return lot == Lot.MetaAutonomyType.PerformanceClub;
                default: return false;
            }
        }

        // Cat and dog gnomes look at the home lot of the active family. EA starts them in WorldType.Base only.
        internal static bool AtwGnomeTown(WorldType t) { return t == WorldType.Downtown; }

        internal const uint kAtwBook = 2100666626, kAtwBistro = 4034766407, kAtwConcert = 3116088388, kAtwGame = 3394736683, kAtwMovie = 564008792,
            kAtwSymphony = 1918259240, kAtwSell = 153251921, kAtwBuy = 153251923, kAtwDive = 171550418, kAtwDance = 171552910, kAtwLounge = 171552916;

        // Is this one of the wishes for a place that EA gave no place test? (Get in a Bar Brawl follows Go to a Dive Bar.)
        internal static bool AtwPlaceWish(uint id)
        {
            switch (id)
            {
                case kAtwBook: case kAtwBistro: case kAtwConcert: case kAtwGame: case kAtwMovie: case kAtwSymphony:
                case kAtwSell: case kAtwBuy: case kAtwDive: case kAtwDance: case kAtwLounge: return true;
                default: return false;
            }
        }

        // ---- simfestwishtown ---------------------------------------------------------------------------------------------

        // EA's own list for the weekly plan: every show stage on a lot whose proprietor has SimFest days and opening hours.
        static bool AtwFestPossible(JobId job)
        {
            if (AtwTestPlace >= 0) return AtwTestPlace > 0;
            foreach (Proprietor.SimFestScheduleData d in Proprietor.GetListOfAllPossibleSimFestsOnAGivenDayOfWeek(DaysOfTheWeek.All))
                if (AtwFestLot(job, d.mLot.GetMetaAutonomyType)) return true;
            return false;
        }

        public static class AtwFestHook
        {
            public static bool FestHook(JobId jobType)
            {
                bool ea = FestOrig(jobType);
                if (ea) return true;
                try
                {
                    // Starlight Shores keeps EA's answer.
                    if (GameUtils.GetCurrentWorld() == WorldName.StarlightShores || !AtwFestPossible(jobType)) return false;
                    if (!ShortcutOn("simfestwishtown")) { PatchCounters()[kAtwFest]++; return false; }
                    PatchCounters()[kAtwFest + 1]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAtwFest + 2]++; return false; }
            }
            public static bool FestOrig(JobId jobType) { return false; }
        }

        // ---- wishplaceexists ---------------------------------------------------------------------------------------------

        delegate bool AtwLotRule(Lot.MetaAutonomyType t);

        static bool AtwLot(AtwLotRule rule)
        {
            foreach (Lot l in LotManager.AllLots) if (rule(l.GetMetaAutonomyType)) return true;
            return false;
        }

        // The place where EA's completion test of this wish can come true. Counted like EA's own place tests.
        static bool AtwPlaceThere(uint id)
        {
            if (AtwTestPlace >= 0) return AtwTestPlace > 0;
            switch (id)
            {
                case kAtwDive: return AtwLot(Sims3.Gameplay.Skills.Bartending.IsVenueDiveBar);
                case kAtwDance: return AtwLot(Sims3.Gameplay.Skills.Bartending.IsVenueDanceClub);
                case kAtwLounge: return AtwLot(Sims3.Gameplay.Skills.Bartending.IsVenueCocktailLounge);
                case kAtwBook: return Sims3.Gameplay.Queries.CountObjects<Bookstore>() != 0;
                case kAtwBistro: return Sims3.Gameplay.Queries.CountObjects<Bistro>() != 0;
                case kAtwGame: return Sims3.Gameplay.Queries.CountObjects<Stadium>() != 0;
                case kAtwSymphony: return Sims3.Gameplay.Queries.CountObjects<Theatre>() != 0;
                case kAtwConcert: return Sims3.Gameplay.Queries.CountObjects<Theatre>() != 0 || Sims3.Gameplay.Queries.CountObjects<Stadium>() != 0;
                case kAtwMovie: return Sims3.Gameplay.Queries.CountObjects<Theatre>() != 0 || Sims3.Gameplay.Queries.CountObjects<MovieSet>() != 0;
                case kAtwSell:
                case kAtwBuy:
                    // The three stores whose registers report these sales.
                    return Sims3.Gameplay.Queries.CountObjects<ConsignmentRegister>() != 0 || Sims3.Gameplay.Queries.CountObjects<PotionShopConsignmentRegister>() != 0
                        || Sims3.Gameplay.Queries.CountObjects<BotShopRegister>() != 0;
                default: return true;
            }
        }

        // EA tests shown and promised wishes again after some events and cancels one whose place is gone. These stay.
        static bool AtwKept(ActiveDreamNode n)
        {
            DreamsAndPromisesManager m = n.Owner == null ? null : n.Owner.DreamsAndPromisesManager;
            if (m == null) return false;
            IList shown = (IList)sAtwShown.GetValue(m), promised = (IList)sAtwPromised.GetValue(m);
            return shown != null && shown.Contains(n) || promised != null && promised.Contains(n);
        }

        public class AtwCheckHook
        {
            public ActiveNodeBase.CheckResult CheckHook()
            {
                ActiveNodeBase.CheckResult ea = CheckOrig();
                if (ea != ActiveNodeBase.CheckResult.kBecomeActive) return ea;
                try
                {
                    ActiveDreamNode n = (ActiveDreamNode)(object)this;
                    uint id = n.PrimitiveId;
                    if (!AtwPlaceWish(id) || AtwPlaceThere(id) || AtwKept(n)) return ea;
                    if (!ShortcutOn("wishplaceexists")) { PatchCounters()[kAtwPlace]++; return ea; }
                    PatchCounters()[kAtwPlace + 1]++;
                    return ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible;  // EA's answer for its other place wishes
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAtwPlace + 2]++; return ea; }
            }
            public ActiveNodeBase.CheckResult CheckOrig() { return ActiveNodeBase.CheckResult.kBecomeActive; }
        }

        // ---- petgnomedowntown --------------------------------------------------------------------------------------------

        static void AtwLoaded(object sender, EventArgs e) { AtwGnomes(); }

        static float AtwHour(Type t, string field) { return (float)t.GetField(field, kAtwAll).GetValue(null); }

        // The two alarms EA's PostWorldInit starts in other home towns, with EA's times and EA's methods. Never saved.
        public static void AtwGnomes()
        {
            try
            {
                AlarmManager a = AlarmManager.Global;
                if (a == null) return;
                if (ReferenceEquals(sAtwOwner, a))
                {
                    a.RemoveAlarm(sAtwCat);
                    a.RemoveAlarm(sAtwDog);
                }
                sAtwOwner = a;
                sAtwCat = sAtwDog = AlarmHandle.kInvalidHandle;
                if (!GameUtils.IsInstalled(ProductVersion.EP5) || !AtwGnomeTown(GameUtils.GetCurrentWorldType())) return;
                if (!ShortcutOn("petgnomedowntown")) { PatchCounters()[kAtwGnome]++; return; }
                float h = AtwHour(typeof(MagicGnomeCat), "kCheckForCatGnomeTime");
                sAtwCat = a.AddAlarmRepeating(h, TimeUnit.Hours, MagicGnomeCat.TryForCatGnomeOnActiveLot, h, TimeUnit.Hours, "Ts3Fixes.CatGnome", AlarmType.NeverPersisted, null);
                sAtwDog = a.AddAlarmDay(AtwHour(typeof(MagicGnomeDog), "kCheckForDogGnomeTime"), DaysOfTheWeek.All, MagicGnomeDog.TryForDogGnomeOnActiveLot, "Ts3Fixes.DogGnome", AlarmType.NeverPersisted, null);
                PatchCounters()[AtwGnomesRun() == 2 ? kAtwGnome + 1 : kAtwGnome + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAtwGnome + 2]++; }
        }

        // How many of the two alarms are waiting (read by the forced repro too).
        public static int AtwGnomesRun()
        {
            AlarmManager a = AlarmManager.Global;
            return a == null ? 0 : (sAtwCat != AlarmHandle.kInvalidHandle && a.GetTimeLeft(sAtwCat, TimeUnit.Hours) > 0f ? 1 : 0) + (sAtwDog != AlarmHandle.kInvalidHandle && a.GetTimeLeft(sAtwDog, TimeUnit.Hours) > 0f ? 1 : 0);
        }
    }
}
