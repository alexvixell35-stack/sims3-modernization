using System;
using Ts3Fixes;

// Offline checks of Stab1205Core (docs/993): when whackwatchnull ends Watch.Run, when horsejumploop skips the
// continuation, and the errfirstlog line.
static class Stab1205Test
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        Check(Stab1205Core.WwAbsorb(true, true, true), "on, null reference, owner gone: ended");
        Check(!Stab1205Core.WwAbsorb(false, true, true), "off: thrown as before");
        Check(!Stab1205Core.WwAbsorb(true, true, false), "owner still there: another null reference, rethrown");
        Check(!Stab1205Core.WwAbsorb(true, false, true), "another exception: rethrown");

        Check(Stab1205Core.HjSkip(true, false, false, true), "on, never claimed, no route callback, EA would push: continuation skipped");
        Check(!Stab1205Core.HjSkip(false, false, false, true), "off: EA's Cleanup");
        Check(!Stab1205Core.HjSkip(true, true, false, true), "a Jump that jumped keeps EA's Cleanup (the cavaletti chain)");
        Check(!Stab1205Core.HjSkip(true, false, true, true), "a held route callback keeps EA's Cleanup");
        Check(!Stab1205Core.HjSkip(true, false, false, false), "nothing to push: EA's Cleanup");

        string l = Stab1205Core.EfLine(3, "System.Exception", "--- ERROR:  logic type X failed to init. ---", null, null, "Sims3.Gameplay.Actors.Sim");
        Check(l == "errfirst: #3 System.Exception: --- ERROR:  logic type X failed to init. --- [target Sims3.Gameplay.Actors.Sim]", "plain line: " + l);
        l = Stab1205Core.EfLine(1, "A", "outer", "B", "in\r\nner", null);
        Check(l == "errfirst: #1 A: outer <- B: in  ner", "inner exception, line breaks become spaces: " + l);
        Check(Stab1205Core.EfLine(1, null, null, null, null, null) == "errfirst: #1 ?: ", "nulls give a line");
        Check(Stab1205Core.EfLine(1, "A", "o", "B", null, null) == "errfirst: #1 A: o <- B: ", "inner type without a message still prints (#941 review)");
        string big = new string('x', 1000);
        Check(Stab1205Core.EfCut(big).Length == Stab1205Core.kEfMsg, "a message is cut to kEfMsg");
        l = Stab1205Core.EfLine(32, big, big, big, big, big);
        Check(l.Length == Stab1205Core.kEfLine, "a line never passes kEfLine (the log line holds 470)");
        Check(Stab1205Core.kEfLine <= 470, "kEfLine fits DiagLine");
        Console.WriteLine((sFail == 0 ? "OK" : "FAILED") + " stab1205 selftest: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
