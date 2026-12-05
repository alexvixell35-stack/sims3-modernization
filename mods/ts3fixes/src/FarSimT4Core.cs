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

        // Wake-first kinds; counter of kind k is 6043 + k, KBuild (FS-17) is 6130.
        public const int KLevel = 0, KAlarm = 1, KStory = 2, KNear = 3, KFlush = 4, KScope = 5, KBuild = 6, kK = 7;
        public static readonly string[] kKName = { "career level change", "due alarm", "story entry", "approach", "flush", "scope / age / invalid", "foreign build" };

        // FS-17 (docs/355 §8.8): who called SimDescription.Instantiate on a held description, from the stack's type names only
        // (innermost first). Our frames and EA's Instantiate overloads are skipped. CPlaceholder: the first caller is EA's
        // Sim+Placeholder.Rematerialize, which destroys our placeholder itself after the call. CNraas: any NRaas frame above
        // (a rebuild copy, MasterController, ErrorTrap, Register). who: that frame's type.method.
        public const int COther = 0, CNraas = 1, CPlaceholder = 2;
        public static int Caller(string[] types, string[] methods, out string who)
        {
            who = null;
            bool first = true, ph = false;
            for (int i = 0; i < types.Length; i++)
            {
                string t = types[i];
                if (t == null || t.StartsWith("Ts3Fixes.") || (t == "Sims3.Gameplay.CAS.SimDescription" && methods[i] != null && methods[i].StartsWith("Instantiate"))) continue;
                if (first) { ph = t == "Sims3.Gameplay.Actors.Sim+Placeholder" && methods[i] == "Rematerialize"; who = t + "." + methods[i]; first = false; }
                if (!ph && t.StartsWith("NRaas.")) { who = t + "." + methods[i]; return CNraas; }
            }
            return ph ? CPlaceholder : COther;
        }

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

        // FS-18 sidecar (docs/343 §3.2 E line; docs/355 §8.9): one line per demote (far state to "T4", why "far") and per
        // restore ("T4" to "Live", why = the wake kind, "p4" when another path built it). ti continues the far record's index.
        public static readonly string[] kKWhy = { "level", "alarm", "story", "near", "flush", "scope", "build" };
        public static string ELine(long ticks, ulong id, uint ti, string from, string to, string why, ulong lot)
        {
            return "{\"t\":\"E\",\"ticks\":\"" + ticks + "\",\"id\":\"" + id + "\",\"ti\":" + ti + ",\"from\":\"" + from + "\",\"to\":\"" + to + "\",\"why\":\"" + why + "\""
                + (lot != 0 ? ",\"lot\":\"" + lot + "\"" : "") + "}";
        }

        // FS-18 build spacing (docs/324 §6.1 build budget; docs/355 §8.9): approach rebuilds (KNear) leave this queue at most
        // PerFrame a sim frame and GapFrames frames apart, on screen first, then nearest, then id (TTV order, deterministic).
        // Wake-first kinds never wait: they must run before EA's code. The unit is one whole rebuild. needs ME-7: which part
        // of a rebuild to spread (engine create, AddInitialObjects, OnStartup; docs/325 §3) comes from the native-create split.
        // No real-time input (docs/922 §3.3), so docs/324's "none after a > 25 ms frame" is not built.
        public struct Cand { public ulong Id; public bool OnScreen; public int DistCm; }
        public int PerFrame = 1, GapFrames = 3, SpacedOut;
        long mLastBuild = long.MinValue / 2;
        public List<ulong> Space(List<Cand> due, long frame)
        {
            due.Sort(delegate (Cand a, Cand b)
            {
                if (a.OnScreen != b.OnScreen) return a.OnScreen ? -1 : 1;
                if (a.DistCm != b.DistCm) return a.DistCm < b.DistCm ? -1 : 1;
                return a.Id.CompareTo(b.Id);
            });
            List<ulong> go = new List<ulong>();
            if (frame - mLastBuild >= GapFrames) for (int i = 0; i < due.Count && go.Count < PerFrame; i++) go.Add(due[i].Id);
            if (go.Count > 0) mLastBuild = frame;
            SpacedOut += due.Count - go.Count;
            return go;
        }

        // FS-18 restore of one held inventory item (docs/355 §8.9). An item destroyed while held is gone; one that someone put
        // into an inventory while held stays there (never added twice); else the rebuilt Sim, then the household's family
        // inventory; an item that fits nowhere is destroyed by EA's own rule (lost, must be 0): nothing is saved loose.
        public const int IBack = 0, IFamily = 1, IGone = 2, ITaken = 3, ILost = 4;
        public delegate bool AddFn();
        public static int InvPlace(bool alive, bool inInventory, AddFn toSim, AddFn toFamily)
        {
            if (!alive) return IGone;
            if (inInventory) return ITaken;
            if (toSim != null && toSim()) return IBack;
            if (toFamily != null && toFamily()) return IFamily;
            return ILost;
        }

        // What one restore did to one Sim. The all-Sims counters are sums of these, so a check of one Sim reads its own tally.
        public struct Tally
        {
            public int Back, Family, Taken, Lost, Gone, Cleared, Drifts, Cars;
            public void Count(int r)
            {
                if (r == IBack) Back++;
                else if (r == IFamily) Family++;
                else if (r == ITaken) Taken++;
                else { Lost++; if (r == IGone) Gone++; }
            }
        }

        // Sim.OnStartup runs GrantSpecialObjects on every build, also with addInitialObjects false [verified, decompiled]: a
        // phone into the empty inventory (a wand, a broom and skill unlock objects for the Sims that get them). EA's hold
        // destroys these fresh items before the return (ReturnInventoryItems: DestroyItems); without that every demote and
        // rebuild leaves one more phone (2026-12-04: 7 items for 6 held). Only on a Sim our own rebuild just made (it holds
        // nothing else), never on a household or unknown-scope Sim: there the held items are added to what the Sim has.
        public static bool ClearFresh(bool ours, bool scope, bool hasInventory) { return ours && !scope && hasInventory; }

        // The fresh clear destroys the whole inventory, so a held item that is already back in it would go too
        // (2026-12-05: a held car, "fresh startup items destroyed first 1, lost 1" twice). The rebuilt Sim's item ids
        // split into held ones (keep: taken out, then returned as the others) and fresh grants; returns the fresh count.
        public static int SplitFresh(IList<ulong> inv, IDictionary<ulong, bool> held, List<ulong> keep)
        {
            int fresh = 0;
            foreach (ulong id in inv) { if (held != null && held.ContainsKey(id)) keep.Add(id); else fresh++; }
            return fresh;
        }

        // The Sim's reserved vehicle is taken off it before the demote destroys the Sim: EA's Sim.Dispose parks or sells a
        // reserved car, bike or boat, and the sale pays the active household (game side: Ft4Demote). At the restore it goes
        // back when it still exists and the rebuilt Sim has reserved nothing else.
        public static bool CarBack(bool had, bool alive, bool simHasOne) { return had && alive && !simHasOne; }

        // Life check of one Sim (harness): its own restore lost nothing and applied the drift once when the model gives one.
        // lostAll (every Sim since the arm) is must-be-0 as well, and is reported apart. An approach rebuilds every placeholder
        // near the camera, so the all-Sims drift count says nothing about one Sim (2026-12-04: 5 drifts, 1 of this Sim).
        public static bool LifeOk(Tally t, int expDrift, int lostAll) { return t.Lost == 0 && lostAll == 0 && t.Drifts == (expDrift != 0 ? 1 : 0); }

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
        public int Flush(IOps ops, bool save)
        {
            int left = 0;
            foreach (ulong id in Ids()) if (Wake(id, KFlush, ops) == 2) left++;
            if (save) LeftAtSave += left;
            return left;
        }

        // World quit: nothing is rebuilt (the world goes away; a save before it was flushed), the refs are dropped.
        public void Reset(IOps ops) { foreach (ulong id in Ids()) { mPh.Remove(id); ops.Forget(id); } }
    }
}
