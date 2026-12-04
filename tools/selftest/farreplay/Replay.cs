using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Ts3Fixes;
using FM = Ts3Fixes.FarSimModel;
using FR = Ts3Fixes.FarSimRecord;

// DT-1 (docs/340 §6, format docs/921): offline replay of the far-Sim machine from recorded inputs. Reads the farrec lines
// FarSimRecord writes (ts3native.log of a run with farsimrecord on), replays each session twice in recorded order and then
// in shuffled Sim order, and prints per-Sim and total trace hashes. Exit 1 when the runs differ; with the same model
// version also when run 1 differs from the game's own trace or an answer is missing or left over. --self-check: synthetic
// records from FarSimRecord itself, plus a mutant whose answers depend on evaluation order, which the shuffled run must catch.
static class FarReplay
{
    sealed class Session
    {
        public int No, Fmt = -1, Mv = -1, Answers, Bad;
        public string[] Head;
        public readonly List<string[]> Calls = new List<string[]>();
        public readonly Dictionary<string, List<string[]>> Ans = new Dictionary<string, List<string[]>>();
        public readonly List<FM.TraceLine> Game = new List<FM.TraceLine>();
    }

    sealed class RunOut
    {
        public string Name;
        public ulong Hash;
        public int Lines, Missing, Leftover, Errors;
        public readonly Dictionary<ulong, ulong> PerSim = new Dictionary<ulong, ulong>();
        public readonly Dictionary<ulong, int> PerSimN = new Dictionary<ulong, int>();
    }

    static long L(string s) { return long.Parse(s); }
    static ulong U(string s) { return ulong.Parse(s); }
    static int I(string s) { return int.Parse(s); }

    // Token count per line kind ("a" lines by "a" + answer kind). C and H carry a variable list of Cfg fields.
    static readonly Dictionary<string, int> kArity = new Dictionary<string, int>
    {
        { "B", 7 }, { "P", 4 }, { "L", 4 }, { "G", 2 }, { "Q", 3 }, { "D", 3 }, { "A", 2 }, { "F", 3 }, { "R", 1 }, { "E", 7 }, { "X", 4 }, { "S", 2 },
        { "ax", 4 }, { "aw", 4 }, { "as", 9 }, { "an", 5 }, { "av", 6 }, { "at", 6 }, { "ap", 5 }, { "ao", 6 },
    };
    static int AnsFields(string kind) { return kind == "s" ? 5 : 1; }

    static List<Session> Parse(IEnumerable<string> lines, out int orphans)
    {
        List<Session> all = new List<Session>();
        Session s = null;
        orphans = 0;
        foreach (string raw in lines)
        {
            int at = raw.IndexOf("farrec ", StringComparison.Ordinal);
            if (at < 0) continue;
            string[] t = raw.Substring(at + 7).Trim().Split(' ');
            if (t[0] == "H")
            {
                s = new Session(); s.No = all.Count + 1; s.Head = t; all.Add(s);
                if (t.Length < 3 || !FR.Num(t[1]) || !FR.Num(t[2])) s.Bad++; else { s.Fmt = I(t[1]); s.Mv = I(t[2]); }
                continue;
            }
            if (s == null) { orphans++; continue; }
            string kind = t[0] == "a" && t.Length > 2 ? "a" + t[2] : t[0];
            int n;
            bool ok = t[0] == "C" ? t.Length >= 2 && FR.Num(t[1]) : kArity.TryGetValue(kind, out n) && t.Length == n;
            for (int i = 1; ok && i < t.Length && t[0] != "C"; i++) if (i != 2 || t[0] != "a") ok = FR.Num(t[i]);
            if (!ok) { s.Bad++; continue; }
            if (t[0] == "a")
            {
                int k = t.Length - AnsFields(t[2]);
                string key = string.Join(" ", t, 1, k - 1);
                string[] v = new string[t.Length - k];
                Array.Copy(t, k, v, 0, v.Length);
                List<string[]> q;
                if (!s.Ans.TryGetValue(key, out q)) s.Ans[key] = q = new List<string[]>();
                q.Add(v);
                s.Answers++;
            }
            else if (t[0] == "E")
            {
                FM.TraceLine l = new FM.TraceLine();
                l.Tick = L(t[1]); l.Id = U(t[2]); l.Ti = uint.Parse(t[3]); l.From = I(t[4]); l.To = I(t[5]); l.Why = I(t[6]);
                s.Game.Add(l);
            }
            else
            {
                s.Calls.Add(t);
                if (t[0] == "R") s = null;  // lines after a reset and before the next header belong to no session
            }
        }
        return all;
    }

    // The recorded answers, handed out per key (Sim id, kind, arguments) in recorded order. A Sim asks its questions in
    // the same order whatever order the Sims are evaluated in, so a shuffled run gets the same answers.
    sealed class Ans : FM.IInputs
    {
        readonly Dictionary<string, List<string[]>> mA;
        readonly Dictionary<string, int> mAt = new Dictionary<string, int>();
        readonly bool mMutant;
        ulong mCur;
        int mOrder;
        public int Missing;
        public Ans(Dictionary<string, List<string[]>> a, bool mutant) { mA = a; mMutant = mutant; }
        string[] Get(string key)
        {
            List<string[]> q;
            int i;
            mAt.TryGetValue(key, out i);
            if (!mA.TryGetValue(key, out q) || i >= q.Count) { Missing++; return null; }
            mAt[key] = i + 1;
            return q[i];
        }
        public int Leftover()
        {
            int n = 0;
            foreach (KeyValuePair<string, List<string[]>> e in mA) { int i; mAt.TryGetValue(e.Key, out i); n += e.Value.Count - i; }
            return n;
        }
        public int Excl(ulong id) { string[] a = Get(id + " x"); return a != null ? I(a[0]) : FM.XUnknownScope; }
        public int WakeMin(ulong id)
        {
            mCur = id;
            string[] a = Get(id + " w");
            int w = a != null ? I(a[0]) : 360;
            if (mMutant) w += (mOrder++ & 1) * 45;  // the mutant: an answer that depends on the evaluation order
            return w;
        }
        public bool Shift(ulong id, int day, out int s, out int e, out ulong place, out bool school)
        {
            string[] a = Get(id + " s " + day);
            if (a == null) { s = e = 0; place = 0; school = false; return false; }
            s = I(a[1]); e = I(a[2]); place = U(a[3]); school = a[4] == "1";
            return a[0] == "1";
        }
        public int VenueCount(int day) { string[] a = Get(mCur + " n " + day); return a != null ? I(a[0]) : 0; }
        public ulong Venue(int day, int index) { string[] a = Get(mCur + " v " + day + " " + index); return a != null ? U(a[0]) : 0; }
        public int TravelMin(ulong from, ulong to) { string[] a = Get(mCur + " t " + from + " " + to); return a != null ? I(a[0]) : 20; }
        public int VisitPermille(ulong id, int day) { string[] a = Get(id + " p " + day); return a != null ? I(a[0]) : 0; }
        public bool VisitOk(ulong id, int day, int minute) { string[] a = Get(id + " o " + day + " " + minute); return a != null && a[0] == "1"; }
    }

    // Sim of a per-Sim call, 0 for a call on the whole machine (drain, audit, Cfg, promote-all, reset).
    static ulong SimOf(string[] t)
    {
        switch (t[0]) { case "B": case "P": case "L": case "X": return U(t[2]); case "G": case "Q": return U(t[1]); default: return 0; }
    }

    static void Apply(FM.Machine m, Ans inp, string[] t)
    {
        switch (t[0])
        {
            case "B": { int f = I(t[5]); m.Boundary(U(t[2]), L(t[1]), I(t[3]), I(t[4]), (f & 1) != 0, (f & 2) != 0, (f & 4) != 0, U(t[6])); break; }
            case "P": { FM.Rec r = m.Find(U(t[2])); if (r != null) r.Home = U(t[3]); m.PlanChanged(U(t[2]), L(t[1])); break; }
            case "L": m.GoLiveDone(U(t[2]), L(t[1]), t[3] == "1"); break;
            case "G": m.Gone(U(t[1])); break;
            case "Q": m.PlanOf(U(t[1]), I(t[2])); break;
            case "D": m.Drain(L(t[1]), I(t[2])); break;
            case "A": m.Audit(L(t[1])); break;
            case "F": m.PromoteAll(L(t[1]), I(t[2])); break;
            case "C": inp.Missing += FR.SetCfg(m.C, t, 2); m.Reconfigure(L(t[1])); break;
            case "R": m.Reset(); break;
            case "X": m.Forced(U(t[2]), L(t[1]), I(t[3])); break;  // format 2
            case "S": m.StandDown(L(t[1])); break;
        }
    }

    // Per-Sim calls between two whole-machine calls touch only their own record, so their order across Sims is free; each
    // Sim keeps its own order. The Sims of each such batch are permuted by a seeded shuffle.
    static List<string[]> Shuffled(List<string[]> calls, ulong seed)
    {
        List<string[]> o = new List<string[]>(calls.Count);
        List<ulong> ids = new List<ulong>();
        Dictionary<ulong, List<string[]>> by = new Dictionary<ulong, List<string[]>>();
        ulong batch = 0;
        for (int i = 0; i <= calls.Count; i++)
        {
            ulong id = i < calls.Count ? SimOf(calls[i]) : 0;
            if (id != 0)
            {
                List<string[]> l;
                if (!by.TryGetValue(id, out l)) { by[id] = l = new List<string[]>(); ids.Add(id); }
                l.Add(calls[i]);
                continue;
            }
            batch++;
            for (int k = ids.Count - 1; k > 0; k--)
            {
                int j = (int)FM.Range(FM.M(seed ^ FM.M(batch) ^ (ulong)k), (uint)(k + 1));
                ulong x = ids[k]; ids[k] = ids[j]; ids[j] = x;
            }
            foreach (ulong x in ids) o.AddRange(by[x]);
            ids.Clear(); by.Clear();
            if (i < calls.Count) o.Add(calls[i]);
        }
        return o;
    }

    static RunOut Hashes(string name, List<FM.TraceLine> lines)
    {
        RunOut r = new RunOut();
        r.Name = name;
        r.Lines = lines.Count;
        r.Hash = FM.TraceHash(lines);  // sorts by (tick, id, ti): each Sim's lines below are in its own order
        foreach (FM.TraceLine l in lines)
        {
            ulong h; int n;
            r.PerSim.TryGetValue(l.Id, out h); r.PerSim[l.Id] = FM.HashLine(h, l);
            r.PerSimN.TryGetValue(l.Id, out n); r.PerSimN[l.Id] = n + 1;
        }
        return r;
    }

    static RunOut Run(Session s, string name, bool shuffle, ulong seed, bool mutant)
    {
        FM.Cfg c = new FM.Cfg();
        Ans inp = new Ans(s.Ans, mutant);
        inp.Missing += FR.SetCfg(c, s.Head, 3);
        FM.Machine m = new FM.Machine(c, inp);
        m.Trace = new List<FM.TraceLine>();
        int errors = 0;
        foreach (string[] t in shuffle ? Shuffled(s.Calls, seed) : s.Calls)
        {
            try { Apply(m, inp, t); }
            catch (OverflowException) { errors++; }
        }
        RunOut r = Hashes(name, m.Trace);
        r.Missing = inp.Missing; r.Leftover = inp.Leftover(); r.Errors = errors;
        return r;
    }

    static string X(ulong h) { return h.ToString("x16"); }

    // Runs 1 and 2 in recorded order, 3 .. n shuffled with seeds seed, seed + 1, ...; true = pass.
    static bool Verify(Session s, int n, ulong seed, bool mutant, bool print, out List<RunOut> runs)
    {
        runs = new List<RunOut>();
        bool same = s.Mv == FM.kModelVersion;
        if (s.Fmt < 1 || s.Fmt > FR.kFormat)  // format 1 is format 2 without X and S
        {
            if (print) Console.WriteLine("farreplay: session " + s.No + ": format " + s.Fmt + ", this tool reads format " + FR.kFormat + ": not replayed");
            return false;
        }
        for (int i = 0; i < n; i++)
            runs.Add(i < 2 ? Run(s, "run " + (i + 1) + " recorded order", false, 0, mutant)
                : Run(s, "run " + (i + 1) + " shuffle " + (seed + (ulong)(i - 2)), true, seed + (ulong)(i - 2), mutant));
        RunOut game = Hashes("game trace", new List<FM.TraceLine>(s.Game));
        bool ok = s.Bad == 0 && (!same || game.Hash == runs[0].Hash);
        foreach (RunOut r in runs) if (r.Hash != runs[0].Hash || r.Errors > 0 || (same && (r.Missing > 0 || r.Leftover > 0))) ok = false;
        if (!print) return ok;
        Console.WriteLine("farreplay: session " + s.No + ": format " + s.Fmt + ", records model v" + s.Mv + ", this model v" + FM.kModelVersion + ", "
            + s.Calls.Count + " calls, " + s.Answers + " answers, " + s.Game.Count + " game trace lines, " + s.Bad + " bad lines");
        List<ulong> ids = new List<ulong>(runs[0].PerSim.Keys);
        ids.Sort();
        foreach (ulong id in ids) Console.WriteLine("  sim " + id + ": " + runs[0].PerSimN[id] + " lines, hash " + X(runs[0].PerSim[id]));
        foreach (RunOut r in runs)
            Console.WriteLine("  " + r.Name + ": hash " + X(r.Hash) + ", " + r.Lines + " lines, missing " + r.Missing + ", leftover " + r.Leftover + ", errors " + r.Errors);
        Console.WriteLine("  game trace: hash " + X(game.Hash) + ", " + game.Lines + " lines: "
            + (!same ? "not compared (records v" + s.Mv + ", model v" + FM.kModelVersion + ")" : game.Hash == runs[0].Hash ? "equal to run 1" : "DIFFERS from run 1"));
        int shown = 0;
        List<RunOut> others = new List<RunOut>(runs);
        if (same) others.Add(game);
        foreach (RunOut r in others)
        {
            List<ulong> all = new List<ulong>(runs[0].PerSim.Keys);
            foreach (ulong id in r.PerSim.Keys) if (!runs[0].PerSim.ContainsKey(id)) all.Add(id);
            all.Sort();
            foreach (ulong id in all)
            {
                ulong a, b;
                runs[0].PerSim.TryGetValue(id, out a); r.PerSim.TryGetValue(id, out b);
                if (a != b && shown++ < 10) Console.WriteLine("  differs: " + r.Name + " sim " + id + ": " + X(b) + " against run 1 " + X(a));
            }
        }
        Console.WriteLine("farreplay: session " + s.No + " " + (ok ? "PASS" : "FAIL"));
        return ok;
    }

    static IEnumerable<string> ReadLines(string path)
    {
        // the game may still hold the log open for writing
        using (StreamReader r = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
            for (string l = r.ReadLine(); l != null; l = r.ReadLine()) yield return l;
    }

    static IEnumerable<string> RecLines(string path) { foreach (string l in ReadLines(path)) if (!l.StartsWith("#", StringComparison.Ordinal)) yield return "farrec " + l; }

    static int Main(string[] args)
    {
        string path = null;
        int n = 3;
        ulong seed = 1;
        if (Array.IndexOf(args, "--self-check") >= 0) return SelfCheck();
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--shuffle" && i + 1 < args.Length) seed = ulong.Parse(args[++i]);
                else if (args[i] == "--runs" && i + 1 < args.Length) n = int.Parse(args[++i]);
                else if (path == null && !args[i].StartsWith("--", StringComparison.Ordinal)) path = args[i];
                else throw new FormatException();
            }
            if (path == null || n < 2) throw new FormatException();
        }
        catch (Exception)
        {
            Console.WriteLine("usage: farreplay <ts3native.log with farrec lines> [--shuffle <seed>] [--runs N (2+, default 3)] | --self-check");
            return 2;
        }
        int orphans;
        List<Session> ss;
        // a .rec file (DT-2 record, ts3native/far/<key>.rec): farrec lines without the prefix, '#' lines are ts3native's own
        try { ss = Parse(path.EndsWith(".rec", StringComparison.OrdinalIgnoreCase) ? RecLines(path) : ReadLines(path), out orphans); }
        catch (Exception e) { Console.WriteLine("farreplay: cannot read " + path + ": " + e.Message); return 2; }
        if (ss.Count == 0) { Console.WriteLine("farreplay: no farrec session (H line) in the file, " + orphans + " farrec lines without one"); return 2; }
        bool ok = true;
        foreach (Session s in ss) { List<RunOut> r; if (!Verify(s, n, seed, false, true, out r)) ok = false; }
        Console.WriteLine("farreplay: " + (ok ? "PASS" : "FAIL") + ", " + ss.Count + " session(s), " + orphans + " farrec lines outside a session");
        return ok ? 0 : 1;
    }

    // ---- self-check over synthetic records ----

    static int sFail;
    static void Ok(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    const long kTpd = 54000;

    // Inputs of a synthetic world. The venue answers change as the run goes (the shadow's venue list is read again every
    // sim hour), so a replay that gave a Sim another Sim's answer would show in the shuffled run.
    sealed class SynthIn : FM.IInputs
    {
        public long Now, FlipAt = -1;
        int mCalls;
        public int Excl(ulong id) { if (FlipAt >= 0 && Now >= FlipAt && id % 11 == 4) return FM.XService; return id % 11 == 3 && Now / kTpd == 2 ? FM.XPregnant : id % 13 == 0 ? FM.XService : 0; }
        public int WakeMin(ulong id) { return id % 7 == 0 ? 840 : 300 + (int)(id % 4) * 30; }
        public bool Shift(ulong id, int day, out int s, out int e, out ulong place, out bool school)
        {
            school = id % 5 == 1; place = 9000 + id % 3; s = school ? 540 : 480 + (int)(id % 3) * 60; e = school ? 900 : s + 480;
            return id % 5 <= 2 && day % 7 < 5;
        }
        public int VenueCount(int day) { return 4 + mCalls++ / 50 % 3; }
        public ulong Venue(int day, int i) { return 7000 + (ulong)i + (ulong)(mCalls++ / 40 % 5); }
        public int TravelMin(ulong a, ulong b) { return 20 + (int)((a ^ b) % 25); }
        public int VisitPermille(ulong id, int day) { return id % 3 == 0 ? 300 : 0; }
        public bool VisitOk(ulong id, int day, int minute) { return (id + (ulong)day) % 4 != 0; }
    }

    // Near for one hour at midday on day 2 + id % 4 (a camera visit); Sims with id % 10 == 0 are never far.
    static int Dist(ulong id, long t) { long d = t / kTpd, m = t % kTpd; return id % 10 == 0 || (d == 2 + (long)(id % 4) && m >= 27000 && m < 29250) ? 5000 : 60000; }

    // Six sim days of the shadow's frame, through the recorder: Cfg switches on the first frames and again on day 3, a
    // drain every pass, a boundary pass in id order with go-lives finished at once, one home move (I9), one Sim that leaves
    // (pass end) and one dropped by the gone poll, an audit, the hourly plan reads, a reset. Answers the trace hash kept with
    // the recorder off (0 when it records).
    static ulong Synth(FR.Sink sink) { return Synth(sink, null, -1); }

    // hours: the DT-2 fartrace sink; flipAt >= 0: from that tick one Sim's exclusion answer changes (an input that differs)
    static ulong Synth(FR.Sink sink, FR.Sink hours, long flipAt)
    {
        SynthIn inp = new SynthIn();
        inp.FlipAt = flipAt;
        FM.Cfg c = new FM.Cfg();
        c.WorldSeed = 0x2f7a5c19e04b8d63UL;
        FR.RecMachine m = new FR.RecMachine(c, inp, sink, hours);
        if (!m.On) m.M.Trace = new List<FM.TraceLine>();
        List<ulong> ids = new List<ulong>(), seen = new List<ulong>();
        for (int i = 0; i < 60; i++) ids.Add(1000003UL + (ulong)i * 7919);
        ulong leaves = ids[17], polled = ids[23];
        long step = c.Ticks(5), move = 2 * kTpd + c.Ticks(600);
        for (long now = 0; now <= 6 * kTpd; now += step)
        {
            inp.Now = now;
            if (now == step) { c.Work = c.Venue = c.Visit = true; m.Reconfigure(now); }
            if (Hit(now, step, 3 * kTpd)) { c.VenueGoPct = 60; c.Visit = false; m.Reconfigure(now); }
            if (Hit(now, step, 5 * kTpd)) m.Gone(polled);
            m.Drain(now, c.DueBudget);
            seen.Clear();
            foreach (ulong id in ids)
            {
                if (id == leaves && now >= 4 * kTpd) continue;
                seen.Add(id);
                ulong home = 5000 + id % 50 + (id % 17 == 5 && now >= move ? 1UL : 0UL);
                FM.Rec r = m.Find(id);
                if (r != null && Hit(now, step, move) && id % 17 == 5 && r.State >= FM.FarHome && r.State <= FM.VisitProposed) { r.Home = home; m.PlanChanged(id, now); }
                m.Boundary(id, now, inp.Excl(id), Dist(id, now), id % 9 == 4, false, true, home);
                r = m.Find(id);
                if (r != null && r.State == FM.PendingLive) m.GoLiveDone(id, now, (id & 1) == 0);
            }
            m.EndPass(seen);
            m.Audit(now);
            for (int i = m.Count - 1; i >= 0; i--) if (m.At(i).State == FM.PendingLive) m.GoLiveDone(m.At(i).Id, now, true);
            if (now % c.Ticks(60) < step) for (int i = 0; i < m.Count; i++) if (m.At(i).State >= FM.FarHome && m.At(i).State <= FM.VisitProposed) m.PlanOf(m.At(i).Id, (int)(now / kTpd));
        }
        ulong h = m.On ? 0 : FM.TraceHash(m.M.Trace);
        m.Reset();
        return h;
    }

    // the pass that reaches tick t (passes are 187 ticks apart, so most ticks are never a pass's own)
    static bool Hit(long now, long step, long t) { return now >= t && now - step < t; }

    static int SelfCheck()
    {
        List<string> log = new List<string>();
        log.Add("ts3fixes: farsim: shadow on (synthetic)");
        log.Add("ts3fixes: farrec G 42");  // before any header: not part of a session
        int longest = 0, tries = 0;
        Synth(delegate(string l) { log.Add("ts3fixes: " + l); if (l.Length > longest) longest = l.Length; return true; });
        ulong offHash = Synth(delegate(string l) { tries++; return false; });
        int orphans;
        List<Session> ss = Parse(log, out orphans);
        Ok(ss.Count == 1 && orphans == 1, "one session and one line outside it: " + ss.Count + " " + orphans);
        Ok(longest <= 470, "every farrec line fits DiagLine's 470 characters (longest " + longest + ")");
        Ok(tries == 1, "a sink that fails stops the recording after its first line (" + tries + " tries)");
        if (ss.Count != 1) { Console.WriteLine("farreplay self-check: FAIL"); return 1; }
        Session s = ss[0];
        bool[] to = new bool[FM.kStates];
        foreach (FM.TraceLine l in s.Game) to[l.To] = true;
        Ok(s.Bad == 0 && s.Calls.Count > 5000 && s.Answers > 1000 && s.Game.Count > 500,
            "synthetic records: " + s.Calls.Count + " calls, " + s.Answers + " answers, " + s.Game.Count + " trace lines, " + s.Bad + " bad");
        Ok(to[FM.FarSleep] && to[FM.FarWork] && to[FM.FarSchool] && to[FM.FarVenue] && to[FM.VisitProposed] && to[FM.PendingLive] && to[FM.Excluded],
            "the synthetic trace reaches sleep, work, school, venue, visit, go-live and excluded");
        Ok(!SameOrder(s.Calls, Shuffled(s.Calls, 1)), "the shuffled run evaluates Sims in another order");

        List<RunOut> runs;
        Ok(Verify(s, 3, 1, false, false, out runs), "3 runs equal, equal to the game trace, no answer missing or left over");
        Ok(runs[0].Hash == Hashes("g", new List<FM.TraceLine>(s.Game)).Hash && runs[0].Hash == offHash,
            "replay hash = recorded trace hash = hash with the recorder off: " + X(runs[0].Hash) + " " + X(offHash));
        foreach (RunOut r in runs) Ok(r.Missing == 0 && r.Leftover == 0 && r.Hash == runs[0].Hash, r.Name + ": " + X(r.Hash) + " missing " + r.Missing + " leftover " + r.Leftover);
        HourCheck(s);
        ReplayCheck();

        List<RunOut> mut;
        bool mutOk = Verify(s, 3, 1, true, false, out mut);
        Ok(!mutOk && mut[0].Hash == mut[1].Hash && mut[2].Hash != mut[0].Hash,
            "order-dependent mutant: runs 1 and 2 agree, the shuffled run differs, verdict FAIL (" + X(mut[0].Hash) + " " + X(mut[1].Hash) + " " + X(mut[2].Hash) + ")");

        s.Mv = FM.kModelVersion + 1;
        List<RunOut> other;
        Ok(Verify(s, 3, 1, false, false, out other) && other[2].Hash == runs[0].Hash, "records of another model version: runs compared, game trace not");
        s.Mv = FM.kModelVersion;
        s.Game.RemoveAt(s.Game.Count / 2);
        Ok(!Verify(s, 3, 1, false, false, out other), "a lost game trace line fails the game comparison");
        s.Fmt = FR.kFormat + 1;
        Ok(!Verify(s, 3, 1, false, false, out other), "another record format is not replayed");

        Console.WriteLine("farreplay self-check: " + s.Calls.Count + " calls, " + runs[0].Lines + " trace lines, hash " + X(runs[0].Hash) + ", mutant caught by the shuffled run: "
            + (mut[2].Hash != mut[0].Hash ? "yes" : "no") + "; " + (sFail == 0 ? "PASS" : sFail + " FAIL"));
        return sFail == 0 ? 0 : 1;
    }

    // DT-2 (docs/921 §8): the fartrace hour lines of the synthetic run against the recorded trace of the same run.
    static string Fld(string line, string key)
    {
        foreach (string t in line.Split(' ')) if (t.StartsWith(key + "=", StringComparison.Ordinal)) return t.Substring(key.Length + 1);
        return null;
    }

    static void HourCheck(Session s)
    {
        const long tph = kTpd / 24;
        List<string> a = new List<string>(), b = new List<string>(), f = new List<string>();
        Synth(null, delegate(string l) { a.Add(l); return true; }, -1);                                      // hours only
        Synth(delegate(string l) { return true; }, delegate(string l) { b.Add(l); return true; }, -1);     // with the recorder
        long flip = 3 * kTpd + 10 * tph;
        Synth(null, delegate(string l) { f.Add(l); return true; }, flip);                                   // one input differs from flip on
        Ok(a.Count >= 100 && string.Join("|", a.ToArray()) == string.Join("|", b.ToArray()), "fartrace: " + a.Count + " hour lines, the same with and without the recorder");

        Dictionary<long, List<FM.TraceLine>> by = new Dictionary<long, List<FM.TraceLine>>();
        foreach (FM.TraceLine l in s.Game) { List<FM.TraceLine> q; if (!by.TryGetValue(l.Tick / tph, out q)) by[l.Tick / tph] = q = new List<FM.TraceLine>(); q.Add(l); }
        int bad = 0, n = 0, longest = 0;
        long first = a.Count > 0 ? long.Parse(Fld(a[0], "hour")) : -1;
        for (int i = 0; i < a.Count; i++)
        {
            long h = long.Parse(Fld(a[i], "hour"));
            List<FM.TraceLine> q;
            int cnt = by.TryGetValue(h, out q) ? q.Count : 0;
            ulong tr = q != null ? FM.TraceHash(new List<FM.TraceLine>(q)) : 0;
            if (h != first + i || Fld(a[i], "late") != "0" || int.Parse(Fld(a[i], "lines")) != cnt || Fld(a[i], "trace") != X(tr)) bad++;
            n += cnt;
            longest = Math.Max(longest, a[i].Length);
        }
        Ok(bad == 0 && first == 0 && n > 500 && longest <= 470, "fartrace: hours consecutive from 0, none late, each hour's count and hash = the recorded trace's (" + n + " lines, " + bad + " bad)");

        // an input that differs: equal lines up to the first difference, which is in inputs and comes at the first close after flip
        int d = 0;
        while (d < a.Count && d < f.Count && a[d] == f[d]) d++;
        bool inputsFirst = d < a.Count && d < f.Count && Fld(a[d], "inputs") != Fld(f[d], "inputs");
        long closeAt = (long.Parse(Fld(a[Math.Min(d, a.Count - 1)], "hour")) + 1) * tph + kTpd;
        int traceDiff = 0, rule = 0;
        for (int i = 0; i < Math.Min(a.Count, f.Count); i++)
        {
            if (Fld(a[i], "trace") != Fld(f[i], "trace")) traceDiff++;
            if (Fld(a[i], "inputs") == Fld(f[i], "inputs") && Fld(a[i], "trace") != Fld(f[i], "trace")) rule++;
        }
        Ok(inputsFirst && closeAt >= flip && closeAt - flip < 2 * tph && traceDiff > 0 && rule == 0,
            "fartrace: a changed input shows first in inputs at the first close after it (line " + d + "), " + traceDiff + " hours trace differ later, " + rule + " hours trace differ with equal inputs");
        Console.WriteLine("farreplay self-check: fartrace " + a.Count + " hour lines, " + n + " trace lines in them, " + bad + " bad; changed input first seen at hour line " + d
            + " (inputs " + (inputsFirst ? "differ" : "EQUAL") + "), " + traceDiff + " hours with another trace, " + rule + " with equal inputs");
    }

    // DT-2 replay mode (docs/921 §8.4): run 1 records (the .rec file's lines as ts3native serves them: farrec lines without the
    // prefix, E lines dropped); run 2 replays them through RecMachine on another live clock, with live calls in between that it
    // must ignore, and must write every hour line of run 1 (inputs and trace). Mutant: one answer dropped from the record. The
    // logs go to the exe's folder for run.ts, which runs fartrace-pair.ts on them.
    static List<string> Replayed(List<string> rec, long step, bool live, out FR.RecMachine m)
    {
        int at = 0;
        List<string> h = new List<string>();
        FM.Cfg c = new FM.Cfg();  // the caller's Cfg (seed 0): its changes must not reach the replay
        m = new FR.RecMachine(c, new SynthIn(), null, delegate(string l) { h.Add(l); return true; }, delegate { return at < rec.Count ? rec[at++] : null; });
        for (long now = 0; now <= 7 * kTpd; now += step)
        {
            if (live && m.Replaying)
            {
                m.Drain(now, 1); m.Boundary(1000003UL, now, 0, 100, false, true, true, 5); m.Gone(1007922UL);
                c.Work = !c.Work; m.Reconfigure(now); m.PlanOf(1000003UL, 0); m.PromoteAll(now, 1);
            }
            m.Pump(now);
        }
        return h;
    }

    static void WriteLog(string name, List<string> hours)
    {
        List<string> l = new List<string>();
        l.Add("ts3fixes: farsim: shadow on (docs/345), model v" + FM.kModelVersion + ", seed 2f7a5c19e04b8d63, work 1 venue 1 visit 1 drift 0, R_live 150 R_far 450 m, pass 5 min; synthetic");
        foreach (string x in hours) l.Add("ts3fixes: " + x);
        File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name), l.ToArray());
    }

    static void ReplayCheck()
    {
        const long tph = kTpd / 24;
        List<string> rec = new List<string>(), h1 = new List<string>();
        int longest = 0;
        Synth(delegate(string l) { longest = Math.Max(longest, l.Length); if (!l.StartsWith("farrec E ", StringComparison.Ordinal)) rec.Add(l.Substring(7)); return true; },
            delegate(string l) { h1.Add(l); return true; }, -1);
        FR.RecMachine m;
        List<string> h2 = Replayed(rec, 97, true, out m);
        FR.Rep r = m.Replay;
        Ok(longest - 7 + 9 <= 470, "every record line fits a \"far: rec \" DiagLine (longest " + (longest - 7 + 9) + ")");
        Ok(m.Replaying && r.Done && !r.Stale && r.Bad == 0 && r.Missing == 0 && r.Stopped.Count == 0 && r.Calls > 5000 && r.Answers > 1000,
            "replay: the whole record applied: " + r.Calls + " calls, " + r.Answers + " answers, missing " + r.Missing + ", bad " + r.Bad);
        Ok(h1.Count >= 100 && string.Join("|", h1.ToArray()) == string.Join("|", h2.ToArray()),
            "replay on another clock with live calls between: every hour line = run 1's (" + h2.Count + " of " + h1.Count + ")");
        List<string> h2b = Replayed(rec, kTpd * 7, false, out m);
        Ok(string.Join("|", h1.ToArray()) == string.Join("|", h2b.ToArray()), "replay in two pumps (day 0, day 7): the same hour lines");

        // mutant: one answer dropped from the record (an "a <id> x" answer in the middle): that Sim stops, the inputs differ
        // from the first close after it, and no hour with equal inputs has another trace
        List<string> mut = new List<string>(rec);
        int drop = mut.Count / 2;
        while (!mut[drop].StartsWith("a ", StringComparison.Ordinal) || mut[drop].Split(' ')[2] != "x") drop++;
        mut.RemoveAt(drop);
        List<string> h3 = Replayed(mut, 97, false, out m);
        int same = 0, rule = 0;
        while (same < h1.Count && same < h3.Count && h1[same] == h3[same]) same++;
        for (int i = 0; i < Math.Min(h1.Count, h3.Count); i++)
            if (Fld(h1[i], "inputs") == Fld(h3[i], "inputs") && Fld(h1[i], "trace") != Fld(h3[i], "trace")) rule++;
        Ok(m.Replay.Missing >= 1 && m.Replay.Stopped.Count >= 1 && m.Replay.Skipped > 0 && same > 0 && same < h1.Count && same < h3.Count
            && Fld(h1[same], "inputs") != Fld(h3[same], "inputs") && rule == 0,
            "mutant (one answer dropped): missing " + m.Replay.Missing + ", Sims stopped " + m.Replay.Stopped.Count + ", calls skipped " + m.Replay.Skipped
            + ", hour lines equal up to " + same + " of " + h1.Count + ", then inputs differ, " + rule + " hours with equal inputs and another trace");

        // a record cut as ts3native cuts an incomplete one (before the first timed line in the hour of the last kept tick):
        // the replay ends there and its hour lines are the start of run 1's
        List<string> cut = new List<string>();
        long limit = 4 * kTpd + 5 * tph;
        foreach (string l in rec)
        {
            string[] t = l.Split(' ');
            if (t[0].Length == 1 && "BPLXSDAFC".IndexOf(t[0][0]) >= 0 && long.Parse(t[1]) >= limit) break;
            cut.Add(l);
        }
        List<string> h4 = Replayed(cut, 97, false, out m);
        bool prefix = h4.Count > 10 && h4.Count < h1.Count;
        for (int i = 0; prefix && i < h4.Count; i++) prefix = h4[i] == h1[i];
        Ok(prefix && m.Replay.Missing == 0 && m.Replay.Done, "a cut record replays the hours it covers: " + h4.Count + " hour lines, the start of run 1's");

        // fail closed: a record of another Cfg, no record, a record older than a sim day at the first pump
        List<string> other = new List<string>(rec);
        other[0] = "H 9" + other[0].Substring(3);  // another format
        Replayed(other, kTpd, false, out m);
        bool otherLive = !m.Replaying && m.ReplayState.StartsWith("record of another", StringComparison.Ordinal);
        Replayed(new List<string>(), kTpd, false, out m);
        Ok(otherLive && !m.Replaying && m.ReplayState == "no record", "a record of another Cfg or none: the machine runs live (" + m.ReplayState + ")");
        int at = 0;
        m = new FR.RecMachine(new FM.Cfg(), new SynthIn(), null, null, delegate { return at < rec.Count ? rec[at++] : null; });
        m.Pump(9 * kTpd);
        Ok(m.Replay.Stale && m.Replay.Calls == 0, "a record over a sim day older than the first pump is not replayed");

        WriteLog("farreplay-run1.log", h1);
        WriteLog("farreplay-run2.log", h2);
        WriteLog("farreplay-mutant.log", h3);
        Console.WriteLine("farreplay self-check: replay " + r.Calls + " calls, " + r.Answers + " answers, " + h2.Count + " hour lines equal; mutant equal up to hour line "
            + same + "; cut record " + h4.Count + " hour lines");
    }

    static bool SameOrder(List<string[]> a, List<string[]> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (!ReferenceEquals(a[i], b[i])) return false;
        return true;
    }
}
