using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // FO-7 (docs/350 §9.2-§9.3, D12; build notes docs/358 §12): apply the FO-6 models at promote. A parked lot's timer
    // row whose class has a model AND an apply step (Applies) does not end the park when it comes due. At promote its
    // model is evaluated once to now (the recorded fires, nominal ticks), the fires of all such rows are merged into one
    // (nominal tick, object id, handle) order and each is run through EA's own callback with the re-arm bracket, then the
    // surviving timer is put back at the model's next due. Every other row still ends the park on its tick (#841: no park
    // freezes timers). No EA types: compiled into tools/selftest/farobj. The EA side is an IAlarmHost (FarApply.cs).
    public static class FarObjApply
    {
        // One lot manager, as the replay needs it. Handles and objects are ids; the host keeps the callbacks.
        public interface IAlarmHost
        {
            void Owned(ulong obj, List<ulong> into);  // handles of obj's timers on the lot manager, appended
            bool Take(int row, ulong handle);         // EA's order for a due one-shot: keep its callback for row, remove the timer; false = gone
            bool Call(int row);                       // run row's kept callback once; false = it threw
            void Remove(ulong handle);
            bool Retime(ulong handle, long due);      // the timer is next due at this sim tick
        }
        public delegate IAlarmHost HostFn(ulong lot);  // null = no live world / manager: the rows are left to EA
        public static HostFn Host;

        // Classes whose model AND apply step exist: closed-form one-shot chains whose EA callback draws nothing and needs
        // no Sim, so EA's own callback run once per model fire is the stepped run (FO-6 logs exactly one edge per fire).
        public static bool Applies(int c) { return c == FarObjClasses.CFood || c == FarObjClasses.CDish || c == FarObjClasses.CTrash; }
        // The EA callback of each applied class [verified decompiled, FO-8]: PreparedFood arms ForceSpoil (its
        // FoodSpoilageAlarmHandler is never armed), ServingContainerSingle / Group arm ServingContainer.AddDirtyCallback,
        // TrashPile its two age steps, LitterPile StartStinkEffect. Any other callback of the class ends the park.
        public static bool Callback(int c, string m)
        {
            return c == FarObjClasses.CFood ? m == "ForceSpoil"
                : c == FarObjClasses.CDish ? m == "AddDirtyCallback"
                : c == FarObjClasses.CTrash && (m == "AlarmCallbackFreshToOld" || m == "AlarmCallbackOldToAncient" || m == "StartStinkEffect");
        }

        // The named class of an object, by its type chain (a subclass is its named base). The callback's
        // Method.DeclaringType does not say it: for a method ts3fixes swapped (Patch) that is the hook class (docs/576 §1),
        // and spoilbroadcast swaps PreparedFood.ForceSpoil (Scan85.cs), so by that name no food row was ever a skip row.
        public static int TypeClass(Type t)
        {
            for (; t != null; t = t.BaseType) { int c = FarObjClasses.ClassOf(t.Name); if (c != FarObjClasses.None) return c; }
            return FarObjClasses.None;
        }
        // The apply class of a timer row whose callback m runs on its owner, an object of this type; None = not skipped.
        public static int RowClass(Type owner, string m) { int c = TypeClass(owner); return Callback(c, m) ? c : FarObjClasses.None; }

        // Counters 4870-4879 (FarObj.cs): rows parked as skippable, lots applied, callbacks replayed, timers re-armed to the
        // model's due, bracket removals, fallbacks (§9.3), model / EA disagreements (must be 0), overdue rows left to EA
        // (no host), lots applied by the save flush, rows a reader refused (not skippable).
        public static int Rows, Lots, Replayed, Rearmed, Removed, Fallback, Diff, Left, AtFlush, Refused;
        public static readonly int[] ByClass = new int[FarObjClasses.kClasses];  // FO-8: callbacks replayed per class (counters 4722-4724)

        // The model row advanced to `to`; returns its next due (FarObjClasses.NoDue = none). The fires go to FarObjClasses.Cap.
        public static long Step(int c, object row, int tune, ulong lot, long to)
        {
            switch (c)
            {
                case FarObjClasses.CFood: { FarObjClasses.FoodRow f = (FarObjClasses.FoodRow)row; FarObjClasses.EvalFood(f, tune, lot, to); return f.Due; }
                case FarObjClasses.CDish: { FarObjClasses.DishRow d = (FarObjClasses.DishRow)row; FarObjClasses.EvalDish(d, lot, to); return d.Due; }
                case FarObjClasses.CTrash: { FarObjClasses.TrashRow t = (FarObjClasses.TrashRow)row; FarObjClasses.EvalTrash(t, tune, lot, to); return t.Due; }
            }
            throw new ArgumentException("no apply step for class " + c);
        }

        static readonly List<long> sTick = new List<long>(), sCap = new List<long>();
        static readonly List<int> sRow = new List<int>(), sOrder = new List<int>();
        static readonly List<ulong> sBefore = new List<ulong>(), sAfter = new List<ulong>();

        // Promote of one lot (FarObjModel.Unpark). r.Cls[i] > 0 marks a skipped row; one that is not overdue needs nothing
        // (EA fires it on its tick). False = fallback: the remaining rows are left to EA, which fires each once.
        public static bool Run(ulong lot, FarObjModel.Rec r, long now, bool flush)
        {
            if (sIn) { for (int i = 0; i < r.Rows; i++) if (r.Cls[i] > 0 && r.Due[i] < now) Left++; return false; }  // a promote from inside a callback: EA fires those rows
            sIn = true;
            try { return RunOne(lot, r, now, flush); } finally { sIn = false; }
        }
        static bool sIn;
        static bool RunOne(ulong lot, FarObjModel.Rec r, long now, bool flush)
        {
            IAlarmHost host = Host == null ? null : Host(lot);
            sTick.Clear(); sRow.Clear();
            int n = r.Rows;
            long[] next = new long[n];
            for (int i = 0; i < n; i++)
            {
                next[i] = FarObjClasses.NoDue;
                if (r.Cls[i] == 0 || r.Due[i] >= now) continue;  // EA fires when due < now
                if (r.Cls[i] == FarObjClasses.CFire) { FarObjFire.Promote(r.Row[i], now); continue; }  // FO-11: Leave, EA fires the check once
                if (host == null) { Left++; continue; }
                sCap.Clear(); FarObjClasses.Cap = sCap;
                try { next[i] = Step(r.Cls[i], r.Row[i], r.Tune[i], lot, now); } finally { FarObjClasses.Cap = null; }
                if (sCap.Count == 0) { Diff++; continue; }  // overdue in EA, no fire in the model: EA fires it late
                foreach (long t in sCap) { sTick.Add(t); sRow.Add(i); }
            }
            if (sTick.Count == 0) return host != null;
            Lots++;
            if (flush) AtFlush++;
            return Replay(host, lot, r.Obj, r.H, r.Cls, next);
        }

        // The ordered materialisation over the recorded fires in sTick / sRow. Re-arm bracket (§9.2 step 4): the handles a
        // call adds for its owner are kept until that row's next call (removed first), so the last call's are what remain
        // (and a fallback leaves every chain armed). Rows not yet started keep their own timer until their first fire.
        static bool Replay(IAlarmHost host, ulong lot, ulong[] obj, ulong[] h, int[] cls, long[] next)
        {
            int n = obj.Length;
            sOrder.Clear();
            for (int k = 0; k < sTick.Count; k++) sOrder.Add(k);
            sOrder.Sort(delegate(int a, int b)
            {
                int c = sTick[a].CompareTo(sTick[b]);
                if (c == 0) c = obj[sRow[a]].CompareTo(obj[sRow[b]]);
                if (c == 0) c = h[sRow[a]].CompareTo(h[sRow[b]]);
                return c;
            });
            int[] state = new int[n];  // 0 not started, 1 running, -1 handle gone
            List<ulong>[] pend = new List<ulong>[n];
            foreach (int k in sOrder)
            {
                int i = sRow[k];
                if (state[i] < 0) continue;
                if (state[i] == 0)
                {
                    if (!host.Take(i, h[i])) { state[i] = -1; Diff++; continue; }
                    state[i] = 1; pend[i] = new List<ulong>();
                }
                else { foreach (ulong x in pend[i]) { host.Remove(x); Removed++; } pend[i].Clear(); }
                sBefore.Clear(); host.Owned(obj[i], sBefore);
                if (!host.Call(i)) { Fallback++; return false; }
                Replayed++; ByClass[cls[i]]++;
                if (!sNoTrace) FarObjModel.TraceAdd(sTick[k], lot, obj[i], (ulong)(uint)(cls[i] << 4 | 15));  // kind 15 = applied
                sAfter.Clear(); host.Owned(obj[i], sAfter);
                foreach (ulong x in sAfter) if (!sBefore.Contains(x)) pend[i].Add(x);
            }
            for (int i = 0; i < n; i++)
            {
                if (state[i] != 1) continue;
                if (next[i] == FarObjClasses.NoDue) { if (pend[i].Count != 0) Diff++; continue; }  // EA re-armed a chain the model ended: EA's stays
                if (pend[i].Count == 1 && host.Retime(pend[i][0], next[i])) Rearmed++; else Diff++;
            }
            return true;
        }

        // D12 and the in-game check (FarApplyCheck): a manager of one-shots whose callback re-arms itself at Now + Period
        // until its owner has fired Max times (Extra more helper timers per call), throwing on call ThrowAt.
        public sealed class FakeHost : IAlarmHost
        {
            public readonly List<ulong> H = new List<ulong>(), O = new List<ulong>(), Log = new List<ulong>();
            public readonly List<long> Due = new List<long>();
            public readonly Dictionary<ulong, int> Fired = new Dictionary<ulong, int>();
            readonly Dictionary<int, ulong> mRowObj = new Dictionary<int, ulong>();
            public long Now, Period = 60;
            public int Max = 1000, Extra, Calls, ThrowAt = -1;
            ulong mNext = 1000;
            public ulong Add(ulong obj, long due) { ulong x = mNext++; H.Add(x); O.Add(obj); Due.Add(due); return x; }
            public int Count(ulong obj) { int c = 0; foreach (ulong o in O) if (o == obj) c++; return c; }
            public long DueOf(ulong handle) { int i = H.IndexOf(handle); return i < 0 ? -1 : Due[i]; }
            public void Owned(ulong obj, List<ulong> into) { for (int i = 0; i < H.Count; i++) if (O[i] == obj) into.Add(H[i]); }
            public bool Take(int row, ulong handle) { int i = H.IndexOf(handle); if (i < 0) return false; mRowObj[row] = O[i]; Remove(handle); return true; }
            public void Remove(ulong handle) { int i = H.IndexOf(handle); if (i >= 0) { H.RemoveAt(i); O.RemoveAt(i); Due.RemoveAt(i); } }
            public bool Retime(ulong handle, long due) { int i = H.IndexOf(handle); if (i < 0) return false; Due[i] = due; return true; }
            public bool Call(int row) { return Fire(mRowObj[row]); }
            // the stepped run calls this on the due tick; the replay calls it at promote (Now = the promote tick)
            public bool Fire(ulong obj)
            {
                if (++Calls == ThrowAt) return false;
                int f; Fired.TryGetValue(obj, out f); Fired[obj] = ++f;
                Log.Add(obj);
                if (f < Max) Add(obj, Now + Period);
                for (int e = 0; e < Extra; e++) Add(obj, Now + Period + 1 + e);
                return true;
            }
            // EA's Simulate for this fake: every one-shot with due < to fires on tick due + 1, in due order
            public void Step(long to)
            {
                while (true)
                {
                    int j = -1;
                    for (int i = 0; i < H.Count; i++) if (Due[i] < to && (j < 0 || Due[i] < Due[j])) j = i;
                    if (j < 0) return;
                    ulong o = O[j]; Now = Due[j] + 1; Remove(H[j]); Fire(o);
                }
            }
        }

        // D12 (docs/350 §13.2) with the stepped bracket: a self re-arming callback replayed 5 times leaves exactly one timer
        // of its owner, at the stepped run's due; a helper timer per call is bracketed away. Empty = ok.
        // It runs Replay on fakes, so the live counters, per-class tallies and the trace are put back after it: the
        // harness gates farobjApplyDiff on the live counter, and D12's own expected diff failed farstack4-1205j there.
        public static string D12()
        {
            int[] keep = { Replayed, Rearmed, Removed, Fallback, Diff };
            int[] keepCls = (int[])ByClass.Clone();
            sNoTrace = true;
            try { return D12Run(); }
            finally
            {
                Replayed = keep[0]; Rearmed = keep[1]; Removed = keep[2]; Fallback = keep[3]; Diff = keep[4];
                Array.Copy(keepCls, ByClass, ByClass.Length);
                sNoTrace = false;
            }
        }
        static bool sNoTrace;   // D12 runs: Replay adds no trace entry
        static string D12Run()
        {
            const ulong o = 7;
            const long due0 = 1000, per = 100;
            FakeHost step = new FakeHost(); step.Period = per; step.Max = 6;
            step.Add(o, due0);
            step.Step(due0 + 5 * per + 1);  // fires on 1001, 1101, .., 1401: 5 calls, next due 1501
            FakeHost rep = new FakeHost(); rep.Period = per; rep.Max = 6; rep.Extra = 1; rep.Now = due0 + 5 * per + 1;
            ulong h0 = rep.Add(o, due0);
            sTick.Clear(); sRow.Clear();
            for (int k = 0; k < 5; k++) { sTick.Add(due0 + 1 + k * per); sRow.Add(0); }
            int diff = Diff;
            bool ok = Replay(rep, 1, new ulong[] { o }, new ulong[] { h0 }, new int[] { FarObjClasses.CFood }, new long[] { step.Due[0] });
            List<ulong> mine = new List<ulong>(); rep.Owned(o, mine);
            if (!ok || step.Count(o) != 1 || step.Fired[o] != 5) return "stepped run: " + step.Count(o) + " timers, " + step.Fired[o] + " calls";
            // Extra = 1: the last call's helper stays with its re-arm, as EA's last real fire would have left it
            if (rep.Fired[o] != 5 || mine.Count != 2 || Diff != diff + 1) return "replay: " + rep.Fired[o] + " calls, " + mine.Count + " timers, diff " + (Diff - diff);
            rep = new FakeHost(); rep.Period = per; rep.Max = 6; rep.Now = due0 + 5 * per + 1;
            h0 = rep.Add(o, due0);
            ok = Replay(rep, 1, new ulong[] { o }, new ulong[] { h0 }, new int[] { FarObjClasses.CFood }, new long[] { step.Due[0] });
            mine.Clear(); rep.Owned(o, mine);
            if (!ok || mine.Count != 1 || rep.DueOf(mine[0]) != step.Due[0] || rep.Fired[o] != 5) return "D12: " + mine.Count + " timers, due " + (mine.Count == 1 ? rep.DueOf(mine[0]) : -1) + " (stepped " + step.Due[0] + ")";
            return "";
        }

        public static void Reset() { Rows = Lots = Replayed = Rearmed = Removed = Fallback = Diff = Left = AtFlush = Refused = 0; Array.Clear(ByClass, 0, ByClass.Length); sTick.Clear(); sRow.Clear(); sIn = false; FarObjFire.Reset(); }
    }
}
