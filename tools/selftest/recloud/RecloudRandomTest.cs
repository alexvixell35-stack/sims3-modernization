using System;
using System.Collections.Generic;
using Ts3Fixes;

// Random-model tests of three RecloudCore decisions (clouding test audit C, part 2), each against a reference written from the
// docs, not from the code:
//  - docs/370 §152 live-made rule: a jig new since the page-out is accepted only when a live Sim holds it (participant field or a
//    field of its running interaction), a twinkle only when its own non-empty JunkPile holds it; anything else still grows
//  - docs/384 §4.1 r2k destroy ring: ours / game / unexplained against a full "every destroy known" record of the drop, overrun
//    (and a record torn mid-read) falls back to the full walk, a late game death is the game's
//  - docs/370 §114 r1f: a page-in refused only by the flush settle window is retried once the window is over, never dropped
// Fixed seeds: deterministic. Known gaps are printed and counted, not failed (reported to the lane).
static class RecloudRandom
{
    static int n, fail;
    static void Chk(bool c, string what) { n++; if (!c) { fail++; if (fail < 20) Console.WriteLine("FAIL " + what); } }

    public static int Run()
    {
        LiveMadeFixed(); LiveMadeRandom(new Random(152));
        RingFixed(); RingRandom(new Random(4102));
        AfterFlushFixed(); AfterFlushRandom(new Random(114));
        Console.WriteLine("recloud random: " + (fail == 0 ? "PASS" : "FAIL") + " (" + n + " checks, " + fail + " failed)");
        return fail;
    }

    // ---- §152 live-made ----
    static RecloudCore.JigSim JS(bool live, string part, string inter, params string[] fields)
    {
        RecloudCore.JigSim s = new RecloudCore.JigSim(); s.Live = live; s.Participant = part; s.Interaction = inter;
        s.Fields = fields == null ? null : new List<string>(fields);
        return s;
    }
    static void LiveMadeFixed()
    {
        ulong o; uint i;
        {   // §194 stone made: the stone, an FX it owns and a part slotted to it are made; another id, an FX of another owner and an unslotted part are growth
            ulong[] tg = new ulong[] { 0xAB };
            Converter<ulong, ulong> par = delegate (ulong id) { return id == 0xCD ? 0xABUL : (id == 0xEF ? 0x77UL : 0UL); };
            Chk(RecloudCore.StoneMade("00000000000000AB:WeatherStone", tg, par) == "WeatherStone.spawn", "194 stone: the tagged id is made");
            Chk(RecloudCore.StoneMade("00000000000000CD:X", tg, par) == "WeatherStone.part", "194 stone: a part slotted to the stone is made");
            Chk(RecloudCore.StoneMade("FX00000000000000AB.0000CDEF:X", tg, par) == "WeatherStone.fx", "194 stone: the effect the stone owns is made");
            Chk(RecloudCore.StoneMade("FX00000000000000AC.0000CDEF:X", tg, par) == null, "194 stone: an effect of another owner is growth");
            Chk(RecloudCore.StoneMade("00000000000000EF:X", tg, par) == null, "194 stone: a part slotted elsewhere is growth");
            Chk(RecloudCore.StoneMade("00000000000000DD:X", tg, par) == null, "194 stone: an untagged id is growth");
            Chk(RecloudCore.StoneMade("00000000000000AB:X", new ulong[0], par) == null && RecloudCore.StoneMade("00000000000000AB:X", null, par) == null, "194 stone: no tags = no exemption");
            Chk(RecloudCore.StoneMade("00000000000000CD:X", tg, null) == null, "194 stone: no parent lookup = growth");
            Chk(RecloudCore.StoneMade("0000000000000AB:X", tg, par) == null, "194 stone: short id is growth");
        }
        {   // §202 harness stone and vacation pre-spawn objects: same proof, own reasons; a spawner's objects only while it is live
            ulong[] tg = new ulong[] { 0xAB };
            Converter<ulong, ulong> par = delegate (ulong id) { return id == 0xCD ? 0xABUL : 0UL; };
            Dictionary<ulong, ulong> mb = new Dictionary<ulong, ulong>(); mb[0xAB] = 0x51; mb[0xEE] = 0x52;
            Predicate<ulong> live = delegate (ulong sp) { return sp == 0x51; };
            Chk(RecloudCore.SpawnerMade("00000000000000AB:WeatherStone", mb, par, live) == "ObjectSpawner.spawn", "202 spawner: made by a live spawner");
            Chk(RecloudCore.SpawnerMade("00000000000000CD:X", mb, par, live) == "ObjectSpawner.part", "202 spawner: a part slotted to it");
            Chk(RecloudCore.SpawnerMade("00000000000000EE:WeatherStone", mb, par, live) == null, "202 spawner: its spawner is gone = growth");
            Chk(RecloudCore.SpawnerMade("00000000000000DD:WeatherStone", mb, par, live) == null, "202 spawner: an untagged duplicate is growth");
            Chk(RecloudCore.SpawnerMade("00000000000000AB:X", new Dictionary<ulong, ulong>(), par, live) == null && RecloudCore.SpawnerMade("00000000000000AB:X", null, par, live) == null, "202 spawner: no tags = growth");
            Chk(RecloudCore.QuitCancelLine(0x6C1100342B1C14A0UL, 12, 3) == "recloud: quit-cancel lot=0x6C1100342B1C14A0 at=12 ticks=3 (no flush at quit)", "370 §205: quit-cancel line");
        }
        {   // §196 meteor made: same proof as the stone, own reason
            ulong[] tg = new ulong[] { 0xAB };
            Converter<ulong, ulong> par = delegate (ulong id) { return id == 0xCD ? 0xABUL : 0UL; };
            Chk(RecloudCore.MeteorMade("00000000000000AB:Rock", tg, par) == "Meteor.spawn", "196 meteor: the tagged rock is made");
            Chk(RecloudCore.MeteorMade("00000000000000CD:X", tg, par) == "Meteor.part", "196 meteor: a part slotted to it is made");
            Chk(RecloudCore.MeteorMade("FX00000000000000AB.0000CDEF:X", tg, par) == "Meteor.fx", "196 meteor: the effect it owns is made");
            Chk(RecloudCore.MeteorMade("00000000000000DD:Rock", tg, par) == null, "196 meteor: an untagged Rock is growth (still FAIL)");
            Chk(RecloudCore.MeteorMade("00000000000000AB:Rock", new ulong[0], par) == null, "196 meteor: no tags = growth");
        }
        Chk(RecloudCore.FxLineParts("FX00000000000000AB.0000CDEF:X", out o, out i) && o == 0xAB && i == 0xCDEF, "152 fx line: owner and instance");
        Chk(!RecloudCore.FxLineParts("FX00000000000000AB:0000CDEF:X", out o, out i), "152 fx line: no dot = not an owned effect");
        Chk(!RecloudCore.FxLineParts("FX00000000000000AB.0000CD", out o, out i), "152 fx line: short instance");
        Chk(!RecloudCore.FxLineParts("FX00000000000000AB.0000CDE", out o, out i), "152 fx line: 26 chars");
        Chk(!RecloudCore.FxLineParts("FX0000000000000ZAB.0000CDEF:X", out o, out i) && !RecloudCore.FxLineParts("FX00000000000000AB.0000CDZF:X", out o, out i), "152 fx line: bad hex");
        Chk(!RecloudCore.FxLineParts("00000000000000AB:SocialJig", out o, out i) && !RecloudCore.FxLineParts(null, out o, out i), "152 fx line: a jig line or none");
        Chk(RecloudCore.TwinkleMade(true, false, true, 7, 9, 7, 9, 1), "152 twinkle: all conditions = made");
        Chk(!RecloudCore.TwinkleMade(false, false, true, 7, 9, 7, 9, 1), "152 twinkle: owner not a pile");
        Chk(!RecloudCore.TwinkleMade(true, true, true, 7, 9, 7, 9, 1), "152 twinkle: empty pile");
        Chk(!RecloudCore.TwinkleMade(true, false, false, 7, 9, 7, 9, 1), "152 twinkle: handle dead");
        Chk(!RecloudCore.TwinkleMade(true, false, true, 8, 9, 7, 9, 1), "152 twinkle: slotted elsewhere");
        Chk(!RecloudCore.TwinkleMade(true, false, true, 7, 10, 7, 9, 1), "152 twinkle: another effect");
        Chk(!RecloudCore.TwinkleMade(true, false, true, 7, 9, 7, 9, 2) && !RecloudCore.TwinkleMade(true, false, true, 7, 9, 7, 9, 0), "152 twinkle: two copies (or none)");
        Chk(RecloudCore.TwinkleMade(true, false, true, 0x100000007UL, 0x100000009UL, 0x100000007UL, 9, 1) == false, "152 twinkle: instance compared in full (64-bit key)");
        Chk(RecloudCore.JigMaker(true, new List<RecloudCore.JigSim> { JS(true, "SimA", null) }) == "participant SimA", "152 jig: live participant");
        Chk(RecloudCore.JigMaker(false, new List<RecloudCore.JigSim> { JS(true, "SimA", null) }) == null, "152 jig: dead jig never");
        Chk(RecloudCore.JigMaker(true, new List<RecloudCore.JigSim> { JS(false, "SimA", null), JS(true, "SimB", null) }) == "participant SimB", "152 jig: dead SimA, live SimB");
        Chk(RecloudCore.JigMaker(true, new List<RecloudCore.JigSim> { JS(false, "SimA", "Dance", "mJig") }) == null, "152 jig: dead Sim holds it = unproven");
        Chk(RecloudCore.JigMaker(true, new List<RecloudCore.JigSim> { JS(true, null, "Dance", "mReservedJig") }) == "interaction Dance.mReservedJig", "152 jig: running interaction field");
        Chk(RecloudCore.JigMaker(true, new List<RecloudCore.JigSim> { JS(true, null, "Dance") }) == null, "152 jig: interaction not holding it");
        Chk(RecloudCore.JigMaker(true, new List<RecloudCore.JigSim> { JS(true, null, null, "mJig") }) == null, "152 jig: no running interaction");
        Chk(RecloudCore.JigMaker(true, new List<RecloudCore.JigSim> { JS(true, null, "Dance", null) }) == null, "152 jig: interaction fields unknown");
        Chk(RecloudCore.JigMaker(true, new List<RecloudCore.JigSim> { JS(true, null, "Dance", "mJig"), JS(true, "SimB", null) }) == "participant SimB", "152 jig: a participant first");
        Chk(RecloudCore.JigMaker(true, null) == null && RecloudCore.JigMaker(true, new List<RecloudCore.JigSim> { null }) == null, "152 jig: no Sims");
    }
    // reference (docs/370 §152): accepted iff the jig is live and some live Sim is a participant or its running interaction holds it
    static bool RefJig(bool jigLive, List<RecloudCore.JigSim> sims)
    {
        if (!jigLive) return false;
        bool any = false;
        foreach (RecloudCore.JigSim s in sims) any |= s.Live && (s.Participant != null || (s.Interaction != null && s.Fields != null && s.Fields.Count > 0));
        return any;
    }
    static void LiveMadeRandom(Random r)
    {
        int bad = 0;
        for (int round = 0; round < 400; round++)
        {
            List<string> was = new List<string>(), now = new List<string>();
            for (int k = 0, c = r.Next(0, 6); k < c; k++) { string s = RecloudCore.CensusLine((ulong)(0x500 + k), "Chair"); was.Add(s); now.Add(s); }
            Dictionary<string, bool> want = new Dictionary<string, bool>();   // new line -> the reference verdict
            Dictionary<string, Converter<string, string>> maker = new Dictionary<string, Converter<string, string>>();
            for (int k = 0, c = r.Next(1, 7); k < c; k++)
            {
                if (r.Next(2) == 0)
                {   // a jig line
                    string line = RecloudCore.CensusLine((ulong)(0x9000 + round * 16 + k), "SocialJigTwoPerson");
                    bool jl = r.Next(5) > 0;
                    List<RecloudCore.JigSim> sims = new List<RecloudCore.JigSim>();
                    for (int q = 0, m = r.Next(0, 4); q < m; q++)
                    {
                        int kind = r.Next(4);
                        string[] fields = r.Next(4) == 0 ? null : r.Next(2) == 0 ? new string[0] : new string[] { "mDancingJig" };
                        sims.Add(JS(r.Next(3) > 0, kind == 0 ? (r.Next(2) == 0 ? "SimA" : "SimB") : null, kind <= 1 || r.Next(3) == 0 ? null : "Dance", fields));
                    }
                    now.Add(line); want[line] = RefJig(jl, sims);
                    string got = RecloudCore.JigMaker(jl, sims);
                    if ((got != null) != want[line]) bad++;
                    maker[line] = delegate (string s) { return RecloudCore.JigMaker(jl, sims); };
                }
                else
                {   // a twinkle line
                    ulong owner = (ulong)(0x7000 + round * 16 + k); uint inst = (uint)r.Next(1, 4);
                    string line = "FX" + owner.ToString("X16") + "." + inst.ToString("X8") + ":VisualEffect";
                    bool pile = r.Next(5) > 0, empty = r.Next(5) == 0, live = r.Next(5) > 0;
                    ulong parent = r.Next(5) > 0 ? owner : owner + 1; ulong fi = r.Next(5) > 0 ? inst : (ulong)inst + (r.Next(2) == 0 ? 1UL : 0x100000000UL);
                    int dup = r.Next(6) == 0 ? 1 : 0;
                    for (int d = 0; d <= dup; d++) now.Add(line);
                    int copies = now.FindAll(delegate (string s) { return s == line; }).Count;
                    bool w = pile && !empty && live && parent == owner && fi == inst && copies == 1;
                    want[line] = w;
                    ulong po; uint pi;
                    bool parsed = RecloudCore.FxLineParts(line, out po, out pi);
                    if (!parsed || po != owner || pi != inst) bad++;
                    maker[line] = delegate (string s) { ulong o2; uint i2; return RecloudCore.FxLineParts(s, out o2, out i2) && RecloudCore.TwinkleMade(pile, empty, live, parent, fi, o2, i2, copies) ? "JunkPile.mFullVFX" : null; };
                }
            }
            List<string> joinedNow;
            List<string> joined = RecloudCore.LiveMadeJoined(was, now, delegate (string s) { return maker[s](s); }, out joinedNow);
            int proven = 0, unproven = 0;
            foreach (string s in RecloudCore.Missing(now, was)) if (want[s]) proven++; else unproven++;
            if (joined.Count != proven) bad++;
            if (RecloudCore.Grown(was, joinedNow, null).Count != unproven) bad++;
            if (RecloudCore.SameLines(was, joinedNow) != (unproven == 0)) bad++;
        }
        Chk(bad == 0, "152 random: 400 rounds, jig / twinkle verdict and join = reference (" + bad + " differ)");
    }

    // ---- r2k destroy ring ----
    sealed class Ring
    {
        public readonly int Cap; public int Head; readonly int[] mSeq; readonly ulong[] mId; readonly int[] mFlag;
        public Ring(int cap) { Cap = cap; mSeq = new int[cap]; mId = new ulong[cap]; mFlag = new int[cap]; for (int i = 0; i < cap; i++) mSeq[i] = -1; }
        public int Put(ulong id, bool ours) { int s = Head++; mSeq[s % Cap] = s; mId[s % Cap] = id; mFlag[s % Cap] = ours ? 1 : 0; return s; }
        public int Flag(int s) { return s < 0 || s >= Head || mSeq[s % Cap] != s ? -1 : mFlag[s % Cap]; }
        public ulong Id(int s) { return Flag(s) < 0 ? 0 : mId[s % Cap]; }
    }
    static void RingFixed()
    {
        Ring g = new Ring(8);
        g.Put(1, false); g.Put(2, true); g.Put(1, true); g.Put(50, true); g.Put(3, true); g.Put(4, false);
        Dictionary<ulong, bool> ours = new Dictionary<ulong, bool>(), game = new Dictionary<ulong, bool>();
        int seq = 0;
        Predicate<ulong> outside = delegate (ulong id) { return id < 10; };
        Chk(RecloudCore.RingTake(ref seq, 2, g.Head, g.Flag, g.Id, outside, ours, game) && seq == 6, "ring take: reads to head");
        Chk(game.ContainsKey(1) && !ours.ContainsKey(1), "ring take: the first record of an id decides (game, then ours)");
        Chk(game.ContainsKey(2) && !ours.ContainsKey(2), "ring take: an ours flag before the index's seq0 is the game's");
        Chk(ours.ContainsKey(3) && game.ContainsKey(4) && !ours.ContainsKey(50) && !game.ContainsKey(50), "ring take: ours / game; a non-outside id is neither");
        for (int k = 0; k < 8; k++) g.Put(60, false);
        int s2 = 0;   // a reader that took head 6 before eight more records wrapped the ring
        Chk(!RecloudCore.RingTake(ref s2, 0, 6, g.Flag, g.Id, outside, ours, game), "ring take: a record gone mid-read = false");
        Chk(RecloudCore.RingUnexplained(false, false, false, false) && !RecloudCore.RingUnexplained(true, false, false, false) && !RecloudCore.RingUnexplained(false, true, false, false)
            && !RecloudCore.RingUnexplained(false, false, true, false) && !RecloudCore.RingUnexplained(false, false, false, true), "ring unexplained: only dead, no record, ring intact, not in the baseline");
    }
    // one random sliced drop against the full record of every destroy. Returns false on a mismatch (message out)
    static int sRingLossRounds, sRingTorn, sRingLate, sRingPre;
    static bool RingRound(Random r, out string why)
    {
        why = null;
        int cap = new int[] { 200, 300, 512, 1024 }[r.Next(4)];
        Ring g = new Ring(cap);
        int nOut = r.Next(4, 30);
        // truth per outside object (ids 1..nOut): -1 alive; dead = drained; first = first request seq; firstOurs = that request was the drop's
        bool[] dead = new bool[nOut + 1], pending = new bool[nOut + 1], deadAtIndex = new bool[nOut + 1], firstOurs = new bool[nOut + 1];
        int[] first = new int[nOut + 1];
        for (int i = 0; i <= nOut; i++) first[i] = -1;
        Predicate<ulong> outside = delegate (ulong id) { return id >= 1 && id <= (ulong)nOut; };
        bool window = false; int seq0 = int.MaxValue;
        Action<ulong, bool> req = delegate (ulong id, bool simThread)
        {
            bool our = window && simThread;
            int s = g.Put(id, our);
            if (outside(id) && first[(int)id] < 0) { first[(int)id] = s; firstOurs[(int)id] = our && s >= seq0; }
            if (outside(id)) pending[(int)id] = true;
        };
        Action drain = delegate { for (int i = 1; i <= nOut; i++) if (pending[i]) { dead[i] = true; pending[i] = false; } };
        Action<int> noise = delegate (int k) { for (int q = 0; q < k; q++) req((ulong)(5000 + r.Next(100)), r.Next(2) == 0); };
        // before the index: old deaths (some recorded by an earlier drop's window, flag 1), then requests made earlier this tick
        noise(r.Next(0, 300));
        for (int i = 1; i <= nOut; i++) if (r.Next(6) == 0) { window = r.Next(2) == 0; req((ulong)i, true); window = false; }
        drain();
        for (int i = 1; i <= nOut; i++) deadAtIndex[i] = dead[i];
        List<int> pre = new List<int>();
        for (int i = 1; i <= nOut; i++) if (!dead[i] && r.Next(8) == 0) pre.Add(i);
        foreach (int i in pre) { req((ulong)i, true); noise(r.Next(0, 120)); }
        int head0 = g.Head; seq0 = head0;
        if (pre.Count > 0) sRingPre++;
        // the index
        Dictionary<ulong, bool> ours = new Dictionary<ulong, bool>(), game = new Dictionary<ulong, bool>();
        bool[] baseline = (bool[])deadAtIndex.Clone();
        int seq = RecloudCore.RingStart(head0), lost = 0;
        bool[] walkBase = (bool[])deadAtIndex.Clone();   // the reference full walk's baseline from the loss on
        bool torn = r.Next(12) == 0; int tornAt = r.Next(1, 4);
        int ticks = r.Next(1, 6);
        Func<bool> read = delegate
        {
            if (!RecloudCore.RingIntact(seq, g.Head, g.Cap)) return false;
            Converter<int, int> flag = g.Flag;
            if (torn && --tornAt == 0) { int fired = 0; flag = delegate (int s) { if (fired++ == 1) for (int q = 0; q < g.Cap; q++) g.Put(6000, false); return g.Flag(s); }; sRingTorn++; }
            return RecloudCore.RingTake(ref seq, seq0, g.Head, flag, g.Id, outside, ours, game);
        };
        bool late = false;
        for (int t = 0; t < ticks; t++)
        {
            // absorb (RcSliceAbsorb with the map unchanged)
            if (seq >= 0 && !read()) { seq = -1; lost++; }
            if (seq < 0) for (int i = 1; i <= nOut; i++) if (dead[i]) { baseline[i] = true; walkBase[i] = true; }
            // the slice: window open, the drop's destroys (its own objects, sometimes an outside one through a cascade), other threads
            window = true;
            for (int q = 0, m = r.Next(1, 40); q < m; q++) req((ulong)(1000 + r.Next(500)), true);
            for (int i = 1; i <= nOut; i++)
            {
                if (dead[i] || pending[i] || r.Next(10) > 0) continue;
                if (r.Next(3) == 0) req((ulong)i, false);   // another thread first: the game's
                req((ulong)i, r.Next(4) > 0);
            }
            if (r.Next(7) == 0) noise(cap + r.Next(1, 50));   // an overrun burst
            if (t == ticks - 1 && r.Next(3) == 0)
            {   // a late game death: requested by another thread in the last slice and gone before the end check
                for (int i = 1; i <= nOut; i++) if (!dead[i] && first[i] < 0) { req((ulong)i, false); dead[i] = true; pending[i] = false; late = true; break; }
            }
            window = false;
            if (t < ticks - 1)
            {   // the game runs between slices: its own destroys, then the ScriptTick drain
                for (int i = 1; i <= nOut; i++) if (!dead[i] && !pending[i] && r.Next(12) == 0) req((ulong)i, true);
                noise(r.Next(0, 40));
                drain();
            }
        }
        if (late) sRingLate++;
        // RcSliceEnd: the last slice's records, then the check per dead outside object
        if (seq >= 0 && !read()) { seq = -1; lost++; }
        if (lost > 0) sRingLossRounds++;
        int reach = RecloudCore.RingStart(head0);
        int unexpl = 0, wantUnexpl = 0;
        for (int i = 1; i <= nOut; i++)
        {
            bool o = ours.ContainsKey((ulong)i), gm = game.ContainsKey((ulong)i);
            if (lost == 0)
            {
                // full record: ours = the first request was the drop's; game = any other first request reached by the read
                bool wantOurs = first[i] >= reach && firstOurs[i], wantGame = first[i] >= reach && !firstOurs[i];
                if (o != wantOurs || gm != wantGame) { why = "ring id " + i + " ours " + o + "/" + wantOurs + " game " + gm + "/" + wantGame + " first " + first[i] + " reach " + reach + " seq0 " + seq0; return false; }
            }
            if (!dead[i]) continue;
            bool charged = RecloudCore.OutByDrop(o, baseline[i], seq < 0, gm);
            if (RecloudCore.RingUnexplained(o, baseline[i], seq < 0, gm)) unexpl++;
            bool want;
            if (lost == 0)
            {
                want = !deadAtIndex[i] && (firstOurs[i] || first[i] < reach);   // the drop's, or a death no record in reach explains
                if (!deadAtIndex[i] && !firstOurs[i] && first[i] < reach) wantUnexpl++;
                if (firstOurs[i] && deadAtIndex[i]) { why = "ring model: ours before the index"; return false; }
            }
            else
            {
                // overrun: the full walk from the read that lost records (every death seen by then joins the baseline); a record
                // already read still charges the drop
                bool walkCharged = !walkBase[i];
                if (charged != (o || walkCharged)) { why = "ring loss id " + i + " charged " + charged + " walk " + walkCharged + " ours " + o; return false; }
                if (firstOurs[i] && !walkBase[i] && !charged) { why = "ring loss: a drop's death after the loss not charged, id " + i; return false; }
                if (o && !firstOurs[i]) { why = "ring loss: a game death read as ours, id " + i; return false; }
                continue;
            }
            if (charged != want) { why = "ring id " + i + " charged " + charged + " want " + want + " first " + first[i] + " ours " + firstOurs[i] + " reach " + reach; return false; }
        }
        if (unexpl != wantUnexpl) { why = "ring unexplained " + unexpl + " want " + wantUnexpl; return false; }
        return true;
    }
    static void RingRandom(Random r)
    {
        int bad = 0; string first = null;
        for (int round = 0; round < 600; round++) { string w; if (!RingRound(r, out w)) { bad++; if (first == null) first = "round " + round + ": " + w; } }
        Chk(bad == 0, "ring random: 600 drops = the full destroy record (" + bad + " differ" + (first == null ? "" : "; " + first) + ")");
        Console.WriteLine("recloud random: ring coverage overrun " + sRingLossRounds + " torn " + sRingTorn + " late " + sRingLate + " pre " + sRingPre);
        Chk(sRingLossRounds > 30 && sRingTorn > 10 && sRingLate > 30 && sRingPre > 50, "ring random: overrun " + sRingLossRounds + ", torn " + sRingTorn + ", late " + sRingLate + ", pre-window " + sRingPre + " rounds covered");
    }

    // ---- §114 r1f deferred page-in ----
    static void AfterFlushFixed()
    {
        Dictionary<ulong, long> fl = new Dictionary<ulong, long>();
        RecloudCore.NoteFlush(fl, 5, 100); RecloudCore.NoteFlush(fl, 7, 300);
        Chk(RecloudCore.SinceFlushUs(5, fl, 350) == 250 && RecloudCore.SinceFlushUs(7, fl, 350) == 50 && RecloudCore.SinceFlushUs(6, fl, 350) == long.MaxValue, "after-flush: since = this lot's own flush; another lot's flush leaves it");
        RecloudCore.AfterFlush q = new RecloudCore.AfterFlush();
        Chk(q.Defer(1, "a") && !q.Defer(1, "b") && q.Count == 1 && q.Has(1), "after-flush: a second ask keeps the first entry");
        q.Defer(2, "c"); q.Defer(3, "d");
        ulong id; string why;
        Predicate<ulong> cl = delegate (ulong k) { return k != 1; };
        Converter<ulong, long> due = delegate (ulong k) { return RecloudCore.kFlushSettleUs; };
        Predicate<ulong> no = delegate (ulong k) { return false; };
        Chk(q.Next(cl, due, no, out id, out why) && id == 2 && why == "c" && !q.Has(1) && q.Has(2) && q.Count == 2, "after-flush: an entry no longer clouded leaves; the next due one stays until its page-in is done");
        Chk(q.Next(cl, due, no, out id, out why) && id == 3 && q.Next(cl, due, no, out id, out why) && id == 2 && why == "c", "after-flush: a tried entry goes behind the others and keeps its reason");
        q.Done(2);
        Chk(!q.Next(cl, delegate (ulong k) { return RecloudCore.kFlushSettleUs - 1; }, no, out id, out why) && q.Has(3), "after-flush: inside the window it waits");
        Chk(!q.Next(cl, due, delegate (ulong k) { return true; }, out id, out why) && q.Has(3), "after-flush: backed off it waits");
        q.Done(3); q.Done(3);
        Chk(q.Count == 0 && !q.Next(cl, due, no, out id, out why), "after-flush: done twice is harmless");
        q.Defer(4, "e"); q.Clear();
        Chk(q.Count == 0 && !q.Has(4), "after-flush: clear");
    }
    // a model of CbPageIn / CbAfterFlushStep / RcSliceFlush over random frames; truth keeps every lot's own flush time
    static void AfterFlushRandom(Random r)
    {
        int bad = 0, early = 0; string firstBad = null, firstEarly = null;
        for (int round = 0; round < 300; round++)
        {
            RecloudCore.AfterFlush q = new RecloudCore.AfterFlush();
            const int lots = 5;
            bool[] clouded = new bool[lots + 1]; long[] flushedAt = new long[lots + 1]; long[] backoff = new long[lots + 1];
            for (int i = 1; i <= lots; i++) { clouded[i] = true; flushedAt[i] = long.MinValue; }
            ulong lastId = 0; long now = 0; int slicing = 0;
            Dictionary<ulong, long> fl = new Dictionary<ulong, long>();
            int[] askedSettleOnly = new int[lots + 1];   // deferred asks not answered yet
            bool mayFail = true;
            Converter<ulong, long> since = delegate (ulong k) { return RecloudCore.SinceFlushUs(k, fl, now); };
            Func<int, string, bool> pageIn = delegate (int id, string why)
            {
                bool flushedNow = false;
                if (slicing == id) { slicing = 0; lastId = (ulong)id; RecloudCore.NoteFlush(fl, lastId, now); flushedAt[id] = now; flushedNow = true; }
                if (!RecloudCore.PageInAfterFlush(flushedNow, since((ulong)id))) { if (q.Defer((ulong)id, why)) askedSettleOnly[id]++; return false; }
                if (mayFail && r.Next(5) == 0) { backoff[id] = now + 1000000L; return false; }   // a failed page-in: it must stay queued
                q.Done((ulong)id);
                if (flushedAt[id] != long.MinValue && now - flushedAt[id] < RecloudCore.kFlushSettleUs && early++ == 0)
                    firstEarly = "round " + round + " lot " + id + " paged in " + (now - flushedAt[id]) + " us after its own flush (last flushed lot " + lastId + ")";
                clouded[id] = false; askedSettleOnly[id] = 0;
                return true;
            };
            for (int frame = 0; frame < 400; frame++)
            {
                now += r.Next(5, 120) * 1000L;   // 5..120 ms frames
                int e = r.Next(10);
                int lot = r.Next(1, lots + 1);
                if (e == 0 && slicing == 0 && clouded[lot] == false) { clouded[lot] = true; slicing = lot; }   // a re-cloud drop starts
                else if (e == 1 && slicing != 0) { int s = slicing; slicing = 0; lastId = (ulong)s; RecloudCore.NoteFlush(fl, lastId, now); flushedAt[s] = now; }   // flushed by a save / interaction
                else if (e == 2 && clouded[lot]) pageIn(lot, "ask");
                else if (e == 3 && r.Next(4) == 0 && clouded[lot] && slicing != lot) { clouded[lot] = false; askedSettleOnly[lot] = 0; }   // paged in another way
                else if (e == 4 && r.Next(4) == 0) backoff[lot] = now + r.Next(1, 3) * 1000000L;
                ulong id; string why;
                if (q.Next(delegate (ulong k) { return clouded[k]; }, since, delegate (ulong k) { return now < backoff[k]; }, out id, out why)) pageIn((int)id, why + " (after flush)");
                for (int i = 1; i <= lots; i++) if (askedSettleOnly[i] > 0 && clouded[i] && !q.Has((ulong)i)) { bad++; if (firstBad == null) firstBad = "round " + round + " frame " + frame + " lot " + i + " deferred ask dropped"; }
            }
            // quiet tail: no new flushes or asks; every deferred ask pages in
            mayFail = false;
            for (int frame = 0; frame < 200; frame++)
            {
                now += 50000;
                ulong id; string why;
                if (q.Next(delegate (ulong k) { return clouded[k]; }, since, delegate (ulong k) { return now < backoff[k]; }, out id, out why)) pageIn((int)id, why);
            }
            for (int i = 1; i <= lots; i++) if (askedSettleOnly[i] > 0 && clouded[i] && slicing != i) { bad++; if (firstBad == null) firstBad = "round " + round + " lot " + i + " never retried"; }
        }
        Chk(bad == 0, "after-flush random: 300 runs, a settle-only refusal is retried, never dropped (" + bad + (firstBad == null ? "" : "; " + firstBad) + ")");
        // docs/51 I-723-1: the settle window is per lot, so no lot pages in inside its own window, whichever lot was flushed last
        Chk(early == 0, "after-flush random: 300 runs, no page-in inside its own lot's settle window (" + early + (firstEarly == null ? "" : "; first: " + firstEarly) + ")");
    }
}
