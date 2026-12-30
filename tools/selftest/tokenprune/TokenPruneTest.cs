using System;
using System.Collections.Generic;
using Ts3Fixes;

static class TokenPruneTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    sealed class Obj { public bool Dead; public string Name; public Obj(string n) { Name = n; } }
    static int sDeadCalls;
    static readonly Predicate<object> Dead = delegate (object o) { sDeadCalls++; Obj x = o as Obj; return x != null && x.Dead; };
    static long sNow = 1;

    // one full pass over four maps (null = absent) and no seen set work (the sets are below their size)
    static int Pass(TokenPruneCore c, Dictionary<ulong, object>[] maps, ICollection<ulong> outLots, int cap)
    {
        sNow += TokenPruneCore.kEveryUs;
        int dropped = 0, steps = 0;
        Check(c.Due(sNow), "a pass is due after a minute");
        while (c.Active && c.Phase < TokenPruneCore.kMaps && steps++ < 1000) dropped += c.StepMap(maps[c.Phase], Dead, c.MinOut(outLots), cap, sNow);
        Dictionary<ulong, bool> empty = new Dictionary<ulong, bool>();
        List<ulong> drop = new List<ulong>();
        while (c.Active && steps++ < 1000) c.StepSeen(empty, delegate (ulong k) { return true; }, drop, cap, sNow);
        Check(!c.Active, "the pass ends");
        return dropped;
    }

    sealed class OutLot { public List<ulong> Dropped = new List<ulong>(); public List<string> Census = new List<string>(); }
    static readonly Converter<OutLot, List<ulong>> OutDropped = delegate (OutLot r) { return r.Dropped; };
    static readonly Converter<OutLot, List<string>> OutCensus = delegate (OutLot r) { return r.Census; };

    static Dictionary<ulong, object>[] One(Dictionary<ulong, object> m) { return new Dictionary<ulong, object>[] { m, null, null, null }; }

    static void Main()
    {
        // slots: names only
        Check(!TokenPruneCore.SlotReal(TokenPruneCore.kSlotTbd) && !TokenPruneCore.SlotReal(TokenPruneCore.kSlotPruned) && !TokenPruneCore.SlotReal(TokenPruneCore.kSlotSeenFull), "every slot is a placeholder");
        Check(TokenPruneCore.SlotReal(0), "a picked slot is real");
        // the rule
        Check(!TokenPruneCore.Prunable(1, 1), "seen dead at the lot's own seed count: kept");
        Check(TokenPruneCore.Prunable(1, 2) && TokenPruneCore.Prunable(3, int.MaxValue), "every out lot seeded after: dropped");
        Check(!TokenPruneCore.Prunable(0, 0), "a lot without a number blocks");

        // 1. referenced token kept; 2. dropped once no out lot can name it
        {
            TokenPruneCore c = new TokenPruneCore();
            Obj x = new Obj("x"), y = new Obj("y");
            Dictionary<ulong, object> m = new Dictionary<ulong, object>();
            List<ulong> outLots = new List<ulong>();
            c.SeedLot(0xA); m[1] = x; m[2] = y; outLots.Add(0xA);   // lot A's seed names x and y
            Check(c.Seeds == 1 && c.MinOut(outLots) == 1, "seed numbers");
            Check(Pass(c, One(m), outLots, 2048) == 0 && m.Count == 2, "live entries kept");
            x.Dead = true;
            Check(Pass(c, One(m), outLots, 2048) == 0 && m.ContainsKey(1) && c.DeadTracked(0) == 1, "first sight of a dead entry: kept, remembered");
            Check(c.LastDeadKept == 1, "dead kept gauge");
            Check(Pass(c, One(m), outLots, 2048) == 0 && m.ContainsKey(1), "lot A (seeded before the sight) is out: kept");
            c.SeedLot(0xB); outLots.Add(0xB);   // lot B out after the sight; A still out
            Check(Pass(c, One(m), outLots, 2048) == 0 && m.ContainsKey(1), "the oldest out lot still blocks");
            outLots.Remove(0xA);   // A paged in
            Check(Pass(c, One(m), outLots, 2048) == 1 && !m.ContainsKey(1) && m.ContainsKey(2), "every out lot seeded after the sight: dropped, live kept");
            Check(c.Pruned == 1 && c.DeadTracked(0) == 0, "pruned count, sighting gone");
            // a lot re-seeded: its new number counts
            y.Dead = true;
            Pass(c, One(m), outLots, 2048);   // sight at seed count 2 (B = 2)
            Check(m.ContainsKey(2), "y kept: B was seeded at the sight's count");
            c.SeedLot(0xB);   // B paged in and out again: 3
            Check(Pass(c, One(m), outLots, 2048) == 1 && m.Count == 0, "re-seeded lot no longer blocks");
            // no lot out: every dead entry goes once seen
            Obj z = new Obj("z"); z.Dead = true; m[3] = z;
            List<ulong> none = new List<ulong>();
            Check(c.MinOut(none) == int.MaxValue, "no lot out");
            Check(Pass(c, One(m), none, 2048) == 0 && Pass(c, One(m), none, 2048) == 1, "no lot out: seen, then dropped");
        }

        // 3. a lot without a seed number (seeded while off) blocks every drop
        {
            TokenPruneCore c = new TokenPruneCore();
            Obj x = new Obj("x"); x.Dead = true;
            Dictionary<ulong, object> m = new Dictionary<ulong, object>(); m[1] = x;
            List<ulong> outLots = new List<ulong>(); outLots.Add(0xC);
            c.SeedLot(0xD); outLots.Add(0xD);
            Check(c.MinOut(outLots) == 0, "unknown lot: 0");
            Pass(c, One(m), outLots, 2048); c.SeedLot(0xD);
            Check(Pass(c, One(m), outLots, 2048) == 0 && m.Count == 1, "unknown lot out: nothing dropped");
        }

        // 4. the key written again with another object forgets the sighting
        {
            TokenPruneCore c = new TokenPruneCore();
            Obj a = new Obj("a"), b = new Obj("b");
            Dictionary<ulong, object> m = new Dictionary<ulong, object>(); m[7] = a;
            List<ulong> outLots = new List<ulong>();
            a.Dead = true;
            c.SeedLot(1); outLots.Add(1);
            Pass(c, One(m), outLots, 2048);   // a seen dead at count 1
            c.SeedLot(2); outLots.Clear(); outLots.Add(2);
            m[7] = b; b.Dead = true;   // seed 2 wrote b (alive then), b died since
            Check(Pass(c, One(m), outLots, 2048) == 0 && m[7] == (object)b, "another object under the key: a new sighting, kept");
            c.SeedLot(3); outLots.Clear(); outLots.Add(3);
            Check(Pass(c, One(m), outLots, 2048) == 1, "then dropped by the rule");
            // a sighting whose key left the map is cleaned at the end of the map's pass
            Obj d = new Obj("d"); d.Dead = true; m[8] = d;
            Pass(c, One(m), outLots, 2048);
            Check(c.DeadTracked(0) == 1, "d remembered");
            m.Remove(8);
            Pass(c, One(m), outLots, 2048);
            Check(c.DeadTracked(0) == 0, "stale sighting cleaned");
            // a new map instance (dropped and made again) starts clean
            Dictionary<ulong, object> m2 = new Dictionary<ulong, object>(); Obj e = new Obj("e"); e.Dead = true; m2[9] = e;
            Pass(c, One(m2), outLots, 2048);
            Check(m2.Count == 1 && c.DeadTracked(0) == 1, "new map: first sight");
            Pass(c, One(null), outLots, 2048);
            Check(c.DeadTracked(0) == 0, "map gone: sightings dropped");
        }

        // 5. cap honoured: at most cap entries examined per step, the pass resumes where it stopped
        {
            TokenPruneCore c = new TokenPruneCore();
            Dictionary<ulong, object> m = new Dictionary<ulong, object>();
            for (ulong i = 0; i < 5000; i++) { Obj o = new Obj("o"); o.Dead = (i % 2) == 0; m[i] = o; }
            List<ulong> none = new List<ulong>();
            sNow += TokenPruneCore.kEveryUs;
            c.Due(sNow);
            int steps = 0;
            while (c.Active && c.Phase == 0)
            {
                sDeadCalls = 0;
                c.StepMap(m, Dead, c.MinOut(none), 1000, sNow);
                Check(sDeadCalls <= 1000, "step examined " + sDeadCalls + " > cap");
                steps++;
            }
            Check(steps == 5, "5000 entries at cap 1000: 5 steps, was " + steps);
            Check(c.DeadTracked(0) == 2500, "every dead entry seen once: " + c.DeadTracked(0));
            c.Skip(sNow); c.Skip(sNow); c.Skip(sNow); c.Skip(sNow); c.Skip(sNow);
            Check(!c.Active, "skip ends the pass");
            sNow += TokenPruneCore.kEveryUs;
            c.Due(sNow); steps = 0; int dropped = 0;
            while (c.Active && c.Phase == 0) { sDeadCalls = 0; dropped += c.StepMap(m, Dead, c.MinOut(none), 1000, sNow); Check(sDeadCalls <= 1000, "cap on the dropping pass"); steps++; }
            Check(dropped == 2500 && m.Count == 2500, "the resumed pass drops every dead entry once: " + dropped + " left " + m.Count);
            Check(steps == 5, "cursor keeps place after drops: " + steps + " steps");
        }

        // 6. cadence: one pass a minute
        {
            TokenPruneCore c = new TokenPruneCore();
            long t = 5000000000;
            Check(c.Due(t) && c.Passes == 1, "first pass at once");
            for (int i = 0; i < TokenPruneCore.kPhases; i++) c.Skip(t);
            Check(!c.Active && !c.Due(t + 1) && !c.Due(t + TokenPruneCore.kEveryUs - 1), "no pass before the minute");
            Check(c.Due(t + TokenPruneCore.kEveryUs) && c.Passes == 2, "next pass after the minute");
        }

        // 7. seen sets: below the size nothing, past it or asked: dead ids go, capped
        {
            TokenPruneCore c = new TokenPruneCore();
            Dictionary<ulong, bool> s = new Dictionary<ulong, bool>();
            for (ulong i = 0; i < 100; i++) s[i] = true;
            Predicate<ulong> odd = delegate (ulong k) { return (k & 1) == 1; };
            List<ulong> drop = new List<ulong>();
            sNow += TokenPruneCore.kEveryUs; c.Due(sNow);
            for (int i = 0; i < TokenPruneCore.kMaps; i++) c.Skip(sNow);
            Check(c.StepSeen(s, odd, drop, 2048, sNow) == 0 && s.Count == 100, "small set left alone");
            c.Skip(sNow);
            c.AskSeen();
            sNow += TokenPruneCore.kEveryUs; c.Due(sNow);
            for (int i = 0; i < TokenPruneCore.kMaps; i++) c.Skip(sNow);
            int n = 0, steps = 0;
            while (c.Active && c.Phase == TokenPruneCore.kMaps) { n += c.StepSeen(s, odd, drop, 30, sNow); steps++; }
            Check(n == 50 && s.Count == 50 && c.SeenPruned == 50, "asked: dead ids dropped " + n);
            Check(steps == 4, "seen cap 30 over 100: 4 steps, was " + steps);
            for (int i = 0; i < 3; i++) c.Skip(sNow);
            Check(!c.SeenWanted(10), "the ask ends with its pass");
            Check(c.SeenWanted(TokenPruneCore.kSeenFrom) && !c.SeenWanted(TokenPruneCore.kSeenFrom - 1), "size threshold");
        }

        // 8. quit clears our own state
        {
            TokenPruneCore c = new TokenPruneCore();
            Obj x = new Obj("x"); x.Dead = true;
            Dictionary<ulong, object> m = new Dictionary<ulong, object>(); m[1] = x;
            List<ulong> outLots = new List<ulong>(); c.SeedLot(0xA); outLots.Add(0xA);
            Pass(c, One(m), outLots, 2048);
            Check(c.DeadTracked(0) == 1 && c.MinOut(outLots) == 1, "state before quit");
            c.Quit();
            Check(c.DeadTracked(0) == 0, "quit: sightings gone");
            Check(c.MinOut(outLots) == 0 && c.Seeds == 0, "quit: seed numbers gone");
            Check(!c.Active && c.Due(1), "quit: a pass may start at once in the next world");
            string l = c.Line("quit", 12);
            Check(l.StartsWith("tokenprune: quit passes=") && l.Contains(" tokens=12 ") && l.Contains(" seenfull="), "summary line");
        }

        // 9. seen-set ids (review 7954082504): only ids proven destroyed go; a paged-out id (no proxy, comes back at page-in) stays
        {
            // the destroy record: EA's Destroy outside our drop, of a seen id, with room
            Check(TokenPruneCore.RecordDestroy(false, true, true, 0), "game destroy of a seen id: recorded");
            Check(!TokenPruneCore.RecordDestroy(true, true, true, 0), "our page-out drop destroys: not recorded");
            Check(!TokenPruneCore.RecordDestroy(false, true, false, 0), "id in no seen set: not recorded");
            Check(!TokenPruneCore.RecordDestroy(false, false, true, 0), "object not destroyed: not recorded");
            Check(TokenPruneCore.RecordDestroy(false, true, true, TokenPruneCore.kGoneMax - 1) && !TokenPruneCore.RecordDestroy(false, true, true, TokenPruneCore.kGoneMax), "record cap");
            // the verdict
            Check(TokenPruneCore.IdDead(true, false, false), "destroyed id (recorded, no out lot, no live object): dropped");
            Check(!TokenPruneCore.IdDead(false, false, false), "no proxy but no destroy seen (paged out, or unknown): kept");
            Check(!TokenPruneCore.IdDead(true, true, false), "recorded but an out lot names it: kept");
            Check(!TokenPruneCore.IdDead(true, false, true), "a live object holds the id again: kept");
            // census lines
            ulong cid;
            Check(TokenPruneCore.CensusId("00000000000000AB:Chair", out cid) && cid == 0xAB, "census id read");
            Check(!TokenPruneCore.CensusId("00000000000000AB", out cid) && !TokenPruneCore.CensusId("00000000000000ABxChair", out cid) && !TokenPruneCore.CensusId(null, out cid), "not a census line");

            // out-lot index: drop ids and census ids of the lots out now
            TokenPruneCore c = new TokenPruneCore();
            Dictionary<ulong, OutLot> lots = new Dictionary<ulong, OutLot>();
            OutLot a = new OutLot(); a.Dropped.Add(0x100); a.Dropped.Add(0x101); a.Census.Add("0000000000000102:Plant"); lots[0xA] = a;
            c.Out.Sync(lots, OutDropped, OutCensus);
            Check(c.Out.Has(0x100) && c.Out.Has(0x101), "a paged-out lot's drop ids are out ids");
            Check(c.Out.Has(0x102), "a census id (a child that went with its parent) is an out id");
            Check(!c.Out.Has(0x200), "an id no out lot names is not");
            OutLot a2 = new OutLot(); a2.Dropped.Add(0x110); lots[0xA] = a2;   // A paged in and out again: a new record
            c.Out.Sync(lots, OutDropped, OutCensus);
            Check(c.Out.Has(0x110) && c.Out.Has(0x100), "a lot's new record adds its ids, the old ones stay until the pass ends");
            lots[0xA] = a;   // the flow below: A is out with the 0x100 record

            // whole flow: one paged-out id and one destroyed id in a set that reported full
            Dictionary<ulong, bool> seen = new Dictionary<ulong, bool>();
            Dictionary<ulong, bool> gone = new Dictionary<ulong, bool>();
            Dictionary<ulong, bool> liveIds = new Dictionary<ulong, bool>();
            seen[0x100] = true;   // made by our page-in of lot A, now paged out: no proxy, not destroyed by the game
            seen[0x300] = true;   // made by our page-in, destroyed later by the game
            seen[0x400] = true;   // alive
            liveIds[0x400] = true;
            gone[0x300] = TokenPruneCore.RecordDestroy(false, true, seen.ContainsKey(0x300), gone.Count);
            Check(!TokenPruneCore.RecordDestroy(true, true, seen.ContainsKey(0x100), gone.Count), "the drop of 0x100 is not recorded");
            Predicate<ulong> dead = delegate (ulong k) { return TokenPruneCore.IdDead(gone.ContainsKey(k), c.Out.Has(k), liveIds.ContainsKey(k)); };
            List<ulong> drop = new List<ulong>();
            c.AskSeen();
            sNow += TokenPruneCore.kEveryUs; c.Due(sNow);
            Check(!c.Out.Has(0x100), "a new pass starts with an empty out index");
            for (int i = 0; i < TokenPruneCore.kMaps; i++) c.Skip(sNow);
            c.Out.Sync(lots, OutDropped, OutCensus);
            int n = 0;
            while (c.Active && c.Phase == TokenPruneCore.kMaps) n += c.StepSeen(seen, dead, drop, 2048, sNow);
            Check(n == 1 && !seen.ContainsKey(0x300), "destroyed id dropped");
            Check(seen.ContainsKey(0x100), "paged-out id kept");
            Check(seen.ContainsKey(0x400), "live id kept");
            // lot A pages in: 0x100 is live again and still in the set, so the page-in's objects are no false create hit
            lots.Remove(0xA); liveIds[0x100] = true;
            for (int i = 0; i < 2; i++) c.Skip(sNow);
            c.AskSeen();
            sNow += TokenPruneCore.kEveryUs; c.Due(sNow);
            for (int i = 0; i < TokenPruneCore.kMaps; i++) c.Skip(sNow);
            c.Out.Sync(lots, OutDropped, OutCensus);
            n = 0;
            while (c.Active && c.Phase == TokenPruneCore.kMaps) n += c.StepSeen(seen, dead, drop, 2048, sNow);
            Check(n == 0 && seen.ContainsKey(0x100), "after its page-in the id is still seen");
            // the old rule (no proxy = dead) would have dropped 0x100 while it was out
            Check(TokenPruneCore.IdDead(true, false, false) && !TokenPruneCore.IdDead(false, true, false), "paged out without a destroy record: never dead");
            // a recorded id named by a lot that has since paged in: dropped at the next pass once no lot names it
            gone[0x500] = true; seen[0x500] = true; OutLot b = new OutLot(); b.Dropped.Add(0x500); lots[0xB] = b;
            for (int i = 0; i < 2; i++) c.Skip(sNow);
            c.AskSeen(); sNow += TokenPruneCore.kEveryUs; c.Due(sNow);
            for (int i = 0; i < TokenPruneCore.kMaps; i++) c.Skip(sNow);
            c.Out.Sync(lots, OutDropped, OutCensus);
            lots.Remove(0xB);
            c.Out.Sync(lots, OutDropped, OutCensus);
            while (c.Active && c.Phase == TokenPruneCore.kMaps) c.StepSeen(seen, dead, drop, 2048, sNow);
            Check(seen.ContainsKey(0x500), "an out lot named it in this pass: kept");
            for (int i = 0; i < 2; i++) c.Skip(sNow);
            c.AskSeen(); sNow += TokenPruneCore.kEveryUs; c.Due(sNow);
            for (int i = 0; i < TokenPruneCore.kMaps; i++) c.Skip(sNow);
            c.Out.Sync(lots, OutDropped, OutCensus);
            while (c.Active && c.Phase == TokenPruneCore.kMaps) c.StepSeen(seen, dead, drop, 2048, sNow);
            Check(!seen.ContainsKey(0x500), "the next pass: no lot names it, dropped");
            // quit empties the out index
            lots[0xC] = a; c.Out.Sync(lots, OutDropped, OutCensus);
            Check(c.Out.Count > 0, "index filled");
            c.Quit();
            Check(c.Out.Count == 0, "quit: out index gone");
        }

        Console.WriteLine(sFails == 0 ? "tokenprune selftest: PASS" : "tokenprune selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
