// Offline self-check of the keep identity (docs/370 sec. 56.5): CloudedCore.SpawnCandidate / BesideKept / KeptHint over a model of
// one keep lot's page-in, for the three kept kinds (rabbit hole, role giver, a generic kept object: a slotted child or an object
// the lot query missed). Bug 1: kept objects read as script spawns (census differs, kept-settle moved them). Bug 2: the kept count
// went negative (row census count < cloud list), the lot never paged in.
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class KeepIdentityTest
{
    static int fails;
    static void Must(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    sealed class Obj { public string Kind; public bool Kept, Ensure; public Obj(string k, bool kept, bool ensure) { Kind = k; Kept = kept; Ensure = ensure; } }

    // the page-in's spawn list (CbSpawns): every object that is no ensure / pond object and no kept object
    static List<Obj> Spawns(List<Obj> lot)
    {
        List<Obj> l = new List<Obj>();
        foreach (Obj o in lot) if (CloudedCore.SpawnCandidate(o.Ensure, o.Kept)) l.Add(o);
        return l;
    }

    static void Lot(string kind)
    {
        // a born keep lot before its page-in: the kept object of this kind, a script spawn (WeatherStone), a mailbox (ensure)
        List<Obj> lot = new List<Obj> { new Obj(kind, true, false), new Obj("WeatherStone", false, false), new Obj("Mailbox", false, true) };
        int kept = 0; foreach (Obj o in lot) if (o.Kept) kept++;
        List<Obj> sp = Spawns(lot);
        Must(sp.Count == 1 && sp[0].Kind == "WeatherStone", kind + ": kept object is no script spawn (bug 1)");
        foreach (Obj o in sp) Must(!o.Kept, kind + ": nothing kept reaches the kept-settle list");
        int n = lot.Count, nk = CloudedCore.BesideKept(n, kept);
        Must(nk == 2, kind + ": objects beside the kept one");
        Must(CloudedCore.KeepBeside(nk, 1, 0, sp.Count, false), kind + ": foreign check passes with the kept object out (exact)");
        Must(!CloudedCore.KeepBeside(n, 1, 0, sp.Count, false), kind + ": the raw count would read it as foreign");
        Must(nk - 1 - 0 - sp.Count == 0, kind + ": no hidden objects invented");
        // the hint counts every object left on the lot, kept included; native subtracts its own identity count
        int hint = CloudedCore.KeptHint(sp.Count, kept, n - 1);
        Must(hint == 2, kind + ": hint = spawns + kept");
        Must(hint - kept == sp.Count, kind + ": native ClHintBeside(hint, kept) = the spawns");
    }

    static void Main()
    {
        Lot("RabbitHole");
        Lot("IRoleGiver");
        Lot("SlottedChild");
        // bug 2: the China diner (role giver kept): row census count 5, cloud list 13 -> old kept 5 - 13 = -8. The identity count is
        // the kept ids live on the lot, never negative and never above the lot's objects.
        int census = 5, cloud = 13;
        Must(census - cloud < 0, "the old formula is negative on this lot");
        for (int objects = 0; objects <= 4; objects++)
            for (int kept = -3; kept <= 6; kept++)
            {
                int b = CloudedCore.BesideKept(objects, kept);
                Must(b >= 0 && b <= objects, "BesideKept in [0, objects] for " + objects + "/" + kept);
                if (kept >= 0 && kept <= objects) Must(b == objects - kept, "BesideKept exact for " + objects + "/" + kept);
            }
        Must(CloudedCore.KeptHint(0, 2, 2) == -1, "no spawn: no hint (the native check passes the kept-only lot itself)");
        Must(CloudedCore.KeptHint(1, 2, 4) == -1, "other objects on the lot: no hint");
        Must(CloudedCore.KeptHint(1, -1, 0) == -1, "a negative kept count never forms a hint");
        Must(CloudedCore.KeptHint(2, 0, 2) == 2, "no keep lot: the old hint (spawns = lot count)");
        Must(CloudedCore.SpawnCandidate(false, false) && !CloudedCore.SpawnCandidate(true, false) && !CloudedCore.SpawnCandidate(false, true), "spawn candidate truth table");
        Console.WriteLine(fails == 0 ? "keepidentity: ok" : "keepidentity: " + fails + " FAIL");
        Environment.Exit(fails == 0 ? 0 : 1);
    }
}
