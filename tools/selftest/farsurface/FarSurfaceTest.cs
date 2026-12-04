// Offline self-check of the far call surface core (mods/ts3fixes/src/FarSurfaceCore.cs, docs/900 §11 and §15.1).
// Compiled with FarSurfaceCore.cs and FarSimModel.cs by tools/selftest/farsurface/run.ts, which passes the golden
// vectors it read out of tools/selftest/farsim/FarSimTest.cs (Q20: they stay source literals there).
using System;
using System.Collections.Generic;
using Ts3Fixes;
using FM = Ts3Fixes.FarSimModel;
using FC = Ts3Fixes.FarSurfaceCore;

static class FarSurfaceTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    const ulong kWorld = 0x9c41d2e07b53a611UL, kId = 7215113988226514UL;

    // Live-style inputs: the same pure answers as FarSimTest's, but not marked as a recording. Loads counts every answer.
    class Live : FM.IInputs
    {
        public int Asked;
        public int Excl(ulong id) { Asked++; return 0; }
        public int WakeMin(ulong id) { Asked++; return id % 7 == 0 ? 840 : 300 + (int)(id % 4) * 30; }
        public bool Shift(ulong id, int day, out int s, out int e, out ulong place, out bool school)
        {
            Asked++;
            school = id % 5 == 1; place = 9000 + id % 3; s = school ? 540 : 480 + (int)(id % 3) * 60; e = school ? 900 : s + 480;
            return id % 5 <= 2 && day % 7 < 5;
        }
        public int VenueCount(int day) { Asked++; return 4; }
        public ulong Venue(int day, int i) { Asked++; return 7000 + (ulong)i; }
        public int TravelMin(ulong a, ulong b) { Asked++; return 20 + (int)((a ^ b) % 25); }
        public int VisitPermille(ulong id, int day) { Asked++; return id % 3 == 0 ? 300 : 0; }
        public bool VisitOk(ulong id, int day, int minute) { Asked++; return (id + (ulong)day) % 4 != 0; }
    }
    sealed class Recorded : Live, IFarRecordedInputs
    {
        public ulong Seed;
        public ulong RecordedSeed { get { return Seed; } }
    }

    static FM.Cfg Cfg()
    {
        FM.Cfg c = new FM.Cfg();
        c.WorldSeed = kWorld;
        c.Work = c.Venue = c.Visit = true;
        return c;
    }

    static FarSimSnap Snap(ulong id, ulong home, uint ep, uint rev, ulong seed)
    {
        FarSimSnap s = new FarSimSnap(); s.Id = id; s.Home = home; s.Ep = ep; s.Rev = rev; s.Seed = seed;
        return s;
    }

    // The messages a Mirror sent, and a model of ts3native's side of the key (far.cpp): it stamps its own tick and
    // lot / world generation at MOpen and refuses a row when they moved.
    sealed class Wire
    {
        public readonly List<int> Codes = new List<int>();
        public long Tick; public int LotGen, WorldGen;
        public bool Live = true, Deaf;
        long mTick; int mLot, mWorld; bool mValid; uint mIdLo;
        public readonly Dictionary<ulong, int> Rows = new Dictionary<ulong, int>();
        public bool Send(int code, uint v, int arg)
        {
            Codes.Add(code);
            if (Deaf) return false;
            if (code == FC.MBegin) { mValid = false; Rows.Clear(); return true; }
            if (code == FC.MOpen) { if (!Live) return false; mTick = Tick; mLot = LotGen; mWorld = WorldGen; mValid = true; return true; }
            if (code == FC.MIdLo) { mIdLo = v; return true; }
            if (code == FC.MRow)
            {
                if (!Current()) return false;
                Rows[(ulong)v << 32 | mIdLo] = arg;
                return true;
            }
            if (code == FC.MDrop) { mValid = false; return true; }
            return true;
        }
        public bool Current() { if (mValid && Live && mTick == Tick && mLot == LotGen && mWorld == WorldGen) return true; mValid = false; return false; }
        public int Read(ulong id) { int a; return Current() && Rows.TryGetValue(id, out a) ? a >> 4 : 0; }
    }

    static FC.Key Key(long tick, int lot, int world, int sw, ulong sel, ulong hh)
    {
        FC.Key k = new FC.Key(); k.Tick = tick; k.LotGen = lot; k.WorldGen = world; k.SwGen = sw; k.Sel = sel; k.Hh = hh;
        return k;
    }

    static int Main(string[] args)
    {
        if (args.Length != 4) { Console.WriteLine("FAIL usage: farsurface-test <M(0)> <seed> <draw> <hash example> (hex, from FarSimTest.cs)"); return 1; }
        ulong gM0 = Convert.ToUInt64(args[0], 16), gSeed = Convert.ToUInt64(args[1], 16), gDraw = Convert.ToUInt64(args[2], 16), gHash = Convert.ToUInt64(args[3], 16);

        // ---- golden vectors (Q20): what EvalSim is built from gives FarSimTest's literals ----
        Check(FM.kModelVersion >= 1, "model version " + FM.kModelVersion);
        Check(FM.M(0) == gM0, "golden M(0)");
        // FarSimTest's seed and draw literals are for version 1 (its FM.Seed(..., 1)): the functions are pinned, the version is an input
        ulong seed = FM.Seed(kWorld, kId, 1);
        Check(seed == gSeed, "golden seed vector: " + seed.ToString("x16"));
        Check(FM.Draw(seed, 0, 12, 0, 3) == gDraw, "golden draw vector");
        FM.TraceLine one = new FM.TraceLine(); one.Tick = 1834100; one.Id = kId; one.Ti = 40; one.From = 5; one.To = 2;
        Check(FM.HashLine(0, one) == gHash, "golden trace hash example");

        // EvalSim against the machine's own F(t): 60 Sims, 12 days, every 45 sim minutes, from one far episode each
        {
            Live inp = new Live();
            FM.Cfg cfg = Cfg();
            FM.Machine m = new FM.Machine(cfg, inp);
            cfg.FarDwellMin = 1;  // as FarSimTest's Far(): three boundary passes take a Sim to a far state
            int bad = 0, n = 0;
            for (int i = 0; i < 60; i++)
            {
                ulong id = kId + (ulong)i * 977;
                for (int p = 0; p < 3; p++) m.Boundary(id, 100 + m.C.Ticks(p), 0, 90000, false, false, true, 50 + (ulong)i);
                FM.Rec r = m.Find(id);
                if (r == null || r.State < FM.FarHome || r.State > FM.VisitProposed) { bad++; continue; }
                FarSimSnap snap = Snap(id, r.Home, r.Ep, r.Rev, kWorld);
                for (long t = 200; t < 12 * cfg.TicksPerDay; t += cfg.Ticks(45))
                {
                    int st; ulong pl; long nx; FarSimAnswer a;
                    m.F(r, t, out st, out pl, out nx);
                    n++;
                    if (FC.EvalSim(ref snap, kWorld, 0, t, inp, cfg, true, out a) != FC.EvOk || a.State != st || a.Place != pl || a.NextTick != nx) bad++;
                }
            }
            Check(bad == 0 && n > 20000, "EvalSim equals Machine.F for " + n + " (Sim, tick) pairs (" + bad + " differ)");
        }

        // ---- review change 6: seed 0 refused, records of another seed dropped ----
        {
            Recorded rec = new Recorded(); rec.Seed = kWorld;
            FM.Cfg cfg = Cfg();
            FarSimSnap snap = Snap(kId, 50, 1, 0, kWorld);
            FarSimAnswer a;
            Check(FC.EvalSim(ref snap, kWorld, 0, 1000, rec, cfg, false, out a) == FC.EvOk && a.NextTick > 1000, "recorded inputs, matching seed, off the sim thread: answered");
            int asked = rec.Asked;
            Check(FC.EvalSim(ref snap, 0, 0, 1000, rec, cfg, true, out a) == FC.EvSeedZero && a.State == 0 && a.Place == 0 && a.NextTick == 0, "seed 0 refused, answer zeroed");
            FarSimSnap zero = Snap(kId, 50, 1, 0, 0);
            Check(FC.EvalSim(ref zero, 0, 0, 1000, rec, cfg, true, out a) == FC.EvSeedZero, "seed 0 refused even when the record says 0 too");
            Check(FC.EvalSim(ref zero, kWorld, 0, 1000, rec, cfg, true, out a) == FC.EvOtherSeed, "a snapshot never stamped with a seed is dropped");
            FarSimSnap old = Snap(kId, 50, 1, 0, kWorld + 1);
            Check(FC.EvalSim(ref old, kWorld, 0, 1000, rec, cfg, true, out a) == FC.EvOtherSeed, "a snapshot of another seed is dropped");
            Recorded other = new Recorded(); other.Seed = kWorld ^ 1;
            Check(FC.EvalSim(ref snap, kWorld, 0, 1000, other, cfg, true, out a) == FC.EvOtherSeed && other.Asked == 0, "recorded inputs of another seed are dropped before they are asked");
            FM.Cfg cfg2 = Cfg(); cfg2.WorldSeed = 5;
            Check(FC.EvalSim(ref snap, kWorld, 0, 1000, rec, cfg2, true, out a) == FC.EvOtherSeed, "a Cfg of another seed is dropped");
            Check(rec.Asked == asked, "no refused call asked the inputs");
            // argument errors
            Check(FC.EvalSim(ref snap, kWorld, 0, 1000, null, cfg, true, out a) == FC.EvBadArg && FC.EvalSim(ref snap, kWorld, 0, 1000, rec, null, true, out a) == FC.EvBadArg, "null inputs or Cfg");
            Check(FC.EvalSim(ref snap, kWorld, 5, 4, rec, cfg, true, out a) == FC.EvBadArg && FC.EvalSim(ref snap, kWorld, -1, 4, rec, cfg, true, out a) == FC.EvBadArg, "reversed or negative ticks");
            FarSimSnap noId = Snap(0, 50, 1, 0, kWorld);
            Check(FC.EvalSim(ref noId, kWorld, 0, 1000, rec, cfg, true, out a) == FC.EvBadArg, "id 0");
        }

        // ---- review change 5: off the sim thread only on recorded inputs ----
        {
            Live live = new Live();
            FM.Cfg cfg = Cfg();
            FarSimSnap snap = Snap(kId, 50, 1, 0, kWorld);
            FarSimAnswer a;
            Check(FC.EvalSim(ref snap, kWorld, 0, 1000, live, cfg, false, out a) == FC.EvLiveOffThread && live.Asked == 0 && a.NextTick == 0, "live inputs off the sim thread: refused, never asked");
            Check(FC.EvalSim(ref snap, kWorld, 0, 1000, live, cfg, true, out a) == FC.EvOk && live.Asked > 0, "live inputs on the sim thread: answered");
        }

        // ---- docs/900 §4: the gate, in order; surface off moves no counter ----
        {
            Array.Clear(FC.N, 0, FC.kCounters);
            Check(FC.Gate(false, true, false, false, false) == FC.Off && FC.N[FC.CWrongThread] == 0 && FC.N[FC.CNotAvail] == 0, "surface off: not available, no counter");
            Check(FC.Gate(true, true, false, false, false) == FC.WrongThread && FC.N[FC.CWrongThread] == 1 && FC.N[FC.CNotAvail] == 0, "off the sim thread: counted as wrong thread only");
            Check(FC.Gate(true, true, true, false, true) == FC.NoWorld && FC.N[FC.CNotAvail] == 1, "no world");
            Check(FC.Gate(true, true, true, true, false) == FC.SwitchOff && FC.N[FC.CNotAvail] == 2, "owning switch off");
            Check(FC.Gate(true, true, true, true, true) == FC.Ok && FC.Gate(true, false, false, false, true) == FC.Ok && FC.N[FC.CNotAvail] == 2 && FC.N[FC.CWrongThread] == 1, "available; an any-thread call needs no sim thread and no world");
            Check(FC.kSurfaceVersion == 1 && FC.Registrations == 0, "version 1, nothing registered");
        }

        // ---- docs/900 §6 Sim rows; review change 4: a description answers from its own facts, no lookup ----
        {
            // stale, hasDesc, hasHousehold, selected, activeOrSelectable, createdDestroyed
            Check(FC.SimScope(true, true, true, false, false, false) == FarScope.Unknown && FC.SimScope(true, true, true, true, true, false) == FarScope.Unknown, "row 2: stale household state = Unknown for every id");
            Check(FC.SimScope(false, false, false, false, false, false) == FarScope.Unknown, "row 3: no description (an id not in memory) = Unknown");
            Check(FC.SimScope(false, true, false, true, true, false) == FarScope.Unknown, "row 4: no household");
            Check(FC.SimScope(false, true, true, true, true, false) == FarScope.Selected, "row 5: selected");
            Check(FC.SimScope(false, true, true, false, true, false) == FarScope.Household && FC.SimScope(false, true, true, false, true, true) == FarScope.Household, "row 6: active household or selectable");
            Check(FC.SimScope(false, true, true, false, false, true) == FarScope.Unknown, "row 7: created Sim destroyed");
            Check(FC.SimScope(false, true, true, false, false, false) == FarScope.Other, "row 8: a stored description of another household, no created Sim = Other");
            int other = 0;
            for (int b = 0; b < 64; b++)
                if (FC.SimScope((b & 1) != 0, (b & 2) != 0, (b & 4) != 0, (b & 8) != 0, (b & 16) != 0, (b & 32) != 0) == FarScope.Other) other++;
            Check(other == 1, "Other for exactly one of the 64 fact combinations (" + other + ")");
        }

        // ---- review change 1: a lot is Household or Unknown, never Other or Selected; objects follow ----
        {
            bool ok = true;
            for (int b = 0; b < 8; b++)
            {
                FarScope s = FC.LotScope((b & 1) != 0, (b & 2) != 0, (b & 4) != 0);
                if (s != FarScope.Household && s != FarScope.Unknown) ok = false;
                if ((s == FarScope.Household) != (b == 5)) ok = false;  // known, not stale, exempt
            }
            Check(ok, "ScopeOfLot: Household only for a known exempt lot with fresh household state, else Unknown; never Other");
            Check(FC.ObjectScope(FarScope.Household) == FarScope.Household && FC.ObjectScope(FarScope.Unknown) == FarScope.Unknown && FC.ObjectScope(FarScope.Other) == FarScope.Unknown && FC.ObjectScope(FarScope.Selected) == FarScope.Unknown, "ScopeOfObject never Other");
        }

        // ---- review change 3: the mirror key; never pushed while paused ----
        {
            FC.Mirror mir = new FC.Mirror();
            Wire w = new Wire(); w.Tick = 10; w.LotGen = 3; w.WorldGen = 2;
            FC.Send send = w.Send;
            FC.Key k = Key(1000, 3, 2, 7, 11, 22);
            Check(mir.Push(false, ref k, FC.RowSim, 0x1122334455667788UL, (int)FarScope.Other, send) && mir.Generations == 1 && w.Read(0x1122334455667788UL) == 3, "first push opens a generation; native reads the row, 64-bit id intact");
            Check(mir.Push(false, ref k, FC.RowSim, 5, (int)FarScope.Household, send) && mir.Generations == 1 && w.Read(5) == 1 && w.Read(0x1122334455667788UL) == 3, "same key: same generation, both rows");
            Check(w.Read(6) == 0, "an id never asked answers 0");
            // each managed part of the key alone opens a new generation and the old rows are gone
            FC.Key[] moved = { Key(1001, 3, 2, 7, 11, 22), Key(1001, 4, 2, 7, 11, 22), Key(1001, 4, 3, 7, 11, 22), Key(1001, 4, 3, 8, 11, 22), Key(1001, 4, 3, 8, 12, 22), Key(1001, 4, 3, 8, 12, 23) };
            string[] part = { "sim tick", "lot generation", "world generation", "switch generation", "selected Sim", "household" };
            for (int i = 0; i < moved.Length; i++)
            {
                int g = mir.Generations;
                Check(mir.Push(false, ref moved[i], FC.RowSim, 100 + (ulong)i, 3, send) && mir.Generations == g + 1 && w.Read(5) == 0 && (i == 0 || w.Read(100 + (ulong)i - 1) == 0) && w.Read(100 + (ulong)i) == 3,
                    "key part moved: " + part[i] + " -> new generation, earlier rows stale");
            }
            // native's own part of the key moves with no managed call: stale at once, and the next push opens again
            FC.Key last = moved[moved.Length - 1];
            w.Tick++;
            Check(w.Read(105) == 0, "native sim tick moved: mirror not current, 0");
            int gen = mir.Generations;
            Check(mir.Push(false, ref last, FC.RowSim, 105, 3, send) && mir.Generations == gen + 1 && w.Read(105) == 3, "the refused row opens a new generation and is sent again");
            w.LotGen++;
            Check(w.Read(105) == 0, "native lhLotGen moved: 0");
            mir.Push(false, ref last, FC.RowSim, 105, 3, send);
            w.WorldGen++;
            Check(w.Read(105) == 0, "native lhWorldGen moved: 0");
            // paused: nothing but one drop goes out, and native stops answering
            mir.Push(false, ref last, FC.RowSim, 105, 3, send);
            Check(w.Read(105) == 3, "live again");
            int sent = w.Codes.Count, rows = mir.Rows;
            Check(!mir.Push(true, ref last, FC.RowSim, 106, 3, send) && w.Codes.Count == sent + 1 && w.Codes[sent] == FC.MDrop && mir.Rows == rows && w.Read(105) == 0 && w.Read(106) == 0, "paused: the open generation is dropped, no row is pushed");
            sent = w.Codes.Count;
            FC.Key pausedKey = Key(1001, 4, 3, 8, 99, 23);
            Check(!mir.Push(true, ref pausedKey, FC.RowSim, 107, 3, send) && !mir.Push(true, ref pausedKey, FC.RowLot, 108, 1, send) && w.Codes.Count == sent, "paused: nothing at all is sent, also when the key moved");
            // native not live (its own pause check) refuses the open: no mirror, managed answer unaffected
            w.Live = false;
            Check(!mir.Push(false, ref pausedKey, FC.RowSim, 107, 3, send) && !mir.Open && w.Read(107) == 0, "native not live: the generation does not open");
            w.Live = true;
            Check(mir.Push(false, ref pausedKey, FC.RowSim, 107, 3, send) && w.Read(107) == 3, "live: opens");
            // no ts3native / older / [UserDiag] off: the first message fails and the mirror is not tried again
            FC.Mirror dead = new FC.Mirror();
            Wire deaf = new Wire(); deaf.Deaf = true;
            Check(!dead.Push(false, ref k, FC.RowSim, 1, 3, deaf.Send) && dead.Dead && deaf.Codes.Count == 1, "no listener: one message, then dead");
            Check(!dead.Push(false, ref k, FC.RowSim, 1, 3, deaf.Send) && deaf.Codes.Count == 1, "dead: no further message");

            // ScopeGeneration: never 0, moves with every key part, and is new on every paused call
            ulong g0 = FC.Generation(ref k, 0);
            bool allMove = g0 != 0;
            FC.Key prev = k;
            for (int i = 0; i < moved.Length; i++) { ulong a = FC.Generation(ref prev, 0), b = FC.Generation(ref moved[i], 0); if (a == b || b == 0) allMove = false; prev = moved[i]; }
            Check(allMove && FC.Generation(ref k, 0) == g0, "generation: same key same value, each key part moves it, never 0");
            Check(FC.Generation(ref k, 1) != g0 && FC.Generation(ref k, 1) != FC.Generation(ref k, 2), "generation while paused: new on every call");
        }

        Console.WriteLine(sFail == 0 ? "farsurface selftest: ok" : "farsurface selftest: " + sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}
