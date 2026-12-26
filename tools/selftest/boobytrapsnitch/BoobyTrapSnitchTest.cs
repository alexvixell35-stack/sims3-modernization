using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of BoobyTrapSnitchCore (docs/2149): a model of Punishment's set-trap broadcaster with several Sims walking in.
static class BoobyTrapSnitchTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    class Model { public object Cast = new object(); public object Banned; public int Deviant; public bool Caught; }

    // EA's body: if (Should) { exit; Apply; if (mUsingBannedObjectBroadcaster != null) { mSet.EndBroadcast(); mSet = null; } }
    static void Ea(Model m, object fired)
    {
        m.Caught = true; m.Deviant++;
        if (m.Banned != null) { if (m.Cast == null) throw new NullReferenceException(); m.Cast = null; }
    }

    static void Fixed(Model m, object fired)
    {
        if (BoobyTrapSnitchCore.SkipStale(object.ReferenceEquals(m.Cast, fired))) return;
        Ea(m, fired);
        if (BoobyTrapSnitchCore.EndAfter(m.Caught, m.Cast != null && object.ReferenceEquals(m.Cast, fired))) m.Cast = null;
    }

    static int Walk(bool fix, bool banned, int sims, out bool threw)
    {
        Model m = new Model(); if (banned) m.Banned = new object();
        object b = m.Cast; threw = false;
        try { for (int i = 0; i < sims; i++) { if (fix) Fixed(m, b); else Ea(m, b); } }
        catch (NullReferenceException) { threw = true; }
        return m.Deviant;
    }

    static int Main()
    {
        bool threw;
        Check(Walk(false, false, 3, out threw) == 3 && !threw, "mutant (EA): three Sims walking in, three deviant behaviours");
        Walk(false, true, 2, out threw);
        Check(threw, "mutant (EA): banned object in use, second callback throws");
        Check(Walk(true, false, 3, out threw) == 1 && !threw, "fixed: three Sims, one deviant behaviour");
        Check(Walk(true, true, 2, out threw) == 1 && !threw, "fixed: banned object in use, no throw, one deviant behaviour");
        Check(Walk(true, false, 1, out threw) == 1, "fixed: one Sim, EA's single deviant behaviour kept");
        Check(!BoobyTrapSnitchCore.EndAfter(false, true), "not caught (giggle only): broadcast stays");
        Check(!BoobyTrapSnitchCore.EndAfter(true, false), "caught but already ended: nothing to end");
        Console.WriteLine("boobytrapsnitch: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
