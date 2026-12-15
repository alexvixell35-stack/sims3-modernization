using System.Collections.Generic;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // FS-6 of docs/340 §6.3 (parts named in docs/355 §7): the ownership table (docs/345 §4.1 V1, §9.2; docs/324 §3.1), the
    // dwell clock (docs/355 §2.4, §2.5), the radius and dwell clamps (§2.3, §2.4), the edge rule (§2.9) and the tier of a Sim
    // (docs/324 §1.3, T2 = hand-off tier). No game types: checked offline by tools/selftest/farsimown, with FarSimModel.cs.
    // The table holds FS's rows only (SimDescriptionId -> marks). EA owns every Sim without a row. A household, selected or
    // unknown-scope Sim never gets a row (docs/345 V2); the caller passes IsPlayerSim, HouseholdToo is never read.
    public sealed class FarSimOwnCore
    {
        // Marks a machine-owned Sim carries (docs/355 §4 farsimHalfBuilt): our hide, SimUpdate removed, alarm hold, our sleep.
        public const int MHide = 1, MNoUpdate = 2, MHeld = 4, MAsleep = 8;
        public const int kOk = 0, kPlayer = 1, kTwoOwners = 2, kForeign = 3, kNotOwned = 4, kMarksLeft = 5;

        readonly Dictionary<ulong, int> mOwned = new Dictionary<ulong, int>();
        public int Claims, Releases, TwoOwners, PlayerRefused, ForeignRefused, HalfBuilt, High;
        public ulong TwoOwnersId;   // the last second claim's Sim, for the stand-down line

        public int Count { get { return mOwned.Count; } }
        public bool Owned(ulong id) { return mOwned.ContainsKey(id); }
        public int Marks(ulong id) { int m; return mOwned.TryGetValue(id, out m) ? m : 0; }

        // EA -> machine. A second claim is V1 broken (two owners); the first owner keeps the row.
        public int Claim(ulong id, bool player)
        {
            if (player) { PlayerRefused++; return kPlayer; }
            if (mOwned.ContainsKey(id)) { TwoOwners++; TwoOwnersId = id; return kTwoOwners; }
            mOwned[id] = 0;
            Claims++;
            if (mOwned.Count > High) High = mOwned.Count;
            return kOk;
        }

        // A mark is set only on a row we own; setting one on any other Sim is a half-built Sim and is refused.
        public bool Mark(ulong id, int bit, bool on)
        {
            int m;
            if (!mOwned.TryGetValue(id, out m)) { if (on) HalfBuilt++; return false; }
            mOwned[id] = on ? m | bit : m & ~bit;
            return true;
        }

        // Machine -> EA. Only FS releases its rows (owner tag FarHoldCore.OwnerFS): no other owner releases an FS park, and
        // FS never uses another lane's tag (owner review of docs/900, issue #841). A row with marks left is kept (never
        // half built); the caller undoes its marks first.
        public int Release(ulong id, int owner)
        {
            if (owner != FarHoldCore.OwnerFS) { ForeignRefused++; return kForeign; }
            int m;
            if (!mOwned.TryGetValue(id, out m)) return kNotOwned;
            if (m != 0) { HalfBuilt++; return kMarksLeft; }
            mOwned.Remove(id);
            Releases++;
            return kOk;
        }

        // World quit or switch off, after every row was unparked: a row with marks still on counts as half built.
        public int Clear()
        {
            int n = 0;
            foreach (int m in mOwned.Values) if (m != 0) n++;
            HalfBuilt += n;
            mOwned.Clear();
            return n;
        }

        public List<ulong> Ids() { List<ulong> l = new List<ulong>(mOwned.Keys); l.Sort(); return l; }  // id order (docs/355 §3.4)

        // §2.4 dwell clock for a Live record: dwellStart = the latest of the outward crossing (or the parked condition) and the
        // Sim's last transition into Live (T2, T3, T18, T19, T21: Live is entered only through them). The machine restarts the
        // dwell at a near hit and at T18 / T19; a T2 from a forced event or a T3 timeout kept the old start, so the next pass
        // could arm T1 at once. True: the start moved.
        public static bool Dwell(FM.Rec r)
        {
            if (r == null || r.State != FM.Live || r.Ti == 0) return false;
            bool moved = false;
            if (r.FarSince >= 0 && r.FarSince < r.EnteredAt) { r.FarSince = r.EnteredAt; moved = true; }
            if (r.ParkedSince >= 0 && r.ParkedSince < r.EnteredAt) { r.ParkedSince = r.EnteredAt; moved = true; }
            return moved;
        }

        // docs/409 row 9: free will off for all Sims (AutonomyRestrictions.IsTotallyOffForAllSims, read live at every FsExcl call, never
        // cached) = vanilla NPCs stand idle, so the far machine plans no NPC day: the Sim is excluded like a Sim in a situation
        // (XSituation, after every scope fact in FarSimShadowCore.Excl: household, selected and unknown scope keep their own reasons;
        // a far Sim settles to now and goes live, none goes far again). Flipping back lifts it at the next pass.
        public static bool SituationFact(bool freeWillOffForAll, int situations) { return freeWillOffForAll || situations > 0; }

        public const int kGapCm = 5000;  // GapM 50 (docs/345 §4.2 rule 2)

        // §2.3 / §2.4 clamps, at start and after every key change. Bits: 1 FarDwellMin raised, 2 ParkedDwellMin raised (both to
        // FlapWindowMin + BoundaryPassMin, so §2.5 holds by construction), 4 ring lowered (farsimRadiiClamped), 8 stand-down
        // (R_live + GapM > R_far: even ring 0 does not fit). The ring is only ever lowered, so an edge change (§2.9: FS-4
        // writing t3EdgeM, or the harness key) never grows the near set and cannot cause a T15.
        public static int Clamp(FM.Cfg c)
        {
            int bits = 0, min = c.FlapWindowMin + c.BoundaryPassMin;
            if (c.FarDwellMin < min) { c.FarDwellMin = min; bits |= 1; }
            if (c.ParkedDwellMin < min) { c.ParkedDwellMin = min; bits |= 2; }
            int fit = c.FarRadiusCm - kGapCm - c.LiveRadiusCm;
            if (fit < 0) return bits | 8;
            if (c.RingCm > fit) { c.RingCm = fit; bits |= 4; }
            return bits;
        }

        // Tier for the counters (docs/324 §1.3, docs/340 §3.2): 0 H, 1 T1, 2 T2 hand-off, 3 T3. T2 is EA's: a Sim beyond
        // HandoffRadiusM with no near trigger (dwell entry, GoFarPending waiting for its safe point). The machine's states 2-9
        // are T3 (PendingLive stays the machine's until T18). No cadence change in T2 (docs/324 R3: measured gain ~0).
        public static int Tier(int state, int excl, int dCm, bool trigger, FM.Cfg c)
        {
            if (FM.ScopeExcl(excl)) return 0;
            if (state >= FM.FarHome && state <= FM.PendingLive) return 3;
            if (trigger || excl != FM.XNone || dCm <= c.HandoffRadiusCm) return 1;
            return 2;
        }
    }
}
// mutants for gate-check --run-mutants (check: node tools/selftest/farsimown/run.ts)
// mutant: ["own: player Sim claimed","if (player) { PlayerRefused++; return kPlayer; }",""]
// mutant: ["own: second owner takes the row","if (mOwned.ContainsKey(id)) { TwoOwners++; TwoOwnersId = id; return kTwoOwners; }",""]
// mutant: ["own: conflict Sim not named","TwoOwnersId = id; return","return"]
// mutant: ["own: high water not kept","if (mOwned.Count > High) High = mOwned.Count;",""]
// mutant: ["own: mark off does nothing","on ? m | bit : m & ~bit","on ? m | bit : m"]
// mutant: ["own: half built not counted","{ if (on) HalfBuilt++; return false; }","{ return false; }"]
// mutant: ["own: other lane releases","if (owner != FarHoldCore.OwnerFS) { ForeignRefused++; return kForeign; }",""]
// mutant: ["own: released with marks","if (m != 0) { HalfBuilt++; return kMarksLeft; }",""]
// mutant: ["own: clear counts all rows","if (m != 0) n++;","n++;"]
// mutant: ["own: ids not sorted","l.Sort(); return l;","l.Sort(); l.Reverse(); return l;"]
// mutant: ["own: dwell keeps the old start","r.FarSince = r.EnteredAt; moved = true;","moved = true;"]
// mutant: ["own: parked dwell keeps the old start","r.ParkedSince = r.EnteredAt; moved = true;","moved = true;"]
// mutant: ["own: dwell moved in other states","r.State != FM.Live || ",""]
// mutant: ["own: free will off ignored","return freeWillOffForAll || situations > 0;","return situations > 0;"]
// mutant: ["own: far dwell not raised","{ c.FarDwellMin = min; bits |= 1; }","{ bits |= 1; }"]
// mutant: ["own: parked dwell not raised","{ c.ParkedDwellMin = min; bits |= 2; }","{ bits |= 2; }"]
// mutant: ["own: no stand-down on a tight ring","if (fit < 0) return bits | 8;",""]
// mutant: ["own: ring raised","if (c.RingCm > fit)","if (c.RingCm != fit)"]
// mutant: ["own: household tier","if (FM.ScopeExcl(excl)) return 0;",""]
// mutant: ["own: excluded Sim handed off","trigger || excl != FM.XNone || dCm","trigger || dCm"]
// mutant: ["own: pending live is not far","state <= FM.PendingLive","state < FM.PendingLive"]
