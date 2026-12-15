using System;
using Ts3Fixes;

// docs/370 sec. 69: offline checks of CloudedRhQueryCore (kCloudedRabbitHoleDeferredQuery rules)
static class RhQueryTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // type key: stable, never 0 (0 = no record), distinct for the usual rabbit-hole names
        Check(CloudedRhQueryCore.TypeHash("Sims3.Gameplay.Objects.RabbitHoles.CityHall") == CloudedRhQueryCore.TypeHash("Sims3.Gameplay.Objects.RabbitHoles.CityHall"), "type key stable");
        Check(CloudedRhQueryCore.TypeHash("Sims3.Gameplay.Objects.RabbitHoles.CityHall") != CloudedRhQueryCore.TypeHash("Sims3.Gameplay.Objects.RabbitHoles.Hospital"), "type keys differ");
        Check(CloudedRhQueryCore.TypeHash("") != 0 && CloudedRhQueryCore.TypeHash(null) != 0, "type key never 0");
        Check(CloudedRhQueryCore.TypeHash("a") == 0xE40C292Cu, "FNV-1a reference value");
        // closest: a strictly closer loaded one wins (no page-in); a closer or tied out record pages in; the closest out one
        Check(CloudedRhQueryCore.PickClosest(4f, new float[] { 9f, 16f }) == -1, "loaded strictly closer: no page-in");
        Check(CloudedRhQueryCore.PickClosest(9f, new float[] { 16f, 4f, 1f }) == 2, "closest out record pages in");
        Check(CloudedRhQueryCore.PickClosest(4f, new float[] { 4f }) == 0, "tie pages in (the caller sees both, as vanilla)");
        Check(CloudedRhQueryCore.PickClosest(float.MaxValue, new float[] { 25f, 25f }) == 0, "nothing loaded: first of equal out records");
        Check(CloudedRhQueryCore.PickClosest(1f, null) == -1 && CloudedRhQueryCore.PickClosest(1f, new float[0]) == -1, "no out records");
        // random: one draw over loaded + out
        Check(CloudedRhQueryCore.PickRandom(2, 3, 1) == 1 && CloudedRhQueryCore.PickRandom(2, 3, 4) == 4, "draw maps to its candidate");
        Check(CloudedRhQueryCore.PickRandom(0, 0, 0) == -1, "no candidates");
        Check(CloudedRhQueryCore.PickRandom(2, 3, 9) == 4 && CloudedRhQueryCore.PickRandom(2, 3, -1) == 0, "draw clamped");
        // exists: a loaded match answers; else one out record; else none
        Check(CloudedRhQueryCore.ExistsPick(1, 5) == -1, "loaded match: no page-in");
        Check(CloudedRhQueryCore.ExistsPick(0, 5) == 0, "nothing loaded: one out record pages in");
        Check(CloudedRhQueryCore.ExistsPick(0, 0) == -1, "nothing anywhere: no page-in");
        // records complete only when every out row has one
        Check(CloudedRhQueryCore.Complete(3, 3) && !CloudedRhQueryCore.Complete(3, 2) && CloudedRhQueryCore.Complete(0, 0), "completeness");
        // classification: unknown sites fail closed
        Check(CloudedRhQueryCore.Classify("No.Such.Site") == CloudedRhQueryCore.kUnknown && CloudedRhQueryCore.Classify(null) == CloudedRhQueryCore.kUnknown, "unknown site = kUnknown");
        CloudedRhQueryCore.Site("A.B", CloudedRhQueryCore.kCount);
        Check(CloudedRhQueryCore.Classify("A.B") == CloudedRhQueryCore.kCount, "registered site");
        // float bits round trip (records keep positions as bits)
        Check(CloudedRhQueryCore.BitsFloat(CloudedRhQueryCore.FloatBits(123.25f)) == 123.25f && CloudedRhQueryCore.FloatBits(100f) == 0x42C80000u, "float bits");
        // sec. 69.4 route stations: a loaded station strictly closer keeps every out one out; a unique closer out one wins;
        // any tie at the minimum with an out record falls back
        Check(CloudedRhQueryCore.StationWin(5f, new float[] { 6f, 9f }) == -1, "station: loaded closer, nothing pages in");
        Check(CloudedRhQueryCore.StationWin(5f, new float[] { 6f, 2f, 3f }) == 1, "station: unique closest out record");
        Check(CloudedRhQueryCore.StationWin(5f, new float[] { 5f }) == -2, "station: tie with a loaded one falls back");
        Check(CloudedRhQueryCore.StationWin(9f, new float[] { 2f, 2f }) == -2, "station: tie between out records falls back");
        Check(CloudedRhQueryCore.StationWin(float.MaxValue, new float[0]) == -1 && CloudedRhQueryCore.StationWin(1f, null) == -1, "station: no out records");
        Check(CloudedRhQueryCore.StationProceeds(true, false, 10f, 10f, 30f, 10f, false), "station: saves enough, boards");
        Check(!CloudedRhQueryCore.StationProceeds(true, false, 20f, 15f, 20f, 10f, false), "station: too far, body returns");
        Check(CloudedRhQueryCore.StationProceeds(true, false, 20f, 15f, 20f, 10f, true), "station: hover-train interaction boards anyway");
        Check(!CloudedRhQueryCore.StationProceeds(true, true, 1f, 1f, 99f, 10f, true) && !CloudedRhQueryCore.StationProceeds(false, false, 1f, 1f, 99f, 10f, true), "station: same station or none, body returns");
        // sec. 69.4 pick order by mark rank; duplicates refuse; one candidate draws nothing
        int[] o = CloudedRhQueryCore.OrderByRank(new int[] { 30, 4, 17 });
        Check(o != null && o.Length == 3 && o[0] == 1 && o[1] == 2 && o[2] == 0, "order by rank");
        Check(CloudedRhQueryCore.OrderByRank(new int[] { 3, 3 }) == null && CloudedRhQueryCore.OrderByRank(null) == null, "duplicate rank refused");
        Check(CloudedRhQueryCore.OrderByRank(new int[0]).Length == 0, "empty order");
        Check(!CloudedRhQueryCore.Draws(1) && !CloudedRhQueryCore.Draws(0) && CloudedRhQueryCore.Draws(2), "draws only for two or more");
        // docs/376 sec. 11.1 kCloudedRhAway: registered away sites and mod walks miss clouded objects; EA sites and unreadable callers page in
        Check(CloudedRhQueryCore.Away(CloudedRhQueryCore.kAway, "Sims3.Gameplay.X.Y"), "away site");
        Check(CloudedRhQueryCore.Away(CloudedRhQueryCore.kUnknown, "NRaas.StoryProgressionSpace.Managers.ManagerSituation.Update"), "mod walk away");
        Check(!CloudedRhQueryCore.Away(CloudedRhQueryCore.kUnknown, "Sims3.Gameplay.Careers.Occupation.Foo"), "unregistered EA site pages in");
        Check(!CloudedRhQueryCore.Away(CloudedRhQueryCore.kUnknown, "?") && !CloudedRhQueryCore.Away(CloudedRhQueryCore.kUnknown, null), "unreadable caller pages in");
        Check(!CloudedRhQueryCore.Away(CloudedRhQueryCore.kAll, "NRaas.X.Y"), "classified site keeps its class");
        Check(!CloudedRhQueryCore.Away(CloudedRhQueryCore.kUnknown, "ScriptCore.X.Y") && !CloudedRhQueryCore.Away(CloudedRhQueryCore.kUnknown, "System.X.Y"), "runtime frames are not mods");
        // rerun-open-1209: exact not-there site (InitAmbientSounds) without kCloudedRhAway, household-on-out keeps the page-in
        const string amb = "Sims3.Gameplay.Abstracts.RabbitHole.InitAmbientSounds";
        Check(CloudedRhQueryCore.ExactNotThere(amb) && !CloudedRhQueryCore.ExactNotThere("Sims3.Gameplay.X.Y") && !CloudedRhQueryCore.ExactNotThere(null), "exact not-there site");
        Check(CloudedRhQueryCore.NotThere(CloudedRhQueryCore.kAway, amb, false, false), "ambient: not there with away off");
        Check(!CloudedRhQueryCore.NotThere(CloudedRhQueryCore.kAway, amb, true, true), "ambient: household on out lot pages in even with away on");
        Check(!CloudedRhQueryCore.NotThere(CloudedRhQueryCore.kUnknown, amb, false, false), "ambient unregistered: pages in");
        Check(!CloudedRhQueryCore.NotThere(CloudedRhQueryCore.kAway, "Sims3.Gameplay.X.Y", false, false), "other away site needs the switch");
        Check(CloudedRhQueryCore.NotThere(CloudedRhQueryCore.kAway, "Sims3.Gameplay.X.Y", true, true), "other away site with switch (hh guard not read)");
        Check(!CloudedRhQueryCore.NotThere(CloudedRhQueryCore.kUnknown, "Sims3.Gameplay.X.Y", true, false), "unregistered EA site pages in");
        Console.WriteLine(sFails == 0 ? "rhquery core: ok" : "rhquery core: " + sFails + " FAIL");
        return sFails == 0 ? 0 : 1;
    }
}
