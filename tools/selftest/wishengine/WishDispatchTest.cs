using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of WishDispatchCore (wishdispatchshadow, docs/924 §5.13). Called from WishEngineTest.Main.
static class WishDispatchTest
{
    public static void Run(Action<bool, string> check)
    {
        // EaCall(inSnapshot, calledBefore, hasManager, inManagerNow, changedSinceBegin, twinHeld)
        check(WishDispatchCore.EaCall(true, false, true, true, false, false) == WishDispatchCore.Match, "in the index: match");
        check(WishDispatchCore.EaCall(true, false, true, false, false, false) == WishDispatchCore.Match, "in the index, removed during the event: still a match");
        check(WishDispatchCore.EaCall(true, true, true, true, false, false) == WishDispatchCore.Duplicate, "second call in one event: duplicate");
        check(WishDispatchCore.EaCall(false, false, false, false, false, false) == WishDispatchCore.OrphanNoManager, "owner without a manager: orphan");
        check(WishDispatchCore.EaCall(false, false, true, false, false, true) == WishDispatchCore.OrphanTwin, "not active, twin held: orphan with twin");
        check(WishDispatchCore.EaCall(false, false, true, false, true, false) == WishDispatchCore.OrphanNoTwin, "not active, no twin: orphan without twin");
        check(WishDispatchCore.EaCall(false, false, true, true, true, false) == WishDispatchCore.LateAdd, "added during the event: late add");
        check(WishDispatchCore.EaCall(false, false, true, true, false, false) == WishDispatchCore.Foreign, "active, unchanged, not in the index: unexplained");

        // IndexOnly(inManagerNow, hasListener, completed, applies, registered, sameKey)
        check(WishDispatchCore.IndexOnly(false, true, false, true, true, true) == WishDispatchCore.NotListening, "left the manager: not listening");
        check(WishDispatchCore.IndexOnly(true, false, false, true, false, true) == WishDispatchCore.NotListening, "no listener: not listening");
        check(WishDispatchCore.IndexOnly(true, true, true, true, false, true) == WishDispatchCore.NotListening, "completed: not listening");
        check(WishDispatchCore.IndexOnly(true, true, false, false, true, true) == WishDispatchCore.NotListening, "event for another target: not listening");
        check(WishDispatchCore.IndexOnly(true, true, false, true, false, true) == WishDispatchCore.Lost, "listener not in the tracker: lost");
        check(WishDispatchCore.IndexOnly(true, true, false, true, true, false) == WishDispatchCore.OtherKey, "filed under another actor");
        check(WishDispatchCore.IndexOnly(true, true, false, true, true, true) == WishDispatchCore.Uncalled, "registered and not called: unexplained");

        object a = new object(), b = new object(), c = new object(), x = new object();
        check(WishDispatchCore.FirstOutOfOrder(new List<object> { a, b, c }, new List<object> { a, b, c }) == -1, "same order");
        check(WishDispatchCore.FirstOutOfOrder(new List<object> { a, x, c }, new List<object> { a, b, c }) == -1, "nodes in one list only are skipped");
        check(WishDispatchCore.FirstOutOfOrder(new List<object> { b, a }, new List<object> { a, b, c }) == 0, "swapped: first index place out of order");
        check(WishDispatchCore.FirstOutOfOrder(new List<object> { a, c, b }, new List<object> { a, b, c }) == 1, "a re-added listener moved to the end");
        check(WishDispatchCore.FirstOutOfOrder(new List<object>(), new List<object> { a }) == -1 && WishDispatchCore.FirstOutOfOrder(null, null) == -1, "nothing to compare");

        check(WishDispatchCore.Verdict(0, 0) == "NO CASE" && WishDispatchCore.Verdict(5, 0) == "MATCH" && WishDispatchCore.Verdict(5, 1) == "DIFF", "verdicts");
    }
}
