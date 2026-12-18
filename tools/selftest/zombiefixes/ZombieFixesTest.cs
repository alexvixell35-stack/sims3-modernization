using System;
using Ts3Fixes;

// Offline checks of ZfCore (zombieflagsync / zombieflagsynchh / zombiestereoleak, docs/2097).
static class ZombieFixesTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        foreach (bool on in new bool[] { false, true })
            foreach (bool hh in new bool[] { false, true })
                foreach (bool player in new bool[] { false, true })
                {
                    string a = (on ? "on" : "off") + (hh ? "+hh" : "") + (player ? " player" : " npc");
                    Check(ZfCore.Flag(on, hh, false, false, false, player) == ZfCore.Ea, a + ": a Sim that is not a zombie is left alone");
                    Check(ZfCore.Flag(on, hh, true, true, false, player) == ZfCore.Ea, a + ": a zombie with its buff keeps the flag");
                    Check(ZfCore.Flag(on, hh, true, false, true, player) == ZfCore.Ea, a + ": a zombie buff waiting in TravelBuffs keeps the flag");
                }
        Check(ZfCore.Flag(true, false, true, false, false, false) == ZfCore.Act, "on: an NPC flag with no buff is cleared");
        Check(ZfCore.Flag(false, false, true, false, false, false) == ZfCore.Would, "off: only counted");
        Check(ZfCore.Flag(false, true, true, false, false, false) == ZfCore.Would, "hh alone does not cover NPCs");
        Check(ZfCore.Flag(true, false, true, false, false, true) == ZfCore.Would, "on without hh: a household Sim's save data is not changed");
        Check(ZfCore.Flag(false, true, true, false, false, true) == ZfCore.Act, "hh: a household flag with no buff is cleared");
        foreach (bool on in new bool[] { false, true })
        {
            string a = on ? "on" : "off";
            Check(ZfCore.Stereo(on, false, false, false, false, false) == ZfCore.Ea, a + ": a stereo that existed before the call is never touched");
            Check(ZfCore.Stereo(on, true, true, false, false, false) == ZfCore.Ea, a + ": the placed stereo stays");
            Check(ZfCore.Stereo(on, true, false, true, false, false) == ZfCore.Ea, a + ": a stereo in an inventory stays");
            Check(ZfCore.Stereo(on, true, false, false, true, false) == ZfCore.Ea, a + ": a stereo on a parent stays");
            Check(ZfCore.Stereo(on, true, false, false, false, true) == ZfCore.Ea, a + ": a destroyed stereo is not destroyed again");
        }
        Check(ZfCore.Stereo(true, true, false, false, false, false) == ZfCore.Act, "on: the unplaced new stereo is destroyed");
        Check(ZfCore.Stereo(false, true, false, false, false, false) == ZfCore.Would, "off: only counted");
        Console.WriteLine("zombiefixes: " + (sRun - sFail) + "/" + sRun + " checks passed");
        return sFail == 0 ? 0 : 1;
    }
}
