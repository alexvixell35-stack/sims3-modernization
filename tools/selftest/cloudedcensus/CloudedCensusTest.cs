using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of CloudedCore (docs/370): the must-load rules of clouded progressive world load.
static class CloudedCensusTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    // a community lot that passes every rule
    static CloudedCore.LotFacts Clear()
    {
        CloudedCore.LotFacts f = new CloudedCore.LotFacts();
        f.WorldLot = f.ActiveLot = f.HouseholdHome = f.HouseholdProperty = f.Houseboat = f.SimsOn = f.HouseholdNear = f.CameraNear = 0;
        f.SimRefers = f.ScriptRefers = f.FutureWorld = f.Residential = f.Occupied = f.PurchasableVenue = f.UntaggedVenue = f.TombOrShell = 0;
        f.HouseholdKnown = 1; f.ObjectsScanned = 1; f.Objects = 120;
        return f;
    }

    // docs/370 §41: fixture types per hook (chain most derived first; GameObject and above left out)
    static CloudedCore.HookLevel EA(string n) { return new CloudedCore.HookLevel(n, true, 0, 0, false); }
    static CloudedCore.HookLevel EAi(string n) { return new CloudedCore.HookLevel(n, true, 0, 1, false); }
    static CloudedCore.HookResult C(CloudedCore.HookLevel[] chain, params string[] ifs) { return CloudedCore.ClassifyHooks(chain, ifs, true, true, true); }
    static void Hooks()
    {
        CloudedCore.HookResult h;
        // UrnstoneHuman: the hooks (H3 class name Urnstone, H7 IUrnstone) and the class list (CldPinOf: IUrnstone && !(lift && UrnLift)) must agree
        foreach (bool on in new[] { false, true })
        {
            CloudedCore.UrnLift = on;
            bool classList = !(on && CloudedCore.SpecialLifted("urnstone"));   // CldPinOf, lifts = true
            Check(C(new[] { EA("UrnstoneHuman"), EA("Urnstone") }, "IUrnstone").Pins == classList && classList == !on, "UrnstoneHuman: hooks = class list, UrnLift=" + on);
            Check(CloudedCore.ClassifyHooks(new[] { EA("UrnstoneHuman"), EA("Urnstone") }, new[] { "IUrnstone" }, false, true, true).Pins, "UrnstoneHuman not the mark: pins, UrnLift=" + on);
        }
        CloudedCore.UrnLift = false;
        h = C(new[] { EA("RabbitHole") }); Check(h.Pins && h.Hook == "H7", "H7 rabbit hole pins");
        h = C(new[] { EA("StairsModern"), EA("Stairs") }, "IHasWorldBuilderData");
        Check(!h.Pins && CloudedCore.Has(h, CloudedCore.kRuleRec) && CloudedCore.Has(h, CloudedCore.kRuleRp), "H1 stairs with lifted world-builder data: REC, no pin");
        Check(CloudedCore.ClassifyHooks(new[] { EA("Stairs") }, new[] { "IHasWorldBuilderData" }, true, false, true).Pins, "world-builder data not seen at the mark (wbKnown=0): pins");
        Check(CloudedCore.Has(C(new[] { EA("PlatformDeck"), EA("Platform") }), CloudedCore.kRuleRec), "H1 platform is REC (was missing from the class check)");
        h = C(new[] { EA("LotPond") }); Check(!h.Pins && h.Rule == CloudedCore.kRuleEng, "H1 LotPond: ENG");
        h = C(new[] { EA("MailboxColonial"), EA("Mailbox") }, "IMailbox"); Check(!h.Pins && CloudedCore.Has(h, CloudedCore.kRuleEnsure), "H9 mailbox: ENSURE, its H3 fixup replayed");
        h = C(new[] { EA("PostBoxJobBoard"), EA("Mailbox") }, "IPostBox"); Check(!h.Pins && CloudedCore.Has(h, CloudedCore.kRuleEnsure), "gap D: PostBoxJobBoard covered (H9 + replayed Mailbox)");
        h = C(new[] { EA("SeasonalLotMarker") }); Check(h.Pins && CloudedCore.Has(h, CloudedCore.kRuleEnsure), "festival marker: H9 member, H3 not replayed: pins");
        Check(C(new[] { EA("CribModern"), EA("Crib") }).Pins, "H3 subclass of an initializer class pins (no class name needed)");
        Check(C(new[] { EA("FishTankModern"), EA("FishTank") }).Pins, "H3 subclass of an initializer class pins (no class name needed)");
        Check(!C(new[] { EA("GuitarX"), EA("BandInstrument") }).Pins && !C(new[] { EA("SculptingStation") }).Pins && C(new[] { EA("TraitChip") }).Pins && C(new[] { EA("Urnstone") }).Pins, "H3 §41.8: BandInstrument WF; SculptingStation replayed; TraitChip, Urnstone pin");
        CloudedCore.UrnLift = true;
        Check(!C(new[] { EA("UrnstoneHuman"), EA("Urnstone") }, "IUrnstone").Pins && C(new[] { EA("TraitChip") }).Pins, "§71.4 UrnLift: an urn subclass is decided per urn (no H3 or H7 pin); other H3 pins stay");
        CloudedCore.UrnLift = false;
        Check(CloudedCore.PinLifted("Potion", false, false) && CloudedCore.PinLifted("SlidingBookcase", false, false) && !CloudedCore.PinLifted("Wildflower", true, true), "§41.8 replays lift; Wildflower stays pinned");
        // docs/370 §48: EP-B per-object statics replayed by CbReplayEpB: lifted at the mark, pinned elsewhere; bars stay role-giver pins
        foreach (string k in new[] { "StereoCommunity", "BuffetTable", "PoolBar", "BarProfessional", "VelvetRopes" })
            Check(!C(new[] { EA(k + "X"), EA(k) }).Pins && CloudedCore.ClassifyHooks(new[] { EA(k) }, new string[0], false, true, true).Pins && CloudedCore.PinLifted(k, false, false), "§48 " + k + ": RP lifted by the replay");
        Check(C(new[] { EA("PoolBar") }, "IRoleGiver").Pins && C(new[] { EA("VelvetRopes") }, "IRoleGiver").Key == "role giver", "§48 bars / ropes: still pinned as role givers");
        // docs/370 §50 kCloudedOwnables: Vehicle / BikeRack / Crib are RP, lifted only with the switch; the vehicle hold rule per lot
        Check(!CloudedCore.PinLifted("Vehicle", true, true) && !CloudedCore.PinLifted("BikeRack", true, true) && !CloudedCore.PinLifted("Crib", true, true), "ownables off: Vehicle, BikeRack, Crib pin");
        CloudedCore.OwnablesLift = true;
        Check(CloudedCore.PinLifted("Vehicle", false, false) && CloudedCore.PinLifted("BikeRack", false, false) && CloudedCore.PinLifted("Crib", false, false), "ownables on: replayed, lifted");
        Check(!C(new[] { EA("CribModern"), EA("Crib") }).Pins && C(new[] { EA("CribModern"), EA("Crib") }).Rule == CloudedCore.kRuleRp, "ownables on: crib subclass RP, no pin");
        Check(!C(new[] { EA("CarSedan"), EA("CarOwnable"), EA("Car"), EA("Vehicle") }).Pins, "ownables on: car class no pin (per-lot hold decides)");
        Check(C(new[] { EA("TombRoomMarker") }).Pins && C(new[] { EA("ShellX"), EA("BuildableShell"), EA("ShellWithDoor") }).Pins, "ownables on: tomb marker and buildable shell still pin");
        Check(CloudedCore.ClassifyHooks(new[] { EA("Crib") }, new string[0], false, true, true).Pins, "ownables on, not the mark (lifts=false): crib pins");
        CloudedCore.OwnablesLift = false;
        // docs/370 §70: special lot kinds, each lifted by its own bit, only at the mark (lifts=true)
        {
            CloudedCore.LotFacts tf = Clear(); tf.TombOrShell = 1; tf.ApartmentUnit = 0;
            Check(C(new[] { EA("TombRoomMarker") }).Pins && C(new[] { EA("SeasonalLotMarker") }).Pins && CloudedCore.Decide(tf) == CloudedCore.kTombOrShell, "§59 off: tomb and festival pins, rule 16");
            CloudedCore.SpecialLift = CloudedCore.kSpTombs;
            Check(!C(new[] { EA("TombRoomMarker") }).Pins && !C(new[] { EA("KeystonePanel") }).Pins && !C(new[] { EA("TreasureSpawnPoint") }).Pins, "§59 tombs: tomb pins lifted");
            Check(C(new[] { EA("SeasonalLotMarker") }).Pins && C(new[] { EA("BuildableShell") }).Pins, "§59 tombs: festival and shell pins stay");
            Check(CloudedCore.ClassifyHooks(new[] { EA("TombRoomMarker") }, new string[0], false, true, true).Pins, "§59 tombs, not the mark: pin stays");
            Check(CloudedCore.Decide(tf) == CloudedCore.kCloudable, "§59 tombs: tomb-only lot leaves rule 16");
            tf.ApartmentUnit = 1; Check(CloudedCore.Decide(tf) == CloudedCore.kTombOrShell, "§59 tombs: apartment keeps rule 16");
            tf.ApartmentUnit = -1; Check(CloudedCore.Decide(tf) != CloudedCore.kCloudable, "§59 tombs: unknown apartment fact keeps rule 16");
            CloudedCore.SpecialLift = CloudedCore.kSpFestivals;
            Check(!C(new[] { EA("SeasonalLotMarker") }).Pins && C(new[] { EA("TombRoomMarker") }).Pins, "§59 festivals: marker lifted, tombs stay");
            Check(CloudedCore.SpecialHold(true, true, true, false) == null && CloudedCore.SpecialHold(false, false, false, true) == "named warp", "§59 holds: tombs off = none; named warp always");
            CloudedCore.SpecialLift = CloudedCore.kSpTombs;
            Check(CloudedCore.SpecialHold(true, true, false, false) == "adventure key" && CloudedCore.SpecialHold(true, false, true, false) == "tomb treasure roll", "§59 tombs on: adventure key and treasure roll hold");
            Check(CloudedCore.SpecialHold(true, false, false, false) == null && CloudedCore.SpecialHold(false, true, true, false) == null, "§59 tombs on: plain tomb object and non-tomb lot free");
            CloudedCore.SpecialLift = CloudedCore.kSpTombs | CloudedCore.kSpTombKeys;
            Check(CloudedCore.SpecialHold(true, true, false, false) == null && CloudedCore.SpecialHold(true, true, true, false) == "tomb treasure roll", "§59.4 tomb keys on: adventure key served, treasure roll still holds");
            Check(CloudedCore.SpecialHold(true, true, false, true) == "named warp", "§59.4 tomb keys on: named warp still holds");
            CloudedCore.SpecialLift = CloudedCore.kSpTombs | CloudedCore.kSpTombKeys | CloudedCore.kSpTreasure;
            Check(CloudedCore.SpecialHold(true, true, true, false) == null && CloudedCore.SpecialHold(true, false, true, true) == "named warp", "§59.7 treasure lift: treasure tomb born, named warp still holds");
            CloudedCore.SpecialLift = CloudedCore.kSpTombs | CloudedCore.kSpTombKeys;
            Check(CloudedCore.AdvKeysDue(CloudedCore.kExtAdvKeys | CloudedWorldTypes.kRowPick) && !CloudedCore.AdvKeysDue(CloudedWorldTypes.Row(true, true, CloudedWorldTypes.kRowCostMax, true) | CloudedHouseboatsCore.kUnitMask) && !CloudedCore.AdvKeysDue(~0u), "§59.4 adv-key ext bit due; other ext bits and no row not");
            Check(CloudedWorldTypes.RowCost(CloudedWorldTypes.Row(false, true, CloudedWorldTypes.kRowCostMax, false) | CloudedCore.kExtAdvKeys) == CloudedWorldTypes.kRowCostMax, "§59.4 adv-key bit leaves the lever 3c cost");
            Check(CloudedCore.AdvKeyStorable("Tomb Room 1") && CloudedCore.AdvKeyStorable(new string('a', CloudedCore.kAdvKeyLen - 1)) && !CloudedCore.AdvKeyStorable(new string('a', CloudedCore.kAdvKeyLen))
                && !CloudedCore.AdvKeyStorable("") && !CloudedCore.AdvKeyStorable(null) && !CloudedCore.AdvKeyStorable("k" + (char)0xE9 + "y") && !CloudedCore.AdvKeyStorable("a" + (char)10 + "b"), "§59.5 key storable: printable ASCII 1..95");
            CloudedCore.SpecialLift = 0;
            int all = CloudedCore.kSpTombs | CloudedCore.kSpFestivals | CloudedCore.kSpDive | CloudedCore.kSpBeach;
            Check(CloudedCore.SpecialDue(all, true, false, false, false) && CloudedCore.SpecialDue(0, false, true, false, false) && CloudedCore.SpecialDue(0, false, false, true, false), "§59 due: festival always; dive / beach with switch off");
            Check(!CloudedCore.SpecialDue(all, false, true, false, false) && !CloudedCore.SpecialDue(all, false, false, true, false) && CloudedCore.SpecialDue(all, false, false, true, true), "§59 due: dive / beach on stay out; beach with a lifeguard pages in");
            Check(!CloudedCore.SpecialDue(0, false, false, false, true), "§59 due: other lots untouched");
        }
        // docs/370 §63 kCloudedFutureReplays: TubeElevator / HoloGraphicPlantObject are RP, lifted only with the switch
        Check(C(new[] { EA("TubeElevator") }).Pins && C(new[] { EA("HoloPlantX"), EA("HoloGraphicPlantObject") }).Pins, "future replays off: tube elevator, holo plant pin");
        CloudedCore.FutureReplaysLift = true;
        Check(!C(new[] { EA("TubeElevator") }).Pins && !C(new[] { EA("HoloPlantX"), EA("HoloGraphicPlantObject") }).Pins && C(new[] { EA("TubeElevator") }).Rule == CloudedCore.kRuleRp, "future replays on: RP, no pin");
        Check(C(new[] { EA("TimePortal") }).Pins && C(new[] { EA("ClothingPedestal") }).Pins, "future replays on: time portal, clothing pedestal still pin");
        CloudedCore.FutureReplaysLift = false;
        // §63 kCloudedHorseJump: the link runs on a new game always; on a save load only with the switch and only for a born row
        Check(!CloudedCore.PinLifted("DigitalFishTank", true, true), "small replays off: fish tank pins");
        CloudedCore.SmallReplaysLift = true;
        Check(CloudedCore.PinLifted("DigitalFishTank", true, true) && CloudedCore.PinLifted("ClothingPedestal", true, true) && CloudedCore.PinLifted("MinorPetBirdLarge", true, true) && !CloudedCore.PinLifted("TimePortal", true, true), "small replays on: three lifted, time portal not");
        CloudedCore.SmallReplaysLift = false;
        // §77 kCloudedTimePortal: the portal is RP, lifted only with the switch; the page-in replays EA's init only after EA's call ran
        Check(C(new[] { EA("TimePortal") }).Pins && C(new[] { EA("TimePortal") }).Rule == CloudedCore.kRuleRp && !CloudedCore.PinLifted("TimePortal", true, true), "time portal off: RP, pins");
        CloudedCore.TimePortalLift = true;
        Check(!C(new[] { EA("TimePortal") }).Pins && CloudedCore.PinLifted("TimePortal", true, true) && !CloudedCore.PinLifted("DigitalFishTank", true, true), "time portal on: lifted, fish tank not");
        CloudedCore.TimePortalLift = false;
        Check(!CloudedCore.TimePortalInitDue(-1) && CloudedCore.TimePortalInitDue(0) && CloudedCore.TimePortalInitDue(1), "time portal init replay only after EA's PostWorldInit ran");
        Check(CloudedCore.ShellExtFits(0) && !CloudedCore.ShellExtFits(0x10) && CloudedCore.ShellPenthouse(CloudedCore.kExtPenthouse) && !CloudedCore.ShellPenthouse(CloudedCore.kExtPenthouse | 0x10) && !CloudedCore.ShellPenthouse(~0u) && !CloudedCore.ShellPenthouse(0), "shell record: bit 8 only on rows without the lever 3c record");
        Check(CloudedCore.WorldStartLinkDue(false, true, 0) && !CloudedCore.WorldStartLinkDue(false, false, 0), "horse jump off: new game only");
        Check(CloudedCore.WorldStartLinkDue(true, false, 0) && !CloudedCore.WorldStartLinkDue(true, false, CloudedCore.kFlagPaged), "horse jump on: born row linked on a save load, re-cloud row not");
        // §63 Piano: off a community lot no role-giver pin (EA's RoleManagerTask skips it); on one the key is "role giver" (proxy serves it)
        Check(!CloudedCore.ClassifyHooks(new[] { EA("PianoGrand"), EA("Piano"), EA("BandInstrument") }, new[] { "IRoleGiver" }, true, true, true, false, false).Pins, "piano on a residential lot: no pin");
        Check(CloudedCore.ClassifyHooks(new[] { EA("PianoGrand"), EA("Piano"), EA("BandInstrument") }, new[] { "IRoleGiver" }, true, true, true, false, true).Key == "role giver", "piano on a community lot: role giver");
        Check(CloudedCore.OwnableHold(true, false, false) == "resident vehicle" && CloudedCore.OwnableHold(false, true, false) == "vehicle owned elsewhere"
            && CloudedCore.OwnableHold(false, false, true) == "preferred vehicle" && CloudedCore.OwnableHold(true, true, true) == "resident vehicle", "vehicle read from another lot holds it");
        Check(CloudedCore.OwnableHold(false, false, false) == null, "vehicle nobody reads from elsewhere: lot may be born");
        Check(!C(new[] { EA("Pedestal") }, "IArtPedestal").Pins && C(new[] { EA("Pedestal") }, "IArtPedestal").Rule == CloudedCore.kRuleRp && !C(new[] { EA("Phone") }).Pins, "H3 targets: IArtPedestal RP lifted; Phone WF");
        Check(!C(new[] { EA("CounterIsland"), EA("Counter") }).Pins, "H3 replayed Counter: lifted");
        Check(CloudedCore.ClassifyHooks(new[] { EA("Counter") }, new string[0], false, true, true).Pins, "RP outside the mark (no lift): pins");
        Check(!C(new[] { EA("PlantApple"), EA("Plant") }).Pins, "H3 whole-lot orphan prune: no pin");
        Check(C(new[] { EA("TimePortal") }).Pins && C(new[] { EA("TubeElevator") }).Pins, "EP9-11 initializer classes pin");
        Check(CloudedCore.ClassifyHooks(new[] { EA("ObjectSpawner") }, new string[0], true, true, false).Pins && !C(new[] { EA("FishingSpawner7"), EA("ObjectSpawner") }).Pins, "spawner: pins unless its statics are no-ops");
        Check(C(new[] { EA("Gangway") }).Pins && C(new[] { EA("TombRoomMarker") }).Pins, "H7 identity classes pin");
        h = C(new[] { EAi("FireplaceMantle"), EA("Fireplace") }, "IHasWorldBuilderData"); Check(!h.Pins, "gap D: fireplace (H2 lifted + H4) no pin");
        h = C(new[] { EAi("ChairDining") }); Check(!h.Pins && h.Rule == CloudedCore.kRuleWF && h.Hook == "H4", "EA OnStartup override: WF self-replaying");
        // CC / unknown assemblies fail closed
        h = C(new[] { new CloudedCore.HookLevel("CcChair", false, 0, 1, false), EA("ChairDining") }); Check(h.Pins && h.Hook == "H4" && h.Key == "unknown scope CcChair", "CC OnStartup override: PIN");
        Check(C(new[] { new CloudedCore.HookLevel("CcThing", false, 1, 0, false) }).Pins, "CC world-start static: PIN");
        Check(C(new[] { new CloudedCore.HookLevel("CcThing", false, 0, 0, true) }).Hook == "H5", "CC static constructor (event subscriber): PIN H5");
        Check(!C(new[] { new CloudedCore.HookLevel("CcDecor", false, 0, 0, false), EA("Sculpture") }).Pins, "CC with no hook: WF");
        Check(!C(new[] { EA("PlainThing") }).Pins && C(new[] { EA("PlainThing") }).Hook == "-", "no hook: WF");
        // docs/370 §47: BuffetTable / HorseJump replayed per lot (RP, lifted at the mark, pinned outside it); stray gnomes pin (H6 lot picks)
        h = C(new[] { EA("BuffetTable") }); Check(!h.Pins && h.Hook == "H3", "BuffetTable: RP lifted at the mark");
        Check(!C(new[] { EA("HorseJump") }).Pins && CloudedCore.ClassifyHooks(new[] { EA("HorseJump") }, new string[0], false, true, true).Pins, "HorseJump: RP, pins without the lift");
        h = C(new[] { EAi("StrayWildlifeGnome"), EA("StrayGnome"), EA("GardenGnome") }, "IStrayWildlifeGnome", "IStrayGnome");
        Check(h.Pins && h.Hook == "H6" && h.Key == "stray gnome", "stray wildlife gnome pins its lot (H6)");
        Check(C(new[] { EA("StrayCatGnome") }, "IStrayCatGnome").Pins && C(new[] { EA("StrayDogGnome") }, "IStrayDogGnome").Pins, "stray cat / dog gnomes pin");
        Check(CloudedCore.HookLine("A.B", C(new[] { EA("RabbitHole") })) == "cloudedhooks: type=A.B hook=H7 rule=PIN pin=rabbit hole", "log line keys");
        // §41.3 drop by record
        List<int> d = CloudedCore.DropByRecord(new[] { 10, 11, 12, 13 }, new[] { true, true, true, false }, new[] { 11, 99 });
        Check(d.Count == 2 && d[0] == 0 && d[1] == 2, "drop every REC layer object no record points to; non-REC kept");
        // §41.5 kept spawn counted symmetrically: gapbc SV spawn lot (native 27 = 26 + 1 stone off the query, random 0)
        Check(CloudedCore.CountNow(27, 0, 0, 1, 0, 26) == 26, "kept spawn no longer visible: out of the count (was 27/26)");
        Check(CloudedCore.CountNow(31, 4, 1, 0, 0, 31) == 26, "kept spawn visible: out of the count");
        Check(CloudedCore.CountNow(28, 0, 0, 1, 1, 26) == 26, "hidden object plus off-query kept spawn");
    }

    // docs/370 §54: a fake lot alarm manager for CloudedCore.CatchUpRun (keys are names; fire runs the scripted callback)
    sealed class FakeAlarm { public string Key; public double Left, Period; public bool Allowed, Once; public CloudedCore.CatchUpFire OnFire; }
    static int RunFake(List<FakeAlarm> live, double dt, int cap, Dictionary<object, double> shifts, out bool capped, List<string> order)
    {
        CloudedCore.CatchUpSnapshot snap = delegate
        {
            List<CloudedCore.CatchUpAlarm> l = new List<CloudedCore.CatchUpAlarm>();
            foreach (FakeAlarm f in live) { CloudedCore.CatchUpAlarm a = new CloudedCore.CatchUpAlarm(); a.Key = f.Key; a.LeftH = f.Left; a.PeriodH = f.Period; a.Allowed = f.Allowed; a.Once = f.Once; a.Name = f.Key; l.Add(a); }
            return l;
        };
        CloudedCore.CatchUpFire fire = delegate(CloudedCore.CatchUpAlarm a)
        {
            order.Add(a.Key + "@" + a.Next.ToString("F0"));
            FakeAlarm f = live.Find(delegate(FakeAlarm x) { return x.Key == (string)a.Key; });
            if (f == null) return;
            if (f.Period <= 0) live.Remove(f);   // a one-shot is gone once it fired (the game side removes it first)
            if (f.OnFire != null) f.OnFire(a);
        };
        return CloudedCore.CatchUpRun(snap, fire, dt, cap, shifts, out capped);
    }

    static void CatchUp()
    {
        bool capped; Dictionary<object, double> sh = new Dictionary<object, double>(); List<string> order = new List<string>();
        // plant: AddAlarmDay 5:00, born day 0 8:00 (virtual 0), now day 2 12:00 (dt 52): the next 5:00 is 17 h away; vanilla fired day 1 and day 2
        List<FakeAlarm> live = new List<FakeAlarm>();
        live.Add(new FakeAlarm { Key = "plant", Left = 17, Period = 24, Allowed = true });
        Check(RunFake(live, 52, 100, sh, out capped, order) == 2 && string.Join(",", order.ToArray()) == "plant@21,plant@45" && sh.Count == 0 && !capped, "daily alarm: hour kept, two fires, not moved");
        // spoil chain: a one-shot that re-arms itself 8 h later until the 4th step; dt 30: fires at 8, 16, 24; the alarm set at 24 is due at 32 (2 h left, was 8)
        live.Clear(); sh.Clear(); order.Clear();
        int step = 0;
        CloudedCore.CatchUpFire spoil = null;
        spoil = delegate(CloudedCore.CatchUpAlarm a) { step++; if (step < 4) live.Add(new FakeAlarm { Key = "spoil" + step, Left = 8, Period = 0, Allowed = true, OnFire = spoil }); };
        live.Add(new FakeAlarm { Key = "spoil0", Left = 8, Period = 0, Allowed = true, OnFire = spoil });
        Check(RunFake(live, 30, 100, sh, out capped, order) == 3 && step == 3 && sh.Count == 1 && Math.Abs(sh["spoil3"] - -6) < 1e-9, "one-shot chain: three fires, the re-armed alarm moved to its vanilla time");
        // fruit: the daily step at 21 adds a 10 h timeout (fires at 31 < 52, before the next daily at 45), which removes nothing; a not-allowed alarm never fires or moves
        live.Clear(); sh.Clear(); order.Clear();
        bool added = false;
        live.Add(new FakeAlarm { Key = "grow", Left = 17, Period = 24, Allowed = true, OnFire = delegate(CloudedCore.CatchUpAlarm a) { if (!added) { added = true; live.Add(new FakeAlarm { Key = "timeout", Left = 10, Period = 0, Allowed = true }); } } });
        live.Add(new FakeAlarm { Key = "other", Left = 1, Period = 0, Allowed = false });
        Check(RunFake(live, 52, 100, sh, out capped, order) == 3 && string.Join(",", order.ToArray()) == "grow@21,timeout@31,grow@45" && !sh.ContainsKey("other"), "an alarm added by a fire counts from that fire; not-allowed alarms untouched");
        // a fire that removes another allowed alarm: it drops out (no fire, no move)
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "a", Left = 1, Period = 0, Allowed = true, OnFire = delegate(CloudedCore.CatchUpAlarm a) { live.RemoveAll(delegate(FakeAlarm x) { return x.Key == "b"; }); } });
        live.Add(new FakeAlarm { Key = "b", Left = 5, Period = 0, Allowed = true });
        Check(RunFake(live, 10, 100, sh, out capped, order) == 1 && sh.Count == 0, "an alarm removed by a fire drops out");
        // not yet due: moved earlier by dt (vanilla set it dt ago); repeating non-day alarm counts from when it was set
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "late", Left = 40, Period = 0, Allowed = true });
        live.Add(new FakeAlarm { Key = "honey", Left = 6, Period = 6, Allowed = true });
        Check(RunFake(live, 13, 100, sh, out capped, order) == 2 && Math.Abs(sh["late"] - -13) < 1e-9 && Math.Abs(sh["honey"] - -1) < 1e-9, "one-shot moved by dt; a 6 h repeat fires at 6 and 12, next at 18 (5 h left)");
        // cap: stops, reports capped, due alarms are not moved
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "tick", Left = 0.5, Period = 0.5, Allowed = true });
        Check(RunFake(live, 24, 10, sh, out capped, order) == 10 && capped && sh.Count == 0, "capped at 10 fires, nothing moved");
        Check(RunFake(live, 0, 10, sh, out capped, order) == 0 && !capped, "no elapsed time: nothing");
        // docs/376 GC-9 once: a parked daily alarm (GalleryShop sale at 0:00) over 52 h fires once, then sits at vanilla's next 0:00, not moved
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "sale", Left = 12, Period = 24, Allowed = true, Once = true });
        Check(RunFake(live, 52, 100, sh, out capped, order) == 1 && string.Join(",", order.ToArray()) == "sale@16" && sh.Count == 0, "once: daily alarm fires once over two days, phase kept");
        // once one-shot chain (fish tank dirt re-arms itself): the first fires, the one it sets stays as EA set it (counts from now)
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "dirt0", Left = 3, Period = 0, Allowed = true, Once = true, OnFire = delegate(CloudedCore.CatchUpAlarm a) { live.Add(new FakeAlarm { Key = "dirt1", Left = 3, Period = 0, Allowed = true, Once = true }); } });
        Check(RunFake(live, 30, 100, sh, out capped, order) == 1 && string.Join(",", order.ToArray()) == "dirt0@3" && !sh.ContainsKey("dirt1"), "once: a one-shot chain fires one link; the re-armed alarm is left alone");
        // once next to a replayed alarm: the replay still runs every period; the once repeat moves to vanilla's phase
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "honey", Left = 6, Period = 6, Allowed = true });
        live.Add(new FakeAlarm { Key = "sign", Left = 4, Period = 4, Allowed = true, Once = true });
        Check(RunFake(live, 13, 100, sh, out capped, order) == 3 && string.Join(",", order.ToArray()) == "sign@4,honey@6,honey@12" && Math.Abs(sh["sign"] - -1) < 1e-9, "once: 4 h repeat fires once, next at 16 (3 h left)");
        // not due within dt: no fire, moved like any parked alarm
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "late", Left = 40, Period = 0, Allowed = true, Once = true });
        Check(RunFake(live, 13, 100, sh, out capped, order) == 0 && Math.Abs(sh["late"] - -13) < 1e-9, "once: not due, moved by dt");
        Check(Math.Abs(CloudedCore.CatchUpFirst(17, 24, 0, 52) - 21) < 1e-9 && Math.Abs(CloudedCore.CatchUpFirst(4, 24, 0, 52) - 8) < 1e-9 && Math.Abs(CloudedCore.CatchUpFirst(20, 24, 0, 52) - 24) < 1e-9 && Math.Abs(CloudedCore.CatchUpFirst(3, 0, 10, 52) - 13) < 1e-9, "first fire: day phase kept, at 24 not 0; one-shot from its set time");
    }

    // docs/370 sec. 49: root creation detector
    static void CreateDetect()
    {
        int max = 600;
        Check(CloudedCore.CreateVerdict(true, false, true, 0x42, true, 1, max) == CloudedCore.kCdHit, "create: placed on a clouded lot = hit");
        Check(CloudedCore.CreateVerdict(true, true, true, 0x42, true, 1, max) == CloudedCore.kCdDrop, "create: our own page-in / replay / spawn op never reports");
        Check(CloudedCore.CreateVerdict(true, false, true, 0x42, false, 1, max) == CloudedCore.kCdClear, "create: loaded lot = clear");
        Check(CloudedCore.CreateVerdict(true, false, true, 0, true, 1, max) == CloudedCore.kCdClear, "create: not on a lot = clear");
        Check(CloudedCore.CreateVerdict(true, false, false, 0, false, 5, max) == CloudedCore.kCdWait, "create: not placed yet = wait");
        Check(CloudedCore.CreateVerdict(true, false, false, 0, false, max, max) == CloudedCore.kCdDrop, "create: never placed by maxAge = drop");
        Check(CloudedCore.CreateVerdict(false, false, true, 0x42, true, 1, max) == CloudedCore.kCdDrop, "create: destroyed = drop");
        Check(CloudedCore.VectorVerdict(-1, 9, 3, 0) == 0, "vector: first look is the baseline");
        Check(CloudedCore.VectorVerdict(5, 5, 0, 0) == 0 && CloudedCore.VectorVerdict(5, 4, 0, 0) == 0, "vector: same or lower count = nothing");
        Check(CloudedCore.VectorVerdict(5, 6, 1, 0) == 1 && CloudedCore.VectorVerdict(5, 6, 1, 2) == 1, "vector: new script objects reported (Sims or not)");
        Check(CloudedCore.VectorVerdict(5, 6, 0, 0) == 2, "vector: a rise with no script object and no Sim = native-only create");
        Check(CloudedCore.VectorVerdict(5, 6, 0, 1) == 0, "vector: a rise explained by a Sim walking on is not a create");
        string[] ty = { "Ts3Fixes.Fixes+CdHooks", "Sims3.SimIFace.Simulator", "Sims3.Gameplay.GlobalFunctions", "Sims3.Gameplay.Objects.Spawners.WeatherStone", "X" };
        string[] me = { "CreateHook", "CreateObject", "CreateObjectOutOfWorld", "TrySpawn", "Y" };
        Check(CloudedCore.CreatorOf(ty, me) == "Sims3.Gameplay.Objects.Spawners.WeatherStone.TrySpawn", "creator: first frame below the plumbing");
        Check(CloudedCore.CreatorOf(new[] { "Sims3.SimIFace.Objects", null }, new[] { "Clone", null }) == "unknown", "creator: only plumbing = unknown");
        Check(CloudedCore.CreatorOf(new[] { "Sims3.SimIFace.SimulatorX" }, new[] { "M" }) == "Sims3.SimIFace.SimulatorX.M", "creator: plumbing matched by whole type name");
        Check(CloudedCore.CreatorOf(new[] { "NRaas.Mod Thing" }, new[] { "Make" }) == "NRaas.Mod_Thing.Make", "creator: one token");
        Dictionary<string, int> d = new Dictionary<string, int>();
        Check(CloudedCore.FirstN(d, "k", 2) && CloudedCore.FirstN(d, "k", 2) && !CloudedCore.FirstN(d, "k", 2) && d["k"] == 3, "light logging: first N lines, every sighting counted");
        Check(CloudedCore.CreateKey("Stairs", "unknown", "vector") == "Stairs unknown vector", "seen key: three tokens");
        Check(CloudedCore.CreateLine(0x1Aul, "WeatherStone", "A.B", "managed", "play") == "clouded-create: lot=0x000000000000001A class=WeatherStone creator=A.B path=managed phase=play", "create line keys");
        Check(CloudedCore.CreateSummary("10min", 4, 2, 1, 1, 0, 3, "a x3").StartsWith("clouded-create: summary when=10min total=4 keys=2 lots=1 pageins=1 pending=0 dropped=3 top=a x3"), "summary line keys");
    }

    static CloudedCore.LotFacts RcClear()
    {
        CloudedCore.LotFacts f = new CloudedCore.LotFacts();
        f.WorldLot = f.ActiveLot = f.HouseholdHome = f.HouseholdProperty = f.Houseboat = f.Occupied = f.SimsOn = f.HouseholdNear = f.SelectedNear = 0;
        f.SimRefers = f.ScriptRefers = f.ObjectsInUse = f.OpenInteractions = f.PendingRoutes = 0;
        f.HouseholdKnown = 1; f.ObjectsScanned = 1; f.Objects = 40;
        return f;
    }

    // docs/376 GC-1: behaviour classifier (clouded = away, §11) and the GenericLift switch of ClassifyHooks
    static CloudedCore.Behaviour B(CloudedCore.BehaviourFacts f) { return CloudedCore.BehaviourOf(f); }
    static void Generic()
    {
        CloudedCore.HookLevel cc = new CloudedCore.HookLevel("GalleryShopPedestal", false, 0, 1, false);
        CloudedCore.GenericLift = false;
        CloudedCore.HookResult h = C(new[] { cc, EA("GameObjectBase") });
        Check(h.Pins && h.Key == "unknown scope GalleryShopPedestal" && !h.Foreign, "generic off: a non-catalogue OnStartup class pins (today)");
        CloudedCore.GenericLift = true;
        h = C(new[] { cc, EA("GameObjectBase") });
        Check(!h.Pins && h.Foreign, "generic on: the unknown-scope pin is dropped and the object goes to BehaviourOf");
        h = C(new[] { new CloudedCore.HookLevel("ModRabbitHole", false, 0, 1, false), EA("RabbitHole") });
        Check(h.Pins && h.Hook == "H7" && h.Foreign, "generic on: identity rules still apply to a foreign class (rabbit hole pins)");
        h = C(new[] { EAi("Lamp") });
        Check(!h.Foreign, "generic on: a catalogue class is never foreign");
        CloudedCore.GenericLift = false;

        CloudedCore.BehaviourFacts f = new CloudedCore.BehaviourFacts();
        Check(!B(f).Pins && B(f).Bucket == CloudedCore.kBhStatic, "no behaviour: STATIC, clouds");
        Check(B(null).Pins && B(null).Bucket == CloudedCore.kBhUnreadable, "null facts fail closed");
        f = new CloudedCore.BehaviourFacts(); f.Unreadable = true; f.Why = "timer target";
        Check(B(f).Pins && B(f).Why == "unreadable timer target", "unreadable fails closed");
        f = new CloudedCore.BehaviourFacts(); f.Household = true; f.Unreadable = true;
        Check(B(f).Bucket == CloudedCore.kBhHousehold && B(f).Pins, "household first, always held");
        f = new CloudedCore.BehaviourFacts(); f.Busy = true; f.AlarmsKnown = 1; f.CatchUpOn = true;
        Check(B(f).Bucket == CloudedCore.kBhBusy && B(f).Pins, "busy before alarms");
        f = new CloudedCore.BehaviourFacts(); f.Listeners = 2; Check(B(f).Bucket == CloudedCore.kBhListener && B(f).Pins, "listener pins");
        f = new CloudedCore.BehaviourFacts(); f.WorldEvent = "sOnWorldQuitEventHandler"; Check(B(f).Bucket == CloudedCore.kBhListener && B(f).Pins, "world event pins");
        f = new CloudedCore.BehaviourFacts(); f.TaskField = "mDealer"; Check(B(f).Bucket == CloudedCore.kBhTask && B(f).Pins, "task pins");
        f = new CloudedCore.BehaviourFacts(); f.StaticRef = "Mod.Cache.sObjs";
        Check(!B(f).Pins, "a static ref does not pin a born mark (the object never existed for the mod)");
        f.Recloud = true; Check(B(f).Bucket == CloudedCore.kBhStaticRef && B(f).Pins, "a static ref pins a re-cloud");
        f = new CloudedCore.BehaviourFacts(); f.AlarmsOut = 1; f.AlarmsKnown = 3; f.CatchUpOn = true;
        Check(B(f).Bucket == CloudedCore.kBhTimedOut && B(f).Pins, "an alarm reaching outside pins even with catch-up alarms");
        f = new CloudedCore.BehaviourFacts(); f.AlarmsLocal = 1; Check(B(f).Bucket == CloudedCore.kBhTimedLocal && B(f).Pins, "local alarm pins with alarm park off");
        f.ParkOn = true; Check(B(f).Bucket == CloudedCore.kBhTimedLocal && !B(f).Pins && B(f).Why == "park", "GC-9: local alarm parks with alarm park on");
        f.AlarmsOut = 1; Check(B(f).Bucket == CloudedCore.kBhTimedOut && B(f).Pins, "GC-9: an out-reaching alarm pins even with park on");
        Reach();
        f = new CloudedCore.BehaviourFacts(); f.AlarmsKnown = 1; f.CatchUpOn = true;
        Check(B(f).Bucket == CloudedCore.kBhTimedKnown && !B(f).Pins, "catch-up alarm with catch-up on: clouds");
        f.CatchUpOn = false; Check(B(f).Pins, "catch-up alarm with catch-up off: pins");
        Check(CloudedCore.BehaviourLine("A.B", "Mod", B(f)) == "cloudedgeneric: type=A.B asm=Mod bucket=TIMED-KNOWN pin=catch-up off (1)", "behaviour line shape");
        Check(CloudedCore.LotLocalEvent("OnHandToolMovementCallback") && CloudedCore.LotLocalEvent("sOnObjectPlacedInLotEventHandler"), "lot-local events");
        Check(!CloudedCore.LotLocalEvent("sOnWorldLoadFinishedEventHandler") && !CloudedCore.LotLocalEvent("OnRoutingEventCallback") && !CloudedCore.LotLocalEvent(null), "world-wide events are not lot-local");
        Check(!CloudedCore.LotLocalEvent("sOnObjectLotUpdateEventHandler") && !CloudedCore.LotLocalEvent("sOnLotTypeChangedEventHandler") && !CloudedCore.LotLocalEvent("sOnLotBoundsChangedEventHandler"), "I-670-12: unfiltered lot events pin");
    }

    // docs/376 §11.2 GC-9: static reach of an alarm callback
    static void Reach()
    {
        string why;
        Check(CloudedCore.ReachOf("stsfld", "Mod.Cache", "sAll", false, out why) == CloudedCore.kReachOut && why == "static write Mod.Cache::sAll", "static store is out");
        Check(CloudedCore.ReachOf("call", "Sims3.Gameplay.CAS.Household", "ModifyFamilyFunds", false, out why) == CloudedCore.kReachOut, "household funds are out");
        Check(CloudedCore.ReachOf("call", "Sims3.Gameplay.Actors.Sim+Placeholder", "X", false, out why) == CloudedCore.kReachOut, "nested Sim types are out");
        Check(CloudedCore.ReachOf("call", "Sims3.UI.StyledNotification", "Show", false, out why) == CloudedCore.kReachOut, "notifications are out");
        Check(CloudedCore.ReachOf("call", "Sims3.Gameplay.Utilities.AlarmManager", "get_Global", false, out why) == CloudedCore.kReachOut, "global alarms are out");
        Check(CloudedCore.ReachOf("call", "Sims3.Gameplay.Utilities.AlarmManager", "RemoveAlarm", false, out why) == CloudedCore.kReachLeaf, "own alarm manager is local");
        Check(CloudedCore.ReachOf("call", "Sims3.Gameplay.Queries", "GetObjects", true, out why) == CloudedCore.kReachLeaf && CloudedCore.ReachOf("call", "Sims3.Gameplay.Queries", "GetObjects", false, out why) == CloudedCore.kReachOut, "query of one lot is local, a world query is out");
        Check(CloudedCore.ReachOf("call", "System.Collections.Generic.List`1", "Add", false, out why) == CloudedCore.kReachLeaf && CloudedCore.ReachOf("call", "Sims3.Gameplay.Abstracts.GameObject", "Destroy", false, out why) == CloudedCore.kReachLeaf, "BCL and GameObject are leaves");
        Check(CloudedCore.ReachOf("call", "Sims3.Store.Objects.GalleryShopBase", "DoSale", false, out why) == CloudedCore.kReachFollow, "own object code is followed");
        Check(CloudedCore.ReachOf("call", null, "token", false, out why) == CloudedCore.kReachOut, "unresolved is out");
        // walk: a -> b (follow) -> List.Add (leaf) = local; a -> c -> Household = out; cycles visit once; unreadable and cap fail closed
        Dictionary<string, List<CloudedCore.ReachRef>> g = new Dictionary<string, List<CloudedCore.ReachRef>>();
        g["a"] = new List<CloudedCore.ReachRef> { R("call", "Obj.T", "b", "b"), R("call", "Obj.T", "a", "a") };
        g["b"] = new List<CloudedCore.ReachRef> { R("call", "System.Collections.Generic.List`1", "Add", null), R("call", "Obj.T", "a", "a") };
        g["c"] = new List<CloudedCore.ReachRef> { R("call", "Obj.T", "d", "d") };
        g["d"] = new List<CloudedCore.ReachRef> { R("call", "Sims3.Gameplay.CAS.Household", "get_ActiveHousehold", null) };
        g["e"] = new List<CloudedCore.ReachRef> { R("call", "Obj.T", "x", "x") };
        CloudedCore.ReachRefs refs = delegate(object m) { List<CloudedCore.ReachRef> l; return g.TryGetValue((string)m, out l) ? l : null; };
        Check(CloudedCore.ReachWalk("a", refs, 4, 64) == null, "walk: local graph with a cycle is local");
        Check(CloudedCore.ReachWalk("c", refs, 4, 64) == "reaches Sims3.Gameplay.CAS.Household::get_ActiveHousehold", "walk: a callee reaching the household is out");
        Check(CloudedCore.ReachWalk("e", refs, 4, 64) == "unreadable x", "walk: unreadable callee is out");
        Check(CloudedCore.ReachWalk("c", refs, 0, 64) == "walk cap at Obj.T::d", "walk: depth cap is out");
        Check(CloudedCore.ReachWalk("a", refs, 4, 1) == "walk cap at Obj.T::b", "walk: method cap is out");
        // class init check (static ctor risk of the M4 static scan): fake Mono memory
        Dictionary<int, int> mem = new Dictionary<int, int>();
        CloudedCore.ReadWord rd = delegate(int a) { int v; return mem.TryGetValue(a, out v) ? v : 0; };
        int T = 0x100000, K = 0x200000, I = 0x300000, V = 0x400000;
        mem[T] = K; mem[T + 4] = 0x12 << 16; mem[K + 0xB8] = I; mem[I] = 1; mem[I + 4] = 0; mem[I + 8] = V; mem[V + 0x18] = 2;
        Check(CloudedCore.MonoClassInit(T, rd) == 1, "class init: vtable in domain 1 initialized = ran");
        mem[V + 0x18] = 0; Check(CloudedCore.MonoClassInit(T, rd) == 0, "class init: vtable without the flag = never ran");
        mem[I + 8] = 0; Check(CloudedCore.MonoClassInit(T, rd) == 0, "class init: no vtable = never ran");
        mem[K + 0xB8] = 0; Check(CloudedCore.MonoClassInit(T, rd) == 0, "class init: no runtime info = never ran");
        mem[K + 0xB8] = I; mem[I] = 99; Check(CloudedCore.MonoClassInit(T, rd) == -1, "class init: too many domains = unknown");
        mem[I] = 1; mem[T + 4] = 0x15 << 16; Check(CloudedCore.MonoClassInit(T, rd) == -1, "class init: generic instance = unknown");
        mem[T + 4] = 0x12 << 16; mem[T] = 0x20; Check(CloudedCore.MonoClassInit(T, rd) == -1 && CloudedCore.MonoClassInit(0, rd) == -1, "class init: pointer outside user space = unknown");
        Check(CloudedCore.AlarmRead("FishTank.OnIncreaseDirtiness") == 1 && CloudedCore.AlarmRead("ConsignmentRegister.OnDailyAlarm") == -1 && CloudedCore.AlarmRead("Mod.X") == 0, "read verdicts");
    }
    static CloudedCore.ReachRef R(string op, string type, string member, string callee) { CloudedCore.ReachRef r = new CloudedCore.ReachRef(); r.Op = op; r.Type = type; r.Member = member; r.Callee = callee; return r; }

    static void Main()
    {
        Generic();
        // EA's Lot.UpdateVirtualResidentialSlots formula at the mark (bp-publicroom c1205c10)
        Check(CloudedCore.AptSlots(true, true, true, false) && CloudedCore.AptSlots(true, true, false, true), "apt slots: residential + PublicRoomMarker + NPC door or elevator");
        Check(!CloudedCore.AptSlots(true, true, false, false), "apt slots: marker without NPC door or elevator = not an apartment unit (EA clears the flag)");
        Check(!CloudedCore.AptSlots(false, true, true, true) && !CloudedCore.AptSlots(true, false, true, true), "apt slots: community lot or no marker = none");
        Check(CloudedCore.Decide(Clear()) == CloudedCore.kCloudable, "a clear community lot is cloudable");
        // docs/370 §27: replayed pins lift only under their condition; every other pin stays
        Check(CloudedCore.PinLifted("world builder data", true, false) && !CloudedCore.PinLifted("world builder data", false, true), "world builder data lifts only when HasData was seen");
        Check(CloudedCore.PinLifted("Counter", false, false) && CloudedCore.PinLifted("MooringPost", false, false) && CloudedCore.PinLifted("TV", false, false), "fixup replays lift always");
        Check(CloudedCore.PinLifted("ObjectSpawner", false, true) && !CloudedCore.PinLifted("ObjectSpawner", true, false), "spawner lifts only when quiet");
        Check(!CloudedCore.PinLifted("rabbit hole", true, true) && !CloudedCore.PinLifted("Vehicle", true, true) && !CloudedCore.PinLifted("TombRoomMarker", true, true) && !CloudedCore.PinLifted(null, true, true), "other pins stay");
        Check((CloudedCore.kFlagWbData & 6) == 0, "world-builder flag does not overlap vacant/refill");
        Check(CloudedCore.Decide(new CloudedCore.LotFacts()) == CloudedCore.kUnknownFact, "all unknown = must load");
        Check(CloudedCore.Decide(null) == CloudedCore.kUnknownFact, "null facts = must load");

        // every single fact: unknown refuses, yes refuses with its own reason
        string[] names = { "ActiveLot", "HouseholdHome", "HouseholdProperty", "Houseboat", "SimsOn", "HouseholdNear", "CameraNear", "SimRefers",
            "ScriptRefers", "FutureWorld", "Residential", "Occupied", "PurchasableVenue", "UntaggedVenue", "TombOrShell" };
        int[] reasons = { CloudedCore.kActive, CloudedCore.kHome, CloudedCore.kHouseholdProperty, CloudedCore.kHouseboat, CloudedCore.kSimsOn,
            CloudedCore.kHouseholdNear, CloudedCore.kCameraNear, CloudedCore.kSimRefers, CloudedCore.kScriptRefers, CloudedCore.kFutureWorld, CloudedCore.kResidential,
            CloudedCore.kOccupied, CloudedCore.kPurchasable, CloudedCore.kUntaggedVenue, CloudedCore.kTombOrShell };
        for (int i = 0; i < names.Length; i++)
        {
            foreach (int v in new int[] { 1, -1, 2 })
            {
                CloudedCore.LotFacts f = Clear();
                typeof(CloudedCore.LotFacts).GetField(names[i]).SetValue(f, v);
                int want = v == 1 ? reasons[i] : CloudedCore.kUnknownFact;
                Check(CloudedCore.Decide(f) == want, names[i] + "=" + v + " gives " + CloudedCore.Name(CloudedCore.Decide(f)));
            }
        }

        CloudedCore.LotFacts g = Clear(); g.WorldLot = 1; Check(CloudedCore.Decide(g) == CloudedCore.kWorldLot, "world lot");
        g = Clear(); g.WorldLot = -1; Check(CloudedCore.Decide(g) == CloudedCore.kUnknownFact, "world lot unknown");
        g = Clear(); g.HouseholdKnown = 0; Check(CloudedCore.Decide(g) == CloudedCore.kNoHousehold, "no active household = must load");
        g = Clear(); g.HouseholdKnown = -1; Check(CloudedCore.Decide(g) == CloudedCore.kUnknownFact, "household unknown");
        g = Clear(); g.ObjectsScanned = 0; Check(CloudedCore.Decide(g) == CloudedCore.kUnknownFact, "objects not scanned");
        g = Clear(); g.Objects = -1; Check(CloudedCore.Decide(g) == CloudedCore.kUnknownFact, "object count unknown");
        g = Clear(); g.Objects = 0; Check(CloudedCore.Decide(g) == CloudedCore.kNoObjects, "empty lot has nothing to skip");
        g = Clear(); g.PinnedObject = "rabbit hole"; Check(CloudedCore.Decide(g) == CloudedCore.kPinned, "pinned object");
        // household rules win over contents: the active lot with a pin reports the active lot
        g = Clear(); g.ActiveLot = 1; g.PinnedObject = "x"; Check(CloudedCore.Decide(g) == CloudedCore.kActive, "household reason first");

        Check(CloudedCore.PinClass("ParkingSpace") && CloudedCore.PinClass("Counter") && !CloudedCore.PinClass("Chair") && !CloudedCore.PinClass(null), "pin classes");
        Check(!CloudedCore.PinClass("Mailbox"), "Mailbox pin lifted (P6: cloudedborn CbPageIn replays its world-start prune)");
        Check(Math.Abs(CloudedCore.EstimateMs(100) - 85) < 0.001 && CloudedCore.EstimateMs(-1) == 0, "estimate");
        for (int r = 0; r < CloudedCore.kReasonCount; r++) Check(!CloudedCore.Name(r).StartsWith("reason "), "name of reason " + r);
        Check(CloudedCore.Name(CloudedCore.kReasonCount).StartsWith("reason "), "reason count matches the names");

        // lever 1 venues (docs/370 §43): rule 14 lifted only with venues on and a known non-resort; untagged lots never
        g = Clear(); g.PurchasableVenue = 1; g.Resort = 0;
        Check(CloudedCore.Decide(g, false) == CloudedCore.kPurchasable && CloudedCore.Decide(g, false, false) == CloudedCore.kPurchasable, "venue refused with venues off");
        Check(CloudedCore.Decide(g, false, true) == CloudedCore.kCloudable, "tagged venue cloudable with venues on");
        g.Resort = 1; Check(CloudedCore.Decide(g, false, true) == CloudedCore.kPurchasable, "resort stays must-load");
        g.Resort = -1; Check(CloudedCore.Decide(g, false, true) == CloudedCore.kPurchasable, "resort unknown = must load");
        g = Clear(); g.PurchasableVenue = 1; g.Resort = 0; g.PinnedObject = "rabbit hole"; Check(CloudedCore.Decide(g, false, true) == CloudedCore.kPinned, "venue with a rabbit hole stays pinned");
        g = Clear(); g.UntaggedVenue = 1; Check(CloudedCore.Decide(g, true, true) == CloudedCore.kUntaggedVenue, "untagged venue never lifted");
        g = Clear(); g.PurchasableVenue = 1; g.Resort = 0; g.SimsOn = 1; Check(CloudedCore.Decide(g, false, true) == CloudedCore.kSimsOn, "venue lift keeps the Sim rules");
        g = Clear(); g.PurchasableVenue = 1; g.Resort = 0;
        Check(!CloudedCore.AllReasons(g, false, true).Contains(CloudedCore.kPurchasable) && CloudedCore.AllReasons(g, false, false).Contains(CloudedCore.kPurchasable), "AllReasons follows the venue lift");
        Check(CloudedCore.kApiVersion == 19, "api version 19");
        {   // docs/370 §55: the masks of each row word are pairwise disjoint and cover the word
            uint[] fm = { CloudedCore.kFlagForeign, CloudedCore.kFlagVacant, CloudedCore.kFlagRefill, CloudedCore.kFlagWbData, CloudedCore.kFlagKeeps,
                CloudedCore.kFlagProxy, CloudedCore.kFlagProxyKinds, CloudedCore.kFlagProxyWStart, CloudedCore.kFlagProxyWEnd, CloudedCore.kFlagPaged, CloudedCore.kFlagVenueMask };
            uint[] xm = { CloudedHouseboatsCore.kUnitMask, CloudedWorldTypes.kRowCwt, CloudedWorldTypes.kRowPick, CloudedWorldTypes.kRowNotEmpty,
                CloudedWorldTypes.kRowCeSpawner, (uint)CloudedWorldTypes.kRowCostMax << 8, CloudedCore.kExtAdvKeys };
            foreach (uint[] w in new uint[][] { fm, xm })
            {
                uint cover = 0; bool disjoint = true;
                foreach (uint m in w) { disjoint &= m != 0 && (cover & m) == 0; cover |= m; }
                Check(disjoint && cover == 0xFFFFFFFFu, "row word masks pairwise disjoint and cover 32 bits (docs/370 §55)");
            }
            Check(CloudedHouseboatsCore.UnitBits(CloudedHouseboatsCore.kMaxUnits) == CloudedHouseboatsCore.kUnitMask, "unit cap fills the unit field");
        }

        // docs/370 §47 B3: EA's untagged venue count (Lot.UpdateCommercialMetaAutonomyType) on synthetic object sets, EA's tunables
        long[] thr = new long[CloudedCore.kTCount];
        thr[CloudedCore.kTGraveyard] = 4; thr[CloudedCore.kTMausoleum] = 1; thr[CloudedCore.kTGym] = 6; thr[CloudedCore.kTLibrary] = 4; thr[CloudedCore.kTArt] = 10;
        thr[CloudedCore.kTPool] = 1; thr[CloudedCore.kTBeach] = 1; thr[CloudedCore.kTPark] = 1; thr[CloudedCore.kTFishing] = 1; thr[CloudedCore.kTBigPark] = 10;
        // { kind, count, kind, count, ... } -> expected type
        int[][] sets = {
            new int[] { },                                                                   // empty: expecting people
            new int[] { CloudedCore.kCGraveyard, 4 }, new int[] { CloudedCore.kCGraveyard, 3 }, new int[] { CloudedCore.kCMausoleum, 1 },
            new int[] { CloudedCore.kCGraveyard, 4, CloudedCore.kCGym, 6 },                   // graveyard wins over gym
            new int[] { CloudedCore.kCGym, 6, CloudedCore.kCBookshelf, 4 }, new int[] { CloudedCore.kCBookshelf, 4, CloudedCore.kCArt, 10 },
            new int[] { CloudedCore.kCArt, 10, CloudedCore.kCPools, 1 }, new int[] { CloudedCore.kCArt, 9 },
            new int[] { CloudedCore.kCPools, 1, CloudedCore.kCBeach, 1 }, new int[] { CloudedCore.kCBeach, 1, CloudedCore.kCFishing, 1 },
            new int[] { CloudedCore.kCFishing, 1 }, new int[] { CloudedCore.kCFishing, 1, CloudedCore.kCPark, 1 },    // a park object turns fishing into a park
            new int[] { CloudedCore.kCPark, 9 }, new int[] { CloudedCore.kCPark, 10 },
            new int[] { CloudedCore.kCPark, 3, CloudedCore.kCRabbitHole, 1 },                 // park with a rabbit hole: expecting people
            new int[] { CloudedCore.kCPark, 3, CloudedCore.kCRabbitHole, 1, CloudedCore.kCJobRabbitHole, 1 }, // ... with a job rabbit hole: empty
            new int[] { CloudedCore.kCJobRabbitHole, 2 },
        };
        int[] wantVt = { CloudedCore.kMtMiscExpecting, CloudedCore.kMtGraveyard, CloudedCore.kMtMiscExpecting, CloudedCore.kMtGraveyard, CloudedCore.kMtGraveyard,
            CloudedCore.kMtGym, CloudedCore.kMtLibrary, CloudedCore.kMtArtGallery, CloudedCore.kMtMiscExpecting, CloudedCore.kMtPool, CloudedCore.kMtBeach,
            CloudedCore.kMtFishing, CloudedCore.kMtSmallPark, CloudedCore.kMtSmallPark, CloudedCore.kMtBigPark, CloudedCore.kMtMiscExpecting,
            CloudedCore.kMtMiscEmpty, CloudedCore.kMtMiscEmpty };
        for (int i = 0; i < sets.Length; i++)
        {
            long[] c = new long[CloudedCore.kCCount];
            for (int j = 0; j + 1 < sets[i].Length; j += 2) c[sets[i][j]] = sets[i][j + 1];
            Check(CloudedCore.CountedVenueType(c, thr) == wantVt[i], "venue count set " + i + " gives " + wantVt[i]);
        }
        Check(CloudedCore.CountedVenueType(new long[3], thr) == -1, "venue count refuses a short count array");
        Check(CloudedCore.StoredVenue((uint)CloudedCore.kMtBigPark << CloudedCore.kFlagVenueShift | 8u | 2u) == CloudedCore.kMtBigPark && CloudedCore.StoredVenue(10u) == 0, "stored venue type bits 16-23");

        // §47 B4: EA's venue placement targets: a row whose type the world lacks pages its lot in; a present type does not, unless
        // EA never counts it present (parks, EP5-tag types); no lot id or the same lot twice adds nothing; bad input: page all (null)
        {
            List<ulong> t = CloudedCore.EpVenueTargets(new int[] { 10, 20, 30, 40, 50 }, new ulong[] { 0xA, 0xB, 0xC, 0, 0xA }, new int[] { 20, 30 }, new int[] { 30 });
            Check(t != null && t.Count == 2 && t[0] == 0xA && t[1] == 0xC, "ep venue targets: missing type and always-missing park, present type skipped, no id / repeat lot skipped");
            Check(CloudedCore.EpVenueTargets(new int[] { 10 }, new ulong[0], new int[0], new int[0]) == null && CloudedCore.EpVenueTargets(new int[] { 10 }, new ulong[] { 1 }, null, new int[0]) == null, "ep venue targets: bad input gives null (page all)");
            Check(CloudedCore.EpVenueTargets(new int[0], new ulong[0], new int[0], new int[0]).Count == 0, "ep venue targets: no row, no page-in");
        }

        // vacant homes later: only a known-vacant residential lot; occupied or unknown occupancy stays must-load
        g = Clear(); g.Residential = 1;
        Check(CloudedCore.Decide(g) == CloudedCore.kResidential && CloudedCore.Decide(g, true) == CloudedCore.kCloudable, "vacant home later");
        g.Occupied = 1; Check(CloudedCore.Decide(g, true) == CloudedCore.kResidential, "occupied home stays");
        g.Occupied = -1; Check(CloudedCore.Decide(g, true) == CloudedCore.kResidential, "occupancy unknown stays");
        g = Clear(); g.Residential = 1; g.ScriptRefers = 1; Check(CloudedCore.Decide(g, true) == CloudedCore.kScriptRefers, "script ref wins over vacant later");
        g = Clear(); g.Residential = 1; g.HouseholdHome = 1; Check(CloudedCore.Decide(g, true) == CloudedCore.kHome, "household home never later");
        g = Clear(); g.Residential = 1; g.PinnedObject = "x"; Check(CloudedCore.Decide(g, true) == CloudedCore.kPinned, "vacant home with pin stays");

        // O1 (docs/370 12.1): MailCarrier / NewspaperDelivery answer yes by default for every lot; that default must not refuse
        string[] mail = { "MailCarrier", "Service", "Object" }, news = { "NewspaperDelivery", "Service" }, other = { "Repo", "Service" };
        Check(CloudedCore.ServiceDefaultIgnored("MailCarrier") && CloudedCore.ServiceDefaultIgnored("NewspaperDelivery") && !CloudedCore.ServiceDefaultIgnored("Repo") && !CloudedCore.ServiceDefaultIgnored(null), "service defaults ignored: the two");
        Check(!CloudedCore.ServiceCounts(mail, false, true) && !CloudedCore.ServiceCounts(news, false, true), "default yes of MailCarrier / NewspaperDelivery does not count");
        Check(CloudedCore.ServiceCounts(mail, true, true) && CloudedCore.ServiceCounts(news, true, false), "an explicit request of those services still counts");
        Check(CloudedCore.ServiceCounts(other, false, true) && !CloudedCore.ServiceCounts(other, false, false), "other services answer as is");
        // a lot with only the two default services and nothing else: cloudable; fold as CldServiceRefers does
        bool refers = CloudedCore.ServiceCounts(mail, false, true) || CloudedCore.ServiceCounts(news, false, true) || CloudedCore.ServiceCounts(other, false, false);
        g = Clear(); g.ScriptRefers = refers ? 1 : 0;
        Check(CloudedCore.Decide(g) == CloudedCore.kCloudable, "lot with only default services decides cloudable");
        refers = refers || CloudedCore.ServiceCounts(other, true, true);
        g.ScriptRefers = refers ? 1 : 0; Check(CloudedCore.Decide(g) == CloudedCore.kScriptRefers, "a real service request refuses");

        // O2(a): the nine IRoleGiver classes pin their lot
        foreach (string rg in new string[] { "Piano", "ShoppingRegister", "BaristaBar", "ShowStage", "FutureFoodSynthesizer", "StylingStation", "TattooChair", "KissingBooth", "BotShopRegister" })
            Check(CloudedCore.PinClass(rg), "role giver pinned: " + rg);
        Check(!CloudedCore.PinClass("Chair") && !CloudedCore.PinClass("Stereo"), "role-giver pins do not widen");

        // AllReasons: every failing rule, same first answer as Decide
        g = Clear(); g.SimsOn = 1; g.Residential = 1; g.PinnedObject = "x";
        List<int> all = CloudedCore.AllReasons(g, false);
        Check(all.Count == 3 && all[0] == CloudedCore.kSimsOn && all[1] == CloudedCore.kResidential && all[2] == CloudedCore.kPinned, "all reasons listed in rule order");
        Check(all[0] == CloudedCore.Decide(g), "first reason = Decide");
        g = Clear(); g.Residential = 1; Check(CloudedCore.AllReasons(g, true).Count == 0, "vacant home later: no reason left");
        g = Clear(); g.CameraNear = -1; g.Objects = 0; all = CloudedCore.AllReasons(g, false);
        Check(all.Count == 2 && all[0] == CloudedCore.kUnknownFact && all[1] == CloudedCore.kNoObjects && all[0] == CloudedCore.Decide(g), "unknown fact and empty lot both named");
        g = Clear(); g.WorldLot = 1; Check(CloudedCore.AllReasons(g, false).Count == 1, "world lot stops at once");
        Check(CloudedCore.AllReasons(null, false)[0] == CloudedCore.kUnknownFact, "null facts: unknown");
        Check(CloudedCore.AllReasons(Clear(), false).Count == 0, "clear lot: no reasons");

        // lot rectangle distance: inside 0, edge distance, crossed corner order, rotated lot
        float[] xs = { 0, 20, 20, 0 }, zs = { 0, 0, 30, 30 };
        Check(CloudedCore.RectDist(xs, zs, 10, 10) == 0f, "rect inside");
        Check(Math.Abs(CloudedCore.RectDist(xs, zs, 25, 10) - 5) < 1e-4, "rect side");
        Check(Math.Abs(CloudedCore.RectDist(xs, zs, 23, 34) - 5) < 1e-4, "rect corner");
        float[] cx = { 0, 20, 0, 20 }, cz = { 0, 30, 30, 0 };
        Check(Math.Abs(CloudedCore.RectDist(cx, cz, 25, 10) - 5) < 1e-4 && CloudedCore.RectDist(cx, cz, 10, 10) == 0f, "rect crossed order");
        float[] rx = { 0, 10, 0, -10 }, rz = { -10, 0, 10, 0 };   // 45 degree diamond
        Check(CloudedCore.RectDist(rx, rz, 0, 0) == 0f && Math.Abs(CloudedCore.RectDist(rx, rz, 10, 10) - (float)Math.Sqrt(50)) < 1e-3, "rect rotated");
        // the rectangle is never farther than the P1 centre-minus-64 m rule for a 64 m lot
        float[] bx = { 0, 64, 64, 0 }, bz = { 0, 0, 64, 64 };
        Check(CloudedCore.RectDist(bx, bz, 300, 32) <= (float)Math.Sqrt(268 * 268) , "rect never farther than centre distance");

        // reload plan: same world file = born checked; changed or unknown = refill (never empty); lot gone = gone
        Check(CloudedCore.ReloadPlan(100, 7, 100, 7, true) == CloudedCore.kPlanBornChecked, "plan same file");
        Check(CloudedCore.ReloadPlan(100, 7, 101, 7, true) == CloudedCore.kPlanRefill, "plan size changed");
        Check(CloudedCore.ReloadPlan(100, 7, 100, 8, true) == CloudedCore.kPlanRefill, "plan time changed");
        Check(CloudedCore.ReloadPlan(0, 0, 0, 0, true) == CloudedCore.kPlanRefill, "plan unknown facts refill");
        Check(CloudedCore.ReloadPlan(100, 7, 100, 7, false) == CloudedCore.kPlanGone, "plan lot gone");
        // docs/370 §52 reader proxy: served families only, no lot with another pin, due windows before the reader
        Check(CloudedReaderProxyCore.ProxyLot(new[] { "rabbit hole" }) && CloudedReaderProxyCore.ProxyLot(new[] { "role giver", "BuildableShell", "resident vehicle" }), "proxy: served pins born");
        Check(!CloudedReaderProxyCore.ProxyLot(new[] { "rabbit hole", "Scrap" }) && !CloudedReaderProxyCore.ProxyLot(new string[0]) && !CloudedReaderProxyCore.ProxyLot(new[] { "urnstone" }), "proxy: other pin, none, urnstone stay");
        Check(!CloudedReaderProxyCore.ProxyLot(new[] { "vehicle owned elsewhere" }) && !CloudedReaderProxyCore.ProxyLot(new[] { "preferred vehicle" }), "proxy: non-resident vehicle readers stay pinned");
        Check(CloudedReaderProxyCore.Due(7.0, 9, 17, 120) && !CloudedReaderProxyCore.Due(6.9, 9, 17, 120) && CloudedReaderProxyCore.Due(12, 9, 17, 0), "proxy: due 120 min before, inside the window");
        Check(CloudedReaderProxyCore.Due(23.5, 0, 8, 60) && CloudedReaderProxyCore.Due(2, 22, 4, 0) && !CloudedReaderProxyCore.Due(5, 22, 4, 60), "proxy: windows over midnight");
        Check(!CloudedReaderProxyCore.Due(-1, 9, 17, 60) && !CloudedReaderProxyCore.InWindow(9, 9, 9), "proxy: bad clock, empty window");
        { double s, e; Check(CloudedReaderProxyCore.Cover(new double[] { 9, 12 }, new double[] { 17, 20 }, out s, out e) && s == 9 && e == 20, "proxy: cover two day windows"); }
        { double s, e; Check(CloudedReaderProxyCore.Cover(new double[] { 16, 10 }, new double[] { 2, 14 }, out s, out e) && s == 10 && e == 2, "proxy: cover a midnight window"); }
        { double s, e; Check(!CloudedReaderProxyCore.Cover(new double[] { 16, 1 }, new double[] { 4, 3 }, out s, out e) && !CloudedReaderProxyCore.Cover(new double[] { 9 }, new double[] { 9 }, out s, out e) && !CloudedReaderProxyCore.Cover(new double[0], new double[0], out s, out e), "proxy: whole day, empty, none keep the pin"); }
        { uint w = CloudedReaderProxyCore.EncodeWindow(9.1, 16.9); Check(CloudedReaderProxyCore.WindowStart(w) == 9 && CloudedReaderProxyCore.WindowEnd(w) == 17.25 && (w & 0x3F) == 0 && (w & (CloudedReaderProxyCore.kPxRabbitHole | CloudedReaderProxyCore.kPxRoleGiver | CloudedReaderProxyCore.kPxVehicle)) == 0, "proxy: window record superset, no flag overlap"); }
        // docs/370 §55: the proxy record sits in the reserved masks (kinds 6-8, window start 9-15, window end 16-22)
        Check((CloudedReaderProxyCore.kPxRabbitHole | CloudedReaderProxyCore.kPxRoleGiver | CloudedReaderProxyCore.kPxVehicle) == CloudedCore.kFlagProxyKinds, "§55 proxy kinds = kFlagProxyKinds");
        { uint ws = CloudedReaderProxyCore.EncodeWindow(24, -1), we = CloudedReaderProxyCore.EncodeWindow(0, 24), wa = CloudedReaderProxyCore.EncodeWindow(23.9, 23.9);
          Check(ws != 0 && (ws & ~CloudedCore.kFlagProxyWStart) == 0 && we != 0 && (we & ~CloudedCore.kFlagProxyWEnd) == 0
              && (wa & ~(CloudedCore.kFlagProxyWStart | CloudedCore.kFlagProxyWEnd)) == 0 && CloudedReaderProxyCore.WindowStart(ws) == 24 && CloudedReaderProxyCore.WindowEnd(we) == 24, "§55 proxy window in kFlagProxyWStart / kFlagProxyWEnd"); }
        // docs/370 §48: role givers pin only on community lots (EA fills roles there only); other hooks still pin
        Check(CloudedCore.ClassifyHooks(new[] { EA("Piano") }, new[] { "IRoleGiver" }, true, true, true, false, true).Pins, "Piano pins a community lot");
        Check(!CloudedCore.ClassifyHooks(new[] { EA("Piano") }, new[] { "IRoleGiver" }, true, true, true, false, false).Pins, "Piano on a residential lot: no pin");
        Check(!CloudedCore.ClassifyHooks(new[] { EA("BarProfessional") }, new[] { "IRoleGiver" }, true, true, true, false, false).Pins && CloudedCore.ClassifyHooks(new[] { EA("BarProfessional") }, new[] { "IRoleGiver" }, true, true, true, false, true).Pins, "BarProfessional: its H3 is replayed (§48 RP), so it pins as a role giver on a community lot only");
        // docs/370 §56 keep plan: rabbit holes and role givers load alone; children / parents follow; other pins refuse
        Check(CloudedCore.KeepKind("rabbit hole") && CloudedCore.KeepKind("role giver") && !CloudedCore.KeepKind("urnstone") && !CloudedCore.KeepKind(null), "keep kinds: rabbit hole, role giver only");
        bool[] kp = CloudedCore.KeepPlan(new[] { -1, -1, -1 }, new[] { true, false, false }, new[] { true, false, false });
        Check(kp != null && kp[0] && !kp[1] && !kp[2], "rabbit hole alone kept, the rest clouds");
        kp = CloudedCore.KeepPlan(new[] { -1, 0, -1 }, new[] { true, false, false }, new[] { true, false, false });
        Check(kp != null && kp[1] && !kp[2], "a child slotted on the kept object is kept");
        kp = CloudedCore.KeepPlan(new[] { 1, -1, -1 }, new[] { true, false, false }, new[] { true, false, false });
        Check(kp != null && kp[1] && !kp[2], "the parent of a kept object is kept");
        Check(CloudedCore.KeepPlan(new[] { -1, -1, -1 }, new[] { true, false, false }, new[] { true, true, false }) == null, "another pin on the lot refuses");
        Check(CloudedCore.KeepPlan(new[] { -1, 0, -1 }, new[] { true, false, false }, new[] { true, true, false }) != null, "a pinning child inside the set is fine");
        Check(CloudedCore.KeepPlan(new[] { -2, -1 }, new[] { true, false }, new[] { true, false }) == null, "a kept object linked off the lot refuses");
        Check(CloudedCore.KeepPlan(new[] { -1, -2 }, new[] { true, false }, new[] { true, false }) != null, "an off-lot link outside the set does not matter");
        Check(CloudedCore.KeepPlan(new[] { -1, 0 }, new[] { true, false }, new[] { true, false }) == null, "the whole lot kept = no gain, stays loaded");
        Check(CloudedCore.KeepPlan(new[] { -1, -1 }, new[] { false, false }, new[] { false, false }) == null, "no kept kind = no keep set");
        Check(CloudedCore.KeepPlan(new[] { -1 }, new[] { true, false }, new[] { true, false }) == null, "length mismatch refuses");
        // §31: architecture objects (Stairs, Pool) made before the page-in pair with the layer copy of the same class at the same spot
        {
            string St = "Sims3.Gameplay.Core.Stairs", Po = "Sims3.Gameplay.Pools.Pool";
            int[] r = CloudedCore.ArchTwins(new string[] { St, St, Po }, new float[] { 1, 0, 1, 5, 3, 5, 9, 0, 9 }, new int[] { 0, 1, 0 },
                new string[] { Po, St, St }, new float[] { 9, 0, 9.02f, 5, 3, 5, 1, 0, 1 }, new int[] { 0, 1, 0 });
            Check(r[0] == 2 && r[1] == 1 && r[2] == 0, "each layer copy pairs with its own spot");
            r = CloudedCore.ArchTwins(new string[] { St }, new float[] { 1, 0, 1 }, new int[] { 0 }, new string[] { St }, new float[] { 1.1f, 0, 1 }, new int[] { 0 });
            Check(r[0] == -1, "0.1 m away: no pair (differs)");
            r = CloudedCore.ArchTwins(new string[] { St }, new float[] { 1, 0, 1 }, new int[] { 0 }, new string[] { Po }, new float[] { 1, 0, 1 }, new int[] { 0 });
            Check(r[0] == -1, "other class at the spot: no pair");
            r = CloudedCore.ArchTwins(new string[] { St }, new float[] { 1, 0, 1 }, new int[] { 0 }, new string[] { St }, new float[] { 1, 0, 1 }, new int[] { 1 });
            Check(r[0] == -1, "other level: no pair");
            r = CloudedCore.ArchTwins(new string[] { St }, new float[] { 1, 0, 1 }, new int[] { 0 }, new string[] { St, St }, new float[] { 1, 0, 1, 1, 0, 1 }, new int[] { 0, 0 });
            Check(r[0] == 0 && r[1] == -1, "one pre-existing object pairs once (a second copy stays, differs)");
            r = CloudedCore.ArchTwins(new string[0], new float[0], new int[0], new string[] { St }, new float[] { 1, 0, 1 }, new int[] { 0 });
            Check(r[0] == -1, "no architecture object kept: nothing dropped");
        }
        // §38 G1: world-builder data of a dropped layer twin (world-file id) moves to the kept twin's id
        {
            var d = new Dictionary<string, Dictionary<int, string>> { { "Stairs", new Dictionary<int, string> { { 7, "hidden" } } }, { "Pool", new Dictionary<int, string> { { 8, "x" } } } };
            Check(CloudedCore.Rekey(d, 7, 70, false) == 1 && d["Stairs"].ContainsKey(7), "check pass counts, moves nothing");
            Check(CloudedCore.Rekey(d, 7, 70, true) == 1 && d["Stairs"][70] == "hidden" && !d["Stairs"].ContainsKey(7), "apply moves the entry to the kept id");
            Check(d["Pool"].Count == 1 && d["Pool"][8] == "x", "other ids untouched");
            d["Stairs"][9] = "a"; d["Stairs"][90] = "b";
            Check(CloudedCore.Rekey(d, 9, 90, false) == -1 && d["Stairs"][9] == "a", "kept id already has data: conflict, nothing moved");
            Check(CloudedCore.Rekey(d, 5, 50, true) == 0, "no data for the layer copy: nothing to move");
            Check(CloudedCore.Rekey<int, string>(null, 1, 2, true) == 0, "no data dictionary: 0");
        }
        // §30: a dock's houseboat hull and gangway pin (IP rerun3: born docks left houseboat homes without hull or port)
        Check(CloudedCore.PinClass("Houseboat") && CloudedCore.PinClass("Gangway"), "houseboat hull and gangway pin");
        Check(!CloudedCore.PinLifted("Houseboat", true, true) && !CloudedCore.PinLifted("Gangway", true, true), "houseboat pins never lifted");
        Check(CloudedCore.PinLifted("MooringPost", true, true), "mooring post lift stays");
        // §30: the check waits for the replay's destroyed data objects to leave the lot, then a hard cap
        Check(!CloudedCore.CheckAfterReplay(6, 1), "data object still on the lot: wait");
        Check(CloudedCore.CheckAfterReplay(6, 0), "no data object left: check");
        Check(!CloudedCore.CheckAfterReplay(2 * CloudedCore.kCheckMaxPasses, 1), "§41.6: 2x the cap with a data object left: still waiting (gapbc BP differs)");
        Check(CloudedCore.CheckAfterReplay(CloudedCore.kWbdMaxPasses, 1), "ceiling: checked anyway (caller logs wbd-pending)");
        // docs/370 §53 S3: a save never captures a page-in mid-check
        Check(CloudedCore.SaveDrainMore(false, 1, 0), "S3: a check pending at a normal save: wait a frame");
        Check(!CloudedCore.SaveDrainMore(false, 0, 0), "S3: nothing pending: save at once");
        Check(!CloudedCore.SaveDrainMore(true, 1, 0), "S3: travel save: no wait (CbStep stands still while travelling), forced");
        Check(!CloudedCore.SaveDrainMore(false, 1, CloudedCore.kSaveDrainFrames), "S3: wait ceiling: forced");
        Check(CloudedCore.SaveForceReplay(true, false), "S3: pending lot without its replay: replay before the save");
        Check(!CloudedCore.SaveForceReplay(true, true), "S3: replay already ran: not twice");
        Check(!CloudedCore.SaveForceReplay(false, false), "S3: lot gone from the world: nothing to replay");

        // slack bank (P2 fill): light ticks deposit at most 8 ms, a heavy tick empties the positive bank, debt stays
        double bank = 0;
        Check(!CloudedCore.SlackStep(ref bank, 10, 20) && Math.Abs(bank - 8) < 1e-9, "light tick deposits the 8 ms cap");
        Check(CloudedCore.SlackStep(ref bank, 30, 10) && Math.Abs(bank - 11) < 1e-9, "slack 3 ms, bank covers 10 ms");
        Check(!CloudedCore.SlackStep(ref bank, 40, 1) && bank == 0, "heavy tick: nothing starts, bank emptied");
        bank = -5; Check(!CloudedCore.SlackStep(ref bank, 50, 1) && bank == -5, "heavy tick keeps the debt");
        Check(!CloudedCore.SlackStep(ref bank, 25, 4) && Math.Abs(bank - 3) < 1e-9 && CloudedCore.SlackStep(ref bank, 25, 4), "light ticks repay the debt first");
        bank = CloudedCore.kSlackBankMaxMs; Check(CloudedCore.SlackStep(ref bank, 1, 1e9), "a lot past the bank's top starts once the bank is full");
        bank = 0; Check(!CloudedCore.SlackStep(ref bank, 0, 0), "no tick time = heavy");

        // mark facts: household, camera and active facts decided live; lot facts kept
        g = Clear(); g.HouseholdKnown = 0; g.CameraNear = 1; g.ActiveLot = 1;
        CloudedCore.MarkFacts(g); Check(CloudedCore.Decide(g) == CloudedCore.kCloudable, "mark facts: no household yet, cloudable on lot facts");
        g.SimsOn = 1; Check(CloudedCore.Decide(g) == CloudedCore.kSimsOn, "mark facts keep a Sim on the lot");
        g = Clear(); g.WorldLot = 1; CloudedCore.MarkFacts(g); Check(CloudedCore.Decide(g) == CloudedCore.kWorldLot, "mark facts leave a world lot");
        // docs/370 §48 B2: an apartment unit clouds whole only with the de-sim stub; a household building never
        g = Clear(); g.TombOrShell = 1; g.ApartmentUnit = 1; g.Residential = 1; g.Occupied = 1; Check(CloudedCore.Decide(g) == CloudedCore.kResidential, "apartment unit without the stub refused");
        g = Clear(); g.TombOrShell = 1; g.ApartmentUnit = 1; Check(CloudedCore.Decide(g) == CloudedCore.kTombOrShell, "vacant apartment unit without the stub refused");
        g.Residential = 1; g.Occupied = 1;
        g.DesimClear = 1; Check(CloudedCore.Decide(g) == CloudedCore.kCloudable, "NPC apartment unit with the stub cloudable");
        g.HouseholdHome = 1; Check(CloudedCore.Decide(g) == CloudedCore.kHome, "household apartment building stays loaded");
        g = Clear(); g.TombOrShell = 1; g.ApartmentUnit = 0; g.DesimClear = 1; Check(CloudedCore.Decide(g) == CloudedCore.kTombOrShell, "tomb room (not an apartment) stays refused");
        Check(CloudedCore.ClassifyHooks(new[] { EA("ElevatorInterior") }, new string[0], true, true, true).Pins && !CloudedCore.ClassifyHooks(new[] { EA("ElevatorInterior") }, new string[0], true, true, true, true, true).Pins, "apartment shell pin lifted only on a unit");
        Check(CloudedCore.ClassifyHooks(new[] { EA("Piano") }, new string[0], true, true, true, true, true).Pins, "unit lift keeps other pins");
        Check(!C(new[] { EA("TreasureChestEP10") }).Pins, "B1 chest replayed, not pinned");

        // class census: order-free, content-sensitive
        uint h1 = CloudedCore.ClassCensus(new List<string> { "A.Chair", "B.Table" }), h2 = CloudedCore.ClassCensus(new List<string> { "B.Table", "A.Chair" });
        Check(h1 == h2 && h1 != CloudedCore.ClassCensus(new List<string> { "A.Chair", "B.Table", "B.Table" }) && h1 != CloudedCore.ClassCensus(new List<string> { "A.ChairB.Table" }), "class census");

        // docs/370 §13: the rerun5 vacant census e0d1208f is Mailbox + TrashcanOutside (EnsureLotObjects' pair)
        Check(CloudedCore.ClassCensus(new List<string> { "Sims3.Gameplay.Core.Mailbox", "Sims3.Gameplay.Objects.Miscellaneous.TrashcanOutside" }) == 0xe0d1208fu, "census e0d1208f = Mailbox + TrashcanOutside");
        Check(CloudedCore.EnsureOnly(2, 2), "a lot of only EnsureLotObjects' objects: no gain");
        Check(!CloudedCore.EnsureOnly(3, 2), "one other object: the lot is worth a mark");
        Check(!CloudedCore.EnsureOnly(0, 0), "an empty lot is not ensure-only");
        // docs/370 §14 rerun6: the check waits for script init (lot queries saw 0 of 2 objects in the page-in call)
        Check(!CloudedCore.CheckReady(1, 2, 2), "the page-in pass itself is never checked (init runs in the next simulate pass)");
        Check(!CloudedCore.CheckReady(2, 0, 2), "objects not visible to lot queries yet: wait");
        Check(CloudedCore.CheckReady(2, 2, 2), "all objects visible after two passes: check");
        Check(CloudedCore.CheckReady(3, 3, 2), "more visible than native (a Sim walked on): check");
        Check(CloudedCore.CheckReady(CloudedCore.kCheckMaxPasses, 0, 2), "never visible: checked at the pass cap (logged as differs)");
        Check(!CloudedCore.CheckReady(CloudedCore.kCheckMaxPasses - 1, 0, 2), "below the cap: still waiting");
        Check(CloudedCore.ClassList(new List<string> { "B.Tv", "A.Bed", "B.Tv" }) == "Bed,Tvx2", "class list sorted, counted, short names");
        // docs/370 §23: rerun5 BP "mark blockers" was 471 chars and lost its sole-blocker tail at DiagLine's 470
        string blk = "cloudedborn: mark blockers world NewDowntownWorld " + new string('x', 400) + "| sole blocker: pinned object world builder data 1, ";
        List<string> pcs = CloudedCore.DiagPieces(blk, CloudedCore.kDiagMax);
        string joined = pcs[0];
        bool fit = pcs[0].Length <= CloudedCore.kDiagMax;
        for (int i = 1; i < pcs.Count; i++) { fit &= pcs[i].Length <= CloudedCore.kDiagMax && pcs[i].StartsWith("+ "); joined += pcs[i].Substring(2); }
        Check(pcs.Count == 2 && fit && joined == blk, "long mark line: every piece fits, the tail (sole blocker) survives");
        Check(CloudedCore.DiagPieces("short", CloudedCore.kDiagMax).Count == 1 && CloudedCore.DiagPieces("short", CloudedCore.kDiagMax)[0] == "short", "short line: one piece, unchanged");
        List<string> exact = CloudedCore.DiagPieces(new string('y', 470), 470);
        Check(exact.Count == 1, "470 chars exactly: one piece");
        List<string> three = CloudedCore.DiagPieces(new string('z', 1000), 470);
        Check(three.Count == 3 && three[1].Length == 470 && three[2] == "+ " + new string('z', 1000 - 470 - 468), "1000 chars: three pieces, nothing lost");
        // docs/370 §16: terrain ponds (LotPond) on a born lot are lot content, not foreign (rerun8 -7 on 3 pond lots)
        Check(CloudedCore.WorldContentOnly(1, 0, 1), "one pond only: world content");
        Check(CloudedCore.WorldContentOnly(4, 2, 2), "placeholders plus ponds: world content");
        Check(!CloudedCore.WorldContentOnly(3, 0, 2), "one object besides the ponds: foreign");
        Check(!CloudedCore.WorldContentOnly(0, 0, 0), "an empty lot is not world-content-only");
        Check(CloudedCore.WorldContentOnly(2, 2, 0) == CloudedCore.EnsureOnly(2, 2), "no ponds: same answer as EnsureOnly");
        // docs/370 §17: script spawns (rerun9: WeatherStone on 0xF57B0023FE0B9190) stay beside the layer when script sees them all
        Check(CloudedCore.KeepBeside(1, 0, 0, 1, false), "one WeatherStone (rerun9 game 1): kept, page in");
        Check(!CloudedCore.KeepBeside(2, 0, 0, 1, false), "a native object script does not see yet (rerun9 game 2): stays born on the first try");
        Check(CloudedCore.KeepBeside(5, 2, 2, 1, false), "placeholders, ponds and a spawn");
        Check(!CloudedCore.KeepBeside(0, 0, 0, 0, false), "an empty lot needs no keep");
        Check(CloudedCore.KeepBeside(3, 1, 2, 0, false) == CloudedCore.WorldContentOnly(3, 1, 2), "no spawns: same answer as WorldContentOnly");
        // docs/370 §22: rerun14 lot 0x0908001F397A8970 native 2 / script 1 (WeatherStone) for 20 min; 0x0908001D2809F2B0 native 3 / stone + pond
        Check(CloudedCore.KeepBeside(2, 0, 0, 1, true), "retry: a native-only object stays beside the layer (rerun14 stone lot)");
        Check(CloudedCore.KeepBeside(3, 0, 1, 1, true), "retry: stone, pond and a native-only object");
        Check(CloudedCore.KeepBeside(2, 0, 0, 2, true), "retry: all seen still pages in");
        Check(!CloudedCore.KeepBeside(1, 0, 0, 2, true), "retry: script sees more than native: stays born");
        Check(!CloudedCore.KeepBeside(0, 0, 0, 0, true), "retry: empty lot needs no keep");
        // §33: hidden objects as the lot holds them now, capped at the page-in count
        Check(CloudedCore.HiddenNow(2, 1 + 1 + 6 + 16, 1 + 6 + 16) == 1, "rerun19 stone lot: hidden 2 at the page-in, 1 now: counts 1 (objects 16/16, not 15)");
        Check(CloudedCore.HiddenNow(1, 1 + 26, 26) == 1, "hidden still there: unchanged");
        // §59 gape3 bp park: native 71 = 69 lot + kept stone + 1 Sim; the Sim leaves the count (was 70/69, census equal)
        Check(CloudedCore.CountNow(CloudedCore.NativeLessSims(71, 1), 0, 1, 0, 0, 70) == 69, "Sim on the lot: out of the count");
        Check(CloudedCore.NativeLessSims(-1, 2) == -1 && CloudedCore.NativeLessSims(1, 3) == 0, "unreadable stays -1, never below 0");
        Check(CloudedCore.HiddenNow(1, 2 + 26, 26) == 1, "a new native-only object after the page-in: not hidden, the count differs");
        Check(CloudedCore.HiddenNow(0, 1 + 26, 26) == 0, "nothing kept hidden: none subtracted");
        Check(CloudedCore.HiddenNow(2, 25, 26) == 0, "script sees more than native: none subtracted");
        Check(CloudedCore.HiddenNow(2, -1, 26) == 0, "unreadable native count: none subtracted");
        // §58: a first-try lag at Play (rc1i / rerun19: 14 vacant lots -7, each in on the 5 s retry) waits uncounted, up to the cap
        Check(CloudedCore.SettleWait(0, CloudedCore.kLagView), "script view behind the native list: wait, no failure");
        Check(CloudedCore.SettleWait(0, CloudedCore.kLagDestroy), "placeholders destroyed, still listed: wait, no failure");
        Check(CloudedCore.SettleWait(CloudedCore.kSettleMaxTries - 1, CloudedCore.kLagView), "last uncounted try still waits");
        Check(!CloudedCore.SettleWait(CloudedCore.kSettleMaxTries, CloudedCore.kLagDestroy), "cap reached: counted failure and backoff (the ceiling)");
        Check(!CloudedCore.SettleWait(0, CloudedCore.kLagNone), "a real refusal (in use, household, retry foreign) counts at once");
        Check(!CloudedCore.SettleWait(0, 7) && !CloudedCore.SettleWait(-1, CloudedCore.kLagView), "unknown lag or odd tries: counted");
        Check(CloudedCore.LagName(CloudedCore.kLagView) == "view" && CloudedCore.LagName(CloudedCore.kLagDestroy) == "destroy" && CloudedCore.LagName(0) == "none", "lag names");
        List<string> kept = new List<string> { "G.WeatherStone" };
        Check(CloudedCore.SpawnTwins(new List<string> { "G.PlantBoxwood", "G.TreePalmDate", "G.WeatherStone" }, kept) == 0, "stone of no layer class: no twin");
        Check(CloudedCore.SpawnTwins(new List<string> { "G.WeatherStone", "G.PlantBoxwood", "G.WeatherStone" }, kept) == 1, "the layer brought the spawn's class too: twin");
        Check(CloudedCore.SpawnTwins(new List<string> { "G.Chair" }, new List<string>()) == 0, "nothing kept: no twin");
        // class diff of a differing page-in (rerun8 -21: one Ingredient fewer)
        List<string> mk = new List<string> { "G.Ingredient", "G.Ingredient", "G.PlantBoxwood", "G.LotPond" };
        Check(CloudedCore.ClassDiff(mk, new List<string> { "G.Ingredient", "G.PlantBoxwood", "G.LotPond" }) == "missing Ingredient", "diff names the missing class");
        Check(CloudedCore.ClassDiff(mk, new List<string> { "G.Ingredient", "G.Ingredient", "G.PlantBoxwood", "G.LotPond", "G.Chair" }) == "extra Chair", "diff names an extra class");
        Check(CloudedCore.ClassDiff(mk, new List<string> { "G.PlantBoxwood", "G.Chair", "G.LotPond" }) == "missing Ingredientx2; extra Chair", "diff both ways, counted");
        Check(CloudedCore.ClassDiff(mk, new List<string>(mk)) == "", "equal lists: empty diff");

        // docs/370 §96: object diff by id (save vs reload), by class count (mark vs now), cap with "more=N", equal = no lines
        {
            Func<ulong, string, string, string, CloudedCore.ObjRec> R = delegate(ulong id, string c, string pos, string own)
            {
                CloudedCore.ObjRec r = new CloudedCore.ObjRec(); r.Id = id; r.Class = c; r.KeyStr = "0xAB";
                if (pos != "-") { string[] p = pos.Split(','); r.HasPos = true; r.PX = (int)(double.Parse(p[0]) * 10); r.PY = (int)(double.Parse(p[1]) * 10); r.PZ = (int)(double.Parse(p[2]) * 10); }
                if (own != "-") { r.OwnK = 1; r.OwnT = own.Split(':')[0]; r.OwnId = Convert.ToUInt64(own.Split(':')[1], 16); }
                return r;
            };
            List<CloudedCore.ObjRec> sv = new List<CloudedCore.ObjRec> { R(1, "G.Chair", "1,0,2", "-"), R(2, "G.TreePlumbPurple", "3,0,3", "-"), R(3, "G.Fx", "4,0,4", "Door:0000000000000009") };
            List<CloudedCore.ObjRec> rl = new List<CloudedCore.ObjRec> { R(1, "G.Chair", "1,5,2", "-"), R(3, "G.Fx", "4,0,4", "Door:0000000000000009"), R(7, "G.WeatherStone", "9,0,9", "-") };
            List<string> d = CloudedCore.ObjDiff(0xABCUL, "save", sv, rl, 40, "id", null);
            Check(d.Count == 4 && d[0] == "cloudedborn: objdiff-sum lot=0x0000000000000ABC via=save basis=id missing=1 extra=1 changed=1 rows=3", "objdiff summary");
            Check(d[1].Contains("kind=missing class=TreePlumbPurple key=0xAB id=0x0000000000000002 pos=3,0,3 owner=-"), "objdiff missing row");
            Check(d[2].Contains("kind=extra class=WeatherStone key=0xAB id=0x0000000000000007"), "objdiff extra row");
            Check(d[3].Contains("kind=changed class=Chair") && d[3].EndsWith("fields=pos"), "objdiff changed row names pos");
            Check(CloudedCore.ObjDiff(1, "save", sv, new List<CloudedCore.ObjRec>(sv), 40, "id", null).Count == 0, "objdiff equal: no lines");
            List<CloudedCore.ObjRec> mk2 = new List<CloudedCore.ObjRec> { R(0, "G.Ingredient", "-", "-"), R(0, "G.Ingredient", "-", "-"), R(0, "G.LotPond", "-", "-") };
            List<CloudedCore.ObjRec> nw = new List<CloudedCore.ObjRec> { R(5, "G.Ingredient", "1,1,1", "-"), R(6, "G.LotPond", "2,2,2", "-"), R(8, "G.Chair", "3,3,3", "-") };
            d = CloudedCore.ObjDiff(2, "pagein", mk2, nw, 40, "classcount", null);
            Check(d.Count == 3 && d[0].Contains("missing=1 extra=1") && d[1].Contains("kind=missing class=Ingredient") && d[1].Contains("id=?") && d[2].Contains("kind=extra class=Chair key=0xAB id=0x0000000000000008"), "objdiff mark side by class count");
            List<CloudedCore.ObjRec> big = new List<CloudedCore.ObjRec>();
            for (ulong i = 1; i <= 45; i++) big.Add(R(i, "G.Rock", "0,0,0", "-"));
            d = CloudedCore.ObjDiff(3, "save", big, new List<CloudedCore.ObjRec>(), 40, "id", null);
            Check(d.Count == 42 && d[41] == "cloudedborn: objdiff lot=0x0000000000000003 more=5", "objdiff capped at 40 with more=N");
            // a differing lot with no object row gets one none line naming the check fields (+ basis); none == null: no line
            d = CloudedCore.ObjDiff(0xABCUL, "pagein", new List<CloudedCore.ObjRec>(), new List<CloudedCore.ObjRec>(), 40, "classcount", "census=0000000a/0000000b worth=5/6");
            Check(d.Count == 1 && d[0] == "cloudedborn: objdiff lot=0x0000000000000ABC via=pagein none census=0000000a/0000000b worth=5/6 basis=classcount", "objdiff none line");
            d = CloudedCore.ObjDiff(5, "save", new List<CloudedCore.ObjRec>(), new List<CloudedCore.ObjRec>(), 40, "id", "");
            Check(d.Count == 1 && d[0].EndsWith("none - basis=id"), "objdiff none line with no field text uses -");
            Check(CloudedCore.ObjDiff(6, "save", new List<CloudedCore.ObjRec>(), new List<CloudedCore.ObjRec>(), 40, "id", null).Count == 0, "objdiff none == null: no line");
            // numeric position text: tenths, negative, locale free
            CloudedCore.ObjRec pr = new CloudedCore.ObjRec(); pr.HasPos = true; pr.PX = -5; pr.PY = 0; pr.PZ = 125;
            Check(pr.PosText() == "-0.5,0,12.5", "position text from tenths");
        }

        // c1205b round trip ruled entries: real cases (CarUsed1 missing, Spirit extra), each only with evidence and only on the diff
        {
            List<string> rm = new List<string> { "V.CarUsed1", "G.Sofa" };
            List<string> rn = new List<string> { "G.Sofa", "S.Spirit" }, rl = new List<string> { "G.Sofa@L0", "S.Spirit@L1" }, why = new List<string>();
            int dl = CloudedCore.RuleRoundTrip(rm, rn, rl, new List<string> { "S.Spirit" }, new List<string> { "V.CarUsed1@L0" }, why);
            Check(dl == 0 && CloudedCore.ClassCensus(rn) == CloudedCore.ClassCensus(rm) && CloudedCore.LevelDiff(new List<string> { "V.CarUsed1@L0", "G.Sofa@L0" }, rl) == "", "ruled: away car back, spawned spirit out -> census equal");
            Check(string.Join(",", why.ToArray()) == "spawned Spirit,away CarUsed1", "ruled: one log entry per ruled object");
            List<string> n2 = new List<string> { "G.Sofa" }, l2 = new List<string> { "G.Sofa@L0" }, w2 = new List<string>();
            Check(CloudedCore.RuleRoundTrip(rm, n2, l2, new List<string>(), new List<string>(), w2) == 0 && n2.Count == 1 && w2.Count == 0, "ruled: missing car without a live away vehicle stays missing");
            List<string> n3 = new List<string> { "V.CarUsed1", "G.Sofa" }, l3 = new List<string> { "V.CarUsed1@L0", "G.Sofa@L0" }, w3 = new List<string>();
            Check(CloudedCore.RuleRoundTrip(rm, n3, l3, new List<string>(), new List<string> { "V.CarUsed1@L0" }, w3) == 0 && n3.Count == 2, "ruled: away car never added when the lot already holds the marked count (no twin)");
            List<string> m4 = new List<string> { "S.Spirit" }, n4 = new List<string> { "S.Spirit" }, l4 = new List<string> { "S.Spirit@L0" }, w4 = new List<string>();
            Check(CloudedCore.RuleRoundTrip(m4, n4, l4, new List<string> { "S.Spirit" }, new List<string>(), w4) == 0 && n4.Count == 1, "ruled: a marked spirit is lot content, not dropped");
            // §82 round trip baseline
            Check(CloudedCore.RoundTripBase(false, true, true, false) == CloudedCore.kRtRow, "rt base: no reload, never paged in = world-file row");
            Check(CloudedCore.RoundTripBase(false, false, false, true) == CloudedCore.kRtPageIn, "rt base §82.1: no reload, paged in this world = its page-in check (not the row after live play)");
            Check(CloudedCore.RoundTripBase(true, true, false, true) == CloudedCore.kRtSave, "rt base: live at the save = save vs reload snapshot");
            Check(CloudedCore.RoundTripBase(true, false, true, true) == CloudedCore.kRtPageIn, "rt base: born at the save = its page-in after the reload");
            Check(CloudedCore.RoundTripBase(true, false, false, true) == CloudedCore.kRtRow, "rt base: reload, a page-in before the save is not the reload's check = row (fail closed)");
            // §83: inventory-held objects leave the count and census, the inventory contents are compared instead
            List<string> shelf48 = new List<string>(), shelf49 = new List<string>();
            for (int i = 0; i < 48; i++) { shelf48.Add("Bookshelf>BookGeneral"); shelf49.Add("Bookshelf>BookGeneral"); }
            shelf49.Add("Bookshelf>BookGeneral");
            Check(CloudedCore.RoundTripSame(326, 48, 7u, shelf48, 278, 0, 7u, shelf48), "rt same: 48 shelf books in the vector at the save, not after the reload (c1205c5 0x6C11001FE4606BD0)");
            Check(!CloudedCore.RoundTripSame(326, 48, 7u, shelf48, 278, 0, 7u, shelf49), "rt same: one book more in a shelf after the reload = duplicate, differs");
            Check(!CloudedCore.RoundTripSame(278, 0, 7u, shelf48, 278, 0, 7u, new List<string>()), "rt same: shelf emptied by the reload = lost, differs");
            List<string> swapped = new List<string>(shelf48); swapped[0] = "Bookshelf>BookSkill";
            Check(!CloudedCore.RoundTripSame(278, 0, 7u, shelf48, 278, 0, 7u, swapped), "rt same: same item count, another item class, differs");
            Check(!CloudedCore.RoundTripSame(226, 0, 7u, shelf48, 226, 0, 8u, shelf48), "rt same: count equal, census differs (PhoneSmart) still differs");
            Check(!CloudedCore.RoundTripSame(327, 48, 7u, shelf48, 278, 0, 7u, shelf48), "rt same: one non-inventory object more at the save, differs");
            // §87: same id placed at the save, Sim-held after the reload: out of both censuses; a destroyed one still differs
            {
                List<string> saveC = new List<string> { "Sink", "TrashPile" }, loadC = new List<string> { "Sink" };
                List<ulong> saveI = new List<ulong> { 1UL, 2UL }, loadI = new List<ulong> { 1UL };
                int m1, m2, m3;
                uint cs = CloudedCore.CensusWithout(saveC, saveI, new List<ulong> { 2UL }, out m1), cl = CloudedCore.CensusWithout(loadC, loadI, new List<ulong>(), out m2);
                Check(cs == cl && m1 == 1 && m2 == 0, "census without: bag on the floor at the save, in the Sim's hand after the reload = same");
                Check(CloudedCore.CensusWithout(saveC, saveI, new List<ulong> { 3UL }, out m3) != cl && m3 == 0, "census without: another id Sim-held, the lost bag still differs");
                Check(CloudedCore.CensusWithout(saveC, saveI, new List<ulong>(), out m3) == CloudedCore.ClassCensus(saveC), "census without: nothing Sim-held = plain census");
            }
            // §84: EA's load rule per object
            Check(CloudedCore.HeldKind(false, false, false) == CloudedCore.kLotContent, "held kind: a placed object is lot content");
            Check(CloudedCore.HeldKind(true, false, false) == CloudedCore.kHeldLot, "held kind: a shelf book is held by the lot (out of vector after EA's load)");
            Check(CloudedCore.HeldKind(true, true, false) == CloudedCore.kHeldSim, "held kind: a Sim's inventory phone is Sim content (native keeps it, script hides it)");
            Check(CloudedCore.HeldKind(false, false, true) == CloudedCore.kHeldSim, "held kind: a phone in a Sim's hand is Sim content");
            Check(CloudedCore.HeldKind(true, false, true) == CloudedCore.kHeldSim, "held kind: carried wins over a container");
            // docs/370 §86 EA's CleanupObjectsNotOnLot per paged-in object (c1205c8 0x6C11001B51A4D8B0: 32 world-file toys)
            Check(CloudedCore.OowCleanup(false, false, false, false, true, true, false, false, false, false, false, false) == CloudedCore.kOowDestroy, "oow: a loose out-of-world toy is destroyed");
            Check(CloudedCore.OowCleanup(false, false, false, false, true, false, false, false, false, false, false, false) == CloudedCore.kOowKeep, "oow: an out-of-world object without the interface stays");
            Check(CloudedCore.OowCleanup(false, false, false, false, true, true, true, false, false, false, false, false) == CloudedCore.kOowKeep, "oow: interactions-disabled stays");
            Check(CloudedCore.OowCleanup(false, false, false, false, true, true, false, true, false, false, false, false) == CloudedCore.kOowKeep, "oow: flagged in-inventory stays");
            Check(CloudedCore.OowCleanup(false, true, false, false, true, true, false, false, false, false, false, false) == CloudedCore.kOowStow, "oow: a toy in a toy box inventory is stowed, never destroyed");
            Check(CloudedCore.OowCleanup(false, true, true, false, false, false, false, false, false, false, false, false) == CloudedCore.kOowKeep, "oow: a held umbrella stays");
            Check(CloudedCore.OowCleanup(false, false, false, true, true, true, false, false, false, true, false, false) == CloudedCore.kOowParented, "oow: a parented object is never destroyed");
            Check(CloudedCore.OowCleanup(true, false, false, false, true, true, false, false, true, true, false, false) == CloudedCore.kOowKeep, "oow: a Sim is never touched (household rule)");
            Check(CloudedCore.OowCleanup(false, false, false, false, false, false, false, false, true, false, false, false) == CloudedCore.kOowDestroy, "oow: no floor position is destroyed (EA)");
            Check(CloudedCore.OowCleanup(false, false, false, false, false, false, false, false, false, false, false, false) == CloudedCore.kOowKeep, "oow: a placed object on its lot stays");
            Check(CloudedCore.OowCleanup(false, false, false, false, false, false, false, false, false, true, false, false) == CloudedCore.kOowDestroy, "oow: an object on another lot is destroyed (EA)");
            Check(CloudedCore.OowCleanup(false, false, false, false, false, false, false, false, false, true, true, false) == CloudedCore.kOowKeep && CloudedCore.OowCleanup(false, false, false, false, false, false, false, false, false, true, false, true) == CloudedCore.kOowKeep, "oow: may exist off a lot, or a Sim holds it: stays");
            // c1205c5 0x6C11001A7D98EA10: phone seen at the save (Sim content, not held), native 236 both times, census without it
            Check(CloudedCore.RoundTripSame(221, 0, 7u, shelf48, 221, 0, 7u, shelf48), "rt same: Sim-held phone out of the census, count unchanged");
            // §85: Held = held objects in the lot's own vector; inv-home moved them to the global manager (c1205c7 0x6C11001FE4606BD0)
            Check(CloudedCore.HeldInVector(0x6C11001FE4606BD0UL, 0x10UL), "held in vector: manager is the lot");
            Check(!CloudedCore.HeldInVector(0x10UL, 0x10UL), "held in vector: global manager (inv-home / EA's load) not counted");
            Check(!CloudedCore.HeldInVector(0UL, 0x10UL), "held in vector: manager 0 reads as global");
            Check(CloudedCore.RoundTripSame(278, 0, 7u, shelf48, 278, 0, 7u, shelf48), "rt same: books in the global manager on both sides, native 278/278 equal (c1205c7)");
            Check(!CloudedCore.RoundTripSame(326, 0, 7u, shelf48, 278, 0, 7u, shelf48), "rt same: inv-home missed 48 books (still in the vector, global test false) differs");
        }

        // docs/370 §37: level diff, session top classes, the end summary line
        List<string> lm = new List<string> { "G.Stairs@L0", "G.Stairs@L1", "G.Mailbox@L0" };
        Check(CloudedCore.LevelDiff(lm, new List<string> { "G.Stairs@L0", "G.Stairs@L1", "G.Stairs@L1", "G.Stairs@L1", "G.Mailbox@L0" }) == "+Stairs@L1 x2", "level diff: two extra Stairs on level 1");
        Check(CloudedCore.LevelDiff(lm, new List<string> { "G.Stairs@L0", "G.Chair@L2", "G.Mailbox@L0" }) == "+Chair@L2,-Stairs@L1", "level diff both ways, signed, sorted");
        Check(CloudedCore.LevelDiff(lm, new List<string>(lm)) == "", "level diff equal: empty");
        Dictionary<string, int> top = new Dictionary<string, int>(); top["+Stairs@L1"] = 3; top["-Mailbox@L0"] = 1; top["+Chair@L2"] = 3;
        Check(CloudedCore.TopTokens(top, 2) == "+Chair@L2 x3,+Stairs@L1 x3", "top classes: most frequent first, ties by name, capped");
        Check(CloudedCore.TopTokens(new Dictionary<string, int>(), 5) == "none", "no diff classes: none");
        Check(CloudedCore.Summary("IslaParadiso", 24, 22, 2, 0, 1, 2, 0, 3, "+Stairs@L1 x2") == "clouded summary: world=IslaParadiso lots=24 equal=22 differs=2 pending=0 kept=1 hidden=2 twins=0 unpaired=3 classes=+Stairs@L1 x2", "summary line keys");
        // docs/370 §43.6 G6: daily 3:00 cleanup runs missed while born (tph 100 ticks per hour, tick 0 = day start)
        Check(CloudedCore.DailyRunsBetween(800, 2600, 100, 3.0) == 0, "day 0 8:00 to day 1 2:00: no 3:00 passed");
        Check(CloudedCore.DailyRunsBetween(800, 2700, 100, 3.0) == 1, "3:00 exactly at t1 counts (alarm fired)");
        Check(CloudedCore.DailyRunsBetween(300, 2600, 100, 3.0) == 0, "3:00 exactly at t0 does not count");
        Check(CloudedCore.DailyRunsBetween(800, 800 + 2400 * 5, 100, 3.0) == 5, "five days: five runs");
        Check(CloudedCore.DailyRunsBetween(2600, 800, 100, 3.0) == 0 && CloudedCore.DailyRunsBetween(0, 5000, 0, 3.0) == 0, "backwards clock / no tick rate: none");
        CatchUp();
        Hooks();
        CreateDetect();
        // re-cloud on demand (docs/370 §75): every never-re-cloud fact refuses at yes and at unknown; pins and residential do not
        CloudedCore.LotFacts rc = RcClear();
        Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kCloudable, "recloud: a clear loaded lot re-clouds");
        Check(CloudedCore.RecloudDecide(null) == CloudedCore.kUnknownFact && CloudedCore.RecloudDecide(new CloudedCore.LotFacts()) == CloudedCore.kUnknownFact, "recloud: no facts refuse");
        string[] rcNames = { "ActiveLot", "HouseholdHome", "HouseholdProperty", "Houseboat", "Occupied", "SimsOn", "HouseholdNear", "SelectedNear", "SimRefers", "ScriptRefers", "ObjectsInUse", "OpenInteractions", "PendingRoutes" };
        int[] rcWant = { CloudedCore.kActive, CloudedCore.kHome, CloudedCore.kHouseholdProperty, CloudedCore.kHouseboat, CloudedCore.kOccupied, CloudedCore.kSimsOn, CloudedCore.kHouseholdNear, CloudedCore.kSelectedNear,
            CloudedCore.kSimRefers, CloudedCore.kScriptRefers, CloudedCore.kObjectsInUse, CloudedCore.kOpenInteractions, CloudedCore.kPendingRoutes };
        for (int i = 0; i < rcNames.Length; i++)
            foreach (int v in new int[] { 1, -1, 2 })
            {
                CloudedCore.LotFacts g2 = RcClear();
                typeof(CloudedCore.LotFacts).GetField(rcNames[i]).SetValue(g2, v);
                int got = CloudedCore.RecloudDecide(g2);
                Check(got == (v == 1 ? rcWant[i] : CloudedCore.kUnknownFact), "recloud: " + rcNames[i] + "=" + v + " gives " + CloudedCore.Name(got));
            }
        rc = RcClear(); rc.WorldLot = 1; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kWorldLot, "recloud: world lot");
        rc = RcClear(); rc.HouseholdKnown = -1; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kUnknownFact, "recloud: unknown active household = household");
        rc = RcClear(); rc.HouseholdKnown = 0; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kNoHousehold, "recloud: no active household");
        rc = RcClear(); rc.ObjectsScanned = 0; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kUnknownFact, "recloud: objects not scanned");
        rc = RcClear(); rc.Objects = 0; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kNoObjects, "recloud: empty lot has nothing to page");
        rc = RcClear(); rc.PinnedObject = "class Mailbox"; rc.Residential = 1; rc.PurchasableVenue = 1; rc.FutureWorld = -1;
        Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kCloudable, "recloud: pins, residential, venue, future world do not refuse (the page is current state)");
        // R4 (docs/370 §66): an NPC home with no resident in the world (no SimRefers, no SimsOn) is still refused
        rc = RcClear(); rc.Occupied = 1; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kOccupied, "recloud: NPC home, residents not instantiated: refused");
        // D10 (docs/370 §42): with unloaddesim (DesimClear yes) R4 and the Sim rules lift (ClearArea clears the NPC Sims); unknown
        // or no DesimClear keeps R4; household and selected-Sim rules never lift
        rc = RcClear(); rc.Occupied = 1; rc.SimsOn = 1; rc.SimRefers = 1; rc.DesimClear = 1; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kCloudable, "recloud D10: NPC home with desim clears");
        foreach (int dv in new int[] { -1, 0 }) { rc = RcClear(); rc.Occupied = 1; rc.DesimClear = dv; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kOccupied, "recloud D10: DesimClear=" + dv + " keeps R4"); }
        rc = RcClear(); rc.Occupied = 1; rc.DesimClear = 1; rc.HouseholdNear = 1; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kHouseholdNear, "recloud D10: household near never lifts");
        rc = RcClear(); rc.DesimClear = 1; rc.SelectedNear = 1; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kSelectedNear, "recloud D10: selected near never lifts");
        rc = RcClear(); rc.DesimClear = 1; rc.HouseholdHome = 1; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kHome, "recloud D10: household home never lifts");
        rc = RcClear(); rc.SimsOn = 1; rc.ActiveLot = 1; Check(CloudedCore.RecloudDecide(rc) == CloudedCore.kActive, "recloud: household rules first");

        // vacant row flag: unchanged by the unloaddesim lift (clouded-integ-1205 bp), only with vacantLater, never an NPC home
        {
            CloudedCore.LotFacts v = Clear(); v.Residential = 1; v.DesimClear = 1;
            Check(CloudedCore.Decide(v, false) == CloudedCore.kCloudable && CloudedCore.VacantRow(v, true), "vacant home with the stub: row flagged vacant");
            Check(!CloudedCore.VacantRow(v, false), "vacant flag only with kCloudedVacant");
            Check(CloudedCore.BornHouseholdPageIn(false, false, false, false), "born page-in: no household, always");
            Check(CloudedCore.BornHouseholdPageIn(true, true, false, false), "born page-in: NPC home pages in once the active household is known");
            Check(!CloudedCore.BornHouseholdPageIn(true, false, false, false), "born page-in: active household unknown counts as household");
            Check(!CloudedCore.BornHouseholdPageIn(true, true, true, false), "born page-in: active household's lot never");
            Check(!CloudedCore.BornHouseholdPageIn(true, true, false, true), "born page-in: active lot never");
            v.Occupied = 1; Check(CloudedCore.Decide(v, false) == CloudedCore.kCloudable && CloudedCore.VacantRow(v, false), "NPC home with the stub: row flagged (native takes it)");
            Check(CloudedCore.VacantRow(v, true), "NPC home with the stub: flagged with kCloudedVacant too");
            CloudedCore.LotFacts n = Clear(); n.Residential = 1; n.Occupied = 1;
            Check(!CloudedCore.VacantRow(n, true), "NPC home without the stub: no flag");
            n.DesimClear = 1; n.HouseholdHome = 1; Check(!CloudedCore.VacantRow(n, true), "household home: never flagged");
            n.HouseholdHome = 0; n.HouseholdProperty = 1; Check(!CloudedCore.VacantRow(n, true), "household property: never flagged");
            n.HouseholdProperty = 0; n.ActiveLot = 1; Check(!CloudedCore.VacantRow(n, true), "active lot: never flagged");
            n.ActiveLot = 0; n.HouseholdKnown = -1; Check(!CloudedCore.VacantRow(n, true), "unknown household scope: never flagged");
            n.HouseholdKnown = 1; n.HouseholdHome = -1; Check(!CloudedCore.VacantRow(n, true), "unknown home fact: never flagged");
            n.HouseholdHome = 0; n.Occupied = -1; Check(!CloudedCore.VacantRow(n, true), "unknown occupancy: never flagged");
            Check(!CloudedCore.VacantRow(Clear(), true), "community lot: no vacant flag");
        }
        Console.WriteLine(sFails == 0 ? "cloudedcensus selftest: PASS" : "cloudedcensus selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
