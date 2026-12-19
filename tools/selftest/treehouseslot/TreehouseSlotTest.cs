using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of TreehouseSlotCore (docs/2150): a model of Treehouse's free-slot list with occupants reset inside.
static class TreehouseSlotTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    const int N = 4;

    // EA: RequestSlot = free[0]; RemoveAt(0). Exit gives it back; a reset does not.
    static int Take(List<int> free) { int r = free[0]; free.RemoveAt(0); return r; }

    // Four kids climb in and are reset inside (no UnRequestSlot), a fifth tries to climb in.
    static bool FifthEnters(bool fix)
    {
        List<int> free = new List<int>(new int[] { 0, 1, 2, 3 });
        List<int> held = new List<int>();
        for (int i = 0; i < N; i++) Take(free);   // each reset leaves the treehouse: held stays empty, the slot is gone
        try
        {
            if (fix && !TreehouseSlotCore.Consistent(free, held, N)) free = TreehouseSlotCore.Rebuild(held, N);
            Take(free);
            return true;
        }
        catch (ArgumentOutOfRangeException) { return false; }
    }

    static int Main()
    {
        Check(!FifthEnters(false), "mutant (EA): after four resets inside, Get In throws (empty free list)");
        Check(FifthEnters(true), "fixed: the free list is rebuilt and the fifth Sim gets a slot");
        Check(TreehouseSlotCore.Consistent(new List<int> { 2, 0 }, new List<int> { 1, 3 }, N), "EA order kept when consistent (no rebuild)");
        Check(!TreehouseSlotCore.Consistent(new List<int> { 2 }, new List<int> { 1, 3 }, N), "one slot leaked: inconsistent");
        Check(!TreehouseSlotCore.Consistent(new List<int> { 1, 2 }, new List<int> { 1, 3 }, N), "a held slot also free (returned twice): inconsistent");
        Check(!TreehouseSlotCore.Consistent(null, new List<int>(), N), "no list: inconsistent");
        List<int> r = TreehouseSlotCore.Rebuild(new List<int> { 1, 3 }, N);
        Check(r.Count == 2 && r[0] == 0 && r[1] == 2, "rebuild skips held slots, ascending");
        r = TreehouseSlotCore.Rebuild(new List<int> { 1, 1, 9 }, N);
        Check(r.Count == 3 && !r.Contains(1), "rebuild: a slot held twice or out of range is not free / ignored");
        Console.WriteLine("treehouseslot: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
