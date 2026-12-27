namespace Ts3Fixes
{
    // Clouded lever 3 (docs/370 §45): world-type rules of the cloudedborn mark, per hook instead of per world type.
    // Game-independent; self-check tools/selftest/cloudedworldtypes. Switch kCloudedWorldTypes (default off): off keeps the
    // P1 rules (rule 12 refuses every lot of a future world, ObjectSpawner pinned on vacation and future worlds).
    // hooked = the arrival-pass hook (CauseEffectService.PostFutureWorldLoadProcess) went in; without it the lever is off.
    public static class CloudedWorldTypes
    {
        public const string kWhyDescendant = "future world: descendant home pick reads lot cost and emptiness";
        public const string kPinTimeStatue = "time statue (future arrival builds it from a Sim, buffs the Sim)";

        public static bool FutureOn(bool future, bool on, bool hooked) { return future && on && hooked; }

        // Rule 12 per lot. FutureDescendantService.BuildAvailableLotLists reads cost and World.LotIsEmpty of every plain
        // residential lot at arrival and moves descendant households in: a born lot reads empty and cheap, so the pick
        // differs. pickServed = the pick hook went in (lever 3b, docs/370 §46): born lots then get the cost and emptiness the
        // mark recorded with EA's own UpdateCachedCost, and the picked lot pages in at MoveOut / MoveIn, so residential lots
        // are cloudable too. Without it only residential lots stay refused; commercial lots have no future-world lot pass
        // that a page-in cannot replay (CauseEffectService pass: Replay below).
        public static bool FutureRefuses(bool future, bool on, bool hooked, bool residential, bool pickServed)
        {
            if (!future) return false;
            return !FutureOn(future, on, hooked) || (residential && !pickServed);
        }

        // the descendant pick's two reads for one lot: a lot still born at the pick with a mark record is served from the
        // record, any other lot is read live (EA's own calls). Returns true = served.
        public static bool PickServed(bool bornNow, bool recorded) { return bornNow && recorded; }

        // EA's wealth bucket of BuildAvailableLotLists: 0 ultra poor, 1 poor, 2 middle, 3 rich
        public static int Bucket(int cost, int[] thr, int[] idx)
        {
            if (cost < thr[idx[1]]) return 0;
            if (cost < thr[idx[2]]) return 1;
            if (cost < thr[idx[3]]) return 2;
            return 3;
        }

        // ObjectSpawner's world-start statics are no-ops: no vacation pre-spawn (a vacation world's born load is always its
        // first arrival, IsTravelling && IsNewGame, so the 2 random rolls per spawner run: pin kept), no spawner warnings.
        // A future world is quiet with the lever: only cause-effect spawners skip their alarm there, and Pin keeps them.
        public static bool SpawnerQuiet(bool future, bool vacation, bool warnings, bool on, bool hooked)
        {
            return !vacation && !warnings && (!future || FutureOn(future, on, hooked));
        }

        // the pin the lever adds for one object on a future world (null = none). Cause-effect spawners no longer pin (lever
        // 3c, docs/370 §47): the arrival pass touches them only when WorldStateDirty, and the pass hook then pages their
        // born lots in before EA's body (PassPageIn), so EA's own clear + random repopulate runs on live objects. The time
        // statue pins: BuildTimeStatues finds statues with Queries.GetObjects every arrival and buffs the record holder,
        // who may be a played Sim; the exact path is the per-object skip (statue kept loaded), not a lot page-in.
        public static string Pin(bool futureOn, bool timeStatue)
        {
            return futureOn && timeStatue ? kPinTimeStatue : null;
        }

        // Skip-list row ext word bits 4-31 (docs/370 §55; ts3fixes owns every ext bit, native stores it as given; bits 0-3 are
        // the houseboat unit, CloudedHouseboatsCore.kUnitMask). Lever 3c, docs/370 §47. A future-world
        // row written with the lever carries kRowCwt; kRowPick = the descendant pick record (cost in bits 8..30; bit 31 is §70.4 kExtAdvKeys, kRowNotEmpty =
        // !World.LotIsEmpty at the mark); kRowCeSpawner = the lot holds a cause-effect spawner. The record outlives the mark
        // session (the born load is a later game): the pick serves it from the row, not from memory.
        public const uint kRowCwt = 0x10, kRowPick = 0x20, kRowNotEmpty = 0x40, kRowCeSpawner = 0x80;
        public const int kRowCostMax = 0x7FFFFF;   // bits 8-30 (docs/370 §55); bit 31 is CloudedCore.kExtAdvKeys
        public static uint Row(bool ceSpawner, bool recorded, int cost, bool notEmpty)
        {
            uint r = kRowCwt | (ceSpawner ? kRowCeSpawner : 0u);
            if (!recorded || cost < 0 || cost > kRowCostMax) return r;   // no record: the lot stays refused (FutureRefuses)
            return r | kRowPick | (notEmpty ? kRowNotEmpty : 0u) | ((uint)cost << 8);
        }
        public static bool RowPick(uint row) { return row != ~0u && (row & kRowPick) != 0; }
        public static int RowCost(uint row) { return (int)((row >> 8) & kRowCostMax); }
        public static bool RowNotEmpty(uint row) { return (row & kRowNotEmpty) != 0; }
        // a dirty arrival pass (clear + repopulate spawners, meteor dispose, CleanUpForMoving) runs on live objects only: a
        // born lot with a spawner, or a row without the lever's bits (mark by an older build or native), pages in first
        public static bool PassPageIn(bool dirty, uint row)
        {
            return dirty && (row == ~0u || (row & kRowCwt) == 0 || (row & kRowCeSpawner) != 0);
        }

        // CauseEffectService's arrival pass, replayed on one born lot at page-in. pass: -1 not run yet, 0 ran without a
        // world-state change (no lot step), 1 ran dirty, non-dystopia (meteor/rock/fire dispose, then CleanUpForMoving),
        // 2 ran dirty, dystopia (CleanUpForMoving only). bornAtPass: the lot was still born when the pass ran; a lot paged
        // in before it was live for EA's own pass.
        public const int kReplayClean = 1, kReplayMeteor = 2;
        public static int Replay(int pass, bool bornAtPass)
        {
            if (!bornAtPass || pass < 1) return 0;
            return pass == 1 ? kReplayClean | kReplayMeteor : kReplayClean;
        }
    }
}
