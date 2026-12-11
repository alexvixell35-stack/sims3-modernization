using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // intolotcache / intolotcachehh (docs/892, EA bug fix, default off, built from code, not yet run in game). [verified decompiled Lot.cs]
    // Lot.PlanRouteIntoLot (GoHome x2 per try, apartment visits, RouteToFrontDoorOrMailbox) keeps one entry point per lot:
    // mBestRouteIntoLotLocation, decided once (BestRouteIntoLotLocationValidated, set before the plan) from the front door's
    // inside routing slot (house) or a public/private portal (apartment). EA clears the flag only at build/buy exit (with the
    // front-door flags, LotManager) and lot import. Two defects:
    //  A. Lot.SetFrontDoor (live "Set as Front Door", electronic gates, a recalculated door) changes the lot's front door but
    //     not the entry cache, so every Sim keeps planning first to the old door's inside slot.
    //  B. The flag is set before the plan and the spot reset to Invalid when that one Sim's plan fails (a stranded start, a
    //     plan cut by our deadlines, a door locked to that Sim): the lot is left "decided, no entry" and every later Sim goes
    //     to the mailbox until build/buy. lotentrypet (docs/500) re-opens it only for pets and horses.
    // Fix A: a SetFrontDoor that changed the stored door clears the flag (EA's build/buy reset), so the next plan decides
    // again from the new door; hook installed only when kIntoLotCache is True at load.
    // Fix B (in lotentrypet's PlanRouteIntoLot hook, EaBugs500.cs): a human's call that left the lot decided with no spot is
    // recorded; a later call clears the flag once IntoLotCacheCore.kRetryMinutes passed, so the next Sim decides with EA's
    // own code (same door permissions, same plans). At most one extra plan per lot per sim-hour.
    // No route is changed by this code; no lock is bypassed; player orders run EA's own cascade. The player's household lot
    // needs intolotcachehh (with the base switch).
    // Counters [6948] stale entries cleared after a front-door change, [6949] erased entries recorded, [6950] erased entries
    // re-opened after the wait, [6951] of those decided with a spot by the re-opening call, [6952] household lots without
    // intolotcachehh, [6953] errors, [6954] lines logged, [6955] would act (switch off, hook B only); 6956-6957 spare.
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, float> sIlcErased = new Dictionary<ulong, float>();  // lot id -> sim-minute erased
        static ulong sIlcPlanLot;  // lot whose PlanRouteIntoLot runs now (its FindFrontDoor may call SetFrontDoor)

        // world quit: lot ids of the old world must not leak into the next one
        public static void IlcWorldQuit() { sIlcErased.Clear(); sIlcPlanLot = 0; }

        static void ApplyIntoLotCache()
        {
            if (!Instantiator.kIntoLotCache) return;  // installed only when the package turns it on (called from ApplyTuned); hh acts only with it
            Patch(typeof(Lot), "SetFrontDoor", new Type[] { typeof(Door), typeof(eFrontDoorType), typeof(bool) }, typeof(IntoLotDoorHook), "SetHook", "SetOrig");
            TunedLog("kIntoLotCache", EpSwapCount(typeof(IntoLotDoorHook)) > 0, "intolotcache SetFrontDoor hook");
        }

        static void IlcLog(int[] c, string s)
        {
            if (c[6954] >= 200) return;
            c[6954]++;
            DiagLine("intolotcache: " + s);
        }

        static int IlcScope(Lot lot)
        {
            return IntoLotCacheCore.Scope(ShortcutOn("intolotcache"), ShortcutOn("intolotcachehh"), FdnHouseholdLot(lot));
        }

        static bool IlcSpotInvalid(Lot lot) { return (Vector3)sE5LotSpot.GetValue(lot) == Vector3.Invalid; }

        // Called by E500LotEntryHook before EA's PlanRouteIntoLot (sE5LotSpot is set: the hook is installed only then).
        // Returns true when this call re-opened an erased entry. Marks the lot as planning for the SetFrontDoor hook.
        static bool IlcBeforePlan(Lot lot)
        {
            sIlcPlanLot = lot.LotId;
            if (sIlcErased.Count == 0) return false;
            int[] c = PatchCounters();
            try
            {
                float at;
                if (!sIlcErased.TryGetValue(lot.LotId, out at)) return false;
                bool validated = lot.BestRouteIntoLotLocationValidated;
                bool invalid = IlcSpotInvalid(lot);
                if (!validated || !invalid) { sIlcErased.Remove(lot.LotId); return false; }  // EA (build/buy) or lotentrypet decided again
                if (!IntoLotCacheCore.Retry(true, validated, invalid, SimClock.ElapsedTime(TimeUnit.Minutes), at)) return false;
                if (IlcScope(lot) != IntoLotCacheCore.kAct) return false;  // switch turned off at runtime or hh off: EA's state stays
                sIlcErased.Remove(lot.LotId);
                lot.BestRouteIntoLotLocationValidated = false;
                c[6950]++;
                return true;
            }
            catch (Exception) { c[6953]++; return false; }
        }

        // Called by E500LotEntryHook after EA's PlanRouteIntoLot.
        static void IlcAfterPlan(Lot lot, Sim actor, bool atEntry, bool reopened)
        {
            sIlcPlanLot = 0;
            int[] c = PatchCounters();
            try
            {
                bool validated = lot.BestRouteIntoLotLocationValidated;
                bool invalid = validated && IlcSpotInvalid(lot);
                if (reopened && validated && !invalid) { c[6951]++; IlcLog(c, lot.Name + ": entry decided again with a spot"); }
                if (actor == null || !IntoLotCacheCore.Erased(atEntry, validated, actor.IsHuman, invalid)) return;
                int scope = IlcScope(lot);
                if (scope == IntoLotCacheCore.kWould) { c[6955]++; return; }
                if (scope == IntoLotCacheCore.kHousehold) { c[6952]++; return; }
                if (sIlcErased.Count >= 4096) sIlcErased.Clear();
                sIlcErased[lot.LotId] = SimClock.ElapsedTime(TimeUnit.Minutes);
                c[6949]++;
                IlcLog(c, lot.Name + ": entry erased by " + actor.FullName + "'s failed plan, re-opened after " + IntoLotCacheCore.kRetryMinutes + " sim-min");
            }
            catch (Exception) { c[6953]++; }
        }

        public class IntoLotDoorHook
        {
            public bool SetHook(Door door, eFrontDoorType frontDoorType, bool validate)
            {
                Lot lot = (object)this as Lot;
                if (lot == null || OnWorker() || !lot.BestRouteIntoLotLocationValidated) return SetOrig(door, frontDoorType, validate);
                ulong calc0 = 0, ov0 = 0;
                try
                {
                    calc0 = World.GetLotFrontDoor(lot.LotId, eFrontDoorType.kFrontDoorTypeCalculated).Value;
                    ov0 = World.GetLotFrontDoor(lot.LotId, eFrontDoorType.kFrontDoorTypeOverride).Value;
                }
                catch (Exception) { PatchCounters()[6953]++; return SetOrig(door, frontDoorType, validate); }
                bool r = SetOrig(door, frontDoorType, validate);
                int[] c = PatchCounters();
                try
                {
                    ulong calc1 = World.GetLotFrontDoor(lot.LotId, eFrontDoorType.kFrontDoorTypeCalculated).Value;
                    ulong ov1 = World.GetLotFrontDoor(lot.LotId, eFrontDoorType.kFrontDoorTypeOverride).Value;
                    if (!IntoLotCacheCore.FrontDoorStale(lot.BestRouteIntoLotLocationValidated, sIlcPlanLot == lot.LotId, calc0, calc1, ov0, ov1)) return r;
                    int scope = IlcScope(lot);
                    if (scope == IntoLotCacheCore.kHousehold) { c[6952]++; return r; }
                    if (scope != IntoLotCacheCore.kAct) return r;
                    lot.BestRouteIntoLotLocationValidated = false;
                    sIlcErased.Remove(lot.LotId);
                    c[6948]++;
                    IlcLog(c, lot.Name + ": front door changed, entry decided again by the next plan");
                }
                catch (Exception) { c[6953]++; }
                return r;
            }
            public bool SetOrig(Door door, eFrontDoorType frontDoorType, bool validate) { return false; } // receives Lot.SetFrontDoor's original body
        }
    }
}
