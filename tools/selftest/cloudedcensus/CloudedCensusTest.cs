using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of CloudedCore (docs/370): the must-load rules of clouded progressive world load.
static class CloudedCensusTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }
    // docs/1000 spot rule over S ids 100.. and lot ids 7..
    static int ST(string[] sk, int[] sl, float[][] sp, string[] lk, int[] ll, float[][] lp)
    {
        ulong[] si = new ulong[sk.Length], li = new ulong[lk.Length];
        for (int i = 0; i < si.Length; i++) si[i] = 100 + (ulong)i;
        for (int i = 0; i < li.Length; i++) li[i] = 7 + (ulong)i;
        return CloudedCore.SpotTwins(si, sk, sl, sp, li, lk, ll, lp, new ulong[si.Length]);
    }
    // the retired §17 rule (SpawnTwins): kept classes the lot holds more often than the kept list
    static int OldClassTwins(string[] lotWithKept, string[] kept)
    {
        int t = 0;
        foreach (string k in new HashSet<string>(kept)) { int a = 0, b = 0; foreach (string x in lotWithKept) if (x == k) a++; foreach (string x in kept) if (x == k) b++; if (a > b) t++; }
        return t;
    }
    // docs/1000 N rows: the CbState loop's count of N rows still on the lot (listed = lot query lists it now, ruled = effect / Sim / spirit)
    static int NL(CloudedCore.IdLedger l, ulong[] vec, Dictionary<ulong, bool> listed, Dictionary<ulong, bool> ruled)
    {
        int n = 0;
        foreach (ulong v in vec) if (CloudedCore.NRowLeft(l != null && l.Is(v, CloudedCore.kRoleN), listed != null && listed.ContainsKey(v), ruled != null && ruled.ContainsKey(v))) n++;
        return n;
    }
    static CloudedCore.IdLedger L2(ulong a, ulong b) { CloudedCore.IdLedger l = new CloudedCore.IdLedger(); if (a != 0) l.Set(a, CloudedCore.kRoleN); if (b != 0) l.Set(b, CloudedCore.kRoleN); return l; }
    static CloudedCore.IdLedger LN(Dictionary<ulong, bool> ids) { CloudedCore.IdLedger l = new CloudedCore.IdLedger(); foreach (ulong k in ids.Keys) l.Set(k, CloudedCore.kRoleN); return l; }
    // the retired §193 rule (CarriedHidden + HiddenNow): a carried count, clamped to native minus visible
    static int OldCarry(int native, int carried, int visible) { return native - Math.Min(carried, Math.Max(0, native - visible)); }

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
            Check(CloudedCore.SpecialLifted("TombRoomMarker") && !CloudedCore.SpecialLifted("SeasonalLotMarker"), "§59 tombs: the class list (CldPinOf walk, a HiddenRoomMarker reaches TombRoomMarker) lifts as the hooks");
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
        // docs/370 §168: late data-object kill by origin, foreign-owned objects out of the count
        Check(CloudedCore.WbdLateKill(true, true, false), "exact count (99/99) with a leftover this page-in made: killed (BP 1208k, was saved)");
        Check(CloudedCore.CountNow(163, 0, 2, 0, 0) == 161 && CloudedCore.WbdLateKill(true, true, false), "foreign surplus (163/161, 2 NPC cars): count back to the mark, our leftover killed (HS 1208l)");
        Check(!CloudedCore.WbdLateKill(true, false, true), "a data object in the world before the page-in: never killed, even when the count matches");
        Check(CloudedCore.WbdLateKill(false, false, true) && !CloudedCore.WbdLateKill(false, false, false), "origin unknown: the strict surplus rule (§93)");
        Check(CloudedCore.ForeignOwnedOut(true, true, false), "NPC-owned object parked on the lot: foreign, out of the count (kept in the world)");
        Check(!CloudedCore.ForeignOwnedOut(true, true, true), "household-owned (or unknown active household outside Play Flow) foreign object: counted (strict)");
        // docs/2016, cloudedleftovers off: (ownerKnown, onOwnerLot, ownerHasHousehold, activeKnown, ownerActive, ownerIsHome, ownerBought)
        Check(CloudedCore.OwnedHold(true, false, true, true, true, true, false), "owned hold: the household's guitar on a park stays");
        Check(!CloudedCore.OwnedHold(true, false, true, true, false, true, false), "owned hold: another family's object may go");
        Check(CloudedCore.OwnedHold(true, false, true, false, false, true, false), "owned hold: active household unknown, any household's object stays");
        Check(CloudedCore.OwnedHold(false, false, false, true, false, false, false), "owned hold: no owner lot = unknown = household");
        Check(!CloudedCore.OwnedHold(true, true, true, false, false, true, true), "owned hold: an object on its own lot never holds it");
        Check(CloudedCore.OwnedHold(true, false, false, true, false, true, false), "owned hold: owner home empty (moved out): unknown, stays");
        Check(CloudedCore.OwnedHold(true, false, false, true, false, false, true), "owned hold: owner lot bought by the household: stays");
        Check(!CloudedCore.OwnedHold(true, false, false, true, false, false, false), "owned hold: a community lot's own object elsewhere may go");
        Check(CloudedCore.GraveHold(true, 7, 7) && !CloudedCore.GraveHold(true, 7, 8) && !CloudedCore.GraveHold(true, 0, 8), "grave hold: the household's grave stays, others may go");
        Check(CloudedCore.GraveHold(false, 7, 0) && !CloudedCore.GraveHold(false, 0, 0), "grave hold: active household unknown, any household's grave stays");
        // docs/2016 part 2, what EA's owner lot does not show: made on the lot (a), owned by the lot after a household without a home put it
        // down (b), put into a container of the lot (c). (seen, wasThere, carriable, spawned)
        Check(CloudedCore.MadeHere(true, false, true, false), "made here: not there at the first look, the household's");
        Check(CloudedCore.MadeHere(true, false, false, false), "made here: also a thing no Sim can carry (a sculpture)");
        Check(!CloudedCore.MadeHere(true, true, true, false), "made here: there at the first look, the lot's own");
        Check(CloudedCore.MadeHere(false, false, true, false), "made here: no first look, a thing a Sim can carry counts");
        Check(!CloudedCore.MadeHere(false, false, false, false), "made here: no first look, the lot's fixed things do not");
        Check(!CloudedCore.MadeHere(true, false, true, true) && !CloudedCore.MadeHere(false, false, true, true), "made here: a spawner's find is nobody's");
        // (recordWhole, carriable, onShelf, spawned)
        Check(CloudedCore.UnknownOrigin(false, true, false, false), "unknown origin: no whole record, a carriable thing holds the lot");
        Check(!CloudedCore.UnknownOrigin(true, true, false, false), "unknown origin: a whole record answers for every thing");
        Check(!CloudedCore.UnknownOrigin(false, false, false, false), "unknown origin: the lot's fixed things do not hold it");
        Check(!CloudedCore.UnknownOrigin(false, true, true, false), "unknown origin: a book in its shelf does not");
        Check(!CloudedCore.UnknownOrigin(false, true, false, true), "unknown origin: a spawner's find does not");
        Check(!CloudedCore.ForeignOwnedOut(false, true, false) && !CloudedCore.ForeignOwnedOut(true, false, false), "owner unresolved or this lot: counted");
        Check(CloudedCore.WbdReplayDue(0) && CloudedCore.WbdReplayDue(CloudedCore.kFlagWbData) && !CloudedCore.WbdReplayDue(CloudedCore.kFlagPaged | CloudedCore.kFlagWbData), "world-builder step: born rows only, a re-cloud row keeps its data objects");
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
        Check(CloudedCore.CountNow(27, 0, 0, 1, 0) == 26, "kept spawn no longer visible: out of the count (was 27/26)");
        Check(CloudedCore.CountNow(31, 4, 1, 0, 0) == 26, "kept spawn visible: out of the count");
        Check(CloudedCore.CountNow(28, 0, 0, 1, 1) == 26, "hidden object plus off-query kept spawn");
        // docs/370 §188 / §193 -> docs/1000 §4 (§219.1): a reload carries the N rows, not a count (china 0xADE5002A7211E140 save 19, load 20)
        {
            CloudedCore.IdLedger saved = new CloudedCore.IdLedger(); saved.Set(0xA1UL, CloudedCore.kRoleN);
            CloudedCore.IdLedger now = new CloudedCore.IdLedger(); now.Under(saved);
            Check(CloudedCore.CountNow(20, 0, 0, 0, NL(now, new ulong[] { 0xA1UL }, null, null)) == 19, "carried N row on the lot: 19, save and load equal");
            Check(CloudedCore.CountNow(20, 0, 0, 0, NL(null, new ulong[] { 0xA1UL }, null, null)) == 20, "no carried row: the native-only object counts (fails closed)");
            // symptom (old count carry): the saved native-only object is gone and a new one appeared; a count of 1 hid the new one (equal)
            Check(CloudedCore.CountNow(20, 0, 0, 0, NL(now, new ulong[] { 0xB2UL }, null, null)) == 20 && OldCarry(20, 1, 19) == 19, "symptom §193: new native-only object after a reload reads differs by id (old count carry read equal)");
            Check(CloudedCore.CountNow(19, 0, 0, 0, NL(now, new ulong[0], null, null)) == 19, "carried row with the object gone: nothing subtracted");
            CloudedCore.IdLedger both = new CloudedCore.IdLedger(); both.Set(0xA1UL, CloudedCore.kRoleS); both.Under(saved);
            Check(both.Is(0xA1UL, CloudedCore.kRoleS) && both.Count(CloudedCore.kRoleN) == 0, "this world's row wins over the carried one");
        }
    }

    // docs/370 §54: a fake lot alarm manager for CloudedCore.CatchUpRun (keys are names; fire runs the scripted callback)
    sealed class FakeAlarm { public string Key; public double Left, Period, Window, Span; public bool Allowed, Once, Producer; public int Steps; public CloudedCore.CatchUpFire OnFire; public string Owner, Group; public int Cap; }
    static int RunFake(List<FakeAlarm> live, double dt, int cap, Dictionary<object, double> shifts, out bool capped, List<string> order)
    {
        CloudedCore.CatchUpSnapshot snap = delegate
        {
            List<CloudedCore.CatchUpAlarm> l = new List<CloudedCore.CatchUpAlarm>();
            foreach (FakeAlarm f in live) { CloudedCore.CatchUpAlarm a = new CloudedCore.CatchUpAlarm(); a.Key = f.Key; a.LeftH = f.Left; a.PeriodH = f.Period; a.Allowed = f.Allowed; a.Once = f.Once; a.Name = f.Key; a.WindowH = f.Window; a.Owner = f.Owner; a.NegGroup = f.Group; a.NegCap = f.Cap; a.Steps = f.Steps; a.Producer = f.Producer; a.SpanH = f.Span; l.Add(a); }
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
        // docs/370 §54.6 catch-up items: callback key -> item; the item name itself and unknown keys map to nothing
        Check(CloudedCore.CatchUpItem("FishingSpot.ActivateSpawner") == "fishingspot" && CloudedCore.CatchUpItem("FishingSpot.DeactivateSpawner") == "fishingspot"
            && CloudedCore.CatchUpItem("FishingSpotData.DepleteSpot") == "fishingspot", "item: fishing-spot callbacks");
        Check(CloudedCore.CatchUpItem("fishingspot") == null && CloudedCore.CatchUpItem("Plant.EvaluatePlantGrowth") == null && CloudedCore.CatchUpItem(null) == null, "item: name, other and null keys are no callback");
        Check(CloudedCore.CatchUpItem("FishTank.OnIncreaseDirtiness") == "fishtankdirt" && CloudedCore.CatchUpItem("HayPile.TryDeplete") == null && CloudedCore.CatchUpItem("SculptureComponent.AdvanceMeltStage") == null, "item: fish tank dirt only (hay and melt are binary, skipped)");
        // docs/403 end-state item (policy 12-10: a damped end state, set once): fires = periods x 0.5, hard cap 4
        Check(CloudedCore.EndSteps("FishTank.OnIncreaseDirtiness") == 4 && CloudedCore.EndSteps("FishingSpot.ActivateSpawner") == 0 && CloudedCore.EndSteps(null) == 0, "end: steps per item");
        Check(CloudedCore.EndFires(0.5, 0.5, 1000, 4) == 4 && CloudedCore.EndFires(0.5, 0.5, 2.2, 4) == 2 && CloudedCore.EndFires(0.5, 0.5, 0.9, 4) == 0 && CloudedCore.EndFires(5, 1, 3, 4) == 0 && CloudedCore.EndFires(2, 1, 3, 0) == 0, "end: fires = due periods x damping, clamped");
        for (double dt = 0; dt < 5000; dt += 0.37) Check(CloudedCore.EndFires(0.5, 0.5, dt, 4) <= 4 && CloudedCore.EndFires(0.5, 0.5, dt, 4) <= (dt + 0.5) / 0.5 * CloudedCore.kEndDamp + 1e-9, "end: cap assert (never past 4 calls, never past damped elapsed) dt=" + dt);
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "tank", Left = 0.5, Period = 0.5, Allowed = true, Once = true, Steps = 4 });
        Check(RunFake(live, 100, 2000, sh, out capped, order) == 4 && !capped, "end: a tank 100 h away gets 4 dirt steps (cap), not 200");
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "tank", Left = 0.5, Period = 0.5, Allowed = true, Once = true, Steps = 4 });
        Check(RunFake(live, 2.2, 2000, sh, out capped, order) == 2, "end: a tank 2.2 h away gets 2 dirt steps (half the elapsed periods)");
        // docs/403 §1b producer (coop eggs, generic per-family catch-up): batches = min(storage cap 5, whole intervals elapsed), undamped
        Check(CloudedCore.CatchUpItem("ChickenCoopClassic.AddEggs") == "coopeggs" && CloudedCore.EndSteps("ChickenCoopClassic.AddEggs") == 5
            && CloudedCore.CatchUpItem("ChickenCoopClassic.OnEggGoesPutrid") == null && CloudedCore.CatchUpItem("ChickenCoopClassic.RemoveChicks") == "coopchicks", "producer: coop AddEggs only, cap 5 (RemoveChicks = G3 row coopchicks)");
        Check(CloudedCore.IsProducer("ChickenCoopClassic.AddEggs") && !CloudedCore.IsProducer("FishTank.OnIncreaseDirtiness") && !CloudedCore.IsProducer("coopeggs") && !CloudedCore.IsProducer(null), "producer: only producer rows");
        Check(CloudedCore.ProducerCount(48, 24, 5) == 2 && CloudedCore.ProducerCount(23.9, 24, 5) == 0 && CloudedCore.ProducerCount(24, 24, 5) == 1 && CloudedCore.ProducerCount(1000, 24, 5) == 5
            && CloudedCore.ProducerCount(100, 0, 5) == 0 && CloudedCore.ProducerCount(100, -24, 5) == 0 && CloudedCore.ProducerCount(100, 24, 0) == 0 && CloudedCore.ProducerCount(-5, 24, 5) == 0
            && CloudedCore.ProducerCount(120, 24, 5) == 5 && CloudedCore.ProducerCount(119.9, 24, 5) == 4, "producer: whole intervals, clamped to the cap, nothing for bad input");
        // docs/403 §4.8 G1 producers: rows, caps and family; the coop and fish tank keep their own switches (not generic rows)
        Check(CloudedCore.EndSteps("JunkPile.RollForFillUp") == 4 && CloudedCore.EndSteps("PvZSunFlower.SpawnSun") == 3 && CloudedCore.EndSteps("Tiberium.TryGrowth") == 1
            && CloudedCore.IsProducer("JunkPile.RollForFillUp") && CloudedCore.IsProducer("PvZSunFlower.SpawnSun") && CloudedCore.IsProducer("Tiberium.TryGrowth"), "G1: producer rows and caps");
        Check(CloudedCore.GenericFamily("junkpile") == 'R' && CloudedCore.GenericFamily("sunflower") == 'R' && CloudedCore.GenericFamily("tiberium") == 'R'
            && CloudedCore.GenericFamily("coopeggs") == 0 && CloudedCore.GenericFamily("fishtankdirt") == 0 && CloudedCore.GenericFamily(null) == 0, "G1: family R only for generic rows");
        // docs/403 §4.8 G2 decay: damped end rows (not producers), family D; the coop's putrid egg (buff + notice on a Sim holding it) stays out
        Check(CloudedCore.EndSteps("MinorPetTerrarium.OnIncreaseDirtiness") == 4 && CloudedCore.EndSteps("ChocolateFountain.OnSpoiled") == 1 && CloudedCore.EndSteps("IceCreamMaker.IncSpoiledCallback") == 1
            && CloudedCore.EndSteps("VomitPile.BecomeExtraDisgustingAlarmCallback") == 1 && CloudedCore.EndSteps("CrystalPlant.ReduceChargeCallback") == 1
            && !CloudedCore.IsProducer("MinorPetTerrarium.OnIncreaseDirtiness") && !CloudedCore.IsProducer("ChocolateFountain.OnSpoiled"), "G2: decay rows, steps, damped (not producers)");
        Check(CloudedCore.GenericFamily("terrariumdirt") == 'D' && CloudedCore.GenericFamily("crystalcharge") == 'D' && CloudedCore.GenericFamily("vomitstink") == 'D'
            && CloudedCore.CatchUpItem("ChickenCoopClassic.OnEggGoesPutrid") == null, "G2: family D, putrid egg out");
        Check(CloudedCore.EndFires(0, 1, 2.2, 4) == 1 && CloudedCore.EndFires(0, 1, 100, 4) == 4 && CloudedCore.EndFires(0, 0, 100, 1) == 1 && CloudedCore.EndFires(5, 1, 4, 4) == 0, "G2: damped end fires (half the periods, cap, one-shot 1, not due 0)");
        // docs/403 §4.8 G3 processes: one-shot finish rows, family T; Sim-acting, cooking, hatching and destroying callbacks stay out
        Check(CloudedCore.EndSteps("Clothesline.ClothesAreDryCallback") == 1 && CloudedCore.EndSteps("Dishwasher.DishwasherFinishedCallback") == 1
            && CloudedCore.EndSteps("ClothingPileDry.OnAgeUp") == 1 && CloudedCore.EndSteps("ChickenCoopClassic.RemoveChicks") == 1
            && CloudedCore.GenericFamily("clothesline") == 'T' && CloudedCore.GenericFamily("coopchicks") == 'T' && !CloudedCore.IsProducer("ChickenCoopClassic.RemoveChicks"), "G3: process rows, family T");
        foreach (string k in new string[] { "Dryer.DryerFinishedCallback", "Microwave.MicrowaveDoneCooking_TimerCallback", "MagicGnome.AgeUpGnome", "DeepFryerVegas.CookingProcessFinished",
            "IceCreamMaker.IceCreamMadeCallback", "MagicCauldronRegency.PotionCallback", "WishingWell.PotionCallback", "BabyDragon.HatchCallback", "BabyDragon.SleepCallback" })
            Check(CloudedCore.CatchUpItem(k) == null, "G3: left out " + k);
        // not producers [verified bodies]: CowPlant.OnMilkAlarm is the milk-gone expiry (owner never), TreasurePedestal runs on the global alarm manager
        Check(CloudedCore.CatchUpItem("CowPlant.OnMilkAlarm") == null && CloudedCore.CatchUpItem("TreasurePedestal.SpawnObjectCallback") == null, "G1: cow plant milk and treasure pedestal stay out");
        for (double e = -10; e < 5000; e += 0.37)
        {
            int pc = CloudedCore.ProducerCount(e, 24, 5);
            Check(pc >= 0 && pc <= 5 && pc <= Math.Max(0, e / 24) + 1e-9 && pc == Math.Min(5, Math.Max(0, (int)Math.Floor(e / 24))), "producer: cap assert (0..5, never past elapsed / 24) e=" + e);
        }
        // scheduler: a coop whose 05:00 alarm is 5 h away, out 52 h: virtual fires at 9 and 33 -> 2 batches (an end item would damp to 1)
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "coop", Left = 5, Period = 24, Allowed = true, Once = true, Steps = 5, Producer = true });
        Check(RunFake(live, 52, 2000, sh, out capped, order) == 2 && !capped && !sh.ContainsKey("coop"), "producer: a coop 52 h away gets 2 batches, its 05:00 phase kept (not moved)");
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "coop", Left = 5, Period = 24, Allowed = true, Once = true, Steps = 5, Producer = false });
        Check(RunFake(live, 52, 2000, sh, out capped, order) == 1, "producer: the same row as a damped end item gets 1 (the difference the flag makes)");
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "coop", Left = 5, Period = 24, Allowed = true, Once = true, Steps = 5, Producer = true });
        Check(RunFake(live, 1000, 2000, sh, out capped, order) == 5 && !capped, "producer: a coop 1000 h away gets 5 batches (cap: no chicks from empty), not 42");
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "coop", Left = 5, Period = 24, Allowed = true, Once = true, Steps = 5, Producer = true });
        Check(RunFake(live, 4, 2000, sh, out capped, order) == 0 && !sh.ContainsKey("coop"), "producer: not due within dt (first virtual fire at 9 h), no batch");
        // §54.6 why full replay: out 9:00 day 1 -> 21:00 day 2 (dt 36 h), activate daily at 8:00 (11 h left), deactivate at 20:00 (23 h left).
        // Full replay ends on the 20:00 day 2 deactivate (vanilla: inactive); the once-fire ends on the 8:00 day 2 activate (wrong)
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "act", Left = 11, Period = 24, Allowed = true });
        live.Add(new FakeAlarm { Key = "deact", Left = 23, Period = 24, Allowed = true });
        Check(RunFake(live, 36, 100, sh, out capped, order) == 3 && string.Join(",", order.ToArray()) == "deact@11,act@23,deact@35", "item: full replay ends on the last deactivate");
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "act", Left = 11, Period = 24, Allowed = true, Once = true });
        live.Add(new FakeAlarm { Key = "deact", Left = 23, Period = 24, Allowed = true, Once = true });
        Check(RunFake(live, 36, 100, sh, out capped, order) == 2 && string.Join(",", order.ToArray()) == "deact@11,act@23", "item: the once-fire ends active (the gap the switch closes)");
        Check(Math.Abs(CloudedCore.CatchUpFirst(17, 24, 0, 52) - 21) < 1e-9 && Math.Abs(CloudedCore.CatchUpFirst(4, 24, 0, 52) - 8) < 1e-9 && Math.Abs(CloudedCore.CatchUpFirst(20, 24, 0, 52) - 24) < 1e-9 && Math.Abs(CloudedCore.CatchUpFirst(3, 0, 10, 52) - 13) < 1e-9, "first fire: day phase kept, at 24 not 0; one-shot from its set time");
    }

    // docs/370 §54.7 plausible catch-up: windows, negative caps, fishing net state (plausibility, not equality with vanilla)
    static int sChain;
    static FakeAlarm Chain(List<FakeAlarm> live, string key, double left, double rearm, double window, string owner, string group, int cap)
    {
        FakeAlarm f = new FakeAlarm { Key = key + "#" + (sChain++), Left = left, Allowed = true, Window = window, Owner = owner, Group = group, Cap = cap };
        f.OnFire = delegate { if (rearm > 0) live.Add(Chain(live, key, rearm, rearm, window, owner, group, cap)); };
        return f;
    }
    // docs/370 §54.10 catch-up cost: the run in slices (CatchUpStep) and the timer-list cache (CatchUpCache). elapsed[i] = real
    // hours since Begin at slice i (anchored time left: an alarm a callback adds then is read eH longer); perSlice = fires a slice.
    static int RunFakeSliced(List<FakeAlarm> live, double dt, int cap, Dictionary<object, double> shifts, out bool capped, List<string> order,
        int perSlice, double[] elapsed, out int slices, CloudedCore.CatchUpCache cache)
    {
        double eNow = 0;
        CloudedCore.CatchUpSnapshot snap = delegate
        {
            List<CloudedCore.CatchUpAlarm> l = new List<CloudedCore.CatchUpAlarm>();
            if (cache != null) cache.BeginPass();
            foreach (FakeAlarm f in live)
            {
                object hit;
                if (cache != null && cache.TryGet(f.Key, f, out hit)) { CloudedCore.CatchUpAlarm c = (CloudedCore.CatchUpAlarm)hit; c.LeftH = f.Left; l.Add(c); continue; }
                CloudedCore.CatchUpAlarm a = new CloudedCore.CatchUpAlarm(); a.Key = f.Key; a.LeftH = f.Left; a.PeriodH = f.Period; a.Allowed = f.Allowed; a.Once = f.Once; a.Name = f.Key; a.WindowH = f.Window; a.Owner = f.Owner; a.NegGroup = f.Group; a.NegCap = f.Cap; a.Steps = f.Steps; a.SpanH = f.Span;
                if (cache != null) cache.Put(f.Key, f, a);
                l.Add(a);
            }
            if (cache != null) cache.EndPass(null);
            return l;
        };
        CloudedCore.CatchUpFire fire = delegate(CloudedCore.CatchUpAlarm a)
        {
            order.Add(a.Key + "@" + a.Next.ToString("F0"));
            FakeAlarm f = live.Find(delegate(FakeAlarm x) { return x.Key == (string)a.Key; });
            if (f == null) return;
            if (f.Period <= 0) live.Remove(f);
            if (f.OnFire != null) f.OnFire(a);
            if (eNow > 0) foreach (FakeAlarm n in live) if ((n.Period <= 0 || n.Period % 24.0 != 0) && n.Owner == "new@e") { n.Left += eNow; n.Owner = null; }   // set at the real clock: read eH longer
        };
        CloudedCore.CatchUpState s = new CloudedCore.CatchUpState(dt, cap);
        CloudedCore.CatchUpBegin(s, snap);
        slices = 0;
        while (slices < 10000)
        {
            eNow = elapsed != null && slices < elapsed.Length ? elapsed[slices] : 0;
            int n = 1;
            CloudedCore.CatchUpMore more = delegate { return n++ < perSlice; };
            slices++;
            if (CloudedCore.CatchUpStep(s, snap, fire, perSlice > 0 ? more : null, eNow)) break;
        }
        CloudedCore.CatchUpShifts(s, shifts);
        capped = s.Capped;
        return s.Done ? s.Fires : -1;
    }

    static void CatchUpCost()
    {
        bool capped, c2; int slices; Dictionary<object, double> sh = new Dictionary<object, double>(), sh2 = new Dictionary<object, double>();
        List<string> order = new List<string>(), order2 = new List<string>();
        // every §54 / §54.7 case in one fire per slice (and three a slice) gives the same fires, order and moves as the one-frame run
        for (int scen = 0; scen < 6; scen++)
            foreach (int per in new int[] { 1, 3 })
            {
                List<FakeAlarm> a = CostScenario(scen), b = null;
                sh.Clear(); sh2.Clear(); order.Clear(); order2.Clear();
                int whole = RunFake(a, 100, scen == 5 ? 10 : 100, sh, out capped, order);
                b = CostScenario(scen);
                int sliced = RunFakeSliced(b, 100, scen == 5 ? 10 : 100, sh2, out c2, order2, per, null, out slices, null);
                bool same = whole == sliced && capped == c2 && string.Join(",", order.ToArray()) == string.Join(",", order2.ToArray()) && sh.Count == sh2.Count;
                foreach (KeyValuePair<object, double> kv in sh) { double v; same = same && sh2.TryGetValue(kv.Key, out v) && Math.Abs(v - kv.Value) < 1e-9; }
                Check(same && whole > 0, "cost: scenario " + scen + " in slices of " + per + " = the one-frame run (same fires in the same order: none doubled or lost)");
                Check(per != 1 || scen == 4 || slices >= whole, "cost: one fire a slice takes a slice per fire (scenario " + scen + ")");
            }
        // the cap holds across slices
        {
            List<FakeAlarm> l = CostScenario(5); sh2.Clear(); order2.Clear();
            Check(RunFakeSliced(l, 24, 10, sh2, out c2, order2, 1, null, out slices, null) == 10 && c2 && slices >= 10, "cost: cap 10 over ten slices, capped");
        }
        // an alarm a callback adds in a later slice (real clock 3 h on) counts from its virtual fire, not from the real clock
        {
            List<FakeAlarm> l = new List<FakeAlarm>();
            l.Add(new FakeAlarm { Key = "a", Left = 1, Allowed = true });
            l.Add(new FakeAlarm { Key = "b", Left = 2, Allowed = true, OnFire = delegate(CloudedCore.CatchUpAlarm x) { l.Add(new FakeAlarm { Key = "c", Left = 5, Allowed = true, Owner = "new@e" }); l.Add(new FakeAlarm { Key = "d", Left = 20, Allowed = true, Owner = "new@e" }); } });
            sh2.Clear(); order2.Clear();
            int f = RunFakeSliced(l, 9, 100, sh2, out c2, order2, 1, new double[] { 0, 3, 3, 3 }, out slices, null);
            Check(f == 3 && string.Join(",", order2.ToArray()) == "a@1,b@2,c@7", "cost: added in a later slice: c fires at 2 + 5, not 2 + 8");
            Check(sh2.ContainsKey("d") && Math.Abs(sh2["d"] - -10) < 1e-9, "cost: the not-due added alarm moves from its anchored 23 h to vanilla's 13 h (22 - 9)");
        }
        Check(CloudedCore.CatchUpLeftAt(8, 0, 3) == 5 && CloudedCore.CatchUpLeftAt(8, 6, 3) == 5 && CloudedCore.CatchUpLeftAt(8, 24, 3) == 8 && CloudedCore.CatchUpLeftAt(8, 0, 0) == 8 && CloudedCore.CatchUpLeftAt(2, 0, 3) == 0,
            "cost: left at a later slice: non-day minus the real hours (not below 0), whole-day alarms keep the anchored phase");
        // parking: alarms still in the replay that come due within an hour of the real clock; a run 0.5 h old finishes at once
        {
            CloudedCore.CatchUpState s = new CloudedCore.CatchUpState(100, 100);
            CloudedCore.CatchUpAlarm p1 = new CloudedCore.CatchUpAlarm(); p1.Key = "soon"; p1.LeftH = 0.5;
            CloudedCore.CatchUpAlarm p2 = new CloudedCore.CatchUpAlarm(); p2.Key = "later"; p2.LeftH = 3;
            s.Known["soon"] = p1; s.Known["later"] = p2;
            Check(string.Join(",", CloudedCore.CatchUpParkKeys(s, 0).ConvertAll<string>(delegate(object o) { return (string)o; }).ToArray()) == "soon", "cost: park only the alarm due within an hour");
            Check(CloudedCore.CatchUpParkKeys(s, 2.5).Count == 2, "cost: park reads the real clock (3 h left, 2.5 h on = due in 0.5 h)");
            Check(!CloudedCore.CatchUpMustDrain(0.49) && CloudedCore.CatchUpMustDrain(0.5) && CloudedCore.kParkH > CloudedCore.kDrainAfterH + CloudedCore.kParkWithinH - 1,
                "cost: a run half an hour old finishes in its slice; parked time outlasts it");
        }
        // timer-list cache: same Timer object = hit; replaced (UpdateAlarmTime clone) = read again; gone = evicted; off = always read
        {
            CloudedCore.CatchUpCache c = new CloudedCore.CatchUpCache(true);
            object t1 = new object(), t2 = new object(), t3 = new object(), v;
            c.BeginPass(); Check(!c.TryGet("k1", t1, out v), "cache: first read misses"); c.Put("k1", t1, "A"); Check(!c.TryGet("k2", t2, out v), "cache: second key misses"); c.Put("k2", t2, "B"); c.EndPass(null);
            c.BeginPass(); Check(c.TryGet("k1", t1, out v) && (string)v == "A", "cache: same identity hits");
            Check(!c.TryGet("k2", t3, out v), "cache: a replaced timer (new identity) is read again"); c.Put("k2", t3, "C");
            List<object> ev = new List<object>(); Check(c.EndPass(ev) == 0 && c.Count == 2 && c.Leak == 0, "cache: hit and re-read keys both stay");
            c.BeginPass(); c.TryGet("k2", t3, out v); ev.Clear();
            Check(c.EndPass(ev) == 1 && ev.Count == 1 && (string)ev[0] == "k1" && c.Count == 1 && c.Leak == 0, "cache: a timer gone from the list is evicted (no leak)");
            Check(c.Hits == 2 && c.Reads == 3 && c.Evicts == 1 && c.Peak == 2, "cache: hit / read / evict / peak counted");
            CloudedCore.CatchUpCache lk = new CloudedCore.CatchUpCache(true);
            lk.BeginPass(); lk.Put("stray", t1, "S");
            Check(lk.Leak == 1, "cache: the leak count sees an entry no read of the pass saw");
            CloudedCore.CatchUpCache off = new CloudedCore.CatchUpCache(false);
            off.BeginPass(); off.TryGet("k1", t1, out v); off.Put("k1", t1, "A"); off.EndPass(null); off.BeginPass();
            Check(!off.TryGet("k1", t1, out v) && off.Count == 0 && off.Reads == 2, "cache: off = every pass reads every timer (the §54.7 run)");
        }
        // the cache in the run: same result as reading every timer per fire, far fewer reads
        for (int scen = 0; scen < 6; scen++)
        {
            List<FakeAlarm> a = CostScenario(scen), b = null;
            sh.Clear(); sh2.Clear(); order.Clear(); order2.Clear();
            CloudedCore.CatchUpCache on = new CloudedCore.CatchUpCache(true), off = new CloudedCore.CatchUpCache(false);
            int x = RunFakeSliced(a, 100, scen == 5 ? 10 : 100, sh, out capped, order, 2, null, out slices, off);
            b = CostScenario(scen);
            int y = RunFakeSliced(b, 100, scen == 5 ? 10 : 100, sh2, out c2, order2, 2, null, out slices, on);
            bool same = x == y && string.Join(",", order.ToArray()) == string.Join(",", order2.ToArray()) && sh.Count == sh2.Count;
            foreach (KeyValuePair<object, double> kv in sh) { double v; same = same && sh2.TryGetValue(kv.Key, out v) && Math.Abs(v - kv.Value) < 1e-9; }
            Check(same && on.Leak == 0 && on.Count <= b.Count + 0, "cache: scenario " + scen + " same fires and moves with the cache, no leak");
            Check(on.Reads < off.Reads || off.Reads <= b.Count + 1, "cache: scenario " + scen + " reads fewer timers (" + on.Reads + " vs " + off.Reads + ")");
        }
    }

    // §54.10 scenarios: 0 daily + fruit timeout + a not-allowed alarm, 1 spoil chain, 2 window plants + spawner chain, 3 negative
    // damping, 4 GC-9 once daily, 5 a half-hour tick (cap)
    static List<FakeAlarm> CostScenario(int n)
    {
        sChain = 0;   // chain keys restart, so two builds of a scenario name their re-armed alarms alike
        List<FakeAlarm> l = new List<FakeAlarm>();
        switch (n)
        {
            case 0:
                {
                    bool added = false;
                    l.Add(new FakeAlarm { Key = "grow", Left = 17, Period = 24, Allowed = true, OnFire = delegate(CloudedCore.CatchUpAlarm a) { if (!added) { added = true; l.Add(new FakeAlarm { Key = "timeout", Left = 10, Allowed = true }); } } });
                    l.Add(new FakeAlarm { Key = "other", Left = 1, Allowed = false });
                    l.Add(new FakeAlarm { Key = "late", Left = 140, Allowed = true });
                    break;
                }
            case 1:
                {
                    int step = 0; CloudedCore.CatchUpFire spoil = null;
                    spoil = delegate(CloudedCore.CatchUpAlarm a) { step++; if (step < 6) l.Add(new FakeAlarm { Key = "spoil" + step, Left = 8, Allowed = true, OnFire = spoil }); };
                    l.Add(new FakeAlarm { Key = "spoil0", Left = 8, Allowed = true, OnFire = spoil });
                    l.Add(new FakeAlarm { Key = "honey", Left = 6, Period = 6, Allowed = true });
                    break;
                }
            case 2:
                l.Add(new FakeAlarm { Key = "plantA", Left = 17, Period = 24, Allowed = true, Window = 48 });
                l.Add(new FakeAlarm { Key = "plantB", Left = 5, Period = 24, Allowed = true, Window = 48 });
                l.Add(Chain(l, "spawn", 3, 4, 24, "spawner", null, 0));
                break;
            case 3:
                l.Add(Chain(l, "spoilA", 8, 8, 0, "foodA", "spoil", 2));
                l.Add(Chain(l, "spoilB", 4, 8, 0, "foodB", "spoil", 2));
                l.Add(new FakeAlarm { Key = "nectar", Left = 2, Period = 24, Allowed = true });
                break;
            case 4:
                l.Add(new FakeAlarm { Key = "sale", Left = 12, Period = 24, Allowed = true, Once = true });
                l.Add(new FakeAlarm { Key = "tankdirt", Left = 3, Period = 12, Allowed = true, Once = true, Steps = 4 });
                l.Add(new FakeAlarm { Key = "grow", Left = 7, Period = 24, Allowed = true });
                break;
            default:
                l.Add(new FakeAlarm { Key = "tick", Left = 0.5, Period = 0.5, Allowed = true });
                break;
        }
        return l;
    }

    static void CatchUpPlausible()
    {
        bool capped; Dictionary<object, double> sh = new Dictionary<object, double>(); List<string> order = new List<string>();
        List<FakeAlarm> live = new List<FakeAlarm>();
        // plant growth, 30 clouded days, window 240 h: 10 fires (one per day of the window), not 30; the 5:00 phase is kept
        live.Add(new FakeAlarm { Key = "plant", Left = 17, Period = 24, Allowed = true, Window = CloudedCore.CatchUpWindowH("Plant.EvaluatePlantGrowth") });
        Check(RunFake(live, 720 + 52, 100, sh, out capped, order) == 10 && sh.Count == 0 && order[0] == "plant@549", "window: 30 days of plant growth replay the last 10 days only, hour kept");
        // dt shorter than the window = the full replay (exact for short outages)
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "plant", Left = 17, Period = 24, Allowed = true, Window = 240 });
        Check(RunFake(live, 52, 100, sh, out capped, order) == 2 && string.Join(",", order.ToArray()) == "plant@21,plant@45", "window: dt under the window = full replay");
        // spawner chain (one-shot re-armed every 4 h), 200 h out, window 24 h: starts at 176 + 3, 6 fires, not 50
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(Chain(live, "spawn", 3, 4, CloudedCore.CatchUpWindowH("ObjectSpawner.TriggerSpawn"), "spawner", null, 0));
        Check(RunFake(live, 200, 100, sh, out capped, order) == 6 && order[0].EndsWith("@179"), "window: spawner chain replays its last 24 h only");
        Check(CloudedCore.CatchUpWindowH("NectarRack.GenerateDailyBottles") == 24 && CloudedCore.CatchUpWindowH("BeekeepingBox.ProduceHoney") >= 25
            && CloudedCore.CatchUpWindowH("PreparedFood.ForceSpoil") == 0 && CloudedCore.CatchUpWindowH(null) == 0, "window: nectar one day, honey fills its 5 jars (5 x 5 h), spoil and unknown not windowed");
        // negative damping: fresh food re-arming its 8 h spoil step, 100 h out: 2 steps per food (mid-range), not 12 (Horrifying)
        live.Clear(); sh.Clear(); order.Clear();
        string g; int cap = CloudedCore.CatchUpNegCap("PreparedFood.ForceSpoil", out g);
        live.Add(Chain(live, "spoilA", 8, 8, 0, "foodA", g, cap));
        live.Add(Chain(live, "spoilB", 4, 8, 0, "foodB", g, cap));
        Check(cap == 2 && g == "spoil" && RunFake(live, 100, 100, sh, out capped, order) == 4, "negative: spoil damped to 2 steps per food");
        // trash pile: fresh -> old fires, old -> ancient (same group) is held: one ageing step at most
        live.Clear(); sh.Clear(); order.Clear();
        string tg; int tc = CloudedCore.CatchUpNegCap("TrashPile.AlarmCallbackFreshToOld", out tg);
        FakeAlarm t = new FakeAlarm { Key = "fresh", Left = 10, Allowed = true, Owner = "pile", Group = tg, Cap = tc };
        t.OnFire = delegate { live.Add(new FakeAlarm { Key = "old", Left = 20, Allowed = true, Owner = "pile", Group = tg, Cap = tc }); };
        live.Add(t);
        Check(tc == 1 && RunFake(live, 200, 100, sh, out capped, order) == 1 && string.Join(",", order.ToArray()) == "fresh@10", "negative: trash takes one ageing step");
        string ng; Check(CloudedCore.CatchUpNegCap("Plant.EvaluatePlantGrowth", out ng) == 0 && ng == null, "negative: growth (positive) has no cap");
        // fire at page-out: the damp runs before the replay, so the fire's spread / burn alarms (lot-local, once-fired by GC-9) are
        // gone with the extinguished fire: nothing fires, nothing burns (CxFireDamp order is a wiring check in run.ts)
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "TestSpread", Left = 0.05, Period = 5.0 / 60, Allowed = true, Once = true });
        live.Add(new FakeAlarm { Key = "StateChangeObjects", Left = 0.2, Allowed = true, Once = true });
        Check(RunFake(live, 6, 100, sh, out capped, order) == 2, "fire: undamped, the spread and burn alarms fire at page-in");
        live.RemoveAll(delegate(FakeAlarm f) { return f.Key == "TestSpread" || f.Key == "StateChangeObjects"; });   // ExtinguishFire disposes them
        order.Clear();
        Check(RunFake(live, 6, 100, sh, out capped, order) == 0, "fire: damped first, no burn fire at page-in");
        // docs/370 §54.8 season jump. Log: Fall began at tick 100, Winter at 200, Spring at 300 (log started at tick 0); today = Spring (300+).
        {
            long[] lt = { 100, 200, 300 }; int[] ls = { CloudedCore.kSeasonFall, CloudedCore.kSeasonWinter, CloudedCore.kSeasonSpring };
            int W = CloudedCore.kSeasonWinter, SP = CloudedCore.kSeasonSpring, SU = CloudedCore.kSeasonSummer, FA = CloudedCore.kSeasonFall;
            Check(CloudedCore.SeasonAt(lt, ls, null, 0, 50, SP) == SU, "season: before the first logged transition (Fall) it was Summer");
            Check(CloudedCore.SeasonAt(lt, ls, null, 0, 150, SP) == FA && CloudedCore.SeasonAt(lt, ls, null, 0, 250, SP) == W && CloudedCore.SeasonAt(lt, ls, null, 0, 350, SP) == SP, "season: each tick reads the last transition at or before it");
            Check(CloudedCore.SeasonAt(lt, ls, null, 0, 200, SP) == W && CloudedCore.SeasonAt(lt, ls, null, 0, 199, SP) == FA, "season: the boundary tick belongs to the new season");
            Check(CloudedCore.SeasonAt(lt, ls, null, 120, 50, SP) == SP, "season: before the log started = today's season (collapse)");
            Check(CloudedCore.SeasonAt(new long[0], new int[0], null, 0, 50, W) == W, "season: empty log = today's season");
            Check(CloudedCore.SeasonBefore(SU) == SP && CloudedCore.SeasonBefore(SP) == W && CloudedCore.SeasonBefore(W) == FA && CloudedCore.SeasonBefore(FA) == SU, "season: cycle Spring Summer Fall Winter");
            // summer -> winter (today winter, frost on): summer days grow, winter days skip; vanilla-today would skip both
            Check(CloudedCore.SeasonJumpAction(false, true, false, true, true) == CloudedCore.kSjGrow, "summer day, winter today: growth step alone");
            Check(CloudedCore.SeasonJumpAction(false, true, true, true, true) == CloudedCore.kSjSkip, "winter day, winter today: skipped");
            // winter -> spring (today thawed): winter days skip, spring days call EA's own callback (it flips the flags itself)
            Check(CloudedCore.SeasonJumpAction(false, true, true, false, true) == CloudedCore.kSjSkip, "winter day, spring today: skipped (old code grew it)");
            Check(CloudedCore.SeasonJumpAction(false, true, false, false, true) == CloudedCore.kSjCall, "spring day, spring today: EA callback as before");
            // greenhouse / indoor: no dormancy in any season, every day calls
            Check(CloudedCore.SeasonJumpAction(true, true, true, true, true) == CloudedCore.kSjCall && CloudedCore.SeasonJumpAction(true, true, false, true, true) == CloudedCore.kSjCall, "greenhouse / indoor plant: every day calls, in winter too");
            // unknown season (log not covering) or a lot without auto-grow: as before
            Check(CloudedCore.SeasonJumpAction(false, false, true, true, true) == CloudedCore.kSjCall, "season unknown: collapse to the callback");
            Check(CloudedCore.SeasonJumpAction(false, true, false, true, false) == CloudedCore.kSjCall, "no auto-grow step: the callback");
            // a window spanning the boundary: 6 daily days, 3 before tick 200 (Fall, Summer) and 3 after (Winter), today winter, frost on
            int grow = 0, skip = 0;
            for (int d = 0; d < 6; d++)
            {
                long tick = 140 + d * 20;   // 140..240, boundary at 200
                int a = CloudedCore.SeasonJumpAction(false, true, CloudedCore.SeasonAt(lt, ls, null, 0, tick, W) == W, true, true);
                if (a == CloudedCore.kSjGrow) grow++; else if (a == CloudedCore.kSjSkip) skip++;
            }
            Check(grow == 3 && skip == 3, "window across the boundary: 3 fall days grow, 3 winter days skip (not 6 skipped)");
            // docs/408 season settings live: Options can disable seasons and change lengths mid-game (EA walks only enabled seasons)
            {
                // Fall + Winter disabled: Spring began at 100 after Summer, Summer at 200 after Spring; today Summer
                long[] dt = { 100, 200 }; int[] ds = { SP, SU }, dp = { SU, SP };
                Check(CloudedCore.SeasonAt(dt, ds, dp, 0, 50, SU) == SU, "settings: before the first entry = its logged previous season (Summer), not the natural Winter");
                Check(CloudedCore.SeasonAt(dt, ds, null, 0, 50, SU) == W, "settings: without prevs the natural order (old behaviour) says Winter");
                int sk = 0;
                for (int d = 0; d < 10; d++) if (CloudedCore.SeasonJumpAction(false, true, CloudedCore.SeasonAt(dt, ds, dp, 0, 20 + d * 20, SU) == W, false, true) == CloudedCore.kSjSkip) sk++;
                Check(sk == 0, "settings: a span over a disabled Winter has no winter day to skip");
                // lengths changed mid-game: Fall 30 ticks (shortened), Winter 270 (lengthened); the log times carry the lengths
                long[] lt2 = { 100, 130, 400 }; int[] ls2 = { FA, W, SP }, lp2 = { SU, FA, W };
                Check(CloudedCore.SeasonAt(lt2, ls2, lp2, 0, 129, SP) == FA && CloudedCore.SeasonAt(lt2, ls2, lp2, 0, 130, SP) == W && CloudedCore.SeasonAt(lt2, ls2, lp2, 0, 399, SP) == W && CloudedCore.SeasonAt(lt2, ls2, lp2, 0, 400, SP) == SP, "settings: changed lengths read from the logged transition times");
                // current season disabled mid-season: EA ends it early (GetEndTimeForSeason half a transition), the log holds the early end
                long[] lt3 = { 100, 112 }; int[] ls3 = { W, SP }, lp3 = { FA, W };
                Check(CloudedCore.SeasonAt(lt3, ls3, lp3, 0, 111, SP) == W && CloudedCore.SeasonAt(lt3, ls3, lp3, 0, 112, SP) == SP, "settings: a disabled current season ends at its logged early end");
                // a record that is no season id maps to today's season, never throws
                Check(CloudedCore.SeasonAt(dt, new[] { 0, 99 }, dp, 0, 150, SU) == SU && CloudedCore.SeasonAt(dt, ds, new[] { 3 }, 0, 50, FA) == FA, "settings: a record that is no season maps to today's");
                Check(CloudedCore.SeasonAt(dt, ds, new int[0], 0, 50, SU) == W, "settings: an empty prevs list falls back to the natural order");
                Check(CloudedCore.IsSeason(SU) && CloudedCore.IsSeason(FA) && CloudedCore.IsSeason(W) && CloudedCore.IsSeason(SP) && !CloudedCore.IsSeason(0) && !CloudedCore.IsSeason(3) && !CloudedCore.IsSeason(16), "settings: season ids are EA's flags 1 2 4 8");
            }
        }
        // fishing spot net state: active 8:00, deplete 10:00, inactive 20:00. Out 9:00 day 1 -> 21:00 day 2 (dt 36): inactive, deplete set
        Check(CloudedCore.FishNet(11, 23, 13, 36) == (CloudedCore.kFnDeactivate | CloudedCore.kFnDeplete), "fish: ends on the 20:00 deactivate, deplete after the last activate");
        // out 9:00 day 1 -> 15:00 day 2 (dt 30): last activate 8:00 day 2 after the 20:00 deactivate; deplete 10:00 day 2 after it
        Check(CloudedCore.FishNet(17, 5, 19, 30) == (CloudedCore.kFnActivate | CloudedCore.kFnDeplete), "fish: active window, deplete after activate");
        // out 9:00 day 1 -> 8:30 day 2 (dt 23.5): deplete 10:00 day 1 came before the 8:00 activate, which clears it
        Check(CloudedCore.FishNet(23.5, 11.5, 1.5, 23.5) == CloudedCore.kFnActivate, "fish: a deplete before the last activate is cleared");
        // out 9:00 -> 9:30 same day (dt 0.5): nothing fired, state untouched
        Check(CloudedCore.FishNet(22.5, 10.5, 0.5, 0.5) == 0, "fish: no fire in dt = no change");
        // out 7:00 -> 9:00 (dt 2): activate fired at 8:00, deplete (10:00) not yet: active, not depleted
        Check(CloudedCore.FishNet(23, 11, 1, 2) == CloudedCore.kFnActivate, "fish: activate only");
        Check(CloudedCore.FishNet(-1, -1, -1, 50) == 0 && CloudedCore.FishNet(10, -1, -1, 50) == CloudedCore.kFnActivate, "fish: absent alarms, no deactivate alarm = stays active");
        // docs/404 rank 3 (stale once-fire): a daily alarm with an active span fires once at page-in only when its last missed fire is inside the span
        Check(CloudedCore.OnceStale(2, 24, 36, 5) && !CloudedCore.OnceStale(2, 24, 30, 5), "stale: last missed fire 10 h old is stale, 4 h old is not");
        Check(!CloudedCore.OnceStale(2, 24, 36, 0) && !CloudedCore.OnceStale(2, 0, 36, 5) && !CloudedCore.OnceStale(40, 24, 36, 5), "stale: no span, no period, or no fire due = never stale");
        Check(!CloudedCore.OnceStale(2, 24, 31, 5) && CloudedCore.OnceStale(2, 24, 31.5, 5), "stale: the span edge is inclusive");
        Check(CloudedCore.OnceSpanH("Urnstone.AlarmCallbackSpawnGhost") == 5 && CloudedCore.OnceSpanH("ScheduleFireworkShow.SetOffFireworks") == 1 && CloudedCore.OnceSpanH("Plant.EvaluatePlantGrowth") == 0 && CloudedCore.OnceSpanH(null) == 0, "stale: ghost 5 h, fireworks 1 h, others none");
        live.Clear(); sh.Clear(); order.Clear(); int skips0 = CloudedCore.StaleSkips;
        live.Add(new FakeAlarm { Key = "ghost", Left = 2, Period = 24, Allowed = true, Once = true, Span = 5 });
        Check(RunFake(live, 36, 100, sh, out capped, order) == 0 && CloudedCore.StaleSkips == skips0 + 1 && sh.Count == 0, "stale: a ghost alarm whose last fire was 22 h ago does not fire at page-in, vanilla phase kept");
        live.Clear(); sh.Clear(); order.Clear(); skips0 = CloudedCore.StaleSkips;
        live.Add(new FakeAlarm { Key = "ghost", Left = 2, Period = 24, Allowed = true, Once = true, Span = 5 });
        Check(RunFake(live, 100, 100, sh, out capped, order) == 0 && CloudedCore.StaleSkips == skips0 + 1, "stale: a 4-day outage skips the ghost once, not once per missed day");
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "ghost", Left = 20, Period = 24, Allowed = true, Once = true, Span = 5 });
        Check(RunFake(live, 36, 100, sh, out capped, order) == 1 && order[0] == "ghost@8", "stale: the same alarm 4 h after its last fire fires once");
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "daily", Left = 2, Period = 24, Allowed = true, Once = true });
        Check(RunFake(live, 36, 100, sh, out capped, order) == 1, "stale: an alarm with no known span still once-fires (unchanged)");
        live.Clear(); sh.Clear(); order.Clear();
        live.Add(new FakeAlarm { Key = "plant", Left = 2, Period = 24, Allowed = true, Span = 5 });
        Check(RunFake(live, 36, 100, sh, out capped, order) == 1, "stale: a replayed (not once-fired) alarm is never judged by the span");
        Check(CloudedCore.DailyLastFire(17, 52) == 45 && CloudedCore.DailyLastFire(5, 2) == -1 && CloudedCore.DailyLastFire(-1, 52) == -1, "fish: last daily fire in (0, dt]");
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
    // ---- seeded random equivalence (fixed seed, deterministic): each census comparison of CloudedCore against an independent
    // reference written from its comment (the spec), never from its code; 300 rounds per function, one FAIL line per function.
    const int kRounds = 300;
    // "A.Chair" / "B.Chair" share a short name; "Lamp" has no namespace
    static readonly string[] kPool = { "A.Chair", "B.Chair", "A.Table", "Sims3.Gameplay.Objects.Lamp", "Lamp", "A.Sofa", "Z.Rock" };
    static List<string> RList(Random r, string[] pool, int max)
    {
        List<string> l = new List<string>(); int n = r.Next(max + 1);
        for (int i = 0; i < n; i++) l.Add(pool[r.Next(pool.Length)]);
        return l;
    }
    static List<T> Shuffled<T>(Random r, List<T> l)
    {
        List<T> c = new List<T>(l);
        for (int i = c.Count - 1; i > 0; i--) { int j = r.Next(i + 1); T t = c[i]; c[i] = c[j]; c[j] = t; }
        return c;
    }
    static SortedDictionary<string, int> Tally(List<string> l)
    {
        SortedDictionary<string, int> d = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (string s in l) { int n; d.TryGetValue(s, out n); d[s] = n + 1; }
        return d;
    }
    static bool SameBag(List<string> a, List<string> b)
    {
        SortedDictionary<string, int> x = Tally(a), y = Tally(b);
        if (x.Count != y.Count) return false;
        foreach (KeyValuePair<string, int> p in x) { int n; if (!y.TryGetValue(p.Key, out n) || n != p.Value) return false; }
        return true;
    }
    static string Short(string full) { int i = full.LastIndexOf('.'); return i < 0 ? full : full.Substring(i + 1); }
    // spec: 32-bit FNV-1a over the class names in ordinal order, each name followed by "\n" (the fixed 0xe0d1208f vector pins the separator)
    static uint RefCensus(List<string> classes)
    {
        List<string> l = new List<string>(classes); l.Sort(string.CompareOrdinal);
        uint h = 2166136261;
        foreach (char c in string.Join("", l.ConvertAll(delegate(string s) { return s + "\n"; }).ToArray())) h = unchecked((h ^ c) * 16777619);
        return h;
    }
    // spec: "missing A x2,B; extra C" (short names, xN only past one, one entry per full name in ordinal order), "" when equal
    static string RefClassDiff(List<string> mark, List<string> now)
    {
        SortedDictionary<string, int> m = Tally(mark), n = Tally(now), all = Tally(mark); foreach (string s in now) all[s] = 1;
        List<string> miss = new List<string>(), extra = new List<string>();
        foreach (string k in all.Keys)
        {
            int a, b; m.TryGetValue(k, out a); n.TryGetValue(k, out b);
            if (a > b) miss.Add(Short(k) + (a - b > 1 ? "x" + (a - b) : ""));
            if (b > a) extra.Add(Short(k) + (b - a > 1 ? "x" + (b - a) : ""));
        }
        string r = miss.Count > 0 ? "missing " + string.Join(",", miss.ToArray()) : "";
        if (extra.Count > 0) r += (r.Length > 0 ? "; " : "") + "extra " + string.Join(",", extra.ToArray());
        return r;
    }
    // spec: tokens "+Short@Lv xN" (now holds more) / "-Short@Lv" (fewer), one per sign + short entry (summed), ordinal by token
    static string RefLevelDiff(List<string> mark, List<string> now)
    {
        SortedDictionary<string, int> m = Tally(mark), n = Tally(now), all = Tally(mark), tok = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (string s in now) all[s] = 1;
        foreach (string k in all.Keys)
        {
            int a, b, t; m.TryGetValue(k, out a); n.TryGetValue(k, out b);
            if (a == b) continue;
            string key = (a > b ? "-" : "+") + Short(k);
            tok.TryGetValue(key, out t); tok[key] = t + Math.Abs(a - b);
        }
        List<string> r = new List<string>();
        foreach (KeyValuePair<string, int> p in tok) r.Add(p.Key + (p.Value > 1 ? " x" + p.Value : ""));
        return string.Join(",", r.ToArray());
    }
    static string N3(byte s) { return s == 3 ? "both" : s == 1 ? "native" : "script"; }
    static CloudedCore.FpRec Fp(ulong id, ulong ki, byte src, int x, ulong par, uint slot, ulong lotCur, int lv)
    {
        CloudedCore.FpRec f = new CloudedCore.FpRec(); f.Id = id; f.Class = "G.Obj" + ki; f.HasKey = true; f.KT = 0x319E4F1D; f.KI = ki; f.Src = src;
        f.HasPos = true; f.PX = x; f.ParKI = par; f.Slot = slot; f.LotCur = lotCur; f.Lv = lv; return f;
    }
    static CloudedCore.FpRec FpCopy(CloudedCore.FpRec o, ulong id, byte src) { return Fp(id, o.KI, src, o.PX, o.ParKI, o.Slot, o.LotCur, o.Lv); }
    // bucket text of one IdentityDiff line: "name=N[e1; e2]" -> entries (a moved entry without its was= part); null = bucket absent
    static List<string> IdBucket(string line, string name, out int n)
    {
        n = -1; int at = line.IndexOf(" " + name + "="); if (at < 0) return null;
        int lb = line.IndexOf('[', at), rb = line.IndexOf(']', lb);
        n = int.Parse(line.Substring(at + name.Length + 2, lb - at - name.Length - 2));
        string body = line.Substring(lb + 1, rb - lb - 1);
        List<string> l = new List<string>(body.Length == 0 ? new string[0] : body.Split(new[] { "; " }, StringSplitOptions.None));
        return l.ConvertAll(delegate(string e) { int w = e.IndexOf(" was="); return w < 0 ? e : e.Substring(0, w); });
    }

    static void RandomEquivalence()
    {
        Random r = new Random(20261208);
        int bad = 0; string first = null;
        Action<bool, string> Eq = delegate(bool ok, string what) { if (!ok) { bad++; if (first == null) first = what; } };
        Action<string> Done = delegate(string fn) { Check(bad == 0, "random " + fn + ": " + bad + " of " + kRounds + " rounds differ from the reference, first: " + first); bad = 0; first = null; };
        string[] lvPool = new string[kPool.Length * 2];
        for (int i = 0; i < kPool.Length; i++) { lvPool[2 * i] = kPool[i] + "@L0"; lvPool[2 * i + 1] = kPool[i] + "@L1"; }

        for (int k = 0; k < kRounds; k++)
        {
            List<string> a = RList(r, kPool, 8), b = r.Next(3) == 0 ? Shuffled(r, a) : RList(r, kPool, 8);
            uint ha = CloudedCore.ClassCensus(a), hb = CloudedCore.ClassCensus(b);
            Eq(ha == RefCensus(a) && (ha == hb) == SameBag(a, b), "census [" + string.Join(",", a.ToArray()) + "] vs [" + string.Join(",", b.ToArray()) + "]");
        }
        Done("ClassCensus");
        for (int k = 0; k < kRounds; k++)
        {
            List<string> a = RList(r, kPool, 8), b = r.Next(4) == 0 ? Shuffled(r, a) : RList(r, kPool, 8);
            string got = CloudedCore.ClassDiff(a, b), want = RefClassDiff(a, b);
            Eq(got == want, "classdiff [" + string.Join(",", a.ToArray()) + "] vs [" + string.Join(",", b.ToArray()) + "] = '" + got + "', want '" + want + "'");
        }
        Done("ClassDiff");
        for (int k = 0; k < kRounds; k++)
        {
            List<string> a = RList(r, lvPool, 8), b = r.Next(4) == 0 ? Shuffled(r, a) : RList(r, lvPool, 8);
            string got = CloudedCore.LevelDiff(a, b), want = RefLevelDiff(a, b);
            Eq(got == want, "leveldiff [" + string.Join(",", a.ToArray()) + "] vs [" + string.Join(",", b.ToArray()) + "] = '" + got + "', want '" + want + "'");
        }
        Done("LevelDiff");
        // spec §87: an entry leaves the census when it has an id (ids may run short) that the other end holds as Sim content
        for (int k = 0; k < kRounds; k++)
        {
            List<string> c = RList(r, kPool, 8), keep = new List<string>();
            List<ulong> ids = new List<ulong>(), sim = new List<ulong>();
            int ni = r.Next(c.Count + 2); for (int i = 0; i < ni; i++) ids.Add((ulong)r.Next(1, 7));
            int ns = r.Next(4); for (int i = 0; i < ns; i++) sim.Add((ulong)r.Next(1, 7));
            int want = 0;
            for (int i = 0; i < c.Count; i++) if (i < ids.Count && sim.Contains(ids[i])) want++; else keep.Add(c[i]);
            int moved; uint got = CloudedCore.CensusWithout(c, ids, sim, out moved);
            Eq(got == RefCensus(keep) && moved == want, "census without: " + c.Count + " classes, " + ids.Count + " ids, moved " + moved + " want " + want);
        }
        Done("CensusWithout");
        // spec §83: equal when count minus held matches, the census matches and both inventory line lists hold the same lines (any order)
        for (int k = 0; k < kRounds; k++)
        {
            int ca = r.Next(5), ha = r.Next(3), cb = ca, hb = ha; uint sa = (uint)r.Next(3), sb = sa;
            List<string> ia = RList(r, kPool, 5), ib = Shuffled(r, ia);
            switch (r.Next(8))
            {
                case 0: cb++; hb++; break;                       // both shifted: still equal
                case 1: cb += r.Next(-1, 2); break;
                case 2: hb += r.Next(-1, 2); break;
                case 3: sb = (uint)r.Next(3); break;
                case 4: ib = RList(r, kPool, 5); break;
                case 5: if (r.Next(2) == 0) ia = null; else ib = null; break;
                case 6: if (ib.Count > 0) ib[r.Next(ib.Count)] = kPool[r.Next(kPool.Length)]; break;   // one line swapped, same count
            }
            bool want = ca - ha == cb - hb && sa == sb && ia != null && ib != null && SameBag(ia, ib);
            bool got;
            try { got = CloudedCore.RoundTripSame(ca, ha, sa, ia, cb, hb, sb, ib); } catch (NullReferenceException) { got = !want; }   // a throw on a null inventory fails the check
            Eq(got == want, "rt same " + ca + "-" + ha + "/" + cb + "-" + hb + " census " + sa + "/" + sb + " want " + want);
        }
        Done("RoundTripSame");
        // spec docs/376 §11: a spawned entry leaves now (and one now level entry of its class) only while now holds more of it than the
        // mark; an away "<full>@L<lv>" joins now (and its level entry joins nowLv) only while the mark holds more; one log line each
        for (int k = 0; k < kRounds; k++)
        {
            List<string> mark = RList(r, kPool, 6), now = RList(r, kPool, 6), nowLv = now.ConvertAll(delegate(string s) { return s + "@L" + r.Next(2); });
            List<string> spawned = RList(r, kPool, 3), away = RList(r, lvPool, 3), log = new List<string>();
            List<string> wNow = new List<string>(now), wLv = new List<string>(nowLv), wLog = new List<string>(); int wDelta = 0;
            foreach (string c in spawned)
            {
                if (wNow.FindAll(delegate(string s) { return s == c; }).Count <= mark.FindAll(delegate(string s) { return s == c; }).Count) continue;
                wNow.Remove(c); int li = wLv.FindIndex(delegate(string s) { return s.Substring(0, s.LastIndexOf("@L")) == c; }); if (li >= 0) wLv.RemoveAt(li);
                wLog.Add("spawned " + Short(c)); wDelta--;
            }
            foreach (string lv in away)
            {
                string c = lv.Substring(0, lv.LastIndexOf("@L"));
                if (mark.FindAll(delegate(string s) { return s == c; }).Count <= wNow.FindAll(delegate(string s) { return s == c; }).Count) continue;
                wNow.Add(c); wLv.Add(lv); wLog.Add("away " + Short(c)); wDelta++;
            }
            int got = CloudedCore.RuleRoundTrip(mark, now, nowLv, spawned, away, log);
            // which level entry of a class leaves is not spec'd: nowLv compared by class (level cut off)
            Converter<string, string> cls = delegate(string s) { return s.Substring(0, s.LastIndexOf("@L")); };
            Eq(got == wDelta && string.Join("|", log.ToArray()) == string.Join("|", wLog.ToArray()) && SameBag(now, wNow) && SameBag(nowLv.ConvertAll(cls), wLv.ConvertAll(cls)),
                "ruled: mark [" + string.Join(",", mark.ToArray()) + "] spawned [" + string.Join(",", spawned.ToArray()) + "] away [" + string.Join(",", away.ToArray()) + "] delta " + got + " want " + wDelta);
        }
        Done("RuleRoundTrip");
        // spec §82/§82.1, all 16 inputs: no reload = page-in check if paged in this world, else the row; reload: live at the save
        // (load snap) = save, born at the save = its page-in after the reload if any, else the row
        for (int m = 0; m < 16; m++)
        {
            bool rl = (m & 1) != 0, ls = (m & 2) != 0, ri = (m & 4) != 0, pi = (m & 8) != 0;
            int want = !rl ? (pi ? CloudedCore.kRtPageIn : CloudedCore.kRtRow) : ls ? CloudedCore.kRtSave : ri ? CloudedCore.kRtPageIn : CloudedCore.kRtRow;
            Eq(CloudedCore.RoundTripBase(rl, ls, ri, pi) == want, "rt base input " + m);
        }
        Done("RoundTripBase");
        // spec §145, by construction: every object has its own product key and a known fate, so the right bucket of each is known
        // without matching (shortcut: no same-key twins, the greedy order among twins is not spec'd; fixed cases cover twins)
        const ulong lot = 0xABC;
        for (int k = 0; k < kRounds; k++)
        {
            List<CloudedCore.FpRec> a = new List<CloudedCore.FpRec>(), b = new List<CloudedCore.FpRec>();
            List<string>[] want = { new List<string>(), new List<string>(), new List<string>(), new List<string>() };
            int objs = r.Next(9); ulong nextA = 1, nextB = 1000;
            for (int o = 0; o < objs; o++)
            {
                byte srcA = (byte)r.Next(1, 4), srcB = r.Next(5) < 3 ? srcA : (byte)r.Next(1, 4);
                ulong[] lots = { lot, 0, 0xDEF };
                CloudedCore.FpRec x = Fp(r.Next(6) == 0 ? 0 : nextA++, 100 + (ulong)o, srcA, r.Next(-20, 20), r.Next(2) == 0 ? 0UL : 7UL, (uint)r.Next(2), lots[r.Next(3)], r.Next(2)), y = null;
                int fate = r.Next(8);
                if (x.Id == 0 && (fate == 0 || fate == 1 || fate == 7)) fate = 2;   // an id-less mark entry is never matched by id
                ulong bid = r.Next(6) == 0 ? 0 : nextB++;
                switch (fate)
                {
                    case 0: y = FpCopy(x, x.Id, srcB); break;                                          // same id, same place
                    case 1: y = FpCopy(x, x.Id, srcB); switch (r.Next(4)) { case 0: y.PX++; break; case 1: y.Lv++; break; case 2: y.Slot++; break; default: y.LotCur = y.LotCur == lot ? 0 : lot; break; } break;
                    case 2: y = FpCopy(x, bid, srcB); if (r.Next(2) == 0) y.Lv++; break;              // remade in place (level may change)
                    case 3: y = FpCopy(x, bid, srcB); y.PX += 1 + r.Next(3); break;                    // remade, moved on the same place
                    case 4: y = FpCopy(x, bid, srcB); y.ParKI = x.ParKI == 0 ? 9UL : 0UL; break;           // remade on another parent: not matched
                    case 7: y = FpCopy(x, x.Id, srcB); y.KI = 500 + (ulong)o; y.Class = "G.Obj" + y.KI; break;   // same id, other key: matched by id
                }
                if (fate == 6) { x = null; y = Fp(bid, 100 + (ulong)o, srcB, 0, 0, 0, lot, 0); }
                if (x != null) a.Add(x);
                if (y != null) b.Add(y);
                bool matched = x != null && y != null && fate != 4;
                if (matched)
                {
                    if ((x.Src == 1) != (y.Src == 1)) want[3].Add(y.Text(lot) + " side=" + N3(x.Src) + ">" + N3(y.Src));
                    else if (x.PX != y.PX || x.Lv != y.Lv || x.ParKI != y.ParKI || x.Slot != y.Slot || x.LotCur != y.LotCur) want[2].Add(y.Text(lot));
                }
                else
                {
                    if (x != null) want[x.Src == 1 ? 3 : 0].Add(x.Text(lot) + (x.Src == 1 ? " side=-" : ""));
                    if (y != null) want[y.Src == 1 ? 3 : 1].Add(y.Text(lot) + (y.Src == 1 ? " side=+" : ""));
                }
            }
            a = Shuffled(r, a); b = Shuffled(r, b);
            int total = want[0].Count + want[1].Count + want[2].Count + want[3].Count, cap = r.Next(3) == 0 ? r.Next(total + 1) : 1000;
            string line = CloudedCore.IdentityDiff(lot, "pagein", a, b, cap);
            string[] names = { "missing", "extra", "moved", "nativeonly" };
            bool ok = total == 0 ? line == "" : line.Contains(" basis=identity total=" + total + " shown=" + Math.Min(cap, total) + " ");
            int shown = 0;
            for (int q = 0; q < 4 && ok && total > 0; q++)
            {
                int n; List<string> got = IdBucket(line, names[q], out n);
                ok = got != null && n == want[q].Count && (cap < total || SameBag(got, want[q]));
                if (ok) { foreach (string e in got) ok &= want[q].Contains(e); shown += got.Count; }
            }
            Eq(ok && (total == 0 || shown == Math.Min(cap, total)), "identity round " + k + " cap " + cap + ": '" + line + "', want " + want[0].Count + "/" + want[1].Count + "/" + want[2].Count + "/" + want[3].Count);
        }
        Done("IdentityDiff");
    }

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

    // docs/370 §220.4: a marked MovieSetPiece EA's UpdateVisualState replaced pairs with the kept piece in the same set's slot only
    static void MovieSetPairing()
    {
        string P = CloudedCore.kMovieSetPiece;
        Dictionary<ulong, bool> now = new Dictionary<ulong, bool>(); now[1] = true;
        ulong[] mI = { 0xF875 }, mP = { 0xF590 }; bool[] gone = { true };
        // 1208z bp-careers-settle-keep 0xF590003350CDCE20: Crates piece gone, the new theme piece kept in the same set's slot
        int[] r = CloudedCore.MovieSetPair(mI, mP, gone, now, new ulong[] { 0x9F63 }, new[] { P }, new ulong[] { 0xF590 }, new[] { true });
        Check(r.Length == 1 && r[0] == 0, "movieset: replacement in the same set's slot pairs");
        Check(CloudedCore.MovieSetPair(mI, mP, gone, now, new ulong[0], new string[0], new ulong[0], new bool[0])[0] == -1, "movieset: a piece missing with no replacement still differs");
        Check(CloudedCore.MovieSetPair(mI, mP, gone, now, new ulong[] { 0x9F63 }, new[] { P }, new ulong[] { 0xAAAA }, new[] { true })[0] == -1, "movieset: a replacement in a different set does not pair");
        Check(CloudedCore.MovieSetPair(mI, mP, gone, now, new ulong[] { 0x9F63 }, new[] { P }, new ulong[] { 0xF590 }, new[] { false })[0] == -1, "movieset: a kept piece off the containment slot does not pair");
        Check(CloudedCore.MovieSetPair(mI, mP, gone, now, new ulong[] { 0x9F63 }, new[] { "Sims3.Gameplay.Objects.Decorations.Sculpture" }, new ulong[] { 0xF590 }, new[] { true })[0] == -1, "movieset: another class in the slot does not pair");
        Check(CloudedCore.MovieSetPair(mI, mP, new[] { false }, now, new ulong[] { 0x9F63 }, new[] { P }, new ulong[] { 0xF590 }, new[] { true })[0] == -1, "movieset: a marked piece still alive (not replaced) does not pair");
        Dictionary<ulong, bool> has = new Dictionary<ulong, bool>(); has[0xF875] = true;
        Check(CloudedCore.MovieSetPair(mI, mP, gone, has, new ulong[] { 0x9F63 }, new[] { P }, new ulong[] { 0xF590 }, new[] { true })[0] == -1, "movieset: a marked piece on the lot now is not paired");
        Check(CloudedCore.MovieSetPair(new ulong[] { 0xF875 }, new ulong[] { 0 }, gone, now, new ulong[] { 0x9F63 }, new[] { P }, new ulong[] { 0 }, new[] { true })[0] == -1, "movieset: a piece with no recorded set does not pair");
        int[] two = CloudedCore.MovieSetPair(new ulong[] { 0xA1, 0xA2 }, new ulong[] { 0xF590, 0xF590 }, new[] { true, true }, now, new ulong[] { 0x9F63 }, new[] { P }, new ulong[] { 0xF590 }, new[] { true });
        Check(two[0] == 0 && two[1] == -1, "movieset: one replacement pairs one marked piece");
        Check(CloudedCore.MovieSetReslot(P, CloudedCore.kMovieSetSlot, 0), "movieset: a piece whose slot was emptied is put back");
        Check(!CloudedCore.MovieSetReslot(P, CloudedCore.kMovieSetSlot, 0x9F63), "movieset: an occupied slot is not touched");
        Check(!CloudedCore.MovieSetReslot(P, 1, 0), "movieset: a piece that names another slot is not moved");
        Check(!CloudedCore.MovieSetReslot("Sims3.Gameplay.Objects.Decorations.Sculpture", CloudedCore.kMovieSetSlot, 0), "movieset: another class is not moved");
        Check(CloudedCore.MovieSetPairLine(0xF590003350CDCE20, 1, 2, 3) == "cloudedborn: movieset-paired lot=0xF590003350CDCE20 mark=0x0000000000000001 kept=0x0000000000000002 set=0x0000000000000003", "movieset: pair line");
    }

    static void Main()
    {
        Generic();
        RandomEquivalence();
        MovieSetPairing();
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
        Check(CloudedCore.kApiVersion == 25, "api version 25");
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
            Check(CloudedCore.EpMarkKeep(new List<ulong> { 0xA, 0xC }, 0xC) && !CloudedCore.EpMarkKeep(new List<ulong> { 0xA }, 0xC), "ep venue mark: a target stays loaded, another lot clouds");
            Check(!CloudedCore.EpMarkKeep(null, 0xC), "ep venue mark: not a placing load / targets unknown: clouded as before");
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

        // docs/1007: camera-near ring from EA's live Lot LOD distance: vanilla 70 and no value keep exactly 250 m; Apex 300 covers
        // the worst rectangle case (largest-axis 300 = 300 sqrt 2 Euclidean) plus the scan slack
        Check(CloudedCore.CameraNearM(70) == 250f && CloudedCore.CameraNearM(0) == 250f && CloudedCore.CameraNearM(-1) == 250f, "ring vanilla 250");
        Check(CloudedCore.CameraNearM(154) == 250f && CloudedCore.CameraNearM(155) > 250f, "ring crossover 154/155");
        Check(CloudedCore.CameraNearM(300) > 300f * (float)Math.Sqrt(2) + 31f && CloudedCore.CameraNearM(300) < 300f * 1.5f + 32f, "ring Apex 300");
        Check(CloudedCore.CameraNearM(200) > CloudedCore.CameraNearM(199), "ring grows with the distance");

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
        // docs/370 §213: France Nectary keep row, its data object off any lot standing on it joins the cloud list (mutant: on-lot only fails)
        // §219.7 (France r1: Nectary readers objects=0, tomb made=0 of 70, old-instance=1 on every keep row): a data-object record that
        // loads at the world load comes back empty at the page-in, so it must be on the cloud list (flagged at the world load) via the
        // §214 snapshot; the dead-id rule alone is not enough. Data at the page-in = on the list and loaded with its own id.
        Check(CloudedCore.KeepCloudWbd(true, false, false) && CloudedCore.KeepCloudWbd(false, true, true), "§219.7 data object on the lot, or off any lot standing on it, joins the keep cloud list");
        Check(!CloudedCore.KeepCloudWbd(false, true, false) && !CloudedCore.KeepCloudWbd(false, false, true), "§219.7 data object of another lot stays off this list");
        {
            bool r1 = false, now = CloudedCore.KeepCloudWbd(false, true, true);   // r1: no snapshot, record off the list; now: the snapshot adds it
            Check(!(r1 && CloudedCore.KeepLiveAct(r1, false) == 0) && now && CloudedCore.KeepLiveAct(now, false) == 0, "§219.7 Nectary: data at the page-in only with the record on the cloud list (r1 read 0)");
        }
        // docs/370 §219 live-id twin rule + docs/1000 roles
        Check(CloudedCore.KeepLiveAct(true, false) == 0 && CloudedCore.KeepLiveAct(true, true) == 2, "§219.3 cloud-list record loads with its id unless its id is live");
        Check(CloudedCore.KeepLiveAct(false, true) == 2, "§219 off-list record with a live id = twin of a kept object");
        Check(CloudedCore.KeepLiveAct(false, false) == 0, "§219 off-list record with a dead id (EA destroyed it at world start) loads with its own id");
        Check(CloudedCore.KeepLiveOriginal(0x10u, true), "217: keep row, id live at the page-in = original (TB Salon StylingStation)");
        Check(!CloudedCore.KeepLiveOriginal(0x10u, false), "217: keep row, id not live at the page-in = a real spawn, still kept");
        Check(!CloudedCore.KeepLiveOriginal(0x02u, true), "217: no keep flag = spawn rule unchanged");
        Check(!CloudedCore.KeepLiveOriginal(0x00800000u | 0x02u, false), "217: other flags, not live = spawn");
        Check(CloudedCore.KeepLiveOriginal(0x00800000u | 0x10u, true), "217: keep bit among other flags");
        Check(CloudedCore.IdRole(true, true) == 'W' && CloudedCore.IdRole(false, true) == 'S' && CloudedCore.IdRole(true, false) == 'N' && CloudedCore.IdRole(false, false) == 'N', "docs/1000 roles W/S/N");
        // past symptoms as records of one keep row; old = every off-list record twins (§56), new = §219. Per record:
        // {onCloudList, liveAtPageIn, mustExistAfter}. Nectary: the world-builder data object (off-list, destroyed by EA at
        // StartupComplete) must exist for the replay (readers objects=0 / made=0 when it does not); kept RabbitHole + door jig
        // live (twins, destroyed); §211 doors: cloud-list records load once; a twin pair: kept Stairs live, its record twins.
        {
            bool[][] rows = {
                new bool[] { false, false, true },   // Nectary world-builder data object
                new bool[] { false, true, false },   // kept RabbitHole's own record: live -> twin destroyed (no second hole)
                new bool[] { false, true, false },   // kept Stairs (twin pair): the record's copy is destroyed
                new bool[] { true, false, true },    // §211 door on the cloud list: loads with its id, once
                new bool[] { true, true, false },    // §219.3 France door on the cloud list, already loaded by a reader: twin, no collision copy
            };
            int newBad = 0, oldBad = 0;
            foreach (bool[] r in rows)
            {
                bool madeNew = CloudedCore.KeepLiveAct(r[0], r[1]) == 0, madeOld = r[0];
                if (madeNew != r[2]) newBad++;
                if (madeOld != r[2]) oldBad++;
            }
            Check(newBad == 0, "§219 symptom model: Nectary data object, kept twins, §211 doors all right under the live-id rule");
            Check(oldBad > 0, "§219 symptom model: the old rule (off-list = twin) fails it (Nectary readers objects=0)");
        }
        // docs/370 §56 keep plan: rabbit holes and role givers load alone; children / parents follow; other pins refuse
        Check(CloudedCore.KeepKind("rabbit hole") && CloudedCore.KeepKind("role giver") && !CloudedCore.KeepKind("urnstone") && !CloudedCore.KeepKind(null), "keep kinds: rabbit hole, role giver only");
        // docs/370 §224: every pin key of the lot must have been checked per object
        {
            var rh = new System.Collections.Generic.List<string> { "rabbit hole" };
            Check(CloudedCore.KeepPinsCovered(rh, rh), "§224 rabbit hole checked per object: keep row");
            foreach (string hold in new[] { "urnstone", "adventure key", "tomb treasure roll", "named warp" })
                Check(!CloudedCore.KeepPinsCovered(new System.Collections.Generic.List<string> { "rabbit hole", hold }, rh), "§224 rabbit hole beside a " + hold + " hold: no keep row");
            Check(!CloudedCore.KeepPinsCovered(rh, null) && CloudedCore.KeepPinsCovered(null, null), "§224 nothing checked refuses; no mark walk: KeepPlan decides");
        }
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
        // docs/990 §3.3 keep kind "vehicle": NPC homes only, own switch, household / unknown scope exempt
        Check(CloudedCore.KeepVehicle(true, true, true, false), "vehicle on an NPC home is a kept kind");
        Check(!CloudedCore.KeepVehicle(false, true, true, false), "kCloudedKeepVehicles off: no vehicle kind");
        Check(!CloudedCore.KeepVehicle(true, true, true, true), "household / unknown-scope home: never a vehicle keep row");
        Check(!CloudedCore.KeepVehicle(true, true, false, false) && !CloudedCore.KeepVehicle(true, false, true, false), "no resident home or no vehicle: no kind");
        // car parented to its ParkingSpace (index 1), a pinning resident-vehicle hold on the car: car + space kept, the rest clouds
        kp = CloudedCore.KeepPlan(new[] { 1, -1, -1, -1 }, new[] { true, false, false, false }, new[] { true, false, false, false });
        Check(kp != null && kp[0] && kp[1] && !kp[2] && !kp[3], "vehicle keeps its holder, the home clouds");
        Check(CloudedCore.KeepPlan(new[] { -2, -1 }, new[] { true, false }, new[] { true, false }) == null, "vehicle parented off the lot refuses");
        Check(CloudedCore.KeepDesim("vehicle") && !CloudedCore.KeepDesim("role giver") && !CloudedCore.KeepDesim("vehicle+role giver") && !CloudedCore.KeepDesim(null), "only a vehicle-only row keeps the de-sim lift");
        // docs/990 §3.5 keep kind "urnstone"
        Check(CloudedCore.KeepUrn(true, true, false) && !CloudedCore.KeepUrn(false, true, false) && !CloudedCore.KeepUrn(true, true, true) && !CloudedCore.KeepUrn(true, false, false), "urn kind: switch, household / unknown scope, urns only");
        Check(CloudedCore.KeepDesim("urnstone") && CloudedCore.KeepDesim("vehicle+urnstone") && !CloudedCore.KeepDesim("urnstone+role giver"), "urn rows keep the de-sim lift, role-giver rows drop it");
        // docs/990 §3.2 keep kind "role set" (M5 givers + partners)
        {
            List<string> part = new List<string>();
            CloudedCore.KeepAddPartners(new[] { "PianoGrand", "Piano", "BandInstrument" }, part);
            CloudedCore.KeepAddPartners(new[] { "BarProfessional", "BarAdvanced" }, part);
            Check(part.Contains("BandInstrument") && part.Contains("BarExtender") && part.Contains("BarAdvanced") && part.Count == 3, "M5 partners: piano instruments, bars + extenders");
            Check(CloudedCore.KeepRoleKind(true, true, new[] { "Register" }, part, false) == "role giver" && CloudedCore.KeepRoleKind(false, true, new[] { "Register" }, part, true) == "role giver", "plain giver unchanged (switch / exempt do not matter)");
            Check(CloudedCore.KeepRoleKind(true, true, new[] { "PianoGrand", "Piano" }, part, false) == "role set" && CloudedCore.KeepRoleKind(false, true, new[] { "PianoGrand", "Piano" }, part, false) == null, "M5 giver: role set on, refused off");
            Check(CloudedCore.KeepRoleKind(true, false, new[] { "GuitarElectric", "BandInstrument" }, part, false) == "role set" && CloudedCore.KeepRoleKind(true, false, new[] { "Bench" }, part, false) == null, "partner kept, other objects not");
            Check(CloudedCore.KeepRoleKind(true, true, new[] { "VelvetRopes" }, part, true) == null && CloudedCore.KeepRoleKind(true, false, new[] { "BarExtender" }, part, true) == null, "exempt lot: no role set");
            Check(CloudedCore.KeepPartners("Bench") == null && !CloudedCore.KeepDesim("role set"), "non-M5 has no partners; role-set rows drop the de-sim lift");
        }
        // docs/990 §3.4 keep kind "gangway"
        Check(CloudedCore.KeepGangway(true, true, false, true, false) && !CloudedCore.KeepGangway(false, true, false, true, false) && !CloudedCore.KeepGangway(true, true, true, true, false) && !CloudedCore.KeepGangway(true, true, false, false, false) && !CloudedCore.KeepGangway(true, true, false, true, true) && !CloudedCore.KeepGangway(true, false, false, true, false), "gangway kind: switch, hull bound, Isla Paradiso, household / houseboat scope, gangways only");
        Check(!CloudedCore.KeepDesim("gangway"), "gangway rows drop the de-sim lift");
        // docs/990 §3.6 named-warp step 1
        Check(CloudedCore.WarpHolds(true, true, true, false) && !CloudedCore.WarpHolds(true, true, false, false) && CloudedCore.WarpHolds(false, true, false, false) && CloudedCore.WarpHolds(true, true, false, true) && !CloudedCore.WarpHolds(true, false, true, false), "named warp: named targets hold, sources stop; switch off / exempt lot hold as before; no link no hold");
        Check(CloudedCore.KeepKindLine(0x1AUL, "vehicle", 3, 40) == "keepkind: lot=0x000000000000001A kind=vehicle kept=3 clouded=40" && CloudedCore.KeepKindLine(1, null, 0, 0).Contains("kind=-"), "keepkind line");
        {   // rules proof line: zero rules left out, none = no line, the longest form fits one diag line
            int[] h = new int[CloudedCore.kHits];
            Check(CloudedCore.RulesLine(0x1A, h) == null, "rules line: nothing hit");
            h[CloudedCore.kHitVehicles] = 2; h[CloudedCore.kHitShell] = 1;
            Check(CloudedCore.RulesLine(0x1A, h) == "cloudedborn: rules lot=0x000000000000001A vehicles=2 shell=1", "rules line");
            for (int i = 0; i < h.Length; i++) h[i] = 999999;
            Check(CloudedCore.RulesLine(ulong.MaxValue, h).Length < CloudedCore.kDiagMax, "rules line fits one diag line");
            Check(CloudedCore.KeepHit("vehicle") == CloudedCore.kHitVehicles && CloudedCore.KeepHit("rabbit hole") == CloudedCore.kHitKeepObj
                && CloudedCore.KeepHit("urnstone") == -1 && CloudedCore.KeepHit(null) == -1, "keep hit");
            bool was = CloudedCore.OwnablesLift;
            CloudedCore.OwnablesLift = false; Check(CloudedCore.PinHit("Crib") == -1, "pin hit off");
            CloudedCore.OwnablesLift = true; Check(CloudedCore.PinHit("Crib") == CloudedCore.kHitOwnables && CloudedCore.PinHit("Bed") == -1, "pin hit on");
            CloudedCore.OwnablesLift = was;
        }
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
        // docs/370 §146: a pre-start page-in check waits for EA's world start (r1f bp: 12 lots objects=N+1/N at passes=5, the world file's data object)
        Check(CloudedCore.PreStartHold(true, false, true, 0, 0), "pre-start, world start not run: hold");
        Check(!CloudedCore.PreStartHold(true, true, true, 0, 0), "pre-start, world start ran: check");
        Check(!CloudedCore.PreStartHold(false, false, true, 0, 0), "normal page-in: never held");
        Check(!CloudedCore.PreStartHold(false, false, false, 0, 0), "normal page-in, hook missing: never held");
        // 1208o bp treededupe: the load frames ran out 600 passes before world start (every pre-start lot held=600 started=False)
        Check(CloudedCore.PreStartHold(true, false, true, CloudedCore.kWbdMaxPasses * 10, 240L * 1000 * 1000), "hook in: passes do not end the hold (4 min world load)");
        Check(CloudedCore.PreStartHold(true, false, true, 0, CloudedCore.kPreStartHoldMaxUs - 1), "hook in: held up to the time ceiling");
        Check(!CloudedCore.PreStartHold(true, false, true, 0, CloudedCore.kPreStartHoldMaxUs), "hook in: checked at the time ceiling (crash guard)");
        Check(CloudedCore.PreStartHold(true, false, false, CloudedCore.kWbdMaxPasses - 1, 0), "hook missing: held below kWbdMaxPasses");
        Check(!CloudedCore.PreStartHold(true, false, false, CloudedCore.kWbdMaxPasses, 0), "hook missing: held at most kWbdMaxPasses");
        Check(CloudedCore.PreStartHold(true, false, false, 0, CloudedCore.kPreStartHoldMaxUs * 2),"hook missing: time does not end the hold, passes do");
        Check(!CloudedCore.PreStartHold(true, true, false, 0, 0), "hook missing but world start ran: check");
        // docs/370 §99: page-in count vs mark = Count+Outside at both ends (bp c1205d2: 168 listed vs 167 native, outside 1 vs 0)
        Check(CloudedCore.PageInCountSame(167, 1, 167, 1), "pagein count: outside on both ends, equal");
        Check(CloudedCore.PageInCountSame(168, 0, 167, 1), "pagein count: pre-start, the outside object now in the lot vector (168 = 167 + 1), same lot");
        Check(CloudedCore.PageInCountSame(167, 0, 167, 0), "pagein count: no outside, equal");
        Check(CloudedCore.PageInCountSame(167, 0, 167, -1), "pagein count: mark without outside info = plain count, equal");
        Check(!CloudedCore.PageInCountSame(168, 0, 167, -1), "pagein count: mark without outside info, a real +1 still differs");
        Check(!CloudedCore.PageInCountSame(169, 0, 167, 1), "pagein count: a real extra object beyond the outside one still differs");
        Check(!CloudedCore.PageInCountSame(166, 0, 167, 0), "pagein count: a missing object still differs");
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
        bank = 0; Check(!CloudedCore.SlackStep(ref bank, 33.4, 1e9) && Math.Abs(bank - CloudedCore.kSlackTrickleMs) < 1e-9, "30 fps tick (33.4 ms) earns the 0.5 ms trickle");
        bank = 3; Check(!CloudedCore.SlackStep(ref bank, 45, 1) && bank == 0, "45 ms tick is heavy: bank emptied");
        // fill floor: at least kSlackFloorLotsPerMin starts a simulated minute at any tick time. Lot need 255 ms (a 300-object lot):
        // light ticks bank it in time, heavy ones only reach it by the floor; a floor start leaves the bank alone
        foreach (double tk in new double[] { 20, 30, 33.3, 40, 60 })
        {
            double b = 0; long last = 0, now = 1000000; bool fl; int starts = 0, floors = 0;
            for (double t = 0; t < 60000; t += tk)
            {
                now += (long)(tk * 1000);
                if (CloudedCore.SlackGo(ref b, ref last, tk, CloudedCore.EstimateMs(300), now, true, out fl)) { starts++; if (fl) floors++; else b -= CloudedCore.EstimateMs(300); }
            }
            Check(starts >= CloudedCore.kSlackFloorLotsPerMin, "floor: " + tk + " ms ticks start " + starts + " lots a minute (floor " + floors + ")");
            if (tk >= CloudedCore.kSlackHeavyMs) Check(floors == starts && b == 0, "floor: " + tk + " ms ticks start only by the floor, bank untouched");
        }
        { double b = 0; long last = 0, now = 60000; bool fl;
          Check(!CloudedCore.SlackGo(ref b, ref last, 60, 20, now, false, out fl) && last == 0, "floor: never while the live gate is shut");
          Check(CloudedCore.SlackGo(ref b, ref last, 60, 20, now, true, out fl) && fl && last == now, "floor: the first live call of a world starts one");
          Check(!CloudedCore.SlackGo(ref b, ref last, 60, 20, now + CloudedCore.kSlackFloorGapUs - 1, true, out fl), "floor: none before the gap");
          Check(CloudedCore.SlackGo(ref b, ref last, 60, 20, now + CloudedCore.kSlackFloorGapUs, true, out fl) && fl, "floor: due after 60/kSlackFloorLotsPerMin s"); }
        // docs/370 §154 floor-sliced fill, the CbStep frame shape: a lot in flight gets one slice of FloorSliceMs(slack preload budget)
        // and nothing else starts; else SlackGo may start one (its first slice in the same frame). Heavy ticks (40/60 ms) have no
        // slack, so only the floor starts there. Lots of 300 and 726 objects (EstimateMs); one slice per frame at most.
        Check(CloudedCore.FloorSliceMs(0) == CloudedCore.kSlackFloorSliceMs && CloudedCore.FloorSliceMs(-3) == CloudedCore.kSlackFloorSliceMs && CloudedCore.FloorSliceMs(9) == 9, "floor slice: at least kSlackFloorSliceMs, more from the slack");
        Check(CloudedCore.FloorWholeLine(0xAE66005049690C10UL, 300, "native-off", 2) == "cloudedborn: floor-whole lot=0xAE66005049690C10 objects=300 why=native-off count=2", "floor-whole line");
        foreach (int objs in new int[] { 300, 726 })
            foreach (double tk in new double[] { 20, 30, 40, 60 })
            {
                double b = 0, left = 0, work = CloudedCore.EstimateMs(objs), maxSlice = 0; long last = 0, now = 1000000; bool fl; int done = 0, maxPerFrame = 0, floors = 0;
                for (double t = 0; t < 60000; t += tk)
                {
                    now += (long)(tk * 1000);
                    int slices = 0;
                    double normal = Math.Max(0, Math.Min(10, 33 - tk));   // CloudedSlicedCore.BudgetMs preload: min(kMaxMs, slack)
                    if (left > 0) { double s = Math.Min(left, CloudedCore.FloorSliceMs(normal)); left -= s; slices++; maxSlice = Math.Max(maxSlice, s); if (left <= 0) done++; }
                    else if (CloudedCore.SlackGo(ref b, ref last, tk, work, now, true, out fl))
                    {
                        if (fl) { floors++; double s = Math.Min(work, CloudedCore.FloorSliceMs(normal)); left = work - s; slices++; maxSlice = Math.Max(maxSlice, s); if (left <= 0) done++; }
                        else { b -= work; done++; }   // a slack start: the bank paid for it (today's path)
                    }
                    maxPerFrame = Math.Max(maxPerFrame, slices);
                }
                Check(done >= CloudedCore.kSlackFloorLotsPerMin, "floor-sliced: " + objs + " objects at " + tk + " ms ticks: " + done + " lots in a minute (floor starts " + floors + ")");
                Check(maxPerFrame <= 1 && maxSlice <= Math.Max(CloudedCore.kSlackFloorSliceMs, 10) + 1e-9, "floor-sliced: " + objs + " objects at " + tk + " ms ticks: at most one slice a frame (max " + maxPerFrame + ", " + maxSlice.ToString("F1") + " ms)");
                if (tk >= CloudedCore.kSlackHeavyMs) Check(floors >= CloudedCore.kSlackFloorLotsPerMin && maxSlice == CloudedCore.kSlackFloorSliceMs, "floor-sliced: heavy " + tk + " ms ticks slice at kSlackFloorSliceMs only");
            }
        // docs/370 §155 read slicing, the SpiSlice frame shape: the begin defers ReadObjects (the begin keeps only the stream copy and
        // the class / object tables, kHead of it [inferred]); while records are left a frame runs ONE read slice (ReadSliceMore over
        // EA's record order) and no native slice; then the creates slice as before. Begin = 320/761 of the work (M0), records = 3 per
        // object [inferred], every 40th record a 2 ms graph (one record may pull its references in). Floor still >= 3 lots/min.
        foreach (int objs in new int[] { 300, 726 })
            foreach (double tk in new double[] { 20, 30, 40, 60 })
            {
                const double kHead = 0.1, kBegin = 320.0 / 761;
                double work = CloudedCore.EstimateMs(objs), begin = work * kBegin, rest = work - begin, b = 0, nativeLeft = 0, maxFrame = 0, maxRead = 0;
                int nrec = objs * 3; double per = begin * (1 - kHead) / nrec;
                long last = 0, now = 1000000; bool fl; int done = 0, maxPerFrame = 0, readSlices = 0; bool inFlight = false;
                CloudedSlicedCore.ReadCursor cur = null; int prevIdx = -1, prevPass = 0; bool orderOk = true;
                for (double t = 0; t < 60000; t += tk)
                {
                    now += (long)(tk * 1000);
                    int slices = 0; double frame = 0;
                    double normal = Math.Max(0, Math.Min(10, 33 - tk)), sl = CloudedCore.FloorSliceMs(normal);
                    if (inFlight && !CloudedSlicedCore.ReadDone(cur))
                    {
                        int n = 0, i, pass; double el = 0;
                        while (CloudedSlicedCore.ReadSliceMore(n, (long)(el * 1000), (long)(sl * 1000)) && CloudedSlicedCore.ReadNext(cur, out i, out pass))
                        {
                            if (pass == prevPass ? i != prevIdx - 1 : !(pass == 1 && prevIdx == 0 && i == nrec - 1)) orderOk = false;
                            prevIdx = i; prevPass = pass; n++; el += i % 40 == 0 ? 2 : per;
                        }
                        slices++; readSlices++; frame = el; maxRead = Math.Max(maxRead, el);
                    }
                    else if (inFlight)
                    {
                        double s = Math.Min(nativeLeft, sl); nativeLeft -= s; slices++; frame = s;
                        if (nativeLeft <= 0) { inFlight = false; done++; }
                    }
                    else if (CloudedCore.SlackGo(ref b, ref last, tk, work, now, true, out fl))
                    {
                        if (fl) { inFlight = true; cur = new CloudedSlicedCore.ReadCursor(nrec); prevIdx = nrec; prevPass = 0; nativeLeft = rest; frame = begin * kHead; slices++; }
                        else { b -= work; done++; }
                    }
                    maxPerFrame = Math.Max(maxPerFrame, slices); maxFrame = Math.Max(maxFrame, frame);
                }
                Check(done >= CloudedCore.kSlackFloorLotsPerMin, "read-sliced: " + objs + " objects at " + tk + " ms ticks: " + done + " lots in a minute");
                Check(maxPerFrame <= 1, "read-sliced: " + objs + " objects at " + tk + " ms ticks: at most one slice (read or native) a frame");
                Check(readSlices > 1 && maxRead <= CloudedCore.FloorSliceMs(Math.Max(0, Math.Min(10, 33 - tk))) + 2 + 1e-9, "read-sliced: " + objs + " objects at " + tk + " ms ticks: read in " + readSlices + " slices, max " + maxRead.ToString("F1") + " ms (budget + one record's graph)");
                Console.WriteLine("read-sliced model: " + objs + " objects at " + tk + " ms ticks: " + done + " lots/min, read slices " + readSlices + ", worst frame " + maxFrame.ToString("F1") + " ms (whole begin " + begin.ToString("F0") + " ms)");
                Check(orderOk, "read-sliced: EA's record order (pass 0 then 1, each from the last record down)");
                Check(maxFrame < begin, "read-sliced: " + objs + " objects at " + tk + " ms ticks: worst frame " + maxFrame.ToString("F1") + " ms < the whole begin " + begin.ToString("F0") + " ms");
            }
        { CloudedSlicedCore.ReadCursor c = new CloudedSlicedCore.ReadCursor(0); int i, p; Check(CloudedSlicedCore.ReadDone(c) && !CloudedSlicedCore.ReadNext(c, out i, out p), "read cursor: 0 records is done"); }
        { CloudedSlicedCore.ReadCursor c = new CloudedSlicedCore.ReadCursor(3); int i, p; string s = ""; while (CloudedSlicedCore.ReadNext(c, out i, out p)) s += p + ":" + i + " "; Check(s == "0:2 0:1 0:0 1:2 1:1 1:0 ", "read cursor: EA's order (" + s + ")"); }
        Check(CloudedSlicedCore.ReadSliceMore(0, 99999, 1) && !CloudedSlicedCore.ReadSliceMore(1, 4000, 4000) && CloudedSlicedCore.ReadSliceMore(1, 3999, 4000), "read slice: at least one record, then while under budget");
        Check(CloudedSlicedCore.ReadDoneLine(0xAE66005049690C10UL, 900, 12, 4310, "sliced") == "sliced-pagein: read-sliced lot=0xAE66005049690C10 records=900 slices=12 max-slice-us=4310 end=sliced", "read-sliced line");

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
        // §33 -> docs/1000 N rows: rerun19 stone lot, two N rows at the page-in, one left now: subtract 1 (objects 16/16, not 15)
        Check(CloudedCore.CountNow(1 + 1 + 6 + 16, 0, 1, 0, NL(L2(0xA1UL, 0xA2UL), new ulong[] { 0xA1UL }, null, null)) == 6 + 16, "rerun19 stone lot: one of two N rows left counts 1");
        // §59 gape3 bp park: native 71 = 69 lot + kept stone + 1 Sim; the Sim leaves the count (was 70/69, census equal)
        Check(CloudedCore.CountNow(CloudedCore.NativeLessSims(71, 1), 0, 1, 0, 0) == 69, "Sim on the lot: out of the count");
        Check(CloudedCore.CountNow(2 + 26, 0, 0, 0, NL(L2(0xA1UL, 0), new ulong[] { 0xA1UL, 0xC3UL }, null, null)) == 27, "a new native-only object after the page-in is no N row: the count differs");
        Check(CloudedCore.CountNow(1 + 26, 0, 0, 0, NL(L2(0xA1UL, 0), new ulong[] { 0xA1UL }, new Dictionary<ulong, bool> { { 0xA1UL, true } }, null)) == 27, "an N row the lot query lists now is content again");
        Check(!CloudedCore.NRowLeft(true, false, true) && !CloudedCore.NRowLeft(false, false, false) && CloudedCore.NRowLeft(true, false, false), "N row ruled out (effect, Sim, spirit) or not an N row: not subtracted");
        Check(CloudedCore.NativeLessSims(-1, 2) == -1 && CloudedCore.NativeLessSims(1, 3) == 0, "unreadable stays -1, never below 0");
        // §58: a first-try lag at Play (rc1i / rerun19: 14 vacant lots -7, each in on the 5 s retry) waits uncounted, up to the cap
        Check(CloudedCore.SettleWait(0, CloudedCore.kLagView), "script view behind the native list: wait, no failure");
        Check(CloudedCore.SettleWait(0, CloudedCore.kLagDestroy), "placeholders destroyed, still listed: wait, no failure");
        Check(CloudedCore.SettleWait(CloudedCore.kSettleMaxTries - 1, CloudedCore.kLagView), "last uncounted try still waits");
        Check(!CloudedCore.SettleWait(CloudedCore.kSettleMaxTries, CloudedCore.kLagDestroy), "cap reached: counted failure and backoff (the ceiling)");
        Check(!CloudedCore.SettleWait(0, CloudedCore.kLagNone), "a real refusal (in use, household, retry foreign) counts at once");
        Check(!CloudedCore.SettleWait(0, 7) && !CloudedCore.SettleWait(-1, CloudedCore.kLagView), "unknown lag or odd tries: counted");
        Check(CloudedCore.LagName(CloudedCore.kLagView) == "view" && CloudedCore.LagName(CloudedCore.kLagDestroy) == "destroy" && CloudedCore.LagName(0) == "none", "lag names");
        // l3 1208n BP Floodgate Apartments: a household lot while the active household is unknown (load) waits uncounted until play flow
        Check(CloudedCore.SettleWait(CloudedCore.kSettleMaxTries, CloudedCore.kLagHousehold), "household unknown: waits past the view cap");
        Check(CloudedCore.SettleWait(CloudedCore.kSettleHouseholdMaxTries - 1, CloudedCore.kLagHousehold), "household unknown: last uncounted try waits");
        Check(!CloudedCore.SettleWait(CloudedCore.kSettleHouseholdMaxTries, CloudedCore.kLagHousehold), "household unknown: cap reached, counted (ceiling)");
        Check(!CloudedCore.SettleWait(-1, CloudedCore.kLagHousehold), "household unknown: odd tries counted");
        Check(CloudedCore.LagName(CloudedCore.kLagHousehold) == "household", "lag name household");
        // docs/1000 §4 twin rule (§219.2): S rows vs lot objects by key + level + spot, each once (replaces §17 SpawnTwins, §192 ReplayTwins)
        {
            float[] at = { 1f, 0f, 1f };
            Check(ST(new[] { "K.Coin" }, new[] { 0 }, new[] { at }, new[] { "K.Coin", "K.Chair" }, new[] { 0, 0 }, new[] { new float[] { 5f, 0f, 5f }, at }) == 0, "the layer's own coin pile elsewhere is no twin");
            // symptom §17 (China roundtrip `kept-settle twins=1`): the old class count read a same-class layer object anywhere as a twin
            Check(ST(new[] { "K.Coin" }, new[] { 0 }, new[] { at }, new[] { "K.Coin" }, new[] { 0 }, new[] { new float[] { 5f, 0f, 5f } }) == 0 && OldClassTwins(new[] { "K.Coin", "K.Coin" }, new[] { "K.Coin" }) == 1, "symptom §17: coin pile elsewhere, old class rule twin, new none");
            Check(ST(new[] { "K.Coin" }, new[] { 0 }, new[] { at }, new[] { "K.Coin" }, new[] { 0 }, new[] { new float[] { 1.04f, 0f, 0.96f } }) == 1, "same key at the same spot is a twin");
            Check(ST(new[] { "K.Coin" }, new[] { 0 }, new[] { at }, new[] { "K.Coin" }, new[] { 0 }, new[] { new float[] { 1.2f, 0f, 1f } }) == 0, "0.2 away is not the same spot");
            Check(ST(new[] { "K.Coin" }, new[] { 0 }, new[] { at }, new[] { "K.Bag" }, new[] { 0 }, new[] { at }) == 0, "another key at the spot is no twin");
            Check(ST(new[] { "K.Coin" }, new[] { 0 }, new[] { at }, new[] { "K.Coin" }, new[] { 1 }, new[] { at }) == 0, "another level at the spot is no twin");
            Check(ST(new[] { "K.Coin" }, new[] { 0 }, new[] { at }, new[] { "K.Coin" }, new[] { 0 }, new float[][] { null }) == 0, "layer position unread is no twin");
            Check(ST(new[] { "K.Coin", "K.Coin" }, new[] { 0, 0 }, new[] { at, at }, new[] { "K.Coin" }, new[] { 0 }, new[] { at }) == 1, "one layer object pairs once (two kept at one spot: one twin)");
            ulong[] sI = { 100, 101 }, pr = new ulong[2];
            Check(CloudedCore.SpotTwins(sI, new[] { "K.Coin", "K.Coin" }, new[] { 0, 0 }, new[] { at, at }, sI, new[] { "K.Coin", "K.Coin" }, new[] { 0, 0 }, new[] { at, at }, pr) == 0, "two S rows at one spot are not each other's twin");
            Check(CloudedCore.SpotTwins(new ulong[] { 100 }, new[] { "K.Coin" }, new[] { 0 }, new[] { at }, new ulong[] { 7 }, new[] { "K.Coin" }, new[] { 0 }, new[] { at }, pr) == 1 && pr[0] == 7, "pair names the layer id (ledger alias)");
        }
        // class diff of a differing page-in (rerun8 -21: one Ingredient fewer)
        List<string> mk = new List<string> { "G.Ingredient", "G.Ingredient", "G.PlantBoxwood", "G.LotPond" };
        Check(CloudedCore.ClassDiff(mk, new List<string> { "G.Ingredient", "G.PlantBoxwood", "G.LotPond" }) == "missing Ingredient", "diff names the missing class");
        Check(CloudedCore.ClassDiff(mk, new List<string> { "G.Ingredient", "G.Ingredient", "G.PlantBoxwood", "G.LotPond", "G.Chair" }) == "extra Chair", "diff names an extra class");
        Check(CloudedCore.ClassDiff(mk, new List<string> { "G.PlantBoxwood", "G.Chair", "G.LotPond" }) == "missing Ingredientx2; extra Chair", "diff both ways, counted");
        Check(CloudedCore.ClassDiff(mk, new List<string>(mk)) == "", "equal lists: empty diff");
        {
            // docs/370 §110 roundtrip-native: 1 = kept both ends, 2 = destroyed after the load, 3 = proxy lost, 4 = new at the reload
            List<string> nl = CloudedCore.NativeIdLines("h", new List<ulong> { 1, 2, 3 }, new List<string> { "k1", "k2", "k3" }, new List<bool> { true, false, true },
                new List<ulong> { 1, 3, 4 }, new List<string> { "k1", "k3", "k4" }, new List<bool> { true, false, false },
                new List<ulong> { 1, 3, 9 }, new List<ulong> { 1 }, 16);
            Check(nl.Count == 4, "native ids: one line per kind");
            Check(nl.Count == 4 && nl[0] == "h missing 0000000000000002:k2:n", "native ids: destroyed after the load named with its key");
            Check(nl.Count == 4 && nl[1] == "h extra 0000000000000004:k4:n", "native ids: new at the reload");
            Check(nl.Count == 4 && nl[2] == "h noproxy 0000000000000003:k3", "native ids: proxy at the save, none at the reload");
            Check(nl.Count == 4 && nl[3] == "h scriptgone 0000000000000003 native=yes proxy=no 0000000000000009 native=no proxy=no", "native ids: script ids gone, native/proxy state");
            List<ulong> many = new List<ulong>(); List<string> mkeys = new List<string>(); List<bool> mpx = new List<bool>();
            for (ulong i = 0; i < 100; i++) { many.Add(i); mkeys.Add("k"); mpx.Add(false); }
            List<string> capped = CloudedCore.NativeIdLines("h", many, mkeys, mpx, new List<ulong>(), new List<string>(), new List<bool>(), new List<ulong>(), new List<ulong>(), 16);
            Check(capped.Count == 16 && capped[0].Split(' ').Length == 6, "native ids: 4 entries a line, capped at 16 lines");
            Check(CloudedCore.NativeIdLines("h", many, mkeys, mpx, many, mkeys, mpx, many, many, 16).Count == 0, "native ids: equal ends log nothing");
        }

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

            // docs/370 §145: identity diff of both sources (id, then key + place + pos for remade objects, then key + place = moved)
            {
                Func<ulong, ulong, byte, int, CloudedCore.FpRec> F = delegate(ulong id, ulong ki, byte src, int x)
                {
                    CloudedCore.FpRec r = new CloudedCore.FpRec(); r.Id = id; r.Class = "G.Obj" + ki; r.HasKey = true; r.KT = 0x319E4F1D; r.KI = ki; r.Src = src;
                    r.HasPos = true; r.PX = x; r.LotCur = 0xABC; return r;
                };
                // same set, every object remade (new ids, same key + place + pos): equal
                List<CloudedCore.FpRec> ma = new List<CloudedCore.FpRec> { F(1, 10, 3, 5), F(2, 10, 3, 7), F(3, 11, 3, 9) };
                List<CloudedCore.FpRec> nb = new List<CloudedCore.FpRec> { F(21, 10, 3, 7), F(22, 10, 3, 5), F(23, 11, 3, 9) };
                Check(CloudedCore.IdentityDiff(0xABC, "pagein", ma, nb, 24) == "", "identity: remade objects match by key + place + pos");
                // r1e case: one more native-only entry now; one object moved; one missing; one script extra
                nb = new List<CloudedCore.FpRec> { F(21, 10, 3, 7), F(22, 10, 3, 6), F(30, 12, 1, 0), F(31, 13, 2, 4) };
                nb[2].Fl = 2; nb[2].Class = "NoScript";
                CloudedCore.FpRec inv = F(31, 13, 2, 4); inv.InvK = 1; inv.InvT = "Sim"; inv.InvId = 0x77; inv.Name = "Cell Phone"; nb[3] = inv;
                string idd = CloudedCore.IdentityDiff(0xABC, "pagein", ma, nb, 24);
                Check(idd.StartsWith("cloudedborn: objdiff lot=0x0000000000000ABC via=pagein basis=identity total=4 shown=4 missing=1[id=0x0000000000000003 class=Obj11 "), "identity: summary + missing names the object: " + idd);
                Check(idd.Contains(" extra=1[id=0x000000000000001F class=Obj13 key=0x319E4F1D-0x00000000-0x000000000000000D name=Cell_Phone src=script inv=sim:Sim:0x0000000000000077 lot=this level=0 pos=0.4,0,0]"), "identity: extra names inventory owner + catalog name");
                Check(idd.Contains(" moved=1[id=0x0000000000000016 class=Obj10 ") && idd.Contains("was=lot:this,level:0,pos:0.5,0,0]"), "identity: moved shows where it was");
                Check(idd.Contains(" nativeonly=1[id=0x000000000000001E class=NoScript key=0x319E4F1D-0x00000000-0x000000000000000C src=native lot=this level=0 pos=0,0,0 flags=no-target side=+]"), "identity: native-only entry named with its side: " + idd);
                // a script-listed object at the mark that only the native vector lists now
                List<CloudedCore.FpRec> sa = new List<CloudedCore.FpRec> { F(5, 14, 3, 1) }, sb = new List<CloudedCore.FpRec> { F(5, 14, 1, 1) };
                Check(CloudedCore.IdentityDiff(1, "pagein", sa, sb, 24).Contains("nativeonly=1[id=0x0000000000000005 ") && CloudedCore.IdentityDiff(1, "pagein", sa, sb, 24).EndsWith(" side=both>native]"), "identity: source change to native-only");
                // cap: 30 missing, 24 shown, total 30
                List<CloudedCore.FpRec> big2 = new List<CloudedCore.FpRec>();
                for (ulong i = 1; i <= 30; i++) big2.Add(F(i, 15, 3, (int)i));
                idd = CloudedCore.IdentityDiff(2, "pagein", big2, new List<CloudedCore.FpRec>(), 24);
                Check(idd.Contains("total=30 shown=24 missing=30[") && idd.Split(';').Length == 24, "identity: capped at 24 entries with the total");
                Check(CloudedCore.FpFits(1024, 0) && !CloudedCore.FpFits(1025, 0) && !CloudedCore.FpFits(10, 39995), "identity: memory bound per lot and total");
                // §145.7 re-cloud: owner-slotted native effects (no position) by effect key + owner key + slot; a lost one is nativeonly side=-
                Func<ulong, ulong, uint, CloudedCore.FpRec> X = delegate(ulong id, ulong ki, uint slot)
                {
                    CloudedCore.FpRec r = new CloudedCore.FpRec(); r.Id = id; r.Class = "NoScript"; r.HasKey = true; r.KT = 0x2DA18F83; r.KI = ki; r.Src = 1; r.Fl = 2;
                    r.LotCur = 0xABC; r.OwnK = 1; r.OwnT = "LoveTesterMachine"; r.OwnId = 0x40; r.ParKI = 0x99; r.Slot = slot; return r;
                };
                List<CloudedCore.FpRec> ra = new List<CloudedCore.FpRec> { F(0x40, 0x99, 3, 1), X(0x41, 0xABCD0001, 0x11), X(0x42, 0xABCD0002, 0x12) };
                List<CloudedCore.FpRec> rb = new List<CloudedCore.FpRec> { F(0x40, 0x99, 3, 1), X(0x51, 0xABCD0001, 0x11) };
                idd = CloudedCore.IdentityDiff(0xABC, "recloud", ra, rb, 24);
                Check(idd == "cloudedborn: objdiff lot=0x0000000000000ABC via=recloud basis=identity total=1 shown=1 missing=0[] extra=0[] moved=0[] nativeonly=1[id=0x0000000000000042 class=NoScript key=0x2DA18F83-0x00000000-0x00000000ABCD0002 src=native parent=LoveTesterMachine:0x0000000000000040 slot=0x00000012 lot=this level=0 pos=- flags=no-target side=-]", "identity recloud: the lost owner effect is named, the remade one pairs: " + idd);
            }
            // docs/370 §104 R1: only the effect type leaves the count, never an OBJD native-only entry
            Check(CloudedCore.NativeOnlyOut(0x2DA18F83) && !CloudedCore.NativeOnlyOut(0x319E4F1D) && !CloudedCore.NativeOnlyOut(0), "R1: effect type out, OBJD and unknown counted");
            // §104 R3: mark keys vs check keys diff per key (missing / extra), equal keys pair; class entries still pair by class
            List<CloudedCore.ObjRec> mk3 = new List<CloudedCore.ObjRec> { R(0, "G.Chair", "-", "-") }, nw3 = new List<CloudedCore.ObjRec> { R(9, "G.Chair", "1,1,1", "-") };
            CloudedCore.AddNoScript(mk3, new List<string> { "319e4f1d:00000000:0000000000000b86", "319e4f1d:00000000:0000000000000b87" });
            CloudedCore.AddNoScript(nw3, new List<string> { "319e4f1d:00000000:0000000000000b86", "319e4f1d:00000000:0000000000000c1f" });
            d = CloudedCore.ObjDiff(7, "pagein", mk3, nw3, 40, "classcount", null);
            Check(d.Count == 3 && d[0].Contains("missing=1 extra=1") && d[1].Contains("kind=missing class=<no_script> key=319e4f1d:00000000:0000000000000b87") && d[2].Contains("kind=extra class=<no_script> key=319e4f1d:00000000:0000000000000c1f"), "R3: no-script keys diff by key");
            List<CloudedCore.ObjRec> nw4 = new List<CloudedCore.ObjRec> { R(9, "G.Chair", "1,1,1", "-") };
            CloudedCore.AddNoScript(nw4, new List<string> { "319e4f1d:00000000:0000000000000b87", "319e4f1d:00000000:0000000000000b86" });
            Check(CloudedCore.ObjDiff(8, "pagein", mk3, nw4, 40, "classcount", null).Count == 0, "R3: same keys in any order: no row");
            CloudedCore.AddNoScript(nw4, null); Check(nw4.Count == 3, "R3: null keys add nothing");
            // §104 R2: spawn r2Sets 3 levels deep (spawner -> spawner -> spawner -> jig), cycles once, unreadable set skipped
            Dictionary<string, List<KeyValuePair<ulong, object>>> r2Sets = new Dictionary<string, List<KeyValuePair<ulong, object>>>();
            r2Sets["A"] = new List<KeyValuePair<ulong, object>> { new KeyValuePair<ulong, object>(10, "B"), new KeyValuePair<ulong, object>(11, null) };
            r2Sets["B"] = new List<KeyValuePair<ulong, object>> { new KeyValuePair<ulong, object>(20, "C"), new KeyValuePair<ulong, object>(10, "B") };
            r2Sets["C"] = new List<KeyValuePair<ulong, object>> { new KeyValuePair<ulong, object>(30, "D") };
            r2Sets["D"] = new List<KeyValuePair<ulong, object>> { new KeyValuePair<ulong, object>(40, null) };
            CloudedCore.SpawnSetOf r2Of = delegate(object s) { List<KeyValuePair<ulong, object>> l; return r2Sets.TryGetValue((string)s, out l) ? l : null; };
            Dictionary<ulong, bool> r2Sp = CloudedCore.SpawnWalk(new List<object> { "A", "X" }, r2Of, 3);
            Check(r2Sp.Count == 4 && r2Sp.ContainsKey(10) && r2Sp.ContainsKey(11) && r2Sp.ContainsKey(20) && r2Sp.ContainsKey(30) && !r2Sp.ContainsKey(40), "R2: spawn walk 3 levels, unreadable root skipped");
            List<ulong> r2Ids = new List<ulong> { 5, 10, 30, 7 }; List<string> r2Cls = new List<string> { "a", "b", "c", "d" }, r2Lv = new List<string> { "a@L0", "b@L0", "c@L0", "d@L0" };
            Check(CloudedCore.SpawnOut(r2Ids, r2Cls, r2Lv, r2Sp) == 2 && r2Ids.Count == 2 && r2Ids[0] == 5 && r2Ids[1] == 7 && r2Cls[1] == "d" && r2Lv[1] == "d@L0", "R2: spawn-set r2Ids leave the parallel lists");
            Check(CloudedCore.SpawnOut(r2Ids, r2Cls, r2Lv, null) == 0 && r2Ids.Count == 2, "R2: no r2Sets: nothing leaves");
            {   // docs/370 §232 (bp Butterfly Esplanade 0x6C1100342B1C14A0, 98/99 outside=1/0 worth 73416/73943): CbSpawnOut's arithmetic
                const ulong bird = 0xB1UL, seed = 0x5EUL, held = 0x1AUL, stray = 0x57UL;
                Dictionary<ulong, bool> sp = new Dictionary<ulong, bool>(); sp[bird] = true; sp[seed] = true; sp[held] = true;
                int c, w, o;
                // the wild bird: listed from the global manager, never in the lot's list (native 100, one Sim-held in it: 99)
                List<ulong> ids = new List<ulong> { 1, 2, bird }, outIds = new List<ulong> { bird }, strays = new List<ulong> { bird };
                CloudedCore.SpawnOutParts(ids, sp, new Dictionary<ulong, int>(), outIds, strays, out c, out w, out o);
                Check(99 - c == 99 && 73943 - w == 73943 && 1 - o == 0 && CloudedCore.PageInCountSame(99 - c, 1 - o, 99, 0), "spawn parts: a spawned bird outside the lot's list leaves Outside only (99 / 0 / 73943, was 98 / 1 / 73416)");
                Check(outIds.Count == 0 && strays.Count == 0, "spawn parts: the bird leaves the outside and stray ids");
                List<string> cls = new List<string> { "a", "b", "bird" }, lv = new List<string> { "a", "b", "bird" };
                CloudedCore.SpawnOut(ids, cls, lv, sp);
                Check(CloudedCore.StraysGone(strays, ids).Count == 0, "spawn parts: a spawned stray is not taken out a second time at the reload compare");
                // the same lot with the bird gone by the check, and marked with the bird there: the same numbers at both ends
                CloudedCore.SpawnOutParts(new List<ulong> { 1, 2 }, sp, new Dictionary<ulong, int>(), new List<ulong>(), new List<ulong>(), out c, out w, out o);
                Check(c == 0 && w == 0 && o == 0, "spawn parts: no spawn on the lot, nothing leaves");
                // §167 China Abandoned Barn: a seed in the lot's list leaves count and worth (14812 -> 14174)
                Dictionary<ulong, int> lst = new Dictionary<ulong, int>(); lst[seed] = 638;
                outIds = new List<ulong>(); strays = new List<ulong>();
                CloudedCore.SpawnOutParts(new List<ulong> { 1, seed, 2 }, sp, lst, outIds, strays, out c, out w, out o);
                Check(c == 1 && w == 638 && o == 0 && 14812 - w == 14174, "spawn parts: a spawn in the lot's list leaves count and worth (§167)");
                // a real loss beside the bird: mark 99 / 0 without the bird, now 98 in the list and the bird over the lot
                outIds = new List<ulong> { bird }; strays = new List<ulong> { bird };
                CloudedCore.SpawnOutParts(new List<ulong> { 1, bird }, sp, new Dictionary<ulong, int>(), outIds, strays, out c, out w, out o);
                Check(98 - c == 98 && 1 - o == 0 && !CloudedCore.PageInCountSame(98 - c, 1 - o, 99, 0), "spawn parts: a lost list object beside a spawned bird still differs (the bird does not stand in for it)");
                Check(!CloudedCore.PageInCountSame(98 - c, 1 - o, 99, -1), "spawn parts: the same loss against a mark without outside info still differs");
                // the bird, a seed in the list and an object that is not spawned outside: each by its own rule
                outIds = new List<ulong> { stray, bird }; strays = new List<ulong> { stray, bird };
                CloudedCore.SpawnOutParts(new List<ulong> { stray, bird, seed, 1 }, sp, lst, outIds, strays, out c, out w, out o);
                Check(c == 1 && w == 638 && o == 1 && outIds.Count == 1 && outIds[0] == stray && strays.Count == 1 && strays[0] == stray, "spawn parts: an outside object that is no spawn stays in Outside and in the strays");
                // a spawn held in an inventory outside every list (global manager, not counted in Outside): in neither count nor worth
                CloudedCore.SpawnOutParts(new List<ulong> { 1, held }, sp, lst, new List<ulong>(), new List<ulong>(), out c, out w, out o);
                Check(c == 0 && w == 0 && o == 0, "spawn parts: a spawn outside the lot's list and not in Outside leaves no count");
                // an id that is both (never built so by CbState): outside wins, the worth is not touched
                lst[bird] = 527; outIds = new List<ulong> { bird };
                CloudedCore.SpawnOutParts(new List<ulong> { bird }, sp, lst, outIds, null, out c, out w, out o);
                Check(c == 0 && w == 0 && o == 1, "spawn parts: an outside id never leaves count or worth, no stray list given");
                CloudedCore.SpawnOutParts(new List<ulong> { bird }, null, lst, outIds, null, out c, out w, out o);
                Check(c == 0 && w == 0 && o == 0, "spawn parts: no spawn set");
            }
            {   // gapa2 protestpage: the protest's podium/banner placed while the check waited leave; anything else stays a diff
                Dictionary<ulong, bool> own = new Dictionary<ulong, bool>(); own[0xA1] = true; own[0xA2] = true; own[0xA3] = true;
                Dictionary<ulong, bool> pre = new Dictionary<ulong, bool>(); pre[0xA3] = true;
                List<ulong> now = new List<ulong> { 1, 0xA1, 0xA2, 0xA3, 0xB1, 0xA4 };
                Dictionary<ulong, bool> sd = CloudedCore.SitPropsOut(now, own, pre, new List<ulong> { 1, 0xA2 });
                Check(sd.ContainsKey(0xA1) && sd.Count == 1, "situation props: owned and new leaves, nothing else");
                Check(!sd.ContainsKey(0xB1) && !sd.ContainsKey(0xA4), "situation props: a new object of the same class the protest does not own still differs");
                Check(!sd.ContainsKey(0xA3), "situation props: owned at check start stays");
                Check(!sd.ContainsKey(0xA2), "situation props: owned but in the mark stays");
                Check(CloudedCore.SitPropsOut(now, own, null, null).Count == 0, "situation props: origin unknown, none leave");
            }
            Check(CloudedCore.LeftOutLine(0x5DE50057603B9C90UL, "pagein", 3, 1) == "cloudedborn: left-out lot=0x5DE50057603B9C90 via=pagein fx=3 spawn=1", "left-out line shape");
            try {   // docs/370 §120: a tree EA's save-time merge destroyed is left out only with its record and its kept twin alive
                const ulong tL = 0xF59000345CBEA780UL, tL2 = 0xF5900033449658C0UL, tR = 0x2859003729D21E80UL, tK = 0x2859003729D21E70UL, tX = 0x99UL;
                List<ulong> saved = new List<ulong> { tR, tK, tX }, reload = new List<ulong> { tK, tX }, tw = new List<ulong>();
                List<ulong> lo = CloudedCore.TreeMergeLeftOut(tL, saved, reload, new List<ulong> { tL }, new List<ulong> { tR }, new List<ulong> { tK }, tw);
                Check(lo.Count == 1 && lo[0] == tR && tw.Count == 1 && tw[0] == tK, "treededupe: removed id with its kept twin alive is left out");
                Check(CloudedCore.TreeMergeLeftOut(tL, saved, new List<ulong> { tX }, new List<ulong> { tL }, new List<ulong> { tR }, new List<ulong> { tK }, new List<ulong>()).Count == 0, "treededupe: kept twin missing after the reload stays a diff");
                Check(CloudedCore.TreeMergeLeftOut(tL, saved, reload, new List<ulong>(), new List<ulong>(), new List<ulong>(), new List<ulong>()).Count == 0, "treededupe: no record (diag off) stays a diff");
                Check(CloudedCore.TreeMergeLeftOut(tL, saved, reload, new List<ulong> { tL2 }, new List<ulong> { tR }, new List<ulong> { tK }, new List<ulong>()).Count == 0, "treededupe: a record of another lot does not count");
                Check(CloudedCore.TreeMergeLeftOut(tL, saved, reload, new List<ulong> { tL }, new List<ulong> { tX }, new List<ulong> { tK }, new List<ulong>()).Count == 0, "treededupe: a record of an id still alive leaves nothing out");
                Check(CloudedCore.TreeMergeLeftOut(tL, saved, reload, new List<ulong> { tL, tL }, new List<ulong> { tR, tR }, new List<ulong> { tK, tK }, new List<ulong>()).Count == 1, "treededupe: a repeated record counts once");
                // merge chain: tR -> tK at one save, tK -> tK2 at a later one; only tK2 is alive after the reload
                const ulong tK2 = 0x2859003729D21E60UL;
                List<ulong> cSaved = new List<ulong> { tR, tK, tK2, tX }, cReload = new List<ulong> { tK2, tX }, cTw = new List<ulong>();
                List<ulong> cLo = CloudedCore.TreeMergeLeftOut(tL, cSaved, cReload, new List<ulong> { tL, tL }, new List<ulong> { tR, tK }, new List<ulong> { tK, tK2 }, cTw);
                Check(cLo.Count == 2 && cLo.Contains(tR) && cLo.Contains(tK) && cTw.Count == 2 && cTw[0] == tK2 && cTw[1] == tK2 && cSaved.Count - cLo.Count == cReload.Count, "treededupe: merge chain to a live tree is left out, count matches");
                Check(CloudedCore.TreeMergeLeftOut(tL, cSaved, new List<ulong> { tX }, new List<ulong> { tL, tL }, new List<ulong> { tR, tK }, new List<ulong> { tK, tK2 }, new List<ulong>()).Count == 0, "treededupe: merge chain with no live end stays a diff");
                Check(CloudedCore.TreeMergeLeftOut(tL, cSaved, cReload, new List<ulong> { tL, tL2 }, new List<ulong> { tR, tK }, new List<ulong> { tK, tK2 }, new List<ulong>()).Count == 0, "treededupe: a chain hop on another lot does not count");
                Check(CloudedCore.TreeMergeLeftOut(tL, cSaved, cReload, new List<ulong> { tL, tL }, new List<ulong> { tR, tK }, new List<ulong> { tK, tR }, new List<ulong>()).Count == 0, "treededupe: a looping chain stays a diff");
                Check(CloudedCore.TreeMergeLeftOut(tL, new List<ulong> { tK, tK2, tX }, cReload, new List<ulong> { tL, tL }, new List<ulong> { tR, tK }, new List<ulong> { tK, tK2 }, new List<ulong>()).Count == 1, "treededupe: a removed id not in the save is not left out (only the saved chain member)");
                Check(CloudedCore.TreeLeftOutLine(tL, tR, tK) == "cloudedborn: left-out lot=0xF59000345CBEA780 via=treededupe id=0x2859003729D21E80 twin=0x2859003729D21E70", "treededupe left-out line shape");
            } catch (Exception x) { Check(false, "treededupe: the rule threw " + x.GetType().Name); }   // a throw: a FAIL line, not a crash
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
            // docs/370 §220.6: busker tip jars
            {
                List<CloudedCore.TipPlayer> tp = new List<CloudedCore.TipPlayer>();
                CloudedCore.TipPlayer a = new CloudedCore.TipPlayer(); a.Jar = 0x77; a.OnLot = true; a.Exempt = false; tp.Add(a);
                Check(CloudedCore.TipJarHeld(0x77, tp), "tip jar: an NPC on the lot plays for this jar: Sim-held");
                Check(!CloudedCore.TipJarHeld(0x78, tp), "tip jar: another jar (no instrument points to it) stays lot content");
                Check(!CloudedCore.TipJarHeld(0, tp), "tip jar: id 0 never matches");
                Check(!CloudedCore.TipJarHeld(0x77, null), "tip jar: no tip players (diag callers) = today's rule");
                List<CloudedCore.TipPlayer> gone = new List<CloudedCore.TipPlayer>();
                CloudedCore.TipPlayer b = a; b.OnLot = false; gone.Add(b);
                Check(!CloudedCore.TipJarHeld(0x77, gone), "tip jar: its Sim left the lot: the jar stays counted");
                List<CloudedCore.TipPlayer> hh = new List<CloudedCore.TipPlayer>();
                CloudedCore.TipPlayer c = a; c.Exempt = true; hh.Add(c);
                Check(!CloudedCore.TipJarHeld(0x77, hh), "tip jar: a household / selected / unknown-scope busker's jar keeps today's rule");
                hh.Add(a);
                Check(CloudedCore.TipJarHeld(0x77, hh), "tip jar: any matching NPC row decides");
            }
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
            // lever1c 1209 bp/sv: the wild MinorPetBirdLarge (world lot, over the lot at the save) gone at the reload is left out; one still there is not
            List<ulong> sg = CloudedCore.StraysGone(new List<ulong> { 0xF87500F61FD1D060UL, 0x2UL }, new List<ulong> { 0x2UL, 0x3UL });
            Check(sg.Count == 1 && sg[0] == 0xF87500F61FD1D060UL, "strays gone: only the stray missing after the reload");
            Check(CloudedCore.StraysGone(new List<ulong>(), new List<ulong> { 0x2UL }).Count == 0 && CloudedCore.StraysGone(null, null).Count == 0, "strays gone: none at the save");
            // lever1c 1209 ip Los Libros: hidden 1 at the page-in, gone by the check: subtract 0 (was 1 through native minus visible)
            Check(CloudedCore.CountNow(351, 0, 1, 0, NL(L2(0xAAUL, 0), new ulong[] { 0x1UL }, null, null)) == 350, "N row gone by the check: ip Los Libros reads vanilla 350");
            Check(CloudedCore.CountNow(351, 0, 1, 0, NL(L2(0xAAUL, 0), new ulong[] { 0xAAUL }, null, null)) == 349, "N row still there: subtracted");
            // bp-treedrop 1209 Civic Plaza: WeatherStone 0x10 kept + its effect 0x11 before the page-in; the effect leaves as Fx, never as hidden too
            Dictionary<ulong, bool> wsSeen = new Dictionary<ulong, bool> { { 0x10UL, true } }, wsFx = new Dictionary<ulong, bool> { { 0x11UL, true } };
            ulong[] wsVec = { 0x10UL, 0x11UL };
            Dictionary<ulong, bool> wsHid = CloudedCore.HiddenIds(wsVec, 2, wsSeen, wsFx);
            Check(wsHid.Count == 0, "hidden ids: effect ruled out, spawn seen: none hidden");
            ulong[] wsNow = new ulong[17]; for (int i = 0; i < 17; i++) wsNow[i] = 0x100UL + (ulong)i; wsNow[0] = 0x10UL; wsNow[1] = 0x11UL;
            Check(CloudedCore.CountNow(17 - 1, 0, 1, 0, NL(LN(wsHid), wsNow, null, null)) == 15, "hidden ids: Civic Plaza reads the mark's 15 (was 14: effect out twice)");
            Check(CloudedCore.CountNow(17 - 1, 0, 1, 0, NL(LN(CloudedCore.HiddenIds(wsVec, 2, wsSeen, new Dictionary<ulong, bool>())), wsNow, null, null)) == 14, "hidden ids: without the rule the effect leaves twice (the 1208o bug)");
            Dictionary<ulong, bool> wsReal = CloudedCore.HiddenIds(new ulong[] { 0x10UL, 0x11UL, 0x12UL, 0x13UL }, 3, wsSeen, wsFx);
            Check(wsReal.Count == 1 && wsReal.ContainsKey(0x12UL), "hidden ids: a real hidden entry stays, bound by n (0x13 past n)");
            Check(CloudedCore.HiddenIds(null, 3, wsSeen, wsFx).Count == 0 && CloudedCore.HiddenIds(wsVec, 5, wsSeen, wsFx).Count == 0, "hidden ids: null vector / n past the array read nothing extra");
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
        Check(CloudedCore.InOpenHours(20, 18, 2) && CloudedCore.InOpenHours(1, 18, 2) && !CloudedCore.InOpenHours(2, 18, 2) && !CloudedCore.InOpenHours(12, 18, 2), "festival lights: hours wrap midnight, close hour is off");
        Check(CloudedCore.InOpenHours(10, 9, 17) && !CloudedCore.InOpenHours(17, 9, 17) && !CloudedCore.InOpenHours(8.9, 9, 17) && !CloudedCore.InOpenHours(5, 4, 4), "festival lights: same-day hours; open == close never on");
        Check(CloudedCore.DailyRunsBetween(800, 2700, 100, 3.0) == 1, "3:00 exactly at t1 counts (alarm fired)");
        // docs/370 §161: season log helpers (M2 missed kick, M4 festival refusal)
        List<long> slog = new List<long>(new long[] { 100, 500, 900 });
        Check(CloudedCore.FirstAfter(slog, 0) == 0 && CloudedCore.FirstAfter(slog, 500) == 2 && CloudedCore.FirstAfter(slog, 900) == 3 && CloudedCore.FirstAfter(new List<long>(), 5) == 0, "season log: first entry strictly after t0");
        Check(CloudedCore.KickMissed(800, 2600, 2700, 100) && !CloudedCore.KickMissed(800, 2600, 2650, 100), "kick: season change then a 3:00 before now = missed");
        Check(!CloudedCore.KickMissed(3000, 2600, 9000, 100) && !CloudedCore.KickMissed(800, -1, 9000, 100), "kick: change before t0 or none logged = not missed");
        Check(CloudedCore.DailyRunsBetween(300, 2600, 100, 3.0) == 0, "3:00 exactly at t0 does not count");
        Check(CloudedCore.DailyRunsBetween(800, 800 + 2400 * 5, 100, 3.0) == 5, "five days: five runs");
        Check(CloudedCore.DailyRunsBetween(2600, 800, 100, 3.0) == 0 && CloudedCore.DailyRunsBetween(0, 5000, 0, 3.0) == 0, "backwards clock / no tick rate: none");
        CatchUp();
        CatchUpPlausible();
        CatchUpCost();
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
            for (int i = 0; i < 32; i++)
            {
                bool hh = (i & 1) != 0, pf = (i & 2) != 0, up = (i & 4) != 0, trav = (i & 8) != 0, sim = (i & 16) != 0;
                Check(CloudedCore.PageInScopeKnown(hh, pf, up, trav, sim) == (i % 4 != 0 || i == 4), "page-in scope, input " + i);   // without household and play flow: only a world that is up, not travelling, no Sim pending
            }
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
        // save-load hold: only script logic known unbound waits; unknown post-loads now (vanilla order)
        Check(CloudedCore.HoldObject(true, CloudedCore.kNo) && !CloudedCore.HoldObject(true, CloudedCore.kYes)
            && !CloudedCore.HoldObject(true, CloudedCore.kUnknown) && !CloudedCore.HoldObject(false, CloudedCore.kNo), "hold object");
        // defer list: cloudable community lot or vacant home, no owner; any unknown = not listed (docs/370 10.1, §10.2)
        Check(CloudedCore.HouseholdTargetKeep(true, true, true) && CloudedCore.HouseholdTargetKeep(true, false, false) && !CloudedCore.HouseholdTargetKeep(true, true, false)
            && !CloudedCore.HouseholdTargetKeep(false, false, true), "household target lot kept in, unknown kept in, switch off = as before");
        Check(CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kYes, CloudedCore.kNo, false), "defer listable");
        Check(CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kNo, CloudedCore.kNo, true), "defer listable: vacant home");
        Check(!CloudedCore.DeferListable(CloudedCore.kActive, CloudedCore.kYes, CloudedCore.kNo, false) && !CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kNo, CloudedCore.kNo, false)
            && !CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kUnknown, CloudedCore.kNo, false) && !CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kYes, CloudedCore.kYes, false)
            && !CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kYes, CloudedCore.kUnknown, false), "defer not listable");
        Check(!CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kUnknown, CloudedCore.kNo, true)
            && !CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kNo, CloudedCore.kYes, true)
            && !CloudedCore.DeferListable(CloudedCore.kHome, CloudedCore.kNo, CloudedCore.kNo, true)
            && !CloudedCore.DeferListable(CloudedCore.kActive, CloudedCore.kNo, CloudedCore.kNo, true)
            && !CloudedCore.DeferListable(CloudedCore.kHouseholdNear, CloudedCore.kNo, CloudedCore.kNo, true)
            && !CloudedCore.DeferListable(CloudedCore.kUnknownFact, CloudedCore.kNo, CloudedCore.kNo, true), "defer not listable: household home, active, near household, unknown, owned");
        Console.WriteLine(sFails == 0 ? "cloudedcensus selftest: PASS" : "cloudedcensus selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
