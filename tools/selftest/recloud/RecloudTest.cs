using System;
using System.Collections.Generic;
using System.Reflection;
using Ts3Fixes;

// Offline self-check of RecloudCore (docs/370 §75): the page set (moved from Atlas PageSetCore, option B), the census, the
// D3 "unchanged" and save page-in rules, the pick order and the D1 token key. The page-set round trip models EA's destroy
// semantics as read in the script DLLs (container dispose destroys its inventory items, Destroy cascades over containment
// slots); the in-game queue recloud-rc1-1204 proves it on real lots. run.ts also applies one mutation per rule and expects FAIL.
static class RecloudTest
{
    static int n, fail;
    public static string sScanProbe = "probe";
    public const string kScanConst = "const";
    static void Chk(bool c, string what) { n++; if (!c) { fail++; Console.WriteLine("FAIL " + what); } }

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
        Chk(RecloudCore.SameLines(c1, c2), "same lines in any order");
        Chk(!RecloudCore.SameLines(c1, new List<string> { c1[0], c1[0] }), "a twin is not the same census");
        Chk(!RecloudCore.SameLines(c1, new List<string> { c1[0] }), "one object fewer differs");
        Chk(RecloudCore.Missing(new List<string> { "a", "a", "b" }, new List<string> { "a", "b" }).Count == 1, "multiset difference");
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
        // §98 owner-less effects (d1 IP Plaza Park festival: stereoWallSpeakerFx, ep8LoveTesterInactive, ep10FirewalkPitHot, ep8AppleBobbingRampDown)
        Chk(RecloudCore.FxFate(false, false) == RecloudCore.kFxOrphanDrop, "effect fate: no slot parent drops with the lot");
        Chk(RecloudCore.FxFate(true, true) == RecloudCore.kFxOwned, "effect fate: owner on the lot remakes it");
        Chk(RecloudCore.FxFate(true, false) == RecloudCore.kFxOwnerOffLot, "effect fate: owner off the lot refuses");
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
        Chk(RecloudCore.Children(new Derived(), kids, 10) && kids.Count == 2, "fields up the class chain");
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
        // §11.9: routes across a re-cloud lot
        Chk(RecloudCore.RouteStep(true, true, false, 0) == RecloudCore.kRtRefuse && RecloudCore.RouteStep(true, false, true, 9000000L) == RecloudCore.kRtRefuse,
            "household / unknown-scope route: refuses, even long after (never cancelled)");
        Chk(RecloudCore.RouteStep(false, false, false, 0) == RecloudCore.kRtCancel && RecloudCore.RouteStep(false, true, false, 9000000L) == RecloudCore.kRtCancel,
            "NPC route: EA cancel first, near or reach");
        Chk(RecloudCore.RouteStep(false, true, true, 1999999L) == RecloudCore.kRtWait, "NPC cancelled < 2 s ago: wait (no fade before the ceiling)");
        Chk(RecloudCore.RouteStep(false, true, true, 2000000L) == RecloudCore.kRtFade, "NPC still routing to the lot at the 2 s ceiling: EA fade");
        Chk(RecloudCore.RouteStep(false, false, true, 2000000L) == RecloudCore.kRtClear, "NPC only routing near after its cancel: no longer holds the lot");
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
        Chk(!RecloudCore.NextCandidate("recloud: REFUSED switch cloudedrecloud off") && !RecloudCore.NextCandidate("recloud: REFUSED not in live mode"), "global refusal: answer, no advance");
        Chk(!RecloudCore.NextCandidate("recloud: FAIL drop recloud out lot=0x1") && !RecloudCore.NextCandidate("recloud: recloud out lot=0x1 objects=3") && !RecloudCore.NextCandidate(null), "out, FAIL or null: answer");
        List<ulong> cl = RecloudCore.ParseCandidates("0x6C1100337D1DB570, F5900033F6B258B0,*");
        Chk(cl != null && cl.Count == 3 && cl[0] == 0x6C1100337D1DB570UL && cl[1] == 0xF5900033F6B258B0UL && cl[2] == 0, "candidates: hex ids then * as 0");
        Chk(RecloudCore.ParseCandidates("*,0x6C1100337D1DB570") == null, "candidates: * only last");
        Chk(RecloudCore.ParseCandidates("0x0") == null && RecloudCore.ParseCandidates("0x6C11,zz") == null && RecloudCore.ParseCandidates("") == null, "candidates: zero, bad or empty id = bad list");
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
