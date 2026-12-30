using System;
using System.Collections.Generic;
using Ts3Fixes;
using D = Ts3Fixes.DirectSaveCore;
using U = Ts3Fixes.UnloadDesimCore;

static class DirectSaveTest
{
    static int bad;
    static void Is(object got, object want, string what) { if (!got.Equals(want)) { Console.WriteLine("FAIL " + what + ": " + got + ", want " + want); bad++; } }
    static string L(IEnumerable<ulong> l) { List<string> s = new List<string>(); foreach (ulong x in l) s.Add(x.ToString()); return string.Join(",", s.ToArray()); }

    static int Main()
    {
        // 1..4 ours, 5 household, 6 unknown scope (both kRsScope), 7 mid-fade, 8 the add fails, 9 the add does not stick; 2 twice
        Dictionary<ulong, int> armed = new Dictionary<ulong, int>();
        D c = new D();
        List<ulong> ids = new List<ulong>(new ulong[] { 1, 2, 2, 3, 4, 5, 6, 7, 8, 9 });
        D.Rule rule = delegate(ulong id) { return id == 5 || id == 6 ? U.kRsScope : U.kRsYes; };
        D.ArmedFn isArmed = delegate(ulong id) { return armed.ContainsKey(id); };
        D.RemoveFn remove = delegate(ulong id) { armed.Remove(id); };
        D.AddFn add = delegate(ulong id, double m)
        {
            if (id == 8) { armed[id] = 1; return false; }
            if (id == 9) return true;
            Is(armed.ContainsKey(id), false, "one alarm per NPC " + id);
            armed[id] = 1; return true;
        };
        c.Arm(ids, rule, delegate(ulong id) { return id == 7 ? D.kMidFade : D.kDirect; }, add, isArmed, remove);
        Is(L(c.Ids), "1,2,3,4", "armed");
        Is(L(armed.Keys), "1,2,3,4", "alarms: no household Sim, no leftover of a failed add");
        Is(L(ids), "5,6,7,8,9", "the rest goes to the fallback");
        Is(c.Held, 7, "held"); Is(c.Why[D.kDirect], 4, "direct"); Is(c.Why[D.kMidFade], 1, "midfade"); Is(c.Why[D.kError], 2, "error");

        // before the write: 2 got a Sim (no second one), 3's alarm vanished (made now), 4 became the player's
        armed.Remove(3);
        List<ulong> unsure = new List<ulong>();
        List<ulong> make = c.Recheck(delegate(ulong id) { return id == 2 ? U.kRsHasSim : id == 4 ? U.kRsScope : U.kRsYes; }, isArmed, remove, unsure);
        Is(L(unsure), "", "all readable"); Is(L(make), "3", "missed NPC made"); Is(L(c.Ids), "1", "kept"); Is(L(armed.Keys), "1", "no duplicate, no player alarm");

        // S2: 1 cannot be read: reported, not made, its alarm stays
        Is(L(c.Recheck(delegate(ulong id) { return U.kRsUnsure; }, isArmed, remove, unsure)), "", "unreadable: not made"); Is(L(unsure), "1", "unreadable: reported"); Is(L(c.Ids), "1", "unreadable: still listed"); Is(L(armed.Keys), "1", "unreadable: alarm kept");
        Is(D.HoldRule(U.kRsUnsure, true, true, false), D.kHoldEa, "hold unreadable: EA's");

        // after the write: one removal throws, the others still go, and it is tried again
        armed[2] = 1; c.Ids.Add(2);
        Is(c.Clear(delegate(ulong id) { if (id == 1) throw new Exception(); armed.Remove(id); }, isArmed), 1, "left after a throw");
        Is(L(armed.Keys), "1", "the other alarm is gone");
        Is(c.Clear(delegate(ulong id) { }, isArmed), 1, "a removal that did not take is left");
        Is(c.Clear(remove, isArmed), 0, "left"); Is(armed.Count, 0, "alarm left behind");

        Is(D.FireMin(0, 1), 2.0, "first"); Is(D.FireMin(3, 4), 2.75, "spread"); Is(D.FireMin(999, 1000) < 32, true, "span"); Is(D.FireMin(1, 1000) > D.FireMin(0, 1000), true, "order");
        Is(D.Sort(false, false, false, false, false, false), D.kDirect, "direct sort");
        for (int i = 1; i < 7; i++) Is(D.Sort(i == 1, i == 2, i == 3, i == 4, i == 5, i == 6), i, "sort " + i);

        // load: player/unknown scope with no Sim is EA's; a Sim already there is never sent home; gone ones drop
        Is(D.LoadRule(true, false, false), D.kLeave, "load household"); Is(D.LoadRule(true, true, false), D.kDrop, "load household with a Sim");
        Is(D.LoadRule(false, true, false), D.kDrop, "load has a Sim"); Is(D.LoadRule(false, false, true), D.kDrop, "load gone"); Is(D.LoadRule(false, false, false), D.kTake, "load take");

        // clouding on: held, never built here
        Is(D.HoldRule(U.kRsYes, true, true, false), D.kHoldFar, "far-held"); Is(D.HoldRule(U.kRsYes, true, true, true), D.kHoldFar, "far-held late");
        Is(D.HoldRule(U.kRsYes, true, false, false), D.kHoldWait, "waits for the far model"); Is(D.HoldRule(U.kRsYes, true, false, true), D.kHoldLater, "far model never came");
        Is(D.HoldRule(U.kRsYes, false, true, false), D.kHoldLater, "far-Sim cannot hold it"); Is(D.HoldRule(U.kRsAway, true, true, false), D.kHoldLater, "away");
        Is(D.HoldRule(U.kRsScope, true, true, false), D.kHoldEa, "hold household"); Is(D.HoldRule(U.kRsHasSim, true, true, false), D.kHoldDone, "hold has a Sim");
        Is(D.HoldRule(U.kRsDead, true, true, false), D.kHoldDone, "hold dead"); Is(D.HoldRule(U.kRsOdd, true, true, false), D.kHoldDone, "hold odd");

        // items: fallback unless the switch is on and the household has a family inventory
        Is(D.ItemsBlock(false, false, false), false, "no items"); Is(D.ItemsBlock(true, true, true), false, "items direct");
        Is(D.ItemsBlock(true, false, true), true, "items, switch off"); Is(D.ItemsBlock(true, true, false), true, "no family inventory");
        Is(D.ItemStash(false, true), true, "switch off stashes all"); Is(D.ItemDropCopy(false, false, false), true, "switch off swaps any copy");
        // 5 save-load rounds: makes two Sims per session (load, then taken and made again). a, b = own; g* = EA's starter copy of type a
        List<string> fam = new List<string>(), sim = new List<string>(new string[] { "a", "b" }), granted = new List<string>(), own = new List<string>();
        for (int round = 0; round < 5; round++)
        {
            if (round > 0) own.Clear();   // the load: the list is gone
            for (int k = 0; k < 2; k++)
            {
                foreach (string o in sim) if (D.ItemStash(true, granted.Contains(o))) { fam.Add(o); own.Add(o); }
                sim.Clear(); granted.Clear();
                sim.Add("g" + round + k); granted.Add("g" + round + k);
                if (k == 0 && round > 0) sim.Add("n" + round);   // the Sim picked one up
                foreach (string o in own)
                {
                    if (!fam.Remove(o)) continue;
                    if (o == "a") foreach (string x in sim.ToArray()) if (D.ItemDropCopy(true, granted.Contains(x), own.Contains(x))) { sim.Remove(x); break; }
                    sim.Add(o);
                }
            }
            foreach (string o in sim) if (D.ItemStash(true, granted.Contains(o))) { fam.Add(o); own.Add(o); }
            sim.Clear(); granted.Clear();
            fam.Sort();
            List<string> want = new List<string>(new string[] { "a", "b" });
            for (int n = 1; n <= round; n++) want.Add("n" + n);
            Is(string.Join(",", fam.ToArray()), string.Join(",", want.ToArray()), "items after round " + (round + 1));
        }
        Is(D.ItemDropCopy(true, false, false), false, "an item not just granted stays"); Is(D.ItemDropCopy(true, true, true), false, "own item stays");
        Console.WriteLine(bad == 0 ? "directsave: all cases pass" : "directsave: " + bad + " FAIL");
        return bad == 0 ? 0 : 1;
    }
}
