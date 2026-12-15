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
    // With a source (DT-2 replay mode, docs/921 §8.4) the machine gets a record's calls and answers instead (Pump).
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
        public delegate string Source();         // replay mode: the next record line (a farrec line without "farrec "), null at the end

        public static bool Num(string x)
        {
            int i = x.Length > 0 && x[0] == '-' ? 1 : 0;
            if (i >= x.Length) return false;
            for (; i < x.Length; i++) if (x[i] < '0' || x[i] > '9') return false;
            return true;
        }

        // Cfg fields from "name=value" tokens t[from..]; answers the count of names this model's Cfg does not have.
        public static int SetCfg(FM.Cfg c, string[] t, int from)
        {
            int unknown = 0;
            for (int i = from; i < t.Length; i++)
            {
                int eq = t[i].IndexOf('=');
                FieldInfo f = eq > 0 ? typeof(FM.Cfg).GetField(t[i].Substring(0, eq), BindingFlags.Public | BindingFlags.Instance) : null;
                string v = eq > 0 ? t[i].Substring(eq + 1) : "";
                if (f == null || !Num(v)) { unknown++; continue; }
                if (f.FieldType == typeof(int)) f.SetValue(c, int.Parse(v));
                else if (f.FieldType == typeof(bool)) f.SetValue(c, v == "1");
                else if (f.FieldType == typeof(ulong)) f.SetValue(c, ulong.Parse(v));
                else if (f.FieldType == typeof(long)) f.SetValue(c, long.Parse(v));
                else unknown++;
            }
            return unknown;
        }

        static string HeadLine(FM.Cfg c) { return "H " + kFormat + " " + FM.kModelVersion + CfgText(c); }

        // DT-2 replay mode (docs/921 §8.4): run 2 gets run 1's recorded calls and input answers, not the live pass and EA's
        // answers. Answers queue per key (Sim id, kind, arguments) in recorded order. A call is applied once the next call's line
        // is read, so every answer it asks is queued (a B line follows its answers, every other call precedes them). An answer
        // the record lacks stops the replay of that Sim (Stopped; its later calls are skipped) and gets the fail-closed default.
        public sealed class Rep : FM.IInputs
        {
            static readonly Dictionary<string, int> kArity = new Dictionary<string, int>
            {
                { "B", 7 }, { "P", 4 }, { "L", 4 }, { "G", 2 }, { "Q", 3 }, { "D", 3 }, { "A", 2 }, { "F", 3 }, { "R", 1 }, { "E", 7 }, { "X", 4 }, { "S", 2 },
                { "ax", 4 }, { "aw", 4 }, { "as", 9 }, { "an", 5 }, { "av", 6 }, { "at", 6 }, { "ap", 5 }, { "ao", 6 },
            };
            readonly Source mSrc;
            readonly Dictionary<string, Queue<string[]>> mA = new Dictionary<string, Queue<string[]>>();
            public readonly Dictionary<ulong, bool> Stopped = new Dictionary<ulong, bool>();
            internal string[] Next, After;  // the call to apply next and the one after it (read ahead)
            ulong mCur;
            public int Calls, Answers, Missing, Skipped, Bad;
            public bool Stale;
            public bool Done { get { return Next == null; } }
            public Rep(Source src) { mSrc = src; }

            static bool Valid(string[] t)
            {
                if (t[0] == "C") return t.Length >= 2 && Num(t[1]);
                int n;
                if (!kArity.TryGetValue(t[0] == "a" && t.Length > 2 ? "a" + t[2] : t[0], out n) || t.Length != n) return false;
                for (int i = 1; i < t.Length; i++) if ((i != 2 || t[0] != "a") && !Num(t[i])) return false;
                return true;
            }

            // The next call line, its answers queued; null at the end, at R or a next H (the session ends), or at a malformed line.
            internal string[] ReadCall()
            {
                for (string l = mSrc(); l != null; l = mSrc())
                {
                    string[] t = l.Split(' ');
                    if (t[0] == "H" || t[0] == "R") return null;
                    if (!Valid(t)) { Bad++; return null; }
                    if (t[0] == "E") continue;
                    if (t[0] != "a") return t;
                    int k = t.Length - (t[2] == "s" ? 5 : 1);
                    string key = string.Join(" ", t, 1, k - 1);
                    string[] v = new string[t.Length - k];
                    Array.Copy(t, k, v, 0, v.Length);
                    Queue<string[]> q;
                    if (!mA.TryGetValue(key, out q)) mA[key] = q = new Queue<string[]>();
                    q.Enqueue(v);
                }
                return null;
            }

            string[] Get(string key, ulong sim)
            {
                Queue<string[]> q;
                if (mA.TryGetValue(key, out q))
                {
                    string[] v = q.Dequeue();
                    if (q.Count == 0) mA.Remove(key);
                    Answers++;
                    return v;
                }
                Missing++;
                Stopped[sim] = true;
                return null;
            }

            public int Excl(ulong id) { string[] a = Get(id + " x", id); return a != null ? int.Parse(a[0]) : FM.XUnknownScope; }
            public int WakeMin(ulong id) { mCur = id; string[] a = Get(id + " w", id); return a != null ? int.Parse(a[0]) : 360; }
            public bool Shift(ulong id, int day, out int s, out int e, out ulong place, out bool school)
            {
                string[] a = Get(id + " s " + day, id);
                if (a == null) { s = e = 0; place = 0; school = false; return false; }
                s = int.Parse(a[1]); e = int.Parse(a[2]); place = ulong.Parse(a[3]); school = a[4] == "1";
                return a[0] == "1";
            }
            public int VenueCount(int day) { string[] a = Get(mCur + " n " + day, mCur); return a != null ? int.Parse(a[0]) : 0; }
            public ulong Venue(int day, int index) { string[] a = Get(mCur + " v " + day + " " + index, mCur); return a != null ? ulong.Parse(a[0]) : 0; }
            public int TravelMin(ulong from, ulong to) { string[] a = Get(mCur + " t " + from + " " + to, mCur); return a != null ? int.Parse(a[0]) : 20; }
            public int VisitPermille(ulong id, int day) { string[] a = Get(id + " p " + day, id); return a != null ? int.Parse(a[0]) : 0; }
            public bool VisitOk(ulong id, int day, int minute) { string[] a = Get(id + " o " + day + " " + minute, id); return a != null && a[0] == "1"; }
        }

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
            readonly FM.Cfg mLive;  // the caller's Cfg; in replay mode the machine has its own (the record's), so the caller's changes miss it
            Rep mRep;               // replay mode, else null
            bool mPump, mRepFirst = true;
            public readonly string ReplayState;  // replay mode asked: "on", or why the machine runs live

            // sink: farrec lines (farsimrecord); hours: fartrace lines (farsimtrace). Either one alone works.
            public RecMachine(FM.Cfg c, FM.IInputs inp, Sink sink, Sink hours) : this(c, inp, sink, hours, null) { }

            // src (farsimreplay, DT-2 docs/921 §8.4): replay mode when the record's H line is the one this build writes for the
            // record's Cfg (format, model version, every Cfg field); then nothing is recorded. Otherwise live (fail closed).
            public RecMachine(FM.Cfg c, FM.IInputs inp, Sink sink, Sink hours, Source src)
            {
                In = inp;
                mLive = c;
                mSink = sink;
                mHourSink = hours;
                if (src != null)
                {
                    string h = src();
                    string[] t = h != null ? h.Split(' ') : null;
                    FM.Cfg rc = new FM.Cfg();
                    if (t != null && t.Length >= 3 && t[0] == "H" && SetCfg(rc, t, 3) == 0 && h == HeadLine(rc)) { mRep = new Rep(src); c = rc; mSink = null; ReplayState = "on"; }
                    else ReplayState = h == null ? "no record" : "record of another format, model or Cfg";
                }
                if (hours != null) mHours = new HourHash(c);
                FM.IInputs i = mRep != null ? mRep : inp;
                M = new FM.Machine(c, On ? new RecIn(i, this) : i);
                if (mRep != null) { mRep.Next = mRep.ReadCall(); mRep.After = mRep.Next != null ? mRep.ReadCall() : null; }
                if (!On) return;
                M.Trace = new List<FM.TraceLine>();
                Put(HeadLine(c));
            }

            public bool On { get { return mSink != null || mHours != null; } }
            public Rep Replay { get { return mRep; } }
            public bool Replaying { get { return mRep != null; } }
            bool Skip { get { return mRep != null && !mPump; } }  // replay mode: a live call changes nothing

            static bool Timed(string[] t) { return t[0].Length == 1 && "BPLXSDAFC".IndexOf(t[0][0]) >= 0; }
            static ulong SimOf(string[] t)
            {
                switch (t[0]) { case "B": case "P": case "L": case "X": return ulong.Parse(t[2]); case "G": case "Q": return ulong.Parse(t[1]); default: return 0; }
            }

            // Replay mode: the recorded calls up to now through this machine's own methods (lines, hour hash and closes as in run 1),
            // a call without a tick with the one before it. Ends at the record's end, R, a malformed line, or when the first call
            // is over a sim day older than now (a record of another start: Stale).
            public void Pump(long now)
            {
                Rep r = mRep;
                if (r == null) return;
                mPump = true;
                try
                {
                    while (r.Next != null)
                    {
                        string[] t = r.Next;
                        long tick = Timed(t) ? long.Parse(t[1]) : -1;
                        if (tick > now) break;
                        if (mRepFirst && tick >= 0) { mRepFirst = false; if (tick + M.C.TicksPerDay < now) { r.Stale = true; r.Next = null; break; } }
                        r.Next = r.After;
                        r.After = r.Next != null ? r.ReadCall() : null;
                        ulong id = SimOf(t);
                        if (id != 0 && r.Stopped.ContainsKey(id)) { r.Skipped++; continue; }
                        Apply(t);
                        r.Calls++;
                    }
                }
                catch (FormatException) { r.Bad++; r.Next = null; }
                catch (OverflowException) { r.Bad++; r.Next = null; }
                finally { mPump = false; }
            }

            void Apply(string[] t)
            {
                switch (t[0])
                {
                    case "B": { int f = int.Parse(t[5]); Boundary(ulong.Parse(t[2]), long.Parse(t[1]), int.Parse(t[3]), int.Parse(t[4]), (f & 1) != 0, (f & 2) != 0, (f & 4) != 0, ulong.Parse(t[6])); break; }
                    case "P": { FM.Rec x = M.Find(ulong.Parse(t[2])); if (x != null) x.Home = ulong.Parse(t[3]); PlanChanged(ulong.Parse(t[2]), long.Parse(t[1])); break; }
                    case "L": GoLiveDone(ulong.Parse(t[2]), long.Parse(t[1]), t[3] == "1"); break;
                    case "G": Gone(ulong.Parse(t[1])); break;
                    case "Q": PlanOf(ulong.Parse(t[1]), int.Parse(t[2])); break;
                    case "D": Drain(long.Parse(t[1]), int.Parse(t[2])); break;
                    case "A": Audit(long.Parse(t[1])); break;
                    case "F": PromoteAll(long.Parse(t[1]), int.Parse(t[2])); break;
                    case "C": mRep.Missing += SetCfg(M.C, t, 2); Reconfigure(long.Parse(t[1])); break;
                    case "X": Forced(ulong.Parse(t[2]), long.Parse(t[1]), int.Parse(t[3])); break;
                    case "S": StandDown(long.Parse(t[1])); break;
                }
            }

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

            public FM.Cfg C { get { return mLive; } }
            public long[] N { get { return M.N; } }
            public string FlapFirst { get { return M.FlapFirst; } }  // diagnostic, see FM.FlapFirst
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
                if (Skip) return new List<FM.Block>();  // replay mode: a live read must not build or cache a plan
                if (On) Put("Q " + id + " " + day);
                List<FM.Block> p = M.PlanOf(id, day);
                Done();
                return p;
            }

            public void Boundary(ulong id, long now, int excl, int dCm, bool parked, bool trigger, bool safe, ulong home)
            {
                if (Skip) return;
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
                if (Skip) return;
                if (On) { FM.Rec r = M.Find(id); Put("P " + now + " " + id + " " + (r != null ? r.Home : 0)); }
                M.PlanChanged(id, now);
                Done(now);
            }

            public void GoLiveDone(ulong id, long now, bool ok) { if (Skip) return; if (On) Put("L " + now + " " + id + " " + (ok ? 1 : 0)); M.GoLiveDone(id, now, ok); Done(now); }
            // format 2: FS-8 / FS-9 callers (EA push, flush, no safe point, scope; stand-down)
            public void Forced(ulong id, long now, int why) { if (Skip) return; if (On) Put("X " + now + " " + id + " " + why); M.Forced(id, now, why); Done(now); }
            public void StandDown(long now) { StandDown(now, "caller"); }
            public void StandDown(long now, string reason) { if (Skip) return; if (On) Put("S " + now); M.StandDown(now, reason); Done(now); }  // the reason is log text only: not in the record
            public void Gone(ulong id) { if (Skip) return; if (On) Put("G " + id); M.Gone(id); Done(); }

            // written as the Gone of each record the pass did not see, not as the whole seen list
            public void EndPass(List<ulong> seen)
            {
                if (Skip) return;
                if (On) for (int i = M.Count - 1; i >= 0; i--) if (seen.BinarySearch(M.At(i).Id) < 0) Put("G " + M.At(i).Id);
                M.EndPass(seen);
                Done();
            }

            public int Drain(long now, int budget) { if (Skip) return 0; if (On) Put("D " + now + " " + budget); int n = M.Drain(now, budget); Done(now); return n; }
            public void Audit(long now) { if (Skip) return; if (On) Put("A " + now); M.Audit(now); Done(now); }
            public void PromoteAll(long now, int why) { if (Skip) return; if (On) Put("F " + now + " " + why); M.PromoteAll(now, why); Done(now); }
            // every Cfg change of the shadow is followed by this call, so the line carries the whole Cfg
            public void Reconfigure(long now) { if (Skip) return; if (On) Put("C " + now + CfgText(M.C)); M.Reconfigure(now); Done(now); }
            public void Reset() { M.Reset(); Done(); if (On) Put("R"); }
            // FS-6 / FS-7 (farsimt3) read StoodDown; Forced and StandDown are recorded above (format 2, DT-2).
            public bool StoodDown { get { return M.StoodDown; } set { M.StoodDown = value; } }  // shortcut: FS-14's NRaas stand-down set is not recorded; record it if a replay needs NRaas sessions
        }
    }
}
