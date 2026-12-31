using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of EmptyPick2Core (docs/957): which exceptions count as an empty pick per site kind, who the fix acts
// for, and when it takes EA's null path. The exception shapes are also produced for real here, by a copy of
// RandomUtil.GetRandomObjectFromList's empty test (RandomUtil.cs:139) and an empty array index.
static class EmptyPick2Test
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static E Pick<E>(List<E> l) { if (l.Count == 0) throw new ArgumentException("The list is empty."); return l[0]; }

    static bool Shape(int kind, Action a)
    {
        try { a(); return false; }
        catch (Exception e) { return EmptyPick2Core.Matches(kind, e.GetType().Name, e.Message); }
    }

    static int Main()
    {
        Check(Shape(EmptyPick2Core.kEmpty, () => Pick(new List<int>())), "empty list pick: ArgumentException matches kEmpty");
        Check(Shape(EmptyPick2Core.kNullList, () => Pick((List<int>)null)), "null list pick: NullReferenceException matches kNullList");
        Check(Shape(EmptyPick2Core.kNullList, () => Pick(new List<int>())), "kNullList also takes the empty-list throw");
        Check(Shape(EmptyPick2Core.kIndexZero, () => { int[] a = new int[0]; Console.Write(a[0]); }), "[0] on an empty array matches kIndexZero");
        Check(!Shape(EmptyPick2Core.kEmpty, () => Pick((List<int>)null)), "kEmpty: a null reference elsewhere is not an empty pick");
        Check(!Shape(EmptyPick2Core.kEmpty, () => { throw new ArgumentException("bad argument"); }), "kEmpty: another ArgumentException is not");
        Check(!Shape(EmptyPick2Core.kIndexZero, () => Pick(new List<int>())), "kIndexZero: the list throw is not");
        Check(!Shape(EmptyPick2Core.kEmpty, () => { throw new InvalidOperationException(EmptyPick2Core.kEmptyMessage); }), "same text, other type: not");
        Check(!EmptyPick2Core.Matches(7, "ArgumentException", EmptyPick2Core.kEmptyMessage), "unknown kind: never");

        Check(!EmptyPick2Core.Acts(false, true, false), "off: never, even with the household gate on");
        Check(EmptyPick2Core.Acts(true, false, false), "on: an NPC or the actorless convict alarm");
        Check(!EmptyPick2Core.Acts(true, false, true), "on, no household gate: a household Sim is left to EA");
        Check(EmptyPick2Core.Acts(true, true, true), "on with the household gate: a household Sim");

        Check(EmptyPick2Core.Take(true, true, true), "acts, right exception, list empty now: EA's null path");
        Check(!EmptyPick2Core.Take(true, true, false), "list not empty now (the throw came from elsewhere): rethrow");
        Check(!EmptyPick2Core.Take(true, false, true), "other exception: rethrow");
        Check(!EmptyPick2Core.Take(false, true, true), "switch off or gate: rethrow (EA)");

        Console.WriteLine("emptypick2: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
