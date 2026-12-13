using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §43.6: what vanilla did to a lot's objects while the lot was born, replayed once at page-in (CbFinish), after the
    // census check (the check compares the world-file state; this brings the objects to the state vanilla has now).
    //   G5 EA's Lot.PostWorldLoad venue step on the paged-in objects: venue type (untagged lots: counted from objects; the
    //      community sub type from that type), pet bowls on DogPark / CatJungle lots. The rest of PostWorldLoad reads the record
    //      only, or is redone by CbFinish's EA post-load step (portal cache via RefreshObjectCaches, shells / cost via
    //      UpdateCachedValues).
    //   G6 the daily venue cleanup (LotManager.CleanUpLotsAndInventories, 3:00). It ran on the born lot's record (puddles,
    //      burnt tiles, fire restore, shared fridge: no objects needed); the per-object part (Lot.MagicallyCleanUp's object loop
    //      and RepairAllObjects) found no objects. Replayed once when at least one 3:00 passed while born: idempotent with no Sim
    //      on the lot in between. MagicallyChangeSeason needs a SeasonalLotMarker (pinned, never born). Season change: flag poles
    //      (wind state pushed only when the wind level changes) get the current state; fountains, plants' look and face-paint
    //      patterns derive it in OnStartup / OnCreation.
    //   G7 bar-type venues (Bartending.IsBarVenue): EA's open / close alarms switch indoor lights, venue-on/off objects, music
    //      and ambience on every lot of the type; a born lot gets the state of the last alarm.
    // Household / selected / unknown: the cleanup runs only on a lot EA's own test cleans and that is not the active household's;
    // an unknown active Sim (no household loaded) skips it. Nothing here touches a Sim.
    public static partial class Fixes
    {
        static long sCbBornT0 = -1;   // clock ticks of this session's mark; -1 = list from a save manifest (born since day 0)

        static void CbDayReplay(Lot lot, ulong id) { CbDayReplay(lot, id, CslT0Peek(id), null); }   // docs/418 §4.1: a save-load deferred lot from its save clock

        // t0 < 0 = born (CbBornSince); path "recloud" = docs/clouded-mutations-seasons M16 (CbSeasonRecloud, t0 = page-out clock)
        static void CbDayReplay(Lot lot, ulong id, long t0, string path)
        {
            if (lot == null) return;
            string clean = "skip", flags = "none", bar = "none";
            try { clean = CbCleanupReplay(lot, t0); } catch (Exception x) { clean = "threw " + x.GetType().Name; }
            try { flags = CbFlagReplay(lot); } catch (Exception x) { flags = "threw " + x.GetType().Name; }
            try { bar = CbBarReplay(lot); } catch (Exception x) { bar = "threw " + x.GetType().Name; }
            CbDiag("cloudedborn: day-replay lot=0x" + id.ToString("X16") + " cleanup=" + clean + " flags=" + flags + " bar=" + bar + (path != null ? " path=" + path : ""));
            string season;   // docs/370 §161 M6 M8 M10 M12 M13 (kCloudedSeasonReplay; null = off)
            try { season = SmSeasonStep(lot, t0 >= 0 ? t0 : CbBornSince(SimClock.ConvertToTicks(1f, TimeUnit.Hours))); } catch (Exception x) { season = "threw " + x.GetType().Name; }
            if (season != null) CbDiag("cloudedborn: season-step lot=0x" + id.ToString("X16") + " " + season + " path=" + (path ?? "born"));
        }

        // G5: EA's PostWorldLoad venue step, now that the objects are in
        static void CbVenueReplay(Lot lot, ulong id)
        {
            if (lot.LotType == LotType.Residential) return;
            bool untagged = lot.CommercialLotSubType == CommercialLotSubType.kCommercialUndefined;
            lot.CalculateMetaAutonomyTypeAndConsiderAddingToPublicMetaObjects();   // public meta add is idempotent
            RzCatchUp(lot, id);   // docs/415 §2.3: the resort's daily update it missed while out, once
            if (untagged && lot.IsCommunityLot)
            {
                CommercialLotSubType s = Lot.GetCommercialLotSubTypeFromMetaAutonomyType(lot.GetMetaAutonomyType);
                if (s != CommercialLotSubType.kCommercialUndefined) lot.CommercialLotSubType = s;
                CbDiag("cloudedborn: untagged recount lot=0x" + id.ToString("X16") + " type " + lot.GetMetaAutonomyType + " sub " + lot.CommercialLotSubType);
            }
        }

        // G6: the object part of the daily cleanup, when vanilla ran it at least once while the lot was born
        static string CbCleanupReplay(Lot lot, long since)
        {
            long tph = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
            long t0 = since >= 0 ? since : CbBornSince(tph);
            int runs = CloudedCore.DailyRunsBetween(t0, SimClock.CurrentTicks, tph, 3.0);
            if (runs <= 0) return "none";
            Sim active = Sim.ActiveActor;
            if (active == null || Household.ActiveHousehold == null) return "unknown-scope runs=" + runs;
            if (lot.Household != null && lot.Household == Household.ActiveHousehold) return "household runs=" + runs;
            // EA's branch: cleaned unless the active Sim may treat it as home (or it is controllable) and it has no virtual slots
            bool cleans = (!lot.CanSimTreatAsHome(active) && !lot.IsControllable) || lot.IsBaseCampLotType || lot.HasVirtualResidentialSlots;
            if (!cleans) return "not-cleaned runs=" + runs;
            if (Sims3.Gameplay.Careers.Occupation.DoesLotHaveAnyActiveJobs(lot)) return "active-job runs=" + runs;
            int n = 0, gone = 0, books = 0;
            foreach (GameObject item in lot.FindAllObjectsToClean())
            {
                if (item == null || item.InUse) continue;
                n++;
                if (item.IsCleanable) item.Cleanable.ForceClean();
                ISnackBowl bowl = item as ISnackBowl;
                if (bowl != null) bowl.Refill();
                IThrowAwayable trash = item as IThrowAwayable;
                if (trash != null) { trash.ThrowAwayImmediately(); gone++; }
                Book book = item as Book;
                if (book != null)
                {
                    if (book.MyShelf != null) { if (!book.InInventory) book.MyShelf.Inventory.TryToAdd(book); }
                    else
                    {
                        Lot owner = book.GetOwnerLot();
                        // EA adds it to the active household's inventory when it belongs to the active home: never a born lot
                        if (owner != null && active.LotHome != null && owner.LotId == active.LotHome.LotId) books++;
                        else { book.FadeOut(false, true); gone++; }
                    }
                }
                if (item is IDestroyOnMagicalCleanup) { item.FadeOut(false, true); gone++; }
            }
            if (!lot.IsWorldLot) lot.RepairAllObjects();
            return "runs=" + runs + " objects=" + n + " removed=" + gone + (books > 0 ? " household-books-left=" + books : "");
        }

        static FieldInfo sCbWindInst, sCbWindPrev, sCbWindMin;
        static object sCbWindOwner;

        // G6 season / weather: EA pushes the flag state to every IFlagPole only when the wind level changes
        static string CbFlagReplay(Lot lot)
        {
            IFlagPole[] poles = lot.GetObjects<IFlagPole>();
            if (poles.Length == 0) return "none";
            int wind, min;
            if (!CbWind(out wind, out min)) return "unknown poles=" + poles.Length;
            bool wavy = wind >= min;
            foreach (IFlagPole p in poles) p.SetWavy(wavy);
            return (wavy ? "wavy" : "still") + " poles=" + poles.Length;
        }

        // SeasonsManager's weather part keeps the last wind level (private); no Seasons = no wind sweep, flags stay still
        static bool CbWind(out int wind, out int min)
        {
            wind = 0; min = 1;
            FieldInfo si = typeof(Sims3.Gameplay.Seasons.SeasonsManager).GetField("sInstance", kStaticAll);
            object sm = si != null ? si.GetValue(null) : null;
            if (sm == null) return true;
            if (sCbWindPrev == null)
                foreach (FieldInfo f in sm.GetType().GetFields(kInstAll))
                {
                    FieldInfo prev = f.FieldType.GetField("mPreviousWindIntensity", kInstAll);
                    if (prev == null) continue;
                    sCbWindInst = f; sCbWindPrev = prev; sCbWindMin = f.FieldType.GetField("kWindIntensityForWavyFlags", kStaticAll);
                    break;
                }
            if (sCbWindPrev == null || sCbWindMin == null) return false;
            sCbWindOwner = sCbWindInst.GetValue(sm);
            if (sCbWindOwner == null) return false;
            wind = Convert.ToInt32(sCbWindPrev.GetValue(sCbWindOwner));
            min = Convert.ToInt32(sCbWindMin.GetValue(null));
            return true;
        }

        // G6 spring (gap E3): Wildflower's hourly spring alarm places one random flower outside on the next lot of its list (every
        // community lot, randomised, plus the active home). A born lot has no objects for the placement to avoid, so the pick pages
        // it in first, at the alarm: the flower then lives its vanilla life (lifespan, winter) and EA's random draws keep their order.
        // Deferring it to a later page-in would need the lifespan and winter replayed and would shift the random sequence.
        static void CbWildflowerPick(System.Collections.Generic.List<ulong> lots)
        {
            if (lots == null || lots.Count == 0 || CbCount() <= 0 || CbIndex(lots[0]) < 0 || !Wildflower.CanSpawnWildflowers()) return;
            Lot lot = LotManager.GetLot(lots[0]);
            CbFirst(lot, "wildflower");
        }

        static MethodInfo sCbBarOn, sCbBarOff, sCbMusicOff;

        // G7: the state of the bar venue's last open / close alarm (EA's helper ctor uses the same hour test)
        static string CbBarReplay(Lot lot)
        {
            if (!Bartending.IsBarVenue(lot)) return "none";
            Bartending.BarData data;
            if (!Bartending.TryGetBarData(lot.GetMetaAutonomyType, out data) || data == null) return "none";
            if (sCbBarOn == null)
            {
                sCbBarOn = typeof(Bartending.BartendingVenueHelper).GetMethod("TurnOnAllLightsOnLot", kStaticAll);
                sCbBarOff = typeof(Bartending.BartendingVenueHelper).GetMethod("TurnOffAllLightsOnLot", kStaticAll);
                sCbMusicOff = typeof(Bartending.BartendingVenueHelper).GetMethod("TurnOffAllMusicOnLot", kStaticAll);
            }
            if (sCbBarOn == null || sCbBarOff == null || sCbMusicOff == null) return "unknown";
            bool open = SimClock.IsTimeBetweenTimes(data.HourOpen, data.HourClose);
            if (open)
            {
                sCbBarOn.Invoke(null, new object[] { lot });
                if (lot.VenueAmbienceManager != null) lot.VenueAmbienceManager.StartSounds();
            }
            else
            {
                sCbBarOff.Invoke(null, new object[] { lot });
                sCbMusicOff.Invoke(null, new object[] { lot });
                if (lot.VenueAmbienceManager != null) lot.VenueAmbienceManager.StopSounds();
            }
            lot.RefreshObjectCacheUsers();
            return open ? "open" : "closed";
        }
    }
}
