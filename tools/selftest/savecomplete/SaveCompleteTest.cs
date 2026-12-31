using System;
using Ts3Fixes;

static class SaveCompleteTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const long t = 1000000000L;
        Check(SaveAllCore.After("recloud: recloud out lot=0x0908001D21C2C960 objects=40 census=0x1 same=1", t, t) == 0, "re-clouded answer");
        Check(SaveAllCore.After("recloud: FAIL drop recloud out lot=0x0908001D21C2C960 objects=40", t, t) == 1, "a failed drop is not re-clouded");
        Check(SaveAllCore.After("recloud: recloud refused lot=0x09 : near the selected Sim", t, t) == 1, "refused stays in");
        Check(SaveAllCore.After("recloud: REFUSED a save is in progress", t, t) == 1, "refused by save stays in");
        Check(SaveAllCore.After("recloud: recloud refused lot=0x09: desim in flight (retry)", t, t + 1000000) == 2, "desim in flight: retry");
        Check(SaveAllCore.After("recloud: recloud refused lot=0x09: desim in flight (retry)", t, t + SaveAllCore.kRetryUs) == 1, "retry ends after 60 s");
        Check(SaveAllCore.After(null, t, t) == 1, "no answer: stays in");
        Check(SaveAllCore.Line(3, 12.34, "56.7", "game:0", 0, 2, 1) == "clouded-savecomplete: lots=3 pagein-ms=12.3 recloud-ms=56.7 save=game:0 left=0 reclouded=2 refused=1", "log line keys");
        Console.WriteLine(sFails == 0 ? "savecomplete selftest: PASS" : "savecomplete selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
