using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3902, switch detailpushskip (tuning kDetailPushSkip, default ON; performance).
    // [verified, decompiled Lot.Simulate / UpdateDetailPriority] Every lot's Simulate loop (one pass per sim tick for a
    // lot that simulates, else after kInactiveLotSleepTicks) calls UpdateDetailPriority, which pushes
    // CalculateDetailPriority() to the native world with World.LotSetDetailPriority (an interface call into ScriptCore and
    // an icall) on every pass. The value changes only when the active household's home or lots change: almost every push
    // repeats the last one. detailprio / detailprioexact (docs/74) cut the cost of computing the value; this cuts the push.
    // The hook computes the value with EA's own CalculateDetailPriority (through whatever hook sits on it) and pushes it
    // only when it differs from the last value this lot pushed, and in any case every kDpsRefresh-th pass, so a native
    // lot that lost its value (a lot paged out and in, a world-side reset) gets it back within about 2 s of play.
    // Difference from EA: an unchanged value is re-sent every kDpsRefresh passes instead of every pass.
    // Counters: [37016] passes given to EA's method (runtime switch off: would), [37017] pushes skipped (fixed), [37018]
    // errors (EA's method ran), [37019] pushes sent by the hook (changed or refresh), [37020] lot entries made.
    // 37021-37023 spare.
    public static partial class Fixes
    {
        delegate void DpsUpdFn();
        const int kDpsWould = 37016, kDpsFixed = 37017, kDpsErrors = 37018, kDpsPushes = 37019, kDpsEntries = 37020;
        const int kDpsRefresh = 64;   // passes between forced re-sends of an unchanged value
        const int kDpsLotsMax = 4096; // whole table dropped past this many lot entries (never seen; the counter shows it)
        static readonly int kSwDps = SwSlot("detailpushskip");
        delegate LotDetailPriority DpsCalcFn();
        sealed class DpsLot { public Lot Lot; public DpsCalcFn Calc; public int Last = -1; public int Passes; }
        sealed class DpsIdComparer : IEqualityComparer<ulong> // explicit: the default one boxes in this Mono (TickMemo.cs)
        {
            public bool Equals(ulong a, ulong b) { return a == b; }
            public int GetHashCode(ulong k) { return (int)k ^ (int)(k >> 32); }
        }
        static readonly Dictionary<ulong, DpsLot> sDpsLots = new Dictionary<ulong, DpsLot>(new DpsIdComparer());
        static MethodInfo sDpsCalc;

        static void ApplyDetailPushSkip()
        {
            if (!ShortcutOn("detailpushskip")) return;
            sDpsCalc = typeof(Lot).GetMethod("CalculateDetailPriority", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            if (sDpsCalc == null) { AppliedLog().Add("detailpushskip: Lot.CalculateDetailPriority not found, not patched"); return; }
            if (Patch(typeof(Lot), "UpdateDetailPriority", Type.EmptyTypes, typeof(DpsHook), "UpdHook", "UpdOrig"))
                World.OnWorldQuitEventHandler += delegate { sDpsLots.Clear(); };
        }

        // Pure: does this pass send the value? (changed, or the refresh pass)
        internal static bool DpsSend(int last, int now, int passesSinceSend, int refresh)
        {
            return now != last || passesSinceSend + 1 >= refresh;
        }

        static DpsLot DpsEntry(Lot lot)
        {
            DpsLot e;
            if (sDpsLots.TryGetValue(lot.LotId, out e) && ReferenceEquals(e.Lot, lot)) return e;
            if (sDpsLots.Count >= kDpsLotsMax) sDpsLots.Clear();
            e = new DpsLot();
            e.Lot = lot;
            e.Calc = (DpsCalcFn)Bind(typeof(DpsCalcFn), lot, sDpsCalc);
            sDpsLots[lot.LotId] = e;
            PatchCounters()[kDpsEntries]++;
            return e;
        }

        public class DpsHook
        {
            public void UpdHook()
            {
                int[] c = PatchCounters();
                if (!SwOn(kSwDps) || OnWorker()) { c[kDpsWould]++; UpdOrig(); return; }
                Lot lot = (Lot)(object)this;
                DpsLot e;
                try { e = DpsEntry(lot); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDpsErrors]++; UpdOrig(); return; }
                int now = (int)e.Calc();
                if (!DpsSend(e.Last, now, e.Passes, kDpsRefresh)) { e.Passes++; c[kDpsFixed]++; return; }
                e.Last = now;
                e.Passes = 0;
                c[kDpsPushes]++;
                World.LotSetDetailPriority(lot.LotId, (LotDetailPriority)now);
            }
            public void UpdOrig() { } // receives Lot.UpdateDetailPriority's body
        }

        // DetailPushCheck (repro detailpushskip-force, docs/3902):
        //   run     the send rule (changed sends, same skips, the refresh pass sends) and the table size
        //   force   Lot.UpdateDetailPriority for every lot of the world, 20 rounds (by reflection, as Lot.Simulate calls it),
        //           timed; then for every lot with an entry, the last value sent must equal EA's CalculateDetailPriority now
        //           (stale = 0 is sane). Line "detailpush force (switch on|off): lots <l>, calls <n>, us <t>, would +<a>,
        //           fixed +<b>, pushes +<p>, errors +<e>, stale <s>; verdict: BROKEN|FIXED|NOBUG"
        //   result  "detailpush result (switch on|off): would 37016=, fixed 37017=, errors 37018=, pushes 37019=, entries 37020="
        public static object DetailPushCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("detailpushskip");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string counts = "would 37016=" + c[kDpsWould] + ", fixed 37017=" + c[kDpsFixed] + ", errors 37018=" + c[kDpsErrors] + ", pushes 37019=" + c[kDpsPushes] + ", entries 37020=" + c[kDpsEntries];
            if (what == "result") { string line = "detailpush result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what == "run")
            {
                bool rows = DpsSend(-1, 0, 0, 64) && !DpsSend(2, 2, 0, 64) && DpsSend(2, 2, 63, 64) && DpsSend(1, 2, 5, 64) && !DpsSend(0, 0, 62, 64);
                return "detailpush check " + sw + ": rows=" + rows + ", lots " + sDpsLots.Count + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
            }
            if (what != "force") return "detailpush <run|force|result>";
            MethodInfo upd = typeof(Lot).GetMethod("UpdateDetailPriority", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            MethodInfo calc = sDpsCalc ?? typeof(Lot).GetMethod("CalculateDetailPriority", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            if (upd == null || calc == null) return "detailpush force " + sw + ": methods not found; verdict: NOBUG";
            List<Lot> lots = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.HasBeenDestroyed) lots.Add(l);
            int w0 = c[kDpsWould], f0 = c[kDpsFixed], p0 = c[kDpsPushes], e0 = c[kDpsErrors], calls = 0;
            StopWatch t = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            t.Start();
            for (int r = 0; r < 20; r++) foreach (Lot l in lots) { ((DpsUpdFn)Delegate.CreateDelegate(typeof(DpsUpdFn), l, upd))(); calls++; }  // bind-ok: EA's concrete Lot.UpdateDetailPriority; Invoke on the hooked method threw TargetException (12-22 load)
            t.Stop();
            int stale = 0;
            foreach (Lot l in lots)
            {
                DpsLot e;
                if (sDpsLots.TryGetValue(l.LotId, out e) && ReferenceEquals(e.Lot, l) && e.Last != (int)((DpsCalcFn)Delegate.CreateDelegate(typeof(DpsCalcFn), l, calc))()) stale++;  // bind-ok: concrete Lot.CalculateDetailPriority
            }
            int dw = c[kDpsWould] - w0, df = c[kDpsFixed] - f0, dp = c[kDpsPushes] - p0, de = c[kDpsErrors] - e0;
            string v = de > 0 || stale > 0 ? "NOBUG" : !on && dw >= calls && df == 0 ? "BROKEN" : on && df > 0 && dw == 0 && dp < calls / 2 ? "FIXED" : "NOBUG";
            return "detailpush force " + sw + ": lots " + lots.Count + ", calls " + calls + ", us " + t.GetElapsedTimeFloat().ToString("F0") + ", would +" + dw
                + ", fixed +" + df + ", pushes +" + dp + ", errors +" + de + ", stale " + stale + "; verdict: " + v;
        }
    }
}
