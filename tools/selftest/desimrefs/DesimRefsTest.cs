using System;
using System.Collections;
using System.Collections.Generic;
using Ts3Fixes;
using DH = Ts3Fixes.DesimRefsCore;

// Offline cases for mods/ts3fixes/src/DesimRefsCore.cs. The holders below copy the shape of EA's situation fields.
class FakeSim { public bool Dead, Player; public string Name; public FakeSim(string n) { Name = n; } }
class Pair<A, B> { public A First; public B Second; public Pair(A a, B b) { First = a; Second = b; } }
class BaseSit
{
    public List<Pair<FakeSim, ulong>> mForced = new List<Pair<FakeSim, ulong>>();
    Dictionary<FakeSim, bool> mWith = new Dictionary<FakeSim, bool>();
    public Hashtable mChecks = new Hashtable();
    public BaseSit mParent;
    public int mLotId = 7;
    public string Note = "x";
    public Dictionary<FakeSim, bool> With { get { return mWith; } }
}
class Party : BaseSit
{
    public FakeSim Host;
    public List<FakeSim> Guests = new List<FakeSim>(), Left = new List<FakeSim>();
    public FakeSim[] Row = new FakeSim[2];
    public Dictionary<ulong, FakeSim> ById = new Dictionary<ulong, FakeSim>();
    public Action OnExit;
}

class PairHolder { public List<Pair<FakeSim, FakeSim>> Pairs = new List<Pair<FakeSim, FakeSim>>(); }

static class T
{
    static int fails;
    static void Eq(object a, object b, string what) { if (!Equals(a, b)) { fails++; Console.WriteLine("FAIL " + what + ": " + a + " != " + b); } }

    static Party Make(FakeSim a, FakeSim b, FakeSim c)
    {
        Party p = new Party();
        p.Host = a; p.Guests.Add(a); p.Guests.Add(b); p.Guests.Add(c); p.Left.Add(b);
        p.Row[0] = a; p.Row[1] = b;
        p.ById[1] = a; p.ById[2] = b;
        p.mForced.Add(new Pair<FakeSim, ulong>(a, 5)); p.mForced.Add(new Pair<FakeSim, ulong>(c, 6));
        p.With[a] = true; p.With[c] = true;
        p.mChecks[a] = "k"; p.mChecks["v"] = b;
        p.mParent = new BaseSit();
        p.OnExit = delegate { };
        return p;
    }

    static int Main()
    {
        // rules
        Eq(DH.AtFade(true, false), DH.kClear, "fade: the Sim we remove");
        Eq(DH.AtFade(false, false), DH.kLeave, "fade: another Sim stays");
        Eq(DH.AtFade(true, true), DH.kHousehold, "fade: household, selected or unknown is never cleared");
        Eq(DH.AtFade(false, true), DH.kLeave, "fade: another household Sim is not even counted");
        Eq(DH.AtClean(true, false), DH.kClear, "clean: a destroyed NPC object");
        Eq(DH.AtClean(false, false), DH.kLeave, "clean: a live Sim stays");
        Eq(DH.AtClean(true, true), DH.kHousehold, "clean: a destroyed object of a household or unknown description stays");
        Eq(DH.AtClean(false, true), DH.kLeave, "clean: a live household Sim stays");
        Eq(DH.Stored(false), true, "stored: root not on EA's list");
        Eq(DH.Stored(true), false, "stored: a running situation is EA's");
        Eq(DH.KeepsBody(true, false, true, false, true), true, "keep: NPC named by a running party");
        Eq(DH.KeepsBody(false, false, true, false, true), false, "keep: switch off");
        Eq(DH.KeepsBody(true, true, true, false, true), false, "keep: a household Sim is not ours to judge (kept by the scope rule)");
        Eq(DH.KeepsBody(true, false, false, false, true), false, "keep: an exited situation keeps nobody");
        Eq(DH.KeepsBody(true, false, true, true, true), false, "keep: a conversation group keeps nobody");
        Eq(DH.KeepsBody(true, false, true, false, false), false, "keep: not named");
        // S1 (docs/51 sec. 852): the pass after the dispose also runs in a save, under a budget (the rest waits for the next frame)
        Eq(DH.SaveStep(0, 0), true, "save pass: the first Sim always runs");
        Eq(DH.SaveStep(0, DH.kSaveBudgetMs * 10), true, "save pass: the first Sim runs even with the budget gone (the walk it shares is the cost)");
        Eq(DH.SaveStep(3, DH.kSaveBudgetMs - 1), true, "save pass: goes on inside the budget");
        Eq(DH.SaveStep(1, DH.kSaveBudgetMs), false, "save pass: stops at the budget");
        Eq(DH.SaveStep(DH.kSaveMaxSims, 0), false, "save pass: stops at the Sim cap");
        // S2: a save with no active household makes every destroyed body "household" (unknown scope): a line, never a repair
        {
            FakeSim gone = new FakeSim("gone"), other = new FakeSim("o"), third = new FakeSim("t");
            Party s2 = Make(gone, other, third);
            DH.Decide noActive = delegate (object o) { return DH.AtFade(ReferenceEquals(o, gone), true); };
            int s2n = 0, s2k = 0;
            DH.Scrub(s2, noActive, noActive, true, ref s2n, ref s2k, null);
            Eq(s2n, 0, "S2: nothing is cleared for a body of unknown scope");
            Eq(s2k > 0 && ReferenceEquals(s2.Host, gone) && s2.Guests.Contains(gone) && ReferenceEquals(s2.Row[0], gone) && s2.With.ContainsKey(gone) && s2.mForced.Count == 2 && s2.ById.Count == 2 && s2.mChecks.ContainsKey(gone), true, "S2: every holder still names it (counted, not written)");
            Eq(DH.DeadRefLine(true, true, "stored", "Party.Host", 1, "gone").Contains(" scope=household "), true, "S2: the detection line says scope=household");
        }
        // K2 (docs/51 sec. 852): the keep rule is asked by every removal path, so one ask has a bound and a kept answer is reused
        Eq(DH.KeepCapHit(0), false, "keep cap: the first situation is read");
        Eq(DH.KeepCapHit(DH.kKeepRootCap - 1), false, "keep cap: the last one under the cap is read");
        Eq(DH.KeepCapHit(DH.kKeepRootCap), true, "keep cap: at the cap the scan stops (the caller keeps the body)");
        Eq(DH.KeepMemo(true, 0), true, "keep memo: a kept answer is reused");
        Eq(DH.KeepMemo(true, DH.kKeepMemoS - 0.1), true, "keep memo: still inside the window");
        Eq(DH.KeepMemo(true, DH.kKeepMemoS), false, "keep memo: past the window the situations are read again");
        Eq(DH.KeepMemo(false, 0), false, "keep memo: no kept answer, nothing reused (a miss is never remembered)");
        Eq(DH.KeepMemo(true, -1), false, "keep memo: a clock that went back reads again");
        Eq(DH.GoneStep(true, false, 1), DH.kGoneRun, "gone: destroyed and disposed");
        Eq(DH.GoneStep(true, true, 1), DH.kGoneWait, "gone: destroyed, Dispose not yet run");
        Eq(DH.GoneStep(false, true, 1), DH.kGoneWait, "gone: still fading");
        Eq(DH.GoneStep(false, true, DH.kGoneMaxS + 1), DH.kGoneDrop, "gone: never destroyed, dropped");
        Eq(DH.GoneStep(true, false, DH.kGoneMaxS + 1), DH.kGoneRun, "gone: late but disposed still runs");
        Eq(DH.OrphanTimer(true, false, true), true, "timer: wish node, no alarm owner, its Sim");
        Eq(DH.OrphanTimer(true, true, true), false, "timer: an alarm with an owner is EA's (OnDispose finds it)");
        Eq(DH.OrphanTimer(true, false, false), false, "timer: another Sim's node");
        Eq(DH.OrphanTimer(false, false, true), false, "timer: not a wish node");

        // the walk: fade of NPC a
        FakeSim a = new FakeSim("a"), b = new FakeSim("b"), c = new FakeSim("c");
        Party p = Make(a, b, c);
        int found = 0, kept = 0;
        Dictionary<string, int> where = new Dictionary<string, int>();
        DH.Decide hitA = delegate (object o) { return DH.AtFade(ReferenceEquals(o, a), false); };
        DH.Scrub(p, hitA, false, ref found, ref kept, where);
        Eq(found, 7, "count only: host, guest, array slot, map value, pair, map key, hashtable key");
        Eq(p.Host, a, "count only writes nothing (field)");
        Eq(p.Guests.Count, 3, "count only writes nothing (list)");
        Eq(DH.Where(where, 2).Split(',').Length, 3, "where: two entries and the rest");
        found = kept = 0;
        DH.Scrub(p, hitA, true, ref found, ref kept, null);
        Eq(found, 7, "write: the same seven");
        Eq(p.Host, null, "write: field cleared");
        Eq(p.Guests.Count, 2, "write: list item removed");
        Eq(p.Guests.Contains(b) && p.Guests.Contains(c), true, "write: the other guests stay");
        Eq(p.Left.Count, 1, "write: a list without the Sim is untouched");
        Eq(p.Row.Length, 2, "write: an array keeps its length");
        Eq(p.Row[0], null, "write: array slot cleared");
        Eq(p.Row[1], b, "write: the other slot stays");
        Eq(p.ById.Count, 1, "write: map entry by value removed");
        Eq(p.mForced.Count, 1, "write: pair item removed");
        Eq(p.mForced.Count > 0 ? p.mForced[0].First : null, c, "write: the other pair stays");   // an empty list: a FAIL, not a crash
        Eq(p.With.Count, 1, "write: private base map entry by key removed");
        Eq(p.mChecks.Count, 1, "write: hashtable entry by key removed");
        Eq(p.mParent != null && p.OnExit != null && p.Note == "x" && p.mLotId == 7, true, "write: other fields untouched");
        found = kept = 0;
        DH.Scrub(p, hitA, true, ref found, ref kept, null);
        Eq(found, 0, "second pass finds nothing");

        // household Sim: counted, never cleared
        p = Make(a, b, c); a.Player = true;
        DH.Decide hitHh = delegate (object o) { return DH.AtFade(ReferenceEquals(o, a), true); };
        found = kept = 0;
        DH.Scrub(p, hitHh, true, ref found, ref kept, null);
        Eq(found, 0, "household: nothing cleared");
        Eq(kept, 7, "household: every entry counted as left");
        Eq(p.Host == a && p.Guests.Count == 3 && p.Row[0] == a && p.ById.Count == 2 && p.mForced.Count == 2 && p.With.Count == 2 && p.mChecks.Count == 2, true, "household: holder unchanged");

        // the clean: destroyed objects only, the household one stays
        a.Player = false; a.Dead = true; b.Dead = true; b.Player = true;
        p = Make(a, b, c);
        DH.Decide dead = delegate (object o) { FakeSim s = o as FakeSim; return s == null ? DH.kLeave : DH.AtClean(s.Dead, s.Dead && s.Player); };
        found = kept = 0;
        DH.Scrub(p, dead, true, ref found, ref kept, null);
        Eq(found, 7, "clean: the destroyed NPC");
        Eq(kept, 5, "clean: the destroyed household object counted (guest, left, array, map, hashtable value)");
        Eq(p.Guests.Contains(b) && p.Guests.Contains(c) && !p.Guests.Contains(a), true, "clean: live and household entries stay");
        Eq(p.Left.Count, 1, "clean: household entry stays in the left list");

        // the other side of an entry: a household Sim as key, as pair partner, keeps the entry (counted)
        FakeSim h = new FakeSim("h"), npc = new FakeSim("n"); h.Player = true;
        Party q = new Party();
        Dictionary<FakeSim, FakeSim> byHh = new Dictionary<FakeSim, FakeSim>(); byHh[h] = npc; byHh[c] = npc;
        q.mChecks[h] = npc; q.mChecks[npc] = h; q.mChecks[npc.Name] = npc;
        q.ById[9] = npc;
        DH.Decide hitN = delegate (object o) { return DH.AtFade(ReferenceEquals(o, npc), false); };
        DH.Decide otherHh = delegate (object o) { FakeSim s = o as FakeSim; return s != null && s.Player ? DH.kHousehold : DH.kLeave; };
        found = kept = 0;
        DH.Scrub(q, hitN, otherHh, true, ref found, ref kept, null);
        Eq(found, 2, "other side: entries without a household Sim go (string key, id key)");
        Eq(kept, 2, "other side: household key and household value entries counted");
        Eq(q.mChecks.Count == 2 && q.mChecks.ContainsKey(h) && q.mChecks.ContainsKey(npc), true, "other side: both household entries stay");
        Eq(DH.WithOther(DH.kClear, h, otherHh), DH.kHousehold, "other side: clear becomes household");
        Eq(DH.WithOther(DH.kClear, c, otherHh), DH.kClear, "other side: an NPC partner changes nothing");
        Eq(DH.WithOther(DH.kLeave, h, otherHh), DH.kLeave, "other side: leave stays leave");
        Eq(DH.WithOther(DH.kClear, h, null), DH.kClear, "other side: no rule given");
        PairHolder ph = new PairHolder();
        ph.Pairs.Add(new Pair<FakeSim, FakeSim>(npc, h)); ph.Pairs.Add(new Pair<FakeSim, FakeSim>(h, npc)); ph.Pairs.Add(new Pair<FakeSim, FakeSim>(npc, c));
        found = kept = 0;
        DH.Scrub(ph, hitN, otherHh, true, ref found, ref kept, null);
        Eq(found, 1, "other side: the pair with an NPC partner goes");
        Eq(kept, 2, "other side: pairs with a household partner counted");
        Eq(ph.Pairs.Count, 2, "other side: pairs with a household partner stay");

        // the detection line: fixed text, the queue rule matches its start
        Eq(DH.DeadRefLine(true, false, "stored", "HostedSituation.Host", 1, "A B"), "desimrefs: DEADREF fix=1 scope=npc state=stored type=HostedSituation field=Host n=1 sim=A B", "line: fix on, NPC");
        Eq(DH.DeadRefLine(false, true, "timer", "ActiveTimerNode.mOwner", 3, "C"), "desimrefs: DEADREF fix=0 scope=household state=timer type=ActiveTimerNode field=mOwner n=3 sim=C", "line: fix off, household");
        Eq(DH.DeadRefLine(true, false, "running", "odd", 1, "C").StartsWith(DH.kDeadRef + "fix=1 scope=npc state=running type=? field=odd "), true, "line: a key without a type");

        DH.Scrub(null, hitA, true, ref found, ref kept, null);
        Eq(DH.Where(null, 3), "-", "where: empty");

        Console.WriteLine(fails == 0 ? "desimrefs selftest: OK" : "desimrefs selftest: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
