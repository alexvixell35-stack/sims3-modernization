using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/404 ranks 1-5 built (docs/370 54.9): seasonal and timed-event catch-up. Catch-up aims at a plausible end state, cheaply.
    //   rank 1  kCloudedNpcParty (S24, widened)   every NpcParty type pages its born host home in at OnHappening (base class) and at
    //                                             EnsureHostAtHome (CloudedSpawnerSweep.cs, type filter dropped); the Snowflake Day gift
    //                                             pile (GiftGivingParty.TryCreateAndPlaceGiftPile) pages its host's home in first
    //   rank 2  kCloudedHolidayLights             Lot.SetHolidayHouseLightsColor settings kept per lot in memory (never in a save);
    //                                             logged at page-out and page-in, re-applied at page-in only if the engine reports them lost
    //   rank 3  kCloudedCatchUpStaleOnce          (CloudedCore.OnceStale, CloudedCatchUp.cs) a missed daily alarm with an active span
    //   rank 4  kCloudedProtestPage               StartImprovedProtest.Run pages its born lot in before the podium and signs are placed
    // Counters 6162-6169 (docs/registry.md fixes-6162): gift piles paged, protest lots paged, lights re-applied, lights found lost,
    // stale once-fires skipped, (6167-6168 retired 2026-12-11 with kWeatherStoneBind, docs/924 §4), light records.
    // Household: a lot page-in only brings the vanilla lot back (born lots hold no household home). Lights are never re-applied to the
    // active household's lot, an unknown scope counts as household.
    public static partial class Fixes
    {
        static bool TlOn(bool sub) { return sub && ShortcutOn("cloudedborn"); }

        static void ApplyCatchupTimed()
        {
            Patch(typeof(Sims3.Gameplay.Situations.NpcParty), "OnHappening", Type.EmptyTypes, typeof(TlHooks), "HappeningHook", "HappeningOrig");
            Patch(typeof(GiftGivingParty), "TryCreateAndPlaceGiftPile", Type.EmptyTypes, typeof(TlHooks), "PileHook", "PileOrig");
            Type st = typeof(ImprovedProtestSituation).GetNestedType("StartImprovedProtest", BindingFlags.Public | BindingFlags.NonPublic);
            if (st != null) Patch(st, "Run", Type.EmptyTypes, typeof(TlProtestHook), "RunHook", "RunOrig");
            Patch(typeof(Lot), "SetHolidayHouseLightsColor", new Type[] { typeof(bool), typeof(bool), typeof(ushort), typeof(float), typeof(float), typeof(float) },
                typeof(TlHooks), "LightsHook", "LightsOrig");
        }

        static void TlWorldQuit() { sTlLights.Clear(); }

        // a Lot is the active household's, or the scope is unknown (no active household): never touched
        static bool TlHousehold(Lot lot)
        {
            Household a = Household.ActiveHousehold;
            return a == null || lot == null || lot.Household == a || a.LotHome == lot;
        }

        // ---- rank 1: any lot id a party / gift pile / protest is placed on; pages in only a born row
        static void TlPage(Lot lot, string why, int counter, bool sw)
        {
            if (!CatchupTimedCore.PageLot(lot != null, sw, lot != null && CbIndex(lot.LotId) >= 0)) return;
            if (TlHousehold(lot)) return;   // belt and braces: a born row is never a household home
            bool ok = CbPageIn(lot.LotId, why);
            PatchCounters()[counter]++;
            DiagLine("cloudedborn: " + why + " lot=0x" + lot.LotId.ToString("X16") + " paged=" + (ok ? 1 : 0) + " n=" + PatchCounters()[counter]);
        }

        // ---- rank 2: holiday lights
        sealed class TlLight { public bool Multi; public ushort Type; public float R, G, B; }
        static readonly Dictionary<ulong, TlLight> sTlLights = new Dictionary<ulong, TlLight>();

        static void TlLightsOut(Lot lot)
        {
            if (!TlOn(Instantiator.kCloudedHolidayLights) || lot == null) return;
            bool rec = sTlLights.ContainsKey(lot.LotId), eng = lot.AreHolidayHouseLightsEnabled;
            if (rec || eng) DiagLine("cloudedborn: holidaylights out lot=0x" + lot.LotId.ToString("X16") + " engine=" + (eng ? 1 : 0) + " recorded=" + (rec ? 1 : 0));
        }

        static void TlLightsIn(Lot lot)
        {
            if (lot == null) return;
            bool on = TlOn(Instantiator.kCloudedHolidayLights);
            TlLight r; bool rec = sTlLights.TryGetValue(lot.LotId, out r);
            bool eng = lot.AreHolidayHouseLightsEnabled;
            if (!on || (!rec && !eng)) return;
            bool lost = rec && !eng;
            bool re = CatchupTimedCore.LightsReapply(on, rec, eng, TlHousehold(lot));
            if (lost) PatchCounters()[6165]++;
            if (re) { lot.SetHolidayHouseLightsColor(true, r.Multi, r.Type, r.R, r.G, r.B); PatchCounters()[6164]++; }
            DiagLine("cloudedborn: holidaylights in lot=0x" + lot.LotId.ToString("X16") + " engine=" + (eng ? 1 : 0) + " recorded=" + (rec ? 1 : 0) + " reapplied=" + (re ? 1 : 0));
        }

        static void TlLightsSet(Lot lot, bool enable, bool multi, ushort type, float r, float g, float b)
        {
            if (lot == null || !TlOn(Instantiator.kCloudedHolidayLights)) return;
            if (!CatchupTimedCore.LightsKeep(enable)) { sTlLights.Remove(lot.LotId); return; }
            TlLight l = new TlLight(); l.Multi = multi; l.Type = type; l.R = r; l.G = g; l.B = b;
            sTlLights[lot.LotId] = l;   // shortcut: in memory only, so settings made before this session (a loaded save) are unknown; they stay as the engine kept them
            PatchCounters()[6169]++;
        }

        // harness (CloudedSpawnerCheck lights-set / lights-read): the first lot with a non-active household, white strip lights; read = engine state
        static ulong sTlCheckLot;
        static string TlCheckLights(bool set)
        {
            if (set)
            {
                sTlCheckLot = 0;
                foreach (Lot l in LotManager.AllLots)
                    if (!l.IsWorldLot && l.IsResidentialLot && l.Household != null && !TlHousehold(l) && CbIndex(l.LotId) < 0) { sTlCheckLot = l.LotId; l.SetHolidayHouseLightsColor(true, false, 1, 1f, 1f, 1f); break; }
                return sTlCheckLot != 0 ? "ok lit lot=0x" + sTlCheckLot.ToString("X16") : "FAIL no NPC home";
            }
            Lot k = sTlCheckLot != 0 ? LotManager.GetLot(sTlCheckLot) : null;
            return k != null ? "ok lot=0x" + sTlCheckLot.ToString("X16") + " engine=" + (k.AreHolidayHouseLightsEnabled ? 1 : 0) : "FAIL no lot";
        }

        public class TlHooks
        {
            // NpcParty.OnHappening (base, also reached by the overrides through base): costume, house, pool, feast and the rest
            public void HappeningHook()
            {
                try { NpcParty p = (NpcParty)(object)this; TlPage(p.Host != null ? p.Host.LotHome : null, "npc party happening", 6018, SwOn(Instantiator.kCloudedNpcParty)); } catch (Exception) { }
                HappeningOrig();
            }
            public void HappeningOrig() { } // receives NpcParty.OnHappening's original body

            // Snowflake Day: the gift pile is placed at the host's front door
            public bool PileHook()
            {
                try { GiftGivingParty p = (GiftGivingParty)(object)this; TlPage(p.Host != null ? p.Host.LotHome : null, "gift party home", 6162, SwOn(Instantiator.kCloudedNpcParty)); } catch (Exception) { }
                return PileOrig();
            }
            public bool PileOrig() { return false; } // receives GiftGivingParty.TryCreateAndPlaceGiftPile's original body

            public void LightsHook(bool bEnable, bool bMultiColored, ushort lightsType, float red, float green, float blue)
            {
                try { TlLightsSet((Lot)(object)this, bEnable, bMultiColored, lightsType, red, green, blue); } catch (Exception) { }
                LightsOrig(bEnable, bMultiColored, lightsType, red, green, blue);
            }
            public void LightsOrig(bool bEnable, bool bMultiColored, ushort lightsType, float red, float green, float blue) { } // receives Lot.SetHolidayHouseLightsColor's original body
        }

        // ---- rank 4: StartImprovedProtest.Run: `Target` is the protest lot (a park or the City Hall lot)
        public abstract class TlProtestHook : Interaction<Sim, Lot>
        {
            public bool RunHook()
            {
                if (sGa2Pin != 0 && Target != null && Target.LotId == sGa2Pin) DiagLine("cloudedborn: " + Ga2Unpin("protest start"));   // test-only gapa2-protest pin (CloudedGapsA2.cs)
                try { TlPage(Target, "protest lot", 6163, TlOn(Instantiator.kCloudedProtestPage)); } catch (Exception) { }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives ImprovedProtestSituation+StartImprovedProtest.Run's original body
        }
    }
}
