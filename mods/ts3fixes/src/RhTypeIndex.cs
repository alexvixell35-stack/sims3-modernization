using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3903, switch rhtypeindex (tuning kRhTypeIndex, default ON; performance, same list as EA).
    // [verified, decompiled RabbitHole.GetRabbitHolesOfType] Every call takes a world query of every RabbitHole
    // (Queries.GetObjects<RabbitHole>: a native scan and a new array), copies it into a list and filters it by Guid with
    // RemoveAt (O(n^2) on the list). 23 callers, among them Opportunity.CheckRequirement, OpportunityManager.GetLotTarget,
    // AfterschoolActivity.WorldHasSchoolRabbitHole, Occupation.TryCreateJobCreationSpec, MapTagManager.Reset, the bake-sale
    // and school map tags, GoShopping and the job / course schedulers.
    // Rabbit holes appear and go only in build / buy / Edit Town, at world load and, with the clouded-lot work, when a lot
    // pages in or out. The index keeps the query's array and, per type, the filtered array in EA's order. Before every
    // answer it is checked: the world's RabbitHole count (Queries.CountObjects, a native count with no array) must equal
    // the array's length and no kept rabbit hole may be destroyed; else the query is taken again. Each call still gets its
    // own new List (callers remove and shuffle), the same objects in the same order as EA's.
    // The hook is callcensus's pass-through swap (CallCensus.cs CcStatic.Holes -> RhImportCache.cs RhHolesOfType), so no
    // new swap: outside rhimportcache's import window RhHolesOfType calls RhtLive. With cloudedborn on (lots page in and
    // out, and its own GetRabbitHolesOfType hook answers for out lots), off the sim thread, or with the runtime switch
    // off, EA's query runs.
    // Counters: [37024] calls given to EA's query (switch off: would), [37025] answers from the index (fixed), [37026]
    // errors (EA's query ran), [37027] index rebuilds (world queries taken), [37028] check mismatches, [37029] answers
    // given to EA's query because cloudedborn is on. 37030-37031 spare.
    public static partial class Fixes
    {
        const int kRhtWould = 37024, kRhtFixed = 37025, kRhtErrors = 37026, kRhtRebuilds = 37027, kRhtMismatch = 37028, kRhtClouded = 37029;
        static readonly int kSwRht = SwSlot("rhtypeindex");
        static readonly int kSwRhtClouded = SwSlot("cloudedborn");
        static RabbitHole[] sRhtAll;
        static readonly Dictionary<int, RabbitHole[]> sRhtByType = new Dictionary<int, RabbitHole[]>();

        static void ApplyRhTypeIndex()
        {
            // no swap of its own: callcensus's GetRabbitHolesOfType hook is installed at load in every build
            World.OnWorldQuitEventHandler += delegate { RhtDrop(); };
        }

        static void RhtDrop() { sRhtAll = null; sRhtByType.Clear(); }

        // Pure: EA's filter (keep the rabbit holes of this type, in order; Any keeps all) on an array of types.
        internal static int[] RhtFilterIdx(RabbitHoleType[] guids, RabbitHoleType type)
        {
            List<int> keep = new List<int>();
            for (int i = 0; i < guids.Length; i++) if (type == RabbitHoleType.Any || guids[i] == type) keep.Add(i);
            return keep.ToArray();
        }

        static bool RhtValid()
        {
            if (sRhtAll == null) return false;
            if (Sims3.SimIFace.Queries.CountObjects(typeof(RabbitHole)) != sRhtAll.Length) return false;
            foreach (RabbitHole rh in sRhtAll) if (rh == null || rh.HasBeenDestroyed) return false;
            return true;
        }

        internal static List<RabbitHole> RhtLive(RabbitHoleType type)
        {
            int[] c = PatchCounters();
            if (!SwOn(kSwRht) || OnWorker()) { c[kRhtWould]++; return CcStatic.HolesOrig(type); }
            if (SwOn(kSwRhtClouded)) { c[kRhtClouded]++; RhtDrop(); return CcStatic.HolesOrig(type); }
            try
            {
                if (!RhtValid())
                {
                    RhtDrop();
                    sRhtAll = Sims3.Gameplay.Queries.GetObjects<RabbitHole>();
                    c[kRhtRebuilds]++;
                }
                if (type == RabbitHoleType.Any) { c[kRhtFixed]++; return new List<RabbitHole>(sRhtAll); }
                RabbitHole[] arr;
                if (!sRhtByType.TryGetValue((int)type, out arr))
                {
                    List<RabbitHole> l = new List<RabbitHole>();
                    foreach (RabbitHole rh in sRhtAll) if (rh.Guid == type) l.Add(rh);
                    arr = l.ToArray();
                    sRhtByType[(int)type] = arr;
                }
                c[kRhtFixed]++;
                return new List<RabbitHole>(arr);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRhtErrors]++; RhtDrop(); return CcStatic.HolesOrig(type); }
        }

        // RhTypeIndexCheck (repro rhtypeindex-force, docs/3903):
        //   run     EA's filter rule on a fixture (types A B A Any-query) and the index state
        //   force   RabbitHole.GetRabbitHolesOfType for every RabbitHoleType value, 30 rounds, timed; every answer compared
        //           with EA's own body computed here (query + ordered filter): same objects, same order (mismatches 0 =
        //           sane). Line "rhtypeindex force (switch on|off): types <k>, calls <n>, us <t>, holes <h>, would +<a>,
        //           fixed +<b>, rebuilds +<r>, errors +<e>, mismatches <m>; verdict: BROKEN|FIXED|NOBUG"
        //   result  "rhtypeindex result (switch on|off): would 37024=, fixed 37025=, errors 37026=, rebuilds 37027=,
        //           mismatches 37028=, clouded 37029="
        public static object RhTypeIndexCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("rhtypeindex");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string counts = "would 37024=" + c[kRhtWould] + ", fixed 37025=" + c[kRhtFixed] + ", errors 37026=" + c[kRhtErrors] + ", rebuilds 37027=" + c[kRhtRebuilds]
                + ", mismatches 37028=" + c[kRhtMismatch] + ", clouded 37029=" + c[kRhtClouded];
            if (what == "result") { string line = "rhtypeindex result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what == "run")
            {
                RabbitHoleType a = RabbitHoleType.Hospital, b = RabbitHoleType.CityHall;
                RabbitHoleType[] g = { a, b, a };
                int[] x = RhtFilterIdx(g, a), y = RhtFilterIdx(g, RabbitHoleType.Any);
                bool rows = x.Length == 2 && x[0] == 0 && x[1] == 2 && y.Length == 3;
                return "rhtypeindex check " + sw + ": rows=" + rows + ", index " + (sRhtAll == null ? "-" : sRhtAll.Length.ToString()) + "/" + sRhtByType.Count
                    + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
            }
            if (what != "force") return "rhtypeindex <run|force|result>";
            List<RabbitHoleType> types = new List<RabbitHoleType>();
            foreach (object o in Enum.GetValues(typeof(RabbitHoleType))) types.Add((RabbitHoleType)o);
            int w0 = c[kRhtWould], f0 = c[kRhtFixed], r0 = c[kRhtRebuilds], e0 = c[kRhtErrors], calls = 0, mm = 0;
            StopWatch t = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            t.Start();
            for (int r = 0; r < 30; r++) foreach (RabbitHoleType ty in types) { RabbitHole.GetRabbitHolesOfType(ty); calls++; }
            t.Stop();
            RabbitHole[] all = Sims3.Gameplay.Queries.GetObjects<RabbitHole>();
            RabbitHoleType[] guids = new RabbitHoleType[all.Length];
            for (int i = 0; i < all.Length; i++) guids[i] = all[i].Guid;
            foreach (RabbitHoleType ty in types)
            {
                List<RabbitHole> got = RabbitHole.GetRabbitHolesOfType(ty);
                int[] want = RhtFilterIdx(guids, ty);
                bool same = got.Count == want.Length;
                for (int i = 0; same && i < want.Length; i++) same = ReferenceEquals(got[i], all[want[i]]);
                if (!same) mm++;
            }
            c[kRhtMismatch] += mm;
            int dw = c[kRhtWould] - w0, df = c[kRhtFixed] - f0, dr = c[kRhtRebuilds] - r0, de = c[kRhtErrors] - e0;
            string v = de > 0 || mm > 0 ? "NOBUG" : !on && dw >= calls && df == 0 ? "BROKEN" : on && df >= calls && dw == 0 && dr <= 2 ? "FIXED" : "NOBUG";
            return "rhtypeindex force " + sw + ": types " + types.Count + ", calls " + calls + ", us " + t.GetElapsedTimeFloat().ToString("F0") + ", holes " + all.Length
                + ", would +" + dw + ", fixed +" + df + ", rebuilds +" + dr + ", errors +" + de + ", mismatches " + mm + "; verdict: " + v;
        }
    }
}
