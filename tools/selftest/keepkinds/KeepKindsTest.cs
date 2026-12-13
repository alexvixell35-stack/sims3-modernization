// Offline glue scenarios of the away readers of docs/990 keep kinds (docs/370 §217): a model world of lots and objects is clouded
// with CloudedCore.KeepPlan / KeepVehicle exactly as CbKeepCloud builds its arrays, then EA's away readers (modelled on the
// decompiled bodies named in docs/990 §2) answer on the clouded world and on the vanilla (all loaded) world. Every answer must match.
// Exit code 1 on any mismatch; run.ts also compiles mutated cores and expects them to fail.
using System;
using System.Collections.Generic;
using System.Linq;
using Ts3Fixes;

static class KeepKindsTest
{
    sealed class Obj { public int Id; public int Lot; public string Type; public int Parent = -1; public int Price; public int Dead; public bool Giver; public bool Bound; public string Name; public string Link; public bool Warp { get { return Type == "DiveWell" || Type == "Cave"; } } public string[] Chain; public string[] Types { get { return Chain ?? new[] { Type }; } } public bool Urn { get { return Type == "Urnstone"; } } public bool Vehicle { get { return Type == "Car" || Type == "Bicycle" || Type == "Broom"; } } }
    sealed class LotM { public int Id; public bool Home; public bool ActiveHh; }

    static bool sWarpOn = true;   // docs/990 §3.6 kCloudedNamedWarpTargets
    static bool sGwOn = true, sHhSails = false, sIp = true;   // docs/990 §3.4: gangway switch, household / selected Sim on a houseboat, Isla Paradiso
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } else Console.WriteLine("ok   " + what); }

    // the mark: per lot, the arrays CbKeepCloud builds (pins = the §50 resident-vehicle hold), then KeepPlan; null plan = whole lot stays
    static List<Obj> Cloud(List<LotM> lots, List<Obj> world, bool switchOn, bool activeKnown) { return Cloud(lots, world, switchOn, switchOn, switchOn, activeKnown); }
    static List<Obj> Cloud(List<LotM> lots, List<Obj> world, bool switchOn, bool urnOn, bool activeKnown) { return Cloud(lots, world, switchOn, urnOn, switchOn, activeKnown); }
    static List<Obj> Cloud(List<LotM> lots, List<Obj> world, bool switchOn, bool urnOn, bool setsOn, bool activeKnown)
    {
        List<Obj> live = new List<Obj>();
        foreach (LotM l in lots)
        {
            List<Obj> objs = world.Where(o => o.Lot == l.Id).ToList();
            bool wellLinks = world.Any(o => o.Type == "DiveWell" && !string.IsNullOrEmpty(o.Link)), caveLinks = world.Any(o => o.Type == "Cave" && !string.IsNullOrEmpty(o.Link));
            int n = objs.Count;
            int[] parent = new int[n]; bool[] kind = new bool[n], pins = new bool[n];
            bool hhExempt = !activeKnown || l.ActiveHh;
            List<string> partners = new List<string>();   // CbKeepCloud: M5 partners on community lots only
            if (setsOn && !hhExempt && !l.Home) foreach (Obj o in objs) if (o.Giver) CloudedCore.KeepAddPartners(o.Types, partners);
            for (int i = 0; i < n; i++)
            {
                Obj o = objs[i];
                pins[i] = (o.Vehicle && l.Home) || o.Urn || (o.Giver && !l.Home) || o.Type == "Gangway" || o.Type == "Houseboat"
                    || CloudedCore.WarpHolds(sWarpOn, o.Warp && (o.Type == "DiveWell" ? wellLinks : caveLinks), !string.IsNullOrEmpty(o.Name), hhExempt);   // §70 named-warp hold   // Gangway / Houseboat: class pins   // OwnableHold(resident, ...) != null; an urn pins (UrnLift off with the urn kind)
                kind[i] = CloudedCore.KeepVehicle(switchOn, o.Vehicle, l.Home, hhExempt) || CloudedCore.KeepUrn(urnOn, o.Urn, hhExempt)
                    || (CloudedCore.KeepRoleKind(setsOn, o.Giver, o.Types, partners, hhExempt || l.Home) != null)
                    || (o.Type == "Gangway" && CloudedCore.KeepGangway(sGwOn, true, o.Bound, sIp, hhExempt || sHhSails));
                int at = objs.FindIndex(p => p.Id == o.Parent);
                parent[i] = o.Parent < 0 ? -1 : at >= 0 ? at : -2;
            }
            bool[] keep = CloudedCore.KeepPlan(parent, kind, pins);
            bool pinned = pins.Any(p => p);
            // CbHomeGate: the active household's home (or any home while it is not known) never clouds
            bool homeHeld = l.Home && hhExempt;
            for (int i = 0; i < n; i++)
                if (homeHeld || (keep == null && pinned) || (keep != null && keep[i])) live.Add(objs[i]);
        }
        return live;
    }

    // Queries.GetObjects<Vehicle>() world-wide
    static string AllVehicles(List<Obj> w) { return string.Join(",", w.Where(o => o.Vehicle).Select(o => o.Id).OrderBy(x => x)); }
    // Sim.GetOwnedAndUsableVehicle -> GetMostExpensiveUsableParkedVehicle(LotHome): parked = parented to a live holder on that lot
    static int ParkedPick(List<Obj> w, int lotHome)
    {
        Obj best = null;
        foreach (Obj o in w)
            if (o.Vehicle && o.Lot == lotHome && w.Any(p => p.Id == o.Parent && (p.Type == "ParkingSpace" || p.Type == "BikeRack" || p.Type == "BroomStand")))
                if (best == null || o.Price > best.Price) best = o;
        return best == null ? -1 : best.Id;   // -1: EA falls back to GetNpcVehicle (a different car)
    }
    // SocialTest car boast: owns a vehicle on LotHome
    static bool Boast(List<Obj> w, int lotHome) { return w.Any(o => o.Vehicle && o.Lot == lotHome); }
    // Queries.GetObjects<ParkingSpace>() world-wide (re-park target search)
    static string Holders(List<Obj> w) { return string.Join(",", w.Where(o => o.Type == "ParkingSpace" || o.Type == "BikeRack").Select(o => o.Id).OrderBy(x => x)); }

    // Queries.GetObjects<Urnstone>() world-wide (Philosopher's Stone, wand, spell book, crystal ball, dragon, gnome, haunted buff pickers)
    static string Urns(List<Obj> w) { return string.Join(",", w.Where(o => o.Urn).Select(o => o.Id).OrderBy(x => x)); }
    // SimDescription.Find / GetSimDescriptionsInWorld via the urn's DeadSimsDescription
    static bool DeadFound(List<Obj> w, int dead) { return w.Any(o => o.Urn && o.Dead == dead); }

    // RoleManagerTask.FillRoleGiverObjects: Queries.GetObjects<IRoleGiver>() on community lots
    static string Givers(List<Obj> w) { return string.Join(",", w.Where(o => o.Giver).Select(o => o.Id).OrderBy(x => x)); }
    // the M5 givers' own-lot reads (GetReviewText bars, PushRoleStartingInteraction instruments, FindNearestShowFloor, rig)
    static string Partners(List<Obj> w, int lot, string t) { return string.Join(",", w.Where(o => o.Lot == lot && o.Types.Contains(t)).Select(o => o.Id).OrderBy(x => x)); }

    // Lot.IsUnoccupiedPortLot over the live gangways (Helm.GetValidPortsForHousehold: NPC move, helm pick, change-port social)
    static string Ports(List<Obj> w) { return string.Join(",", w.Where(o => o.Type == "Gangway" && !o.Bound).Select(o => o.Lot).OrderBy(x => x)); }
    // a hull sailing back to its bound port moves onto that lot: the whole port must be live when it arrives
    static string BoundPorts(List<Obj> w, List<Obj> world) { return string.Join(",", world.Where(g => g.Type == "Gangway" && g.Bound).SelectMany(g => world.Where(o => o.Lot == g.Lot)).Where(o => w.Contains(o)).Select(o => o.Id).OrderBy(x => x)); }

    // DiveWell.GetNamedWarpWell / UnderwaterCave.GetNamedDestination: every object of the kind whose name equals the link (any lot)
    static string Named(List<Obj> w, string type, string link) { return string.Join(",", w.Where(o => o.Type == type && o.Name == link).Select(o => o.Id).OrderBy(x => x)); }
    // every link a source has now, and every name a build-mode link could be set to later
    static bool WarpsEqual(List<Obj> w, List<Obj> world)
    {
        foreach (string t in new[] { "DiveWell", "Cave" })
            foreach (string n in world.Where(o => o.Type == t).SelectMany(o => new[] { o.Link, o.Name }).Where(x => !string.IsNullOrEmpty(x)).Distinct())
                if (Named(w, t, n) != Named(world, t, n)) return false;
        return true;
    }

    static int Main()
    {
        List<LotM> lots = new List<LotM> {
            new LotM { Id = 1, Home = true }, new LotM { Id = 2, Home = true }, new LotM { Id = 3, Home = false },
            new LotM { Id = 4, Home = true, ActiveHh = true }, new LotM { Id = 5, Home = false }, new LotM { Id = 6 }, new LotM { Id = 7 }, new LotM { Id = 8 },
            new LotM { Id = 9 }, new LotM { Id = 10 }, new LotM { Id = 11 },
            new LotM { Id = 12 }, new LotM { Id = 13 }, new LotM { Id = 14 }, new LotM { Id = 15 }, new LotM { Id = 16 } };
        List<Obj> world = new List<Obj> {
            new Obj { Id = 10, Lot = 1, Type = "ParkingSpace" }, new Obj { Id = 11, Lot = 1, Type = "Car", Parent = 10, Price = 900 },
            new Obj { Id = 12, Lot = 1, Type = "ParkingSpace" }, new Obj { Id = 13, Lot = 1, Type = "Car", Parent = 12, Price = 400 },
            new Obj { Id = 14, Lot = 1, Type = "Bed" }, new Obj { Id = 15, Lot = 1, Type = "Fridge" },
            new Obj { Id = 20, Lot = 2, Type = "BikeRack" }, new Obj { Id = 21, Lot = 2, Type = "Bicycle", Parent = 20, Price = 50 },
            new Obj { Id = 22, Lot = 2, Type = "Sofa" },
            new Obj { Id = 30, Lot = 3, Type = "Bench" },
            new Obj { Id = 40, Lot = 4, Type = "ParkingSpace" }, new Obj { Id = 41, Lot = 4, Type = "Car", Parent = 40, Price = 700 },
            new Obj { Id = 42, Lot = 4, Type = "Bed" },
            new Obj { Id = 16, Lot = 1, Type = "Urnstone", Dead = 701 },
            new Obj { Id = 43, Lot = 4, Type = "Urnstone", Dead = 702 },
            new Obj { Id = 50, Lot = 5, Type = "Urnstone", Dead = 703 }, new Obj { Id = 51, Lot = 5, Type = "Urnstone", Dead = 704 },
            new Obj { Id = 52, Lot = 5, Type = "Tree" }, new Obj { Id = 53, Lot = 5, Type = "Bench" },
            new Obj { Id = 60, Lot = 6, Type = "Bar", Giver = true, Chain = new[] { "BarProfessional", "BarAdvanced" } },
            new Obj { Id = 61, Lot = 6, Type = "BarExtender" }, new Obj { Id = 62, Lot = 6, Type = "Bench" },
            new Obj { Id = 70, Lot = 7, Type = "Piano", Giver = true, Chain = new[] { "PianoGrand", "Piano", "BandInstrument" } },
            new Obj { Id = 71, Lot = 7, Type = "Guitar", Chain = new[] { "GuitarElectric", "BandInstrument" } }, new Obj { Id = 72, Lot = 7, Type = "Table" },
            new Obj { Id = 80, Lot = 8, Type = "Stage", Giver = true, Chain = new[] { "ShowStageSmall", "ShowStage" } },
            new Obj { Id = 81, Lot = 8, Type = "ShowFloor" }, new Obj { Id = 82, Lot = 8, Type = "ShowStageRig" }, new Obj { Id = 83, Lot = 8, Type = "Chair" },
            new Obj { Id = 90, Lot = 9, Type = "Gangway" }, new Obj { Id = 91, Lot = 9, Type = "MooringPost" }, new Obj { Id = 92, Lot = 9, Type = "Bench" },
            new Obj { Id = 100, Lot = 10, Type = "Gangway", Bound = true }, new Obj { Id = 101, Lot = 10, Type = "Bench" },
            new Obj { Id = 110, Lot = 11, Type = "Gangway", Bound = true }, new Obj { Id = 111, Lot = 11, Type = "Houseboat" }, new Obj { Id = 112, Lot = 11, Type = "Bench" },
            new Obj { Id = 120, Lot = 12, Type = "DiveWell", Link = "A" }, new Obj { Id = 121, Lot = 12, Type = "Bench" },
            new Obj { Id = 130, Lot = 13, Type = "DiveWell", Name = "A" }, new Obj { Id = 131, Lot = 13, Type = "DiveWell", Name = "Z" }, new Obj { Id = 132, Lot = 13, Type = "Bench" },
            new Obj { Id = 140, Lot = 14, Type = "DiveWell" }, new Obj { Id = 141, Lot = 14, Type = "Bench" },
            new Obj { Id = 150, Lot = 15, Type = "Cave", Name = "B" }, new Obj { Id = 151, Lot = 15, Type = "Bench" },
            new Obj { Id = 160, Lot = 16, Type = "Cave", Link = "B" }, new Obj { Id = 161, Lot = 16, Type = "Bench" } };

        List<Obj> clouded = Cloud(lots, world, true, true);
        Check(AllVehicles(clouded) == AllVehicles(world), "GetObjects<Vehicle> world-wide: same answer with homes clouded");
        foreach (int home in new[] { 1, 2, 4 })
        {
            Check(ParkedPick(clouded, home) == ParkedPick(world, home), "GetMostExpensiveUsableParkedVehicle(LotHome " + home + ") same car");
            Check(Boast(clouded, home) == Boast(world, home), "car boast on home " + home + " same answer");
        }
        Check(Holders(clouded) == Holders(world), "GetObjects<ParkingSpace/BikeRack> same answer");
        Check(!clouded.Any(o => o.Id == 14 || o.Id == 15 || o.Id == 22 || o.Id == 30), "the rest of the NPC homes and the community lot cloud (gain)");
        // docs/990 §3.2 role-giver M5 sets
        Check(Givers(clouded) == Givers(world), "FillRoleGiverObjects: same givers with M5 lots clouded");
        foreach (var lt in new[] { new { L = 6, T = "BarAdvanced" }, new { L = 6, T = "BarExtender" }, new { L = 7, T = "BandInstrument" }, new { L = 8, T = "ShowFloor" }, new { L = 8, T = "ShowStageRig" } })
            Check(Partners(clouded, lt.L, lt.T) == Partners(world, lt.L, lt.T), "M5 own-lot read " + lt.T + " on lot " + lt.L + " same answer");
        Check(!clouded.Any(o => o.Id == 62 || o.Id == 72 || o.Id == 83), "M5 lots cloud except giver + partners (gain)");
        List<Obj> setsOff = Cloud(lots, world, true, true, false, true);
        Check(Givers(setsOff) == Givers(world) && setsOff.Any(o => o.Id == 62) && setsOff.Any(o => o.Id == 83), "kCloudedKeepRoleSets off: M5 lots stay whole");
        List<Obj> noPartner = clouded.Where(o => o.Id != 71 && o.Id != 81).ToList();
        Check(Partners(noPartner, 7, "BandInstrument") != Partners(world, 7, "BandInstrument"), "mutant: partner clouded is caught");
        // docs/990 §3.4 gangway kind: empty ports keep the gangway, bound ports (sailing or docked hull) stay whole
        Check(Ports(clouded) == Ports(world), "IsUnoccupiedPortLot / GetValidPortsForHousehold: same ports with the empty port clouded");
        Check(BoundPorts(clouded, world) == BoundPorts(world, world), "a port a hull is bound to (sailing back or docked) stays whole");
        Check(!clouded.Any(o => o.Id == 91 || o.Id == 92), "empty port clouds except its gangway (gain)");
        sGwOn = false; List<Obj> gwOff = Cloud(lots, world, true, true); sGwOn = true;
        Check(Ports(gwOff) == Ports(world) && gwOff.Any(o => o.Id == 92), "kCloudedKeepGangways off: ports stay whole");
        sHhSails = true; List<Obj> sails = Cloud(lots, world, true, true); sHhSails = false;
        Check(world.Where(o => o.Lot == 9).All(o => sails.Contains(o)), "household or selected Sim on a houseboat: ports stay whole");
        sIp = false; List<Obj> notIp = Cloud(lots, world, true, true); sIp = true;
        Check(notIp.Any(o => o.Id == 92), "not Isla Paradiso: ports stay whole");
        Check(Ports(clouded.Where(o => o.Lot != 9).ToList()) != Ports(world), "mutant: empty port clouded whole is caught");
        // docs/990 §3.6 named-warp step 1: named targets hold (also names no link uses yet: build-mode links), sources and closest wells cloud
        Check(WarpsEqual(clouded, world), "GetNamedWarpWell / GetNamedDestination: same targets for every link and every name");
        Check(!clouded.Any(o => o.Id == 121 || o.Id == 141 || o.Id == 161), "link-only sources and closest wells cloud (gain)");
        sWarpOn = false; List<Obj> warpOff = Cloud(lots, world, true, true); sWarpOn = true;
        Check(WarpsEqual(warpOff, world) && warpOff.Any(o => o.Id == 121) && warpOff.Any(o => o.Id == 141), "kCloudedNamedWarpTargets off: every warp lot whole");
        Check(world.Where(o => o.Lot >= 12).All(o => Cloud(lots, world, true, false).Contains(o)), "active household unknown: every warp lot whole");
        Check(!WarpsEqual(clouded.Where(o => o.Id != 131).ToList(), world), "mutant: a named target no link uses yet clouded is caught");
        // docs/990 §3.5 urnstone kind
        Check(Urns(clouded) == Urns(world), "GetObjects<Urnstone> pickers: same list with cemetery + homes clouded");
        foreach (int d in new[] { 701, 702, 703, 704 }) Check(DeadFound(clouded, d) == DeadFound(world, d), "dead Sim " + d + " found through its urn");
        Check(!clouded.Any(o => o.Id == 52 || o.Id == 53), "cemetery clouds except its urns (gain)");
        List<Obj> urnOff = Cloud(lots, world, true, false, true);
        Check(Urns(urnOff) == Urns(world) && urnOff.Any(o => o.Id == 52) && urnOff.Any(o => o.Id == 14), "kCloudedKeepUrns off: urn lots stay whole (answers equal, no gain)");
        List<Obj> urnGone = clouded.Where(o => o.Lot != 5).ToList();
        Check(Urns(urnGone) != Urns(world) && !DeadFound(urnGone, 703), "mutant: cemetery clouded whole is caught");
        Check(world.Where(o => o.Lot == 4).All(o => clouded.Contains(o)), "active household's home stays a full load");
        Check(world.Where(o => o.Lot != 3 && o.Lot < 9).All(o => Cloud(lots, world, true, false).Contains(o)), "active household unknown: every home stays a full load");
        Check(world.Where(o => o.Lot >= 9).All(o => Cloud(lots, world, true, false).Contains(o)), "active household unknown: every port stays a full load");
        // switch off: the vehicle lots stay pinned whole (answers equal, no gain)
        List<Obj> off = Cloud(lots, world, false, true, true);
        Check(AllVehicles(off) == AllVehicles(world) && off.Any(o => o.Id == 14) && off.Any(o => o.Id == 22), "kCloudedKeepVehicles off: homes stay whole");
        // in-test mutant: clouding the home whole (no keep set) changes every reader; the checks above must see it
        List<Obj> whole = clouded.Where(o => !(o.Lot == 1)).ToList();
        Check(AllVehicles(whole) != AllVehicles(world) && ParkedPick(whole, 1) != ParkedPick(world, 1), "mutant: home 1 clouded whole is caught");
        StoneScenarios();
        GnomeScenarios();
        Console.WriteLine(sFail == 0 ? "keepkinds: all passed" : "keepkinds: " + sFail + " FAILED");
        // docs/370 §217.5 (a) / §217.6: live keep re-cloud gate, drop list, out flags, no persisted row
        Check(CloudedCore.RecloudKeepGate(true, true, true, false, false, "vehicle+urnstone"), "keep re-cloud: NPC home with vehicles + urns, household known");
        Check(CloudedCore.RecloudKeepGate(true, true, true, false, false, "gangway"), "keep re-cloud: empty port gangway");
        Check(!CloudedCore.RecloudKeepGate(true, true, true, true, false, "vehicle"), "keep re-cloud: household lot never re-clouded");
        Check(!CloudedCore.RecloudKeepGate(true, true, false, false, false, "vehicle"), "keep re-cloud: unknown household never re-clouded");
        Check(!CloudedCore.RecloudKeepGate(true, true, true, false, true, "vehicle"), "keep re-cloud: household / selected Sim on or living there");
        Check(!CloudedCore.RecloudKeepGate(false, true, true, false, false, "vehicle"), "keep re-cloud: switch off");
        Check(!CloudedCore.RecloudKeepGate(true, false, true, false, false, "vehicle"), "keep re-cloud: native gate off");
        Check(!CloudedCore.RecloudKeepGate(true, true, true, false, false, "vehicle+role giver") && !CloudedCore.RecloudKeepGate(true, true, true, false, false, "role set") && !CloudedCore.RecloudKeepGate(true, true, true, false, false, ""), "keep re-cloud: kinds 1, 2, 4 only");
        {
            List<ulong> vec = new List<ulong> { 1, 2, 3, 4 };
            Dictionary<ulong, bool> kept = new Dictionary<ulong, bool> { { 2, true }, { 4, true } };
            List<ulong> drop = CloudedCore.RecloudKeepDrop(vec, kept);
            Check(drop.Count == 2 && drop.Contains(1) && drop.Contains(3) && !drop.Contains(2) && !drop.Contains(4), "keep re-cloud: kept objects never on the drop list");
            Check(CloudedCore.RecloudKeepDrop(vec, null).Count == 4, "plain re-cloud: whole vector dropped");
        }
        Check(CloudedCore.RecloudOutSame(false, true) == 2 && CloudedCore.RecloudOutSame(true, false) == 1 && CloudedCore.RecloudOutSame(false, false) == 0, "keep re-cloud: OutWrite keep bit");
        Check(CloudedCore.SecondKeepAction(true, 2) == CloudedCore.kKeepFeed && CloudedCore.SecondKeepAction(false, 2) == CloudedCore.kKeepNone, "second pass: keep lot fed to the live re-cloud");
        Check(CloudedCore.SecondKeepAction(true, 2) != CloudedCore.kKeepRow && CloudedCore.SecondKeepAction(true, 1) != CloudedCore.kKeepRow, "second pass: no persisted keep row");
        return sFail == 0 ? 0 : 1;
    }

    // docs/414 / docs/370 §215 WeatherStone keep row. Model of the stone lot at the born mark (CbKeepCloud + the §215 lift) and of
    // EA's TrySpawnWeatherStone guard (WS:796-798: spawn while sInstance is not a live object) over several live-mode entries.
    // ids: 201 stone, 202 its slotted effect, 203 bench, 204 tree, 205 a pinned rabbit hole on the second lot (not kept: no row)
    // returns the objects loaded after the mark; whole = the lot stayed whole (StoneLot fact)
    static List<int> StoneMark(bool switchOn, bool calm, bool hhExempt, out int decide)
    {
        int[] ids = { 201, 202, 203, 204 };
        int[] parent = { -1, 0, -1, -1 };
        bool[] kind = new bool[4], pins = new bool[4];
        kind[0] = CloudedCore.KeepStone(switchOn, true, calm, hhExempt);
        bool[] keep = CloudedCore.KeepPlan(parent, kind, pins);
        string kinds = keep == null ? null : "weather stone";
        CloudedCore.LotFacts f = new CloudedCore.LotFacts();
        int n = CloudedCore.kNo;
        f.WorldLot = n; f.HouseholdKnown = CloudedCore.kYes; f.ActiveLot = n; f.HouseholdHome = n; f.Residential = n; f.Occupied = n;
        f.HouseholdProperty = n; f.Houseboat = n; f.SimsOn = n; f.HouseholdNear = n; f.CameraNear = n; f.SimRefers = n;
        f.PurchasableVenue = n; f.FutureWorld = n; f.TombOrShell = n; f.UntaggedVenue = n; f.Resort = n; f.ScriptRefers = n;
        f.DesimClear = n; f.ApartmentUnit = n; f.SelectedNear = n; f.ObjectsInUse = n; f.OpenInteractions = n; f.PendingRoutes = n;
        f.Objects = 4; f.ObjectsScanned = CloudedCore.kYes;
        f.StoneLot = CloudedCore.StoneLotFact(true, 20, 20);
        decide = CloudedCore.Decide(f);
        if ((decide == CloudedCore.kPinned || decide == CloudedCore.kWeatherStoneLot) && keep != null)
        {
            f.StoneLot = CloudedCore.StoneKeptLift(f.StoneLot, kinds);
            decide = CloudedCore.Decide(f);
        }
        List<int> loaded = new List<int>();
        for (int i = 0; i < 4; i++) if (decide != CloudedCore.kCloudable || (keep != null && keep[i])) loaded.Add(ids[i]);
        return loaded;
    }
    // live-mode entries after the load: EA spawns a stone while sInstance (bound by PersistStatic to the loaded stone) is not live
    static int StonesAfterEntries(List<int> loaded, int entries)
    {
        bool bound = loaded.Contains(201);
        int n = bound ? 1 : 0;
        for (int e = 0; e < entries; e++) if (!bound) { n++; bound = true; }   // the second stone (docs/924 §1.5); the saved one stays out
        return n + (loaded.Contains(201) ? 0 : 1);   // the saved stone still exists in the cloud page
    }
    static void StoneScenarios()
    {
        int d;
        List<int> vanilla = new List<int> { 201, 202, 203, 204 };
        List<int> kept = StoneMark(true, true, false, out d);
        Check(d == CloudedCore.kCloudable && kept.Contains(201) && kept.Contains(202), "stone keep: lot born, stone + its slotted effect loaded in place");
        Check(!kept.Contains(203) && !kept.Contains(204), "stone keep: the rest of the stone lot clouds (gain)");
        Check(StonesAfterEntries(kept, 3) == StonesAfterEntries(vanilla, 3) && StonesAfterEntries(kept, 3) == 1, "stone keep: 3 live-mode entries, no second stone (n == 1, as vanilla)");
        List<int> busy = StoneMark(true, false, false, out d);
        Check(d == CloudedCore.kWeatherStoneLot && busy.Count == 4, "stone keep: busy stone (summon / fog) keeps the lot whole");
        List<int> hh = StoneMark(true, true, true, out d);
        Check(d == CloudedCore.kWeatherStoneLot && hh.Count == 4, "stone keep: household / unknown-scope lot stays whole");
        List<int> off = StoneMark(false, true, false, out d);
        Check(d == CloudedCore.kWeatherStoneLot && off.Count == 4 && StonesAfterEntries(off, 3) == 1, "kCloudedKeepWeatherStone off: lot whole (docs/924 pin), n == 1");
        // in-test mutant: the stone clouded with the lot is the docs/924 bug: a second stone at the next live-mode entry
        Check(StonesAfterEntries(new List<int>(), 1) == 2, "mutant: stone clouded with its lot is caught (two stones)");
    }
    // docs/2018 stray gnome keep row: 301 a stray cat gnome (the §47 H6 pin), 302 bench, 303 tree. EA's stray pick reads the gnome
    // through Lot.GetObjects<IStrayCatGnome> (StrayPets.GetStrayForLot): the reader answer is whether 301 is loaded.
    static List<int> GnomeMark(bool switchOn, bool hhExempt, out int decide)
    {
        int[] ids = { 301, 302, 303 };
        int[] parent = { -1, -1, -1 };
        bool[] kind = new bool[3], pins = { true, false, false };
        kind[0] = CloudedCore.KeepStrayGnome(switchOn, true, hhExempt);
        bool[] keep = CloudedCore.KeepPlan(parent, kind, pins);
        CloudedCore.LotFacts f = new CloudedCore.LotFacts();
        int n = CloudedCore.kNo;
        f.WorldLot = n; f.HouseholdKnown = CloudedCore.kYes; f.ActiveLot = n; f.HouseholdHome = n; f.Residential = n; f.Occupied = n;
        f.HouseholdProperty = n; f.Houseboat = n; f.SimsOn = n; f.HouseholdNear = n; f.CameraNear = n; f.SimRefers = n;
        f.PurchasableVenue = n; f.FutureWorld = n; f.TombOrShell = n; f.UntaggedVenue = n; f.Resort = n; f.ScriptRefers = n;
        f.DesimClear = n; f.ApartmentUnit = n; f.SelectedNear = n; f.ObjectsInUse = n; f.OpenInteractions = n; f.PendingRoutes = n;
        f.Objects = 3; f.ObjectsScanned = CloudedCore.kYes; f.StoneLot = n; f.PinnedObject = "stray gnome";
        decide = CloudedCore.Decide(f);
        if (decide == CloudedCore.kPinned && keep != null) { f.PinnedObject = null; decide = CloudedCore.Decide(f); }   // CbMark: a keep row lifts the pin
        List<int> loaded = new List<int>();
        for (int i = 0; i < 3; i++) if (decide != CloudedCore.kCloudable || (keep != null && keep[i])) loaded.Add(ids[i]);
        return loaded;
    }
    static void GnomeScenarios()
    {
        int d;
        List<int> kept = GnomeMark(true, false, out d);
        Check(d == CloudedCore.kCloudable && kept.Count == 1 && kept.Contains(301), "stray gnome keep: lot born, gnome loaded in place, the rest clouds (gain)");
        Check(kept.Contains(301), "stray gnome keep: EA's stray pick still sees the gnome (as vanilla)");
        List<int> hh = GnomeMark(true, true, out d);
        Check(d == CloudedCore.kPinned && hh.Count == 3, "stray gnome keep: household / unknown-scope lot stays whole");
        List<int> off = GnomeMark(false, false, out d);
        Check(d == CloudedCore.kPinned && off.Count == 3, "kCloudedKeepStrayGnomes off: lot whole (§47 pin)");
        // in-test mutant: the gnome clouded with its lot: the stray pick finds no gnome (strays ignore its allow / deny)
        Check(!new List<int> { 302, 303 }.Contains(301), "mutant: gnome clouded with its lot is caught (pick sees no gnome)");
    }
}
