using System;
using System.Collections.Generic;
using Ts3Fixes;

static class ResortStaffTest
{
    static int sFail;
    static void Eq(string name, object got, object want) { if (!Equals(got, want)) { sFail++; Console.WriteLine("FAIL " + name + ": got " + got + " want " + want); } }
    // a step that must not throw: a throw is a FAIL line, not a crash
    static void Safe(string name, Action a) { try { a(); } catch (Exception x) { sFail++; Console.WriteLine("FAIL " + name + ": threw " + x.GetType().Name); } }

    static int Main()
    {
        const ulong lotA = 1, lotB = 2, lotC = 3;
        ResortStaffCore c = new ResortStaffCore();
        Predicate<ulong> none = v => false;
        Eq("nothing out: a missing object's record goes", c.KeepOnPass(false, false), false);
        Eq("nothing out: a sale deletes", c.KeepOnDispose(10), false);
        c.Out(lotA, new List<ulong> { 10, 11 });
        Eq("Dispose inside the Destroy call keeps", c.KeepOnDispose(10), true);
        Eq("sale on a loaded lot while A is out", c.KeepOnDispose(20), false);
        c.Out(lotB, new List<ulong> { 30 });
        Eq("Dispose late, after another lot's drop", c.KeepOnDispose(11), true);
        Eq("pass while out keeps", c.KeepOnPass(false, false), true);
        Eq("pass on a found object without a post deletes", c.KeepOnPass(true, true), false);
        c.StillLive(lotB, new List<ulong> { 30 });
        Eq("cancelled drop: a survivor's sale deletes", c.KeepOnDispose(30), false);
        Eq("cancelled drop: other lots untouched", c.KeepOnDispose(10), true);
        Eq("short page-in names nothing to delete", c.In(lotA, false, v => v == 10).Count, 0);
        Eq("short: the object that is there sells", c.KeepOnDispose(10), false);
        Eq("short: the missing one is kept", c.KeepOnDispose(11), true);
        c.In(lotB, true, none);
        Eq("short: the pass keeps the missing", c.KeepOnPass(false, false), true);
        c.Out(lotA, new List<ulong> { 10 });
        Eq("re-cloud of a short lot keeps the missing id", c.KeepOnDispose(11), true);
        Eq("repair: the whole page-in names the ids", c.In(lotA, true, none).Count, 2);
        Eq("only once", c.In(lotA, true, none).Count, 0);
        Eq("same lot out earlier: a sale deletes", c.KeepOnDispose(10), false);
        Eq("all in: a missing object's record goes", c.KeepOnPass(false, false), false);
        c.Out(lotA, new List<ulong> { 10 });
        c.In(lotA, false, v => true);
        Eq("short with every post there forgets the lot", c.Count, 0);
        c.Out(lotC, null);   // left out at world load, ids unknown
        Eq("unknown ids: dispose deletes", c.KeepOnDispose(10), false);
        c.In(lotC, false, none);
        Eq("unknown ids: forgotten even when short", c.Count, 0);
        Eq("the native list alone protects", c.KeepOnPass(false, true), true);
        // several lots, a drop that broke off, ids not known, the caller's own list
        c.Clear(); List<ulong> mine = new List<ulong> { 12 };
        c.Out(lotA, new List<ulong> { 10, 11 }); c.Out(lotB, new List<ulong> { 30, 31 });
        Eq("a later lot's id is found too", c.KeepOnDispose(31), true);
        c.StillLive(lotB, new List<ulong> { 30 });
        Eq("broken drop: what is gone stays noted", c.KeepOnDispose(31), true);
        c.StillLive(lotC, new List<ulong> { 40 });
        Eq("broken drop of a lot not noted notes nothing", c.Count == 2 && !c.KeepOnDispose(40), true);
        c.Out(lotC, null); Safe("broken drop, unknown ids", () => c.StillLive(lotC, new List<ulong> { 40 }));
        Eq("broken drop, unknown ids: nothing kept", c.KeepOnDispose(40), false);
        Safe("ids after unknown ones", () => c.Out(lotC, new List<ulong> { 41 }));
        Eq("ids known after unknown ones", c.KeepOnDispose(41), true);
        c.In(lotA, false, v => v == 10); c.Out(lotA, mine);
        Eq("re-cloud leaves the caller's list alone", mine.Count, 1);
        c.Out(lotC, null);
        c.Clear(); c.Out(lotC, null);
        List<ulong> whole = c.In(lotC, true, none);
        Eq("unknown ids, whole page-in: an empty list", whole == null ? -1 : whole.Count, 0);
        c.Out(lotB, new List<ulong> { 1 }); c.Clear();
        Eq("quit clears", c.Count, 0);

        Dictionary<ulong, string> r = new Dictionary<ulong, string> { { 10, "hired" }, { 30, "empty" } };
        string old;
        Eq("new id takes the record", ResortStaffCore.Move(r, 10ul, 30ul, out old), true);
        Eq("replaced record handed back", old, "empty");
        Eq("record under the new id", r.ContainsKey(30) ? r[30] : null, "hired");
        Eq("old id gone", r.ContainsKey(10), false);
        Eq("no record, no move", ResortStaffCore.Move(r, 77ul, 30ul, out old), false);
        Eq("and nothing lost", r.ContainsKey(30) ? r[30] : null, "hired");
        Eq("move to a free id", ResortStaffCore.Move(r, 30ul, 31ul, out old) && old == null && r.ContainsKey(31) && r[31] == "hired", true);
        Console.WriteLine(sFail == 0 ? "PASS resortstaff" : "FAIL resortstaff " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}
