using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rule of socialjigmemo (SocialJigMemo.cs, docs/1027). Self-check: tools/selftest/socialjigmemo.
    // One memo lives for one two-person placement (one SetupTwoPersonSocial call). It keeps the jig-slot plans of that
    // placement that failed with no destination (RoutePlanResultType 10) or no path (16), keyed by the jig, the slot role and
    // the exact (1 cm) jig position, jig forward, start of the walking Sim and position of the other Sim. The same key asked
    // again inside the same placement is answered with the stored result; any other key, any other result type and every
    // success go to the planner. Bounded: kMax keys per placement (EA's loop has three steps).
    public sealed class SocialJigMemoCore
    {
        public const int kMax = 16;
        public const int kNoDestination = 10, kNoPath = 16;  // RoutePlanResultType values
        public const float kCell = 0.01f;                      // 1 cm
        public const int kCells = 10;                          // jig x y z, forward x z, start x y z, other Sim x z
        // Store results
        public const int kStored = 0, kNotFail = 1, kFull = 2, kKnown = 3, kBadKey = 4;

        sealed class Entry { public ulong Jig; public int Role; public int[] C; public object Payload; }

        readonly List<Entry> mEntries = new List<Entry>();

        public int Count { get { return mEntries.Count; } }

        public static bool Fails(int result) { return result == kNoDestination || result == kNoPath; }

        // 1 cm cell of a coordinate; false for NaN, infinity or a value past the cell range (no key then).
        public static bool Cell(float v, out int cell)
        {
            cell = 0;
            if (float.IsNaN(v) || float.IsInfinity(v)) return false;
            double d = Math.Round(v / (double)kCell);
            if (d > int.MaxValue / 2 || d < int.MinValue / 2) return false;
            cell = (int)d;
            return true;
        }

        // The cells of a key from raw values, or null when one is not a usable number.
        public static int[] Cells(float[] raw)
        {
            if (raw == null || raw.Length != kCells) return null;
            int[] c = new int[kCells];
            for (int i = 0; i < kCells; i++)
                if (!Cell(raw[i], out c[i])) return null;
            return c;
        }

        Entry FindEntry(ulong jig, int role, int[] c)
        {
            if (jig == 0UL || c == null || c.Length != kCells) return null;
            foreach (Entry e in mEntries)
            {
                if (e.Jig != jig || e.Role != role) continue;
                bool same = true;
                for (int i = 0; i < kCells && same; i++) same = e.C[i] == c[i];
                if (same) return e;
            }
            return null;
        }

        // The stored payload of a failed plan with this key, or null (plan it).
        public object Find(ulong jig, int role, int[] c)
        {
            Entry e = FindEntry(jig, role, c);
            return e != null ? e.Payload : null;
        }

        public int Store(ulong jig, int role, int[] c, int result, object payload)
        {
            if (jig == 0UL || c == null || c.Length != kCells || payload == null) return kBadKey;
            if (!Fails(result)) return kNotFail;
            if (FindEntry(jig, role, c) != null) return kKnown;
            if (mEntries.Count >= kMax) return kFull;
            Entry e = new Entry();
            e.Jig = jig; e.Role = role; e.C = (int[])c.Clone(); e.Payload = payload;
            mEntries.Add(e);
            return kStored;
        }
    }
}
