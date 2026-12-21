using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // farsimring, FS-11 of docs/340 §6.3 (2026-12-04, default off; needs the live driver: farsim + farsimt3 + farhold): spread
    // queue, hysteresis, pre-expand ring (docs/355 §2.1-2.3, §2.5-2.7, §7). Rules: FarSimRingCore.cs. This file adds:
    //   - viewer points sampled every far frame (camera target, camera position, every household Sim; §2.1), not once per pass.
    //   - near scan when a viewer moved NearStepM, at a jump, and once per BoundaryPassMin: the place grid (parked Sims at the
    //     spot EA left them; stage 2a never moves a parked object) is queried along each lead segment. A hit on a far Sim is
    //     T15 reason ring (budgeted, TTV order), reason observed for a jump (priority 0, line 2's out-of-view rule as for
    //     observed). A GoFarPending Sim (EA's, it moves: no grid entry) inside the ring takes T2 reason ring, which restarts
    //     its dwell (FS-6 FarSimOwnCore.Dwell). Near never reaches within GapM of R_far (LeadMax), so with FS-6's dwell clamp a
    //     Sim at the edge cannot flap (§2.5); the model's flap counter stays as the bug detector [5309].
    //   - spread queue: budgeted restores (near / ring / trigger / due / visit) in TTV order, GoLiveOpsPerFrame a frame
    //     (default 4); parks at most GoFarOpsPerFrame a frame (default 4), the rest wait for their next idle pass. Forced
    //     reasons stay outside the budget (docs/355 §2.6).
    //   - farsimplace (own switch, default off): before the unpark of a restore that passed lines 1-6, the Sim is moved to the
    //     lot of the model's place through EA's placement (GlobalFunctions.PlaceAtGoodLocation: World.FindGoodLocation, then
    //     SetPosition / SetForward [verified, decompiled]) while it is still hidden and asleep. Never onto a lot a household
    //     owns (lot.Household set: also the Sim's own home), a world lot, a viewer or household-Sim lot, a lot inside the
    //     ring, or when the Sim is on screen. EA's behaviour for a moved sleeping hidden Sim is [inferred]; NOT RUN.
    // Household, selected and unknown scope: never parked (GF1), so never in the grid or the queue; the ring only requests
    // go-lives, which are never refused. HouseholdToo is not read.
    // Leaks: the grid follows the parked set (re-synced when the park count or total changes), cleared on switch off and
    // FsReset; viewer slots rebuilt when their count changes.
    // Counters [5300-5309]: near scans / ring go-lives (T15 + T2) / jumps / late on screen (budgeted restore of a Sim on
    // screen, must be 0) / budget over (must be 0) / parks deferred by the go-far budget / grid entries now / place moves /
    // place moves refused / flap since the driver started (must be 0). [26772] (#977, 2026-12-21): farsimplace moves whose
    // PlaceAtGoodLocation threw (also counted as refused).
    public static partial class Fixes
    {
        const int kFr = 5300, kFrLogCap = 20, kFrPlaceErr = 26772;  // [26772] farsimplace errors: EA's PlaceAtGoodLocation threw (#977)
        static readonly FarSimRingCore sFr = new FarSimRingCore();
        static readonly List<Vector3> sFrPts = new List<Vector3>();
        static long sFrNext, sFrFlap0 = -1;
        static int sFrParks = -1, sFrLines;

        static bool FrOn() { return ShortcutOn("farsimring") && FsoLive(); }
        static long FrCm(float m) { return (long)(m * 100f); }

        static void FrReset() { sFr.Clear(); sFr.ResetViewers(0); sFrParks = -1; sFrNext = 0; sFrFlap0 = -1; }

        // One far frame, after the drains and before the restore queue (FsFrame).
        static void FrFrame(long now)
        {
            sFr.BeginFrame();
            if (!FrOn()) { if (sFr.Entries > 0 || sFr.Viewers > 0) FrReset(); return; }
            int[] k = PatchCounters();
            if (sFrFlap0 < 0) sFrFlap0 = sFs.N[FM.CFlap];
            if (sFr.Entries != Fp.Count || sFrParks != Fp.Parks)
            {
                sFr.Clear();
                sFrParks = Fp.Parks;
                foreach (ulong id in Fp.Ids()) { Sim p; if (sFpSims.TryGetValue(id, out p) && p != null && !p.HasBeenDestroyed) sFr.Put(id, FrCm(p.Position.x), FrCm(p.Position.z)); }
            }
            sFrPts.Clear();
            sFrPts.Add(CameraController.GetTarget());
            sFrPts.Add(CameraController.GetPosition());
            Household hh = Household.ActiveHousehold;
            if (hh != null) foreach (Sim s in hh.AllActors) if (s != null && !s.HasBeenDestroyed) sFrPts.Add(s.Position);
            if (sFrPts.Count != sFr.Viewers) sFr.ResetViewers(sFrPts.Count);
            long ms = System.Environment.TickCount;  // real time enters only through the viewer speed (docs/355 §2.2)
            bool jump = false;
            for (int i = 0; i < sFrPts.Count; i++) jump |= sFr.Sample(i, FrCm(sFrPts[i].x), FrCm(sFrPts[i].z), ms);
            k[kFr + 2] = sFr.Jumps;
            k[kFr + 6] = sFr.Entries;
            k[kFr + 9] = (int)(sFs.N[FM.CFlap] - sFrFlap0);
            if (!sFr.NeedScan() && !jump && now < sFrNext) return;
            sFrNext = now + sFs.C.Ticks(sFs.C.BoundaryPassMin);
            k[kFr]++;
            FM.Cfg c = sFs.C;
            sFr.RingMinCm = c.RingCm;  // FS-6's ring, already clamped to fit inside R_far - GapM (§2.3)
            sFr.Lead(c.LiveRadiusCm, c.FarRadiusCm);
            foreach (ulong id in sFr.NearIds(c.LiveRadiusCm))
            {
                FM.Rec r = sFs.Find(id);
                if (r == null || r.State < FM.FarHome || r.State > FM.VisitProposed) continue;
                k[kFr + 1]++;
                sFs.Forced(id, now, jump ? FM.WObserved : FM.WRing);  // T15; a jump is priority 0 (§2.7)
            }
            for (int i = sFs.Count - 1; i >= 0; i--)
            {
                if (i >= sFs.Count) continue;
                FM.Rec r = sFs.At(i);
                Sim s;
                if (r.State != FM.GoFarPending || !sFsSims.TryGetValue(r.Id, out s) || s == null || s.HasBeenDestroyed) continue;
                if (!sFr.Near(FrCm(s.Position.x), FrCm(s.Position.z), c.LiveRadiusCm)) continue;
                k[kFr + 1]++;
                sFs.Forced(r.Id, now, FM.WRing);  // T2: stays EA's, dwell restarts
            }
        }

        // The park point asks before the first write: false = over this frame's go-far budget, wait for the next idle pass.
        static bool FrGoFarOk()
        {
            if (!FrOn() || sFsvLoadOpen || sFr.TakeGoFar()) return true;  // FS-12: no park budget inside a load window
            PatchCounters()[kFr + 5]++;
            return false;
        }

        // Budgeted restores of this frame (FpFrame), smallest TTV first, ties by id; at most GoLiveOpsPerFrame.
        static void FrRestoreQueue(List<KeyValuePair<long, ulong>> q, long now)
        {
            int[] k = PatchCounters();
            q.Sort(delegate(KeyValuePair<long, ulong> a, KeyValuePair<long, ulong> b) { int t = a.Key.CompareTo(b.Key); return t != 0 ? t : a.Value.CompareTo(b.Value); });
            foreach (KeyValuePair<long, ulong> e in q)
            {
                if (!sFr.TakeGoLive()) break;
                Sim s = sFpSims[e.Value];
                if (World.IsObjectOnScreen(s.ObjectId)) k[kFr + 3]++;
                FsvRestored(e.Value);  // FS-12: prebuild hit or miss
                FpRestore(s, e.Value, now);
            }
            if (sFr.GoLiveUsed > sFr.GoLiveOps) { sFr.BudgetOver++; }
            k[kFr + 4] = sFr.BudgetOver;
        }

        // FarSimShadow "set <key> <n>" keys of FS-11 ([FarSim] names of docs/355 §2.3, §2.6). RingMinM is FS-6's ring (the
        // caller's clamp lowers it to fit); RingLeadS is given in ms (RingLeadMs, default 2000).
        static bool FrSet(string key, int v)
        {
            switch (key)
            {
                case "RingMinM": sFs.C.RingCm = v * 100; return true;
                case "RingLeadMs": sFr.LeadMs = v; return true;
                case "NearStepM": sFr.NearStepCm = Math.Max(1, v) * 100; return true;
                case "JumpM": sFr.JumpCm = Math.Max(1, v) * 100; return true;
                case "GoLiveOpsPerFrame": sFr.GoLiveOps = Math.Max(1, v); return true;
                case "GoFarOpsPerFrame": sFr.GoFarOps = Math.Max(1, v); return true;
            }
            return false;
        }

        static long FrTtv(Sim s) { return sFr.Ttv(FrCm(s.Position.x), FrCm(s.Position.z), sFs.C.LiveRadiusCm); }

        // farsimplace: the restored Sim to the lot of F(t), still hidden and asleep (FpRestore, after lines 1-6 passed).
        static void FrPlaceMove(Sim s, ulong id)
        {
            if (!ShortcutOn("farsimplace") || !FrOn()) return;
            FM.Rec r = sFs.Find(id);
            Lot lot = r != null && r.Place != 0 ? LotManager.GetLot(r.Place) : null;
            if (lot == null || lot == s.LotCurrent) return;
            Vector3 at = lot.GetCenterPosition();
            string no = lot.IsWorldLot ? "world lot" : lot.Household != null ? "a household owns the lot" : sFsHhLots.Contains(lot) ? "viewer lot"
                : World.IsObjectOnScreen(s.ObjectId) ? "on screen" : sFr.Near(FrCm(at.x), FrCm(at.z), sFs.C.LiveRadiusCm) ? "lot inside the ring" : null;
            bool ok = false;
            if (no == null)
            {
                try { ok = GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(at), false); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrPlaceErr]++; }
                if (!ok) no = "no good location";
            }
            int[] k = PatchCounters();
            if (ok) { k[kFr + 7]++; sFr.Remove(id); }
            else k[kFr + 8]++;
            if (sFrLines++ < kFrLogCap) ShortcutLog("farsimplace: " + s.FullName + (ok ? " moved to " : " not moved to ") + lot.Name + (no != null ? " (" + no + ")" : ""));
        }

        // Harness check (repro farsim-fs11-sweep: reflect_call Ts3Fixes.Fixes.FarSimRingCheck "<mode>"). "expect broken":
        // farsimring off, no scan, empty grid. "sweep-arm": base values, the camera's home target. "in": camera to the parked
        // Sims' centre; "out": back home (CameraController.RequestLerpToTarget, not hooked: the ring sees it, not FS-9).
        // "sweep expect fixed": ring go-lives > 0, flap 0, late on screen 0, budget over 0, nothing half built.
        static Vector3 sFrHome;
        static int sFrBaseRing, sFrBaseLate;
        static bool sFrArmed;

        public static string FarSimRingCheck(string what)
        {
            string r;
            try { r = FrCheck(what ?? ""); }
            catch (Exception e) { r = "error " + e.GetType().Name + ": " + e.Message; }
            r = r + " (" + what + ")";
            DiagLine("farsimring check: " + r);
            if (!r.StartsWith("as expected") && !r.StartsWith("armed")) throw new InvalidOperationException("farsimring check: " + r);
            return r;
        }

        static string FrCheck(string what)
        {
            int[] k = PatchCounters();
            if (what == "expect broken")
                return !FrOn() && sFr.Entries == 0 ? "as expected: farsimring off, grid empty, scans " + k[kFr] : "WRONG: farsimring " + ShortcutOn("farsimring") + ", grid " + sFr.Entries;
            if (sFs == null || !FrOn()) return "WRONG: ring not running (farsim + farsimt3 + farhold + farsimring on, farsimshadow off, FarSimShadow start)";
            if (what == "sweep-arm")
            {
                sFrHome = CameraController.GetTarget();
                sFrBaseRing = k[kFr + 1]; sFrBaseLate = k[kFr + 3];
                sFrArmed = true;
                return "armed: parked " + Fp.Count + ", grid " + sFr.Entries + ", ring go-lives " + sFrBaseRing;
            }
            if (!sFrArmed) return "WRONG: sweep-arm first";
            if (what == "in" || what == "out")
            {
                Vector3 to = sFrHome;
                if (what == "in")
                {
                    float x = 0, z = 0; int n = 0;
                    foreach (Sim s in sFpSims.Values) if (s != null && !s.HasBeenDestroyed) { x += s.Position.x; z += s.Position.z; n++; }
                    if (n == 0) return "armed: nothing parked to sweep to";
                    to = new Vector3(x / n, sFrHome.y, z / n);
                }
                CameraController.RequestLerpToTarget(to, 1f, false);
                return "armed: camera " + what + " (" + (int)to.x + ", " + (int)to.z + "), parked " + Fp.Count;
            }
            if (what == "sweep expect fixed")
            {
                string why;
                bool whole = FscWhole(out why);
                int ring = k[kFr + 1] - sFrBaseRing, late = k[kFr + 3] - sFrBaseLate;
                bool ok = ring > 0 && k[kFr + 9] == 0 && late == 0 && k[kFr + 4] == 0 && whole;
                return (ok ? "as expected: " : "WRONG: ") + "ring go-lives " + ring + ", flap " + k[kFr + 9] + ", late on screen " + late + ", budget over " + k[kFr + 4]
                    + ", jumps " + k[kFr + 2] + ", scans " + k[kFr] + ", deferred parks " + k[kFr + 5] + ", grid " + sFr.Entries + (sFs.FlapFirst != null ? ", first flap " + sFs.FlapFirst : "") + "; " + why;
            }
            if (what == "place expect fixed")
            {
                // farsimplace: every ring restore tried the move (moved or refused with a logged reason); never half built
                string why;
                bool whole = FscWhole(out why);
                return (k[kFr + 7] + k[kFr + 8] > 0 && whole ? "as expected: " : "WRONG: ") + "place moves " + k[kFr + 7] + ", refused " + k[kFr + 8] + "; " + why;
            }
            return "WRONG: unknown mode " + what;
        }
    }
}
