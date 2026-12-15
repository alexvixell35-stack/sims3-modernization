using System;

namespace Ts3Fixes
{
    // docs/1001 [Clouded] CarrySave (LAZY carry, docs/418 §9-10): at a normal save a save-load deferred (F) lot is not paged in; its
    // records are written from the held .nhd copy through EA's writer with only the per-save index fields patched (native
    // clouded-carry.inl), and its catch-up waits for the next page-in after a load, from its own T0. Pure rules here (selftest
    // tools/selftest/cloudedcarry), no game types.
    public static class CloudedCarryCore
    {
        public const int kCarry = 1, kPageIn = 2;
        public const int kRetries = 2;   // memory save-retry-then-refuse: a fallback page-in is retried this many times in the save's settle

        // why a deferred lot is not carried (log names); 0 = carry
        public const int kWhyOff = 1, kWhyExempt = 2, kWhyNoCache = 3, kWhyTouched = 4, kWhyTravel = 6,
            kWhyNoMap = 7, kWhyClass = 8, kWhySims = 9, kWhySleeper = 10, kWhyStack = 11, kWhyNoAwake = 12, kWhyMark = 13, kWhyError = 14, kWhyWarpLinks = 15;

        // one deferred lot at a save. exempt = household / selected-Sim / unknown scope (Fixes.HouseholdExempt; F lots are never
        // household by DeferListable, checked again here); cacheOk = native has the lot's record bytes and its patch table;
        // touched = a live change reached the lot while it was held (its records no longer equal the save it came from);
        // record = why the lot's record cannot be carried (Record below, 0 = it can); travel saves page in.
        public static int Why(bool on, bool exempt, bool cacheOk, bool touched, int record, bool travel)
        {
            if (!on) return kWhyOff;
            if (exempt) return kWhyExempt;
            if (travel) return kWhyTravel;
            if (!cacheOk) return kWhyNoCache;
            if (touched) return kWhyTouched;
            return record;
        }
        public static int Plan(int why) { return why == 0 ? kCarry : kPageIn; }

        // retry-then-refuse: after `tries` fallback page-ins a lot still out means the save must be refused (never written empty)
        public static bool Refuse(int tries, bool stillOut) { return stillOut && tries >= kRetries; }

        // a failed save that carried lots is written once more, every lot paged in; a travel save never carries and is not retried
        public static bool Redo(bool travel, int carried, uint result) { return !travel && carried > 0 && result != 0; }
        // the second write goes ahead only when no lot is still out; otherwise the first error goes to EA (its save-error message)
        public static bool RedoWrite(int stillOut) { return stillOut <= 0; }

        // the T0 a carried lot's catch-up counts from: the clock its state froze at. Carried row t0 (> 0, not after the save clock
        // of this load) when present, else the save clock of the load that deferred it (its state is that save's).
        public static long LotT0(long rowT0, long saveClock)
        {
            if (rowT0 > 0 && (saveClock < 0 || rowT0 <= saveClock)) return rowT0;
            return saveClock;
        }

        // the t0 written into the next defer row of a carried lot: its own T0 (unchanged by the carry; it never went live)
        public static long RowT0(bool carried, long lotT0) { return carried && lotT0 > 0 ? lotT0 : 0; }

        // whole sim days of catch-up a page-in will make for a lot of T0 t0 at clock now (ticks per hour tph): the N in "N days, N steps"
        public static int Days(long t0, long now, long tph)
        {
            if (t0 < 0 || now <= t0 || tph <= 0) return 0;
            return (int)((now - t0) / (24 * tph));
        }

        // harness carry-touchcheck (queue d): the placed object is found again when it lies within tol metres of where it was placed
        // carry-t0 read-back (queue c): a carried defer row whose t0 is after the load clock is corrupt (unknown clock: never bad)
        public static bool RowT0Bad(long row, long loadClock) { return loadClock >= 0 && row > loadClock; }
        public static bool Near(float dx, float dy, float dz, float tol) { return tol >= 0 && dx * dx + dy * dy + dz * dz <= tol * tol; }

        public const int kMaxObjects = 4096;   // = native CL_CARRY_MAXOBJ
        public const int kAtOld = 7, kAtGroup = 70, kAtStack = 1, kAtClass = 11;
        public delegate int RecordAt(int what, int i);
        public const int kNotHeld = 0, kHeld = 1, kHeldSim = 2;
        public delegate int HeldAs(int old, out string cls);   // kNotHeld, kHeld or kHeldSim, and the object's class name
        public const int kAwake = 0, kAsleep = 1, kNoStack = 2;

        // FNV-1a of a class name, as native ClCarryNameHash (op 11)
        public static int Hash(string s)
        {
            uint h = 2166136261u;
            unchecked { foreach (char c in s) h = (h ^ (byte)c) * 16777619u; }
            return unchecked((int)h);
        }

        // this load's saved stack of entry s: entries past the end, or a collection that could not be read (null), have none; an entry
        // is null when its object was not asleep (docs/51 V-827-12), else it is asleep or was saved as failed (EA resets that object)
        public static int Sleep(Array entries, int s)
        {
            if (entries == null || s < 0 || s >= entries.Length) return kNoStack;
            return entries.GetValue(s) == null ? kAwake : kAsleep;
        }

        // why a lot's record cannot be carried (0 = it can), checked whole before the pick because nothing can page in inside the
        // save's write (docs/1001 §7): the group is held, and every object is held, of the class the record names, not a Sim, and
        // was not asleep. at(kAtOld, i) answers int.MinValue past the last object; none at all or too many = no-map.
        public static int Record(Predicate<int> heldGroup, RecordAt at, HeldAs held, Array entries)
        {
            int g = at(kAtGroup, 0);
            if (g < 0 || !heldGroup(g)) return kWhyNoMap;
            for (int i = 0; i <= kMaxObjects; i++)
            {
                int old = at(kAtOld, i);
                if (old == int.MinValue) return i > 0 ? 0 : kWhyNoMap;
                string cls = null;
                int kind = old < 0 ? kNotHeld : held(old, out cls);   // < 0: native's patch refuses it, too late to page in
                if (kind == kNotHeld) return kWhyNoMap;
                if (cls == null || Hash(cls) != at(kAtClass, i)) return kWhyClass;
                if (kind == kHeldSim) return kWhySims;
                int s = Sleep(entries, at(kAtStack, i));
                if (s == kNoStack) return kWhyStack;
                if (s == kAsleep) return kWhySleeper;
            }
            return kWhyNoMap;
        }

        // may this object's id be the shared "not sleeping" entry: alive, not a Sim, its task read and not asleep
        public static bool AwakeOk(bool dead, bool sim, bool taskRead, bool asleep) { return !dead && !sim && taskRead && !asleep; }

        // the ts3native the managed side needs: ic 15 gave op 1 its new meaning (a stack index) and added the shared entry
        public const int kIcVersion = 15;
        public static bool IcOk(int version) { return version >= kIcVersion; }

        public static string Name(int why)
        {
            switch (why)
            {
                case 0: return "carry";
                case kWhyOff: return "off";
                case kWhyExempt: return "household";
                case kWhyNoCache: return "no-cache";
                case kWhyTouched: return "touched";
                case kWhyTravel: return "travel";
                case kWhyNoMap: return "no-map";
                case kWhyClass: return "class";
                case kWhySims: return "sims";
                case kWhySleeper: return "sleeper";
                case kWhyStack: return "stack";
                case kWhyNoAwake: return "no-awake";
                case kWhyMark: return "mark";
                case kWhyError: return "error";
                case kWhyWarpLinks: return "warp-links";
            }
            return "why" + why;
        }
    }
}
