using System;
using V = Ts3Fixes.OtherSimsVehicleCore;
using O = Ts3Fixes.OtherSimsVehicleCore.Occupant;
using R = Ts3Fixes.OtherSimsVehicleCore.Record;
static class VehicleTest
{
    static int bad;
    static O S(int role) { return S(role, V.kOtherSim); }
    static O S(int role, int scope) { O o = new O(); o.Role = role; o.Scope = scope; return o; }
    static O Seen(int role) { O o = S(role); o.Seen = true; return o; }
    static O[] A(params O[] a) { return a; }
    static void Ok(string name, bool ok) { if (!ok) { bad++; Console.WriteLine("FAIL " + name); } }
    static void Is(string name, int want, string why, int kind, O[] sims, bool routing, R rec, double now, bool safe, bool police)
    {
        string w; int got = V.Plan(kind, sims, routing, safe, police, rec, now, 10, 5, 60, out w);
        if (got != want || w != why) { bad++; Console.WriteLine("FAIL " + name + ": " + got + " " + w); }
    }
    static void Is(string name, int want, string why, int kind, O[] sims, bool routing, R rec, double now) { Is(name, want, why, kind, sims, routing, rec, now, true, false); }
    // a new record first seen at 0, asked at minute 10
    static void Now(string name, int want, string why, int kind, O[] sims, bool routing) { R r = new R(); r.FirstSeen = 0; Is(name, want, why, kind, sims, routing, r, 10); }
    static int Main()
    {
        O[] two = A(S(V.kDriver), S(V.kPassenger)), one = A(S(V.kDriver));
        int[] moving = { V.kOwnCar, V.kCar };
        foreach (int k in moving)
        {
            R r = new R();
            Is("first round", V.kWait, "driving", k, two, true, r, 100);
            Is("9 min", V.kWait, "driving", k, two, true, r, 109);
            Is("10 min", V.kKill, null, k, two, true, r, 110);
            Is("asked again before the act", V.kKill, null, k, two, true, r, 110);
            V.Killed(r, 110);
            Is("waiting", V.kWait, "route ending", k, two, true, r, 114);
            Is("wait ran out", V.kHold, "route end did not come", k, two, true, r, 115);
            Is("never a second kill", V.kHold, "route end did not come", k, two, true, r, 999);
            Is("route gone late", V.kGetOut, null, k, two, false, r, 999);
        }
        Now("standing acts at once", V.kGetOut, null, V.kOwnCar, two, false);

        // boarding during the wait: the next pass sees it
        R b = new R(); b.FirstSeen = 0; V.Killed(b, 10);
        Is("boarded household", V.kHold, "vehicle with the household", V.kCar, A(S(V.kDriver), S(V.kPassenger, V.kHouseholdSim)), false, b, 12);
        Is("boarded seen", V.kHold, "vehicle seen", V.kCar, A(S(V.kDriver), Seen(V.kPassenger)), false, b, 12);
        Is("boarded other: out too", V.kGetOut, null, V.kCar, two, false, b, 12);
        Is("boarded a self-releasing car", V.kHold, "may release at the first get-out", V.kCar, two, false, b, 12, false, false);
        Is("boarded with a new route", V.kWait, "route ending", V.kCar, two, true, b, 12);

        Now("household in it", V.kHold, "vehicle with the household", V.kCar, A(S(V.kDriver, V.kHouseholdSim)), true);
        Now("selected in it", V.kHold, "vehicle with the household", V.kCar, A(S(V.kDriver, V.kSelectedSim)), true);
        Now("unknown scope", V.kHold, "vehicle with the household", V.kCar, A(S(V.kDriver, V.kUnknownScope)), true);
        Now("scope never set", V.kHold, "vehicle with the household", V.kCar, new O[1], true);
        Now("household owner outside", V.kHold, "vehicle with the household", V.kOwnCar, A(S(V.kDriver), S(V.kNotInCar, V.kHouseholdSim)), false);
        Now("nobody in it", V.kDone, null, V.kOwnCar, A(S(V.kNotInCar, V.kHouseholdSim)), false);
        Now("seen", V.kHold, "vehicle seen", V.kCar, A(S(V.kDriver), Seen(V.kPassenger)), true);
        Now("boat", V.kHold, "boat place test not read", V.kBoat, one, false);
        Now("other kind", V.kHold, "kind not read", V.kOther, one, false);
        Now("kind out of range", V.kHold, "kind not read", 99, one, false);
        Now("kind below range", V.kHold, "kind not read", -1, one, false);

        Now("only the pool driver, moving", V.kHold, "only the pool driver in it", V.kCar, A(S(V.kPoolDriver)), true);
        Now("only the pool driver, standing", V.kHold, "only the pool driver in it", V.kCar, A(S(V.kPoolDriver)), false);
        Now("taxi with passenger", V.kKill, null, V.kCar, A(S(V.kPoolDriver), S(V.kPassenger)), true);

        R n = new R(); n.FirstSeen = 0;
        Is("no-driver car, one inside", V.kGetOut, null, V.kCar, one, false, n, 10, false, false);
        Is("no-driver car, two inside", V.kHold, "may release at the first get-out", V.kCar, two, false, n, 10, false, false);
        Is("no-driver car, one in and one outside", V.kGetOut, null, V.kCar, A(S(V.kDriver), S(V.kNotInCar)), false, n, 10, false, false);

        int[] single = { V.kBike, V.kMotorcycle, V.kBroom, V.kHoverTrain };
        foreach (int k in single) { Now("moving " + k, V.kKill, null, k, one, true); Now("standing " + k, V.kGetOut, null, k, one, false); }
        Now("two on a bike", V.kHold, "may release at the first get-out", V.kBike, two, false);
        Now("two on a motorcycle", V.kHold, "may release at the first get-out", V.kMotorcycle, two, false);
        Now("two on a hover train", V.kHold, "may release at the first get-out", V.kHoverTrain, two, false);
        Now("two on a broom", V.kGetOut, null, V.kBroom, two, false);

        O[] cops = A(S(V.kOfficer), S(V.kTeen));
        R p = new R();
        Is("police skips the grace", V.kKill, null, V.kPolice, cops, true, p, 50, true, true);
        V.Killed(p, 50);
        Is("police waits", V.kWait, "route ending", V.kPolice, cops, true, p, 51, true, true);
        Is("police rule asked again", V.kHold, "police rule does not ask", V.kPolice, cops, false, p, 52, true, false);
        Is("police gets out", V.kGetOut, null, V.kPolice, cops, false, p, 52, true, true);
        Is("household teen outside", V.kHold, "vehicle with the household", V.kPolice, A(S(V.kOfficer), S(V.kNotInCar, V.kHouseholdSim)), true, new R(), 50, true, true);

        int[] order = V.Order(A(S(V.kDriver), S(V.kPoolDriver), S(V.kPassenger), S(V.kNotInCar), S(V.kPassenger)));
        Ok("passengers first, never the pool driver", string.Join(",", Array.ConvertAll(order, i => i.ToString())) == "2,4,0");
        order = V.Order(cops);
        Ok("teen before officer", order.Length == 2 && order[0] == 1 && order[1] == 0);

        Ok("out", V.Out(true, true, true, true));
        Ok("parented", !V.Out(false, true, true, true));
        Ok("routing parent", !V.Out(true, false, true, true));
        Ok("posture", !V.Out(true, true, false, true));
        Ok("invalid sim", !V.Out(true, true, true, false));

        string w; R f = new R(); f.FirstSeen = 0;
        Ok("own car parks", V.After(V.kOwnCar, true, f, 20, out w) == V.kPark && w == null);
        Ok("police exits", V.After(V.kPolice, true, f, 20, out w) == V.kExit);
        Ok("other car done", V.After(V.kCar, true, f, 20, out w) == V.kDone && f.FailedAt == -1);
        Ok("police failure: no exit", V.After(V.kPolice, false, f, 20, out w) == V.kHold && w == "get-out failed");
        Ok("own car failure: no park", V.After(V.kOwnCar, false, f, 20, out w) == V.kHold);
        Is("just failed", V.kHold, "get-out failed, tried again later", V.kCar, one, false, f, 20);
        Is("59 after a failure", V.kHold, "get-out failed, tried again later", V.kCar, one, false, f, 79);
        Is("60 after a failure", V.kGetOut, null, V.kCar, one, false, f, 80);
        R z = new R(); V.After(V.kCar, false, z, 0, out w);
        Is("failed at minute 0", V.kHold, "get-out failed, tried again later", V.kCar, one, false, z, 1);

        R l = new R();
        Ok("first line", V.Line(l, V.kHold, "a"));
        Ok("one line", !V.Line(l, V.kHold, "a"));
        Ok("new reason", V.Line(l, V.kHold, "b"));
        Ok("a wait writes nothing", !V.Line(l, V.kWait, "c"));
        return bad == 0 ? 0 : 1;
    }
}
