using System;
using Ts3Fixes;

// Offline checks of ImaginaryFriendFix1215Core (mods/ts3fixes/src/ImaginaryFriendFix1215Core.cs, docs/2057).
static class ImfFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    // EA: mDoll.GetLocalizedName() with mDoll null
    static string Ea(string doll) { return doll.ToUpper(); }

    static int Main()
    {
        bool threw = false;
        try { Ea(null); } catch (NullReferenceException) { threw = true; }
        Check(threw, "mutant (EA): null doll throws NullReferenceException");
        Check(ImaginaryFriendFix1215Core.Name(true, "Bunny") == "Bunny", "known doll: its name");
        Check(ImaginaryFriendFix1215Core.Name(false, null) == "", "no doll: empty, no throw");
        Check(ImaginaryFriendFix1215Core.Name(true, null) == "", "doll without a name: empty");
        Console.WriteLine("imffix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
