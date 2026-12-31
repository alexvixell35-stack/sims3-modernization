using System;
using Ts3Fixes;

// Offline check of the household plan rules (mods/ts3fixes/src/CloudedHouseholdCore.cs, docs/376 §11.8).
static class HouseholdTest
{
    static int fails;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }
    static void Near(float want, float got, string what) { if (Math.Abs(want - got) > 0.05f) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

    static int Main()
    {
        Eq(true, CloudedHouseholdCore.RouteAroundApplies(false, true), "NPC keeps route-around");
        Eq(false, CloudedHouseholdCore.RouteAroundApplies(true, true), "household pages in instead (switch on)");
        Eq(true, CloudedHouseholdCore.RouteAroundApplies(true, false), "switch off: the 12-04 rule as before");

        Eq(true, CloudedHouseholdCore.CarPins(false, false, false), "switch off: every car pins");
        Eq(false, CloudedHouseholdCore.CarPins(true, false, false), "NPC car lifted");
        Eq(true, CloudedHouseholdCore.CarPins(true, true, false), "household car pins");
        Eq(true, CloudedHouseholdCore.CarPins(true, false, true), "reserved car pins");

        Eq(true, CloudedHouseholdCore.CameraNear(100f, 900f, 250f), "eye near");
        Eq(true, CloudedHouseholdCore.CameraNear(900f, 100f, 250f), "target near");
        Eq(false, CloudedHouseholdCore.CameraNear(300f, 300f, 250f), "both far");

        // box 10..20 x 10..20
        Eq(true, CloudedHouseholdCore.SegHitsBox(0, 15, 30, 15, 10, 10, 20, 20, 0), "segment through the lot");
        Eq(true, CloudedHouseholdCore.SegHitsBox(12, 12, 14, 14, 10, 10, 20, 20, 0), "segment inside the lot");
        Eq(false, CloudedHouseholdCore.SegHitsBox(0, 0, 30, 0, 10, 10, 20, 20, 0), "segment beside the lot");
        Eq(false, CloudedHouseholdCore.SegHitsBox(0, 0, 5, 5, 10, 10, 20, 20, 0), "segment ends before the lot");
        Eq(true, CloudedHouseholdCore.SegHitsBox(0, 9.5f, 30, 9.5f, 10, 10, 20, 20, 1), "pad catches a graze");
        Eq(true, CloudedHouseholdCore.SegHitsBox(15, 0, 15, 30, 10, 10, 20, 20, 0), "vertical segment");
        Eq(false, CloudedHouseholdCore.SegHitsBox(25, 0, 25, 30, 10, 10, 20, 20, 0), "vertical segment beside");
        Eq(true, CloudedHouseholdCore.SegHitsBox(0, 0, 30, 30, 10, 10, 20, 20, 0), "diagonal through");
        Eq(false, CloudedHouseholdCore.SegHitsBox(25, 15, 30, 15, 10, 10, 20, 20, 0), "segment leaving away from the lot");
        Eq(false, CloudedHouseholdCore.SegHitsBox(0, 25, 30, 25, 10, 10, 20, 20, 0), "segment above the lot");
        Eq(false, CloudedHouseholdCore.SegHitsBox(0, 15, 5, 15, 10, 10, 20, 20, 0), "segment left of the lot, ends short (x-min side only)");
        Eq(true, CloudedHouseholdCore.SegHitsBox(0, 15, 10, 15, 10, 10, 20, 20, 0), "ending on the edge counts (household safe)");
        Eq(true, CloudedHouseholdCore.SegHitsBox(20, 15, 30, 15, 10, 10, 20, 20, 0), "starting on the edge counts");
        Eq(true, CloudedHouseholdCore.SegHitsBox(0, 10, 30, 10, 10, 10, 20, 20, 0), "running along the edge counts");
        Eq(false, CloudedHouseholdCore.CameraNear(250f, 900f, 250f), "eye exactly at farM: far");
        Eq(false, CloudedHouseholdCore.CameraNear(900f, 250f, 250f), "target exactly at farM: far");

        // NpcCarDrop(player, homeClouded, odd, unseen, onActiveLot, nearSelected)
        Eq(true, CloudedHouseholdCore.NpcCarDrop(false, true, false, true, false, false), "unseen NPC, clouded home: car goes");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(true, true, false, true, false, false), "household / unknown scope: never");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(false, false, false, true, false, false), "home live: stays");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(false, true, true, true, false, false), "carried / carrying: stays");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(false, true, false, false, false, false), "seen: stays");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(false, true, false, true, true, false), "on the active lot: stays");
        Eq(false, CloudedHouseholdCore.NpcCarDrop(false, true, false, true, false, true), "near the selected Sim: stays");

        // RoutePlan(simRouting, simSegs, inVehicle, vehRouting, vehSegs) (hhplan-1209)
        const int RS = CloudedHouseholdCore.kReadSim, RV = CloudedHouseholdCore.kReadVehicle, B = CloudedHouseholdCore.kBlind;
        Eq(true, RS != 0 && RV != 0 && B != 0 && (RS & RV) == 0 && (RS & B) == 0 && (RV & B) == 0, "route plan flags are distinct bits");
        Eq(0, CloudedHouseholdCore.RoutePlan(false, 0, false, false, 0), "standing on foot: nothing to read");
        Eq(RS, CloudedHouseholdCore.RoutePlan(true, 3, false, false, 0), "walking (or bike): own route");
        Eq(B, CloudedHouseholdCore.RoutePlan(true, 0, false, false, 0), "walking, route unreadable: blind");
        Eq(RV, CloudedHouseholdCore.RoutePlan(false, 0, true, true, 5), "seated in a driving car / taxi / carpool: the vehicle route");
        Eq(B, CloudedHouseholdCore.RoutePlan(false, 0, true, true, 0), "vehicle routing, route unreadable: blind");
        Eq(RS, CloudedHouseholdCore.RoutePlan(true, 1, true, false, 0, false), "own car / taxi: the Sim's route carries the drive");
        Eq(RS | B, CloudedHouseholdCore.RoutePlan(true, 1, true, false, 0, true), "driven carpool standing: still blind");
        Eq(B, CloudedHouseholdCore.RoutePlan(true, 0, true, false, 0, false), "own car, no readable route: blind");
        Eq(B, CloudedHouseholdCore.RoutePlan(false, 0, true, false, 0), "in a vehicle that is not routing: blind, never skipped");
        Eq(B, CloudedHouseholdCore.RoutePlan(false, 0, true, false, 4), "vehicle not routing but a stale route: blind");
        Eq(RS | RV, CloudedHouseholdCore.RoutePlan(true, 2, true, true, 2), "both route: both read");
        Eq(RS | B, CloudedHouseholdCore.RoutePlan(true, 2, true, false, 0), "own route + idle vehicle: own route and blind");

        Eq(0f, CloudedHouseholdCore.BoxDist(15, 15, 10, 10, 20, 20), "inside the box");
        Eq(5f, CloudedHouseholdCore.BoxDist(25, 15, 10, 10, 20, 20), "right of the box");
        Eq(5f, CloudedHouseholdCore.BoxDist(5, 15, 10, 10, 20, 20), "left of the box");
        Eq(5f, CloudedHouseholdCore.BoxDist(15, 25, 10, 10, 20, 20), "above the box");
        Eq(5f, CloudedHouseholdCore.BoxDist(15, 5, 10, 10, 20, 20), "below the box");
        Eq(5f, CloudedHouseholdCore.BoxDist(23, 24, 10, 10, 20, 20), "corner 3-4-5");

        // RouteGoal: box 100..140 x 100..140, Sim at (120, -200): goals are north of the box, the straight ones cross it
        float gx, gz;
        Eq(true, CloudedHouseholdCore.RouteGoal(0, 121, 120, 100, 100, 140, 140, out gx, out gz), "Sim 1 m off the centre: a route goal");
        Eq(false, CloudedHouseholdCore.RouteGoal(-1, 120, -200, 100, 100, 140, 140, out gx, out gz), "goal -1");
        Eq(false, CloudedHouseholdCore.RouteGoal(CloudedHouseholdCore.kRouteGoals, 120, -200, 100, 100, 140, 140, out gx, out gz), "goal past the last");
        Eq(false, CloudedHouseholdCore.RouteGoal(0, 120, 120, 100, 100, 140, 140, out gx, out gz), "Sim at the centre: no direction");
        Eq(true, CloudedHouseholdCore.RouteGoal(8, 120, -200, 100, 100, 140, 140, out gx, out gz), "goal 8 is the last");
        Eq(false, CloudedHouseholdCore.RouteGoal(9, 120, -200, 100, 100, 140, 140, out gx, out gz), "goal 9: none");
        float half = (float)Math.Sqrt(40 * 40 * 2) / 2f;
        Eq(true, CloudedHouseholdCore.RouteGoal(0, 120, -200, 100, 100, 140, 140, out gx, out gz), "goal 0");
        Near(120f, gx, "goal 0 straight on: x"); Near(120f + half + 15f, gz, "goal 0: 15 m past the half diagonal");
        CloudedHouseholdCore.RouteGoal(3, 120, -200, 100, 100, 140, 140, out gx, out gz); Near(120f + half + 35f, gz, "goal 3: 35 m");
        CloudedHouseholdCore.RouteGoal(6, 120, -200, 100, 100, 140, 140, out gx, out gz); Near(120f + half + 60f, gz, "goal 6: 60 m");
        CloudedHouseholdCore.RouteGoal(1, 120, -200, 100, 100, 140, 140, out gx, out gz);
        Eq(true, gx < 120f, "goal 1 turned +15 degrees (counter-clockwise from +z: x shrinks)");
        Near(half + 15f, (float)Math.Sqrt((gx - 120) * (gx - 120) + (gz - 120) * (gz - 120)), "goal 1 radius");
        CloudedHouseholdCore.RouteGoal(2, 120, -200, 100, 100, 140, 140, out gx, out gz);
        Eq(true, gx > 120f, "goal 2 turned -15 degrees");
        int crossing = 0;
        for (int k = 0; k < CloudedHouseholdCore.kRouteGoals; k++)
        {
            Eq(true, CloudedHouseholdCore.RouteGoal(k, 120, -200, 100, 100, 140, 140, out gx, out gz), "goal " + k);
            Eq(true, CloudedHouseholdCore.BoxDist(gx, gz, 100, 100, 140, 140) > 0f, "goal " + k + " is off the lot");
            if (CloudedHouseholdCore.SegHitsBox(120, -200, gx, gz, 100, 100, 140, 140, 0f)) crossing++;
        }
        Eq(true, crossing >= 3, "the straight goals cross the lot (" + crossing + ")");

        // CamPlace: eye nearM from the box toward the Sim, target gapM further on
        float ex, ez, tx, tz;
        Eq(false, CloudedHouseholdCore.CamPlace(120, 120, 100, 100, 140, 140, 200, 60, out ex, out ez, out tx, out tz), "Sim at the centre: no place");
        Eq(true, CloudedHouseholdCore.CamPlace(121, 120, 100, 100, 140, 140, 200, 60, out ex, out ez, out tx, out tz), "Sim 1 m off the centre: a direction");
        Eq(true, CloudedHouseholdCore.CamPlace(120, -400,100, 100, 140, 140, 200, 60, out ex, out ez, out tx, out tz), "camera place");
        Near(200f, CloudedHouseholdCore.BoxDist(ex, ez, 100, 100, 140, 140), "eye 200 m from the lot");
        Near(260f, CloudedHouseholdCore.BoxDist(tx, tz, 100, 100, 140, 140), "target 260 m from the lot");
        Eq(true, ez < 100f && tz < ez, "eye toward the Sim, target further toward it");
        Eq(true, CloudedHouseholdCore.CameraNear(CloudedHouseholdCore.BoxDist(ex, ez, 100, 100, 140, 140), float.MaxValue, 250f), "eye rule pages the lot");
        Eq(false, CloudedHouseholdCore.CameraNear(float.MaxValue, CloudedHouseholdCore.BoxDist(tx, tz, 100, 100, 140, 140), 250f), "target rule alone does not");
        CloudedHouseholdCore.CamPlace(400, 520, 100, 100, 140, 140, 200, 60, out ex, out ez, out tx, out tz);
        Near(200f, CloudedHouseholdCore.BoxDist(ex, ez, 100, 100, 140, 140), "diagonal: eye 200 m from the corner");

        Console.WriteLine(fails == 0 ? "cloudedhousehold rules ok" : fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
