using System;
using Ts3Fixes;

// Offline checks of WishSharedShadowCore (docs/924 M7.2 shadow, log only). Called from WishEngineTest.Main.
static class WishSharedShadowTest
{
    public static void Run(Action<bool, string> check)
    {
        WishSharedShadowCore c = new WishSharedShadowCore();
        object e1 = new object(), e2 = new object();
        c.Record(e1, "1|10|s|0", 10, "Friends", false, false, 3);
        c.Record(e1, "1|10|s|0", 10, "Friends", false, false, 4);   // repeat, agrees
        c.Record(e1, "1|10|s|0", 10, "Friends", true, false, 5);    // repeat, disagrees
        c.Record(e1, "2|10|s|0", 10, "Friends", false, false, 3);   // another Sim: not a repeat
        c.Record(e1, "1|20|s|0", 20, "Count", false, true, 7);      // stateful primitive
        c.Record(e1, "1|20|s|0", 20, "Count", false, false, 8);     // its repeat is not shareable
        c.Record(e2, "1|10|s|0", 10, "Friends", false, false, 2);   // new event: not a repeat
        WishSharedShadowCore.Prim f = c.Prims[10], k = c.Prims[20];
        check(c.Events == 2, "wishsharedshadow: two events");
        check(f.Calls == 5 && f.Repeats == 2 && f.Agree == 1 && f.Disagree == 1 && f.RepeatUs == 9, "wishsharedshadow: repeats only within one event and one key");
        check(!f.Stateful && k.Stateful && k.Repeats == 1, "wishsharedshadow: a progress change marks the primitive stateful");
        string s = c.Format(5);
        check(s.Contains("repeats 3 (stateful 1), shareable 2 (ms 0, disagree 1)"), "wishsharedshadow: totals split shareable from stateful: " + s);
        check(s.Contains("| disagree: Friends 1/2;") && s.Contains("| stateful: Count rep 1/2;"), "wishsharedshadow: lists disagreements and stateful primitives");
        c.Reset();
        check(c.Prims.Count == 0 && c.Events == 0, "wishsharedshadow: reset");
    }
}
