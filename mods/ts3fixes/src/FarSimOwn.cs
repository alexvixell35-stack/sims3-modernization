using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Utilities;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // farsimt3 (FS-6 of docs/340 §6.3, 2026-12-04, default off): the ownership table, the T2 hand-off tier, the dwell clock,
    // the far detector's clamps (docs/355 §2.3-2.5, §2.9, §7). Rules: FarSimOwnCore.cs. The far detector is the boundary pass
    // of FarSimShadow.cs; this file adds to it:
    //   - live mode (farsim + farsimt3 on, farsimshadow off; docs/345 §14: with the shadow on, farsimt3 is ignored): the pass
    //     arms T1 and drops T2 / T3, and never takes T4 itself. T4 happens only at the park point on the Sim's own task (FS-7,
    //     docs/355 §3.1), so a GoFarPending Sim waits in the T2 hand-off tier, EA-owned and untouched. Until FS-7 no Sim
    //     parks: pending Sims time out (T3, noSafePoint). Near uses R_live + RingMinM 25 m with no lead and a 1-minute pass
    //     until FS-11 (docs/355 §7).
    //   - in both modes: the dwell clock before every pass decision (FarSimOwnCore.Dwell), the clamps at start and after every
    //     key change (a stand-down when R_live + 50 m does not fit inside R_far), the per-pass tier count.
    // Household, selected and unknown scope (IsPlayerSim, HouseholdToo not read): never claimed; a row found for one by the
    // pass audit is promoted at once (T15 reason scope) and counted [5164], which must stay 0.
    // Leaks: one row per machine-owned Sim, dropped at T18 / T19 / T24; cleared on world quit and switch off (FsReset).
    // Counters [5160-5169]: owned now / claims / releases / second claims of an owned Sim (V1, 0) / household, selected or
    // unknown-scope Sims found owned (0) / releases refused for another owner's tag (0) / half-built Sims: a mark left at a
    // release or set on a Sim we do not own (0) / dwell restarts (§2.4) / clamp events (§2.3, §2.4) / Sims in the T2
    // hand-off tier at the last pass.
    public static partial class Fixes
    {
        const int kFsoC = 5160, kFsoRingCm = 2500;  // RingMinM 25 (docs/355 §2.3)
        static readonly FarSimOwnCore sFso = new FarSimOwnCore();
        static int sFsoT2, sFsoTwo0, sFsoTwoSeen;  // sFsoTwo0: second claims before this machine started; sFsoTwoSeen: already named in a stand-down hit

        static bool FsoLive() { return ShortcutOn("farsimt3") && !ShortcutOn("farsimshadow"); }

        // At start (after the machine exists) and after every key change. True: stood down (§2.3).
        static bool FsoClamp(FM.Cfg c, bool start)
        {
            if (start) sFsoTwo0 = sFsoTwoSeen = sFso.TwoOwners;
            if (start && FsoLive()) { c.RingCm = kFsoRingCm; c.BoundaryPassMin = 1; }
            int b = FarSimOwnCore.Clamp(c);
            if (b == 0) return false;
            PatchCounters()[kFsoC + 8]++;
            DiagLine("farsimt3: clamp " + b + " (1/2 dwell raised, 4 ring lowered, 8 stand-down): R_live " + c.LiveRadiusCm / 100 + " ring "
                + c.RingCm / 100 + " R_far " + c.FarRadiusCm / 100 + " m, dwell " + c.FarDwellMin + "/" + c.ParkedDwellMin + " min");
            if ((b & 8) == 0 || sFs == null) return false;
            sFs.StandDown(SimClock.CurrentTicks, "clamp");
            return true;
        }

        // The pass, one Sim, before its boundary decision: dwell clock, tier count.
        static void FsoOne(FM.Rec r, int before, int dCm, bool trigger)
        {
            if (FarSimOwnCore.Dwell(r)) PatchCounters()[kFsoC + 7]++;
            if (FarSimOwnCore.Tier(before, FM.XNone, dCm, trigger, sFs.C) == 2) sFsoT2++;
        }

        // Pass end: tier gauge, and the V2 audit of the table (a row for a Sim now in scope goes live at once).
        static void FsoPassEnd(long now)
        {
            int[] k = PatchCounters();
            k[kFsoC + 9] = sFsoT2;
            sFsoT2 = 0;
            if (sFso.TwoOwners > sFsoTwoSeen) { sFsoTwoSeen = sFso.TwoOwners; FsHit(FM.COwnerConflict, sFso.TwoOwnersId, FM.XNone, "secondClaim", "twoOwners"); }
            sFs.N[FM.COwnerConflict] = sFso.TwoOwners - sFsoTwo0 + sFsnConflict;  // + FS-14: a story action that found the Sim still parked  // docs/345 V1: the next Audit stands the machine down (§14)
            if (sFso.Count == 0) return;
            foreach (ulong id in sFso.Ids())
            {
                Sim s;
                if (!sFsSims.TryGetValue(id, out s) || s == null || !IsPlayerSim(s)) continue;
                k[kFsoC + 4]++;
                ShortcutLog("farsimt3: household, selected or unknown-scope Sim owned: " + s.FullName + "; promoted (scope)");
                sFs.Forced(id, now, FM.WScope);
            }
        }

        static bool FsoClaim(Sim s) { return sFso.Claim(s.SimDescription.SimDescriptionId, IsPlayerSim(s)) == FarSimOwnCore.kOk; }

        static void FsoCounters()
        {
            int[] k = PatchCounters();
            k[kFsoC] = sFso.Count; k[kFsoC + 1] = sFso.Claims; k[kFsoC + 2] = sFso.Releases; k[kFsoC + 3] = sFso.TwoOwners;
            k[kFsoC + 5] = sFso.ForeignRefused; k[kFsoC + 6] = sFso.HalfBuilt;
        }

        // Harness check (repro farsim-own-clamp: reflect_call Ts3Fixes.Fixes.FarSimOwnCheck "expect broken" | "expect fixed").
        // Off arm (farsimt3 off): no driver, no row, no claim. On arm (live driver running): the active Sim's claim is refused,
        // a foreign release is refused, FarRadiusM 300 + LiveRadiusM 230 lowers the ring to 20 m (bit 4), LiveRadiusM 260 stands
        // the machine down (bit 8; every record live). Ends stood down: the repro switches off before its next round.
        public static string FarSimOwnCheck(string what)
        {
            string r;
            try { r = FsoCheck(what == "expect fixed"); }
            catch (Exception e) { r = "error " + e.GetType().Name + ": " + e.Message; }
            r = r + " (" + what + ")";
            DiagLine("farsimt3 check: " + r);
            if (!r.StartsWith("as expected")) throw new InvalidOperationException("farsimt3 check: " + r);
            return r;
        }

        static string FsoCheck(bool on)
        {
            Sim a = Sim.ActiveActor;
            int[] k = PatchCounters();
            if (a == null) return "no active Sim";
            if (!on)
                return !FsoLive() && sFso.Count == 0 && k[kFsoC] == 0 && (sFs == null || ShortcutOn("farsimshadow"))
                    ? "as expected: farsimt3 off, no live driver, no row" : "WRONG: farsimt3 " + ShortcutOn("farsimt3") + ", rows " + sFso.Count;
            if (sFs == null || !FsoLive()) return "WRONG: live driver not running (farsim + farsimt3 on, farsimshadow off, FarSimShadow start)";
            int n0 = sFso.Count, p0 = sFso.PlayerRefused, f0 = sFso.ForeignRefused;
            bool hh = !FsoClaim(a) && sFso.Count == n0 && sFso.PlayerRefused == p0 + 1;
            bool foreign = sFso.Release(a.SimDescription.SimDescriptionId, FarHoldCore.OwnerFO) == FarSimOwnCore.kForeign && sFso.ForeignRefused == f0 + 1;
            FM.Cfg c = sFs.C;
            bool ring0 = c.RingCm == kFsoRingCm && c.BoundaryPassMin == 1;
            int k8 = k[kFsoC + 8];
            FarSimShadow("set FarRadiusM 300");
            FarSimShadow("set LiveRadiusM 230");
            bool ringCut = c.RingCm == 2000 && !sFs.StoodDown && k[kFsoC + 8] > k8;
            FarSimShadow("set LiveRadiusM 260");
            int far = 0;
            for (int i = 0; i < sFs.Count; i++) if (sFs.At(i).State >= FM.FarHome && sFs.At(i).State <= FM.VisitProposed) far++;
            bool down = sFs.StoodDown && far == 0;
            bool ok = hh && foreign && ring0 && ringCut && down && k[kFsoC + 4] == 0 && k[kFsoC + 6] == 0;
            return (ok ? "as expected: " : "WRONG: ") + "household claim refused " + hh + ", foreign release refused " + foreign + ", live ring 25 m pass 1 min "
                + ring0 + ", ring cut to 20 m " + ringCut + ", stand-down " + down + ", T2 tier " + k[kFsoC + 9] + ", dwell restarts " + k[kFsoC + 7]
                + ", household owned " + k[kFsoC + 4] + ", half built " + k[kFsoC + 6];
        }
    }
}
