using System;
using Ts3Fixes;

// Offline self-check of ListenerOwnersCore (docs/990 §5d): every input combination against the rule written out a second
// time here, plus the named cases (household gate, a fairy's second instantiation, EA's nulled task field).
static class ListenerOwnersTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }
    static bool B(int bits, int i) { return ((bits >> i) & 1) != 0; }

    static void Main()
    {
        for (int m = 0; m < 32; m++)
        {
            bool a = B(m, 0), b = B(m, 1), c = B(m, 2), d = B(m, 3), e = B(m, 4);
            Check(ListenerOwnersCore.Gate(a, b, c) == (c ? b : a), "gate " + m);
            Check(ListenerOwnersCore.DropOld(a, b, c, d) == (d && (c ? b : a)), "dropold " + m);
            Check(ListenerOwnersCore.RestoreTaskField(a, b, c, d) == (a && b && c && d), "task " + m);
            Check(ListenerOwnersCore.MedicalStale(a, b, c) == (a && (b || !c)), "medical " + m);
            Check(ListenerOwnersCore.ReAdd(a, b, c, d, e) == (d && e && (c ? b : a)), "readd " + m);
            Check(ListenerOwnersCore.OwnerGoneForGood(a, b) == (a || !b), "gone " + m);
        }
        Check(!ListenerOwnersCore.DropOld(true, false, true, true), "household Sim untouched without the hh switch");
        Check(ListenerOwnersCore.DropOld(true, false, false, true), "NPC fairy re-instantiated: old moon listener dropped");
        Check(!ListenerOwnersCore.DropOld(true, true, false, false), "first instantiation: nothing to drop");
        Check(ListenerOwnersCore.RestoreTaskField(true, true, true, true), "EA nulled the field and kept the listener");
        Check(!ListenerOwnersCore.RestoreTaskField(true, true, false, true), "field untouched by EA");
        Check(!ListenerOwnersCore.MedicalStale(true, false, true), "listener of the current live Sim stays");
        Check(ListenerOwnersCore.MedicalStale(true, true, false), "listener of a destroyed Sim is stale");
        Check(!ListenerOwnersCore.OwnerGoneForGood(false, true), "live career keeps its listener");
        Console.WriteLine(sFails == 0 ? "listenerowners selftest: ok" : "listenerowners selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
