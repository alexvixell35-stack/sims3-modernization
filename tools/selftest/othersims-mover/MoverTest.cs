using System;
using C = Ts3Fixes.OtherSimsCore;
using M = Ts3Fixes.OtherSimsMoverCore;

static class MoverTest
{
    static int bad;
    static void Eq(object got, object want, string what) { if (!Equals(got, want)) { bad++; Console.WriteLine("FAIL " + what + ": " + got); } }
    static string Ride(bool v, bool g, bool r, bool c) { int t; string w = M.Ride(v, g, r, c, out t); return C.TypeName(t) + ":" + w; }

    static int Main()
    {
        const bool T = true, F = false;
        Eq(Ride(T, F, F, F), "vehicle:in vehicle", "in vehicle");
        Eq(Ride(F, T, F, F), "vehicle:getting into a vehicle", "getting in");
        Eq(Ride(F, F, T, T), "rider:riding", "a rider sits in the horse's slot");
        Eq(Ride(F, F, F, T), "carrier:carried", "carried");
        Eq(Ride(F, F, F, F), "none:", "no ride");
        Eq(M.Unicorn(F, F, F), "no unicorn pool", "no pool");
        Eq(M.Unicorn(T, F, T), "not the pool's first unicorn", "another unicorn");
        Eq(M.Unicorn(T, T, F), "not the body EA would send away", "no body");
        Eq(M.Unicorn(T, T, T), null, "the pool's first unicorn leaves");
        // without a pool nothing leaves, whatever the id and body tests say
        Eq(M.Unicorn(F, T, T), "no unicorn pool", "no pool, first id and body");
        Eq(M.Unicorn(F, T, F), "no unicorn pool", "no pool, first id");
        Eq(M.Unicorn(F, F, T), "no unicorn pool", "no pool, body");
        string[] want = { "tie:unknown", "tie:situation with the household", "tie:running situation", "tie:guest", "tie:call", "tie:queued", "tie:opportunity", "tie:pregnant" };
        for (int i = 0; i < want.Length; i++)
            Eq(M.Tie(i == 0, i == 1, i == 2, i == 3, i == 4, i == 5, i == 6, i == 7), want[i], "tie " + i);
        Eq(M.Tie(F, F, F, F, F, F, F, F), null, "no tie");
        Eq(M.SituationHolds(T, F), F, "own service job"); Eq(M.SituationHolds(F, T), F, "chat"); Eq(M.SituationHolds(F, F), T, "other situation");
        return bad;
    }
}
