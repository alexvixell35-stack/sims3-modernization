using System;
using Ts3Fixes;

// Offline self-check of the SaveHold token pattern of save-stack group A (BuRouteHook rules, VisitCommunityLotHook.RunHook).
// SaveHold is the REAL helper (compiled from mods/ts3fixes/src/SaveHold.cs). The rule bodies are a MODEL with the same shape as the live
// code (Start helper -> sleeping walk with only a token in the frame -> End helper), because the live code needs the game's assemblies.
// run.ts adds a source-shape check on the real BlockedUse.cs / Fixes.cs.
// Cases: miss after a load, nested calls, two Sims on one hook, exception path, token released on every exit.
static class SaveStackATest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    const int kStNo = 0, kStYes = 1, kStNext = 4, kStStuck = 5, kStEa = 6, kStWalk = 7, kStWhs = 8;

    class Case { public string Who; public bool Near; public bool Clip; public int Opt; }
    class Route { public int Opt; }   // options live on the route (native in the game), a model value here
    static int sOrigCalls;

    // ---- model of RouteReach / RouteView / RouteSocial / RouteStuck: Start, one walk, End ----
    static int SimpleStart(string who, bool isCase, out long h, out bool walk)
    {
        h = 0; walk = false;
        if (!isCase) return kStNext;
        walk = true; h = SaveHold.Put(new Case { Who = who }); return kStWalk;
    }
    static int SimpleEnd(long h, bool ok, System.Collections.Generic.List<string> log)
    {
        Case c = SaveHold.Get<Case>(h); SaveHold.Drop(h);
        if (c == null) return kStEa;
        log.Add(c.Who + (ok ? ":arrived" : ":stopped"));
        return ok ? kStYes : kStStuck;
    }
    static int Simple(string who, bool isCase, Func<bool> orig, System.Collections.Generic.List<string> log)
    {
        long h; bool walk;
        int s = SimpleStart(who, isCase, out h, out walk);
        if (s != kStWalk) return s;
        bool ok = true, done = false;
        try { if (walk) ok = orig(); done = true; }
        finally { if (!done) SaveHold.Drop(h); }
        return SimpleEnd(h, ok, log);
    }

    // ---- model of RouteUse: kStWhs path (one walk) and kStWalk path (near walk, then clip walk with options restored) ----
    static int UseStart(string who, bool whs, bool bu, out long h, out bool walk)
    {
        h = 0; walk = false;
        if (whs) { walk = true; h = SaveHold.Put(new Case { Who = who }); return kStWhs; }
        if (!bu) return kStNext;
        walk = true; h = SaveHold.Put(new Case { Who = who, Opt = 0 }); return kStWalk;
    }
    static int WhsFinish(long h, bool ok)
    {
        Case w = SaveHold.Get<Case>(h); SaveHold.Drop(h);
        if (w == null) return kStEa;
        return ok ? kStYes : kStStuck;
    }
    static int BuNear(Route r, long h, bool ok, bool clip)
    {
        bool keep = false;
        try
        {
            Case k = SaveHold.Get<Case>(h);
            if (k == null) return kStEa;
            if (!ok) return kStStuck;
            if (!clip) return kStStuck;
            k.Opt = r.Opt; r.Opt = 1;   // BuApproach: options relaxed, saved in the case
            keep = true; return kStWalk;
        }
        finally { if (!keep) SaveHold.Drop(h); }
    }
    static void BuRestore(Route r, long h, bool drop)
    {
        try { Case k = SaveHold.Get<Case>(h); if (k != null) r.Opt = k.Opt; }
        finally { if (drop) SaveHold.Drop(h); }
    }
    static int BuEnd(long h, bool walked)
    {
        Case k = SaveHold.Get<Case>(h);
        try { if (k == null) return walked ? kStYes : kStNo; return walked ? kStYes : kStNo; }
        finally { SaveHold.Drop(h); }
    }
    static int Use(Route r, string who, bool whs, bool bu, bool clip, Func<bool> nearOrig, Func<bool> clipOrig)
    {
        long h; bool walk;
        int s = UseStart(who, whs, bu, out h, out walk);
        if (s != kStWhs && s != kStWalk) return s;
        bool ok = true, done = false;
        try { if (walk) ok = nearOrig(); done = true; }
        finally { if (!done) SaveHold.Drop(h); }
        if (s == kStWhs) return WhsFinish(h, ok);
        s = BuNear(r, h, ok, clip);
        if (s != kStWalk) return s;
        bool walked = false;
        done = false;
        try { walked = clipOrig(); done = true; }
        finally { BuRestore(r, h, !done); }
        return BuEnd(h, walked);
    }

    // ---- model of VisitCommunityLotHook.RunHook / VisitTail: hold may be 0 (both switches off) ----
    static int sTripEnds;
    static bool Visit(bool hasTrip, Func<bool> orig)
    {
        long hold = SaveHold.Put(hasTrip ? new Case { Who = "trip" } : null);
        bool r; bool ran = false;
        try { r = orig(); ran = true; }
        finally { if (!ran) { try { if (SaveHold.Get<Case>(hold) != null) sTripEnds++; } finally { SaveHold.Drop(hold); } } }
        Case trip = SaveHold.Get<Case>(hold);
        try { if (trip != null && !r) sTripEnds++; return r; }
        finally { SaveHold.Drop(hold); }
    }

    static int Main()
    {
        SaveHold.Clear();
        var log = new System.Collections.Generic.List<string>();

        // plain call, token released
        Check(Simple("a", true, delegate { return true; }, log) == kStYes && SaveHold.Count == 0, "simple: plain walk arrives, token released");
        Check(Simple("a", true, delegate { return false; }, log) == kStStuck && SaveHold.Count == 0, "simple: stopped walk gives stuck, token released");
        Check(Simple("a", false, delegate { sOrigCalls++; return true; }, log) == kStNext && SaveHold.Count == 0 && sOrigCalls == 0, "simple: not this rule's case, no walk, no token");

        // missing token after a load: the game's own answer, no throw
        Check(Simple("a", true, delegate { SaveHold.Clear(); return true; }, log) == kStEa && SaveHold.Count == 0, "simple: load during the walk gives kStEa");
        Check(Use(new Route(), "a", true, false, true, delegate { SaveHold.Clear(); return true; }, delegate { return true; }) == kStEa, "use/whs: load during the walk gives kStEa");
        Check(Use(new Route(), "a", false, true, true, delegate { SaveHold.Clear(); return true; }, delegate { return true; }) == kStEa && SaveHold.Count == 0, "use/bu: load during the near walk gives kStEa");
        Route rl = new Route();
        int rc = Use(rl, "a", false, true, true, delegate { return true; }, delegate { SaveHold.Clear(); return true; });
        Check(rc == kStYes && SaveHold.Count == 0, "use/bu: load during the clip walk keeps the walk's answer, nothing restored, no throw");
        Check(Visit(true, delegate { SaveHold.Clear(); return false; }) == false && SaveHold.Count == 0, "visit: load during Run leaves the game's answer");
        // old token never names a record made after the load
        long old = SaveHold.Put(new Case()); SaveHold.Clear(); long fresh = SaveHold.Put(new Case());
        Check(old != fresh && SaveHold.Get<Case>(old) == null && SaveHold.Get<Case>(fresh) != null, "old token does not match a record made after the load");
        Check(SaveHold.Get<string>(fresh) == null, "wrong type answers null");
        SaveHold.Drop(fresh);

        // nested: an inner rule inside the outer walk keeps its own record
        log.Clear();
        int n = Simple("outer", true, delegate { Simple("inner", true, delegate { return true; }, log); return true; }, log);
        Check(n == kStYes && log.Count == 2 && log[0] == "inner:arrived" && log[1] == "outer:arrived" && SaveHold.Count == 0, "nested calls do not collide");
        // nested use inside use: the clip walk of the outer runs another Use
        Route rn = new Route();
        int u = Use(rn, "o", false, true, true, delegate { return true; }, delegate { Use(new Route(), "i", true, false, true, delegate { return true; }, delegate { return true; }); return true; });
        Check(u == kStYes && SaveHold.Count == 0 && rn.Opt == 0, "use inside the clip walk of use: both released, options back");

        // two Sims on one hook, both asleep at once
        log.Clear();
        long h1, h2; bool w1, w2;
        SimpleStart("simA", true, out h1, out w1); SimpleStart("simB", true, out h2, out w2);
        Check(h1 != h2 && SaveHold.Count == 2, "two Sims: two tokens");
        SimpleEnd(h2, true, log); SimpleEnd(h1, false, log);
        Check(log.Count == 2 && log[0] == "simB:arrived" && log[1] == "simA:stopped" && SaveHold.Count == 0, "two Sims keep their own records, in either order");
        // a load wipes one, the other (made after) still works
        SimpleStart("simA", true, out h1, out w1); SaveHold.Clear(); SimpleStart("simB", true, out h2, out w2);
        log.Clear();
        Check(SimpleEnd(h1, true, log) == kStEa && SimpleEnd(h2, true, log) == kStYes && log.Count == 1 && log[0] == "simB:arrived", "two Sims across a load: old one misses, new one works");

        // exception path: rethrown, token released, nothing applied
        log.Clear(); bool threw = false;
        try { Simple("x", true, delegate { throw new InvalidOperationException(); }, log); } catch (InvalidOperationException) { threw = true; }
        Check(threw && log.Count == 0 && SaveHold.Count == 0, "simple: exception in the walk releases the token and rethrows");
        threw = false;
        try { Use(new Route(), "x", true, false, true, delegate { throw new InvalidOperationException(); }, delegate { return true; }); } catch (InvalidOperationException) { threw = true; }
        Check(threw && SaveHold.Count == 0, "use/whs: exception in the walk releases the token");
        threw = false;
        try { Use(new Route(), "x", false, true, true, delegate { throw new InvalidOperationException(); }, delegate { return true; }); } catch (InvalidOperationException) { threw = true; }
        Check(threw && SaveHold.Count == 0, "use/bu: exception in the near walk releases the token");
        threw = false; Route re = new Route();
        try { Use(re, "x", false, true, true, delegate { return true; }, delegate { throw new InvalidOperationException(); }); } catch (InvalidOperationException) { threw = true; }
        Check(threw && SaveHold.Count == 0 && re.Opt == 0, "use/bu: exception in the clip walk restores the options and releases the token");
        sTripEnds = 0; threw = false;
        try { Visit(true, delegate { throw new InvalidOperationException(); }); } catch (InvalidOperationException) { threw = true; }
        Check(threw && SaveHold.Count == 0 && sTripEnds == 1, "visit: exception in Run ends the trip once and releases the token");

        // every normal exit of use leaves no token
        Route ro = new Route();
        Check(Use(ro, "a", true, false, true, delegate { return true; }, delegate { return true; }) == kStYes && SaveHold.Count == 0, "use/whs ok: released");
        Check(Use(ro, "a", true, false, true, delegate { return false; }, delegate { return true; }) == kStStuck && SaveHold.Count == 0, "use/whs stopped: released");
        Check(Use(ro, "a", false, false, true, delegate { return true; }, delegate { return true; }) == kStNext && SaveHold.Count == 0, "use none: no token");
        Check(Use(ro, "a", false, true, true, delegate { return false; }, delegate { return true; }) == kStStuck && SaveHold.Count == 0, "use/bu near stopped: released");
        Check(Use(ro, "a", false, true, false, delegate { return true; }, delegate { return true; }) == kStStuck && SaveHold.Count == 0, "use/bu no clip: released");
        Check(Use(ro, "a", false, true, true, delegate { return true; }, delegate { return false; }) == kStNo && SaveHold.Count == 0 && ro.Opt == 0, "use/bu clip walk stopped: released, options back");
        Check(Use(ro, "a", false, true, true, delegate { return true; }, delegate { return true; }) == kStYes && SaveHold.Count == 0 && ro.Opt == 0, "use/bu clip walk ok: released, options back");
        // visit with both trip switches off: token 0, no trace
        Check(Visit(false, delegate { return true; }) == true && SaveHold.Count == 0, "visit without a trip: nothing held");
        Check(Visit(true, delegate { return true; }) == true && SaveHold.Count == 0, "visit with a trip: released");

        Console.WriteLine(sFail == 0 ? "savestacka: PASS" : "savestacka: " + sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}
