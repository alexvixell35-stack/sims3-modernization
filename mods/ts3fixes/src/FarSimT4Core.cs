using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // FS-16 rules without game types (game side: FarSimT4.cs; decisions docs/355 §8.7), so tools/selftest/farsimt4 runs them
    // offline. PENDING RX-9 SIGN-OFF (docs/922 §4.3 is a draft): the game side runs only under farsimt4, default off.
    public sealed class FarSimT4Core
    {
        // Demote refusals (0 = eligible). Order = test order, so a household Sim is always counted as RPlayer.
        public const int ROk = 0, ROff = 1, RPlayer = 2, RNotParked = 3, RExcl = 4, RAge = 5, RCareer = 6, RNotHome = 7, RSeen = 8, RDwell = 9, RHave = 10, kR = 11;
        public static readonly string[] kRName = { "ok", "switchOff", "player", "notParked", "excl", "age", "career", "notHome", "seen", "dwell", "have" };

        // Wake-first kinds; counter of kind k is 5543 + k.
        public const int KLevel = 0, KAlarm = 1, KStory = 2, KNear = 3, KFlush = 4, KScope = 5, kK = 6;
        public static readonly string[] kKName = { "career level change", "due alarm", "story entry", "approach", "flush", "scope / age / invalid" };

        public struct Facts
        {
            public bool On, Player, Parked, AtHome, OnHomeLot, AgeOk, CareerOk, OnScreen, Forced;
            public int Excl, DistCm, FarCm, GapCm;
            public long ParkedTicks, DwellTicks;
        }

        // docs/349 P1-P8 + docs/922 §4.3 as eligibility: scope first (household, selected, unknown: never; HouseholdToo is not
        // read), parked and asleep at home (P2 safe point, P3 home lot), young adult or adult (P6 elders, M1 teens), no career
        // with a work-day end or beeper throw site (C-a, C-c, W-1, W-2), unseen with a gap past R_far, dwell (skipped when forced).
        public static int Eligible(Facts f, bool have)
        {
            if (!f.On) return ROff;
            if (f.Player) return RPlayer;
            if (have) return RHave;
            if (!f.Parked) return RNotParked;
            if (f.Excl != 0) return RExcl;
            if (!f.AgeOk) return RAge;
            if (!f.CareerOk) return RCareer;
            if (!f.AtHome || !f.OnHomeLot) return RNotHome;
            if (f.OnScreen || f.DistCm <= f.FarCm + f.GapCm) return RSeen;
            if (!f.Forced && f.ParkedTicks < f.DwellTicks) return RDwell;
            return ROk;
        }

        // A held placeholder must be rebuilt now (frame poll): description invalid or no longer an adult NPC of a far home,
        // in scope, seen, or inside R_far. -1: stay.
        public static int MustWake(bool valid, bool scope, bool ageOk, bool onScreen, int distCm, int farCm)
        {
            if (!valid || scope || !ageOk) return KScope;
            if (onScreen || distCm <= farCm) return KNear;
            return -1;
        }

        // F4: approach wakes (KNear), one per real second. A clock that went back does not block.
        // mutant: ["near wake: no rate limit","nowUs - lastUs >= kNearGapUs","nowUs - lastUs >= 0"]
        // mutant: ["near wake: never the first","lastUs < 0 || ",""]
        // mutant: ["near wake: clock going back blocks","nowUs < lastUs || ",""]
        public const long kNearGapUs = 1000000;
        public static bool NearMay(long nowUs, long lastUs) { return lastUs < 0 || nowUs < lastUs || nowUs - lastUs >= kNearGapUs; }

        public interface IOps
        {
            bool HasSim(ulong id);          // the description has a Sim object (any path)
            bool Rebuild(ulong id);         // EA's Placeholder.Rematerialize (or Instantiate at the spot); true: a Sim exists after
            void Forget(ulong id);          // the record left the table: drop the game-side refs, destroy a placeholder object left
        }

        readonly SortedDictionary<ulong, long> mPh = new SortedDictionary<ulong, long>();  // id -> tick held since
        public int Demotes, Restores, Foreign, Conflicts, LeftAtSave, Errors;
        public readonly int[] Woke = new int[kK];
        public readonly int[] Refused = new int[kR];

        public int Count { get { return mPh.Count; } }
        public bool Has(ulong id) { return mPh.ContainsKey(id); }
        // The tick this placeholder is held since; -1: not held. Ended: the hold that began at that tick is over. A check asks
        // this, not "held now": a rebuilt far Sim is parked and demoted again after its dwells (a later tick).
        // The Sim's reserved vehicle is taken off it before the demote destroys the Sim: EA's Sim.Dispose parks or sells a
        // reserved car, bike or boat, and the sale pays the active household (game side: Ft4Demote). At the restore it goes
        // back when it still exists and the rebuilt Sim has reserved nothing else.
        public static bool CarBack(bool had, bool alive, bool simHasOne) { return had && alive && !simHasOne; }

        public long HeldAt(ulong id) { long t; return mPh.TryGetValue(id, out t) ? t : -1; }
        public bool Ended(ulong id, long heldAt) { return heldAt >= 0 && HeldAt(id) != heldAt; }
        public List<ulong> Ids() { return new List<ulong>(mPh.Keys); }
        public void Held(ulong id, long now) { if (!mPh.ContainsKey(id)) { mPh[id] = now; Demotes++; } }
        public void Refuse(int r) { if (r > ROk && r < kR) Refused[r]++; }

        // Wake first (docs/922 §4.3 rule 1): before EA's code reads a Sim the description has none of. 0: not ours or it
        // already has a Sim (P4, counted foreign); 1: rebuilt; 2: still no Sim after the rebuild (conflict, must be 0).
        public int Wake(ulong id, int kind, IOps ops)
        {
            if (!mPh.ContainsKey(id)) return 0;
            if (ops.HasSim(id)) { Built(id, ops); return 0; }
            bool ok;
            try { ok = ops.Rebuild(id); } catch (Exception) { ok = false; Errors++; }
            ok = ok && ops.HasSim(id);
            mPh.Remove(id);
            ops.Forget(id);
            if (!ok) { Conflicts++; return 2; }
            Restores++;
            if (kind >= 0 && kind < kK) Woke[kind]++;
            return 1;
        }

        // A wake-first may rebuild only a description EA still owns, in a world that stays (docs/handoff/desimsave-1211.md):
        // SimDescription.Dispose clears IsValidDescription, then leaves every job and the household, which are wake sites.
        public static bool WakeRebuilds(bool worldEnding, bool valid) { return valid && !worldEnding; }

        // EA deletes the description, or the world goes: the record and our refs go, nothing is rebuilt, no conflict.
        public int Dropped;
        public bool Drop(ulong id, IOps ops)
        {
            if (!mPh.Remove(id)) return false;
            Dropped++;
            ops.Forget(id);
            return true;
        }

        // G3 (docs/handoff/far-gap-fix-1213.md): the player evicted the household of a placeholder record. EA's eviction destroys the
        // household's Sims and leaves lot objects, so our placeholder stays on the old lot and the save's flush would rematerialize
        // it: a body in the world for a household in the bin. Such a record is dropped with no rebuild before every flush; EA makes
        // the Sim when the household is placed again. Only a record that had a placeholder: a take with no home is a homeless
        // townie and keeps its rules.
        // K3 (docs/51 sec. 852): "evicted" is a description that still has its household while the household has no home [verified,
        // EA 1.69 and Steam 1.67 IL: EditTownModel.EvictHousehold -> Bin.StoreHousehold -> RemoveHouseholdFromWorld destroys the Sim
        // objects and Lot.MoveOut calls Household.SetLot(null); only SimDescription.Dispose and OnHouseholdChanged write mHousehold].
        // A description with no household at all is unknown scope, which counts as household: never dropped, the flush rebuilds it.
        // mutant: ["home lost: a take of a homeless townie dropped","return placeholderKind && hasHousehold && !hasHome;","return hasHousehold && !hasHome;"]
        // mutant: ["home lost: a record with a home dropped","return placeholderKind && hasHousehold && !hasHome;","return placeholderKind && hasHousehold;"]
        // mutant: ["home lost: never","return placeholderKind && hasHousehold && !hasHome;","return false;"]
        // mutant: ["home lost: a record of unknown scope dropped","return placeholderKind && hasHousehold && !hasHome;","return placeholderKind && !hasHome;"]
        public static bool HomeLost(bool placeholderKind, bool hasHousehold, bool hasHome) { return placeholderKind && hasHousehold && !hasHome; }
        public delegate bool IdRule(ulong id);
        // mutant: ["home lost: every record dropped","if (lost(id) && Drop(id, ops)) n++;","if (Drop(id, ops)) n++;"]
        // mutant: ["home lost: nothing dropped","if (lost(id) && Drop(id, ops)) n++;","if (lost(id)) n++;"]
        public int DropHomeLost(IOps ops, IdRule lost)
        {
            int n = 0;
            foreach (ulong id in Ids()) if (lost(id) && Drop(id, ops)) n++;
            return n;
        }

        // P4 (docs/349): some other path built the Sim (household switch, prom, moving, NRaas): the record and our placeholder
        // object go. True when the id was ours.
        public bool Built(ulong id, IOps ops)
        {
            if (!mPh.Remove(id)) return false;
            Foreign++;
            ops.Forget(id);
            return true;
        }

        // Save, travel, switch off (docs/340 §3 L2 save rule): every placeholder rebuilt in id order, no budget. Returns how
        // many descriptions are left with no Sim (must be 0 when EA saves).
        public int Flush(IOps ops, bool save) { return Flush(ops, save, null); }
        // docs/410 S2 (unloaddesimfarsave): ids in keep stay held through a save or travel flush (clouding takes, no placeholder);
        // the .sims3 holds them as descriptions with no Sim, as the stub fade does, and the desim reinstate restores them at load.
        public int Kept;
        public int Flush(IOps ops, bool save, IDictionary<ulong, bool> keep)
        {
            int left = 0;
            foreach (ulong id in Ids())
            {
                if (keep != null && keep.ContainsKey(id)) { Kept++; continue; }
                if (Wake(id, KFlush, ops) == 2) left++;
            }
            if (save) LeftAtSave += left;
            return left;
        }

        // World quit: nothing is rebuilt (the world goes away; a save before it was flushed), the refs are dropped.
        public void Reset(IOps ops) { foreach (ulong id in Ids()) { mPh.Remove(id); ops.Forget(id); } }
    }
}
