using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // worldlotsplit (docs/358 §16), the pure part: no EA types, compiled into tools/selftest/farobj.
    // Splits the world lot's Lot.Simulate pass (the docs/331 §2.1 `WorldLot` row) into buckets that matter for a park
    // decision. The row is one interval per pass, from the world lot's AlarmManager.Simulate call to its last pulse;
    // the parts are timed inside it; rest = row - parts (the ME-7 CsSplit rule), so the buckets sum to the row exactly.
    public static class WorldLotSplitCore
    {
        // global-manager timers by owner (object split three ways), the world-lot reaction pulses, rest
        public const int Sim = 0, None = 1, NonObj = 2, Obj = 3, Lotless = 4, Roaming = 5, Pulses = 6, Rest = 7, kN = 8;
        public static readonly string[] Names = { "sim", "none", "nonobj", "object", "lotless", "roaming", "pulses", "rest" };

        // FarWorldLotCore owner kind + roaming (a live Vehicle or MarineLifeBase owner, on any lot) -> timer bucket.
        // Lot-less = no lot or the world lot: spawners, fishing spots and other props there.
        public static int Bucket(int kind, bool roaming)
        {
            if (kind == FarWorldLotCore.Sim) return Sim;
            if (kind == FarWorldLotCore.None) return None;
            if (kind != FarWorldLotCore.Lotless && kind != FarWorldLotCore.OnLot) return NonObj;
            if (roaming) return Roaming;
            return kind == FarWorldLotCore.Lotless ? Lotless : Obj;
        }

        // rest = row - every other part (signed: < 0 = the parts add up to more than the row, "over"); true when they fit.
        public static bool Split(long row, long[] us)
        {
            long sum = 0;
            for (int b = 0; b < kN; b++) if (b != Rest) sum += us[b];
            us[Rest] = row - sum;
            return us[Rest] >= 0;
        }

        public static long Sum(long[] us) { long s = 0; for (int b = 0; b < kN; b++) s += us[b]; return s; }

        // summary line body; window and parts in us
        public static string Line(long windowUs, WorldLotPass p)
        {
            double s = windowUs / 1e6;
            string r = (s).ToString("0.0") + " s, passes " + p.Passes + ", row " + Ms(p.Row) + " ms (" + (s > 0 ? p.Row / 1000.0 / s : 0).ToString("0.00") + " ms/s) =";
            for (int b = 0; b < kN; b++) r += " " + Names[b] + " " + Ms(p.Sum[b]);
            r += "; fires";
            for (int b = 0; b < Pulses; b++) r += " " + Names[b] + " " + p.Fires[b];
            return r + "; over " + p.Over + ", yielded " + p.Yielded + " (>= " + Ms(p.YieldUs) + " ms run), sum " + (Sum(p.Sum) == p.Row ? "ok" : "SUMFAIL");
        }
        static string Ms(long us) { return (us / 1000.0).ToString("0.0"); }
        // the keyed timers of one bucket (none: the callback), the n largest by time: "<keys> keys, <us sum> = bucket
        // ok|KEYFAIL; <name> <ms> ms <fires>x; ..." (names[key]; a key without a name prints #key). KEYFAIL: the keyed time
        // does not add up to the bucket, so a fire of that bucket went unkeyed.
        public static string Top(WorldLotPass p, int bucket, IList<string> names, int n)
        {
            List<KeyValuePair<int, long>> all = new List<KeyValuePair<int, long>>(p.KeyUs);
            all.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : a.Key.CompareTo(b.Key));
            long sum = 0;
            foreach (KeyValuePair<int, long> e in all) sum += e.Value;
            string r = all.Count + " keys, " + Ms(sum) + " ms = " + Names[bucket] + " " + (sum == p.Sum[bucket] ? "ok" : "KEYFAIL");
            for (int i = 0; i < all.Count && i < n; i++)
            {
                int k = all[i].Key, f;
                p.KeyFires.TryGetValue(k, out f);
                r += "; " + (k < names.Count ? names[k] : "#" + k) + " " + Ms(all[i].Value) + " ms " + f + "x";
            }
            return r;
        }
    }

    // One world-lot pass at a time, sim thread only. now = a free-running uint us clock (wraps, differences unchecked),
    // tick = the sim tick: a stamp in another tick than the pass start means the pass slept (a callback or a pulse
    // yielded) and its wall time holds other tasks' runs, so the whole pass is dropped (Yielded; YieldUs = the run time
    // seen before the sleep, a lower bound of what the dropped passes cost).
    public sealed class WorldLotPass
    {
        public readonly long[] Sum = new long[WorldLotSplitCore.kN];  // committed parts since Take, us
        public readonly int[] Fires = new int[WorldLotSplitCore.kN];
        public long Row, YieldUs;
        public int Passes, Over, Yielded;
        readonly long[] pass = new long[WorldLotSplitCore.kN];
        readonly int[] passFires = new int[WorldLotSplitCore.kN];
        bool open, bad;
        uint t0, end, segT, pulseT;
        long tick0;
        int seg = -1, segKey = -1;
        // keyed time: one bucket's fires split by a key the caller gives (worldlotsplit: the callback of a timer with no
        // owner); per pass, committed with it, dropped with it
        public readonly Dictionary<int, long> KeyUs = new Dictionary<int, long>();
        public readonly Dictionary<int, int> KeyFires = new Dictionary<int, int>();
        readonly Dictionary<int, long> passKeyUs = new Dictionary<int, long>();
        readonly Dictionary<int, int> passKeyFires = new Dictionary<int, int>();
        bool pulse;

        // the world lot's AlarmManager.Simulate is called: the pass before ended at its last stamp (the gap is its sleep)
        public void Begin(uint now, long tick)
        {
            Commit();
            open = true; bad = pulse = false; seg = -1;
            t0 = end = now; tick0 = tick;
            Array.Clear(pass, 0, pass.Length); Array.Clear(passFires, 0, passFires.Length);
            passKeyUs.Clear(); passKeyFires.Clear(); segKey = -1;
        }
        // a global timer is about to be called back: the timer before it ends at now, this one starts at start (after the
        // probe read its owner: the read falls into rest, not into a bucket)
        public void Fire(int bucket, uint now, uint start, long tick) { Fire(bucket, -1, now, start, tick); }
        // the same with a key (>= 0) for the keyed split; -1 = not keyed
        public void Fire(int bucket, int key, uint now, uint start, long tick)
        {
            if (!At(now, tick)) return;
            Close(now); seg = bucket; segKey = key; segT = start; passFires[bucket]++;
            if (key >= 0) { int f; passKeyFires.TryGetValue(key, out f); passKeyFires[key] = f + 1; }
        }
        public void AlarmsEnd(uint now, long tick) { if (!At(now, tick)) return; Close(now); seg = segKey = -1; }
        public void PulseBegin(uint now, long tick) { if (At(now, tick)) { pulse = true; pulseT = now; } }
        public void PulseEnd(uint now, long tick) { if (!At(now, tick) || !pulse) return; pass[WorldLotSplitCore.Pulses] += unchecked(now - pulseT); pulse = false; }
        public void Mark(uint now, long tick) { At(now, tick); }  // a later stamp of the same pass (zombies)

        // every stamp in the pass's own tick moves its end; the first one in another tick drops the pass
        bool At(uint now, long tick)
        {
            if (open && tick != tick0) bad = true;
            if (!open || bad) return false;
            end = now;
            return true;
        }
        void Close(uint now)
        {
            if (seg < 0) return;
            long d = unchecked(now - segT);
            pass[seg] += d;
            if (segKey >= 0) { long u; passKeyUs.TryGetValue(segKey, out u); passKeyUs[segKey] = u + d; }
        }

        public void Commit()
        {
            if (!open) return;
            open = false;
            long row = unchecked(end - t0);
            if (bad || seg >= 0 || pulse) { Yielded++; YieldUs += row; return; }  // slept, or left by an exception: YieldUs = run seen before it
            if (!WorldLotSplitCore.Split(row, pass)) Over++;
            for (int b = 0; b < WorldLotSplitCore.kN; b++) { Sum[b] += pass[b]; Fires[b] += passFires[b]; }
            foreach (KeyValuePair<int, long> e in passKeyUs) { long u; KeyUs.TryGetValue(e.Key, out u); KeyUs[e.Key] = u + e.Value; }
            foreach (KeyValuePair<int, int> e in passKeyFires) { int f; KeyFires.TryGetValue(e.Key, out f); KeyFires[e.Key] = f + e.Value; }
            Row += row; Passes++;
        }

        public void Take()
        {
            Array.Clear(Sum, 0, Sum.Length); Array.Clear(Fires, 0, Fires.Length);
            KeyUs.Clear(); KeyFires.Clear();
            Row = YieldUs = 0; Passes = Over = Yielded = 0;
        }
    }
}
