using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of EventCrowdCore: target, need, rate and live cap, who may be taken, source order, the Sims of an event,
// the stay-live rule, the log line's moment.
static class EventCrowdTest
{
    static int sFail;
    static void Eq(string what, object want, object got)
    {
        if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); }
    }

    static int Main()
    {
        Eq("open", 9, EventCrowdCore.Target(true, 9f, true, 4f, 100, 50f));
        Eq("open, EA wants none, next hour", 4, EventCrowdCore.Target(true, 0f, true, 4f, 100, 50f));
        Eq("hour before", 4, EventCrowdCore.Target(false, 9f, true, 4f, 100, 50f));
        Eq("closed", 0, EventCrowdCore.Target(false, 9f, false, 4f, 100, 50f));
        Eq("small town", 5, EventCrowdCore.Target(true, 9f, false, 0f, 25, 50f));
        Eq("no EA total", 9, EventCrowdCore.Target(true, 9f, false, 0f, 25, 0f));
        Eq("need", 3, EventCrowdCore.Need(9, 4, 2));
        Eq("need met", 0, EventCrowdCore.Need(9, 10, 0));

        EventCrowdCore c = new EventCrowdCore();
        long s = EventCrowdCore.kGapUs;
        Eq("first", true, c.MayBring(0, 0));
        c.Brought(5 * s);
        Eq("too soon", false, c.MayBring(6 * s - 1, 0));
        Eq("a second later", true, c.MayBring(6 * s, 19));
        Eq("cap", false, c.MayBring(6 * s, 20));
        Eq("refused 4", true, EventCrowdCore.PushesOk(4));
        Eq("refused 5", false, EventCrowdCore.PushesOk(5));

        Eq("idle NPC", true, EventCrowdCore.MayTake(false, false, false, true));
        Eq("proxy home out: pages in", true, EventCrowdCore.HomePagesIn(true, true, true));
        Eq("home out, no vehicle proxy", false, EventCrowdCore.HomePagesIn(true, true, false));
        Eq("proxy row, home loaded", false, EventCrowdCore.HomePagesIn(true, false, true));
        Eq("no home", false, EventCrowdCore.HomePagesIn(false, false, false));
        Eq("proxy slot", 8, EventCrowdCore.EProxyHome);
        // K4 (docs/51 sec. 852): a member of a household the player evicted (in the bin, no home) is never brought
        Eq("evicted: household in the bin, no home", true, EventCrowdCore.Evicted(true, false, true));
        Eq("homeless townie: no home, not in the bin", false, EventCrowdCore.Evicted(true, false, false));
        Eq("a household with a home is not evicted", false, EventCrowdCore.Evicted(true, true, true));
        Eq("no household: not this rule (the scope rule refuses it)", false, EventCrowdCore.Evicted(false, false, true));
        Eq("player", false, EventCrowdCore.MayTake(true, false, false, true));
        Eq("odd", false, EventCrowdCore.MayTake(false, true, false, true));
        Eq("away", false, EventCrowdCore.MayTake(false, false, true, true));
        Eq("busy", false, EventCrowdCore.MayTake(false, false, false, false));

        List<EventCrowdCore.Cand> l = new List<EventCrowdCore.Cand>();
        l.Add(new EventCrowdCore.Cand(1, EventCrowdCore.SHomeless, 0));
        l.Add(new EventCrowdCore.Cand(2, EventCrowdCore.SParked, 1));
        l.Add(new EventCrowdCore.Cand(3, EventCrowdCore.SRemoved, 2));
        l.Add(new EventCrowdCore.Cand(4, EventCrowdCore.SFar, 900));
        l.Add(new EventCrowdCore.Cand(6, EventCrowdCore.SFar, 300));
        l.Add(new EventCrowdCore.Cand(5, EventCrowdCore.SFar, 300));
        EventCrowdCore.Order(l);
        string o = "";
        foreach (EventCrowdCore.Cand x in l) o += x.Id;
        Eq("order", "564321", o);

        c.Add(1, 70, 0, true); c.Add(2, 70, 100, true); c.Add(3, 71, 100, true); c.Add(4, 70, 100, false);
        Eq("on way", 3, c.OnWay(70, 100, 120, delegate(ulong id) { return false; }));
        Eq("on way, one settled", 2, c.OnWay(70, 100, 120, delegate(ulong id) { return id == 2; }));
        Eq("on way, one late", 2, c.OnWay(70, 120, 120, delegate(ulong id) { return false; }));
        c.Prune(150, 120, delegate(ulong id, bool live) { return live && id == 2; });
        Eq("parked again leaves", "True False True True", c.Has(1) + " " + c.Has(2) + " " + c.Has(3) + " " + c.Has(4));
        c.Prune(220, 120, delegate(ulong id, bool live) { return false; });
        Eq("release that never came", "True True False", c.Has(1) + " " + c.Has(3) + " " + c.Has(4));

        EventCrowdCore.Own w = c.Get(1);
        Eq("keep on the way", true, EventCrowdCore.Keep(w, true, false, 119, 120));
        Eq("keep too long", false, EventCrowdCore.Keep(w, true, false, 120, 120));
        Eq("keep on the lot", true, EventCrowdCore.Keep(w, true, true, 999, 120));
        Eq("event over", false, EventCrowdCore.Keep(w, false, true, 1, 120));
        Eq("not ours", false, EventCrowdCore.Keep(c.Get(9), true, true, 1, 120));

        long g = EventCrowdCore.kLogUs;
        Eq("log full", true, EventCrowdCore.LogDue(false, true, 0, 10, 11));
        Eq("log wait", false, EventCrowdCore.LogDue(false, true, 2, 10, g + 9));
        Eq("log late", true, EventCrowdCore.LogDue(false, true, 2, 10, g + 10));
        Eq("log closed", false, EventCrowdCore.LogDue(false, false, 0, 10, g + 10));
        Eq("log once", false, EventCrowdCore.LogDue(true, true, 0, 10, g + 10));
        c.Clear();
        Eq("clear", 0, c.Count);
        Console.WriteLine(sFail == 0 ? "eventcrowd: PASS" : "eventcrowd: " + sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}
