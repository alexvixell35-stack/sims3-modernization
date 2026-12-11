using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // frontdoornull / frontdoornullhh (docs/698, EA bug fix, default off). [verified decompiled Lot.cs]
    // Lot.GetFrontDoor caches its answer in the lot's FrontDoorCalculatedValidated flag (cleared by EA at build/buy exit,
    // lot import and SetFrontDoor). A found door is cached (SetFrontDoor + flag), an override ask with no door is cached
    // (FrontDoorOverrideValidated = true; return null), and the calculated path even has the early exit
    // `if (FrontDoorCalculatedValidated) return null;` for a cached "no door". But when the calculated search finds no
    // door (every door's room fails ValidateRoomForFrontDoor, or the lot has none) and there is no shell door, EA returns
    // null with the flag still clear: every later FindFrontDoor on that lot runs the whole search again (GetObjects<Door>,
    // two GetRoomConnections per door, and per room ValidateRoomForFrontDoor's GetInformationAboutRoom / GetConnectedRooms
    // walk and three CountObjects queries). FindFrontDoor runs for every visit, GoHome, doorbell and route to a lot.
    // Census 2026-12-06 (221 soak runs, docs/698 §1): World_GetConnectedRoomsImpl frames 14 x ~0.94 s in 7 runs, the full
    // script stack VisitCommunityLot.Run > FindFrontDoor > GetFrontDoor > ValidateRoomForFrontDoor > GetConnectedRooms.
    // EA's sibling Lot.PlanRouteIntoLot caches its "none" the same way (flag set first, location Invalid).
    // Fix: after EA's call, when the search ran and found nothing (FrontDoorNullCore.Decide), set the flag: the next call
    // takes EA's own early null exit. Same answer (null) for everyone; the household lot needs frontdoornullhh. A lot with
    // an electronic gate is left to EA (the search skips open gates, a runtime state). Not on the AutShadow worker.
    // Counters [8110] nulls cached, [8111] calls answered by EA's flag on a lot this fix cached, [8112] would cache
    // (switch off: EA searches again), [8113] gate lots left to EA, [8114] household lots without frontdoornullhh,
    // [8115] errors, [8116] lines logged. Check: FrontDoorNullCheck.
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, int> sFdnLots = new Dictionary<ulong, int>();  // lot id -> searches that found no door
        static readonly Dictionary<ulong, bool> sFdnCached = new Dictionary<ulong, bool>();

        // world quit: lot ids of the old world must not leak into the next one (sFdnCached had no cap)
        public static void FdnWorldQuit() { sFdnLots.Clear(); sFdnCached.Clear(); }

        static void ApplyFrontDoorNull()
        {
            Patch(typeof(Lot), "GetFrontDoor", new Type[] { typeof(eFrontDoorType) }, typeof(FrontDoorNullHook), "DoorHook", "DoorOrig");
        }

        static void FdnLog(int[] c, string s)
        {
            if (c[8116] >= 200) return;
            c[8116]++;
            DiagLine("frontdoornull: " + s);
        }

        static bool FdnHouseholdLot(Lot lot)
        {
            Household hh = lot.Household;
            if (hh == null) return false;
            Household active = Household.ActiveHousehold;
            return active == null || hh == active;  // no active household: unknown scope counts as household
        }

        public class FrontDoorNullHook
        {
            public Door DoorHook(eFrontDoorType t)
            {
                Lot lot = (object)this as Lot;
                if (lot == null || OnWorker()) return DoorOrig(t);
                int[] c = PatchCounters();
                bool askedOverride = t == eFrontDoorType.kFrontDoorTypeOverride;
                try
                {
                    if (sFdnCached.Count > 0 && sFdnCached.ContainsKey(lot.LotId)
                        && FrontDoorNullCore.CachedNullAnswer(askedOverride, lot.FrontDoorCalculatedValidated,
                            World.GetLotFrontDoor(lot.LotId, eFrontDoorType.kFrontDoorTypeCalculated) != ObjectGuid.InvalidObjectGuid,
                            t != eFrontDoorType.kFrontDoorTypeCalculated && World.GetLotFrontDoor(lot.LotId, eFrontDoorType.kFrontDoorTypeOverride) != ObjectGuid.InvalidObjectGuid))
                        c[8111]++;
                }
                catch (Exception) { c[8115]++; }
                Door r = DoorOrig(t);
                if (r != null || askedOverride || lot.FrontDoorCalculatedValidated) return r;  // the common exits, no extra reads
                try
                {
                    bool calcSet = World.GetLotFrontDoor(lot.LotId, eFrontDoorType.kFrontDoorTypeCalculated) != ObjectGuid.InvalidObjectGuid;
                    bool ovSet = t != eFrontDoorType.kFrontDoorTypeCalculated && World.GetLotFrontDoor(lot.LotId, eFrontDoorType.kFrontDoorTypeOverride) != ObjectGuid.InvalidObjectGuid;
                    if (calcSet || ovSet) return r;
                    bool gate = lot.GetObjects<IElectronicGate>().Length > 0;
                    bool hhLot = FdnHouseholdLot(lot);
                    int d = FrontDoorNullCore.Decide(ShortcutOn("frontdoornull"), ShortcutOn("frontdoornullhh"), askedOverride, true,
                        lot.FrontDoorCalculatedValidated, calcSet, ovSet, hhLot, gate);
                    int n;
                    sFdnLots.TryGetValue(lot.LotId, out n);
                    if (sFdnLots.Count < 4096) sFdnLots[lot.LotId] = ++n;
                    string name = lot.Name;
                    switch (d)
                    {
                        case FrontDoorNullCore.kCache:
                            lot.FrontDoorCalculatedValidated = true;
                            sFdnCached[lot.LotId] = true;
                            c[8110]++;
                            FdnLog(c, name + " (" + lot.GetObjects<Door>().Length + " doors): no front door, cached after search " + n);
                            break;
                        case FrontDoorNullCore.kWould:
                            c[8112]++;
                            if (n == 1 || n == 2 || n == 10 || n == 100) FdnLog(c, name + " (" + lot.GetObjects<Door>().Length + " doors): no front door, search " + n + " (off: EA searches again)");
                            break;
                        case FrontDoorNullCore.kGate:
                            c[8113]++;
                            break;
                        case FrontDoorNullCore.kHousehold:
                            c[8114]++;
                            break;
                    }
                }
                catch (Exception) { c[8115]++; }
                return r;
            }
            public Door DoorOrig(eFrontDoorType t) { return null; } // receives Lot.GetFrontDoor's original body
        }

        // Live check (repro frontdoornull-check, agent reflect_call): "run" calls FindFrontDoor twice on every lot whose
        // search finds no door and reports whether the second call searched again. Off: BROKEN (a lot searched twice) or
        // N/A (no such lot in this world). On: FIXED (the second call answered from the flag).
        public static object FrontDoorNullCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "8110 cached " + c[8110] + ", 8111 answered " + c[8111] + ", 8112 would " + c[8112] + ", 8113 gate " + c[8113]
                + ", 8114 household " + c[8114] + ", 8115 errors " + c[8115];
            if (what == "result") return counters;
            if (what != "run") return "frontdoornull <run|result>";
            try
            {
                int none = 0, again = 0, answered = 0;
                List<string> rows = new List<string>();
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.IsWorldLot || lot.GetObjects<IElectronicGate>().Length > 0) continue;
                    if (sFdnCached.ContainsKey(lot.LotId) && lot.FrontDoorCalculatedValidated) { none++; answered++; continue; }  // cached earlier this session
                    int before = c[8112] + c[8110];
                    lot.FindFrontDoor();
                    if (c[8112] + c[8110] == before) continue;  // a door, or no search (already cached / not used)
                    none++;
                    int mid = c[8112] + c[8110];
                    lot.FindFrontDoor();
                    if (c[8112] + c[8110] != mid) again++; else answered++;
                    if (rows.Count < 20) rows.Add(lot.Name + ": " + lot.GetObjects<Door>().Length + " doors, no front door");
                }
                string verdict = none == 0 ? "N/A (no lot without a front door was searched)" : again > 0 ? "BROKEN (" + again + " of " + none + " lots searched again)" : "FIXED (" + answered + " lots answered from the flag)";
                return string.Join("\n", rows.ToArray()) + "\nswitch " + (ShortcutOn("frontdoornull") ? "on" : "off") + ", hh " + (ShortcutOn("frontdoornullhh") ? "on" : "off")
                    + "\nverdict: " + verdict + "\n" + counters;
            }
            catch (Exception ex) { return "verdict: N/A (error " + ex.GetType().Name + ": " + ex.Message + ")\n" + counters; }
        }
    }
}
