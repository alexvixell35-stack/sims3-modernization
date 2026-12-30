using System;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/clouded-mutations-seasons (lane A, world / calendar mutations a paged-out lot misses). Switch kCloudedSeasonReplay
    // (default off, needs cloudedborn). No Sim is touched.
    //   M16: a re-clouded lot's page-in (RcFinish) skipped CbDayReplay: the 3:00 cleanup's object loop, flag-pole wind state and the
    //        bar venue's open / close state stayed as at page-out. Now the same replay runs with t0 = the page-out clock (RcLot.OutT).
    //   M3:  a festival marker's searchlight alarms die with the paged-out marker; UpdateSeason re-adds them but the lights stay as
    //        the page file had them until the next opening / closing hour. After UpdateSeason the page-in calls EA's own private
    //        StartSearchLights / StopSearchLights, chosen by the hours EA's UpdateAlarms uses (same test as CbBarReplay).
    // Household / selected / unknown: household lots never cloud; the active household's lot and an unknown scope (no active
    // household) are skipped and logged here as well as in CbCleanupReplay.
    public static partial class Fixes
    {
        static bool CbSeasonOn() { return Instantiator.kCloudedSeasonReplay && ShortcutOn("cloudedborn"); }

        static void CbSeasonRecloud(Lot lot, ulong id, long outT)
        {
            if (!CbSeasonOn() || outT <= 0) return;
            if (Household.ActiveHousehold == null || lot.Household != null && lot.Household == Household.ActiveHousehold)
            {
                CbDiag("cloudedborn: day-replay lot=0x" + id.ToString("X16") + " skipped " + (Household.ActiveHousehold == null ? "unknown-scope" : "household") + " path=recloud");
                return;
            }
            CbDayReplay(lot, id, outT, "recloud");
        }

        static MethodInfo sSlStart, sSlStop;
        static FieldInfo sSlOn, sSlOff, sSlVenue;

        static void CbFestivalLights(Lot lot)
        {
            if (!CbSeasonOn()) return;
            SeasonalLotMarker[] ms = lot.GetObjects<SeasonalLotMarker>();
            if (ms.Length == 0) return;
            if (Household.ActiveHousehold == null || lot.Household != null && lot.Household == Household.ActiveHousehold) return;
            if (sSlStart == null)
            {
                Type t = typeof(SeasonalLotMarker);
                sSlStart = t.GetMethod("StartSearchLights", kInstAll); sSlStop = t.GetMethod("StopSearchLights", kInstAll);
                sSlOn = t.GetField("kTimeToTurnOnSearchLights", kStaticAll); sSlOff = t.GetField("kTimeToTurnOffSearchLights", kStaticAll);
                sSlVenue = t.GetField("kUseVenueTuningForLights", kStaticAll);
            }
            if (sSlStart == null || sSlStop == null || sSlOn == null || sSlOff == null)
            {
                CbDiag("cloudedborn: festival-lights lot=0x" + lot.LotId.ToString("X16") + " unknown (reflection miss)");
                return;
            }
            float open = Convert.ToSingle(sSlOn.GetValue(null)), close = Convert.ToSingle(sSlOff.GetValue(null));
            if (sSlVenue != null && (bool)sSlVenue.GetValue(null))
            {
                Sims3.Gameplay.Autonomy.MetaAutonomyTuning tu = Sims3.Gameplay.Autonomy.MetaAutonomyManager.GetTuning(lot.GetMetaAutonomyVenueType());
                if (tu != null && tu.HasHours()) { open = tu.HourOpen; close = tu.HourClose; }
            }
            bool on = CloudedCore.InOpenHours(SimClock.HoursPassedOfDay, open, close);
            (on ? sSlStart : sSlStop).Invoke(ms[0], null);   // EA's own body: Start also checks the season set and the festival sub type
            CbDiag("cloudedborn: festival-lights lot=0x" + lot.LotId.ToString("X16") + " " + (on ? "start" : "stop") + " open=" + open + " close=" + close);
        }
    }
}
