using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // Recorded inputs of the far-Sim machine (DT-1 of docs/340, format docs/920). Pure like FarSimModel.cs: no game types, so
    // the offline replay (tools/selftest/farreplay) compiles this file and drives it with synthetic inputs.
    // RecMachine stands in for FarSimModel.Machine (same members the shadow uses). With a sink it writes one "farrec" line
    // per machine call, per input answer the machine asked and per trace line of the run; without one it only forwards.
    public static class FarSimRecord
    {
        public const int kFormat = 1;  // version of the farrec lines and of the trace hash (docs/900 Q13 TraceFormat)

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
            Sink mSink;

            public RecMachine(FM.Cfg c, FM.IInputs inp, Sink sink)
            {
                In = inp;
                mSink = sink;
                M = new FM.Machine(c, sink != null ? (FM.IInputs)new RecIn(inp, this) : inp);
                if (sink == null) return;
                M.Trace = new List<FM.TraceLine>();
                Put("H " + kFormat + " " + FM.kModelVersion + CfgText(c));
            }

            public bool On { get { return mSink != null; } }

            internal void Put(string line)
            {
                if (mSink != null && !mSink("farrec " + line)) { mSink = null; M.Trace = null; }
            }

            // The trace lines of the call just made (E), then the list is emptied: nothing accumulates in game.
            void Done()
            {
                List<FM.TraceLine> t = M.Trace;
                if (mSink == null || t == null) return;
                for (int i = 0; i < t.Count; i++) Put("E " + t[i].Tick + " " + t[i].Id + " " + t[i].Ti + " " + t[i].From + " " + t[i].To + " " + t[i].Why);
                t.Clear();
            }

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
                Done();
            }

            // the caller may have set the record's Home before this call (I9 home change): it is in the line
            public void PlanChanged(ulong id, long now)
            {
                if (On) { FM.Rec r = M.Find(id); Put("P " + now + " " + id + " " + (r != null ? r.Home : 0)); }
                M.PlanChanged(id, now);
                Done();
            }

            public void GoLiveDone(ulong id, long now, bool ok) { if (On) Put("L " + now + " " + id + " " + (ok ? 1 : 0)); M.GoLiveDone(id, now, ok); Done(); }
            public void Gone(ulong id) { if (On) Put("G " + id); M.Gone(id); Done(); }

            // written as the Gone of each record the pass did not see, not as the whole seen list
            public void EndPass(List<ulong> seen)
            {
                if (On) for (int i = M.Count - 1; i >= 0; i--) if (seen.BinarySearch(M.At(i).Id) < 0) Put("G " + M.At(i).Id);
                M.EndPass(seen);
                Done();
            }

            public int Drain(long now, int budget) { if (On) Put("D " + now + " " + budget); int n = M.Drain(now, budget); Done(); return n; }
            public void Audit(long now) { if (On) Put("A " + now); M.Audit(now); Done(); }
            public void PromoteAll(long now, int why) { if (On) Put("F " + now + " " + why); M.PromoteAll(now, why); Done(); }
            // every Cfg change of the shadow is followed by this call, so the line carries the whole Cfg
            public void Reconfigure(long now) { if (On) Put("C " + now + CfgText(M.C)); M.Reconfigure(now); Done(); }
            public void Reset() { M.Reset(); Done(); if (On) Put("R"); }
            // FS-6 / FS-7 (farsimt3) calls on the shadow's machine. shortcut: format 1 has no record kind for them, so a
            // recording made with farsimt3 on does not replay; add kinds (and kFormat 2) when DT-1 replays FS-6/7 sessions.
            public bool StoodDown { get { return M.StoodDown; } }
            public void StandDown(long now) { M.StandDown(now); Done(); }
            public void Forced(ulong id, long now, int why) { M.Forced(id, now, why); Done(); }
        }
    }
}
