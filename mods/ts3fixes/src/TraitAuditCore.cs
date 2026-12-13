using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of the trait audit fixes (TraitAudit.cs, docs/2021). Self-check: tools/selftest/traitaudit.
    public static class TraitAuditCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // traitcommodityload. One list of TraitManager (desired or avoided) as AddElement builds it: per trait in order,
        // every entry of the trait's array but Undefined (0); a null array adds nothing; duplicates stay.
        public static List<short> Commodities(IEnumerable<short[]> perTrait)
        {
            List<short> r = new List<short>();
            if (perTrait == null) return r;
            foreach (short[] a in perTrait)
            {
                if (a == null) continue;
                foreach (short c in a) if (c != 0) r.Add(c);
            }
            return r;
        }

        // true = the list lost entries: every entry it has is expected (counted), and at least one expected entry is
        // missing. An empty list of a Sim whose traits name commodities is the state after a load. A list with an entry
        // the traits do not explain (EA's copy constructor keeps the source's entries) is never touched.
        public static bool LostEntries(List<short> cur, List<short> expected)
        {
            if (cur == null) cur = new List<short>();
            if (expected == null || cur.Count >= expected.Count) return false;
            Dictionary<short, int> left = new Dictionary<short, int>();
            foreach (short c in expected) { int n; left.TryGetValue(c, out n); left[c] = n + 1; }
            foreach (short c in cur)
            {
                int n;
                if (!left.TryGetValue(c, out n) || n == 0) return false;
                left[c] = n - 1;
            }
            return true;
        }

        // Status: a Sim whose traits name social commodities and whose two lists are both empty.
        public static bool EmptyButExpected(int curTotal, int expectedTotal) { return curTotal == 0 && expectedTotal > 0; }

        // traitneuroticstale. Sim.NeuroticCheckHandle is not the invalid handle and the alarm manager has no timer under
        // it: the alarm went with a reset and its callback, the only code that clears the handle, will never run.
        public static bool StaleHandle(bool handleSet, bool timerExists) { return handleSet && !timerExists; }

        // traitoppositeself. Indexes of the conflict list that are not the trait itself (by guid; EA compares a clone by
        // reference, so the trait is always in its own list).
        public static List<int> NotSelf(ulong[] guids, ulong self)
        {
            List<int> r = new List<int>();
            if (guids == null) return r;
            for (int i = 0; i < guids.Length; i++) if (guids[i] != self) r.Add(i);
            return r;
        }

        // traitmarkerinherit. The marker traits the newborn has after Genetics.AssignTraits and did not have before it.
        public static List<ulong> Gained(ulong[] markers, ICollection<ulong> before, ICollection<ulong> after)
        {
            List<ulong> r = new List<ulong>();
            if (markers == null || after == null) return r;
            foreach (ulong m in markers) if (after.Contains(m) && (before == null || !before.Contains(m))) r.Add(m);
            return r;
        }

        // The newborn has no household while AssignTraits runs, so the parents decide: any parent of household, selected
        // or unknown scope makes the baby household scope; no parent at all is unknown.
        public static bool BabyIsPlayer(bool babyHasHousehold, bool babyPlayer, bool hasMom, bool momPlayer, bool hasDad, bool dadPlayer)
        {
            if (babyHasHousehold && babyPlayer) return true;
            if (!hasMom && !hasDad) return !babyHasHousehold;
            return (hasMom && momPlayer) || (hasDad && dadPlayer);
        }

        // traittempswap. The fix marks a swap it made with guid 0 (TraitNames.Unknown) as the first entry of the buff
        // instance's TraitsRemoved; EA's list never starts with it. Only a marked swap moved the trait effects too.
        public static bool SwapMarked(ulong[] removed) { return removed != null && removed.Length > 0 && removed[0] == 0; }

        // The old trait is lost when the re-add failed and the Sim does not have it (a failed re-add of a trait the Sim
        // got back by itself during the buff is no loss).
        public static bool SwapLost(bool addOk, bool hasNow) { return !addOk && !hasNow; }

        // traitcasrebind. A trait manager whose mSimDescription is not the SimDescription that holds it: EA's copy
        // constructor copied the pointer of the source (the CAS copy).
        public static bool BoundElsewhere(bool boundToOwner) { return !boundToOwner; }

        // traitcaskeep. EA's CAS clear keeps the visible traits' fate to the UI list; every trait the UI never holds
        // (not visible = hidden or reward) is kept across the clear.
        public static bool CasKeep(bool visible) { return !visible; }

        // The traits listed before EA's clear that the manager does not have after it, in their old order, each once.
        // One EA kept itself (Vampire, Unicorn) is not added twice.
        public static List<ulong> CasRestore(ICollection<ulong> before, ICollection<ulong> after)
        {
            List<ulong> r = new List<ulong>();
            if (before == null) return r;
            foreach (ulong g in before) if ((after == null || !after.Contains(g)) && !r.Contains(g)) r.Add(g);
            return r;
        }

        // AddElement's hidden argument must match the trait's group: true for a hidden trait, false for a reward trait
        // (a reward trait has a CAS group; AddElement puts it in RewardTraits and never counts it against the cap).
        public static bool CasAddHidden(bool isReward) { return !isReward; }

        // traithatesjump. d = 1 - HatesJumpingSkillMultiplier. EA's trait path adds d to the Jumping gain modifier
        // where the skill path subtracts it, and EA's trait removal subtracts d. The answer is what to add after EA's
        // method. Adding: -2d (net -d). Removing: +2d (net +d) only when the modifier before EA's removal has the sign
        // of -d, the share the fix or the skill path left; a share EA's own add left (zero or the sign of d) is undone
        // by EA's removal alone.
        public static float JumpCorrection(bool adding, float d, float before)
        {
            if (d == 0f) return 0f;
            if (adding) return -2f * d;
            if (before > -0.001f && before < 0.001f) return 0f;
            return (before < 0f) == (d > 0f) ? 2f * d : 0f;
        }

        // traitcluelesspet. EA's idle chain is started for a Sim that has the trait and has no chain running (a chain
        // left from an earlier hold of the trait ends only at its next tick).
        public static bool StartIdle(bool hasTrait, bool chainRunning) { return hasTrait && !chainRunning; }

        // traitdelusional. The Unstable buff's temporary traits: visible now and not in the stored list, in order, each
        // once. Stored traits (the ones that stayed and the ones EA adds back) keep EA's path.
        public static List<ulong> TempTraits(ICollection<ulong> visibleNow, ICollection<ulong> stored)
        {
            List<ulong> r = new List<ulong>();
            if (visibleNow == null) return r;
            foreach (ulong g in visibleNow) if ((stored == null || !stored.Contains(g)) && !r.Contains(g)) r.Add(g);
            return r;
        }

        // traitsocialeff. A trait of the Sim counts as an owner unless it is the one RemoveEffectiveness is taking
        // out (leaving, 0 = none: a removal by a party, a reputation change or a buff).
        public static bool EffCounts(ulong guid, ulong leaving) { return leaving == 0 || guid != leaving; }

        // true = one of the counted traits lists the entry that was just removed: it is added again.
        public static bool EffOwned(IEnumerable<int[]> traitLists, int type)
        {
            if (traitLists == null) return false;
            foreach (int[] l in traitLists)
            {
                if (l == null) continue;
                foreach (int e in l) if (e == type) return true;
            }
            return false;
        }

        // traitfestivaltickets. EA's multiplier and event are for a ticket object that was not handled before and is
        // added in live mode. A known object (a stack moved to another Sim) and every add at world load, during
        // travel or in Edit Town (inventory import) get the merge alone.
        public static bool TicketFresh(bool known, bool live) { return !known && live; }

        // true = the wish node has not counted this ticket object yet (the id is then listed). No list: EA's count.
        public static bool TicketCountOnce(ICollection<ulong> counted, ulong id)
        {
            if (counted == null) return true;
            if (counted.Contains(id)) return false;
            counted.Add(id);
            return true;
        }
    }
}
