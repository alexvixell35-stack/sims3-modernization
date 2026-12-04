using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // Recorded inputs of the far-Sim machine (DT-1 of docs/340, format docs/921). Pure like FarSimModel.cs: no game types, so
    // the offline replay (tools/selftest/farreplay) compiles this file and drives it with synthetic inputs.
    // RecMachine stands in for FarSimModel.Machine (same members the shadow uses). With a sink it writes one "farrec" line
    // per machine call, per input answer the machine asked and per trace line of the run; without one it only forwards.
    // With an hour sink (DT-2, [Diag] FarTrace of docs/345 §13.1) it writes one "fartrace" line per closed sim hour.
    public static class FarSimRecord
    {
        public const int kFormat = 2;  // version of the farrec lines and of the trace hash (docs/900 Q13 TraceFormat); 2 adds X and S

        // DT-2 (docs/921 §8): per sim hour of the lines' nominal ticks, the trace hash of docs/345 §13.1 and the hash of every
        // input the machine got so far (farrec lines but E, from H on). A trace line comes at most one sim day after its tick
        // (catch-up bound, docs/345 §7.3: an older due time is evaluated at now), so an hour closes at the first timed call at or
        // after its end + one day, and every hour from the first call on gets a line, also an empty one.
        public sealed class HourHash
        {
            readonly long mTph, mTpd;
            readonly Dictionary<long, List<FM.TraceLine>> mOpen = new Dictionary<long, List<FM.TraceLine>>();
            long mNext = -1;   // the next hour to close; -1 until the first timed call
            public ulong In;   // input hash so far
            public int Late;   // lines for an hour already closed (the bound broken): counted in every later line, not hashed

            public HourHash(FM.Cfg c) { mTph = c.Ticks(60); mTpd = c.TicksPerDay; }

            // 8 characters per mix, then the length: the same text gives the same hash on any runtime
            public void Input(string s)
            {
                ulong v = 0;
                for (int i = 0; i < s.Length; i++) { v = v << 8 | (byte)s[i]; if ((i & 7) == 7) { In = FM.M(In ^ v); v = 0; } }
                In = FM.M(FM.M(In ^ v) ^ (ulong)s.Length);
            }

            public void Add(FM.TraceLine l)
            {
                long h = l.Tick / mTph;
                if (h < mNext) { Late++; return; }
                List<FM.TraceLine> q;
                if (!mOpen.TryGetValue(h, out q)) mOpen[h] = q = new List<FM.TraceLine>();
                q.Add(l);
            }

            // The line of the oldest hour that can close at now, or null. The first call sets the first hour (now's, or an
            // earlier one a line already has).
            public string Next(long now)
            {
                if (mNext < 0) { mNext = now / mTph; foreach (long h in mOpen.Keys) if (h < mNext) mNext = h; }
                if ((mNext + 1) * mTph + mTpd > now) return null;
                List<FM.TraceLine> q;
                int n = 0;
                ulong tr = 0;
                if (mOpen.TryGetValue(mNext, out q)) { n = q.Count; tr = FM.TraceHash(q); mOpen.Remove(mNext); }
                return "fartrace hour=" + mNext++ + " lines=" + n + " trace=" + tr.ToString("x16") + " inputs=" + In.ToString("x16") + " late=" + Late;
            }
        }

        public delegate bool Sink(string line);  // false = not written (no ts3native text channel): recording stops

        // Every public Cfg field as " name=value", by name: a field a later model adds is written with no change here.
        public static string CfgText(FM.Cfg c)
        {
            FieldInfo[] f = typeof(FM.Cfg).GetFields(BindingFlags.Public | BindingFlags.Instance);
            string[] names = new string[f.Length];
            for (int i = 0; i < f.Length; i++) names[i] = f[i].Name;
            Array.Sort(names, f, StringComparer.Ordinal);
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < f.Length; i++)
            {
                object v = f[i].GetValue(c);
                b.Append(' ').Append(f[i].Name).Append('=').Append(v is bool ? ((bool)v ? "1" : "0") : v.ToString());
            }
            return b.ToString();
        }

        // The answers the machine got, keyed by the Sim that asked. BuildPlan asks WakeMin(id) first, so the plan-wide
        // questions (venue count, venue, travel time) that follow belong to that Sim.
        sealed class RecIn : FM.IInputs
        {
            readonly FM.IInputs mIn;
            readonly RecMachine mM;
            ulong mCur;
            public RecIn(FM.IInputs inp, RecMachine m) { mIn = inp; mM = m; }
            public int Excl(ulong id) { int v = mIn.Excl(id); if (mM.On) mM.Put("a " + id + " x " + v); return v; }
            public int WakeMin(ulong id) { mCur = id; int v = mIn.WakeMin(id); if (mM.On) mM.Put("a " + id + " w " + v); return v; }
            public bool Shift(ulong id, int day, out int s, out int e, out ulong place, out bool school)
            {
                bool h = mIn.Shift(id, day, out s, out e, out place, out school);
                if (mM.On) mM.Put("a " + id + " s " + day + " " + (h ? 1 : 0) + " " + s + " " + e + " " + place + " " + (school ? 1 : 0));
                return h;
            }
            public int VenueCount(int day) { int v = mIn.VenueCount(day); if (mM.On) mM.Put("a " + mCur + " n " + day + " " + v); return v; }
            public ulong Venue(int day, int index) { ulong v = mIn.Venue(day, index); if (mM.On) mM.Put("a " + mCur + " v " + day + " " + index + " " + v); return v; }
            public int TravelMin(ulong from, ulong to) { int v = mIn.TravelMin(from, to); if (mM.On) mM.Put("a " + mCur + " t " + from + " " + to + " " + v); return v; }
            public int VisitPermille(ulong id, int day) { int v = mIn.VisitPermille(id, day); if (mM.On) mM.Put("a " + id + " p " + day + " " + v); return v; }
            public bool VisitOk(ulong id, int day, int minute) { bool v = mIn.VisitOk(id, day, minute); if (mM.On) mM.Put("a " + id + " o " + day + " " + minute + " " + (v ? 1 : 0)); return v; }
        }

        public sealed class RecMachine
        {
            public readonly FM.Machine M;
            public readonly FM.IInputs In;  // the caller's own inputs: a read outside the machine is not a machine input
            Sink mSink, mHourSink;
            HourHash mHours;

            // sink: farrec lines (farsimrecord); hours: fartrace lines (farsimtrace). Either one alone works.
            public RecMachine(FM.Cfg c, FM.IInputs inp, Sink sink, Sink hours)
            {
                In = inp;
                mSink = sink;
                mHourSink = hours;
                if (hours != null) mHours = new HourHash(c);
                M = new FM.Machine(c, On ? (FM.IInputs)new RecIn(inp, this) : inp);
                if (!On) return;
                M.Trace = new List<FM.TraceLine>();
                Put("H " + kFormat + " " + FM.kModelVersion + CfgText(c));
            }

            public bool On { get { return mSink != null || mHours != null; } }

            // an input: into the hour sink's input hash and to the farrec sink
            internal void Put(string line)
            {
                if (mHours != null) mHours.Input(line);
                Write(line);
            }

            void Write(string line)
            {
                if (mSink != null && !mSink("farrec " + line)) { mSink = null; if (!On) M.Trace = null; }
            }

            // The trace lines of the call just made (E, and into their hour), then the list is emptied: nothing accumulates in
            // game. A timed call (now >= 0) then closes the hours that ended a day before now.
            void Done(long now)
            {
                List<FM.TraceLine> t = M.Trace;
                if (t == null || !On) return;  // off: the list is the caller's (a replay keeps its lines)
                for (int i = 0; i < t.Count; i++)
                {
                    if (mHours != null) mHours.Add(t[i]);
                    if (mSink != null) Write("E " + t[i].Tick + " " + t[i].Id + " " + t[i].Ti + " " + t[i].From + " " + t[i].To + " " + t[i].Why);
                }
                t.Clear();
                string l;
                while (now >= 0 && mHours != null && (l = mHours.Next(now)) != null)
                    if (!mHourSink(l)) { mHours = null; if (!On) M.Trace = null; }
            }
            void Done() { Done(-1); }

            public FM.Cfg C { get { return M.C; } }
            public long[] N { get { return M.N; } }
            public long[] ExclN { get { return M.ExclN; } }
            public long[] ByState { get { return M.ByState; } }
            public int Count { get { return M.Count; } }
            public FM.Rec At(int i) { return M.At(i); }
            public FM.Rec Find(ulong id) { return M.Find(id); }
            public FM.DropSink OnDrop { get { return M.OnDrop; } set { M.OnDrop = value; } }
            public void Sizes() { M.Sizes(); }

            // Q: builds and caches plans, so it changes which questions later calls ask
            public List<FM.Block> PlanOf(ulong id, int day)
            {
                if (On) Put("Q " + id + " " + day);
                List<FM.Block> p = M.PlanOf(id, day);
                Done();
                return p;
            }

            public void Boundary(ulong id, long now, int excl, int dCm, bool parked, bool trigger, bool safe, ulong home)
            {
                bool had = On && M.Find(id) != null;
                M.Boundary(id, now, excl, dCm, parked, trigger, safe, home);
                // no record before and none after: the call asked nothing and changed nothing, so it is not written
                if (On && (had || M.Find(id) != null))
                    Put("B " + now + " " + id + " " + excl + " " + dCm + " " + ((parked ? 1 : 0) | (trigger ? 2 : 0) | (safe ? 4 : 0)) + " " + home);
                Done(now);
            }

            // the caller may have set the record's Home before this call (I9 home change): it is in the line
            public void PlanChanged(ulong id, long now)
            {
                if (On) { FM.Rec r = M.Find(id); Put("P " + now + " " + id + " " + (r != null ? r.Home : 0)); }
                M.PlanChanged(id, now);
                Done(now);
            }

            public void GoLiveDone(ulong id, long now, bool ok) { if (On) Put("L " + now + " " + id + " " + (ok ? 1 : 0)); M.GoLiveDone(id, now, ok); Done(now); }
            // format 2: FS-8 / FS-9 callers (EA push, flush, no safe point, scope; stand-down)
            public void Forced(ulong id, long now, int why) { if (On) Put("X " + now + " " + id + " " + why); M.Forced(id, now, why); Done(now); }
            public void StandDown(long now) { if (On) Put("S " + now); M.StandDown(now); Done(now); }
            public void Gone(ulong id) { if (On) Put("G " + id); M.Gone(id); Done(); }

            // written as the Gone of each record the pass did not see, not as the whole seen list
            public void EndPass(List<ulong> seen)
            {
                if (On) for (int i = M.Count - 1; i >= 0; i--) if (seen.BinarySearch(M.At(i).Id) < 0) Put("G " + M.At(i).Id);
                M.EndPass(seen);
                Done();
            }

            public int Drain(long now, int budget) { if (On) Put("D " + now + " " + budget); int n = M.Drain(now, budget); Done(now); return n; }
            public void Audit(long now) { if (On) Put("A " + now); M.Audit(now); Done(now); }
            public void PromoteAll(long now, int why) { if (On) Put("F " + now + " " + why); M.PromoteAll(now, why); Done(now); }
            // every Cfg change of the shadow is followed by this call, so the line carries the whole Cfg
            public void Reconfigure(long now) { if (On) Put("C " + now + CfgText(M.C)); M.Reconfigure(now); Done(now); }
            public void Reset() { M.Reset(); Done(); if (On) Put("R"); }
        }
    }
}
