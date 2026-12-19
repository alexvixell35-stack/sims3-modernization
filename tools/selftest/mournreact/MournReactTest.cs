using System;
using Ts3Fixes;

// Offline checks of MournReactCore (mods/ts3fixes/src/MournReactCore.cs, docs/2173). EA's instance-vs-definition test as the mutant.
static class MournReactTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    sealed class Def { }
    sealed class Inst { public Def Definition; }

    static int Main()
    {
        Def mourn = new Def();
        Def other = new Def();
        Inst mourning = new Inst { Definition = mourn };
        Inst chatting = new Inst { Definition = other };
        // mutant: EA compares the instance with the definition and never skips, even while the Sim mourns
        Check(!MournReactCore.EaSkip(mourning, mourn), "mutant: EA does not skip a mourning Sim");
        Check(!MournReactCore.EaSkip(null, mourn), "mutant: no interaction, no skip");
        // fixed: the definition of the current interaction decides
        Check(MournReactCore.Skip(true, mourning.Definition == mourn), "mourning Sim: skipped");
        Check(!MournReactCore.Skip(true, chatting.Definition == mourn), "other interaction: EA's reaction runs");
        Check(!MournReactCore.Skip(true, false), "no interaction: EA's reaction runs");
        Check(!MournReactCore.Skip(false, true), "switch off: EA's reaction runs");
        Console.WriteLine("mournreact: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
