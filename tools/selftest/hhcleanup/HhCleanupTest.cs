using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of HhCleanupCore (docs/588 B10 §13): every damaged state, each data-loss case also run through a
// model of the earlier rules, which must lose Sims there.
class Sim { public Hh Home; }
class Hh
{
    public string Name; public bool Special, Link = true, Played, Throws, Disposed, ThrowHome, ThrowDispose;
    public List<Sim> M = new List<Sim>();
    public Hh Heir;
}

class Town : IHhTown<Hh, Sim>
{
    public List<string> Log = new List<string>();
    public bool Special(Hh h) { return h.Special; }
    public List<Sim> Members(Hh h) { if (h.Throws) throw new Exception("x"); return h.M; }
    public bool HasLink(Hh h) { return h.Link; }
    public void MakeLink(Hh h) { h.Link = true; }
    public bool Played(Hh h) { return h.Played; }
    public Hh HomeOf(Sim s) { return s.Home; }
    public void SetHome(Sim s, Hh h) { if (h.ThrowHome) throw new Exception("m"); s.Home = h; }
    public void Dispose(Hh h, Hh heir) { if (h.ThrowDispose) throw new Exception("d"); h.Disposed = true; h.Heir = heir; }
    public void Note(Hh h, string what) { Log.Add(h.Name + ": " + what); }
    public void Error(Hh h, Exception e) { Log.Add(h.Name + ": error"); }
}

static class HhCleanupTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static Hh H(string name, params Sim[] m)
    {
        Hh h = new Hh(); h.Name = name;
        foreach (Sim s in m) { h.M.Add(s); if (s != null) s.Home = h; }
        return h;
    }

    static List<Hh> Run(Hh tourist, params Hh[] hh)
    {
        List<Hh> all = new List<Hh>(hh);
        HhCleanupCore.Run(all, tourist, new Town());
        return all;
    }

    // Sims listed by no household that survives
    static int Lost(List<Hh> all, params Sim[] sims)
    {
        int n = 0;
        foreach (Sim s in sims) if (!all.Exists(delegate (Hh h) { return !h.Disposed && h.M.Contains(s); })) n++;
        return n;
    }

    static bool Once(List<Hh> all, Sim s) { int n = 0; foreach (Hh h in all) foreach (Sim x in h.M) if (x == s) n++; return n == 1; }

    // The earlier rule: a normal household with no link object or a duplicate member is disposed with its members.
    static void Old(List<Hh> all)
    {
        foreach (Hh h in all)
            if (!h.Special && (!h.Link || new HashSet<Sim>(h.M).Count < h.M.Count)) h.Disposed = true;
    }

    static void Main()
    {
        Sim a = new Sim(), b = new Sim(), c = new Sim(), d = new Sim();

        Hh x = H("dup", a, b, a);
        List<Hh> all = new List<Hh> { x }; Old(all);
        Check(Lost(all, a, b) == 2, "old: duplicate entry loses the household");
        x = H("dup", a, b, a); all = Run(null, x);
        Check(!x.Disposed && x.M.Count == 2 && Lost(all, a, b) == 0, "duplicate entry removed, household kept");

        x = H("nolink", a, b); x.Link = false; all = new List<Hh> { x }; Old(all);
        Check(Lost(all, a, b) == 2, "old: missing link loses the household");
        x = H("nolink", a, b); x.Link = false; all = Run(null, x);
        Check(!x.Disposed && x.Link && x.M.Count == 2, "missing link made again, household kept");

        // the same Sim in two normal households stays in both, whatever is recorded as played
        for (int order = 0; order < 4; order++)
        {
            Hh big = H("big", a, b, c), small = H("small", d); small.M.Add(a); small.Played = order > 1;
            all = order % 2 == 0 ? Run(null, big, small) : Run(null, small, big);
            Check(big.M.Contains(a) && small.M.Contains(a) && !big.Disposed && !small.Disposed && Lost(all, a, b, c, d) == 0,
                "shared Sim stays in both normal households, order " + order);
        }
        Hh all4 = H("all", a, b, c), sub = H("sub", a); all = Run(null, all4, sub);
        Check(!sub.Disposed && sub.M.Contains(a) && all4.M.Contains(a), "subset household keeps its Sim");

        // partly recorded set: the household played before the mod is unrecorded and keeps the Sim
        Hh older = H("older", a, b), newer = H("newer", c); newer.M.Add(a); newer.Played = true;
        Town u = new Town();
        HhCleanupCore.Run(new List<Hh> { older, newer }, null, u);
        Check(older.M.Contains(a) && newer.M.Contains(a) && u.Log.Count > 0, "partly recorded: unrecorded household keeps the shared Sim, logged");

        // special plus normal: the normal one keeps the Sim, the special one gives it up
        for (int order = 0; order < 4; order++)
        {
            Hh norm3 = H("norm", a), sp = H("sp", b, c); sp.Special = true; sp.Played = order > 1; sp.M.Add(a);
            all = order % 2 == 0 ? Run(null, norm3, sp) : Run(null, sp, norm3);
            Check(norm3.M.Contains(a) && !sp.M.Contains(a) && a.Home == norm3, "special gives the Sim up, order " + order);
        }

        Hh empty = H("empty"), noLinkEmpty = H("emptynolink"), special = H("special"); noLinkEmpty.Link = special.Link = false; special.Special = true;
        Run(null, empty, noLinkEmpty, special);
        Check(empty.Disposed && noLinkEmpty.Disposed, "empty households disposed as before");
        Check(!special.Disposed && !special.Link, "special household left alone");

        x = H("null", a, null, b); all = Run(null, x);
        Check(!x.Disposed && x.M.Count == 2, "null member removed, household kept");
        x = H("onlynull", (Sim)null); Run(null, x);
        Check(x.Disposed, "only null members: empty");

        // the early step: null entries only, nothing disposed or moved, a second run removes nothing
        Hh n1a = H("nulls", a, null, b, null), n1b = H("nonulls", c, c), n1c = H("onlynull", (Sim)null);
        List<Hh> early = new List<Hh> { n1a, null, n1b, n1c };
        Check(HhCleanupCore.DropNulls(early, new Town()) == 3, "early step counts the null entries");
        Check(n1a.M.Count == 2 && n1b.M.Count == 2 && n1c.M.Count == 0, "early step removes null entries only");
        Check(!n1a.Disposed && !n1b.Disposed && !n1c.Disposed, "early step disposes nothing");
        Check(HhCleanupCore.DropNulls(early, new Town()) == 0, "early step: nothing left");

        Hh bad = H("bad", a); bad.Throws = true; bad.Link = false; Hh good = H("good", b, b);
        all = Run(null, bad, good, null);
        Check(!bad.Disposed && good.M.Count == 1, "a throwing household is kept and does not stop the others");

        Hh tour = H("tourist", c); tour.Special = true;
        all = Run(tour, tour);
        Check(!tour.Disposed && tour.M.Contains(c), "tourist household with Sims kept without World Adventures");
        tour = H("tourist"); tour.Special = true;
        all = Run(tour, tour);
        Check(tour.Disposed, "empty tourist household without World Adventures disposed as before");
        Hh norm = H("norm", a); tour = H("tourist", c); tour.Special = true; tour.M.Add(a);
        all = Run(tour, norm, tour);
        Check(norm.M.Contains(a) && a.Home == norm && !tour.M.Contains(a), "shared with the tourist household: the normal one keeps the Sim");

        // EA's re-home pass: a Sim pointing at another household that does not list it
        Hh from = H("from", a, b), to = H("to", c); a.Home = to;
        all = Run(null, from, to);
        Check(Once(all, a) && from.M.Contains(a) && a.Home == from, "stray home pointer: repointed, Sim not moved");
        from = H("from", a); a.Home = H("gone");
        all = Run(null, from);
        Check(!from.Disposed && from.M.Contains(a) && a.Home == from, "home pointer outside the list: repointed, not moved");

        // the missing link is made before a repair that throws
        Hh half = H("half", a, b); half.Link = false; half.ThrowHome = true; Hh far = H("far", c); a.Home = far;
        Run(null, half, far);
        Check(half.Link && !half.Disposed && half.M.Count == 2, "throw after partial repair: link made, household kept");

        // tourist household never keeps a shared Sim
        for (int order = 0; order < 2; order++)
        {
            Hh norm2 = H("norm", a), tour2 = H("tourist", b, c, d); tour2.Special = true; tour2.Played = true; tour2.M.Add(a);
            all = order == 0 ? Run(tour2, norm2, tour2) : Run(tour2, tour2, norm2);
            Check(norm2.M.Contains(a) && !tour2.M.Contains(a) && a.Home == norm2 && !tour2.Disposed, "tourist never wins, order " + order);
            Hh threw = H("threw", a); threw.Throws = true; tour2 = H("tourist", c); tour2.Special = true; tour2.M.Add(a);
            all = order == 0 ? Run(tour2, threw, tour2) : Run(tour2, tour2, threw);
            Check(!tour2.Disposed, "tourist kept while the other owner cannot be read, order " + order);
        }

        // repairs are capped, disposals are not
        List<Hh> many = new List<Hh>();
        for (int i = 0; i < 50; i++) many.Add(H("dup", new Sim()));
        foreach (Hh h in many) h.M.Add(h.M[0]);
        for (int i = 0; i < 45; i++) many.Add(H("empty"));
        Town cap = new Town();
        HhCleanupCore.Run(many, null, cap);
        Check(cap.Log.FindAll(delegate (string l) { return l.Contains("disposed"); }).Count == 45, "every disposal logged");
        Check(cap.Log.Count == 85, "repair lines capped at 40: " + cap.Log.Count);

        // a failed move-in puts the old owner back
        string owner = "old"; bool threwOut = false;
        try { HhCleanupCore.HandOver(delegate { owner = null; }, delegate { throw new Exception("in"); }, delegate { return true; }, delegate { owner = "old"; }); }
        catch (Exception) { threwOut = true; }
        Check(owner == "old" && threwOut, "failed move-in: old owner restored, error passed on");

        owner = "old"; threwOut = false;
        try { HhCleanupCore.HandOver(delegate { owner = null; }, delegate { }, delegate { return owner == "heir"; }, delegate { owner = "old"; }); }
        catch (Exception) { threwOut = true; }
        Check(owner == "old" && threwOut, "silently refused move-in: old owner restored, error passed on");

        // shared Sim with a stray pointer: a played household that lists it wins, else the first
        for (int order = 0; order < 3; order++)
        {
            Hh one = H("one", a), two = H("two", a); two.Played = order == 1; a.Home = H("gone");
            Run(null, one, two);
            Check(a.Home == (order == 1 ? two : one) && one.M.Contains(a) && two.M.Contains(a), "shared Sim, stray pointer, order " + order);
        }
        // shared by a special and two normal households: a home that lists the Sim is never changed
        Hh n1 = H("n1", a, b), n2 = H("n2", a), sp2 = H("sp", a, c); sp2.Special = true; a.Home = n2;
        Run(null, n1, sp2, n2);
        Check(a.Home == n2 && !sp2.M.Contains(a), "special gives the Sim up: listing home kept");

        // a failed dispose logs only "kept"
        Hh stuck = H("stuck"); stuck.ThrowDispose = true; Town f = new Town();
        HhCleanupCore.Run(new List<Hh> { stuck }, null, f);
        Check(f.Log.Count == 1 && f.Log[0] == "stuck: error", "failed dispose not logged as disposed");

        // the undo fails too: the error still reaches the caller, so the old household is not disposed
        threwOut = false;
        try { HhCleanupCore.HandOver(delegate { }, delegate { }, delegate { return false; }, delegate { throw new Exception("undo"); }); }
        catch (Exception) { threwOut = true; }
        Check(threwOut, "failed undo: error passed on");

        // two special households share a Sim: played, then more members, then the home pointer decides who keeps it
        for (int rule = 0; rule < 3; rule++)
        {
            Sim s = new Sim();
            Hh first = rule == 1 ? H("first", s) : H("first", s, new Sim()), second = H("second", s, new Sim());
            first.Special = second.Special = true; second.Played = rule == 0; s.Home = rule == 2 ? second : first;
            Run(null, first, second);
            Check(second.M.Contains(s) && !first.M.Contains(s), "special pair, rule " + rule);
        }
        Hh tsp = H("tourist", a), osp = H("sp", a); tsp.Special = osp.Special = true; tsp.Played = true;
        Run(tsp, tsp, osp);
        Check(osp.M.Contains(a) && !tsp.M.Contains(a), "tourist never keeps a shared Sim over a special household");

        Hh spl = H("splink", a); spl.Special = true; spl.Link = false; Run(null, spl);
        Check(!spl.Link, "special household with Sims gets no link");
        Hh unread = H("unread", a); unread.Throws = true; unread.Link = false; Run(null, unread);
        Check(unread.Link, "unreadable household counts as having Sims: link made");

        // a home that cannot be read keeps its pointer and does not stop the re-home of the next member
        Hh dark = H("dark"); dark.Throws = true; Hh mix = H("mix", a, b); a.Home = dark; b.Home = H("gone");
        Run(null, mix, dark);
        Check(a.Home == dark && b.Home == mix, "unreadable home kept, next stray pointer repointed");

        Hh keep = H("norm", a), emptied = H("tourist", a); emptied.Special = true;
        bool did = HhCleanupCore.Run(new List<Hh> { keep, emptied }, emptied, new Town());
        Check(did && emptied.Disposed && emptied.Heir == keep, "emptied tourist household: dropped, reported, heir named");

        Town t = new Town();
        HhCleanupCore.Run(new List<Hh> { H("dup", a, a), H("empty") }, null, t);
        Check(t.Log.Count == 2, "one log line per repair and disposal: " + t.Log.Count);

        if (sFails > 0) { Console.WriteLine("hhcleanup: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("hhcleanup: all checks passed");
    }
}
