using System;
using System.Collections.Generic;
using System.Reflection;
using Ts3Fixes;

// Offline self-check of RecloudCore (docs/370 §75): the page set (moved from Atlas PageSetCore, option B), the census, the
// D3 "unchanged" and save page-in rules, the pick order and the D1 token key. The page-set round trip models EA's destroy
// semantics as read in the script DLLs (container dispose destroys its inventory items, Destroy cascades over containment
// slots); the in-game queue recloud-rc1-1204 proves it on real lots. run.ts also applies one mutation per rule and expects FAIL.
class PurgeFake
{
    public Dictionary<int, List<ulong>> Unset = null;
    public Dictionary<int, List<ulong>> Items = new Dictionary<int, List<ulong>>();
    public Dictionary<int, string> Names = new Dictionary<int, string>();
    public List<ulong> Loose = new List<ulong>(new ulong[] { 2 });
    public int Season = 0;
}

static class RecloudTest
{
    static int n, fail;
    public static string sScanProbe = "probe";
    public const string kScanConst = "const";
    // CloudedIdentity CiStep's queueing: at = the depth of each queued entry
    static void ChainStep(object v, int depth, Dictionary<object, bool> seen, List<int> at)
    {
        if (v == null || seen.ContainsKey(v)) return;
        object next = RecloudCore.ChainNext(v, seen);
        if (next != null) ChainStep(next, depth, seen, at);
        seen[v] = true;
        at.Add(depth + 1);
    }
    // the walk's loop over a table (depth 0), as RcReacher.Step queues the children
    static Dictionary<object, bool> DepthWalk(object[] table, int maxDepth)
    {
        Dictionary<object, bool> seen = new Dictionary<object, bool>();
        Queue<KeyValuePair<object, int>> q = new Queue<KeyValuePair<object, int>>();
        RecloudCore.Enqueue(table, 0, seen, q);
        List<object> kids = new List<object>();
        while (q.Count > 0)
        {
            KeyValuePair<object, int> e = q.Dequeue();
            if (e.Value >= maxDepth || !RecloudCore.Children(e.Key, kids, 100)) continue;
            foreach (object v in kids) RecloudCore.Enqueue(v, e.Value + 1, seen, q);
        }
        return seen;
    }
    static void Chk(bool c, string what) { n++; if (!c) { fail++; Console.WriteLine("FAIL " + what); } }
    static ulong LimitLotSafe(string op, string answer) { try { return CloudedLimits.LimitLot(op, answer); } catch (Exception) { return 999; } }   // AW33: a short id must not throw

    class Obj
    {
        public ulong Id; public string Cls; public bool InVector, IsSim, Alive = true, Touched;
        public ulong InvOwner, Parent; public uint Slot;
        public List<ulong> Inv = new List<ulong>();
    }
    class World
    {
        public Dictionary<ulong, Obj> Objs = new Dictionary<ulong, Obj>();
        public Obj Add(ulong id, string cls, bool vec) { Obj o = new Obj(); o.Id = id; o.Cls = cls; o.InVector = vec; Objs[id] = o; return o; }
        public void Put(ulong container, ulong item) { Objs[container].Inv.Add(item); Objs[item].InvOwner = container; }
        public void Slot(ulong parent, ulong child, uint slot) { Objs[child].Parent = parent; Objs[child].Slot = slot; }
        public Dictionary<ulong, RecloudCore.PageNode> Nodes()
        {
            Dictionary<ulong, RecloudCore.PageNode> r = new Dictionary<ulong, RecloudCore.PageNode>();
            foreach (Obj o in Objs.Values)
            {
                if (!o.Alive) continue;
                RecloudCore.PageNode p = new RecloudCore.PageNode(); p.InVector = o.InVector; p.IsSim = o.IsSim; p.InvOwner = o.InvOwner; p.Parent = o.Parent;
                r[o.Id] = p;
            }
            return r;
        }
        public void Destroy(ulong id)
        {
            Obj o = Objs[id];
            if (!o.Alive) return;
            o.Alive = false;
            foreach (Obj c in new List<Obj>(Objs.Values)) if (c.Alive && c.Parent == id) Destroy(c.Id);
            foreach (ulong i in new List<ulong>(o.Inv)) Destroy(i);
            o.Inv.Clear();
        }
        // the census the game takes: the native lot vector only (RecloudCore.CensusLine per vector object)
        public List<string> Census()
        {
            List<string> r = new List<string>();
            foreach (Obj o in Objs.Values) if (o.Alive && o.InVector) r.Add(RecloudCore.CensusLine(o.Id, o.Cls));
            r.Sort(string.CompareOrdinal);
            return r;
        }
        public List<string> Layout(List<ulong> containers)
        {
            List<string> r = new List<string>();
            foreach (ulong c in containers) { Obj o = Objs[c]; for (int i = 0; i < o.Inv.Count; i++) r.Add(RecloudCore.Slot(c, (uint)(i + 1), 0, o.Inv[i])); }
            r.Sort(string.CompareOrdinal);
            return r;
        }
    }

    class Rec { public ulong Id; public string Cls; public ulong Parent; public uint Slot; public List<string> Inv = new List<string>(); }
    class Result { public bool Unbound, Unresolved, Duplicate, Orphan, KeptLost, CensusEqual, LayoutEqual; public int Kept, After, Before; }

    // out, drop, in, reattach. EA's page-in creates a native object for every inline record: an inline record of an object
    // outside the vector is an extra object in the vector after page-in (Atlas rerun1: 169 for 167)
    static Result RoundTrip(World w, bool detach)
    {
        Result r = new Result();
        Dictionary<ulong, int> kinds = RecloudCore.ClassifyAll(w.Nodes());
        List<string> before = w.Census();
        r.Before = before.Count;
        List<ulong> kept = new List<ulong>(), containers = new List<ulong>();
        foreach (KeyValuePair<ulong, int> e in kinds)
            if (e.Value == RecloudCore.kKeptInventory || e.Value == RecloudCore.kKeptSlotted)
            {
                kept.Add(e.Key);
                ulong c = e.Value == RecloudCore.kKeptInventory ? w.Objs[e.Key].InvOwner : 0;
                if (c != 0 && !containers.Contains(c)) containers.Add(c);
            }
        r.Kept = kept.Count;
        List<string> layoutBefore = w.Layout(containers);
        List<Rec> page = new List<Rec>();
        foreach (Obj o in w.Objs.Values)
        {
            if (!o.Alive || RecloudCore.Token(kinds[o.Id])) continue;
            if (!o.InVector) r.Unbound = true;
            Rec rec = new Rec(); rec.Id = o.Id; rec.Cls = o.Cls; rec.Parent = o.Parent; rec.Slot = o.Slot;
            foreach (ulong i in o.Inv) rec.Inv.Add((RecloudCore.Token(kinds[i]) ? "T" : "I") + i);
            page.Add(rec);
        }
        if (detach)
            foreach (ulong k in kept)
            {
                Obj o = w.Objs[k]; o.Touched = true;
                if (o.InvOwner != 0) w.Objs[o.InvOwner].Inv.Remove(k);
                else o.Parent = 0;
            }
        foreach (Obj o in new List<Obj>(w.Objs.Values)) if (o.InVector) w.Destroy(o.Id);
        foreach (ulong k in kept) if (!w.Objs[k].Alive) r.KeptLost = true;
        Dictionary<ulong, int> live = new Dictionary<ulong, int>();
        foreach (Obj o in w.Objs.Values) if (o.Alive) live[o.Id] = 1;
        foreach (Rec rec in page)
        {
            if (live.ContainsKey(rec.Id)) { r.Duplicate = true; continue; }
            Obj o = w.Add(rec.Id, rec.Cls, true); // EA's page-in puts every created object in the lot vector
            o.Parent = rec.Parent; o.Slot = rec.Slot;
            live[rec.Id] = 1;
        }
        foreach (Rec rec in page)
        {
            Obj o = w.Objs[rec.Id];
            o.Inv.Clear();
            foreach (string s in rec.Inv)
            {
                ulong i = ulong.Parse(s.Substring(1));
                if (s[0] == 'T' && (!w.Objs.ContainsKey(i) || !w.Objs[i].Alive)) { r.Unresolved = true; continue; }
                o.Inv.Add(i);
                if (s[0] == 'I') w.Objs[i].InvOwner = rec.Id;
            }
        }
        foreach (ulong k in kept) if (detach && kinds[k] == RecloudCore.kKeptSlotted) { w.Objs[k].Parent = 0x12; w.Objs[k].Slot = 8; }
        List<string> after = w.Census();
        r.After = after.Count;
        r.CensusEqual = RecloudCore.SameLines(before, after);
        r.LayoutEqual = RecloudCore.Missing(layoutBefore, w.Layout(containers)).Count + RecloudCore.Missing(w.Layout(containers), layoutBefore).Count == 0;
        foreach (Obj o in w.Objs.Values)
        {
            if (!o.Alive || o.InvOwner == 0) continue;
            Obj c; if (!w.Objs.TryGetValue(o.InvOwner, out c) || !c.Alive || !c.Inv.Contains(o.Id)) r.Orphan = true;
        }
        return r;
    }

    // a dense lot: bookshelves with a window and a fridge inside, a counter with a slotted vase (in the vector) and a slotted
    // lamp outside the vector, a box in a bookshelf holding a book, a household Sim with its own inventory and a held phone
    static World Lot()
    {
        World w = new World();
        w.Add(0x10, "Bookshelf", true); w.Add(0x11, "Bookshelf", true); w.Add(0x12, "Counter", true); w.Add(0x13, "Vase", true);
        w.Add(0x20, "Window", false); w.Add(0x21, "Fridge", false); w.Add(0x22, "Lamp", false); w.Add(0x23, "ComputerLaptop", false);
        w.Put(0x10, 0x20); w.Put(0x10, 0x21); w.Put(0x11, 0x23);
        w.Slot(0x12, 0x13, 7); w.Slot(0x12, 0x22, 8);
        w.Add(0x30, "Box", false); w.Add(0x31, "Book", false); w.Put(0x11, 0x30); w.Put(0x30, 0x31);
        Obj sim = w.Add(0x40, "Sim", false); sim.IsSim = true;
        w.Add(0x41, "Guitar", false); w.Put(0x40, 0x41);
        w.Add(0x42, "Phone", false); w.Slot(0x40, 0x42, 3);
        w.Add(0x50, "Mailbox", false);
        return w;
    }

    static int Main()
    {
        // ---- recloud-age harness op (spawngate-repro-sv-1207: catch-up dt 1.0h, no spawner alarm due) ----
        Chk(RecloudCore.AgedOutT(1000000, 24, 10000) == 760000, "aged 24 h: out clock 24 h earlier");
        Chk(RecloudCore.AgedOutT(1000000, 0.5, 10000) == 995000, "aged half an hour");
        Chk(RecloudCore.AgedOutT(0, 24, 10000) == 0, "out clock unset: unchanged (CxRecloud skips it)");
        Chk(RecloudCore.AgedOutT(1000000, 0, 10000) == 1000000, "0 h: unchanged");
        Chk(RecloudCore.AgedOutT(1000000, -3, 10000) == 1000000, "negative hours: unchanged");
        Chk(RecloudCore.AgedOutT(1000000, double.NaN, 10000) == 1000000, "NaN hours: unchanged");
        Chk(RecloudCore.AgedOutT(1000000, RecloudCore.kAgeMaxH, 1) == 1000000 - 240, "the ceiling itself is allowed");
        Chk(RecloudCore.AgedOutT(1000000, RecloudCore.kAgeMaxH + 1, 1) == 1000000, "over the ceiling: unchanged");
        Chk(RecloudCore.AgedOutT(50, 24, 10000) == 1, "never before tick 1 (0 would read as unset)");
        Chk(RecloudCore.AgedOutT(1000000, 24, 0) == 1000000, "no tick rate: unchanged");
        // ---- AW25: the by-ref token maps go only with no lot out and no drop in flight (IP sweep 1212e unresolved=284) ----
        Chk(RecloudCore.TokensIdle(0, false), "nothing out, no drop: the maps go");
        Chk(!RecloudCore.TokensIdle(0, true), "a sliced drop in flight (its lot not yet in the out set): the maps stay");
        Chk(!RecloudCore.TokensIdle(1, false), "a lot still out: the maps stay");
        Chk(!RecloudCore.TokensIdle(2, true), "lots out and a drop in flight: the maps stay");
        // ---- rc1219 A2: an id pruned by a later lot's seed still resolves for an earlier lot's token (IP sweep 1215 unresolved=280|448) ----
        Chk(RecloudCore.TokenSource(true, true, true) == 1, "the live object wins");
        Chk(RecloudCore.TokenSource(false, true, true) == 2, "no live object: the by-ref map before the pruned one");
        Chk(RecloudCore.TokenSource(false, false, true) == 3, "pruned by a later lot's seed (that unit still out): the pruned instance");
        Chk(RecloudCore.TokenSource(false, false, false) == 0, "named by nothing: unresolved");
        // ---- page-set rule ----
        World w = Lot();
        Dictionary<ulong, RecloudCore.PageNode> nodes = w.Nodes();
        Chk(RecloudCore.Classify(0x10, nodes) == RecloudCore.kPaged, "vector object paged");
        Chk(RecloudCore.Classify(0x13, nodes) == RecloudCore.kPaged, "slotted child in the vector paged");
        Chk(RecloudCore.Classify(0x20, nodes) == RecloudCore.kKeptInventory, "inventory content of a paged container kept");
        Chk(RecloudCore.Classify(0x30, nodes) == RecloudCore.kKeptInventory, "container inside an inventory kept");
        Chk(RecloudCore.Classify(0x31, nodes) == RecloudCore.kRiding, "nested inventory content rides");
        Chk(RecloudCore.Classify(0x22, nodes) == RecloudCore.kKeptSlotted, "slotted child outside the vector kept");
        Chk(RecloudCore.Classify(0x41, nodes) == RecloudCore.kHousehold, "Sim inventory item household");
        Chk(RecloudCore.Classify(0x42, nodes) == RecloudCore.kHousehold, "Sim-held object household");
        Chk(RecloudCore.Classify(0x40, nodes) == RecloudCore.kHousehold, "Sim household");
        Chk(RecloudCore.Classify(0x50, nodes) == RecloudCore.kOutside, "unrelated object outside");
        Chk(RecloudCore.Classify(0x99, nodes) == RecloudCore.kHousehold, "unknown id counts as household");
        RecloudCore.PageNode noOwner = new RecloudCore.PageNode(); noOwner.InvOwner = ulong.MaxValue; nodes[0x61] = noOwner;
        Chk(RecloudCore.Classify(0x61, nodes) == RecloudCore.kHousehold, "inventory without owner counts as household");
        RecloudCore.PageNode a = new RecloudCore.PageNode(), b = new RecloudCore.PageNode(); a.Parent = 0x63; b.Parent = 0x62; nodes[0x62] = a; nodes[0x63] = b;
        Chk(RecloudCore.Classify(0x62, nodes) == RecloudCore.kHousehold, "parent cycle counts as household");
        RecloudCore.PageNode inVecInv = new RecloudCore.PageNode(); inVecInv.InVector = true; inVecInv.InvOwner = 0x10; nodes[0x65] = inVecInv;
        Chk(RecloudCore.Classify(0x65, nodes) == RecloudCore.kPaged, "inventory item in the vector paged with its container");
        Chk(!RecloudCore.Token(RecloudCore.kPaged), "paged objects written inline");
        for (int k = 0; k < RecloudCore.kNames.Length; k++) if (k != RecloudCore.kPaged) Chk(RecloudCore.Token(k), "kind " + RecloudCore.kNames[k] + " is a token");

        // ---- round trip: the 169 vs 167 case (kept inventory never inline, never in the census) ----
        w = Lot();
        Result r = RoundTrip(w, true);
        Chk(r.Kept == 5, "kept 5 (window, fridge, laptop, box, slotted lamp), got " + r.Kept);
        Chk(r.Before == 4 && r.After == 4, "census counts the vector only: 4 before, 4 after (got " + r.Before + " / " + r.After + "; Atlas rerun1 169 vs 167)");
        Chk(!r.Unbound, "no inline record outside the vector");
        Chk(!r.KeptLost && !r.Unresolved && !r.Duplicate && !r.Orphan, "kept alive, tokens resolve, no duplicate, no orphan");
        Chk(r.CensusEqual, "census equal after page-in");
        Chk(r.LayoutEqual, "kept inventory layout equal");
        Chk(w.Objs[0x41].Alive && !w.Objs[0x41].Touched && w.Objs[0x42].Alive && !w.Objs[0x42].Touched, "household inventory and held object untouched");
        r = RoundTrip(Lot(), false);
        Chk(r.KeptLost && r.Unresolved, "no detach detected: contents die with the container, tokens unresolved");

        // ---- census helpers ----
        List<string> c1 = new List<string> { RecloudCore.CensusLine(0x10, "Bookshelf"), RecloudCore.CensusLine(0x12, "Counter") };
        List<string> c2 = new List<string> { RecloudCore.CensusLine(0x12, "Counter"), RecloudCore.CensusLine(0x10, "Bookshelf") };
        // a grave whose dead Sim did not come back (census equal): the line queue.ts NEVER_LOG fails a job on
        Chk(RecloudCore.RefLost(true, false, "desc:48EE00314460C230"), "a null description is lost");
        Chk(RecloudCore.RefLost(true, false, "SomeNewType"), "an unknown type is lost");
        Chk(!RecloudCore.RefLost(false, false, "desc:1") && !RecloudCore.RefLost(true, true, "plant:Apple"), "set or put back is not lost");
        Chk(!RecloudCore.RefLost(true, false, "VisualEffect") && !RecloudCore.RefLost(true, false, "BuyModeSuite`1"), "EA makes effects and the preview suite again");
        {
            // docs/405 §33: community stereo, EA's daily on/off alarms (8 and 17)
            var marks = new System.Collections.Generic.Dictionary<ulong, bool>();
            RecloudCore.StereoOffMark(marks, 0x41, true);                                                  // lot A replays
            RecloudCore.StereoOffMark(marks, 0x42, false); RecloudCore.StereoOffMark(marks, 0x42, true);   // lot B replays
            foreach (string fld in new string[] { "Stereo.mSoundBroadcaster", "Stereo.mPlayingStationsData", "Stereo.mSoundHandle" })
                Chk(RecloudCore.StereoOffRefTolerated("0000000000000041:" + fld, marks.ContainsKey) && !RecloudCore.StereoOffRefTolerated("0000000000000043:" + fld, marks.ContainsKey), "stereo: " + fld + " only on the stereo the off alarm switched");
            Chk(!RecloudCore.StereoOffRefTolerated("0000000000000041:Stereo.mVfxHandleMusicLeftSpeaker", marks.ContainsKey) && !RecloudCore.StereoOffRefTolerated(null, marks.ContainsKey), "stereo: the speaker effect stays lost");
            RecloudCore.StereoOffMark(marks, 0x41, false);
            Chk(!marks.ContainsKey(0x41) && marks.ContainsKey(0x42), "stereo: a stereo's next replay drops its own old entry only");
            Chk(RecloudCore.HourPassed(23.94, 25.2, 8) && RecloudCore.HourPassed(23.94, 25.2, 17), "hour: rerun26 (out 23.94, 25.2 h) passed both alarms");
            Chk(!RecloudCore.HourPassed(23.94, 1.2, 8) && !RecloudCore.HourPassed(23.94, 1.2, 17), "hour: a short night trip passes no alarm");
            Chk(RecloudCore.HourPassed(-24.12, 25.2, 8) && RecloudCore.HourPassed(16.5, 1, 17) && !RecloudCore.HourPassed(17, 1, 17), "hour: mod 24, due inside, the alarm at the page-out ran");
        Chk(RecloudCore.StereoReproHours(22, 8, 17) && RecloudCore.StereoReproHours(22.9, 8, 17), "stereo repro: default hours at 22 are usable");
        Chk(!RecloudCore.StereoReproHours(22, 18, 3) && !RecloudCore.StereoReproHours(22, 20, 7), "stereo repro: a bar open at 22 is not");
        Chk(!RecloudCore.StereoReproHours(22, 1, 17) && RecloudCore.StereoReproHours(22, 2.5, 17), "stereo repro: an on alarm due in 4 h is not");
        Chk(!RecloudCore.StereoReproHours(22, 4, 5.5) && RecloudCore.StereoReproHours(22, 4, 6.5), "stereo repro: an off alarm over 16 h ago is not");
        Chk(!RecloudCore.StereoReproHours(22, 17, 17), "stereo repro: equal hours are not");
        }
        Chk(RecloudCore.ColdStopped("Fountain.mSoundHandle", true) && RecloudCore.ColdStopped("FountainJet.mSoundHandle", true), "EA stops fountain sounds in the cold");
        Chk(!RecloudCore.ColdStopped("Fountain.mSoundHandle", false), "a silent fountain in mild weather is lost");
        Chk(!RecloudCore.ColdStopped("Stereo.mSoundHandle", true) && !RecloudCore.ColdStopped("Urnstone.DeadSimsDescription", true), "cold excuses no other field");
        Chk(RecloudCore.RefsLostLine(0x8C41002E8A3EC4D0UL, new List<string> { "48EE0030CDBF8AE0:Urnstone.DeadSimsDescription" })
            == "recloud: FAIL refs-lost lot=0x8C41002E8A3EC4D0 lost=1 [48EE0030CDBF8AE0:Urnstone.DeadSimsDescription]", "refs-lost line");
        List<string> many = new List<string>(); for (int i = 0; i < 10; i++) many.Add("k" + i);
        Chk(RecloudCore.RefsLostLine(1, many).EndsWith("lost=10 [k0, k1, k2, k3, k4, k5, k6, k7, +2]"), "refs-lost line names 8");
        Chk(RecloudCore.SameLines(c1, c2), "same lines in any order");
        // docs/1003: a reload remakes door jigs under new ids; only those leave `lost`
        List<string> j1 = new List<string>(new string[] { "01:Sims3.Gameplay.Abstracts.RabbitHoleDoorJig", "02:Sims3.Gameplay.Objects.Chair" });
        List<string> j2 = new List<string>(new string[] { "03:Sims3.Gameplay.Abstracts.RabbitHoleDoorJig" });
        Chk(RecloudCore.LossText(j1, j2) == "lost=1 jigs=1", "jig loss counted apart, every other loss stays in lost");
        // counts compare: 10 = a Sim, 11 carried by it, 12 random; 1 and 2 placed
        Converter<List<ulong>, List<string>> placed = v => RecloudCore.PlacedLines(v, o => o == 10, o => o == 11 ? 10UL : 0UL, o => o == 13 ? RecloudCore.kEffectType : 0u, o => o == 12, o => RecloudCore.CensusLine(o, "S.Chair"));
        List<string> snap = placed(new List<ulong> { 1, 2 });
        Chk(snap.Count == 2 && RecloudCore.SameLines(snap, placed(new List<ulong> { 1, 2, 10, 11, 12 })), "a visitor arrives: equal");
        Chk(RecloudCore.SameLines(snap, placed(new List<ulong> { 1, 2, 13 })) && RecloudCore.SameLines(snap, placed(new List<ulong> { 13, 1, 2 })), "an effect starts or stops: equal");
        Chk(RecloudCore.LossText(snap, placed(new List<ulong> { 1, 10, 11, 12 })) == "lost=1 jigs=0", "a placed object is missing: lost=1");
        List<string> was9 = new List<string>(), now9 = new List<string> { "99:" + new string('x', 600) };
        was9.Add("00:Sims3.Gameplay.Abstracts.RabbitHoleDoorJig"); for (int i = 1; i < 11; i++) was9.Add(i.ToString("00") + ":S.Chair");
        List<string> clines = RecloudCore.CountLines(1, was9, now9);
        Chk(clines.Count == 10 && clines[0] == "recloud counts-line lot=0x0000000000000001 missing 01:S.Chair" && clines[8].EndsWith(" missing +3 more") && !string.Join("|", clines.ToArray()).Contains("RabbitHoleDoorJig"), "counts lines bounded, jigs last");
        Chk(clines[9].StartsWith("recloud counts-line lot=0x0000000000000001 extra 99:") && clines[9].Length < 470, "a long extra line is cut");
        Chk(!RecloudCore.SameLines(c1, new List<string> { c1[0], c1[0] }), "a twin is not the same census");
        Chk(!RecloudCore.SameLines(c1, new List<string> { c1[0] }), "one object fewer differs");
        Chk(RecloudCore.Missing(new List<string> { "a", "a", "b" }, new List<string> { "a", "b" }).Count == 1, "multiset difference");
        // docs/384 §17 quit repro: the unfixed quit re-identified the lot's objects (same classes, fresh ids) = must FAIL by id
        List<string> idWas = new List<string> { RecloudCore.CensusLine(0x10, "S.Fridge"), RecloudCore.CensusLine(0x11, "S.Mailbox"), RecloudCore.CensusLine(0x12, "S.Vehicles.CarSports"), RecloudCore.CensusLine(0x13, null) };
        List<string> idBug = new List<string> { RecloudCore.CensusLine(0x90, "S.Fridge"), idWas[1], idWas[2], idWas[3] };
        List<string> idD = new List<string>();
        Chk(RecloudCore.SameLines(RecloudCore.Classes(idWas), RecloudCore.Classes(idBug)), "id diff: the class compare cannot see the bug");
        Chk(RecloudCore.IdDiff(idWas, idBug, idD) == "FAIL matched=1/2 lost=1 new=1 loose=0", "id diff: a fresh id FAILs");
        Chk(idD.Count == 2 && idD[0] == "lost " + idWas[0] + " loose=0" && idD[1] == "new " + idBug[0] + " loose=0", "id diff: names both ids");
        Chk(RecloudCore.IdDiff(idWas, new List<string>(idWas), new List<string>()) == "PASS matched=2/2 lost=0 new=0 loose=0", "id diff: same ids pass");
        Chk(RecloudCore.IdDiff(idWas, new List<string> { idWas[0], idWas[1] }, new List<string>()) == "PASS matched=2/2 lost=0 new=0 loose=2", "id diff: a car and a native-only object are loose");
        Chk(RecloudCore.IdDiff(idWas, new List<string> { idWas[0] }, new List<string>()).StartsWith("FAIL matched=1/2 lost=1 new=0"), "id diff: a lost object FAILs");
        Chk(RecloudCore.IdDiff(idWas, new List<string> { idWas[0], idWas[1], idBug[0] }, new List<string>()).StartsWith("FAIL matched=2/2 lost=0 new=1"), "id diff: an extra object FAILs");
        Chk(RecloudCore.IdDiff(null, idWas, idD) == "HOLLOW no snapshot", "id diff: no snapshot is HOLLOW");
        Chk(RecloudCore.IdDiff(new List<string>(), new List<string>(), idD).StartsWith("HOLLOW") && RecloudCore.IdDiff(new List<string> { idWas[2], idWas[3] }, idWas, idD).StartsWith("HOLLOW"), "id diff: nothing to match is HOLLOW");
        // §86 a refused save page-in: the page's census plus the native-only objects beside it (c1205c8 reload-in 154/2)
        List<string> pg = new List<string> { RecloudCore.CensusLine(0x10, "S.Fridge"), RecloudCore.CensusLine(0x11, null) };
        List<string> bes = new List<string> { RecloudCore.CensusLine(0xA0, "S.WeatherStone"), RecloudCore.CensusLine(0xA1, null) };
        List<string> ps = RecloudCore.PagedSaveCensus(pg, bes, new List<ulong> { 0xA0 });
        Chk(ps.Count == 3 && ps.Contains(bes[1]) && !ps.Contains(bes[0]) && ps.Contains(pg[0]) && ps.Contains(pg[1]), "paged save census: page + native-only beside, a listed spawn left out");
        Chk(RecloudCore.SameLines(RecloudCore.Classes(ps), new List<string> { "<no script>", "<no script>", "S.Fridge" }), "paged save census: classes of page + beside native-only");
        Chk(RecloudCore.PagedSaveCensus(pg, new List<string>(), new List<ulong>()).Count == 2, "paged save census: nothing beside = the page");
        // §88 reload-in: c13 numbers (page native-only 0x11 + saved beside 0xA1 + one load-time native-only 0xB0, hidden=2)
        List<string> rn = new List<string> { pg[0], pg[1], bes[1], RecloudCore.CensusLine(0xB0, null) };
        Chk(RecloudCore.SameLines(RecloudCore.Classes(RecloudCore.ReloadNow(rn, ps, 2)), RecloudCore.Classes(ps)), "reload-in: a load-time native-only object beside the page is left out");
        Chk(RecloudCore.ReloadNow(rn, ps, 0).Count == 4, "reload-in: no hidden at the page-in leaves nothing out");
        Chk(RecloudCore.ReloadNow(new List<string> { pg[0], pg[1], bes[1], RecloudCore.CensusLine(0xB0, null), RecloudCore.CensusLine(0xB1, null) }, ps, 1).Count == 4, "reload-in: at most hidden left out");
        Chk(RecloudCore.ReloadNow(new List<string> { pg[0], pg[1], bes[1], RecloudCore.CensusLine(0xB0, "S.Fridge") }, ps, 2).Count == 4, "reload-in: a new script object always counts");
        Chk(RecloudCore.ReloadNow(new List<string> { pg[0], pg[1], bes[1] }, ps, 2).Count == 3, "reload-in: saved ids are never left out");
        // rerun1 numbers: the saved native-only 0xA1 reloads as 0xC0, the transient one already gone (hidden=2): nothing left out
        Chk(RecloudCore.ReloadNow(new List<string> { pg[0], pg[1], RecloudCore.CensusLine(0xC0, null) }, ps, 2).Count == 3, "reload-in: a saved native-only object under a new id still counts");
        // c13 numbers with the new id: 0xC0 (the saved one) + 0xB0 (load-time) -> one left out
        Chk(RecloudCore.SameLines(RecloudCore.Classes(RecloudCore.ReloadNow(new List<string> { pg[0], pg[1], RecloudCore.CensusLine(0xC0, null), RecloudCore.CensusLine(0xB0, null) }, ps, 2)), RecloudCore.Classes(ps)), "reload-in: renamed saved one kept, the surplus left out");
        // §83 duplicate guard
        List<string> gOut = new List<string> { RecloudCore.CensusLine(1, "S.Shelf"), RecloudCore.CensusLine(2, "S.Sofa") };
        List<string> gNow = new List<string> { RecloudCore.CensusLine(1, "S.Shelf"), RecloudCore.CensusLine(2, "S.Sofa"), RecloudCore.CensusLine(0x30, "S.Book") };
        Chk(RecloudCore.Grown(gOut, gNow, new List<ulong> { 0x30 }).Count == 0, "grown: a kept item joining the lot vector is not growth");
        Chk(RecloudCore.Grown(gOut, gNow, new List<ulong>()).Count == 1, "grown: an id new since the page-out is growth");
        Chk(RecloudCore.Grown(gOut, new List<string> { RecloudCore.CensusLine(1, "S.Shelf") }, null).Count == 0, "grown: a missing object is not growth (census check names it)");
        // owned effects (c1205c13 OL fountains / stereo): remade under new ids, named by owner + effect
        List<string> fOut = new List<string> { RecloudCore.CensusLine(1, "S.Fountain"), RecloudCore.EffectLine(1, 0x6D8EBE60), RecloudCore.EffectLine(2, 0xB119EAEF), RecloudCore.EffectLine(2, 0xB119EAEF) };
        List<string> fNow = new List<string>(fOut);
        Chk(RecloudCore.SameLines(fOut, fNow) && RecloudCore.Grown(fOut, fNow, null).Count == 0, "effect: same owner + effect after a page-in is equal, not growth");
        fNow.Add(RecloudCore.EffectLine(2, 0xB119EAEF));
        Chk(!RecloudCore.SameLines(fOut, fNow), "effect: a third speaker effect on the owner still differs");
        fNow = new List<string> { fOut[0], RecloudCore.EffectLine(3, 0x6D8EBE60), fOut[2], fOut[3] };
        Chk(!RecloudCore.SameLines(fOut, fNow) && RecloudCore.Grown(fOut, fNow, null).Count == 1, "effect: the effect under another owner differs and is growth");
        Chk(!RecloudCore.SameLines(fOut, new List<string> { fOut[0], RecloudCore.EffectLine(1, 0x11111111), fOut[2], fOut[3] }), "effect: another effect on the same owner differs");
        // §117 restated state effect (spawngate-repro-sv-1207 80A0: MoonDial 13A6C8FB out, 5C0B2BBE in)
        List<string> mOut = new List<string> { RecloudCore.CensusLine(8, "S.MoonDial"), RecloudCore.EffectLine(8, 0x13A6C8FB), RecloudCore.EffectLine(9, 0x6D8EBE60) };
        List<string> mNow = new List<string> { mOut[0], RecloudCore.EffectLine(8, 0x5C0B2BBE), mOut[2] };
        Converter<string, string> moon = delegate (string s) { return s.StartsWith("FX0000000000000008") ? "MoonDial" : "Fountain"; };
        List<string> mw, mn;
        List<string> rs = RecloudCore.RestatedFx(mOut, mNow, moon, out mw, out mn);
        Chk(rs.Count == 1 && RecloudCore.SameLines(mw, mn) && RecloudCore.Grown(mw, mn, null).Count == 0, "restated: MoonDial's one effect swapped for another is equal, not growth");
        Chk(RecloudCore.RestatedFx(mOut, mNow, delegate (string s) { return "Fountain"; }, out mw, out mn).Count == 0 && !RecloudCore.SameLines(mw, mn), "restated: the same swap on an unlisted owner still differs");
        mNow.Add(RecloudCore.EffectLine(8, 0x5C0B2BBE));
        Chk(RecloudCore.RestatedFx(mOut, mNow, moon, out mw, out mn).Count == 0 && RecloudCore.Grown(mw, mn, null).Count == 2, "restated: a MoonDial with two new effects is growth");
        Chk(RecloudCore.RestatedFx(mOut, new List<string> { mOut[0], mOut[2] }, moon, out mw, out mn).Count == 0 && !RecloudCore.SameLines(mw, mn), "restated: a lost MoonDial effect still differs");
        // §117 startup effects joining the vector (spawngate-repro-sv-1207 1B90: AlchemyStation 7 x 4888F8F6, none at the page-out)
        List<string> aOut = new List<string> { RecloudCore.CensusLine(5, "S.AlchemyStation") }, aNow = new List<string>(aOut);
        for (int i = 0; i < 7; i++) aNow.Add(RecloudCore.EffectLine(5, 0x4888F8F6));
        Converter<string, string> alch = delegate (string s) { return "AlchemyStation"; };
        List<string> an;
        Chk(RecloudCore.StartupFxJoined(aOut, aNow, alch, out an).Count == 1 && RecloudCore.SameLines(aOut, an) && RecloudCore.Grown(aOut, an, null).Count == 0, "startup fx: the 7 AlchemyStation candles joining the vector are equal, not growth");
        aNow.Add(RecloudCore.EffectLine(5, 0x4888F8F6));
        Chk(RecloudCore.StartupFxJoined(aOut, aNow, alch, out an).Count == 0 && RecloudCore.Grown(aOut, an, null).Count == 8, "startup fx: an 8th candle is growth");
        aNow.RemoveAt(aNow.Count - 1);
        Chk(RecloudCore.StartupFxJoined(aOut, aNow, delegate (string s) { return "Fountain"; }, out an).Count == 0 && !RecloudCore.SameLines(aOut, an), "startup fx: 7 effects on an unlisted owner still differ");
        aNow[1] = RecloudCore.EffectLine(5, 0x11111111);
        Chk(RecloudCore.StartupFxJoined(aOut, aNow, alch, out an).Count == 0 && !RecloudCore.SameLines(aOut, an), "startup fx: another effect among the 7 still differs");
        // §152 lines new since the page-out with a proven live maker (spawngate-repro-sv-1207 r1f: SocialJigOnePerson on the venue,
        // JunkPileSmall twinkle 0F5AC523)
        List<string> lmOut = new List<string> { RecloudCore.CensusLine(1, "S.Stereo") };
        List<string> lmNow = new List<string> { lmOut[0], RecloudCore.CensusLine(9, "Sims3.Gameplay.Core.SocialJigOnePerson"), RecloudCore.EffectLine(6, 0x0F5AC523) };
        List<string> lmn;
        Chk(RecloudCore.LiveMadeJoined(lmOut, lmNow, delegate (string s) { return "held"; }, out lmn).Count == 2 && RecloudCore.SameLines(lmOut, lmn) && RecloudCore.Grown(lmOut, lmn, null).Count == 0, "live made: a jig a Sim holds and a pile's own twinkle are not growth");
        Chk(RecloudCore.LiveMadeJoined(lmOut, lmNow, delegate (string s) { return s.StartsWith("FX") ? null : "held"; }, out lmn).Count == 1 && RecloudCore.Grown(lmOut, lmn, null).Count == 1, "live made: an unproven line still grows");
        Chk(RecloudCore.LiveMadeJoined(lmOut, new List<string> { RecloudCore.CensusLine(2, "S.X") }, delegate (string s) { return "held"; }, out lmn).Count == 1 && !RecloudCore.SameLines(lmOut, lmn), "live made: a missing page-out line is never joined");
        // §121 lost slotted effects restored at page-in (pagein-cost-sv-1207 Central Park: LoveTesterMachine 20E219DC x2 on two owners,
        // AppleBobbingContestTank 341A7835, fountain 91ABA34A remade by its owner)
        Chk(RecloudCore.Fnv1("ep8LoveTesterInactive") == 0x20E219DC && RecloudCore.Fnv1("ep8AppleBobbingRampDown") == 0x341A7835, "fx restore: FNV-1 of the effect name is the logged instance");
        List<string> lOut = new List<string> { RecloudCore.CensusLine(1, "S.LoveTesterMachine"), RecloudCore.EffectLine(1, 0x20E219DC), RecloudCore.EffectLine(2, 0x20E219DC), RecloudCore.EffectLine(3, 0x91ABA34A), RecloudCore.CensusLine(4, "S.Fountain") };
        List<string> lNow = new List<string> { lOut[0], lOut[3] };
        Dictionary<string, int> lost = RecloudCore.LostFx(lOut, lNow);
        Chk(lost.Count == 2 && !lost.ContainsKey(lOut[3]) && !lost.ContainsKey(lOut[0]), "fx restore: only the missing effect lines are lost, never an object line or a present effect");
        Chk(!RecloudCore.TakeLost(lost, 1, "ep8AppleBobbingRampDown") && !RecloudCore.TakeLost(lost, 3, "ep8LoveTesterInactive") && !RecloudCore.TakeLost(lost, 1, null), "fx restore: another effect name or another owner is not restored");
        Chk(RecloudCore.TakeLost(lost, 1, "ep8LoveTesterInactive") && !RecloudCore.TakeLost(lost, 1, "ep8LoveTesterInactive"), "fx restore: one restore per lost line, a second copy is not made");
        Chk(RecloudCore.TakeLost(lost, 2, "ep8LoveTesterInactive"), "fx restore: the other owner's lost effect restores");
        // §98 owner-less effects (d1 IP Plaza Park festival: stereoWallSpeakerFx, ep8LoveTesterInactive, ep10FirewalkPitHot, ep8AppleBobbingRampDown)
        Chk(RecloudCore.FxFate(false, false) == RecloudCore.kFxOrphanDrop, "effect fate: no slot parent drops with the lot");
        Chk(RecloudCore.FxFate(true, true) == RecloudCore.kFxOwned, "effect fate: owner on the lot remakes it");
        Chk(RecloudCore.FxFate(true, false) == RecloudCore.kFxOwnerOffLot, "effect fate: owner off the lot refuses");
        // §217.7 Egypt Temple tomb doors: native-only effect D1E6729E slotted to a door comes back live, same id, no slot parent
        Chk(RecloudCore.FxSlotRecord(true, 0x10) && !RecloudCore.FxSlotRecord(true, 0) && !RecloudCore.FxSlotRecord(false, 0x10), "fx re-slot: only a slotted effect is recorded");
        {
            Dictionary<ulong, RecloudCore.FxSlot> rec = new Dictionary<ulong, RecloudCore.FxSlot>();
            foreach (ulong[] e in new ulong[][] { new ulong[] { 0x500, 0xD1 }, new ulong[] { 0x540, 0xD2 }, new ulong[] { 0x550, 0xD3 }, new ulong[] { 0x560, 0xD4 }, new ulong[] { 0x580, 0xD5 } })
            { RecloudCore.FxSlot f = new RecloudCore.FxSlot(); f.Parent = e[1]; f.Slot = 0x318A282C; rec[e[0]] = f; }
            // 0x500 live unslotted (re-slot to D1), 0x540 live slotted elsewhere (left), 0x550 dead (left), 0x560 parent gone, 0x580 live unslotted (D5)
            Dictionary<ulong, bool> liveSet = new Dictionary<ulong, bool> { { 0x500, true }, { 0x540, true }, { 0x560, true }, { 0x580, true }, { 0xD1, true }, { 0xD2, true }, { 0xD3, true }, { 0xD5, true } };
            Dictionary<ulong, ulong> par = new Dictionary<ulong, ulong> { { 0x540, 0x99 } };
            int gone;
            List<KeyValuePair<ulong, ulong>> plan = RecloudCore.FxReslotPlan(rec, delegate (ulong v) { return liveSet.ContainsKey(v); }, delegate (ulong v) { ulong q; return par.TryGetValue(v, out q) ? q : 0; }, out gone);
            Dictionary<ulong, ulong> to = new Dictionary<ulong, ulong>(); foreach (KeyValuePair<ulong, ulong> kv in plan) to[kv.Key] = kv.Value;
            Chk(to.Count == 2 && to.ContainsKey(0x500) && to[0x500] == 0xD1 && to.ContainsKey(0x580) && to[0x580] == 0xD5, "fx re-slot: each live unslotted recorded effect goes back to its own recorded parent");
            Chk(!to.ContainsKey(0x540) && !to.ContainsKey(0x550), "fx re-slot: a slotted or dead effect is left alone");
            Chk(gone == 1 && !to.ContainsKey(0x560), "fx re-slot: a parent not live is skipped and counted");
            int g2; Chk(RecloudCore.FxReslotPlan(null, delegate (ulong v) { return true; }, delegate (ulong v) { return 0; }, out g2).Count == 0 && g2 == 0, "fx re-slot: no record, nothing re-slotted");
        }
        // 1209f: the pins a re-cloud refuses (the catch-up pick skips them)
        Chk(RecloudCore.PinReason(true, false, true) == "pinned: rabbit hole", "pin: a rabbit hole always pins");
        Chk(RecloudCore.PinReason(false, true, false) == "pinned: urnstone" && RecloudCore.PinReason(false, true, true) == null, "pin: an urnstone pins only without stable ids");
        Chk(RecloudCore.PinReason(false, false, false) == null, "pin: an ordinary object does not pin");
        string phBase = RecloudCore.PlaceholderTail(false, true, false, 0x1FUL, 1.9f, 2f, 3f), phChild = RecloudCore.PlaceholderTail(true, true, true, 1UL, 0f, 0f, 0f);
        Chk(phBase == " sim=0x000000000000001F household=npc pos=1,2,3 (retry)", "placeholder: EA's short-lived one names Sim, household kind, position and retries");
        Chk(phChild.Contains("household=household") && !phChild.Contains("(retry)"), "placeholder: a child placeholder stays a final refusal");
        Chk(RecloudCore.PlaceholderTail(false, false, false, 0UL, 0f, 0f, 0f).Contains("household=unknown"), "placeholder: unknown household said so");
        Type phB = typeof(Exception), phC = typeof(InvalidOperationException);   // stand-ins: base placeholder, ChildPlaceholder
        Chk(RecloudCore.LotRefusal(phB, phB, true) == "a placeholder Sim", "placeholder: base refused with the right lot");   // mutant: drop the base test
        Chk(RecloudCore.LotRefusal(phB, phB, false) == "a placeholder Sim", "placeholder: base refused with a wrong lot");   // mutant: sameLot test first
        Chk(RecloudCore.LotRefusal(phC, phB, true) == null, "placeholder: child with the right lot goes on");   // mutant: == to IsAssignableFrom
        Chk(RecloudCore.LotRefusal(phC, phB, false) == "its current lot is another lot", "placeholder: child with a wrong lot, final");   // mutant: null for a child
        Chk(RecloudCore.PlaceholderShort(typeof(Exception), typeof(Exception)) && !RecloudCore.PlaceholderShort(typeof(InvalidOperationException), typeof(Exception)), "placeholder: only the exact base type is short-lived");
        Dictionary<ulong, int> phN = new Dictionary<ulong, int>(); string phW = "a placeholder Sim (retry)";
        for (int i = 0; i < RecloudCore.kPhTries; i++) Chk(RecloudCore.PlaceholderCap(phW, phN, 5) == phW, "placeholder: retries under the cap");
        Chk(RecloudCore.PlaceholderCap(phW, phN, 5) == "a placeholder Sim" && RecloudCore.PlaceholderCap(phW, phN, 5) == "a placeholder Sim", "placeholder: over the cap the normal refusal");
        Chk(RecloudCore.PlaceholderCap(phW, phN, 6) == phW, "placeholder: the count is per lot");
        Chk(RecloudCore.PlaceholderCap("lot on fire (retry)", phN, 5) == "lot on fire (retry)" && RecloudCore.PlaceholderCap(phW, phN, 5) == phW, "placeholder: another answer resets");
        // script-task objects: the save ends their task (docs/handoff/recloud-scripttask-refuse-1222.md); the contained one is id 2 after its container 1
        Chk(RecloudCore.TaskRefusal(new ulong[] { 7 }, o => o == 7, null) == "object 0000000000000007 (id 7) runs a script task the save would end", "task: a threaded object refuses, not a (retry)");
        Chk(RecloudCore.TaskRefusal(new ulong[] { 1, 2 }, o => o == 2, null) == "object 0000000000000002 (id 2) runs a script task the save would end", "task: a contained threaded object refuses");
        Chk(RecloudCore.TaskRefusal(new ulong[] { 1, 2 }, o => false, null) == null, "task: none threaded passes");
        string tw = RecloudCore.TaskRefusal(new ulong[] { 3 }, o => { throw new InvalidOperationException(); }, null);
        Chk(tw == "object 0000000000000003 script task probe threw InvalidOperationException (unknown scope)", "task: a throwing probe refuses");
        Converter<ulong, IEnumerable<ulong>> held = o => o == 1 ? new ulong[] { 2 } : o == 2 ? new ulong[] { 3, 1 } : new ulong[0];
        Chk(RecloudCore.TaskRefusal(new ulong[] { 1 }, o => o == 3, held) == "object 0000000000000003 (id 3) runs a script task the save would end", "task: an object held two levels down refuses");
        Chk(RecloudCore.TaskRefusal(new ulong[] { 1 }, o => false, held) == null, "task: a contents cycle ends");
        Chk(RecloudCore.TaskRefusal(new ulong[] { 1 }, o => false, o => { throw new InvalidOperationException(); }) == "object 0000000000000001 contents walk threw InvalidOperationException (unknown scope)", "task: a throwing contents walk refuses");
        // §112 drop-born objects (12-07 SV Central Park festival: left=56 <no script>, ids newer than every vector object)
        // docs/370 §114 item 1: in-census diff rows in clouded-objdiff.ts ROW shape
        Chk(RecloudCore.DiffRow(0x7D6F001A00D62480UL, "missing", RecloudCore.EffectLine(0xF87500F611A1E000UL, 0x6fdb3ffeUL), "Stereo") == "cloudedborn: objdiff lot=0x7D6F001A00D62480 kind=missing class=<no_script> key=fx:6FDB3FFE id=- pos=- owner=F87500F611A1E000/Stereo", "diff row: effect by owner + instance");
        Chk(RecloudCore.DiffRow(1UL, "extra", RecloudCore.CensusLine(0xABUL, "Sims3.Gameplay.Objects.FoodObjects.Pumpkin"), null) == "cloudedborn: objdiff lot=0x0000000000000001 kind=extra class=Sims3.Gameplay.Objects.FoodObjects.Pumpkin key=- id=00000000000000AB pos=- owner=-", "diff row: script object by id");
        Chk(RecloudCore.DiffRow(1UL, "missing", RecloudCore.CensusLine(0xABUL, null), null).Contains(" class=<no_script> key=- id=00000000000000AB "), "diff row: native-only by id");
        // docs/370 §114 sliced drop: budget check before each object; the summary line the queue requires
        Chk(!CloudedLimits.Over(14999, CloudedLimits.kLoadMs) && CloudedLimits.Over(15000, CloudedLimits.kLoadMs) && CloudedLimits.kDropMs == 15000 && CloudedLimits.kRetryMs == 60000, "limits: load 15 s, take-out 5 s, queued take-out 60 s");
        Chk(!CloudedLimits.Hurry(2499, 5000) && CloudedLimits.Hurry(2500, 5000), "limits: full budget from half of the limit on");
        Chk(!CloudedLimits.Late(false, 1000000, 2000000, 6999999) && CloudedLimits.Late(false, 1000000, 2000000, 7000000) && CloudedLimits.Late(false, 2000000, 1000000, 7000000) && !CloudedLimits.Late(false, 2000000, 1000000, 6999999), "limits: a needed load is late 5 s after its deadline or its request, the later one");
        Chk(!CloudedLimits.Late(true, 1, 1, 99000000) && !CloudedLimits.Late(false, 1, long.MaxValue, 99000000), "limits: a preload or a load without deadline is never late");
        Chk(CloudedLimits.Line("load", 0x10UL, 15010, 15000, "finished") == "lot-limit: load lot=0x0000000000000010 ms=15010 limit-ms=15000 end=finished", "limits: line");
        // AW33 (sv-mbx-npchome-1215: queued-take-out lot=0 ms=192955/194078, one stale start shared by two queue hand-offs)
        long hT0 = 500000000L, hNow = hT0 + 193000000L;   // a harness / trigger begin 193 s ago
        Chk(CloudedLimits.HandT0(0, hNow) == hNow, "AW33 hand: a fresh lot waits from hNow");
        Chk(CloudedLimits.HandT0(hNow - 2000000L, hNow) == hNow - 2000000L, "AW33 hand: a retried lot waits from its first try");
        Chk(CloudedLimits.HandT0(hNow + 5, hNow) == hNow, "AW33 hand: a first try in the future is hNow");
        Chk(!CloudedLimits.Over((hNow - CloudedLimits.HandT0(0, hNow)) / 1000, CloudedLimits.kRetryMs) && CloudedLimits.Over((hNow - hT0) / 1000, CloudedLimits.kRetryMs), "AW33 hand: the first in-flight answer is not over the limit (the stale start was)");
        Chk(CloudedLimits.Over((hNow + 60000000L - CloudedLimits.HandT0(hNow, hNow)) / 1000, CloudedLimits.kRetryMs) && !CloudedLimits.Over((hNow + 59999000L - CloudedLimits.HandT0(hNow, hNow)) / 1000, CloudedLimits.kRetryMs), "AW33 hand: the wait ends at 60 s from the first try");
        Chk(CloudedLimits.LimitLot("recloud:0x7D6F001A00D62480", "recloud: REFUSED lot=0x0000000000000001 desim in flight (retry)") == 0x7D6F001A00D62480UL, "AW33 limit lot: the op's own lot first");
        Chk(CloudedLimits.LimitLot("recloud-npc", "recloud: REFUSED lot=0x7d6f001a00d62480 desim in flight (retry)") == 0x7D6F001A00D62480UL, "AW33 limit lot: else the answer's lot");
        Chk(CloudedLimits.LimitLot("recloud", "recloud: REFUSED desim in flight") == 0 && CloudedLimits.LimitLot(null, null) == 0 && LimitLotSafe("recloud:0x12", "lot=0x12") == 0 && LimitLotSafe("recloud:0x", "x lot=0x0000000000000") == 0, "AW33 limit lot: no full id = 0");
        Chk(CloudedLimits.LimitLot("recloud:0xFFFFFFFFFFFFFFFF", null) == ulong.MaxValue && CloudedLimits.LimitLot("recloud:0x0G00000000000000", "x lot=0x0000000000000010") == 0x10UL, "AW33 limit lot: all 16 digits, a bad digit falls back");
        // rc1219 U1: a pause/save hold is given back to the take-out wait, capped (long hard ceiling)
        long uT0 = 1000000L, uHeld = uT0 + 5000000L, uNow = uHeld + 190000000L;   // held 190 s
        Chk(RecloudCore.UnheldT0(uT0, uHeld, uNow) == uT0 + 190000000L, "U1 hold: the held 190 s go back to the start");
        Chk(!CloudedLimits.Over((uNow - RecloudCore.UnheldT0(uT0, uHeld, uNow)) / 1000, CloudedLimits.kRetryMs) && CloudedLimits.Over((uNow - uT0) / 1000, CloudedLimits.kRetryMs), "U1 hold: first answer after the hold is not over 60 s (the old start was)");
        Chk(RecloudCore.UnheldT0(uT0, 0, uNow) == uT0 && RecloudCore.UnheldT0(uT0, uNow, uNow) == uT0 && RecloudCore.UnheldT0(uT0, uNow + 1, uNow) == uT0, "U1 hold: no hold, empty or future hold changes nothing");
        Chk(RecloudCore.UnheldT0(uT0, uHeld, uHeld + 2 * RecloudCore.kHoldCreditUs) == uT0 + RecloudCore.kHoldCreditUs, "U1 hold: credit capped at kHoldCreditUs");
        Chk(RecloudCore.UnheldT0(uT0, uHeld, uHeld + RecloudCore.kHoldCreditUs) == uT0 + RecloudCore.kHoldCreditUs, "U1 hold: exactly the cap is given back");
        Chk(RecloudCore.SliceMore(0, RecloudCore.kSliceBudgetUs, 1) && !RecloudCore.SliceMore(RecloudCore.kSliceBudgetUs, RecloudCore.kSliceBudgetUs, 1) && RecloudCore.SliceMore(9999, 10000, 1) && !RecloudCore.SliceMore(10000, 10000, 1), "slice: work until the budget is used");
        Chk(RecloudCore.SliceMore(16000, 10000, 0) && !RecloudCore.SliceMore(16000, 10000, 1), "slice: one object per step even when the absorb used the budget (c1207r2f stall)");
        Chk(RecloudCore.kSliceBudgetUs >= 2000 && RecloudCore.kSliceBudgetUs + 2700 <= 8000, "slice: budget plus one average Destroy within 8 ms");
        {   // docs/12391: a reference appears on an already walked Sim mid-slice; the walk at the commit finds it (the lot stays in)
            string[] late = new string[2];
            RecloudCore.WalkNode<int> see = delegate(int s, System.Collections.Generic.Queue<int> q) { if (late[s] != null) late[s] += "!"; return true; };
            IEnumerator<bool> walk = RecloudCore.RootWalk<int>(new int[] { 0, 1 }, see);
            long now = 0;
            Chk(!RecloudCore.WalkStep(walk, 1, delegate { return ++now; }), "sliced walk: pauses after the first Sim");
            late[0] = "ref";
            Chk(RecloudCore.WalkStep(walk, long.MaxValue, delegate { return ++now; }) && late[0] == "ref", "sliced walk alone misses the late reference");
            RecloudCore.WalkStep(RecloudCore.RootWalk<int>(new int[] { 0, 1 }, see), long.MaxValue, delegate { return ++now; });
            Chk(late[0] == "ref!", "the walk at the commit sees it");
            {
                // docs/12391 marker: markers 2 and 5 go last, both parts keep their order, the input is untouched
                List<ulong> all = new List<ulong>(new ulong[] { 1, 2, 3, 4, 5, 6 });
                Func<List<ulong>, string> s = delegate (List<ulong> l) { return string.Join(",", l.ConvertAll(x => x.ToString()).ToArray()); };
                Chk(s(RecloudCore.MoveLast(all, x => x == 2 || x == 5)) == "1,3,4,6,2,5" && s(all) == "1,2,3,4,5,6", "marker-last: stable, copy");
                Chk(s(RecloudCore.MoveLast(all, x => false)) == "1,2,3,4,5,6" && s(RecloudCore.MoveLast(all, x => true)) == "1,2,3,4,5,6", "marker-last: none / all");
                Chk(RecloudCore.MoveLast(new List<ulong>(), x => true).Count == 0, "marker-last: empty");
            }
            {
                PurgeFake f = new PurgeFake();
                f.Items[1] = new List<ulong>(new ulong[] { 1, 2, 3 });
                f.Items[2] = null;
                f.Items[3] = new List<ulong>(new ulong[] { 2, 4, 2 });
                f.Names[1] = "odd";
                Chk(RecloudCore.PurgeLists<ulong>(f, typeof(PurgeFake), x => x == 2 || x == 3) == 4, "marker-purge: count");
                Chk(f.Items[1].Count == 1 && f.Items[1][0] == 1 && f.Items[3].Count == 1 && f.Items[3][0] == 4, "marker-purge: every list, kept ids stay");
                Chk(f.Loose.Count == 1, "marker-purge: a list outside a dictionary is left");
            }
            Chk(RecloudCore.Recheck(true, false) && RecloudCore.Recheck(false, true) && !RecloudCore.Recheck(false, false), "recheck: household / unknown scope and instantiated Sims");
            {
                string why;
                int[] sz = { 16, 32 }, ok = { 0, 0 }; long[] hs = { 1, 2 };
                List<int> c = RecloudCore.StampChanged(sz, hs, ok, sz, new long[] { 1, 2 }, ok, out why);
                Chk(c != null && c.Count == 0 && why == null, "stamp: unchanged passes");
                c = RecloudCore.StampChanged(sz, hs, ok, sz, new long[] { 1, 3 }, ok, out why);
                Chk(c != null && c.Count == 1 && c[0] == 1, "stamp: changed node (a new reference is a new hash) found");
                c = RecloudCore.StampChanged(sz, hs, ok, new int[] { 20, 32 }, hs, ok, out why);
                Chk(c != null && c.Count == 1 && c[0] == 0, "stamp: changed size found");
                Chk(RecloudCore.StampChanged(sz, hs, ok, sz, hs, new int[] { 0, 1 }, out why) == null && why == "unreadable", "stamp: freed node refused");
                Chk(RecloudCore.StampChanged(sz, hs, new int[] { 2, 0 }, sz, hs, ok, out why) == null && why == "unreadable", "stamp: unreadable at the walk refused");
                Chk(RecloudCore.StampChanged(sz, hs, ok, new int[] { 16 }, new long[] { 1 }, new int[] { 0 }, out why) == null && why == "count", "stamp: count refused");
                Dictionary<ulong, bool> seeded = new Dictionary<ulong, bool>(); seeded[5] = false; seeded[6] = true;
                Chk(RecloudCore.StampSeedDoubt(seeded, 5, false, true) == null && RecloudCore.StampSeedDoubt(seeded, 6, true, false) == null, "stamp: same status passes");
                Chk(RecloudCore.StampSeedDoubt(seeded, 5, true, false) == "household status" && RecloudCore.StampSeedDoubt(seeded, 6, false, false) == "household status", "stamp: household status change refused");
                Chk(RecloudCore.StampSeedDoubt(seeded, 7, false, true) == "new description" && RecloudCore.StampSeedDoubt(seeded, 7, true, false) == "new description" && RecloudCore.StampSeedDoubt(seeded, 7, false, false) == null, "stamp: new description");
                Chk(RecloudCore.StampExpand(2, false, 2, true) && RecloudCore.StampExpand(3, true, 1, false) && !RecloudCore.StampExpand(2, true, 2, true) && !RecloudCore.StampExpand(1, false, 2, false), "stamp: household reached first through an NPC expands again");
            }
            Chk(RecloudCore.WalkStale(5, 5, 9, 9) == null && RecloudCore.WalkStale(5, 6, 9, 9) != null && RecloudCore.WalkStale(0, 0, 9, 9) != null && RecloudCore.WalkStale(5, 5, 9, 10) != null, "lot change, unreadable stamp or new Sim set: stale");
        }
        {   // docs/384 §4.1 r2j absorb index: every dead one taken once, the live ones stay, none tested again once taken
            List<int> live = new List<int>(new int[] { 1, 2, 3, 4, 5, 6 }), taken = new List<int>();
            Predicate<int> dead = delegate (int v) { return v % 2 == 0 || v == 5; };
            int took = RecloudCore.TakeDead(live, dead, taken);
            live.Sort(); taken.Sort();
            Chk(took == 4 && taken.Count == 4 && string.Join(",", taken.ConvertAll(delegate (int v) { return v.ToString(); }).ToArray()) == "2,4,5,6"
                && string.Join(",", live.ConvertAll(delegate (int v) { return v.ToString(); }).ToArray()) == "1,3", "absorb index: dead ones leave, live ones stay");
            List<int> adj = new List<int>(new int[] { 2, 4, 6, 8 }), t2 = new List<int>();
            Chk(RecloudCore.TakeDead(adj, dead, t2) == 4 && adj.Count == 0 && t2.Count == 4, "absorb index: adjacent dead ones all taken");
            Chk(RecloudCore.TakeDead(live, dead, taken) == 0 && taken.Count == 4, "absorb index: a second pass takes nothing new");
        }
        // docs/384 §4.1 r2k destroy ring
        Chk(RecloudCore.RingIntact(10, 10, 4096) && RecloudCore.RingIntact(10, 4106, 4096), "ring: nothing new, or exactly a full ring, is intact");
        Chk(!RecloudCore.RingIntact(10, 4107, 4096) && !RecloudCore.RingIntact(-1, 5, 4096) && !RecloudCore.RingIntact(11, 10, 4096), "ring: overrun, off, head behind = gone");
        Chk(RecloudCore.RingStart(1000) == 1000 - RecloudCore.kRingPreWindow && RecloudCore.RingStart(100) == 0 && RecloudCore.RingStart(0) == 0, "ring: first read reaches the pre-window back, never below 0");
        Chk(RecloudCore.OutByDrop(true, true, false, true) && RecloudCore.OutByDrop(true, false, false, false), "ring: an ours record is the drop's, baseline or not");
        Chk(!RecloudCore.OutByDrop(false, false, false, true) && !RecloudCore.OutByDrop(false, true, false, false), "ring: a game record or the baseline explains it");
        Chk(RecloudCore.OutByDrop(false, false, false, false), "ring: dead without any record counts against the drop");
        Chk(RecloudCore.OutByDrop(false, false, true, true) && !RecloudCore.OutByDrop(false, true, true, false), "ring lost or off: the full walk's rule (not in the baseline)");
        Chk(RecloudCore.SliceLine(0x7D6F001A00D62480UL, 197, 6630.26, 1951.04, 16.36, 11.36, 0.84, null, 300) == "recloud: sliced lot=0x7D6F001A00D62480 ticks=197 total-ms=6630.3 busy-ms=1951.0 max-tick-ms=16.4 max-slice-ms=11.4 max-absorb-ms=0.8 budget-ms=5 item-ms=22.10", "slice: summary line");
        Chk(RecloudCore.SliceLine(1UL, 3, 1, 1, 1, 1, 1, "pagein must-load: festival", 0).EndsWith(" flushed-by=pagein-must-load:-festival"), "slice: flush reason one token");
        // triage 1209: the resumable static scan visits the same fields in the same order as one call; the stage and l3 lines; the careers random-pick rule
        {
            long clock = 0; int[] calls = new int[1];
            RecloudCore.NowUs now = delegate () { return clock; };
            List<int> scA = new List<int>(), scB = new List<int>();
            int nx = RecloudCore.ScanSlice(25, 0, long.MaxValue, now, delegate (int i) { scA.Add(i); clock += 3; });
            Chk(nx == 25 && scA.Count == 25, "scan slice: an endless budget is one call over every field");
            int next = 0;
            while (next < 25) { int before = next; next = RecloudCore.ScanSlice(25, next, 10, now, delegate (int i) { scB.Add(i); clock += 3; }); calls[0]++; Chk(next > before, "scan slice: every call makes progress"); }
            bool scSame = scA.Count == scB.Count; for (int q = 0; scSame && q < scA.Count; q++) scSame = scA[q] == scB[q];
            Chk(scSame && calls[0] > 1, "scan slice: sliced calls visit the same fields in the same order as one call (" + calls[0] + " calls)");
            Chk(calls[0] == 7, "scan slice: 25 fields at 3 us a field and a 10 us budget = 4 per call (7 calls, got " + calls[0] + ")");
            int z = 0; int n0 = RecloudCore.ScanSlice(25, 0, 0, now, delegate (int i) { z++; });
            Chk(n0 == 1 && z == 1, "scan slice: a zero budget still visits one field");
            Chk(RecloudCore.ScanSlice(0, 0, 10, now, delegate (int i) { z++; }) == 0 && RecloudCore.ScanSlice(25, 25, 10, now, delegate (int i) { z++; }) == 25 && z == 1, "scan slice: empty or finished = no visit");
            int last = RecloudCore.ScanSlice(5, 4, 0, now, delegate (int i) { z++; });
            Chk(last == 5 && z == 2, "scan slice: the last field ends the scan inside its call");
        }
        Chk(RecloudCore.EndLine(0x7D6F001A00D62480UL, 1.04, 2.5, 150.26, false, 3.0, 0.5) == "recloud: sliced-end lot=0x7D6F001A00D62480 ring-ms=1.0 dropborn-ms=2.5 static-ms=150.3 static=sync tokscan-ms=3.0 rest-ms=0.5 total-ms=157.3", "stage line: sync");
        Chk(CloudedLimits.DeferEndScan(true, "limit") && CloudedLimits.DeferEndScan(true, "frozen-timeout"), "end scan: a time-cap flush defers");
        Chk(!CloudedLimits.DeferEndScan(true, "save") && !CloudedLimits.DeferEndScan(true, "pagein fill") && !CloudedLimits.DeferEndScan(false, "limit"), "end scan: reader flushes and switch off scan at once");
        Chk(RecloudCore.EndLine(1UL, 0, 0, 0, true, 0, 0).Contains(" static=deferred "), "stage line: deferred");
        Chk(RecloudCore.StaticScanLine(0x7D6F001A00D62480UL, 3200, 40, 410.04, 380.5, 10.9, 2) == "clouded-ids: static scan lot=0x7D6F001A00D62480 fields=3200 ticks=40 total-ms=410.0 busy-ms=380.5 max-tick-ms=10.9 dangling=2 budget-ms=5", "static scan line");
        Chk(RecloudCore.TokKindName(RecloudCore.kTokObject) == "object" && RecloudCore.TokKindName(RecloudCore.kTokStatic) == "static" && RecloudCore.TokKindName(RecloudCore.kTokStaticKey) == "static-key"
            && RecloudCore.TokKindName(RecloudCore.kTokDescription) == "description" && RecloudCore.TokKindName(RecloudCore.kTokHousehold) == "household" && RecloudCore.TokKindName(RecloudCore.kTokSim) == "sim"
            && RecloudCore.TokKindName(RecloudCore.kTokLot) == "lot" && RecloudCore.TokKindName(RecloudCore.kTokStaticPath) == "static-path" && RecloudCore.TokKindName(0) == "kind0" && RecloudCore.TokKindName(9) == "kind9", "unresolved: kind names");
        int[] uk = new int[10]; uk[RecloudCore.kTokObject] = 598; uk[RecloudCore.kTokSim] = 2;
        Chk(RecloudCore.UnresolvedKinds(uk) == "object:598,sim:2" && RecloudCore.UnresolvedKinds(new int[10]) == "none", "unresolved: kind counts");
        Chk(RecloudCore.UnresolvedLine(0x6C11001C82372890UL, 1, RecloudCore.kTokObject, 0x1234UL, "", "", "", "born-lot=0xA 0000000000001234:Sims3.X") == "recloud: unresolved lot=0x6C11001C82372890 #1 kind=object id=0x0000000000001234 census=born-lot=0xA 0000000000001234:Sims3.X", "unresolved: object line with the census class");
        Chk(RecloudCore.UnresolvedLine(1UL, 2, RecloudCore.kTokStaticKey, 0UL, "T", "f", "k", null) == "recloud: unresolved lot=0x0000000000000001 #2 kind=static-key id=0x0000000000000000 type=T.f:k census=none", "unresolved: static key line, no census");
        Chk(RecloudCore.UnresolvedLine(1UL, 3, RecloudCore.kTokStatic, 0UL, "T", "f", "", null).Contains(" type=T.f census=none"), "unresolved: static line, no key part");
        {   // careers random picks: an NPC school level / performance career from none; household, selected, unknown scope never
            string sch1 = "Elementary:1@LOT/1,2", sch2 = "Elementary:2@LOT/1,2", hs = "HighSchool:1@LOT/3,4", doc = "Medical:1@LOT/5,6";
            Chk(RecloudCore.RandomCareerPick(false, "-", sch1, "-", sch2), "career pick: an NPC school level changed");
            Chk(RecloudCore.RandomCareerPick(false, "-", "-", "-", sch1), "career pick: an NPC school from none");
            Chk(!RecloudCore.RandomCareerPick(true, "-", sch1, "-", sch2) && !RecloudCore.RandomCareerPick(true, "-", "-", "Singer:1@x", "-"), "career pick: household, selected and unknown scope never");
            Chk(!RecloudCore.RandomCareerPick(false, "-", sch1, "-", "-"), "career pick: a school dropped is no pick");
            Chk(!RecloudCore.RandomCareerPick(false, "-", sch1, "-", hs), "career pick: another school is no pick");
            Chk(!RecloudCore.RandomCareerPick(false, doc, sch1, "-", sch2), "career pick: a lost job with a school change is no pick");
            Chk(!RecloudCore.RandomCareerPick(false, doc, "-", doc, "-") && !RecloudCore.RandomCareerPick(false, "-", "-", "-", "-"), "career pick: equal rows are no pick");
            Chk(RecloudCore.RandomCareerPick(false, "-", "-", "Singer:1@x", "-") && RecloudCore.RandomCareerPick(false, "-", "-", "Magician:2@x", "-"), "career pick: Singer / Magician from none");
            Chk(!RecloudCore.RandomCareerPick(false, "-", "-", "Acrobat:1@x", "-") && !RecloudCore.RandomCareerPick(false, "-", "-", "Dancer:1@x", "-") && !RecloudCore.RandomCareerPick(false, "-", "-", "Comedian:1@x", "-"), "career pick: Acrobat, Dancer, Comedian are not accepted (not verified EA random)");
            Chk(!RecloudCore.RandomCareerPick(false, "-", "-", doc, "-"), "career pick: a job from none that is no performance career is no pick");
            Chk(!RecloudCore.RandomCareerPick(false, doc, "-", "Singer:1@x", "-"), "career pick: a performance career replacing a job is no pick");
            Chk(RecloudCore.RandomCareerPick(false, "-", sch1, "Singer:1@x", sch1), "career pick: a performance career beside an unchanged school");
            Chk(RecloudCore.RandomCareerPick(false, "-", sch1, "-", sch2) && !RecloudCore.RandomCareerPick(false, "-", sch1, "Singer:1@x", sch2), "career pick: a school change with a new job is no pick");
            Chk(!RecloudCore.RandomCareerPick(false, null, "-", "-", sch1) && !RecloudCore.RandomCareerPick(false, "-", null, "-", sch1) && !RecloudCore.RandomCareerPick(false, "-", "-", null, sch1) && !RecloudCore.RandomCareerPick(false, "-", "-", "-", null), "career pick: a missing part is no pick");
            Chk(!RecloudCore.RandomCareerPick(false, "-", "Elem:1@x", "-", "Elementary:1@x"), "career pick: a school whose guid only starts like the old one is another school");
            string diner = "Culinary:2@F59000329F015050/306,1494", bistro = "Culinary:2@FFFFFFFFFFFFFFFF/-20000,-20000";
            Chk(RecloudCore.RandomCareerPick(false, diner, "-", bistro, "-") && RecloudCore.RandomCareerPick(false, diner, sch1, bistro, sch1), "career pick: an NPC's work location between two bound buildings");
            Chk(!RecloudCore.RandomCareerPick(true, diner, "-", bistro, "-"), "career pick: a household / selected / unknown-scope work location change still differs");
            Chk(!RecloudCore.RandomCareerPick(false, diner, "-", "Culinary:2@none", "-") && !RecloudCore.RandomCareerPick(false, "Culinary:2@none", "-", bistro, "-") && !RecloudCore.RandomCareerPick(false, diner, "-", "Culinary:2@", "-"), "career pick: an empty location on either side still differs");
            Chk(!RecloudCore.RandomCareerPick(false, diner, "-", "Culinary:3@FFFFFFFFFFFFFFFF/-20000,-20000", "-") && !RecloudCore.RandomCareerPick(false, diner, "-", "Medical:2@FFFFFFFFFFFFFFFF/-20000,-20000", "-"), "career pick: another level or career at the new location still differs");
            Chk(!RecloudCore.RandomCareerPick(false, diner, sch1, bistro, sch2), "career pick: a location change with a school change still differs");
            Chk(!RecloudCore.IsPerformance(null) && !RecloudCore.IsPerformance("Singer") && !RecloudCore.IsPerformance(":1"), "career pick: no guid separator = not a performance career");
        }

        List<ulong> dp = new List<ulong>(new ulong[] { 1, 2 });
        Chk(RecloudCore.DropPending(dp, delegate (ulong o) { return o == 2; }, delegate (ulong o) { return false; }) == 2, "drop-pending: a handle without its world object waits");
        Chk(RecloudCore.DropPending(dp, delegate (ulong o) { return true; }, delegate (ulong o) { return true; }) == 0, "drop-pending: live objects never wait");
        Chk(RecloudCore.DropPending(dp, delegate (ulong o) { return false; }, delegate (ulong o) { return false; }) == 0, "drop-pending: drained = go");
        List<ulong> dw = new List<ulong>(new ulong[] { 1, 2, 3, 4 });   // 1, 2 pending; 3 live; 4 gone
        Chk(RecloudCore.DropPendingCount(dw, delegate (ulong o) { return o <= 3; }, delegate (ulong o) { return o == 3; }) == 2, "drop-wait: only handles without a world object count");
        Chk(RecloudCore.DeferCause(0, true) == "settle" && RecloudCore.DeferCause(5, false) == "script-handles" && RecloudCore.DeferCause(5, true) == "both", "drop-wait: the deferred line names what held the page-in");
        Chk(RecloudCore.DropWaitLine(0x1A, 1234567, 5, 1000000) == "recloud: drop-wait released lot=0x000000000000001A ms=1234 handles=5 settle-over=yes" && RecloudCore.DropWaitLine(0x1A, 0, 1, 999999).EndsWith("settle-over=no"), "drop-wait: released line");
        Chk(RecloudCore.DropStuck(5000000, false) && !RecloudCore.DropStuck(4999999, false) && !RecloudCore.DropStuck(5000000, true), "drop-stuck: told once, after 5 s");
        Chk(!RecloudCore.PageInAfterFlush(true, long.MaxValue) && !RecloudCore.PageInAfterFlush(false, 0) && !RecloudCore.PageInAfterFlush(false, 999999) && RecloudCore.PageInAfterFlush(false, 1000000) && RecloudCore.PageInAfterFlush(false, long.MaxValue), "slice: a lot flushed now or < 1 s ago waits; never flushed or older pages in");
        {   // ip-clouded-sweep-1208x3: the port's drop ended by itself and a must-load page-in right after it gave 1 of 22 objects
            Dictionary<ulong, long> ended = new Dictionary<ulong, long>();
            RecloudCore.NoteFlush(ended, 0x08F3005353628460UL, 5000000);
            Chk(!RecloudCore.PageInAfterFlush(false, RecloudCore.SinceFlushUs(0x08F3005353628460UL, ended, 5000000)) && !RecloudCore.PageInAfterFlush(false, RecloudCore.SinceFlushUs(0x08F3005353628460UL, ended, 5463000))
                && RecloudCore.PageInAfterFlush(false, RecloudCore.SinceFlushUs(0x08F3005353628460UL, ended, 6000000)), "drop end: a page-in waits 1 s after the lot's own drop end");
        }
        Chk(RecloudCore.DropBornGoes(false, false, true, false), "drop-born: an owner-less effect made by the drop goes");
        Chk(!RecloudCore.DropBornGoes(true, false, true, false), "drop-born: a vector object is never swept here");
        Chk(!RecloudCore.DropBornGoes(false, true, true, false), "drop-born: an object with a script proxy stays (FAIL)");
        Chk(!RecloudCore.DropBornGoes(false, false, false, false), "drop-born: a native-only non-effect stays (FAIL)");
        Chk(!RecloudCore.DropBornGoes(false, false, true, true), "drop-born: an effect with a live slot parent stays (FAIL)");
        List<string> oOut = new List<string>(fOut); oOut.Add(RecloudCore.CensusLine(0xF87500F60C223A20, null));
        oOut.Remove(RecloudCore.CensusLine(0xF87500F60C223A20, null));   // RcOrphanFx takes it out of `before`
        Chk(RecloudCore.SameLines(oOut, new List<string>(fOut)), "orphan effect: dropped and not remade, census equal");
        List<string> oNow = new List<string>(fOut); oNow.Add(RecloudCore.CensusLine(0xF87500F60C223A20, null));
        Chk(!RecloudCore.SameLines(oOut, oNow), "orphan effect: one that outlives the drop or comes back still differs");
        Chk(RecloudCore.ClassOf(c1[0]) == "Bookshelf", "class part of a census line");
        Chk(RecloudCore.Hash(new List<string>()) == 2166136261u && RecloudCore.Hash(c1) != RecloudCore.Hash(new List<string> { c1[1], c1[0] }), "FNV over the sorted lines (order matters, callers sort)");

        // ---- D3, exact rule (§75.10): every re-clouded lot is changed (a page row, paged in by the save) ----
        // moved-object fixture: an NPC moved the bookshelf; the id:class census still equals the born census
        List<string> poseBorn = new List<string> { RecloudCore.PoseLine("Bookshelf", 10f, 0f, 20f, 1f, 0f), RecloudCore.PoseLine("Counter", 12f, 0f, 20f, 0f, 1f) };
        List<string> poseMoved = new List<string> { RecloudCore.PoseLine("Bookshelf", 10.5f, 0f, 20f, 1f, 0f), RecloudCore.PoseLine("Counter", 12f, 0f, 20f, 0f, 1f) };
        Chk(RecloudCore.SameLines(c1, c2) && !RecloudCore.SameLines(poseBorn, poseMoved), "moved fixture: census equal, pose differs");
        Chk(!RecloudCore.Unchanged(c1, c2, 0), "moved object, census equal to the born baseline: changed (never refilled from the world file)");
        // state-change fixture: rotated / dirtied / broken / an inventory or script-field change: census equal, page differs
        List<string> poseTurned = new List<string> { RecloudCore.PoseLine("Bookshelf", 10f, 0f, 20f, -1f, 0f), poseBorn[1] };
        Chk(!RecloudCore.SameLines(poseBorn, poseTurned), "state fixture: a rotation shows in the pose");
        Chk(!RecloudCore.Unchanged(c2, c1, 0), "state change, census equal: changed");
        Chk(!RecloudCore.Unchanged(c1, null, 0), "no born baseline: changed");
        Chk(!RecloudCore.Unchanged(c1, new List<string> { c1[0] }, 0), "differs from the baseline (an NPC or a spawn changed it): changed");
        Chk(!RecloudCore.Unchanged(c1, c2, 1), "a kept object: changed");
        Chk(RecloudCore.KeepPose(poseBorn, poseMoved) == poseBorn && RecloudCore.KeepPose(null, poseMoved) == poseMoved, "§207 save keep of a pending lot saves the page-out pose, the live one only without it");
        Chk(RecloudCore.PoseLine("A", 1.004f, 0f, 0f, 0f, 1f) == "A@1.00,0.00,0.00/0.00,1.00" && RecloudCore.PoseLine(null, 0f, 0f, 0f, 0f, 0f).StartsWith("?@"), "pose line format (invariant, cm)");

        // ---- save page-in selection ----
        Chk(RecloudCore.SavePageIn(0x00800000) && RecloudCore.SavePageIn(0x00800000 | 32) && RecloudCore.SavePageIn(0x00800001), "page rows (CL_PAGED bit 23) page in at the save");
        Chk(!RecloudCore.SavePageIn(16) && !RecloudCore.SavePageIn(32) && !RecloudCore.SavePageIn(0) && !RecloudCore.SavePageIn(8), "born rows (KEEPS 16, PROXY 32, CL_WBDATA 8) stay clouded");
        Chk(!RecloudCore.SavePageIn(-1), "no row: nothing to page in");

        // ---- pick order ----
        Chk(RecloudCore.PickRank(true, true) < RecloudCore.PickRank(false, true), "changed lots first");
        Chk(RecloudCore.PickRank(false, true) < RecloudCore.PickRank(false, false), "then lots with a born baseline");
        List<int> po = RecloudCore.PickOrder(new List<int> { 2, 1, 0, 1, 0 });
        Chk(string.Join(",", po.ConvertAll(x => x.ToString()).ToArray()) == "2,4,1,3,0", "pick order: by rank, ties in world order, every lot once");

        // ---- D1 token key ----
        Chk(RecloudCore.TokenKind(true, false, false, false, true) == RecloudCore.kTokSim, "a Sim keys by SimDescriptionId, not its ObjectId");
        Chk(RecloudCore.TokenKind(false, true, false, false, false) == RecloudCore.kTokDescription, "description by SimDescriptionId");
        Chk(RecloudCore.TokenKind(false, false, true, false, false) == RecloudCore.kTokHousehold, "household by HouseholdId");
        Chk(RecloudCore.TokenKind(false, false, false, true, true) == RecloudCore.kTokLot, "a lot keys by LotId, not its ObjectId");
        Chk(RecloudCore.TokenKind(false, false, false, false, true) == RecloudCore.kTokObject, "other objects by ObjectGuid");
        Chk(RecloudCore.TokenKind(false, false, false, false, false) == 0, "anything else is no kind token");

        // ---- reflection walk steps (docs/370 §29) ----
        List<object> kids = new List<object>();
        Holder h = new Holder(); h.I = 3; h.S = "x"; h.E = DayOfWeek.Monday; h.P = new Plain(); h.R = new RefStruct(); h.R.O = new object(); h.O = new object();
        h.Pts = new Plain[100000]; h.Objs = new object[] { new object(), null, "leaf", new object() };
        System.Reflection.FieldInfo[] hf = RecloudCore.Fields(typeof(Holder));
        Chk(string.Join(",", Array.ConvertAll(hf, f => f.Name)) == "R,O,Pts,Objs", "fields: primitive, string, enum and ref-free struct fields left out (" + string.Join(",", Array.ConvertAll(hf, f => f.Name)) + ")");
        Chk(ReferenceEquals(hf, RecloudCore.Fields(typeof(Holder))), "fields read once per type (cached)");
        Chk(RecloudCore.Children(h, kids, 100) && kids.Count == 4, "children: the boxed ref struct, the object and both arrays");
        Chk(RecloudCore.Children(h.Pts, kids, 10) && kids.Count == 0, "a ref-free struct array has no children (not 100000 boxes)");
        Chk(RecloudCore.Children(h.Objs, kids, 10) && kids.Count == 2, "an object array: its non-leaf elements");
        Chk(!RecloudCore.Children(h.Objs, kids, 3), "more elements than the budget: incomplete (false), never a silent partial list");
        Chk(!RecloudCore.Children(h, kids, 3), "more fields than the budget: incomplete");
        // docs/389 S3: fields that only hold leaves (delegates, Type / MemberInfo) are not read; same children, same order, same budget answer
        Chk(RecloudCore.LeafOnlyField(typeof(Action)) && RecloudCore.LeafOnlyField(typeof(EventHandler)) && RecloudCore.LeafOnlyField(typeof(Type)) && RecloudCore.LeafOnlyField(typeof(MethodInfo)), "walk: delegate / Type / MemberInfo fields are leaf-only");
        Chk(!RecloudCore.LeafOnlyField(typeof(object)) && !RecloudCore.LeafOnlyField(typeof(List<Action>)) && !RecloudCore.LeafOnlyField(typeof(Action[])) && !RecloudCore.LeafOnlyField(typeof(System.Collections.IEnumerable)) && !RecloudCore.LeafOnlyField(typeof(LeafMix)), "walk: object / list / array / interface / class fields are read");
        LeafMix lm = new LeafMix(); lm.A = delegate { }; lm.T = typeof(int); lm.M = typeof(LeafMix).GetMethod("ToString"); lm.O1 = new Action(delegate { }); lm.O2 = new List<int>(); lm.L = new List<Action>(); lm.Arr = new Action[1]; lm.Next = new LeafMix(); lm.Box = 3;
        List<object> want = new List<object>();
        foreach (FieldInfo f in RecloudCore.Fields(typeof(LeafMix))) { object v = f.GetValue(lm); if (!RecloudCore.Leaf(v)) want.Add(v); }
        bool sameKids = RecloudCore.Children(lm, kids, 100) && kids.Count == want.Count && want.Count == 4;
        for (int i = 0; sameKids && i < want.Count; i++) sameKids = ReferenceEquals(kids[i], want[i]);
        Chk(sameKids, "walk: children with leaf-only fields skipped = children of every field (" + kids.Count + " / " + want.Count + ")");
        Chk(RecloudCore.WalkFields(typeof(LeafMix)).Length == RecloudCore.Fields(typeof(LeafMix)).Length - 3, "walk: the three leaf-only fields are left out");
        Chk(!RecloudCore.Children(lm, kids, 3) && RecloudCore.Children(lm, kids, 4), "walk: same budget answer at the edge (4 children)");
        Chk(RecloudCore.Children(new Derived(), kids, 10) && kids.Count == 2, "fields up the class chain");
        // a bucket chain costs no depth: both entries of a collided bucket are expanded, a chain loop ends, other Next fields cost depth
        FakeBcl.Dictionary<int, Plain>.Slot b1 = new FakeBcl.Dictionary<int, Plain>.Slot(), b2 = new FakeBcl.Dictionary<int, Plain>.Slot();
        b1.Value = new Holder { O = new object() }; b2.Value = new Holder { O = new object() }; b1.Next = b2; b2.Next = b1;
        Dictionary<object, bool> got = DepthWalk(new object[] { b1 }, 3);
        Chk(got.ContainsKey(((Holder)b1.Value).O) && got.ContainsKey(((Holder)b2.Value).O) && got.Count == 7, "walk: both entries of one bucket reached, the chain loop ends (" + got.Count + ")");
        Dictionary<object, bool> own = new Dictionary<object, bool>();
        List<int> at = new List<int>();
        ChainStep(b1, 3, own, at);
        Chk(own.ContainsKey(b2) && at.Count == 2 && at[0] == 4 && at[1] == 4, "walk: own-queue walk queues both entries of one bucket at one depth, the loop ends (" + at.Count + ")");
        Node n3 = new Node { Next = new Node { Next = new Node { Next = new Node() } } };
        got = DepthWalk(new object[] { n3 }, 2);
        Chk(got.ContainsKey(n3.Next) && !got.ContainsKey(n3.Next.Next), "walk: a Next that is not a bucket chain costs depth");
        // timing self-check: a 60000-node walk (the household walk's cap) must stay well under a frame budget per 1000 nodes
        Node root = new Node(), cur = root;
        for (int i = 0; i < 60000; i++) { cur.Next = new Node(); cur = cur.Next; }
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        int walked = 0;
        for (object o = root; o != null; walked++) { RecloudCore.Children(o, kids, 10); o = kids.Count > 0 ? kids[0] : null; }
        sw.Stop();
        Console.WriteLine("recloud walk timing: " + walked + " nodes " + sw.ElapsedMilliseconds + " ms (host .NET; Mono 2 in game is slower)");
        Chk(walked == 60001 && sw.ElapsedMilliseconds < 500, "60000-node walk under 500 ms on the host");

        // ---- clouded task per world epoch (docs/370 §32) ----
        Chk(RecloudCore.TaskNeeded(-1, 3, true), "no task yet: start one");
        Chk(!RecloudCore.TaskNeeded(3, 3, true), "task serves this epoch: no second one");
        Chk(RecloudCore.TaskNeeded(2, 3, true), "world reloaded while the old task winds down: new task");
        Chk(RecloudCore.TaskNeeded(-1, 3, true) && !RecloudCore.TaskNeeded(-1, 3, false), "native not live: none");

        // R3 (docs/370 §66): a task serves the epoch it was created for
        Chk(RecloudCore.TaskRuns(3, 3, false), "task of this epoch runs");
        Chk(!RecloudCore.TaskRuns(3, 5, false), "task queued for epoch 3, first frame at epoch 5 (two reloads): ends, epoch 5 has its own");
        Chk(!RecloudCore.TaskRuns(3, 3, true), "world shutting down: ends");
        // R5: a queued re-cloud waits while paused or saving (our pre-save page-in included)
        Chk(RecloudCore.StepRuns(true, false, false), "job, live, no save: runs");
        Chk(!RecloudCore.StepRuns(true, false, true), "job during the save page-in: waits");
        Chk(!RecloudCore.StepRuns(true, true, false) && !RecloudCore.StepRuns(false, false, false), "paused or no job: nothing");
        // R2: the static-field scan runs once per set of assemblies; values are read by the caller each time
        RecloudCore.FieldScan scan = new RecloudCore.FieldScan();
        Predicate<FieldInfo> strings = delegate(FieldInfo f) { return f.FieldType == typeof(string); };
        System.Reflection.Assembly[] one = { typeof(RecloudTest).Assembly };
        List<FieldInfo> s1 = scan.Get(one, strings), s2 = scan.Get(one, strings);
        Chk(scan.Builds == 1 && ReferenceEquals(s1, s2), "statics scanned once, reused at the next re-cloud");
        Chk(s1.Exists(delegate(FieldInfo f) { return f.Name == "sScanProbe"; }) && !s1.Exists(delegate(FieldInfo f) { return f.Name == "kScanConst"; }), "scan keeps static fields, skips literals");
        scan.Get(new System.Reflection.Assembly[] { typeof(RecloudTest).Assembly, typeof(object).Assembly }, strings);
        Chk(scan.Builds == 2, "a new assembly set rescans");
        // rc1k root cause (docs/370 §78): EA writer model. Records sit at 0-based slots; mVisited (TryAdd) gives 1-based indexes; an
        // ObjectRef writes the visited index and the reader takes table[ref - 1] (0 = null). AddObject returns the slot.
        {
            List<string> records = new List<string> { "lot object A", "lot object B" };   // slots 0, 1 written before the seed
            Dictionary<string, int> visited = new Dictionary<string, int>();
            string[] outside = { "PlantDef Big Ol Tree", "PlantDef Ground Vines", "Sim X" };
            foreach (string o in outside) { records.Add("token " + o); visited[o] = RecloudCore.VisitedIndex(records.Count - 1); }
            bool all = true;
            foreach (string o in outside) { int vi = visited[o]; string read = vi == 0 ? null : records[vi - 1]; if (read != "token " + o) all = false; }
            Chk(all, "a seeded outside reference reads back its own token (not the record before it)");
            Chk(RecloudCore.VisitedIndex(0) == 1, "the first record (slot 0) is visited index 1, never 0 (= null)");
        }
        // §78.3: retry gap while Sims or ghosts leave a lot
        Chk(RecloudCore.RetryGapUs(0) == RecloudCore.kRetryGapMinUs, "first retry after the minimum gap, not the next frame");
        Chk(RecloudCore.RetryGapUs(4000000L) == 500000L, "gap grows with the wait (4 s waited: 0.5 s)");
        Chk(RecloudCore.RetryGapUs(59000000L) == RecloudCore.kRetryGapMaxUs, "gap capped at 1 s (a Sim gone is seen within 1 s)");
        // rc1219: the queued-take-out limit line names the job's lot
        Chk(RecloudCore.JobLot("recloud:0x6C11001BA64BDAF0") == 0x6C11001BA64BDAF0UL, "a single-lot job names its lot");
        Chk(RecloudCore.JobLot("recloud:0x0000000000000010,0x0000000000000020") == 0UL, "a lot list names no lot");
        Chk(RecloudCore.JobLot("recloud-npc") == 0UL && RecloudCore.JobLot("recloud") == 0UL && RecloudCore.JobLot(null) == 0UL, "an NPC, any-lot or no job names no lot");
        Chk(RecloudCore.JobLot("recloud:0xZZ") == 0UL, "an unparsable id names no lot");
        Chk(RecloudCore.JobLot("recloud:6C11001BA64BDAF0") == 0UL, "an id without the 0x prefix names no lot");
        // rerun-open-1209: picking ops keep their pick across retries; explicit lists and units do not pick
        Chk(RecloudCore.PickKept("recloud"), "bare recloud keeps its pick (olfxjig 1209: Bennett Obi faded 4x)");
        Chk(RecloudCore.PickKept("recloud-npc"), "recloud-npc keeps its pick (bp-tpgate-refuse 1208k)");
        Chk(RecloudCore.PickKept("recloud-kind:junkyard"), "recloud-kind keeps its pick");
        Chk(!RecloudCore.PickKept("recloud:0x0000000000000001"), "an explicit list is not a pick");
        Chk(!RecloudCore.PickKept("recloud-unit"), "a unit op is not a pick");
        Chk(!RecloudCore.PickKept(null), "no op: nothing kept");
        // §11.9: routes across a re-cloud lot
        Chk(RecloudCore.RouteStep(true, true, false, 0) == RecloudCore.kRtRefuse && RecloudCore.RouteStep(true, false, true, 9000000L) == RecloudCore.kRtRefuse,
            "household / unknown-scope route: refuses, even long after (never cancelled)");
        Chk(RecloudCore.RouteStep(false, false, false, 0) == RecloudCore.kRtCancel && RecloudCore.RouteStep(false, true, false, 9000000L) == RecloudCore.kRtCancel,
            "NPC route: EA cancel first, near or reach");
        Chk(RecloudCore.RouteStep(false, true, true, 1999999L) == RecloudCore.kRtWait, "NPC cancelled < 2 s ago: wait (no fade before the ceiling)");
        Chk(RecloudCore.RouteStep(false, true, true, 2000000L) == RecloudCore.kRtFade, "NPC still routing to the lot at the 2 s ceiling: EA fade");
        Chk(RecloudCore.RouteStep(false, false, true, 2000000L) == RecloudCore.kRtClear, "NPC only routing near after its cancel: no longer holds the lot");
        Chk(RecloudCore.CancelKept(0) && RecloudCore.CancelKept(450000000L) && !RecloudCore.CancelKept(600000000L) && !RecloudCore.CancelKept(-1), "a kept cancel covers the 60 s queues and the 8 stone tries, ends at 10 minutes");
        Chk(RecloudCore.RouteCancelsKeeper(false, true) && !RecloudCore.RouteCancelsKeeper(true, true) && !RecloudCore.RouteCancelsKeeper(false, false),
            "situation-named route: non-household is cancelled, household / unknown scope keeps the refusal, switch off keeps the hold");
        // a game-started op (second mark, save-all) that a Sim holds keeps the lot in and is not asked again
        Chk(RecloudCore.GameOp(7, true, 0, 0) && RecloudCore.GameOp(7, false, 7, 0) && RecloudCore.GameOp(7, false, 0, 7), "trigger, second mark and save-all ops are the game's");
        Chk(!RecloudCore.GameOp(7, false, 0, 0) && !RecloudCore.GameOp(7, false, 8, 9) && !RecloudCore.GameOp(0, false, 0, 0), "a harness op and no op are not");
        foreach (string hold in new[] { "a Sim is on the lot or heads there: visitor on the lot (retry)", "a Sim is on the lot or heads there: homeless on the lot (retry)", "a Sim routes to the lot: sim=x route=reach (retry)", "route cancel in flight 1 (retry)" })
        {
            string s = RecloudCore.GameStay(hold, true);
            Chk(!s.Contains("(retry)") && !s.Contains(" in flight") && s.Contains("(stays)"), "held: no queue asks again: " + hold);
            Chk(RecloudCore.GameStay(hold, false) == hold, "trigger and harness ops keep their answer: " + hold);
        }
        Chk(RecloudCore.GameStay(null, true) == null && RecloudCore.GameStay("the Sim check ran out of time (retry)", true).EndsWith("(retry)"), "no hold stays none; a check out of time is asked again");

        // cloudedrecloudnpccancel: who may get EA's cancel
        Chk(RecloudCore.NpcCancelBlock(false, false, false, false, false, false, false) == null, "npc cancel: an unseen free NPC may be cancelled");
        for (int i = 0; i < 7; i++)
            Chk(RecloudCore.NpcCancelBlock(i == 0, i == 1, i == 2, i == 3, i == 4, i == 5, i == 6) != null, "npc cancel: each guard alone blocks " + i);
        Chk(RecloudCore.NpcCancelBlock(true, true, true, true, true, true, true) == "household or unknown scope", "npc cancel: household is named first");
        foreach (string t in new[] { "Die", "DeathReaction", "KillSim", "GrimReaper", "ReapSoul", "GiveBirth", "GoIntoLabor", "FeedBaby", "Marry", "WeddingToast", "ProposeSim",
            "Funeral", "MournAtStone", "PartyToast", "ArrestSim", "PutOutFire", "ExtinguishSim", "Burglarize", "RepairSink", "RepoObject", "DeliverPizza", "CleanCounter", "WorkInRabbitHole", "JobTask", "PerformSong" })
            Chk(RecloudCore.NpcProtectedAct("Sims3.Gameplay.X+" + t, true), "npc cancel: protected action " + t);
        Chk(!RecloudCore.NpcProtectedAct("Sims3.Gameplay.Objects.Seating.Chair+Sit", true) && RecloudCore.NpcProtectedAct(null, true)
            && RecloudCore.NpcProtectedAct("Mod.Sit", false), "npc cancel: sitting is cancellable, an unnamed action is not");
        foreach (string t in new string[] { "GoToSchoolInRabbitHole", "AgeUp", "PickUpChild", "PutDownChild", "PutChildInCrib", "FeedToddlerInHighChair", "Adopt" })
            Chk(RecloudCore.NpcProtectedAct("Sims3.Gameplay.X+" + t, true), "npc cancel: protected child action " + t);
        Chk(RecloudCore.NpcSituationOk("VisitSituation", true) && RecloudCore.NpcSituationOk("GoHereWithSituation", true), "npc cancel: visit and go-here-with are cancellable");
        Chk(!RecloudCore.NpcSituationOk("VisitSituation", false) && !RecloudCore.NpcSituationOk("HouseParty", true) && !RecloudCore.NpcSituationOk("NpcParty", true), "npc cancel: parties and mod situations hold");
        Chk(RecloudCore.NpcCancelStep(false, 0) == RecloudCore.kNcSend, "npc cancel: first ask sends");
        Chk(RecloudCore.NpcCancelStep(true, 0) == RecloudCore.kNcWait && RecloudCore.NpcCancelStep(true, 9999999L) == RecloudCore.kNcWait, "npc cancel: waits under 10 s");
        Chk(RecloudCore.NpcCancelStep(true, 10000000L) == RecloudCore.kNcTimedOut && RecloudCore.NpcCancelStep(true, 599999999L) == RecloudCore.kNcTimedOut, "npc cancel: timed out, no second cancel");
        Chk(RecloudCore.NpcCancelStep(true, 600000000L) == RecloudCore.kNcSend, "npc cancel: a later try after 10 minutes cancels again");
        Chk(RecloudCore.NpcCancelReason(true, true, "route") == RecloudCore.kNcTied && RecloudCore.NpcCancelReason(false, true, "route") == RecloudCore.kNcSituation
            && RecloudCore.NpcCancelReason(false, false, "route") == RecloudCore.kNcRoute && RecloudCore.NpcCancelReason(false, false, null) == RecloudCore.kNcRoute
            && RecloudCore.NpcCancelReason(false, false, "queued interaction") == RecloudCore.kNcUse, "npc cancel: counted by reason");
        // cloudedrecloudroutewait (docs/416 sec. 8c; ported for cancel-first rerun4's lot-limit queued-take-out lines)
        Chk(RecloudCore.RouteWaitStep(0, 0L) == RecloudCore.kRwGo && RecloudCore.RouteWaitStep(0, 1500000L) == RecloudCore.kRwGo && RecloudCore.RouteWaitStep(0, 2000000L) == RecloudCore.kRwGo, "route wait: no cancelled Sim left = go, at once, within 2 s or at 2 s");
        Chk(RecloudCore.RouteWaitStep(1, 0L) == RecloudCore.kRwWait && RecloudCore.RouteWaitStep(3, 1999999L) == RecloudCore.kRwWait, "route wait: one left below 2 s = wait");
        Chk(RecloudCore.RouteWaitStep(1, 2000000L) == RecloudCore.kRwRetry && RecloudCore.RouteWaitStep(1, 9000000L) == RecloudCore.kRwRetry, "route wait: still blocked at 2 s = the old retry");
        // §11.10: objects with no script proxy (sv-smoke-c1205c: 4522001F28A14F00 refused every candidate as "unknown scope")
        Chk(RecloudCore.ProxyKind(true, false) == RecloudCore.kPxScript && RecloudCore.ProxyKind(true, true) == RecloudCore.kPxScript, "a proxy: judged by its script object");
        Chk(RecloudCore.ProxyKind(false, true) == RecloudCore.kPxInitPending, "pre-init proxy only: script init pending, refused (never paged as native-only)");
        Chk(RecloudCore.ProxyKind(false, false) == RecloudCore.kPxNativeOnly, "no proxy at all: native-only, paged and dropped with the lot");
        // §11.10: recloud:<A>,<B> advances on any refusal, never on a retry, an out or a FAIL
        Chk(RecloudCore.NextCandidate("recloud: recloud refused lot=0x6C11001AFEEEF710: object 4522001F28A14F00: script init pending"), "object refusal: next candidate");
        Chk(RecloudCore.NextCandidate("recloud: recloud refused lot=0x6C11001AFEEEF710: occupied"), "lot rule refusal: next candidate");
        Chk(RecloudCore.NextCandidate("recloud: REFUSED lot 0x6C11001AFEEEF710 is clouded already"), "per-lot REFUSED: next candidate");
        Chk(!RecloudCore.NextCandidate("recloud: recloud refused lot=0x6C11001AFEEEF710: route cancel in flight 3 (retry)"), "route cancel in flight: the op retries, no advance");
        Chk(!RecloudCore.NextCandidate("recloud: recloud refused lot=0x6C11001AFEEEF710: desim in flight (retry)"), "desim in flight: the op retries, no advance");
        Chk(!RecloudCore.NextCandidate("recloud: recloud refused lot=0x6C11001AFEEEF710: page-in check in flight (retry)"), "§172 page-in check pending: the op retries, no advance");
        Chk(!RecloudCore.NextCandidate("recloud: REFUSED switch cloudedrecloud off") && !RecloudCore.NextCandidate("recloud: REFUSED not in live mode"), "global refusal: answer, no advance");
        Chk(!RecloudCore.NextCandidate("recloud: FAIL drop recloud out lot=0x1") && !RecloudCore.NextCandidate("recloud: recloud out lot=0x1 objects=3") && !RecloudCore.NextCandidate(null), "out, FAIL or null: answer");
        List<ulong> cl = RecloudCore.ParseCandidates("0x6C1100337D1DB570, F5900033F6B258B0,*");
        Chk(cl != null && cl.Count == 3 && cl[0] == 0x6C1100337D1DB570UL && cl[1] == 0xF5900033F6B258B0UL && cl[2] == 0, "candidates: hex ids then * as 0");
        Chk(RecloudCore.ParseCandidates("*,0x6C1100337D1DB570") == null, "candidates: * only last");
        Chk(RecloudCore.ParseCandidates("0x0") == null && RecloudCore.ParseCandidates("0x6C11,zz") == null && RecloudCore.ParseCandidates("") == null, "candidates: zero, bad or empty id = bad list");
        // ---- docs/376 §11.11 GC-7: persisted value-field compare ----
        Dictionary<string, string> stW = new Dictionary<string, string>();
        stW["00000000000000A1:Lamp.mOn"] = "True"; stW["00000000000000A1:Lamp.mHue"] = "0.5"; stW["00000000000000A2:Vase.mDirt"] = "3";
        Dictionary<string, string> stN = new Dictionary<string, string>(stW);
        Chk(RecloudCore.StateDiff(stW, stN).Count == 0, "state: same values equal");
        stN["00000000000000A1:Lamp.mOn"] = "False";
        List<string> stD = RecloudCore.StateDiff(stW, stN);
        Chk(stD.Count == 1 && stD[0] == "00000000000000A1:Lamp.mOn", "state: the changed field is named");
        stN.Remove("00000000000000A2:Vase.mDirt");
        Chk(RecloudCore.StateDiff(stW, stN).Count == 1, "state: an object not back is the census's business");
        stN["00000000000000A2:Vase.mOther"] = "1";
        Chk(RecloudCore.StateDiff(stW, stN).Count == 2, "state: a field gone from a returned object differs");
        Chk(RecloudCore.StateDiff(null, stN).Count == 0 && RecloudCore.StateDiff(stW, null).Count == 0, "state: no capture, no diff");
        // §186 (Karnak 0xF590002AA5C9BB80, fix2g): the coin count is re-rolled by EA's import, every other pile field still counts
        Dictionary<string, string> cpW = new Dictionary<string, string>(), cpN = new Dictionary<string, string>();
        cpW["00000000000000B1:AncientCoinPile.mCointCount"] = "412"; cpN["00000000000000B1:AncientCoinPile.mCointCount"] = "377";
        cpW["00000000000000B1:AncientCoinPile.mCollectedCoinCount"] = "0"; cpN["00000000000000B1:AncientCoinPile.mCollectedCoinCount"] = "0";
        Chk(RecloudCore.StateDiff(cpW, cpN).Count == 0, "state: a re-rolled coin count is no difference");
        cpN["00000000000000B1:AncientCoinPile.mCollectedCoinCount"] = "5";
        List<string> cpD = RecloudCore.StateDiff(cpW, cpN);
        Chk(cpD.Count == 1 && cpD[0].EndsWith("mCollectedCoinCount"), "state: another pile field still differs");
        Chk(!RecloudCore.RerolledAtImport("00000000000000B1:Lamp.mCointCount") && !RecloudCore.RerolledAtImport(null), "state: the re-roll rule is the pile's field only");
        // §240 (0x08F3004CBB58CD90, hhaway mv): MagicGnome picks a random pose at every startup; other magic gnomes and other fields still count
        Type gn = typeof(Sims3.Gameplay.Objects.Environment.MagicGnome), gs = typeof(Sims3.Gameplay.Objects.Environment.VGnome), go = typeof(Sims3.Gameplay.Objects.Environment.MagicGnomeCat);
        Chk(RecloudCore.RerolledAtStartup(gn, "mCanKick") && RecloudCore.RerolledAtStartup(gn, "mCurrentModelName") && RecloudCore.RerolledAtStartup(gs, "mCanKick"), "state: MagicGnome and its subclasses re-roll the pose at startup");
        Chk(!RecloudCore.RerolledAtStartup(go, "mCanKick") && !RecloudCore.RerolledAtStartup(go, "mCurrentModelName"), "state: a gnome that keeps its pose still counts");
        Chk(!RecloudCore.RerolledAtStartup(gn, "mIsAngry") && !RecloudCore.RerolledAtStartup(gn, "mGnomeAge") && !RecloudCore.RerolledAtStartup(null, "mCanKick"), "state: the other gnome fields still count");
        Chk(RecloudCore.StateValue(0.123456f) == "0.123456" && RecloudCore.StateValue(1234.5) == "1234.5" && RecloudCore.StateValue(null) == "null"
            && RecloudCore.StateValue(DayOfWeek.Monday) == "Monday" && RecloudCore.StateValue(true) == "True", "state: values invariant, floats round-trip");
        Chk(RecloudCore.StateKind(typeof(int)) && RecloudCore.StateKind(typeof(string)) && RecloudCore.StateKind(typeof(DayOfWeek)) && RecloudCore.StateKind(typeof(float))
            && !RecloudCore.StateKind(typeof(object)) && !RecloudCore.StateKind(typeof(Plain)), "state: kinds are primitives, enums and strings");
        List<string> stG = new List<string>(new string[] { "1:Lamp.mOn", "2:Lamp.mOn", "3:Lamp.mOn", "1:Vase.mDirt" });
        Chk(RecloudCore.StateGroups(stG, 1) == "Lamp.mOn x3, +1 more" && RecloudCore.StateGroups(stG, 8) == "Lamp.mOn x3, Vase.mDirt x1", "state: groups most first, capped");
        // hbsail live: census lines of the sailing boat's ids (plain and FX<owner>) are dropped, others and short lines stay
        Dictionary<ulong, bool> wid = new Dictionary<ulong, bool>(); wid[0xA1UL] = true;
        List<string> wl = RecloudCore.WithoutIds(new List<string>(new string[] { "00000000000000A1:Boat", "FX00000000000000A1:smoke", "00000000000000B2:Lamp", "FX00000000000000B2:fire", "short", "FXzz", "ZZZZZZZZZZZZZZZZ:odd" }), wid);
        Chk(wl.Count == 5 && wl[0] == "00000000000000B2:Lamp" && wl[1] == "FX00000000000000B2:fire" && wl[2] == "short" && wl[3] == "FXzz" && wl[4] == "ZZZZZZZZZZZZZZZZ:odd", "withoutids: the boat's lines go, FX rows follow their owner, odd lines stay");
        Chk(RecloudCore.WithoutIds(new List<string>(new string[] { "00000000000000A1:Boat" }), new Dictionary<ulong, bool>()).Count == 1, "withoutids: an empty set drops nothing");
        // aip fx census (docs/370): an FX of a kept owner is dropped from both lists, an FX of a paged owner and plain lines stay
        List<string> kf = RecloudCore.WithoutFxOf(new List<string>(new string[] { "FX00000000000000A1.8D23D012:<no script>", "FX00000000000000B2.11:fire", "00000000000000A1:Stone", "short" }), wid);
        Chk(kf.Count == 3 && kf[0] == "FX00000000000000B2.11:fire" && kf[1] == "00000000000000A1:Stone" && kf[2] == "short", "withoutfxof: kept owner's FX goes, paged owner's FX and plain lines stay");
        fail += RecloudRandom.Run();   // RecloudRandomTest.cs: §152 live-made, r2k destroy ring, §114 r1f deferred page-in
        Console.WriteLine("recloud selftest: " + (fail == 0 ? "PASS" : "FAIL") + " (" + n + " checks, " + fail + " failed)");
        return fail == 0 ? 0 : 1;
    }
}

#pragma warning disable 649 // shape-only test types
struct Plain { public int A; public float B; public DayOfWeek C; }
struct RefStruct { public int A; public object O; }
class Holder { public int I; public string S; public DayOfWeek E; public Plain P; public RefStruct R; public object O; public Plain[] Pts; public object[] Objs; }
class Base { public object B1 = new object(); }
class Derived : Base { public object D1 = new object(); public Plain P; }
class Node { public Node Next; public int V; }
namespace FakeBcl { class Dictionary<K, V> { public class Slot { public object Value; public Slot Next; } } }
class LeafMix { public Action A; public Type T; public MethodInfo M; public object O1, O2, Box; public List<Action> L; public Action[] Arr; public LeafMix Next; public string S; public int I; }

// §240 stand-ins for the EA class chain (names only)
namespace Sims3.Gameplay.Objects.Environment
{
    class MagicGnomeBase { }
    class MagicGnome : MagicGnomeBase { }
    class VGnome : MagicGnome { }
    class MagicGnomeCat : MagicGnomeBase { }
}
