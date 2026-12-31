using System;
using G = Ts3Fixes.OtherSimsGenieCore;

static class GenieTest
{
    static int bad;
    static void Eq(string got, string want) { if (got != want) { bad++; Console.WriteLine("FAIL want " + want + ": " + got); } }

    static int Main()
    {
        const bool T = true, F = false;
        Eq(G.Keeps(F, T, F, T, F), null);
        Eq(G.Keeps(T, T, F, T, F), "genie:off");
        Eq(G.Keeps(F, F, F, T, F), "genie:unknown");
        Eq(G.Keeps(F, T, T, T, F), "genie:lamp");
        Eq(G.Keeps(F, T, F, F, F), "genie:no home");
        Eq(G.Keeps(F, T, F, T, T), "genie:household");
        return bad;
    }
}
