using System;
using Ts3Fixes;

static class PickAloneTest
{
    static int sBad;
    static void Is(bool ok, string what) { if (!ok) { sBad++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        const int leave = PickAloneRule.kLeave, fill = PickAloneRule.kFill, refuse = PickAloneRule.kRefuse;
        // order 0..16: what happens for a townsperson and for a Sim of the played household
        int[] town = { leave, fill, fill, fill, fill, fill, fill, fill, fill, fill, fill, leave, refuse, refuse, refuse, refuse, leave };
        int[] played = { leave, fill, fill, fill, fill, refuse, refuse, refuse, refuse, refuse, refuse, refuse, refuse, refuse, refuse, refuse, leave };
        for (int i = 0; i < town.Length; i++)
        {
            Is(PickAloneRule.Act(i, false) == town[i], "townsperson, order " + i);
            Is(PickAloneRule.Act(i, true) == played[i], "played, order " + i);
            Is(PickAloneRule.PicksSim(i) == (i >= 1 && i <= 5), "picks a Sim, order " + i);
        }
        Is(PickAloneRule.SimOk(false, false, false, false, false), "townsperson takes a townsperson");
        Is(!PickAloneRule.SimOk(false, true, false, false, false), "townsperson never takes a played Sim");
        Is(PickAloneRule.SimOk(true, true, false, false, false), "played takes played");
        Is(PickAloneRule.SimOk(true, false, false, false, false), "played takes a townsperson");
        Is(!PickAloneRule.SimOk(true, true, true, false, false), "asleep");
        Is(!PickAloneRule.SimOk(true, true, false, true, false), "busy");
        Is(!PickAloneRule.SimOk(true, true, false, false, true), "at work");
        Console.WriteLine(sBad == 0 ? "pickalone rules: all ok" : "pickalone rules: " + sBad + " failed");
        return sBad == 0 ? 0 : 1;
    }
}
