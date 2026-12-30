using System;
using System.Collections.Generic;
using Ts3Fixes;

static class BuffStateTest
{
    sealed class FakeSim { public bool Destroyed, Unreadable; }
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }
    static bool Gone(FakeSim s) { if (s.Unreadable) throw new InvalidOperationException(); return s.Destroyed; }

    static void Main()
    {
        FakeSim live = new FakeSim(), dead = new FakeSim { Destroyed = true }, dead2 = new FakeSim { Destroyed = true }, odd = new FakeSim { Unreadable = true };
        Dictionary<FakeSim, string> t = new Dictionary<FakeSim, string>();
        t[live] = "a"; t[dead] = "b"; t[dead2] = "c"; t[odd] = "d";
        Check(BuffSharedStateCore.DropGone(t, Gone) == 2, "two removed Sims dropped");
        Check(t.Count == 2 && t.ContainsKey(live) && t[live] == "a", "the live Sim keeps its entry");
        Check(t.ContainsKey(odd), "a Sim that cannot be read stays (never dropped on a guess)");
        Check(!t.ContainsKey(dead) && !t.ContainsKey(dead2), "the removed Sims' bodies are no longer held");
        Check(BuffSharedStateCore.DropGone(t, Gone) == 0 && t.Count == 2, "a second pass drops nothing");
        t[dead] = "b";
        Check(BuffSharedStateCore.DropGone(t, Gone) == 1 && t.Count == 2, "the count is what was dropped, not what is left");
        Check(BuffSharedStateCore.DropGone<FakeSim, string>(null, Gone) == 0 && BuffSharedStateCore.DropGone(t, null) == 0, "no table or no test: nothing");
        Console.WriteLine(sFails == 0 ? "buffstate selftest: ok" : "buffstate selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
