using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent must-load rules of clouded progressive world load (docs/370). One implementation: Boundless Atlas
    // calls these rules (born-paged, P1 paging) instead of keeping its own copy (docs/370 §4). Self-check:
    // tools/selftest/cloudedcensus.
    //
    // A lot is "cloudable" (may be born paged at world load and loaded progressively later) only when every fact is
    // known and none makes it must-load. Unknown counts as must-load (household rule: unknown scope = household).
    public static class CloudedCore
    {
        // contract version Atlas checks before calling (docs/370 §4.3); bump on any change of rules or signatures
        // 2 (2026-12-04): ScriptRefers rule, vacant homes later (policy flag), RectDist, ReloadPlan
        // 3 (2026-12-04): nine role-giver pin classes, service defaults ignored (ServiceDefaultIgnored), AllReasons
        // 4 (2026-12-04): WorldContentOnly (terrain ponds), ClassDiff
        // 5 (2026-12-04): KeepBeside (script spawns stay beside the layer), SpawnTwins
        // 6 (2026-12-05): KeepBeside(retry): native-only objects stay beside the layer on a retry
        // 7 (2026-12-05): Houseboat + Gangway pins, CheckAfterReplay
        // 8 (2026-12-05): ArchTwins (architecture-made Stairs / Pool paired with the layer copy at the same spot)
        // 9 (2026-12-05): HiddenNow (native-only objects counted as they are now, never above the page-in count); retired 2026-12-11 for IdLedger N rows
        // 11 (2026-12-05): UntaggedVenue rule (docs/370 §43.4)
        // 12 (2026-12-05): Decide / AllReasons venuesLater (lever 1, §43): rule 14 lifted for tagged non-resort venues; Resort fact
        // 13 (2026-12-05): B3 stored venue type (kFlagVenueShift / CountedVenueType, docs/370 §60)
        // 14 (2026-12-05): B4 EpVenueTargets (docs/370 §60)
        // 15 (2026-12-05): one skip-list row layout (docs/370 §55): venue type moved to flag bits 24-31, kFlag* reserved masks
        // 16 (2026-12-05): ApartmentUnit fact + AptUnitLifted (docs/370 §48 B2, EP-B holders)
        // 17 (2026-12-05): KeepKind / KeepPlan (kCloudedKeepObjects, docs/370 §56: rabbit holes and role givers load alone on a born lot)
        // 18 (2026-12-05): CloudedReaderProxyCore (kCloudedReaderProxy, docs/370 §52: served pins, due windows, flag 32);
        //                  ClassifyHooks community argument (role givers pin community lots only)
        // 19 (2026-12-05): root creation detector helpers (CreateVerdict, VectorVerdict, CreatorOf, CreateLine, CreateSummary, docs/370 §49)
        // 20 (2026-12-09): EpMarkKeep (B4 targets stay loaded on a new game, docs/370 §60)
        // 21 (2026-12-10): SpawnCandidate / BesideKept / KeptHint (keep identity, docs/370 §56.5)
        // 22 (2026-12-11): IdLedger / NRowLeft (docs/1000 §4); CountNow takes the N rows left; HiddenNow, HiddenLeft, CarriedHidden gone
        // 23 (2026-12-11, merge 1208z; 21 on stone-pin): StoneLot fact + kWeatherStoneLot rule, StonePinLot, StoneKeep / StoneDrops (docs/924 §4, docs/370 §212)
        // 24 (2026-12-11, merge 1208z; 22 on stone-pin): KeepStone / StoneCalm / StoneKeptLift: the stone lot is born as a keep row (docs/414, docs/370 §215 rework)
        // 25 (2026-12-31): StoneKeptProven, StonesKept; StoneDrops takes keptProven and madeByWorld (docs/370 §215.10)
        public const int kApiVersion = 25;

        public const int kNo = 0, kYes = 1, kUnknown = -1;

        // Facts of one lot at world load. Every field starts unknown, so a fact the caller forgot refuses.
        public sealed class LotFacts
        {
            public int WorldLot = kUnknown, HouseholdKnown = kUnknown, ActiveLot = kUnknown, HouseholdHome = kUnknown;
            public int Residential = kUnknown, Occupied = kUnknown, HouseholdProperty = kUnknown, Houseboat = kUnknown;
            public int SimsOn = kUnknown, HouseholdNear = kUnknown, CameraNear = kUnknown, SimRefers = kUnknown;
            public int PurchasableVenue = kUnknown, FutureWorld = kUnknown, TombOrShell = kUnknown;
            // non-residential lot with no venue sub type: EA's Lot.PostWorldLoad counts its objects for the venue type (docs/370 §43.4)
            public int UntaggedVenue = kUnknown;
            public int Resort = kUnknown;   // sub type kEP10_Resort (ResortManager reads the objects hourly; stays must-load)
            // a role giver, situation or service request points at the lot with no Sim present (tourists are RoleTourist roles)
            public int ScriptRefers = kUnknown;
            // docs/370 §42 Sim-blocked unload (kCloudedDesimStub): kYes = every Sim behind the NPC-home rules can be cleared by
            // UnloadDesim (non-household, known scope); Decide then skips those four rules. Default unknown = not lifted.
            public int DesimClear = kUnknown;
            // docs/370 §48 B2: an apartment lot (virtual residential slots / EA apartment). With DesimClear the lot clouds as one unit:
            // rule 16 and the shared shell pins (AptUnitLifted) are lifted; household rules 3-5 still keep a household's building
            public int ApartmentUnit = kUnknown;
            // re-cloud on demand (docs/370 §75): live facts of a loaded lot; Decide does not read them
            public int SelectedNear = kUnknown, ObjectsInUse = kUnknown, OpenInteractions = kUnknown, PendingRoutes = kUnknown;
            public int Objects = -1;              // -1 = unknown
            public string PinnedObject;           // null = none found; else "rabbit hole", "urnstone", "class X", "unknown scope X"
            public List<string> Pins;             // every distinct pin found (diagnostics only; Decide reads PinnedObject)
            public int ObjectsScanned = kUnknown; // kYes once every object was looked at
            // docs/924 §4 (stone pin): kYes = the lot holds a live WeatherStone or is the pinned stone lot (sidecar / mark). Default kNo, not
            // unknown: the pin only adds a keep-loaded reason (vanilla state); unknown here would make every lot must-load.
            public int StoneLot = kNo;
        }

        // Must-load reasons, in rule order (the first that holds is reported). 0 = cloudable.
        public const int kCloudable = 0, kUnknownFact = 1, kWorldLot = 2, kNoHousehold = 3, kActive = 4, kHome = 5,
            kHouseholdProperty = 6, kHouseboat = 7, kSimsOn = 8, kHouseholdNear = 9, kCameraNear = 10, kSimRefers = 11,
            kFutureWorld = 12, kResidential = 13, kOccupied = 14, kPurchasable = 15, kTombOrShell = 16, kPinned = 17, kNoObjects = 18,
            kScriptRefers = 19, kUntaggedVenue = 20, kSelectedNear = 21, kObjectsInUse = 22, kOpenInteractions = 23, kPendingRoutes = 24,
            kHomeUnknownHh = 25, kHouseholdHeld = 26, kChangedSinceMark = 27, kWeatherStoneLot = 28, kReasonCount = 29;   // docs/370 §167, §187; 28 docs/924 §4

        static readonly string[] sNames = { "cloudable", "unknown fact", "world lot", "active household unknown", "active lot",
            "household home", "household property", "houseboat", "a Sim is on the lot", "near a household Sim", "near the camera",
            "a Sim refers to the lot", "future world", "residential (story progression needs it)", "a household lives here",
            "purchasable venue type", "tomb room or apartment shell", "pinned object", "no objects",
            "a role, situation or service refers to the lot", "untagged venue type (counted from objects at world load)", "near the selected Sim", "an object on the lot is in use",
            "an interaction targets the lot or its objects", "a route ends on or crosses the lot",
            "home-capable lot, household unknown at the mark", "household Sims or household-owned objects on the lot",
            "lot changed between the first and the second mark", "holds the world's WeatherStone (not kept: born whole; re-cloud: gap K3)" };

        public static string Name(int reason) { return reason >= 0 && reason < sNames.Length ? sNames[reason] : "reason " + reason; }

        // Services whose DefaultIsRequested() answers yes for every lot (docs/370 12.1) but that only deliver to the active
        // household's home or the active lot, which rules 3-5 already keep loaded. Their default answer is ignored; an
        // explicit per-lot request of any service, theirs included, still counts.
        public static bool ServiceDefaultIgnored(string typeName) { return typeName == "MailCarrier" || typeName == "NewspaperDelivery"; }

        // Does one service make the lot "requested"? typeChain = the service's type name and its base type names. The default
        // answer of MailCarrier / NewspaperDelivery is skipped (explicitRequest = an entry for this lot that asks still counts; one that
        // was switched off does not); every other service answers as is.
        public static bool ServiceCounts(string[] typeChain, bool explicitRequest, bool answer)
        {
            if (typeChain != null) foreach (string t in typeChain) if (ServiceDefaultIgnored(t)) return explicitRequest;
            return answer;
        }

        // Classes whose world-start fixup walks every lot or object once and never runs for an object created later
        // (Atlas docs/038 §5; moved here from Atlas Born.cs). A lot holding one is must-load until that fixup is replayed
        // at page-in (docs/370 package P6). Lifted (P6, 2026-12-04): Mailbox (its world-start fixup, the static
        // OnPostWorldLoad, prunes destroyed objects from every mailbox's invisible list; cloudedborn CbPageIn replays it;
        // every residential lot holds a mailbox, so the pin refused every vacant home).
        static readonly Dictionary<string, bool> sPinClasses = new Dictionary<string, bool>();
        static CloudedCore()
        {
            foreach (string c in new string[] { "Bed", "Crib", "Counter", "BarProfessional", "PoolBar", "DigitalFishTank", "FishTank",
                "HoloGraphicPlantObject", "StereoCommunity", "TV", "HorseJump", "MinorPetBirdLarge", "BuffetTable", "TimePortal",
                "VelvetRopes", "ClothingPedestal", "KeystonePanel", "TombRoomMarker", "ObjectSpawner", "BuyModeSuite",
                "SeasonalLotMarker", "TreasureSpawnPoint", "TubeElevator", "ElevatorInterior", "Scrap", "BikeRack", "MooringPost",
                "ParkingSpace", "Vehicle", "PublicRoomMarker", "BuildableShell",
                // docs/370 §30: a dock's Houseboat is the hull of a houseboat lot (often a household home) bound to the dock's
                // Gangway by world-builder data; the Gangway is a port a player's houseboat can sail to. Never replayed: pins.
                "Houseboat", "Gangway",
                // IRoleGiver objects (docs/370 12.2): RoleManagerTask fills their roles from the world's objects, so a lot
                // holding one stays loaded until the role-window page-in exists
                "Piano", "ShoppingRegister", "BaristaBar", "ShowStage", "FutureFoodSynthesizer", "StylingStation", "TattooChair",
                "KissingBooth", "BotShopRegister" }) sPinClasses[c] = true;
            // §41.1 H3: object classes in the 1.67 PostWorldInitializers list (227 entries, base game to EP11). Unknown effect = PIN.
            // docs/370 §47 [verified]: BuffetTable and HorseJump moved to the per-lot replay (RP below)
            // §41.8: Potion, SculptingStation, SlidingBookcase are replayed per lot (RP below). Still PIN: TraitChip (the destroy
            // reads owner validity at world start, page-in can only read it now) and Wildflower (winter ends loaded flowers'
            // lifespan; a winter that fires while the lot is paged out never reaches its objects).
            // §63: ClothingPedestal, DigitalFishTank, MinorPetBirdLarge moved to RP (per-object fixups, CbSmallReplay; pin without
            // kCloudedSmallReplays through PinLifted). docs/370 §77: TimePortal moved to RP (CbTimePortalReplay; pin without kCloudedTimePortal).
            H3(kRulePin, "BotShopRegister", "ElevatorInterior", "FishTank",
                "KeystonePanel", "Scrap", "SeasonalLotMarker",
                "TraitChip", "TreasureSpawnPoint", "Urnstone", "Wildflower");
            H3(kRuleRp, "TimePortal");
            // docs/370 §63 [verified]: TubeElevator.PostWorldInit (shaft geometry + portals per lot) and HoloGraphicPlantObject.PostLoadFixup
            // (destroy a plant with no parent) act on the lot's own objects; CbFutureReplay runs them at page-in. Lifted only with
            // kCloudedFutureReplays (FutureReplaysLift), else they pin as before.
            H3(kRuleRp, "TubeElevator", "HoloGraphicPlantObject");
            // §48 [verified]: per-object statics replayed by CbReplayEpB on the paged lot's objects (bars and velvet ropes stay
            // pinned as IRoleGiver until the role-giver stub exists; their H3 part is covered here)
            H3(kRuleRp, "StereoCommunity", "BuffetTable", "PoolBar", "BarProfessional", "VelvetRopes");
            // §48 B1: TreasureChestEP10.StartUp only adds the household-select listener; CbReplayEpB resets the lot's chests when
            // the listener ran since the lot left the world (counted inside EA's handler, CbChestHooks)
            H3(kRuleRp, "TreasureChestEP10");
            // docs/370 §50 [verified]: per-object statics on the lot's own objects (Vehicle.PostWorldLoadFixup, BikeRack.PostWorldLoadFixup,
            // Crib.PostWorldLoad); CbOwnablesReplay replays them at page-in. Lifted only with kCloudedOwnables (OwnablesLift), else they pin.
            H3(kRuleRp, "Vehicle", "BikeRack", "Crib");
            // §41.8 [verified]: the static acts on global alarms / statics / the active household, or is empty or shutdown-only; an
            // object that loads later needs nothing from it (WF). WeatherStone: the static works on the saved singleton only; the
            // stone itself is a kept spawn (§17, H6).
            H3(kRuleWF, "BakeSaleTable", "BandInstrument", "ConsignmentRegister", "PotionShopConsignmentRegister", "FishHere", "Gift",
                "MagicGnomeCat", "MagicGnomeDog", "MagicGnomeElvis", "MagicGnomeHorse", "MagicGnomeVampire", "Meteor", "MountedFish",
                "ShellWithDoor", "Phone", "SeasonalGnome", "TimeMachine", "Umbrella", "WeatherStone", "UberBoxPedestal");
            // replayed by the page-in (§27 CloudedReplay, P6 CbMailboxFixup); ObjectSpawner lifted only when its statics are no-ops
            H3(kRuleRp, "Bed", "Counter", "ParkingSpace", "MooringPost", "TV", "Mailbox", "ObjectSpawner", "Potion", "SculptingStation", "SlidingBookcase",
                "ClothingPedestal", "DigitalFishTank", "MinorPetBirdLarge");
            // docs/370 §47 [verified]: per-object, same-lot fixups replayed per lot by CbWorldStartReplay (BuffetTable.PostLoadFixup,
            // HorseJump.PostWorldLoadStartup on a new game)
            H3(kRuleRp, "BuffetTable", "HorseJump");
            // orphan prunes whose partners sit on the same (whole) lot (§36.5.2)
            H3(kRuleWhole, "Plant", "PetToyCrate", "HotTubBasin", "FirefighterPoleRim", "Book", "PetFood");
            foreach (string c in new string[] { "TombRoomMarker", "BuyModeSuite", "PublicRoomMarker", "BuildableShell", "Houseboat", "Gangway",
                // role givers: IRoleGiver covers them; kept until the cross-check shows no disagreement
                "Piano", "ShoppingRegister", "BaristaBar", "ShowStage", "FutureFoodSynthesizer", "StylingStation", "TattooChair", "KissingBooth" }) sH7[c] = true;
        }

        // Class pin by type name; the caller walks the base types and asks for each.
        public static bool PinClass(string typeName) { return typeName != null && sPinClasses.ContainsKey(typeName); }

        // pins cloudedborn replays exactly at page-in (docs/370 §27; CloudedReplay.cs), so its mark does not count them.
        // key = CldPinOf's key. wbKnown: the mark session saw EA's world-start world-builder step (its HasData is known);
        // spawnerQuiet: ObjectSpawner's world-start statics are no-ops here (not a vacation or future world, no spawner warnings).
        public const string kPinWorldBuilder = "world builder data";
        public static bool PinLifted(string key, bool wbKnown, bool spawnerQuiet)
        {
            switch (key)
            {
                case kPinWorldBuilder: return wbKnown;
                case "Counter": case "Bed": case "TV": case "ParkingSpace": case "MooringPost": case "Mailbox": return true;
                case "IPartOfCookingProcess": case "IDataDrivenObject": case "IArtPedestal": return true;   // §41.8 per-lot replay
                case "Potion": case "SculptingStation": case "SlidingBookcase": return true;   // §41.8 per-lot replay
                case "HorseJump": return true;   // §60 per-lot replay
                case "StereoCommunity": case "BuffetTable": case "PoolBar": case "BarProfessional": case "VelvetRopes": case "TreasureChestEP10": return true;   // §48 CbReplayEpB (BuffetTable: §60)
                case "ObjectSpawner": return spawnerQuiet;
                case "Vehicle": case "BikeRack": case "Crib": return OwnablesLift;   // §50: replayed by CbOwnablesReplay
                case "TubeElevator": case "HoloGraphicPlantObject": return FutureReplaysLift;   // §63: replayed by CbFutureReplay
                case "DigitalFishTank": case "ClothingPedestal": case "MinorPetBirdLarge": return SmallReplaysLift;   // §63: replayed by CbSmallReplay
                case "TimePortal": return TimePortalLift;   // §77: replayed by CbTimePortalReplay
                default: return false;
            }
        }

        // docs/370 §70 special lot kinds, each lifted only by its sub-switch (default off; cloudedborn's mark sets the bits):
        // tombs (kCloudedTombs) = TombRoomMarker / KeystonePanel / TreasureSpawnPoint pins and rule 16 on a lot that is not an
        // apartment (B2 CloudedTomb replays them at page-in); festivals (kCloudedFestivals) = the SeasonalLotMarker pin (page-in
        // replays UpdateSeason; a festival lot pages in ahead of its festival, CloudedSpecial.cs).
        // kSpTombKeys (kCloudedTombKeys, §70.4): an adventure-key object no longer holds its tomb lot; the row gets kExtAdvKeys
        public const int kSpTombs = 1, kSpFestivals = 2, kSpDive = 4, kSpBeach = 8, kSpTombKeys = 16, kSpTreasure = 32;
        public static int SpecialLift;
        public static bool SpecialLifted(string key)
        {
            switch (key)
            {
                case "TombRoomMarker": case "KeystonePanel": case "TreasureSpawnPoint": return (SpecialLift & kSpTombs) != 0;
                case "SeasonalLotMarker": return (SpecialLift & kSpFestivals) != 0;
                case "Urnstone": case "urnstone": return UrnLift;   // §71.4: one rule for the class list (CldPinOf) and the hooks; lifted = the per-urn hold (BuMarkHold) decides
                default: return false;
            }
        }
        // rule 16 on a tomb-only lot (markers, no apartment slots): lifted with kCloudedTombs; an apartment keeps §48 B2's rule
        public static bool TombRuleLifted(LotFacts f) { return (SpecialLift & kSpTombs) != 0 && f.ApartmentUnit == kNo; }
        // §70 per-object holds at the mark (null = none). namedWarp: an UnderwaterCave / DiveWell named link exists in the world
        // (EA resolves it by a world query, so source and target lots may differ); any kind. On a tomb lot lifted by kSpTombs:
        // an object EA's opportunities find through AdventureComponent.AdventureKeys (static, read from any lot), or a treasure
        // object whose TravelComplete reset rolls random numbers (chest refill, treasure reset, spawn point) -> the lot stays.
        public static string SpecialHold(bool tombLot, bool adventureKey, bool treasure, bool namedWarp)
        {
            if (namedWarp) return "named warp";
            if (!tombLot || (SpecialLift & kSpTombs) == 0) return null;
            if (adventureKey && (SpecialLift & kSpTombKeys) == 0) return "adventure key";
            // kSpTreasure (Rodney 2026-12-05: random-equal accepted): the page-in reruns EA's TravelComplete resets (CbTreasureReplay)
            return treasure && (SpecialLift & kSpTreasure) == 0 ? "tomb treasure roll" : null;
        }
        // §70 live rule for a born lot (lift = the switches now): festival lots page in at once (their venue type, name and
        // season come from the marker; EA has no festival schedule); dive and beach lots page in at once unless their switch
        // is on; a beach lot also while any Sim is a lifeguard (Terrain.SurveyBeach plans to and reads the beach lot).
        public static bool SpecialDue(int lift, bool festival, bool dive, bool beach, bool lifeguards)
        {
            if (festival) return true;
            if (dive && (lift & kSpDive) == 0) return true;
            return beach && ((lift & kSpBeach) == 0 || lifeguards);
        }
        // §70.4 row bit, ext word bit 31 (integration assignment 2026-12-05; lever 3c cost is bits 8-30): a tomb lot born with
        // adventure-key objects (kSpTombKeys at the mark). Live: due on the first fill pass whatever the switches say now, and on
        // demand ahead of EA's AdventureKeys readers. Its keys ride in the skip list ('t' lines, §70.5).
        public const uint kExtAdvKeys = 0x80000000u;
        public static bool AdvKeysDue(uint rowExt) { return rowExt != ~0u && (rowExt & kExtAdvKeys) != 0; }
        // §70.5: a key the skip list carries exactly (native ClKeyOk twin): printable ASCII, 1..95 chars. Any other key keeps its lot.
        public const int kAdvKeyLen = 96, kAdvKeysMax = 512;
        public static bool AdvKeyStorable(string k)
        {
            if (string.IsNullOrEmpty(k) || k.Length >= kAdvKeyLen) return false;
            foreach (char c in k) if (c < ' ' || c > '~') return false;
            return true;
        }

        // docs/370 §50 (kCloudedOwnables, default off): set by cloudedborn's mark. Off: Vehicle, BikeRack and Crib pin as before.
        public static bool OwnablesLift;
        // docs/370 §71.4 (kCloudedBornUrns, default off): set by cloudedborn's mark; the urn pin is decided per object (Fixes.BuMarkHold)
        public static bool UrnLift;
        // docs/370 §63 (kCloudedFutureReplays, default off): set by cloudedborn's mark. Off: TubeElevator and HoloGraphicPlantObject pin.
        public static bool FutureReplaysLift;
        // docs/376 GC-2 (kCloudedGenericClass, default off): set by cloudedborn's mark. On: a class level outside EA's catalogue
        // no longer pins by its hooks (H3/H4/H5 "unknown scope"); the object is judged by BehaviourOf instead (HookResult.Foreign).
        public static bool GenericLift;
        // docs/370 §63 (kCloudedSmallReplays, default off): DigitalFishTank / ClothingPedestal / MinorPetBirdLarge world-start fixups
        // are per object (own items, own outfits, own flight state); CbSmallReplay runs them at page-in. Off: they pin as before.
        public static bool SmallReplaysLift;
        // docs/370 §77 (kCloudedTimePortal, default off): set by cloudedborn's mark. Off: TimePortal pins as before.
        public static bool TimePortalLift;
        // §77: EA's per-portal PostWorldInit body is replayed at page-in only after EA's own call ran this world (initTravel = its
        // HasTravelData, -1 = not run yet: EA's call still comes and covers the paged lot)
        public static bool TimePortalInitDue(int initTravel) { return initTravel >= 0; }
        // docs/370 §63 (kCloudedHorseJump, default off): a born lot's content comes from the world file and never had EA's new-game
        // HorseJump link, whatever this load is; a page-in that is not a re-cloud (kFlagPaged) links them. Off: new game only (§60).
        public static bool WorldStartLinkDue(bool switchOn, bool newGame, uint rowFlags) { return newGame || (switchOn && (rowFlags & kFlagPaged) == 0); }
        // docs/370 §141: EA's world-builder step (StartupBegin, the readers, StartupComplete's destroy) is a world-start step: a born row
        // never had it. A re-cloud row's page holds the lot as it was live (its data objects, what EA's readers set), so it gets none.
        public static bool WbdReplayDue(uint rowFlags) { return (rowFlags & kFlagPaged) == 0; }

        // docs/370 §50 [verified reads]: a vehicle on a born lot is read from another lot only through a Sim's LotHome
        // (Sim.GetOwnedAndUsableVehicle, SocialTest car/bike tests, Vehicle.IsOwnershipMeaningful) or a Sim's preferred / reserved
        // vehicle. Those reads happen while the lot is out, so such a vehicle keeps its lot loaded (null = it may be born):
        // resident = a household lives on the lot (its Sims read their LotHome from elsewhere); ownerElsewhere = the vehicle's
        // owner lot is another lot; someonesPick = some Sim's preferred or reserved vehicle.
        public static string OwnableHold(bool resident, bool ownerElsewhere, bool someonesPick)
        {
            if (resident) return "resident vehicle";
            if (ownerElsewhere) return "vehicle owned elsewhere";
            if (someonesPick) return "preferred vehicle";
            return null;
        }

        // mark flag bits (CloudedIc.Mark flags; 2 vacant, 4 refill are taken): 8 = EA's world-start step ran with world-builder
        // data (WorldBuilderData.HasData), so a page-in replays LoadWorldBuilderData on the lot
        public const uint kFlagWbData = 8;
        // docs/370 §47 B3: bits 24-31 = the counted MetaAutonomyType of an untagged venue lot (0 = none), stored at the mark when
        // CountedVenueType over EA's own counters equals EA's world-load result; the born load sets it in place of the 0-object count
        public const int kFlagVenueShift = 24;
        public const uint kFlagVenueMask = 0xFF000000u;
        // docs/370 §55 row flags word, one layout with native clouded.cpp CL_*: 0-3 native (foreign 1, vacant 2, refill 4, wb 8),
        // 4 keeps, 5 proxy, 6-22 reader-proxy record (§52 CloudedReaderProxyCore: kinds 6-8, window start 9-15, end 16-22),
        // 23 spare (CL_SPARE), 24-31 venue type. The second row word (ext) holds the houseboat unit (CloudedHouseboatsCore), lever 3c
        // (CloudedWorldTypes kRow*, cost bits 8-30) and bit 31 the adventure-key tomb lot (§70.4 kExtAdvKeys).
        public const uint kFlagForeign = 1, kFlagVacant = 2, kFlagRefill = 4, kFlagKeeps = 0x10, kFlagProxy = 0x20,
            kFlagProxyKinds = 0x000001C0u, kFlagProxyWStart = 0x0000FE00u, kFlagProxyWEnd = 0x007F0000u, kFlagPaged = 0x00800000u;  // bit 23: re-cloud page row (native CL_PAGED, docs/370 §65)
        // docs/370 §63 kCloudedShellRecord: ext bit 8 = the lot passed EA's penthouse predicate (virtual residential slots, shell [0]
        // is a penthouse). Bits 8-30 are the lever 3c cost on a future-world row (kRowCwt = 0x10, CloudedWorldTypesCore), so the bit
        // is only stored and read on rows without kRowCwt; such a lot on a future world stays pinned.
        public const uint kExtPenthouse = 0x100u, kExtRowCwt = 0x10u;
        public static bool ShellExtFits(uint ext) { return (ext & kExtRowCwt) == 0; }
        public static bool ShellPenthouse(uint ext) { return ext != ~0u && (ext & kExtRowCwt) == 0 && (ext & kExtPenthouse) != 0; }
        public static int StoredVenue(uint flags) { return (int)((flags & kFlagVenueMask) >> kFlagVenueShift); }

        // MetaAutonomyType ordinals EA's untagged count can give (Lot.MetaAutonomyType enum order, checked live before use)
        public const int kMtBigPark = 2, kMtSmallPark = 3, kMtPool = 4, kMtGraveyard = 5, kMtLibrary = 6, kMtGym = 7, kMtArtGallery = 8,
            kMtFishing = 9, kMtBeach = 10, kMtMiscExpecting = 11, kMtMiscEmpty = 12;
        // counts: EA's Lot.CountObjects of each kind (kC*); thr: EA's Lot.kNum* tunables (kT*)
        public const int kCPark = 0, kCGraveyard = 1, kCMausoleum = 2, kCGym = 3, kCBookshelf = 4, kCArt = 5, kCPools = 6, kCBeach = 7,
            kCFishing = 8, kCRabbitHole = 9, kCJobRabbitHole = 10, kCCount = 11;
        public const int kTGraveyard = 0, kTMausoleum = 1, kTGym = 2, kTLibrary = 3, kTArt = 4, kTPool = 5, kTBeach = 6, kTPark = 7,
            kTFishing = 8, kTBigPark = 9, kTCount = 10;
        // EA's rule for a non-residential lot with sub type kCommercialUndefined (Lot.UpdateCommercialMetaAutonomyType, first match
        // wins); kCJobRabbitHole = school + police + business + criminal + science lab + military base rabbit holes
        public static int CountedVenueType(long[] c, long[] t)
        {
            if (c == null || t == null || c.Length < kCCount || t.Length < kTCount) return -1;
            if (c[kCGraveyard] >= t[kTGraveyard] || c[kCMausoleum] >= t[kTMausoleum]) return kMtGraveyard;
            if (c[kCGym] >= t[kTGym]) return kMtGym;
            if (c[kCBookshelf] >= t[kTLibrary]) return kMtLibrary;
            if (c[kCArt] >= t[kTArt]) return kMtArtGallery;
            if (c[kCPools] >= t[kTPool]) return kMtPool;
            if (c[kCBeach] >= t[kTBeach]) return kMtBeach;
            if (c[kCPark] < t[kTPark] && c[kCFishing] >= t[kTFishing]) return kMtFishing;
            if (c[kCPark] >= t[kTPark] && c[kCRabbitHole] == 0) return c[kCPark] >= t[kTBigPark] ? kMtBigPark : kMtSmallPark;
            if (c[kCJobRabbitHole] != 0) return kMtMiscEmpty;
            return kMtMiscExpecting;
        }
        // docs/370 §47 B4: the lots EA's required-venue placement (InWorldSubState.PlaceRequiredEPVenues / PlaceLotWizardCheck) can
        // write onto: this world's AutoVenuePlacement row target per venue type (rowType[i] -> rowLot[i]) whose type no commercial lot
        // of the world has yet (worldTypes). EA's own check reads the bin, not the lot: a type in alwaysMissing (parks, which EA never
        // counts as present, and the EP2/EP3 types an EP5 tag reads as) counts as missing, so the list is a superset of EA's targets.
        // Null on bad input: the caller pages every born lot in.
        public static List<ulong> EpVenueTargets(int[] rowType, ulong[] rowLot, int[] worldTypes, int[] alwaysMissing)
        {
            if (rowType == null || rowLot == null || rowType.Length != rowLot.Length || worldTypes == null || alwaysMissing == null) return null;
            List<ulong> r = new List<ulong>();
            for (int i = 0; i < rowType.Length; i++)
            {
                if (rowLot[i] == 0 || r.Contains(rowLot[i])) continue;   // EA skips a row without a lot id
                bool present = Array.IndexOf(alwaysMissing, rowType[i]) < 0 && Array.IndexOf(worldTypes, rowType[i]) >= 0;
                if (!present) r.Add(rowLot[i]);
            }
            return r;
        }

        // B4 at the mark: a lot in this new game's EpVenueTargets list is not clouded (EA bulldozes + rebuilds it at Play). null = not
        // a placing load or targets unknown: clouded as before.
        public static bool EpMarkKeep(List<ulong> targets, ulong lot) { return targets != null && targets.Contains(lot); }

        // docs/370 §167 (household rule, after Decide): the mark runs while the active household is unknown (new game before Play,
        // travel before arrival), and unknown counts as household. A lot that could become that household's home (homeCapable:
        // residential, houseboat, base camp, dorm, any travel-home kind) is not born, it stays loaded; travelHome (base camp,
        // dorm, travel-world home kinds) is never born, as any later travelling household may be put there. Known household: its
        // home or property refuses as rule kHome. Counted as born-deferred-unknown-hh.
        public static int MarkHomeGate(int r, bool householdKnown, bool homeCapable, bool travelHome, bool householdLot)
        {
            if (r != kCloudable) return r;
            if (travelHome || (!householdKnown && homeCapable)) return kHomeUnknownHh;
            if (householdLot) return householdKnown ? kHome : kHomeUnknownHh;   // unknown: a lot any household holds a deed on (CbHomeGate)
            return kCloudable;
        }

        // §167: a SaveGame call is a travel-transition save only while worlds change (GameStates.IsTravelling) or a world move is
        // pending; EA's bIsTravelling is HasTravelData (OptionsModel), true for any save on a travel world
        public static bool TransitionSave(bool saveArg, bool changingWorlds, bool moving) { return saveArg && (changingWorlds || moving); }
        // docs/370 §10.2 save barrier: a save-load deferred lot that did not page in would be written as loaded (empty: its objects, and
        // for an NPC home the household's furniture, lost for good). A normal save first retries the page-in synchronously (SaveRetry,
        // the save waits up to kSaveRetryMs) and is refused only if lots are still out after that (EA keeps the old file and shows its
        // save-failed dialog); a travel save cannot be refused (EA never reads its result), it only retries longer. Unknown count = refuse.
        public static bool SaveRefuse(int leftDeferred, bool travel) { return !travel && leftDeferred != 0; }
        // Rodney 12-11 "retry, then refuse": past the flush settle (RecloudCore.kFlushSettleUs, 1 s) a page-in that answered "not yet" goes in
        public const int kSaveRetryMs = 10000, kSaveRetryTravelMs = 30000;
        // retry while a save has lots out (a known count) and its ceiling is not reached; travel waits longer, it has no refusal after it
        public static bool SaveRetry(int leftDeferred, bool travel, long waitedMs)
        {
            return leftDeferred > 0 && waitedMs < (travel ? kSaveRetryTravelMs : kSaveRetryMs);
        }
        // trip-short-wait-1228: a trip never stops for a stuck lot. TripWait is set by the travel hold (CloudedTravelHold.cs): inside its
        // attempts, and after a stuck hold until the trip is off, its frozen state is swept or the world quits. Only the hold and the trip's
        // own saves (SaveRun.sSgTrip) read it, never a player save. Their page-in wait then ends once NOTHING has moved for
        // kTripStuckMs (over the 1 s flush settle): no lot came in, no new object stands on a lot still out, no page-in step or flush
        // (TripSign). A lot that crawls without end ends at kSaveRetryTravelMs (30 s) per wait, as before.
        public const int kTripStuckMs = 1100;
        public static bool TripWait;
        public delegate void TripSignFn(out int objects, out long stamp);   // objects on the lots still out; stamp changes with a step
        public static TripSignFn TripSign;
        static bool sTripArmed; static int sTripBest, sTripAt, sTripObj, sTripDry; static long sTripStamp;
        public static void TripStart() { TripWait = true; sTripArmed = false; }
        public static bool TripStop(bool tripSave, int left, int nowMs) { return TripWait && tripSave && left > 0 && !TripMore(left, nowMs); }
        public static bool TripMore(int left, int nowMs)
        {
            int obj = 0; long stamp = 0;
            if (TripSign != null) TripSign(out obj, out stamp);
            bool fell = !sTripArmed || left < sTripBest;
            if (fell || obj > sTripObj || stamp != sTripStamp)
            {
                sTripArmed = true; sTripBest = left; sTripAt = nowMs; sTripDry = 0; sTripStamp = stamp;
                sTripObj = fell ? obj : Math.Max(obj, sTripObj);
            }
            else sTripDry++;
            return unchecked(nowMs - sTripAt) < kTripStuckMs || sTripDry < 2;   // a long frame alone is not "stuck": two quiet looks
        }

        // §167 read-back of the mark (queues read it): lots kept loaded by the household rule, lots refused by the hard check
        public static string MarkHomeLine(int deferred, int held, bool hhKnown)
        {
            return "cloudedborn: born-deferred-unknown-hh n=" + deferred + " held n=" + held + " household " + (hhKnown ? "known" : "unknown");
        }

        // householdtargets: a lot a household wish, opportunity or job reaches is not deferred at the next load; not known = kept in
        public static bool HouseholdTargetKeep(bool on, bool known, bool reached) { return on && (!known || reached); }

        // §167 held facts (shell CldHeld): a household / selected / unknown-scope Sim on the lot, a Suitcase (SU arrival luggage), a
        // vehicle owned by the active household's lot (any household lot while it is unknown)
        public static int Held(bool householdSim, bool suitcase, bool householdCar) { return householdSim || suitcase || householdCar ? kYes : kNo; }

        // docs/370 §167 hard check: a lot holding household Sims or household-owned objects (held kYes) is never born or clouded,
        // whatever the other rules say; unknown counts as household (refuses).
        public static int HeldGate(int r, int held)
        {
            if (r != kCloudable) return r;
            return held == kNo ? kCloudable : held == kYes ? kHouseholdHeld : kUnknownFact;
        }

        // the lot a household property stands on. EA's PropertyData.RabbitHole.LotId is the constant 0 [verified IL, Steam 1.67 and EA
        // 1.69]: a rabbit-hole partnership names only the object. liveLot = the object's lot, recordLot = the lot the mark recorded for it
        // while its lot is clouded (0 = none). Nothing names it: known = false. 0 with known = it stands in another world.
        public static ulong DeedLot(ulong lotId, bool otherWorld, ulong liveLot, ulong recordLot, out bool known)
        {
            known = true;
            if (lotId != 0) return lotId;
            if (otherWorld) return 0;
            if (liveLot != 0) return liveLot;
            known = recordLot != 0;
            return recordLot;
        }
        // a property that cannot be placed may be on this lot: the lot counts as the household's
        public static bool DeedHolds(ulong lot, ulong at, bool known) { return !known || at == lot; }

        // docs/370 §187 second mark pass, once the household is known (Play / arrival done, same load). Home gate, in place of
        // MarkHomeGate + HeldGate for the lots the first mark deferred: unknown household or a travel-home kind stays deferred, the
        // household's home or property refuses (kHome), held or unknown-held refuses. Unknown scope counts as household.
        public static int SecondHomeGate(int r, bool householdKnown, bool travelHome, bool householdLot, int held)
        {
            if (r != kCloudable) return r;
            if (!householdKnown || travelHome) return kHomeUnknownHh;
            if (householdLot) return kHome;
            if (held != kNo) return held == kUnknown ? kUnknownFact : kHouseholdHeld;
            return kCloudable;
        }

        // §187 row gate: the row is the state read in this pass (rowPass == pass), of a lot that is loaded now (not born, not
        // re-clouded), and that read equal at the first mark (count, census, worth): the row is what a world-file load gives
        public static int SecondRowGate(int rowPass, int pass, bool loaded, bool unchanged)
        {
            if (rowPass != pass || !loaded) return kUnknownFact;
            return unchanged ? kCloudable : kChangedSinceMark;
        }

        // §187 persistence: a row in the native mark list is born at the next load of the world file, and that load (new game,
        // first travel visit) runs with the household unknown. Pass-1 rows passed §167 with it unknown; a pass-2 row was cleared
        // only with the household known, so it may be honoured only where the household is known at load: never at a world-file
        // load. The pass therefore writes no row (CbSecondMark asks with false); unknown counts as household.
        public static bool RowHonouredAtLoad(int rowPass, bool householdKnownAtLoad) { return rowPass == 1 || householdKnownAtLoad; }

        public static bool SameRead(uint count1, uint census1, uint worth1, uint count2, uint census2, uint worth2) { return count1 == count2 && census1 == census2 && worth1 == worth2; }

        // §187 when the pass runs: switch on, a first mark of this world epoch left deferred lots, household known and at home
        // (Play done / arrival placed), live mode, no save running
        public static bool SecondPassDue(bool on, bool pending, bool sameEpoch, bool householdKnown, bool homeSet, bool live, bool saving)
        {
            return on && pending && sameEpoch && householdKnown && homeSet && live && !saving;
        }

        // §187 feed (Rodney 2026-12-09): the pass's candidates go to the §75 re-cloud one at a time, never as a mark row. Due only
        // with re-cloud on, a candidate left, no re-cloud op running, the household known (unknown counts as household), live mode
        // and no save; RcOut still runs RecloudDecide (household, selected Sim, unknown scope refuse) on each candidate.
        public static bool SecondFeedDue(bool recloudOn, bool candidates, bool jobBusy, bool householdKnown, bool live, bool saving)
        {
            return recloudOn && candidates && !jobBusy && householdKnown && live && !saving;
        }

        // §187 feed / docs/416 §5: every stepped re-cloud op reads its Sims, refs and
        // household / route walks once, in slices, shared by the pre-decide and the facts; RcStale refuses the lot when the walk is old
        public static bool RecloudSlicedWalk(bool stepped, bool trigger, bool feed, bool saveComplete)
        {
            return stepped;   // unsliced walks ran 350-1238 ms in one step on a 40k-node venue lot (r3)
        }

        // §187 read-back (queues read it)
        public static string SecondPassLine(string world, int n, int skippedHh, int skippedHeld, int skippedChanged, int skippedOther, int deferred)
        {
            return "cloudedborn: born-second-pass world " + world + " n=" + n + " skipped-hh=" + skippedHh + " skipped-held=" + skippedHeld
                + " skipped-changed=" + skippedChanged + " skipped-other=" + skippedOther + " deferred=" + deferred;
        }

        public static int Decide(LotFacts f) { return Decide(f, false); }

        // vacantLater (Rodney 2026-12-04): a residential lot no household lives on may load later under fog. The caller
        // must page it in first when real estate, move-in or Edit Town touches it (docs/370 §6 P2). Off: P1 rule 12 holds.
        public static int Decide(LotFacts f, bool vacantLater) { return Decide(f, vacantLater, false); }

        // venuesLater (lever 1, docs/370 §43): a purchasable (tagged) venue that is not a resort may load later; the destination
        // hooks (CloudedVenues.cs) page it in first. Unknown Resort refuses.
        public static int Decide(LotFacts f, bool vacantLater, bool venuesLater)
        {
            if (f == null) return kUnknownFact;
            // order: identity, household and Sims first (the household exemption), then world state, then the lot's contents
            if (f.WorldLot != kNo) return f.WorldLot == kYes ? kWorldLot : kUnknownFact;
            if (f.HouseholdKnown != kYes) return f.HouseholdKnown == kNo ? kNoHousehold : kUnknownFact;
            if (f.StoneLot == kYes) return kWeatherStoneLot;   // born: lifted by a keep row that keeps the stone (StoneKeptLift, docs/414)
            int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kSimsOn, kHouseholdNear, kCameraNear, kSimRefers, kScriptRefers, kFutureWorld, kResidential, kOccupied, kPurchasable, kUntaggedVenue, kTombOrShell };
            int[] val = { f.ActiveLot, f.HouseholdHome, f.HouseholdProperty, f.Houseboat, f.SimsOn, f.HouseholdNear, f.CameraNear, f.SimRefers, f.ScriptRefers, f.FutureWorld, f.Residential, f.Occupied, f.PurchasableVenue, f.UntaggedVenue, f.TombOrShell };
            for (int i = 0; i < rule.Length; i++)
            {
                if (rule[i] == kResidential && val[i] == kYes && vacantLater && f.Occupied == kNo) continue;  // vacant home: later
                if (rule[i] == kPurchasable && val[i] == kYes && venuesLater && f.Resort == kNo) continue;   // venue: page-in on destination
                if (f.DesimClear == kYes && UnloadDesimCore.Lifts(rule[i])) continue;   // docs/370 §42: UnloadDesim clears the Sims
                if (rule[i] == kTombOrShell && f.DesimClear == kYes && f.ApartmentUnit == kYes) continue;   // §48 B2
                if (rule[i] == kTombOrShell && TombRuleLifted(f)) continue;   // §70 kCloudedTombs: B2 replays a tomb-only lot
                if (val[i] == kYes) return rule[i];
                if (val[i] != kNo) return kUnknownFact;
            }
            if (f.ObjectsScanned != kYes || f.Objects < 0) return kUnknownFact;
            if (f.PinnedObject != null) return kPinned;
            if (f.Objects == 0) return kNoObjects;
            return kCloudable;
        }

        // Row flag 2 (vacant home) of a cloudable mark: the native born thunk takes a residential lot only with it. Read from the
        // facts, not as Decide(f, false) != kCloudable: with unloaddesim (DesimClear) the residential rule lifts there too, so no
        // home got the flag and every residential row was refused at load (clouded-integ-1205 bp: 41 lots why 10).
        // NPC home (docs/370 §42, clouded-npchome-1205): marked only under the unloaddesim lift (DesimClear), so the row carries
        // flag 2 too, else native refuses it (why 10). Explicit household exemption here as well as in Decide: household home /
        // property / active lot never; unknown counts as household. Live, the occupied rule goes to UdLive, or pages in when
        // unloaddesim is off; vacant-only page-alls (play flow, move dialog, NPC pick) page these in too (conservative).
        public static bool VacantRow(LotFacts f, bool vacantLater)
        {
            if (f == null || f.Residential != kYes) return false;
            if (f.Occupied == kNo) return vacantLater;
            return f.Occupied == kYes && f.DesimClear == kYes && f.HouseholdKnown == kYes && f.HouseholdHome == kNo
                && f.HouseholdProperty == kNo && f.ActiveLot == kNo;
        }

        // mutant: ["a player save takes the trip's short wait", "return TripWait && tripSave &&", "return TripWait &&"]
        // mutant: ["a step is not progress", "|| stamp != sTripStamp", ""]
// mutant: ["loaded objects are not progress", "|| obj > sTripObj", ""]
// mutant: ["one long frame is stuck", "|| sTripDry < 2", ""]
// mutant: ["a stuck lot is waited for without end by the trip", "< kTripStuckMs || sTripDry < 2", ">= 0"]
// mutant: ["a trip waits without the ceiling", "return leftDeferred > 0 && waitedMs < (travel ? kSaveRetryTravelMs : kSaveRetryMs);", "return leftDeferred > 0;"]
// mutant: ["no household: scope known while travelling","hasHousehold || playFlow || (inWorld && !travelling && !simPending)","hasHousehold || playFlow || (inWorld && !simPending)"]
        // mutant: ["no household: scope known with a Sim about to be selected","hasHousehold || playFlow || (inWorld && !travelling && !simPending)","hasHousehold || playFlow || (inWorld && !travelling)"]
        // mutant: ["no household: scope known before the world is up","hasHousehold || playFlow || (inWorld && !travelling && !simPending)","hasHousehold || playFlow || (!travelling && !simPending)"]
        // Is it settled whose lots are the household's, for a page-in? hasHousehold = the active one, or the last one on a trip. Without
        // one it is as soon as the world is up (inWorld: EA has a state such as Edit Town or live) and no Sim is about to be selected.
        public static bool PageInScopeKnown(bool hasHousehold, bool playFlow, bool inWorld, bool travelling, bool simPending)
        {
            return hasHousehold || playFlow || (inWorld && !travelling && !simPending);
        }

        // May a page-in of a born lot that has a Household go on (CbClearEnsure)? Only an NPC home (VacantRow, unloaddesim) is born
        // with a Household; it must page in (play flow pages every home before the picker sets the active household, so the picked
        // family never lands on an empty lot: clouded-integ-1205b sv-smoke, Villa Alto household-born). The active household's lot,
        // the active lot and an unknown active-household state (hhKnown false) never: unknown counts as household.
        public static bool BornHouseholdPageIn(bool hasHousehold, bool hhKnown, bool isActiveHousehold, bool isActiveLot)
        {
            return !hasHousehold || (hhKnown && !isActiveHousehold && !isActiveLot);
        }

        // docs/924 §4 stone pin. Source of the pinned lot, in order: the per-save sidecar (ts3native played store, written at save from
        // WeatherStone.Instance.LotCurrent), then the first-visit mark ids. The native pre-skip row scan of docs/924 §4.1 is not built
        // (no pre-skip row reader exists): no source = today's behaviour (EA may spawn a second stone; StoneDrops destroys none without a saved pin lot).
        public const int kStoneSrcNone = 0, kStoneSrcSidecar = 1, kStoneSrcMark = 2;
        public static ulong StonePinLot(ulong sidecarLot, ulong markLot, out int src)
        {
            if (sidecarLot != 0) { src = kStoneSrcSidecar; return sidecarLot; }
            if (markLot != 0) { src = kStoneSrcMark; return markLot; }
            src = kStoneSrcNone; return 0;
        }
        // the StoneLot fact of one lot: it holds a live stone, or it is the pinned lot (its stone may still be born)
        public static int StoneLotFact(bool holdsLiveStone, ulong lot, ulong pinnedLot)
        {
            return holdsLiveStone || (pinnedLot != 0 && lot == pinnedLot) ? kYes : kNo;
        }
        // docs/924 §4.4 old saves with two stones: which stone stays bound. bound = index of sInstance among the live stones
        // (-1 none); else the first idle one; -1 = none can be bound (all busy): nothing is dropped then.
        public static int StoneKeep(int bound, bool[] idle)
        {
            if (bound >= 0) return bound;
            if (idle != null) for (int i = 0; i < idle.Length; i++) if (idle[i]) return i;
            return -1;
        }
        // a stone's lot: unreadable or the world lot = unknown scope; any household claim or property = household
        public static int StoneScope(bool readable, bool worldLot, bool householdLot, bool householdProperty, bool playerSimOnIt)
        {
            if (!readable || worldLot) return kUnknown;
            return householdLot || householdProperty || playerSimOnIt ? kYes : kNo;
        }
        // the kept stone is the saved one only if a stone was bound before this pass touched anything, the kept stone is that bound
        // one (keptIsBound) and it stands on the saved pin lot
        public static bool StoneKeptProven(bool boundAtStart, bool keptIsBound, ulong keptLot, ulong savedPinLot)
        {
            return boundAtStart && keptIsBound && savedPinLot != 0 && keptLot == savedPinLot;
        }
        // the stones to Destroy(): never the kept one, never a busy one (summoning, in use, a user), never one the game's
        // spawn was not seen to make (unknown origin = household: the player may have placed it), never one whose lot scope is
        // not a known non-household lot (lotScope kNo; household, selected-Sim lot or unknown scope = anything else). No kept
        // stone: none (a world never loses its last stone to this).
        public static List<int> StoneDrops(int keep, bool keptProven, bool[] idle, int[] lotScope, bool[] madeByWorld)
        {
            List<int> r = new List<int>();
            if (keep < 0 || !keptProven || idle == null || lotScope == null || idle.Length != lotScope.Length
                || madeByWorld == null || idle.Length != madeByWorld.Length) return r;
            for (int i = 0; i < idle.Length; i++)
                if (i != keep && madeByWorld[i] && idle[i] && lotScope[i] == kNo) r.Add(i);
            return r;
        }

        // Re-cloud on demand (docs/370 §75, Rodney 2026-12-04): may this LOADED lot be paged back out under fog? The never-re-cloud
        // list: world lot, household lots (home, property, active lot, houseboat), near household or selected Sims, a Sim on it,
        // a Sim / role / situation / service referring to it (NPC homes: their residents refer to them), objects in use, open
        // interactions, pending routes, and every NPC home (Occupied: lot.Household set) until far-Sim exists: its residents need not
        // be instantiated, so no Sim refers to it (gap R4, docs/370 §66). Unknown scope counts as household: any unknown fact refuses. Residential, venue type,
        // pins and future world do not matter here: the page is the lot's current state, not the world file.
        public static int RecloudDecide(LotFacts f)
        {
            if (f == null) return kUnknownFact;
            if (f.WorldLot != kNo) return f.WorldLot == kYes ? kWorldLot : kUnknownFact;
            if (f.HouseholdKnown != kYes) return f.HouseholdKnown == kNo ? kNoHousehold : kUnknownFact;
            if (f.StoneLot == kYes) return kWeatherStoneLot;   // re-cloud: refused unless a K3 keep op keeps the stone (RecloudStoneFact, docs/370 sec. 215.3)
            int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kOccupied, kSimsOn, kHouseholdNear, kSelectedNear, kSimRefers, kScriptRefers,
                kObjectsInUse, kOpenInteractions, kPendingRoutes };
            int[] val = { f.ActiveLot, f.HouseholdHome, f.HouseholdProperty, f.Houseboat, f.Occupied, f.SimsOn, f.HouseholdNear, f.SelectedNear, f.SimRefers,
                f.ScriptRefers, f.ObjectsInUse, f.OpenInteractions, f.PendingRoutes };
            for (int i = 0; i < rule.Length; i++)
            {
                if (f.DesimClear == kYes && UnloadDesimCore.Lifts(rule[i])) continue;   // docs/370 §42 (D10): ClearArea clears the NPC Sims
                if (val[i] == kYes) return rule[i];
                if (val[i] != kNo) return kUnknownFact;
            }
            if (f.ObjectsScanned != kYes || f.Objects < 0) return kUnknownFact;
            if (f.Objects == 0) return kNoObjects;
            return kCloudable;
        }

        // Every rule that refuses the lot, in rule order (Decide reports only the first). Same facts, same exemptions as
        // Decide; AllReasons(f, v)[0] == Decide(f, v) whenever Decide refuses. Diagnostics: names every blocker of a lot.
        public static List<int> AllReasons(LotFacts f, bool vacantLater) { return AllReasons(f, vacantLater, false); }

        public static List<int> AllReasons(LotFacts f, bool vacantLater, bool venuesLater)
        {
            List<int> r = new List<int>();
            if (f == null) { r.Add(kUnknownFact); return r; }
            if (f.WorldLot != kNo) { r.Add(f.WorldLot == kYes ? kWorldLot : kUnknownFact); return r; }
            if (f.HouseholdKnown != kYes) { r.Add(f.HouseholdKnown == kNo ? kNoHousehold : kUnknownFact); return r; }
            if (f.StoneLot == kYes) r.Add(kWeatherStoneLot);
            int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kSimsOn, kHouseholdNear, kCameraNear, kSimRefers, kScriptRefers, kFutureWorld, kResidential, kOccupied, kPurchasable, kUntaggedVenue, kTombOrShell };
            int[] val = { f.ActiveLot, f.HouseholdHome, f.HouseholdProperty, f.Houseboat, f.SimsOn, f.HouseholdNear, f.CameraNear, f.SimRefers, f.ScriptRefers, f.FutureWorld, f.Residential, f.Occupied, f.PurchasableVenue, f.UntaggedVenue, f.TombOrShell };
            for (int i = 0; i < rule.Length; i++)
            {
                if (rule[i] == kResidential && val[i] == kYes && vacantLater && f.Occupied == kNo) continue;
                if (rule[i] == kPurchasable && val[i] == kYes && venuesLater && f.Resort == kNo) continue;
                if (f.DesimClear == kYes && UnloadDesimCore.Lifts(rule[i])) continue;
                if (rule[i] == kTombOrShell && f.DesimClear == kYes && f.ApartmentUnit == kYes) continue;   // §48 B2
                if (rule[i] == kTombOrShell && TombRuleLifted(f)) continue;   // §70 kCloudedTombs: B2 replays a tomb-only lot
                if (val[i] == kYes) r.Add(rule[i]);
                else if (val[i] != kNo && !r.Contains(kUnknownFact)) r.Add(kUnknownFact);
            }
            if (f.ObjectsScanned != kYes || f.Objects < 0) { if (!r.Contains(kUnknownFact)) r.Add(kUnknownFact); }
            else
            {
                if (f.PinnedObject != null) r.Add(kPinned);
                if (f.Objects == 0) r.Add(kNoObjects);
            }
            return r;
        }

        // [inferred, docs/51 §659] main-thread object instantiation cost at world load, Sunset Valley: LoadLots 9.85-10.08 s
        // for 11,948 objects (Atlas docs/033 §3, s3 docs/39 §10.1) = 0.85 ms per object. Script PostLoad is extra, unmeasured.
        public const double kMsPerObject = 0.85;
        public static double EstimateMs(int objects) { return objects <= 0 ? 0 : objects * kMsPerObject; }

        // Distance from (px, pz) to the rectangle of the lot's four corners (any order), 0 inside. Moved from Atlas
        // LotFootprint.RectDist (G-666): corners sorted by angle around their mean, so a crossed list still gives the
        // rectangle. Never farther than the centre distance, so near-lot refusals only get stricter.
        // docs/1007: the camera-near ring for EA's live Lot LOD distance lodM (WorldManager+0xDC, 70 vanilla, up to 300 with
        // Apex LotDetailRange). EA ranks by the squared largest-axis distance to the lot rectangle in lot space (or the centre),
        // at most sqrt 2 below our rectangle distance, so a lot EA may detail is within 1.415 x lodM of RectDist; plus 32 m for
        // camera travel between two one-second scans. Never below 250 m: vanilla 70 gives 131, so the ring stays exactly 250.
        public const float kCamNearM = 250f, kLodRectFactor = 1.415f, kLodSlackM = 32f;
        public static float CameraNearM(int lodM) { return Math.Max(kCamNearM, lodM > 0 ? lodM * kLodRectFactor + kLodSlackM : 0f); }

        public static float RectDist(float[] xs, float[] zs, float px, float pz)
        {
            double cx = (xs[0] + xs[1] + xs[2] + xs[3]) / 4.0, cz = (zs[0] + zs[1] + zs[2] + zs[3]) / 4.0;
            int[] o = { 0, 1, 2, 3 };
            double[] a = new double[4];
            for (int i = 0; i < 4; i++) a[i] = Math.Atan2(zs[i] - cz, xs[i] - cx);
            Array.Sort(a, o);
            bool inside = true; double best = double.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                double x0 = xs[o[i]], z0 = zs[o[i]], x1 = xs[o[(i + 1) % 4]], z1 = zs[o[(i + 1) % 4]];
                double ex = x1 - x0, ez = z1 - z0, wx = px - x0, wz = pz - z0;
                if (ex * wz - ez * wx < 0) inside = false;   // counter-clockwise order: inside is left of every edge
                double len = ex * ex + ez * ez, t = len > 0 ? (wx * ex + wz * ez) / len : 0;
                if (t < 0) t = 0; else if (t > 1) t = 1;
                double dx = px - (x0 + t * ex), dz = pz - (z0 + t * ez), d = dx * dx + dz * dz;
                if (d < best) best = d;
            }
            return inside ? 0f : (float)Math.Sqrt(best);
        }

        // Reload of a save whose manifest names born (still empty) lots (docs/370 §4.2, Rodney 2026-12-04: never load them
        // empty). Same world file (size and time match): the lot comes back born and pages in later, checked against its
        // recorded vanilla object count. World file changed: refill the lot from the current world file the way EA fills a
        // lot it has never seen (no count check, counts recorded anew, one notice per load). Lot gone from the current
        // world: nothing to fill, logged. Unknown world-file facts (size or time 0) count as changed: refill, never empty.
        public const int kPlanBornChecked = 0, kPlanRefill = 1, kPlanGone = 2;
        public static int ReloadPlan(ulong manSize, ulong manTime, ulong curSize, ulong curTime, bool lotInWorld)
        {
            if (!lotInWorld) return kPlanGone;
            bool same = manSize != 0 && manTime != 0 && manSize == curSize && manTime == curTime;
            return same ? kPlanBornChecked : kPlanRefill;
        }

        // Slack budget for background page-ins (Rodney 2026-12-04: background work uses only a light tick's slack; Atlas
        // Rebase.cs #44 pattern, docs/370 P7): a light tick (under the 33 ms target) puts its slack, at most 8 ms, into a
        // bank; a heavy tick empties the positive bank (a busy machine never spends slack saved earlier). A lot whose
        // estimated cost the bank covers may start in a light tick; its measured cost is then taken out (the bank may go
        // negative: later light ticks repay it first). Until P3 splits one page-in over ticks, the cost of one lot lands in
        // one frame; the bank keeps the average spend inside the slack.
        // A 30 fps cadence ticks at ~33.3 ms (EA Aurora Skies census 2026-12-08: the fill ran 1800 calls a minute, never started a lot):
        // ticks under kSlackHeavyMs earn at least kSlackTrickleMs; only ticks of kSlackHeavyMs and more count as heavy.
        public const double kSlackTargetMs = 33, kSlackCapMs = 8, kSlackBankMaxMs = 4000, kSlackHeavyMs = 40, kSlackTrickleMs = 0.5;
        public static bool SlackStep(ref double bankMs, double tickMs, double needMs)
        {
            if (tickMs <= 0 || tickMs >= kSlackHeavyMs) { if (bankMs > 0) bankMs = 0; return false; }
            bankMs = Math.Min(kSlackBankMaxMs, bankMs + Math.Max(kSlackTrickleMs, Math.Min(kSlackCapMs, kSlackTargetMs - tickMs)));
            return bankMs >= Math.Max(1.0, Math.Min(needMs, kSlackBankMaxMs));   // a lot past the bank's top still starts once it is full
        }

        // Fill floor (Rodney 2026-12-08: the fill never starves): with lots pending and the caller's live/unpaused gate open, at least
        // kSlackFloorLotsPerMin starts a minute at any tick time, also when the slow ticks are our own page-ins (no frame-max back-off).
        // A start is due when none started for 60/kSlackFloorLotsPerMin s; the first call of a world starts one at once.
        public const int kSlackFloorLotsPerMin = 3;
        public const long kSlackFloorGapUs = 60000000L / kSlackFloorLotsPerMin;
        public static bool SlackFloor(long lastUs, long nowUs) { return lastUs == 0 || nowUs - lastUs >= kSlackFloorGapUs; }

        // SlackStep, then the floor (floorLive: the caller's live gate). true = start one now; floor = started by the floor only (the
        // caller does not debit the bank: the floor is its own budget). Any start restarts the floor clock (lastUs; 0 = none yet).
        public static bool SlackGo(ref double bankMs, ref long lastUs, double tickMs, double needMs, long nowUs, bool floorLive, out bool floor)
        {
            floor = false;
            bool go = SlackStep(ref bankMs, tickMs, needMs);
            if (!go && floorLive && SlackFloor(lastUs, nowUs)) go = floor = true;
            if (go) lastUs = nowUs;
            return go;
        }

        // docs/370 §154 floor-sliced fill: a floor start pages in through the sliced page-in (docs/384 P2, native [Clouded]
        // SlicedPageIn=1), one slice a frame at any tick time: the slack's preload budget (normalMs, 0 on a heavy tick) but at least
        // kSlackFloorSliceMs, so a floor lot never stalls. A 726-object lot at 0.85 ms/object is ~155 slices (~9 s at 60 ms ticks),
        // well inside the 20 s floor gap.
        public const double kSlackFloorSliceMs = 4;
        public static double FloorSliceMs(double normalMs) { return Math.Max(normalMs, kSlackFloorSliceMs); }
        public static string FloorWholeLine(ulong id, int objects, string why, int count)
        {
            return "cloudedborn: floor-whole lot=0x" + id.ToString("X16") + " objects=" + objects + " why=" + why + " count=" + count;
        }

        // Facts for the mark (the skip list written after a first-visit load): the household, camera and active-lot facts
        // are re-decided live at every load (cloudedborn pages a lot in at once when one holds), so the mark leaves them out.
        public static void MarkFacts(LotFacts f)
        {
            if (f == null || f.WorldLot != kNo) return;
            f.HouseholdKnown = kYes;
            f.ActiveLot = kNo; f.HouseholdHome = kNo; f.HouseholdProperty = kNo; f.HouseholdNear = kNo; f.CameraNear = kNo;
        }

        // Save load with deferred lots (docs/370 10.1). A reader object waits for its lot's page-in only when it is script
        // logic whose proxy is known to be unbound; unknown = post-load now, in EA's order (vanilla).
        public static bool HoldObject(bool scriptLogic, int proxyBound) { return scriptLogic && proxyBound == kNo; }

        // The defer list written at a save (docs/370 10.1, §10.2): live facts cloudable (Decide: household home / property, active lot,
        // near household or selected Sims, Sims on it or referring to it all refuse; unknown refuses), and either a community lot or a
        // vacant home (VacantRow with no household: no NPC home, a save load has no de-sim), no household or venue owner. Unknown = not listed.
        public static bool DeferListable(int decide, int community, int owned, bool vacantHome)
        {
            return decide == kCloudable && owned == kNo && (community == kYes || (community == kNo && vacantHome));
        }

        // Class census of a lot: FNV-1a over the sorted class names (object ids differ between new games). Atlas Born.ClassCensus.
        public static uint ClassCensus(List<string> classes)
        {
            List<string> l = new List<string>(classes);
            l.Sort(string.CompareOrdinal);
            uint h = 2166136261;
            foreach (string s in l) { foreach (char c in s) { h ^= c; h *= 16777619; } h ^= 10; h *= 16777619; }
            return h;
        }

        // docs/370 §13: EA's Lot.EnsureLotObjects (run for every lot after its load, LotManager.PostLoadLot) creates a missing
        // mailbox, trash can, post box, helm, front desk or festival marker, also on a born (skipped) lot. A lot holding only such
        // objects (objects = native count, ensure = those of the ensure classes): the mark gains nothing by skipping it, and before a
        // page-in they are EA's placeholders, removed so the world file's own copies load (EnsureLotObjects runs again after).
        public static bool EnsureOnly(int objects, int ensure) { return objects > 0 && objects == ensure; }

        // docs/370 §16: a born lot whose only objects are EnsureLotObjects placeholders (removed first) and terrain ponds. EA makes
        // a lot's LotPond objects from the lot's terrain ponds, outside the object layer the born skip leaves out (rerun8: 1-2
        // LotPond on each skipped pond lot, the vanilla count includes them), so they stay and the page-in loads the rest next to them.
        public static bool WorldContentOnly(int objects, int ensure, int ponds) { return objects > 0 && ensure >= 0 && ponds >= 0 && objects == ensure + ponds; }

        // docs/370 §17: every other object on a born lot before its page-in was made by script after the load (the object layer is
        // skipped), e.g. the Seasons WeatherStone that live-mode entry drops on a random community lot. It stays beside the layer
        // and leaves the check. Only when script sees every native object (objects == ensure + ponds + spawns): a native-only
        // object (script init not run yet) keeps the lot born until a later try.
        // retry (§22): after the first -7 and its backoff (5 s, script init long done) a native object script still does not see is
        // no layer object either (the layer was never loaded, §19.3), so it stays beside the layer too. rerun14: the reloaded
        // WeatherStone lot read native 2 / script 1 for 20 min and never paged in. Script seeing more than native still refuses.
        // docs/370 §56.5 keep identity: an object the born keep load created (native Mark op 12) is lot content, never a script
        // spawn, whatever its kind (rabbit hole, role giver, a slotted child or an object the lot query missed). The page-in's
        // spawn list, its foreign check and its Mark 5 hint read these three; the hint counts kept objects too (native subtracts
        // its own identity count, ClHintBeside).
        public static bool SpawnCandidate(bool ensureOrPond, bool keptId) { return !ensureOrPond && !keptId; }
        public static int BesideKept(int objects, int kept) { return kept <= 0 ? objects : kept >= objects ? 0 : objects - kept; }
        public static int KeptHint(int spawns, int kept, int lotCount) { return spawns > 0 && kept >= 0 && spawns + kept == lotCount ? spawns + kept : -1; }

        public static bool KeepBeside(int objects, int ensure, int ponds, int spawns, bool retry)
        {
            int seen = ensure + ponds + spawns;
            return objects > 0 && ensure >= 0 && ponds >= 0 && spawns >= 0 && (retry ? objects >= seen : objects == seen);
        }

        // docs/370 §56 kCloudedKeepObjects: pin kinds the native per-object keep loads alone on a born lot (by type, not class:
        // RabbitHole base, IRoleGiver). EA's world-start readers of these (careers, school, rabbit-hole lookups, RoleManagerTask)
        // see the object itself at world start, as vanilla.
        public static bool KeepKind(string pinKey) { return pinKey == "rabbit hole" || pinKey == "role giver"; }
        // role givers that read other lot objects (docs/370 §56.1 [verified]: Piano the band instruments in its room, bars the
        // extenders / counters and room surfaces, ShowStage its show floor and lights, VelvetRopes the other ropes, PoolBar a
        // world-start fixup): never kept alone, their lots stay pinned. Checked on every base type of the object.
        public static bool KeepNeedsOthers(string typeName)
        {
            return typeName == "Piano" || typeName == "BarAdvanced" || typeName == "BarProfessional" || typeName == "PoolBar"
                || typeName == "ShowStage" || typeName == "VelvetRopes";
        }
        // kFlagKeeps (16, mark row: born with its kept objects, native CL_KEEPS): one definition, the §55 layout above

        // docs/370 §213/§214 (back in §219.7): a world-builder data object joins a keep row's cloud list when it is on the lot, or off any
        // lot and standing on it (§41.11 adopt rule)
        // mutant: ["data object of another lot joins","|| (offAnyLot && standsHere)","|| standsHere"]
        // mutant: ["any off-lot data object joins","|| (offAnyLot && standsHere)","|| offAnyLot"]
        // mutant: ["only on-lot data objects join","return onThisLot || (offAnyLot","return onThisLot && (offAnyLot"]
        public static bool KeepCloudWbd(bool onThisLot, bool offAnyLot, bool standsHere)
        {
            return onThisLot || (offAnyLot && standsHere);
        }
        // docs/370 §219, docs/413 §4 live-id twin rule (mirror of native ClGateAct gate 2): at a keep-row page-in a record on the
        // cloud list loads with its id (0); off the list it is a twin of a live kept object (2: id 0, flagged, EA's tail destroys it)
        // only when its id is live, else it loads with its own id (0): what EA destroyed at world start comes back for the replay.
        public static int KeepLiveAct(bool onCloudList, bool live) { return live ? 2 : 0; }  // §219.3: a live cloud-list id twins too
        // §219: on a keep row an object whose id native found live at the page-in is a kept original (lot content), never a spawn
        public static bool KeepLiveOriginal(uint rowFlags, bool live) { return (rowFlags & kFlagKeeps) != 0 && live; }
        // docs/1000 §4 ledger roles: W = id read from the lot's stream (world file, page file, save), S = made while the lot was out
        // (random id, a script maker), N = native-only (no proxy). A stream id with no proxy is still N: it is not a script object.
        public const char kRoleW = 'W', kRoleS = 'S', kRoleN = 'N';
        public static char IdRole(bool fromStream, bool hasProxy) { return !hasProxy ? kRoleN : fromStream ? kRoleW : kRoleS; }

        // The keep set of one lot, or null when the lot cannot be born with a keep set. Per object i: parent[i] = index of its
        // parent on the lot (-1 none, -2 parent off the lot or unknown), keptKind[i], pins[i] (the mark's hook pin). The set is the
        // kept-kind objects closed over parent and child links (a slotted child or a parent loads with the object, never split);
        // the lot qualifies only when every pinning object is in the set and the set is not the whole lot. A link off the lot
        // refuses (the keep must not reach another lot's objects).
        public static bool[] KeepPlan(int[] parent, bool[] keptKind, bool[] pins)
        {
            if (parent == null || keptKind == null || pins == null || parent.Length != keptKind.Length || pins.Length != parent.Length) return null;
            int n = parent.Length;
            bool[] keep = new bool[n];
            bool any = false;
            for (int i = 0; i < n; i++) if (keptKind[i]) { keep[i] = true; any = true; }
            if (!any) return null;
            for (bool grew = true; grew;)
            {
                grew = false;
                for (int i = 0; i < n; i++)
                {
                    int p = parent[i];
                    if (p < -1 || p >= n) { if (keep[i]) return null; continue; }
                    if (p < 0) continue;
                    if (keep[i] && !keep[p]) { keep[p] = true; grew = true; }
                    if (keep[p] && !keep[i]) { keep[i] = true; grew = true; }
                }
            }
            int kept = 0;
            for (int i = 0; i < n; i++)
            {
                if (pins[i] && !keep[i]) return null;
                if (keep[i]) kept++;
            }
            return kept < n ? keep : null;
        }

        // docs/370 §224: KeepPlan sees only the pins checked object by object (hook pins, vehicle holds). The mark also pins by holds
        // outside them (§70 special holds, §71.4 urn holds, a world type pin); a keep row clears the lot's pin, so a lot with such a
        // key gets none. lotPins null = no mark walk (KeepPlan alone decides).
        // mutant: ["unchecked hold accepted","!checkedKeys.Contains(k)) return false;","!checkedKeys.Contains(k)) return true;"]
        // mutant: ["nothing checked accepted","if (checkedKeys == null || !checkedKeys.Contains(k))","if (checkedKeys != null && !checkedKeys.Contains(k))"]
        // mutant: ["no mark walk refuses","if (lotPins == null) return true;","if (lotPins == null) return false;"]
        public static bool KeepPinsCovered(List<string> lotPins, List<string> checkedKeys)
        {
            if (lotPins == null) return true;
            foreach (string k in lotPins) if (checkedKeys == null || !checkedKeys.Contains(k)) return false;
            return true;
        }

        // docs/1000 §4 id ledger of one born / re-clouded lot (docs/370 §219.1): role per id (W stream, S spawn, N native-only) and
        // aliases (a W id -> the live survivor). Built once per lot at the mark / page-in, flat dictionaries, nothing per frame. It
        // replaces the hidden counts (§33 HiddenNow, §193 CarriedHidden): an N row is subtracted only while its id is in the lot
        // vector, still script-less to the lot query and not out by another rule; a reload carries the rows, not a number.
        public sealed class IdLedger
        {
            public readonly Dictionary<ulong, char> Role = new Dictionary<ulong, char>();
            public readonly Dictionary<ulong, ulong> Alias = new Dictionary<ulong, ulong>();
            public void Set(ulong id, char role) { Role[id] = role; }
            public bool Is(ulong id, char role) { char r; return Role.TryGetValue(id, out r) && r == role; }
            public int Count(char role) { int n = 0; foreach (char r in Role.Values) if (r == role) n++; return n; }
            public void Drop(char role) { foreach (ulong k in new List<ulong>(Role.Keys)) if (Role[k] == role) Role.Remove(k); }
            // a carried ledger (save snap, sidecar) under this one: rows this world already has win
            public void Under(IdLedger o) { if (o == null) return; foreach (KeyValuePair<ulong, char> e in o.Role) if (!Role.ContainsKey(e.Key)) Role[e.Key] = e.Value; foreach (KeyValuePair<ulong, ulong> e in o.Alias) if (!Alias.ContainsKey(e.Key)) Alias[e.Key] = e.Value; }
        }
        // one lot vector entry against the N rows: subtracted only when it is an N row, not listed by the lot query now (it became
        // visible content) and not out by another rule (effect, vector Sim, spirit). A gone N row is simply absent from the vector.
        public static bool NRowLeft(bool isN, bool listed, bool ruledOut) { return isN && !listed && !ruledOut; }
        // docs/990 §3.3 / docs/370 §217 keep kind "vehicle" (kCloudedKeepVehicles): every vehicle on an NPC home is kept, its holder
        // (ParkingSpace / BikeRack / BroomStand parent) follows through KeepPlan's parent closure. EA's away readers (GetVehicle via
        // LotHome, preferred / reserved picks, boasts) then see the real car. Household, selected or unknown-scope homes never qualify
        // (hhExempt: the active household lives there, or the active household is not known yet).
        public static bool KeepVehicle(bool switchOn, bool isVehicle, bool residentHome, bool hhExempt)
        {
            return switchOn && isVehicle && residentHome && !hhExempt;
        }
        // a keep row of vehicles / urns only keeps the §42 de-sim lift of an NPC home (DesimClear stays); a row with a role giver
        // drops it (Sims on or bound for it page it in, §56.2)
        // docs/990 §3.2 / docs/370 §217.2 (kCloudedKeepRoleSets): the partner classes an M5 giver (KeepNeedsOthers) reads on its own
        // lot, kept with it instead of refusing the row [V decompiled 1.67: Piano.PushRoleStartingInteraction room BandInstruments,
        // BarAdvanced.GetReviewText the lot's bars, BarProfessional extenders, ShowStage.FindNearestShowFloor / its rig, VelvetRopes
        // the lot's ropes]. null = not an M5 giver.
        public static string[] KeepPartners(string typeName)
        {
            switch (typeName)
            {
                case "Piano": return new[] { "BandInstrument" };
                case "BarAdvanced": case "BarProfessional": case "PoolBar": return new[] { "BarAdvanced", "BarExtender" };
                case "ShowStage": return new[] { "ShowFloor", "ShowStageRig" };
                case "VelvetRopes": return new[] { "VelvetRopes" };
            }
            return null;
        }
        public static void KeepAddPartners(string[] chain, List<string> into)
        {
            foreach (string t in chain) { string[] p = KeepPartners(t); if (p != null) foreach (string x in p) if (!into.Contains(x)) into.Add(x); }
        }
        // role kind of one object (chain = its type names, most derived first): a plain giver "role giver" (§56, unchanged); an M5
        // giver or a partner of an M5 giver on the lot "role set" when the switch is on and the lot is not exempt; else null (an
        // M5 giver then refuses the row, as before)
        public static string KeepRoleKind(bool setsOn, bool isGiver, string[] chain, List<string> lotPartners, bool hhExempt)
        {
            bool m5 = false;
            foreach (string t in chain) if (KeepNeedsOthers(t)) m5 = true;
            if (isGiver && !m5) return "role giver";
            if (!setsOn || hhExempt) return null;
            if (isGiver) return "role set";
            if (lotPartners != null) foreach (string t in chain) if (lotPartners.Contains(t)) return "role set";
            return null;
        }
        // docs/990 §3.5 / docs/370 §217.1 keep kind "urnstone" (kCloudedKeepUrns): every urn on a lot that is not the household's (or any
        // lot while the household is unknown) is kept; its world-file script half binds as at any load, so no park / transplant runs
        public static bool KeepUrn(bool switchOn, bool isUrn, bool hhExempt)
        {
            return switchOn && isUrn && !hhExempt;
        }
        // docs/990 §3.4 / docs/370 §217.3 keep kind "gangway" (kCloudedKeepGangways): the Gangway of an empty port on Isla Paradiso is
        // kept, so EA's away readers (Lot.GetGangway, IsUnoccupiedPortLot -> Helm.GetValidPortsForHousehold: NPC move, helm pick,
        // change-port social) answer as vanilla [V decompiled 1.67 Lot.cs:9577-9605]. The docking slot is the gangway's own
        // (Gangway.CreateAndDockHouseboat GetPositionOfSlot), so nothing else of the port is read. hullBound: a hull names the gangway
        // (docked: the §174 unit rule; sailing back: it would move onto a clouded lot unseen), never kept. hhExempt also covers the
        // household or the selected Sim on any houseboat (§172.2 gate 1).
        public static bool KeepGangway(bool switchOn, bool isGangway, bool hullBound, bool portWorld, bool hhExempt)
        {
            return switchOn && isGangway && !hullBound && portWorld && !hhExempt;
        }
        // docs/990 §3.6 / docs/370 §217.4 named-warp step 1 (kCloudedNamedWarpTargets): a warp object (Warp: the world holds a named link
        // of its kind) still holds its lot only when it can be a named target: its own name is set (EA's GetNamedWarpWell /
        // GetNamedDestination match a source's link against the name of every DiveWell / IUnderwaterCaveDestination, any lot, random
        // pick) [V decompiled 1.67 DiveWell.cs:1082-1101, UnderwaterCave.cs:1377-1396]. Any set name counts, not only names linked at
        // the mark: a link set later in build mode can only name an object that has a name. Sources without a name and closest-type
        // wells (lot-local) stop holding. hhExempt (the household's lot, or the household unknown): every warp object holds as before.
        public static bool WarpHolds(bool narrowOn, bool warp, bool named, bool hhExempt)
        {
            return warp && (!narrowOn || named || hhExempt);
        }
        // urns keep the de-sim lift too (an NPC home's family graves; a ghost spawned by a kept urn is a Sim on the lot: page-in)
        public static bool KeepDesim(string kinds)
        {
            if (string.IsNullOrEmpty(kinds)) return false;
            foreach (string k in kinds.Split('+')) if (k != "vehicle" && k != "urnstone") return false;
            return true;
        }
        // docs/370 §217.5 (a) / §217.6: the kinds a live keep re-cloud may keep (1 vehicle, 2 urnstone, 4 gangway; §215.3 weather stone);
        // any other kind on the row (role giver, role set) keeps the lot loaded as before
        public static bool RecloudKeepKinds(string kinds)
        {
            if (string.IsNullOrEmpty(kinds)) return false;
            foreach (string k in kinds.Split('+')) if (k != "vehicle" && k != "urnstone" && k != "gangway" && k != "weather stone") return false;
            return true;
        }
        // docs/370 §215.3: the StoneLot fact of a live re-cloud. Lifted only by a keep op (RkPlan passed RecloudKeepGate, native K3 on)
        // whose kept set holds the live stone (stoneKept) and whose kinds name it; any other re-cloud of the stone lot is refused (kWeatherStoneLot)
        public static int RecloudStoneFact(int stoneLot, bool stoneKept, string kinds)
        {
            return stoneKept ? StoneKeptLift(stoneLot, kinds) : stoneLot;
        }
        // a re-cloud may take a stone lot out only when each of its live stones (at least one) stays loaded in the kept set
        public static bool StonesKept(int live, int inKept) { return live > 0 && inKept == live; }
        // EA's stone spawn (CbStoneSpawn): a drawn lot that is born (out) is used only when its page-in brought it in
        public static bool StoneSpawnLotOk(bool born, bool pagedIn) { return !born || pagedIn; }
        // no spawn at this live-mode entry: a stone lot is pinned, no stone is bound and the pin lot is still out (its page-in failed)
        public static bool StoneSpawnHold(ulong pinLot, bool stoneBound, bool pinLotOut) { return pinLot != 0 && !stoneBound && pinLotOut; }
        // docs/370 §215.8: the StoneLot fact of a born page row in the live must-load scan (CbScan): a keep row whose live stone is calm
        // (idle, no household / selected / unknown-scope claim) stays out; a plain row or a busy / unread stone pages in as before
        public static int StoneRowFact(int stoneLot, bool keepsRow, bool calm)
        {
            return keepsRow && calm ? kNo : stoneLot;
        }
        // docs/370 §215.3: the once-per-load stone step feeds the stone lot to the keep re-cloud only when it is loaded (no page row)
        // and its keep plan keeps the stone with re-cloud kinds only (a busy / exempt stone gives no "weather stone" kind: lot whole)
        public static bool StoneRecloudWant(bool on, bool lotLoaded, string kinds)
        {
            return on && lotLoaded && StoneKeptLift(kYes, kinds) == kNo && RecloudKeepKinds(kinds);
        }
        // docs/370 §215.6: the stone step retries a refusal whose live fact clears by itself (a Sim near or on the lot, the camera,
        // an op or check in flight: "(retry)") after kStRcFirstUs, then every kStRcNextUs of unpaused game time, at most kStRcTries
        // tries per load. Everything else stays final (rabbit hole / busy stone give no feed at all; household home, property,
        // held, unknown scope, native refusals). Every retry runs the full gates again, so a retry never weakens the exemption.
        public const int kStRcTries = 8;
        public const long kStRcFirstUs = 30000000, kStRcNextUs = 60000000;
        static readonly int[] sStRcTransient = { kActive, kSimsOn, kHouseholdNear, kCameraNear, kSimRefers, kSelectedNear, kObjectsInUse, kOpenInteractions, kPendingRoutes };
        public static long StoneRecloudRetryUs(string answer, int tries)
        {
            if (answer == null || tries >= kStRcTries || answer.IndexOf("recloud refused") < 0) return -1;
            bool t = answer.Contains("(retry)") || answer.Contains(" in flight");
            foreach (int r in sStRcTransient) if (answer.Contains(": " + Name(r))) t = true;
            return !t ? -1 : tries <= 1 ? kStRcFirstUs : kStRcNextUs;
        }
        // may this lot re-cloud with its keep set now: switch + native gate, household known, not the household's lot (home,
        // property, held), no household / selected / unknown-scope Sim on it or living there, only kinds 1, 2, 4. Unknown counts as household.
        public static bool RecloudKeepGate(bool switchOn, bool nativeOk, bool hhKnown, bool hhLot, bool exemptSimOn, string kinds)
        {
            return switchOn && nativeOk && hhKnown && !hhLot && !exemptSimOn && RecloudKeepKinds(kinds);
        }
        // docs/370 §215.7: the household reference walk reached the lot only through objects the keep op keeps live (EA's household
        // map tag on the WeatherStone, docs/924 §1.3): the referenced objects never leave, so the reference does not hold the lot.
        // via = ids that put the lot on the walk (0 = not an object, e.g. a wish lot); kept = the op's keep set (null = not a keep op).
        public static bool HouseRefKeptOnly(List<ulong> via, Dictionary<ulong, bool> kept)
        {
            if (via == null || via.Count == 0 || kept == null) return false;
            foreach (ulong id in via) if (id == 0 || !kept.ContainsKey(id)) return false;
            return true;
        }
        // the drop list of a keep re-cloud: every vector id not kept (the kept objects stay live, never destroyed)
        public static List<ulong> RecloudKeepDrop(List<ulong> vector, Dictionary<ulong, bool> kept)
        {
            List<ulong> r = new List<ulong>();
            foreach (ulong id in vector) if (kept == null || !kept.ContainsKey(id)) r.Add(id);
            return r;
        }
        // OutWrite's same word: bit 0 same (ignored, every re-cloud is a page row), bit 1 keep row (native §217.6)
        public static int RecloudOutSame(bool same, bool keeps) { return (same ? 1 : 0) | (keeps ? 2 : 0); }
        // what the §187 second pass does with a keep lot: feed the live keep re-cloud (this session) or nothing; never a list row
        // (a persisted row is honoured at the next world-file load, where the household is unknown again)
        public const int kKeepNone = 0, kKeepFeed = 1, kKeepRow = 2;
        public static int SecondKeepAction(bool gateOk, int pass) { return gateOk && pass == 2 ? kKeepFeed : kKeepNone; }
        // docs/414 §3.1 / docs/370 §215 keep kind "weather stone" (kCloudedKeepWeatherStone): the world's stone stays loaded in place,
        // the rest of its lot clouds, so WeatherStone.sInstance stays bound and EA never spawns a second stone (docs/924 §1.5). Only a
        // calm stone (StoneCalm) on a lot that is not exempt; else the StoneLot fact keeps the lot whole as before.
        public static bool KeepStone(bool switchOn, bool isStone, bool calm, bool hhExempt)
        {
            return switchOn && isStone && calm && !hhExempt;
        }
        // calm = ReadyForSummoning or Resting with no fog emitters (they are other lot objects the stone destroys at Resting);
        // fogEmitters < 0 = unread: busy (fails closed)
        public static bool StoneCalm(bool readyOrResting, int fogEmitters)
        {
            return readyOrResting && fogEmitters == 0;
        }
        // the StoneLot fact after the keep plan: a row that keeps the stone lifts it (kNo); any other row leaves it
        public static int StoneKeptLift(int stoneLot, string kinds)
        {
            if (string.IsNullOrEmpty(kinds)) return stoneLot;
            foreach (string k in kinds.Split('+')) if (k == "weather stone") return kNo;
            return stoneLot;
        }
        // one line per keep row at the mark (docs/990 performance rule: the set is decided once, no per-frame work)
        public static string KeepKindLine(ulong lot, string kinds, int kept, int clouded)
        {
            return "keepkind: lot=0x" + lot.ToString("X16") + " kind=" + (string.IsNullOrEmpty(kinds) ? "-" : kinds) + " kept=" + kept + " clouded=" + clouded;
        }

        // proof line, one per clouded lot: how many objects (or 1 for a lot-level rule) each mark-time switch handled; null = none
        public const int kHitVacant = 0, kHitOwnables = 1, kHitKeepObj = 2, kHitVehicles = 3, kHitRoleSets = 4, kHitGangways = 5, kHitFutureReplays = 6,
            kHitNamedWarp = 7, kHitTombs = 8, kHitFestivals = 9, kHitDive = 10, kHitBeaches = 11, kHitTreasure = 12, kHitShell = 13, kHits = 14;
        static readonly string[] kHitWords = { "vacant", "ownables", "keepobj", "vehicles", "rolesets", "gangways", "futurereplays",
            "namedwarp", "tombs", "festivals", "divesites", "beaches", "treasure", "shell" };
        public static string RulesLine(ulong lot, int[] hits)   // longest form is under kDiagMax: one line
        {
            string s = "";
            for (int i = 0; i < kHits; i++) if (hits[i] > 0) s += " " + kHitWords[i] + "=" + hits[i];
            return s.Length == 0 ? null : "cloudedborn: rules lot=0x" + lot.ToString("X16") + s;
        }
        // the kept kind of a keep row's object to its switch; -1 = another switch's kind (urnstone, weather stone)
        public static int KeepHit(string kind)
        {
            switch (kind)
            {
                case "vehicle": return kHitVehicles;
                case "gangway": return kHitGangways;
                case "role set": return kHitRoleSets;
                case "rabbit hole": case "role giver": return kHitKeepObj;
                default: return -1;
            }
        }
        // a class that pins unless a mark-time switch lifts it: that switch's slot while it lifts, else -1
        public static int PinHit(string type)
        {
            switch (type)
            {
                case "Vehicle": case "BikeRack": case "Crib": return OwnablesLift ? kHitOwnables : -1;
                case "TubeElevator": case "HoloGraphicPlantObject": return FutureReplaysLift ? kHitFutureReplays : -1;
                case "SeasonalLotMarker": return SpecialLifted(type) ? kHitFestivals : -1;
                case "TombRoomMarker": case "KeystonePanel": case "TreasureSpawnPoint": return SpecialLifted(type) ? kHitTombs : -1;
                default: return -1;
            }
        }

        // docs/370 §41.5: the lot's content count. Kept script spawns (§17) are left out whether lot queries still see them or not:
        // keptOff = kept spawns alive on the lot that GetObjects no longer returns (gapbc SV: the settle move of a WeatherStone left
        // it in native's lot list only; the round trip then read 27/26). nLeft = the ledger's N rows still on the lot (NRowLeft).
        public static int CountNow(int native, int rand, int keptSeen, int keptOff, int nLeft)
        {
            return native - rand - keptSeen - keptOff - Math.Max(0, nLeft);
        }

        // docs/370 §43.6 G6: how often a daily alarm at hourOfDay fired in (t0, t1] (clock ticks, tph = ticks per hour; tick 0 is
        // a day start). EA's venue cleanup (LotManager.CleanUpLotsAndInventories) runs daily at 3:00; a born lot missed each one.
        // docs/clouded-mutations-seasons M3: the state of the last of two daily alarms (open fires "on", close fires "off"); wraps midnight
        public static bool InOpenHours(double hour, double open, double close)
        {
            if (open == close) return false;
            return open < close ? hour >= open && hour < close : hour >= open || hour < close;
        }

        // M18 late (docs/370 sec. 200): the lot-type helper paged a lot in, but its script objects (and late kept spawns) attach after it ran;
        // it is re-run on that lot while forbidden objects remain, at most kLotTypeLatePasses times. Unknown scope (not a known non-household lot) never re-runs.
        public const int kLotTypeLatePasses = 8;
        public static bool LotTypeRerun(bool knownNonHousehold, int forbidden, int passes) { return knownNonHousehold && forbidden > 0 && passes >= 0 && passes < kLotTypeLatePasses; }

        public static int DailyRunsBetween(long t0, long t1, long tph, double hourOfDay)
        {
            if (tph <= 0 || t1 <= t0) return 0;
            double h0 = (double)t0 / tph - hourOfDay, h1 = (double)t1 / tph - hourOfDay;
            return (int)(Math.Floor(h1 / 24.0) - Math.Floor(h0 / 24.0));
        }

        // docs/370 §161 (clouded season mutations): memory log of world events by clock tick (never saved). Index of the first entry
        // after t0 (strictly later), or ticks.Count when none; entries are appended in clock order.
        public static int FirstAfter(List<long> ticks, long t0)
        {
            int i = 0;
            while (i < ticks.Count && ticks[i] <= t0) i++;
            return i;
        }

        // M2: vanilla's 3:00 cleanup kicks a festival marker when the season changed since its last swap. A page-in missed that kick
        // when a season change after t0 was followed by a 3:00 before now. lastChange = tick of the last logged season change (or -1).
        public static bool KickMissed(long t0, long lastChange, long now, long tph)
        {
            if (lastChange < 0 || lastChange <= t0) return false;
            return DailyRunsBetween(lastChange, now, tph, 3.0) > 0;
        }

        // §54: one alarm of a paged-in object as the catch-up sees it. Key = EA's handle; LeftH = real time left now; PeriodH > 0 =
        // repeating; Allowed = its callback is on the catch-up list (others are left as EA set them at the page-in).
        public delegate List<CatchUpAlarm> CatchUpSnapshot();   // no Func<> in the game's .NET 2.0 profile
        public delegate void CatchUpFire(CatchUpAlarm a);
        public sealed class CatchUpAlarm
        {
            public object Key; public double LeftH, PeriodH; public bool Allowed; public string Name;
            public int Steps;   // docs/403: with Once, fire up to Steps times in a row at the first due moment (closed form), not once
            public bool Producer;   // docs/403 §1b: Steps counts produced batches (ProducerCount, undamped), not a damped negative accumulator
            public bool Once;   // docs/376 GC-9: a parked lot-local alarm, fired at most once over dt (random-equal), then moved to vanilla's phase
            public double Off, Next;   // set by CatchUpRun: virtual time it was set at, virtual time of its next fire (0 = born, dt = now)
            public double WindowH;   // docs/370 §54.7: > 0 = replay only the last WindowH of dt (CatchUpWindowH); 0 = all of dt
            public object Owner; public string NegGroup; public int NegCap;   // §54.7 negative damping: at most NegCap fires per owner and group
            public double SpanH;   // docs/404 rank 3 / §54.9: > 0 = a once-fired daily alarm is dropped when its last missed fire is older than SpanH (OnceStale)
            public bool AtOff;   // docs/418 §4.1: already due at its virtual set time (a save-load deferred alarm due at or before the save): fires at Off, not a period later
        }

        // docs/370 §54.7 plausible catch-up: callbacks whose end state after dt is reached (or forgotten) within a bounded window,
        // so only the last window of dt is replayed. dt shorter than the window = the full replay (exact for short outages).
        //   spawner: at capacity it only prunes (3 h) and respawns, the set after 24 h is the stationary one [inferred, I-776-1]
        //   plant: auto-grow p = 0.5 a stage a day, Planted -> Harvest in ~8 days, then the fruit cycle repeats (240 h) [inferred, I-776-2]
        //   honey: 5 h per jar, storage limit 5, so 30 h fills it; later fires return at the limit [verified BeekeepingBox.ProduceHoney]
        //   nectar: GenerateDailyBottles empties and refills the rack, only the last fire survives [verified]
        public static double CatchUpWindowH(string key)
        {
            switch (key)
            {
                case "ObjectSpawner.TriggerSpawn": case "ObjectSpawner.DeleteOldestUntakenObject": return 24;
                case "Plant.EvaluatePlantGrowth": return 240;
                case "BeekeepingBox.ProduceHoney": return 30;
                case "NectarRack.GenerateDailyBottles": return 24;
                default: return 0;
            }
        }

        // docs/370 §54.7 fishing spot net state: the three daily alarms (activate, deactivate, deplete) only set flags, so the state at
        // page-in is the last activate vs the last deactivate, and a deplete after the last activate. left < 0 = alarm absent; left =
        // real hours to its next fire (a daily alarm, as CatchUpFirst). Returns kFn* bits; the caller calls deactivate or activate,
        // then deplete (ActivateSpot clears the deplete flag). Tie activate = deactivate: deactivate wins [inferred, I-776-3].
        // docs/370 §54.7 negative damping: decay steps an object may take in one catch-up (group, cap per object). Spoil: 2 of EA's
        // 8 h steps (fresh food ends mid-range, never Horrifying from catch-up alone); trash, shreds: one ageing step. 0 = no cap.
        public static int CatchUpNegCap(string key, out string group)
        {
            group = null;
            switch (key)
            {
                case "PreparedFood.ForceSpoil": case "PreparedFood.FoodSpoilageAlarmHandler": group = "spoil"; return 2;
                case "TrashPile.AlarmCallbackFreshToOld": case "TrashPile.AlarmCallbackOldToAncient": group = "trash"; return 1;
                case "HarvestableShreds.AlarmCallbackDecay": group = "shreds"; return 1;
                default: return 0;
            }
        }

        // docs/370 §54.8 season jump: a plant growth day replays with the season of the replayed day, not today's. EA season ids
        // (Sims3.SimIFace.Enums.Season): Summer 1, Fall 2, Winter 4, Spring 8. Plant dormancy is frost > 0.5 [verified Plant.UpdateSeasonalState];
        // frost follows the season, so a replayed day is dormant when its season is Winter [inferred, I-660-77].
        public const int kSeasonSummer = 1, kSeasonFall = 2, kSeasonWinter = 4, kSeasonSpring = 8;
        public static int SeasonBefore(int season)
        {
            switch (season) { case kSeasonSummer: return kSeasonSpring; case kSeasonFall: return kSeasonSummer; case kSeasonWinter: return kSeasonFall; default: return kSeasonWinter; }
        }
        public static bool IsSeason(int s) { return s == kSeasonSummer || s == kSeasonFall || s == kSeasonWinter || s == kSeasonSpring; }
        // the season at a tick, from the memory log of season transitions (times ascending, ids = the season that began, prevs = the
        // season it ended, SeasonTransitionEvent.PreviousSeason) kept since logStart; cur = today's season (live). Before the log
        // starts the season is unknown: today's (collapse, never a guess). docs/370 §54.8 + season settings live (docs/408):
        // the player can disable seasons and change lengths in Options mid-game, so EA's order skips disabled seasons
        // (ProgressManager.GetNextEnabledSeason [verified]) and the season before the first entry is the logged one; the natural
        // order (SeasonBefore) only when no prevs were logged. A logged season that is now disabled stays: those days were that
        // season on a loaded lot too. A record that is no season id maps to today's (never throws).
        public static int SeasonAt(IList<long> times, IList<int> seasons, IList<int> prevs, long logStart, long tick, int cur)
        {
            if (times == null || seasons == null || tick < logStart) return cur;
            int n = Math.Min(times.Count, seasons.Count);
            if (n == 0) return cur;
            int s;
            if (tick < times[0]) s = prevs != null && prevs.Count > 0 ? prevs[0] : SeasonBefore(seasons[0]);
            else
            {
                int k = 0;
                for (int i = 0; i < n; i++) if (times[i] <= tick) k = i;
                s = seasons[k];
            }
            return IsSeason(s) ? s : cur;
        }
        // what one replayed plant growth day does: kSjCall = EA's EvaluatePlantGrowth as today, kSjSkip = no growth (a dormant day),
        // kSjGrow = the growth step alone (AutoGrow) with the seasonal flags cleared, because today's frost would stop the callback (only when today is dormant).
        // A greenhouse or indoor plant is sheltered: no dormancy in any season [verified], so its days always call. Without the
        // auto-grow step (a lot that is not auto-grow) or the season log the day calls as before.
        public const int kSjCall = 0, kSjSkip = 1, kSjGrow = 2;
        public static int SeasonJumpAction(bool sheltered, bool seasonKnown, bool thenWinter, bool nowDormant, bool canGrow)
        {
            if (sheltered || !seasonKnown) return kSjCall;
            if (thenWinter) return kSjSkip;
            return nowDormant && canGrow ? kSjGrow : kSjCall;   // today not dormant: the callback itself flips the flags and grows
        }

        public const int kFnActivate = 1, kFnDeactivate = 2, kFnDeplete = 4;
        public static double DailyLastFire(double leftH, double dtH)
        {
            if (leftH < 0 || dtH <= 0) return -1;
            double x = dtH + leftH - 24;
            while (x > dtH) x -= 24;
            return x > 0 ? x : -1;
        }
        public static int FishNet(double actLeft, double deactLeft, double depLeft, double dtH)
        {
            double a = DailyLastFire(actLeft, dtH), d = DailyLastFire(deactLeft, dtH), p = DailyLastFire(depLeft, dtH);
            int r = 0;
            if (a > d) r |= kFnActivate;
            else if (d > 0) r |= kFnDeactivate;
            if (p > 0 && p > a) r |= kFnDeplete;
            return r;
        }

        // §54: virtual first fire of an alarm set at virtual time off whose real time left is leftH, now = virtual dt. A repeating
        // alarm whose period is whole days keeps its hour of day (AddAlarmDay: phase from the clock, not from when it was set) [verified
        // AlarmManager.AddAlarmDay = AddAlarmRepeating(hours to the hour, 1 day) or weekly timers]; any other alarm runs from when it
        // was set (AddAlarm / AddAlarmRepeating count from the call).
        public static double CatchUpFirst(double leftH, double periodH, double off, double dtH) { return CatchUpFirst(leftH, periodH, off, dtH, false); }
        // atOff (docs/418 §4.1): the alarm existed before off and was due at off (Simulate fires due <= now), so a phase landing
        // exactly on off is a fire at off; else it was set at off (AddAlarmDay counts the next hour) and that phase is a period later.
        public static double CatchUpFirst(double leftH, double periodH, double off, double dtH, bool atOff)
        {
            if (periodH > 0 && periodH % 24.0 == 0)
            {
                double f = (leftH + dtH - off) % periodH;   // its real next fire is virtual dtH + leftH
                if (f < 0 || (f == 0 && !atOff)) f += periodH;
                return off + f;
            }
            return off + leftH;
        }

        // docs/418 §4.1 (cloudedsaveload): a save-load deferred lot's object alarms come from the save (absolute times; vH = saved
        // fire - save clock T0, hours) and are parked while the lot is held. At page-in each goes back to the real time left (from
        // now, dtH after T0) that puts its CatchUpFirst (off 0) fire at vH: a whole-day alarm keeps its saved hour (saved time plus
        // whole periods, at or after now), any other counts vH from now. Never < 0: no restored alarm is overdue, so EA's one late
        // fire (AlarmManager.Simulate) never adds a step to the replay. Due at or before the save (vH <= 0) = due at T0, as EA's first
        // simulate: the replay fires it at virtual 0 (a non-day alarm: Next = 0 <= dt; a whole-day one: CatchUpAlarm.AtOff).
        public static double CslAlarmLeftH(double vH, double periodH, double dtH)
        {
            if (vH < 0) vH = 0;
            if (periodH > 0 && periodH % 24.0 == 0)
            {
                double left = vH - dtH;
                if (left < 0) left += Math.Ceiling(-left / periodH) * periodH;
                return left;
            }
            return vH;
        }

        // docs/418 §4.1: a whole-day alarm due at or before the save clock: the replay fires it at virtual 0 (CatchUpAlarm.AtOff), as
        // EA's first Simulate after the load would. Due a whole period after it is not: its fire at the save moment was already made.
        public static bool CslDueAtT0(double vH, double periodH)
        {
            return periodH > 0 && periodH % 24.0 == 0 && vH <= 0;   // a non-day alarm's Next = vH: 0 already fires (Next <= dt)
        }

        // docs/418 §4.1: the catch-up / day-replay T0 of a page-in. A save-load deferred lot holds the save's state: its save clock.
        // Else a born lot of this session's mark or new game (bornT0), else a save manifest's born lot (world-file state since day 0, 3:00).
        public static long CatchUpT0(long cslT0, long bornT0, long tph) { return cslT0 >= 0 ? cslT0 : bornT0 >= 0 ? bornT0 : 3 * tph; }

        // docs/404 rank 3 (docs/370 §54.9): a missed daily alarm whose effect has an active span (ghost rising 5 h, fireworks show 1 h)
        // fires at page-in only when its last missed fire is at most spanH old; older = skipped, the next fire is vanilla's. next = the
        // first virtual fire (0..dtH), period = its period in hours (> 0, whole days), dtH = hours out. spanH <= 0 = no span known.
        public static bool OnceStale(double next, double periodH, double dtH, double spanH)
        {
            if (spanH <= 0 || periodH <= 0 || next > dtH) return false;
            double last = next + Math.Floor((dtH - next) / periodH) * periodH;
            return dtH - last > spanH;
        }
        public static int StaleSkips;   // test / log counter: once-fires dropped as stale
        // callback key (ApKey) -> active span in hours; 0 = none known (Urnstone ghost stays kGhostSpawnDuration = 5 h [V, Urnstone.cs], City Hall show kFireworkShowDuration = 60 min [V, CityHall.cs])
        public static double OnceSpanH(string key)
        {
            switch (key)
            {
                case "Urnstone.AlarmCallbackSpawnGhost": return 5;
                case "ScheduleFireworkShow.SetOffFireworks": return 1;
                default: return 0;
            }
        }

        // §54: replays the allowed alarms of one object in virtual time (0 = the moment the lot was born, dtH = now) in fire order,
        // the way AlarmManager.Simulate would have fired them: snapshot() lists the object's alarms as they are now, fire(a) runs
        // EA's callback (one-shot: removed first, as Simulate does). Alarms a callback adds count from the virtual moment they were
        // added; alarms a callback removes drop out. Returns the fires (at most cap); shifts gets each surviving allowed alarm's
        // real change (hours, + = later) so its next fire is where vanilla has it. Not-allowed alarms are never fired or moved.
        public static int CatchUpRun(CatchUpSnapshot snapshot, CatchUpFire fire, double dtH, int cap,
            Dictionary<object, double> shifts, out bool capped)
        {
            CatchUpState s = new CatchUpState(dtH, cap);
            CatchUpBegin(s, snapshot);
            CatchUpStep(s, snapshot, fire, null, 0);
            CatchUpShifts(s, shifts);
            capped = s.Capped;
            return s.Fires;
        }

        // docs/370 §54.10 catch-up cost: the run as a resumable state (CatchUpRun = Begin, one unbounded Step, Shifts). A Step fires
        // at least one alarm, then asks more() before each further fire; false = the slice ends with every alarm still to fire in
        // Known (the caller parks those due soon, CatchUpParkKeys). eH = real hours since Begin (0 inside its frame): an alarm a
        // callback adds in a later slice was set at the real clock, so a non-day alarm's time left is read back to its length.
        public delegate bool CatchUpMore();
        public sealed class CatchUpState
        {
            public readonly double DtH; public readonly int Cap;
            public readonly Dictionary<object, CatchUpAlarm> Known = new Dictionary<object, CatchUpAlarm>();
            public readonly Dictionary<object, bool> Damped = new Dictionary<object, bool>();   // §54.7: over its negative cap, left as EA set it
            public readonly Dictionary<object, Dictionary<string, int>> Neg = new Dictionary<object, Dictionary<string, int>>();
            public int Fires, Slices; public bool Capped, Done;
            public CatchUpState(double dtH, int cap) { DtH = dtH; Cap = cap; }
        }

        public static void CatchUpBegin(CatchUpState s, CatchUpSnapshot snapshot)
        {
            double dtH = s.DtH;
            Dictionary<object, CatchUpAlarm> known = s.Known;
            foreach (CatchUpAlarm a in snapshot())
                if (a.Allowed) { a.Off = a.WindowH > 0 && a.WindowH < dtH ? dtH - a.WindowH : 0; a.Next = CatchUpFirst(a.LeftH, a.PeriodH, a.Off, dtH, a.AtOff && a.Off == 0); known[a.Key] = a; }
        }

        // true = done (nothing left due, or the cap); false = the budget ended the slice, call again
        public static bool CatchUpStep(CatchUpState s, CatchUpSnapshot snapshot, CatchUpFire fire, CatchUpMore more, double eH)
        {
            if (s.Done) return true;
            double dtH = s.DtH; int cap = s.Cap;
            Dictionary<object, CatchUpAlarm> known = s.Known;
            Dictionary<object, bool> damped = s.Damped;
            Dictionary<object, Dictionary<string, int>> neg = s.Neg;
            int fires = s.Fires, slice = 0;
            bool capped = false;
            s.Slices++;
            while (true)
            {
                CatchUpAlarm due = null;
                foreach (CatchUpAlarm a in known.Values) if (a.Next <= dtH && (due == null || a.Next < due.Next)) due = a;
                if (due == null) break;
                if (slice > 0 && more != null && !more()) { s.Fires = fires; return false; }   // §54.10: budget over, resume later
                if (fires >= cap) { capped = true; break; }
                if (due.NegCap > 0 && due.Owner != null && due.NegGroup != null)
                {
                    Dictionary<string, int> m;
                    if (!neg.TryGetValue(due.Owner, out m)) neg[due.Owner] = m = new Dictionary<string, int>();
                    int c; m.TryGetValue(due.NegGroup, out c);
                    if (c >= due.NegCap) { known.Remove(due.Key); damped[due.Key] = true; continue; }
                    m[due.NegGroup] = c + 1;
                }
                if (due.Once && OnceStale(due.Next, due.PeriodH, dtH, due.SpanH))
                {
                    StaleSkips++;   // docs/404 rank 3: the active span is over; wait for vanilla's next fire (phase as GC-9 keeps it)
                    due.Next += due.PeriodH;
                    while (due.Next <= dtH) due.Next += due.PeriodH;
                    continue;
                }
                double tau = due.Next;
                fire(due);
                slice++;
                if (due.Once && due.Steps > 1 && due.PeriodH > 0)
                    for (int s2 = (due.Producer ? ProducerCount(dtH - due.Next + due.PeriodH, due.PeriodH, due.Steps) : EndFires(due.Next, due.PeriodH, dtH, due.Steps)) - 1; s2 > 0 && fires < cap; s2--) { fire(due); fires++; }
                if (due.PeriodH > 0) { due.Next += due.PeriodH; if (due.Once) while (due.Next <= dtH) due.Next += due.PeriodH; }   // GC-9: once, then vanilla's phase
                else known.Remove(due.Key);
                fires++;
                Dictionary<object, bool> seen = new Dictionary<object, bool>();
                foreach (CatchUpAlarm a in snapshot())
                {
                    if (!a.Allowed) continue;
                    seen[a.Key] = true;
                    CatchUpAlarm k;
                    if (known.TryGetValue(a.Key, out k)) { k.LeftH = a.LeftH; continue; }
                    if (a.Key.Equals(due.Key)) continue;   // the one-shot just fired, if the snapshot still lists it
                    if (damped.ContainsKey(a.Key)) continue;
                    if (a.Once) continue;   // GC-9: an alarm a once-fire set stays as EA set it (counts from now): one fire per parked alarm
                    a.Off = tau; a.Next = CatchUpFirst(CatchUpLeftAt(a.LeftH, a.PeriodH, eH), a.PeriodH, tau, dtH); known[a.Key] = a;
                }
                List<object> gone = new List<object>();
                foreach (object key in known.Keys) if (!seen.ContainsKey(key)) gone.Add(key);
                foreach (object key in gone) known.Remove(key);
            }
            s.Fires = fires; s.Capped = capped; s.Done = true;
            return true;
        }

        // §54.10: an alarm's time left as read at a resumed slice is from the run's start clock (anchored), so the alarm a callback
        // just added at the real clock (eH after the start) has eH more than its length. A whole-day alarm keeps its hour of day
        // (CatchUpFirst reads the phase from the anchored time); any other counts from when it was set: its length.
        public static double CatchUpLeftAt(double leftH, double periodH, double eH)
        {
            if (eH <= 0 || (periodH > 0 && periodH % 24.0 == 0)) return leftH;
            return Math.Max(0, leftH - eH);
        }

        public static void CatchUpShifts(CatchUpState s, Dictionary<object, double> shifts)
        {
            double dtH = s.DtH;
            if (shifts != null)
                foreach (CatchUpAlarm a in s.Known.Values)
                {
                    double want = a.Next - dtH;   // > 0 unless capped
                    if (want > 0 && Math.Abs(want - a.LeftH) > 1e-6) shifts[a.Key] = want - a.LeftH;
                }
        }

        // §54.10 parking: between slices the lot's own AlarmManager keeps simulating, so an alarm still in the replay whose real fire
        // comes within kParkWithinH is pushed kParkH later (UpdateAlarmTime) and back at the next slice: no live fire doubles a
        // virtual one. A run whose real clock moved kDrainAfterH since Begin finishes in that slice (parked time stays bounded).
        public const double kParkWithinH = 1, kParkH = 2, kDrainAfterH = 0.5;
        public static List<object> CatchUpParkKeys(CatchUpState s, double eH)
        {
            List<object> r = new List<object>();
            foreach (CatchUpAlarm a in s.Known.Values) if (a.LeftH - eH < kParkWithinH) r.Add(a.Key);
            return r;
        }
        public static bool CatchUpMustDrain(double eH) { return eH >= kDrainAfterH; }

        // §54.10 timer-list cache: one lot's AlarmManager timers as the catch-up read them, keyed by handle with the Timer object as
        // identity (EA replaces the Timer on UpdateAlarmTime / SetNewAlarmTime and removes the entry on RemoveAlarm, so a changed
        // or new identity is read again and a key not seen in a pass is evicted: the cache never holds more than the live list).
        // Off = every TryGet misses (the old per-fire full read). One cache per run, dropped with it.
        public sealed class CatchUpCache
        {
            sealed class Entry { public object Id; public object V; public int Pass; }
            readonly Dictionary<object, Entry> map = new Dictionary<object, Entry>();
            int pass;
            public readonly bool On;
            public int Hits, Reads, Evicts, Peak, Live;
            public CatchUpCache(bool on) { On = on; }
            public void BeginPass() { pass++; Live = 0; }
            // true = v is what the last read of this timer gave; false = read it again (then Put)
            public bool TryGet(object key, object ident, out object v)
            {
                Live++;
                Entry e;
                if (map.TryGetValue(key, out e) && ReferenceEquals(e.Id, ident)) { e.Pass = pass; Hits++; v = e.V; return true; }
                Reads++; v = null;
                return false;
            }
            public void Put(object key, object ident, object v)
            {
                if (!On) return;
                Entry e;
                if (!map.TryGetValue(key, out e)) map[key] = e = new Entry();
                e.Id = ident; e.V = v; e.Pass = pass;
            }
            // evicts every key not seen in this pass; evicted (may be null) gets their keys
            public int EndPass(List<object> evicted)
            {
                List<object> drop = new List<object>();
                foreach (KeyValuePair<object, Entry> kv in map) if (kv.Value.Pass != pass) drop.Add(kv.Key);
                foreach (object k in drop) { map.Remove(k); if (evicted != null) evicted.Add(k); }
                Evicts += drop.Count;
                if (map.Count > Peak) Peak = map.Count;
                return drop.Count;
            }
            public int Count { get { return map.Count; } }
            public int Leak { get { return Math.Max(0, map.Count - Live); } }   // > 0 = an entry outlived its timer (logged cache-leak=)
        }


        // docs/370 §54.6 (uncloud catch-up 1210): §54.4's open lot-local alarms, each item behind its own switch. On = full replay
        // (every virtual fire, like §54.2's list); off = the GC-9 once-fire as before. Row: item, then EA declaring type . callback.
        public static readonly string[][] kCatchUpItems = {
            new string[] { "fishingspot", "FishingSpot.ActivateSpawner", "FishingSpot.DeactivateSpawner", "FishingSpotData.DepleteSpot" },
        };
        // docs/403 (Rodney policy 12-10: a realistic end state, set once, no per-fire replay; negative accumulators damped): row = item, steps,
        // callbacks. Steps = the hard cap on calls at the single page-in moment; EndFires = elapsed periods x kEndDamp, clamped to it. Hay
        // depletion and sculpture melt are binary (depleted / melted heap, no partial state): skipped, never fired by catch-up.
        public static readonly object[][] kEndStateItems = {
            new object[] { "fishtankdirt", 4, "FishTank.OnIncreaseDirtiness" },
            // docs/403 §4.8 G2 decay (switch kCloudedGenericDecay, default off; GenericFamily 'D'), damped, below EA's end [verified bodies]:
            // terrarium: DirtyIncFishtank per period, as the fish tank (minor pet deaths run only on the active household's lot)
            new object[] { "terrariumdirt", 4, "MinorPetTerrarium.OnIncreaseDirtiness" },
            // one-shots (a one-shot fires once whatever the steps): chocolate spoiled (dirty + material), ice cream maker dirt step
            // (re-arms itself; reads the first lot actor's traits only), vomit stink VFX, crystal plant charge step (clamped at 0)
            new object[] { "chocolatespoil", 1, "ChocolateFountain.OnSpoiled" },
            new object[] { "icecreamspoil", 1, "IceCreamMaker.IncSpoiledCallback" },
            new object[] { "vomitstink", 1, "VomitPile.BecomeExtraDisgustingAlarmCallback" },
            new object[] { "crystalcharge", 1, "CrystalPlant.ReduceChargeCallback" },
            // docs/403 §4.8 G3 processes (switch kCloudedGenericProcesses, default off; GenericFamily 'T'): finish-once, a one-shot fires once
            // when its finish was due [verified bodies: object state, VFX and sound only]: clothes on the line dry, dishwasher done,
            // dirty clothes pile one age step (normal -> old -> ancient -> putrid, never removed), coop chicks gone after 48 h
            new object[] { "clothesline", 1, "Clothesline.ClothesAreDryCallback" },
            new object[] { "dishwasher", 1, "Dishwasher.DishwasherFinishedCallback" },
            new object[] { "clothespile", 1, "ClothingPileDry.OnAgeUp" },
            new object[] { "coopchicks", 1, "ChickenCoopClassic.RemoveChicks" },
        };
        // docs/403 §1b producers (first instance of the generic per-family catch-up, docs/generic-catchup-1210): row = item, storage cap,
        // callbacks. Batches made while away = ProducerCount (undamped), at most the cap, fired once each through EA's callback at the first
        // due moment. Coop: AddEggs (05:00 daily, 17:00 too when fed) sets mHasEggs, then counts uncollected batches; the 6th uncollected one
        // hatches chicks (kEggsSkippedCollectionsToGenerateChicks = 5, Steam 1.67 Sims3StoreObjects [verified]), so cap 5 never hatches
        // chicks from catch-up alone on a coop that had no eggs.
        public static readonly object[][] kProducerItems = {
            new object[] { "coopeggs", 5, "ChickenCoopClassic.AddEggs" },
            // docs/403 §4.8 G1 (switch kCloudedGenericProducers, default off; GenericFamily 'R'), caps read from EA's bodies [verified]:
            // junk pile: daily 33% roll to refill an empty pile, a full pile ignores later rolls; 4 rolls ~ 80% full after 4+ days away
            new object[] { "junkpile", 4, "JunkPile.RollForFillUp" },
            // PvZ sunflower: a sun every 5 h, each sun destroys itself after 19 h, so at most 3 (4 with a pea shooter) lie around
            new object[] { "sunflower", 3, "PvZSunFlower.SpawnSun" },
            // tiberium: one-shot small -> large growth (destroys the small crystal, places the large one); a one-shot fires once
            new object[] { "tiberium", 1, "Tiberium.TryGrowth" },
        };
        // docs/403 §4.8: the generic family of a catch-up item row ('R' producer, 'D' decay, 'T' process), 0 = not a generic row
        // (fish tank dirt, coop eggs and fishing spots keep their own switches). Each family has its own switch (CxItemOn).
        public static char GenericFamily(string item)
        {
            switch (item)
            {
                case "junkpile": case "sunflower": case "tiberium": return 'R';
                case "terrariumdirt": case "chocolatespoil": case "icecreamspoil": case "vomitstink": case "crystalcharge": return 'D';
                case "clothesline": case "dishwasher": case "clothespile": case "coopchicks": return 'T';
                default: return '\0';
            }
        }
        // plausible, not exact: whole intervals elapsed, at most the storage cap; nothing for a non-positive interval or cap
        public static int ProducerCount(double elapsedH, double intervalH, int cap)
        {
            if (cap <= 0 || intervalH <= 0 || elapsedH < intervalH) return 0;
            double n = Math.Floor(elapsedH / intervalH);
            return n > cap ? cap : (int)n;
        }
        public static bool IsProducer(string key)
        {
            if (key == null) return false;
            foreach (object[] row in kProducerItems)
                for (int i = 2; i < row.Length; i++) if ((string)row[i] == key) return true;
            return false;
        }
        // the item a "Type.Method" callback key belongs to, or null
        public static string CatchUpItem(string key)
        {
            if (key == null) return null;
            foreach (string[] row in kCatchUpItems)
                for (int i = 1; i < row.Length; i++) if (row[i] == key) return row[0];
            foreach (object[] row in kEndStateItems)
                for (int i = 2; i < row.Length; i++) if ((string)row[i] == key) return (string)row[0];
            foreach (object[] row in kProducerItems) for (int i = 2; i < row.Length; i++) if ((string)row[i] == key) return (string)row[0];
            return null;
        }
        // 0 = not an end-state item; else the most calls at the page-in moment
        public static int EndSteps(string key)
        {
            if (key == null) return 0;
            foreach (object[] row in kEndStateItems)
                for (int i = 2; i < row.Length; i++) if ((string)row[i] == key) return (int)row[1];
            foreach (object[] row in kProducerItems) for (int i = 2; i < row.Length; i++) if ((string)row[i] == key) return (int)row[1];
            return 0;
        }
        public const double kEndDamp = 0.5;   // a negative accumulator advances by half the elapsed periods, never past steps
        // fires of one end-state alarm at the page-in moment: due periods x damping, at most steps
        public static int EndFires(double nextH, double periodH, double dtH, int steps)
        {
            if (steps <= 0 || nextH > dtH) return 0;
            if (periodH <= 0) return 1;
            double n = Math.Floor(((dtH - nextH) / periodH + 1) * kEndDamp);
            return n > steps ? steps : (int)n;
        }

        // docs/370 §59: Sims on the lot sit in the lot vector (script sees them there) but are no lot content; an unreadable count stays -1
        public static int NativeLessSims(int native, int sims)
        {
            return native < 0 ? native : Math.Max(0, native - sims);
        }

        // docs/370 §58: a first-try -7 that is only a lag (script's view of the lot behind its native list, or EnsureLotObjects'
        // placeholders destroyed and not yet off the native list) is tried again on a later frame without counting a failure, up
        // to kSettleMaxTries; then the counted failure, backoff and forced retry run as before (the ceiling). rc1i / rerun19: all 14
        // vacant lots refused at Play, each loaded on the retry 5 s later.
        // kLagHousehold (l3 1208n, BP Floodgate Apartments 0xF5900033BA9E8A30 every BP load): a born lot with a household while the
        // active household is not known yet (world load: EA's MoveOut at load pages in first) waits for play flow / live, where
        // CbClearEnsure decides; up to kSettleHouseholdMaxTries uncounted tries, then the counted path (ceiling) as before.
        public const int kLagNone = 0, kLagView = 1, kLagDestroy = 2, kLagHousehold = 3, kSettleMaxTries = 60, kSettleHouseholdMaxTries = 600;
        public static bool SettleWait(int tries, int lag)
        {
            if (tries < 0) return false;
            if (lag == kLagHousehold) return tries < kSettleHouseholdMaxTries;
            return (lag == kLagView || lag == kLagDestroy) && tries < kSettleMaxTries;
        }
        public static string LagName(int lag) { return lag == kLagView ? "view" : lag == kLagDestroy ? "destroy" : lag == kLagHousehold ? "household" : "none"; }

        // docs/1000 §4 twin rule (docs/370 §219.2; replaces §17 SpawnTwins by class count and §192 ReplayTwins by class + spot): a
        // kept spawn (ledger S row) is a twin only when a lot object that is no S row has the same resource key, the same level and
        // the same spot (SameSpot, 0.05). Each lot object pairs once, in S order. A same-class object of the layer elsewhere (the
        // China roundtrip coin pile) is no twin. pair[i] = the lot id S row i paired with, 0 none. Positions x, y, z; a null
        // position never pairs.
        public static bool SameSpot(float[] a, float[] b)
        {
            return a != null && b != null && Math.Abs(a[0] - b[0]) <= 0.05f && Math.Abs(a[1] - b[1]) <= 0.05f && Math.Abs(a[2] - b[2]) <= 0.05f;
        }
        public static int SpotTwins(ulong[] sIds, string[] sKey, int[] sLv, float[][] sPos, ulong[] lIds, string[] lKey, int[] lLv, float[][] lPos, ulong[] pair)
        {
            Dictionary<ulong, bool> s = new Dictionary<ulong, bool>(), used = new Dictionary<ulong, bool>();
            foreach (ulong k in sIds) s[k] = true;
            int twins = 0;
            for (int i = 0; i < sIds.Length; i++)
            {
                pair[i] = 0;
                for (int j = 0; j < lIds.Length; j++)
                {
                    if (s.ContainsKey(lIds[j]) || used.ContainsKey(lIds[j]) || lKey[j] != sKey[i] || lLv[j] != sLv[i] || !SameSpot(sPos[i], lPos[j])) continue;
                    used[lIds[j]] = true; pair[i] = lIds[j]; twins++; break;
                }
            }
            return twins;
        }

        // docs/370 §220.4: EA's MovieSet.UpdateVisualState destroys the piece in its containment slot and makes a new random theme piece
        // (a kept spawn, §17), so the marked piece reads missing. A marked MovieSetPiece (m*) that is gone and not on the lot now pairs with
        // one kept MovieSetPiece (k*) sitting in that slot of the same MovieSet (mPar == kPar). Returns per mark row the kept row or -1.
        // Only this EA-replaced class: any other missing object, or a piece with no replacement in its own set, still counts (differs).
        public const string kMovieSetPiece = "Sims3.Gameplay.Objects.Decorations.Mimics.MovieSetPiece";
        public const uint kMovieSetSlot = 0xA820F8A6;   // EA's Slots.GetContainedObject(ObjectId, 2820733094u) in UpdateVisualState
        public static int[] MovieSetPair(ulong[] mIds, ulong[] mPar, bool[] mGone, Dictionary<ulong, bool> now, ulong[] kIds, string[] kCls, ulong[] kPar, bool[] kSlotted)
        {
            int[] r = new int[mIds.Length];
            bool[] used = new bool[kIds.Length];
            for (int i = 0; i < mIds.Length; i++)
            {
                r[i] = -1;
                if (mPar[i] == 0 || !mGone[i] || now.ContainsKey(mIds[i])) continue;
                for (int j = 0; j < kIds.Length; j++)
                {
                    if (used[j] || kCls[j] != kMovieSetPiece || kPar[j] != mPar[i] || !kSlotted[j] || now.ContainsKey(kIds[j])) continue;
                    used[j] = true; r[i] = j; break;
                }
            }
            return r;
        }
        // §220.5b: a set piece that still names the set's slot while the slot holds nothing is put back; an occupied slot is never touched
        public static bool MovieSetReslot(string cls, uint own, ulong has) { return cls == kMovieSetPiece && own == kMovieSetSlot && has == 0; }
        public static string MovieSetPairLine(ulong lot, ulong mark, ulong kept, ulong par) { return "cloudedborn: movieset-paired lot=0x" + lot.ToString("X16") + " mark=0x" + mark.ToString("X16") + " kept=0x" + kept.ToString("X16") + " set=0x" + par.ToString("X16"); }

        // ---- docs/370 §41: CloudedHooks, the lot-object classifier keyed on hooks (interfaces, world-start initializers,
        // overrides), not class names, so EP, store and CC types get the rule of the hook they carry (§36.0 table H1-H9).
        // Fails closed: a world-start initializer type with no known rule, or a type from an assembly outside the catalogue
        // (CC) that declares any hook (OnStartup/OnLoad/OnCreation/OnLoadFixup override, world-start static, static
        // constructor = possible world-event subscription), pins its lot.
        public const int kRuleWF = 0, kRuleRec = 1, kRuleRp = 2, kRuleEnsure = 3, kRulePin = 4, kRuleEng = 5, kRuleWhole = 6;
        static readonly string[] sRuleNames = { "WF", "REC", "RP", "ENSURE", "PIN", "ENG", "WHOLE" };
        public static string RuleName(int r) { return r >= 0 && r < sRuleNames.Length ? sRuleNames[r] : "rule " + r; }

        // one class of an object's type chain (most derived first, GameObject and above left out)
        public sealed class HookLevel
        {
            public string Name; public bool Known;   // Known: the class's assembly is one of EA's catalogued gameplay assemblies
            public int Statics, Instance; public bool Cctor;   // declared world-start statics, hook overrides, static constructor
            public HookLevel(string name, bool known, int statics, int instance, bool cctor) { Name = name; Known = known; Statics = statics; Instance = instance; Cctor = cctor; }
        }
        public sealed class HookResult { public int Rule, Mask; public string Hook, Key; public bool Pins, Foreign; }   // Foreign: GenericLift dropped a non-catalogue hook pin; BehaviourOf decides   // Mask: bit per rule of every hook matched
        public static bool Has(HookResult h, int rule) { return h != null && (h.Mask & (1 << rule)) != 0; }

        // H3: object classes that declare a member of EA's PostWorldInitializers list (Steam 1.67, every pack; docs/370 §41.1).
        // Value = rule; RP keys are lifted by PinLifted when the page-in replays them (§27), WHOLE = the initializer only prunes
        // orphans whose partners sit on the same lot or re-validates state a whole born lot already has (§36.5.2).
        static readonly Dictionary<string, int> sH3 = new Dictionary<string, int>();
        // H7: lot-bound or cross-lot identity classes with no initializer (§36.0 H7, §27 list)
        static readonly Dictionary<string, bool> sH7 = new Dictionary<string, bool>();
        static readonly string[] kH1Rec = { "Stairs", "Pool", "Platform" };
        static readonly string[] kStrayGnome = { "IStrayCatGnome", "IStrayDogGnome", "IStrayWildlifeGnome" };
        static readonly string[] kH9 = { "IMailbox", "IResidentialTrashCan", "IResidentialHouseboatTrashCan", "IHelm", "IPostBox", "IResortFrontDesk" };
        // §41.8 [verified]: treasure is pruned only at a TreasureSpawnPoint (a pin class: its lot never born) -> WHOLE; the footprint fix acts on
        // world-lot objects only -> WF; cooking recipe check, data-driven validity and art-pedestal interactions are per-object -> RP,
        // replayed per lot by CbWorldStartReplay (keys lifted in PinLifted)
        static readonly string[] kH3Targets = { "ITreasureSpawnableObject" };
        static readonly string[] kH3TargetsRp = { "IPartOfCookingProcess", "IDataDrivenObject", "IArtPedestal" };
        static void H3(int rule, params string[] names) { foreach (string n in names) sH3[n] = rule; }

        static bool HasName(HookLevel[] chain, string n) { foreach (HookLevel l in chain) if (l.Name == n) return true; return false; }
        static bool HasIface(string[] ifaces, string n) { return ifaces != null && Array.IndexOf(ifaces, n) >= 0; }

        // lifts: the caller is cloudedborn's mark, whose page-in replays the RP keys PinLifted names (§27); else RP pins.
        public static HookResult ClassifyHooks(HookLevel[] chain, string[] ifaces, bool lifts, bool wbKnown, bool spawnerQuiet)
        {
            return ClassifyHooks(chain, ifaces, lifts, wbKnown, spawnerQuiet, false, true);
        }

        // docs/370 §48 B2: shared apartment shell objects, replayed by CbReplayEpB's apartment step when the whole lot pages in
        // (I-660-61: ShellWithDoor / Hybrid PostLoadFixup are empty, the slots flag and NPC doors are kept while out)
        // EA's Lot.UpdateVirtualResidentialSlots formula (Lot.cs:5301): residential with a PublicRoomMarker, and an NPC door or an
        // elevator. The flag itself is first computed in PlayFlowModel's start, after the new-game mark (bp-publicroom c1205c10:
        // 0xF5900033BA9E8B40 read flag false at the mark, PublicRoomMarker stayed pinned); the mark reads it from the objects.
        public static bool AptSlots(bool residential, bool publicRoom, bool npcDoor, bool elevator) { return residential && publicRoom && (npcDoor || elevator); }

        public static bool AptUnitLifted(string key) { return key == "TombRoomMarker" || key == "PublicRoomMarker" || key == "ElevatorInterior" || key == "BuildableShell"; }

        // aptUnit: the mark classifies an object on an apartment unit lot (B2); its shell pins are lifted
        // community: the object's lot is a community lot. EA's RoleManagerTask.FillRoleGiverObjects skips role givers on other lots
        // (docs/370 §48, I-660-58 [verified]), so off a community lot the role-giver pins (IRoleGiver, the H7 role-giver classes)
        // do not apply; the object's other hooks still classify it.
        public static bool RoleGiverClass(string n)
        {
            return n == "Piano" || n == "ShoppingRegister" || n == "BaristaBar" || n == "ShowStage" || n == "FutureFoodSynthesizer"
                || n == "StylingStation" || n == "TattooChair" || n == "KissingBooth";
        }
        public static HookResult ClassifyHooks(HookLevel[] chain, string[] ifaces, bool lifts, bool wbKnown, bool spawnerQuiet, bool aptUnit, bool community)
        {
            List<HookResult> m = new List<HookResult>();
            if (HasName(chain, "RabbitHole")) Add(m, kRulePin, "H7", "rabbit hole");
            if (HasIface(ifaces, "IUrnstone")) Add(m, kRulePin, "H7", "urnstone");   // §71.4: UrnLift decides per urn (BuMarkHold)
            if (HasIface(ifaces, "IHasWorldBuilderData")) Add(m, kRuleRp, "H2", kPinWorldBuilder);
            if (community && HasIface(ifaces, "IRoleGiver")) Add(m, kRulePin, "H7", "role giver");
            bool foreign = false;
            foreach (HookLevel l in chain)
                if (!l.Known && (l.Statics > 0 || l.Instance > 0 || l.Cctor))
                {
                    if (GenericLift) { foreign = true; continue; }   // docs/376 §3: behaviour, not assembly, decides
                    Add(m, kRulePin, l.Instance > 0 ? "H4" : l.Statics > 0 ? "H3" : "H5", "unknown scope " + l.Name);
                }
            foreach (string n in kH1Rec) if (HasName(chain, n)) Add(m, kRuleRec, "H1", n);
            if (HasName(chain, "LotPond")) Add(m, kRuleEng, "H1", "LotPond");
            foreach (HookLevel l in chain)
            {
                int r;
                if (l.Known && sH3.TryGetValue(l.Name, out r)) Add(m, r, "H3", l.Name);
                if (l.Known && sH7.ContainsKey(l.Name) && (community || !RoleGiverClass(l.Name))) Add(m, kRulePin, "H7", l.Name);
            }
            // §47: stray / wildlife gnomes steer EA's lot picks (WildHorses.FindGoodLot, StrayPets, NPCAnimal, StrayGoToLot read
            // them through Lot.GetObjects); a born lot would answer "no gnome" to the pick, so their lot stays loaded
            foreach (string n in kStrayGnome) if (HasIface(ifaces, n)) Add(m, kRulePin, "H6", "stray gnome");
            foreach (string n in kH9) if (HasIface(ifaces, n)) Add(m, kRuleEnsure, "H9", n);
            if (HasName(chain, "SeasonalLotMarker")) Add(m, kRuleEnsure, "H9", "SeasonalLotMarker");
            foreach (string n in kH3Targets) if (HasIface(ifaces, n)) Add(m, kRuleWhole, "H3t", n);
            foreach (string n in kH3TargetsRp) if (HasIface(ifaces, n)) Add(m, kRuleRp, "H3t", n);
            foreach (HookLevel l in chain) if (l.Known && l.Instance > 0) { Add(m, kRuleWF, "H4", l.Name); break; }
            int mask = 0;
            foreach (HookResult h in m) mask |= 1 << h.Rule;
            foreach (HookResult h in m) { h.Mask = mask; h.Foreign = foreign; }
            foreach (HookResult h in m)
            {
                if (h.Rule == kRulePin) h.Pins = !(lifts && ((aptUnit && AptUnitLifted(h.Key)) || SpecialLifted(h.Key)));
                else if (h.Rule == kRuleRp) h.Pins = !(lifts && PinLifted(h.Key, wbKnown, spawnerQuiet));
                if (h.Pins) return h;
            }
            if (m.Count > 0) return m[0];
            HookResult none = new HookResult(); none.Rule = kRuleWF; none.Hook = "-"; none.Key = chain.Length > 0 ? chain[0].Name : "?"; none.Mask = 1 << kRuleWF;
            none.Foreign = foreign;
            return none;
        }

        // ---- docs/376 §3 + §11 (clouded = away): the behaviour classifier for an object of a non-catalogue class. Pure: the
        // live collector (GC-2) fills the facts. First match wins; unknown facts fail closed (Unreadable = pin). Readers are no
        // holders (§11.1: they get EA's not-there answer). Until GC-9 (alarm end or park) is built every alarm not on the
        // catch-up list pins; Local only changes the logged reason.
        public const int kBhHousehold = 0, kBhBusy = 1, kBhUnreadable = 2, kBhListener = 3, kBhTask = 4, kBhStaticRef = 5,
            kBhTimedOut = 6, kBhTimedLocal = 7, kBhTimedKnown = 8, kBhStatic = 9;
        static readonly string[] sBhNames = { "HOUSEHOLD", "BUSY", "UNREADABLE", "LISTENER", "TASK", "STATIC-REF", "TIMED-OUT", "TIMED-LOCAL", "TIMED-KNOWN", "STATIC" };
        public static string BucketName(int b) { return b >= 0 && b < sBhNames.Length ? sBhNames[b] : "bucket " + b; }
        public sealed class BehaviourFacts
        {
            public bool Household, Busy, Unreadable, Recloud, CatchUpOn, ParkOn;   // ParkOn: GC-9 kCloudedAlarmPark (lot-local alarms park)
            public int Listeners, AlarmsKnown, AlarmsLocal, AlarmsOut;   // B3 listeners; B1/B2 alarms by callback kind
            public string WorldEvent, TaskField, StaticRef, Why;          // first non-lot-local World event, task field, static field (re-cloud)
        }
        public sealed class Behaviour { public int Bucket; public bool Pins; public string Why; }
        public static Behaviour BehaviourOf(BehaviourFacts f)
        {
            Behaviour b = new Behaviour();
            if (f == null) return Bh(b, kBhUnreadable, true, "unreadable no facts");
            if (f.Household) return Bh(b, kBhHousehold, true, "household");
            if (f.Busy) return Bh(b, kBhBusy, true, "busy");
            if (f.Unreadable) return Bh(b, kBhUnreadable, true, "unreadable " + (f.Why ?? "?"));
            if (f.Listeners > 0) return Bh(b, kBhListener, true, "listeners " + f.Listeners);
            if (f.WorldEvent != null) return Bh(b, kBhListener, true, "world event " + f.WorldEvent);
            if (f.TaskField != null) return Bh(b, kBhTask, true, "task " + f.TaskField);
            if (f.Recloud && f.StaticRef != null) return Bh(b, kBhStaticRef, true, "static " + f.StaticRef);
            if (f.AlarmsOut > 0) return Bh(b, kBhTimedOut, true, "alarm reaches outside (" + f.AlarmsOut + ")");
            if (f.AlarmsLocal > 0) return Bh(b, kBhTimedLocal, !f.ParkOn, f.ParkOn ? "park" : "alarm park off (" + f.AlarmsLocal + ")");
            if (f.AlarmsKnown > 0) return Bh(b, kBhTimedKnown, !f.CatchUpOn, f.CatchUpOn ? "catch-up" : "catch-up off (" + f.AlarmsKnown + ")");
            return Bh(b, kBhStatic, false, "static");
        }
        static Behaviour Bh(Behaviour b, int bucket, bool pins, string why) { b.Bucket = bucket; b.Pins = pins; b.Why = why; return b; }
        // logged once per foreign type and for every pinned object: cloudedgeneric: type=<T> asm=<A> bucket=<B>[ pin=<why>]
        public static string BehaviourLine(string type, string asm, Behaviour b)
        {
            return "cloudedgeneric: type=" + type + " asm=" + asm + " bucket=" + BucketName(b.Bucket) + (b.Pins ? " pin=" + b.Why : "");
        }

        // docs/376 M3 (GC-3): World static events that fire only for a loaded lot being edited or objects placed on a loaded lot
        // (build/buy hand tool, footprints, walls, lot edit zones). A subscriber to one of these is no holder while its lot is
        // out; any other World event (world load/quit, routing, sound, destruction, lot add/remove) pins. I-670-12 (docs/51):
        // every catalogue placed-in-lot subscriber filters to its own ObjectId [verified, 6 store classes]; ObjectLotUpdate (any
        // object crossing lots/rooms) and LotBounds/LotType (Edit Town, any lot) carry no own-lot filter: they pin.
        static readonly string[] kLotLocalEvents = { "sOnObjectPlacedInLotEventHandler", "OnPlaceObjectIntoInventoryCallback", "OnLotEditZonesChangedCallback", "OnFootprintChangedCallback",
            "OnWallsChangedCallback", "OnBuildBuyFeedbackCallback", "OnHideAllBuildBuyFeedbackCallback", "OnUndoRedoStateChangeCallback",
            "OnEyedropperPickCallback", "OnLotLevelInfoChangeCallback" };
        public static bool LotLocalEvent(string field) { return field != null && (field.StartsWith("OnHandTool") || Array.IndexOf(kLotLocalEvents, field) >= 0); }

        // ---- docs/376 §11.2 GC-9: does an alarm callback reach outside its lot? Static, per callback method: its IL member
        // references and those of the callees it follows. Out = the lot stays loaded (rule 5); local = park (rule 2) and one
        // catch-up fire at page-in. Fail closed: unreadable IL, a static store or the walk cap = out. [inferred I-671-1: the
        // leaf types below act on the calling object or its own lot only]
        public const int kReachLeaf = 0, kReachFollow = 1, kReachOut = 2;
        static readonly string[] kReachOutTypes = { "Sims3.Gameplay.Actors.Sim", "Sims3.Gameplay.CAS.SimDescription", "Sims3.Gameplay.CAS.MiniSimDescription",
            "Sims3.Gameplay.CAS.Household", "Sims3.Gameplay.Core.LotManager", "Sims3.Gameplay.EventSystem.EventTracker", "Sims3.SimIFace.Simulator",
            "Sims3.Gameplay.Queries", "Sims3.SimIFace.Queries" };
        static readonly string[] kReachOutPrefixes = { "Sims3.Gameplay.Actors.Sim+", "Sims3.Gameplay.CAS.Household+", "Sims3.Gameplay.ActorSystems.", "Sims3.Gameplay.Situations.", "Sims3.Gameplay.Opportunities.",
            "Sims3.Gameplay.Careers.", "Sims3.Gameplay.ActiveCareer.", "Sims3.Gameplay.Services.", "Sims3.Gameplay.Autonomy.", "Sims3.Gameplay.Socializing.",
            "Sims3.Gameplay.StoryProgression.", "Sims3.Gameplay.Interactions.", "Sims3.Gameplay.Skills.", "Sims3.Gameplay.Academics.", "Sims3.Gameplay.Roles.",
            "Sims3.Gameplay.MapTags.", "Sims3.UI.", "Sims3.Gameplay.UI." };
        static readonly string[] kReachLeafTypes = { "Sims3.Gameplay.Abstracts.GameObject", "Sims3.Gameplay.Abstracts.ScriptObject", "Sims3.Gameplay.Core.Lot",
            "Sims3.Gameplay.Utilities.AlarmManager", "Sims3.Gameplay.Utilities.RandomUtil", "Sims3.Gameplay.Utilities.SimClock",
            "Sims3.Gameplay.Utilities.Localization", "Sims3.Gameplay.Abstracts.ObjectGuid" };
        static readonly string[] kReachLeafPrefixes = { "System.", "Sims3.SimIFace.", "Sims3.Gameplay.ObjectComponents.", "Sims3.Gameplay.Core.Lot+" };

        // op: "call" (call, callvirt, newobj), "ftn" (ldftn, ldvirtftn), "stsfld" (stsfld, ldsflda). lotArg: the call takes a Lot
        // (a typed query of one lot is lot-local).
        public static int ReachOf(string op, string type, string member, bool lotArg, out string why)
        {
            why = null;
            if (op == "stsfld") { why = "static write " + type + "::" + member; return kReachOut; }
            if (type == null) { why = "unresolved " + member; return kReachOut; }
            if (type == "Sims3.Gameplay.Utilities.AlarmManager" && member == "get_Global") { why = "global alarms"; return kReachOut; }
            bool query = type == "Sims3.Gameplay.Queries" || type == "Sims3.SimIFace.Queries";
            if (query && lotArg) return kReachLeaf;
            if (Array.IndexOf(kReachOutTypes, type) >= 0 || StartsAny(type, kReachOutPrefixes)) { why = "reaches " + type + "::" + member; return kReachOut; }
            if (Array.IndexOf(kReachLeafTypes, type) >= 0 || StartsAny(type, kReachLeafPrefixes)) return kReachLeaf;
            return kReachFollow;
        }
        static bool StartsAny(string s, string[] pre) { foreach (string p in pre) if (s.StartsWith(p, StringComparison.Ordinal)) return true; return false; }

        public sealed class ReachRef { public string Op, Type, Member; public bool LotArg; public object Callee; }
        public delegate List<ReachRef> ReachRefs(object method);   // null = unreadable (no IL, a token that does not resolve)
        // Walks root and the callees ReachOf follows (breadth first, each method once). null = local; else why it is out.
        public static string ReachWalk(object root, ReachRefs refs, int maxDepth, int maxMethods)
        {
            Dictionary<object, bool> seen = new Dictionary<object, bool>();
            List<object> level = new List<object>(); level.Add(root); seen[root] = true;
            for (int depth = 0; level.Count > 0; depth++)
            {
                List<object> next = new List<object>();
                foreach (object m in level)
                {
                    List<ReachRef> rs = refs(m);
                    if (rs == null) return "unreadable " + m;
                    foreach (ReachRef r in rs)
                    {
                        string why;
                        int k = ReachOf(r.Op, r.Type, r.Member, r.LotArg, out why);
                        if (k == kReachOut) return why;
                        if (k == kReachLeaf || r.Callee == null || seen.ContainsKey(r.Callee)) continue;
                        if (depth + 1 > maxDepth || seen.Count >= maxMethods) return "walk cap at " + r.Type + "::" + r.Member;
                        seen[r.Callee] = true; next.Add(r.Callee);
                    }
                }
                level = next;
            }
            return null;
        }

        // Callbacks read in the Steam 1.67 decompile (docs/376 §11.7): +1 = lot-local (park, one catch-up fire), -1 = reaches
        // outside (household funds, notifications, Sims, global alarms: the lot stays loaded), 0 = not listed (the IL walk decides).
        static readonly string[] kAlarmLocalRead = { "FishTank.OnIncreaseDirtiness", "FishTank.OnFilthyFishShouldDie", "FishTank.OnHungryFishShouldDie",
            "FishTank.OnShouldWoohoo", "FishTank.OnShouldPrey", "FishTank.OnShouldReturnToSwim", "FishBowlBase.KillFish", "ChickenCoopClassic.AddEggs",
            "BotShopRegister.OnMagicHourAlarm", "RelicStoreRegister.UpdateRegisterItems", "BakeSaleTable.UpdateBakedGoodsDemand",
            "ShoppingPedestal.OnSaleCallback", "ShoppingPedestal.EndSaleCallback", "FishingSpot.ActivateSpawner", "FishingSpot.DeactivateSpawner" };
        static readonly string[] kAlarmOutRead = { "FishTank.OnShouldFeedAutonomously", "FishBowlBase.StartFeedAutonomouslyBroadcaster",
            "ChickenCoopClassic.OnEggGoesPutrid", "ChickenCoopClassic.RemoveChicks", "PetFeedingStation.AutoFeedAlarmCallback",
            "ConsignmentRegister.OnDailyAlarm", "BotShopRegister.OnDailyAlarm", "BakeSaleTable.ReenableAutonomyAndCleanupAlarm", "BakeSaleTable.NPCCleanUpAlarmHandler" };
        // Has Mono run this class's static constructor? monoType = MonoType* of a class or value type: +0 MonoClass*, +4 bits 16-23
        // the element type (0x12 class, 0x11 value type; anything else, e.g. a generic instance, = unknown). MonoClass +0xB8 =
        // runtime info: u16 max domain id at +0, one vtable per domain from +4; vtable +0x18 bit 2 = initialized (offsets as native
        // satb.cpp SatbVtable / SatbStaticAddr). No vtable in any domain = never initialised (a vtable is made before the
        // constructor runs). 1 = ran, 0 = never ran, -1 = unknown (a pointer outside user space, too many domains, a read that throws).
        public delegate int ReadWord(int addr);
        public static int MonoClassInit(int monoType, ReadWord rd)
        {
            if (!UserPtr(monoType)) return -1;
            int kind = (rd(monoType + 4) >> 16) & 0xFF;
            if (kind != 0x12 && kind != 0x11) return -1;
            int klass = rd(monoType);
            if (!UserPtr(klass)) return -1;
            int info = rd(klass + 0xB8);
            if (info == 0) return 0;
            if (!UserPtr(info)) return -1;
            int max = rd(info) & 0xFFFF;
            if (max > 16) return -1;
            bool any = false;
            for (int d = 0; d <= max; d++)
            {
                int vt = rd(info + 4 + 4 * d);
                if (vt == 0) continue;
                if (!UserPtr(vt)) return -1;
                any = true;
                if ((rd(vt + 0x18) & 2) == 0) return 0;   // shortcut: one domain answers for all (TS3 runs one script domain)
            }
            return any ? 1 : 0;
        }
        static bool UserPtr(int p) { uint u = (uint)p; return u >= 0x10000 && u < 0xFFFF0000u && (u & 3) == 0; }

        public static int AlarmRead(string key) { return Array.IndexOf(kAlarmLocalRead, key) >= 0 ? 1 : Array.IndexOf(kAlarmOutRead, key) >= 0 ? -1 : 0; }
        static void Add(List<HookResult> m, int rule, string hook, string key) { HookResult h = new HookResult(); h.Rule = rule; h.Hook = hook; h.Key = key; m.Add(h); }

        // the line a type logs once: cloudedhooks: type=<T> hook=<H> rule=<R>
        public static string HookLine(string type, HookResult h)
        {
            return "cloudedhooks: type=" + type + " hook=" + h.Hook + " rule=" + RuleName(h.Rule) + (h.Pins ? " pin=" + h.Key : "");
        }

        // docs/370 §41.3: twin pairing by record. Returns the layer copies to drop: every layer object of a record kind (H1 REC)
        // that is not one the lot's build-manager records point to. recordIds = the ids the records hold after the page-in.
        public static List<int> DropByRecord(int[] layerIds, bool[] layerRec, int[] recordIds)
        {
            List<int> drop = new List<int>();
            for (int i = 0; i < layerIds.Length; i++)
                if (layerRec[i] && Array.IndexOf(recordIds, layerIds[i]) < 0) drop.Add(i);
            return drop;
        }

        // docs/370 §31: a born lot's architecture objects (Stairs, Pool) exist before its page-in: the lot load's build managers
        // create one for each architecture record whose object the skipped layer did not bring. The layer then brings the world
        // file's copy of the same object. Pairs each pre-existing object with one layer object of the same class at the same spot
        // (x, y, z within kArchTol, same level); returns per layer object the paired index into the pre-existing list, or -1. Each
        // pre-existing object pairs once. A layer object left unpaired stays on the lot (the check then reads differs).
        public const float kArchTol = 0.05f;
        public static int[] ArchTwins(string[] archCls, float[] archXyz, int[] archLvl, string[] layerCls, float[] layerXyz, int[] layerLvl)
        {
            int[] pair = new int[layerCls.Length];
            bool[] used = new bool[archCls.Length];
            for (int i = 0; i < layerCls.Length; i++)
            {
                pair[i] = -1;
                for (int j = 0; j < archCls.Length && pair[i] < 0; j++)
                {
                    if (used[j] || archCls[j] != layerCls[i] || archLvl[j] != layerLvl[i]) continue;
                    bool near = true;
                    for (int a = 0; a < 3; a++) if (Math.Abs(archXyz[3 * j + a] - layerXyz[3 * i + a]) > kArchTol) near = false;
                    if (near) { used[j] = true; pair[i] = j; }
                }
            }
            return pair;
        }

        // docs/370 §38 G1: world-builder data is keyed per system by the object's id (EA WorldBuilderData mRoots / mAttributes), and
        // the layer copy of a dropped architecture twin carries the world-file id, the kept twin a new one. Moves every system's
        // entry from `from` to `to`. apply=false only checks: -1 when `to` already holds an entry where `from` has one (nothing is
        // moved; the caller keeps the layer copy and the check reads differs), else the count that would move.
        public static int Rekey<K, V>(Dictionary<string, Dictionary<K, V>> bySystem, K from, K to, bool apply)
        {
            if (bySystem == null) return 0;
            int n = 0;
            foreach (Dictionary<K, V> d in bySystem.Values)
            {
                V v;
                if (d == null || !d.TryGetValue(from, out v)) continue;
                if (d.ContainsKey(to)) return -1;
                n++;
                if (apply) { d.Remove(from); d[to] = v; }
            }
            return n;
        }

        // docs/370 §110 diag: the native lot vector at the save snap (a) vs the reload snap (b), by id. Lines "<head> missing|extra
        // <id>:<key>:<s|n>" (s = script proxy at that end), "<head> noproxy <id>:<key>" (proxy at the save, none at the reload) and
        // "<head> scriptgone <id> native=yes|no proxy=yes|no" (save script id not alive at the reload); 4 entries a line, at most cap lines
        public static List<string> NativeIdLines(string head, List<ulong> aIds, List<string> aKeys, List<bool> aPx,
            List<ulong> bIds, List<string> bKeys, List<bool> bPx, List<ulong> aScript, List<ulong> bScript, int cap)
        {
            Dictionary<ulong, int> ai = new Dictionary<ulong, int>(), bi = new Dictionary<ulong, int>();
            for (int i = 0; i < aIds.Count; i++) ai[aIds[i]] = i;
            for (int i = 0; i < bIds.Count; i++) bi[bIds[i]] = i;
            List<string> miss = new List<string>(), extra = new List<string>(), np = new List<string>(), gone = new List<string>();
            for (int i = 0; i < aIds.Count; i++)
                if (!bi.ContainsKey(aIds[i])) miss.Add(aIds[i].ToString("X16") + ":" + aKeys[i] + ":" + (aPx[i] ? "s" : "n"));
            for (int i = 0; i < bIds.Count; i++)
            {
                int j;
                if (!ai.TryGetValue(bIds[i], out j)) extra.Add(bIds[i].ToString("X16") + ":" + bKeys[i] + ":" + (bPx[i] ? "s" : "n"));
                else if (aPx[j] && !bPx[i]) np.Add(bIds[i].ToString("X16") + ":" + bKeys[i]);
            }
            Dictionary<ulong, bool> alive = new Dictionary<ulong, bool>();
            foreach (ulong id in bScript) alive[id] = true;
            foreach (ulong id in aScript)
            {
                if (alive.ContainsKey(id)) continue;
                int k; bool nat = bi.TryGetValue(id, out k);
                gone.Add(id.ToString("X16") + " native=" + (nat ? "yes" : "no") + " proxy=" + (nat && bPx[k] ? "yes" : "no"));
            }
            List<string> r = new List<string>();
            NativeIdEmit(r, head + " missing", miss, cap); NativeIdEmit(r, head + " extra", extra, cap);
            NativeIdEmit(r, head + " noproxy", np, cap); NativeIdEmit(r, head + " scriptgone", gone, cap);
            return r;
        }

        static void NativeIdEmit(List<string> r, string head, List<string> items, int cap)
        {
            for (int i = 0; i < items.Count && r.Count < cap; i += 4)
                r.Add(head + " " + string.Join(" ", items.GetRange(i, Math.Min(4, items.Count - i)).ToArray()));
        }

        // which classes differ between the mark and now (sorted multisets, full names): "missing A x2,B; extra C"; "" when equal
        public static string ClassDiff(List<string> mark, List<string> now)
        {
            List<string> a = new List<string>(mark), b = new List<string>(now);
            a.Sort(string.CompareOrdinal); b.Sort(string.CompareOrdinal);
            List<string> miss = new List<string>(), extra = new List<string>();
            int i = 0, j = 0;
            while (i < a.Count || j < b.Count)
            {
                int c = i >= a.Count ? 1 : j >= b.Count ? -1 : string.CompareOrdinal(a[i], b[j]);
                if (c == 0) { i++; j++; } else if (c < 0) miss.Add(a[i++]); else extra.Add(b[j++]);
            }
            string r = miss.Count > 0 ? "missing " + ClassList(miss) : "";
            if (extra.Count > 0) r += (r.Length > 0 ? "; " : "") + "extra " + ClassList(extra);
            return r;
        }

        // docs/370 §96: one object of a lot's snapshot for the object diff, numbers only (no string is built until a row is logged).
        // Id 0 = a class-only entry (the world-file mark holds classes, not ids). Class is a reference to a string the snapshot already holds.
        // Position in tenths. OwnK: 0 none, 1 parent (OwnT:OwnId), 2 other owner lot (OwnId).
        public class ObjRec
        {
            public ulong Id; public string Class = "", KeyStr; public bool HasKey, HasPos; public uint KT, KG; public ulong KI; public int PX, PY, PZ; public byte OwnK; public string OwnT; public ulong OwnId; public int Lv;
            public bool SameKey(ObjRec o) { return KeyStr == o.KeyStr && HasKey == o.HasKey && KT == o.KT && KG == o.KG && KI == o.KI; }
            public bool SamePos(ObjRec o) { return HasPos == o.HasPos && PX == o.PX && PY == o.PY && PZ == o.PZ; }
            public bool SameOwner(ObjRec o) { return OwnK == o.OwnK && OwnT == o.OwnT && OwnId == o.OwnId; }
            public string KeyText() { return KeyStr != null ? KeyStr : HasKey ? "0x" + KT.ToString("X8") + "-0x" + KG.ToString("X8") + "-0x" + KI.ToString("X16") : "-"; }
            public string PosText() { return HasPos ? Tenth(PX) + "," + Tenth(PY) + "," + Tenth(PZ) : "-"; }
            public string OwnText() { return OwnK == 1 ? (OwnT ?? "") + ":" + OwnId.ToString("X16") : OwnK == 2 ? "lot:0x" + OwnId.ToString("X16") : "-"; }
            static string Tenth(int v) { int m = Math.Abs(v); return (v < 0 ? "-" : "") + (m / 10) + (m % 10 != 0 ? "." + (m % 10) : ""); }
        }

        static string ObjShort(string c) { int i = c.LastIndexOf('.'); string r = i >= 0 ? c.Substring(i + 1) : c; return r.Length == 0 ? "-" : r.Replace(' ', '_').Replace("<no script>", "NoScript"); }
        static string ObjRow(ulong lot, string kind, ObjRec r, string fields)
        {
            string k = r.KeyText(), o = r.OwnText();
            return "cloudedborn: objdiff lot=0x" + lot.ToString("X16") + " kind=" + kind + " class=" + ObjShort(r.Class) + " key=" + (k.Length == 0 ? "-" : k.Replace(' ', '_'))
                + " id=" + (r.Id == 0 ? "?" : "0x" + r.Id.ToString("X16")) + " pos=" + r.PosText() + " owner=" + (o.Length == 0 ? "-" : o.Replace(' ', '_')) + (fields.Length > 0 ? " fields=" + fields : "");
        }

        // one differing object, sortable without a string: Kind 1 missing, 2 extra, 3 changed; F = changed-field flags (1 key, 2 pos, 4 owner, 8 level, 16 class)
        struct OdRow { public int Kind, F; public ObjRec R; }
        static int ShortAt(string c) { return c.LastIndexOf('.') + 1; }
        static int OdCmp(OdRow x, OdRow y)
        {
            if (x.Kind != y.Kind) return x.Kind - y.Kind;
            int c = string.CompareOrdinal(x.R.Class, ShortAt(x.R.Class), y.R.Class, ShortAt(y.R.Class), int.MaxValue);
            return c != 0 ? c : x.R.Id.CompareTo(y.R.Id);
        }

        // docs/370 §96: which objects differ between two snapshots of a lot (a = save / mark side, b = reload / now side).
        // Same id at both ends = changed when key, pos, owner or level differ; an id at one end only = missing (a only) / extra (b only);
        // a class-only entry (Id 0) of a is matched to b by class count. Rows are counted and sorted as numbers; only the first cap are formatted.
        // Lines: summary (with basis=id|classcount), <= cap rows, "more=N". No row (the check differs on census, worth, level or random only):
        // one "objdiff lot= via= none <none> basis=" line when none != null; empty when none == null.
        public static List<string> ObjDiff(ulong lot, string via, List<ObjRec> a, List<ObjRec> b, int cap, string basis, string none)
        {
            List<OdRow> rows = new List<OdRow>();
            int miss = 0, extra = 0, chg = 0;
            Dictionary<ulong, ObjRec> bi = new Dictionary<ulong, ObjRec>();
            foreach (ObjRec r in b) if (r.Id != 0) bi[r.Id] = r;
            List<ObjRec> aLeft = new List<ObjRec>();   // class-only entries of a
            Dictionary<ulong, bool> seen = new Dictionary<ulong, bool>();
            foreach (ObjRec r in a)
            {
                if (r.Id == 0) { aLeft.Add(r); continue; }
                ObjRec n;
                if (!bi.TryGetValue(r.Id, out n)) { miss++; rows.Add(new OdRow { Kind = 1, R = r }); continue; }
                seen[r.Id] = true;
                int f = (r.SameKey(n) ? 0 : 1) | (r.SamePos(n) ? 0 : 2) | (r.SameOwner(n) ? 0 : 4) | (r.Lv != n.Lv ? 8 : 0) | (r.Class != n.Class ? 16 : 0);
                if (f == 0) continue;
                chg++;
                rows.Add(new OdRow { Kind = 3, F = f, R = n });
            }
            List<ObjRec> bLeft = new List<ObjRec>();
            foreach (ObjRec r in b) if (r.Id == 0 || !seen.ContainsKey(r.Id)) { if (r.Id != 0 && a.Count > 0 && aLeft.Count == 0) { extra++; rows.Add(new OdRow { Kind = 2, R = r }); } else bLeft.Add(r); }
            // class-count match of the class-only entries
            foreach (ObjRec r in aLeft)
            {
                int k = -1;
                for (int i = 0; i < bLeft.Count; i++) if (bLeft[i].Class == r.Class && bLeft[i].KeyStr == r.KeyStr) { k = i; break; }   // §104 R3: a "<no script>" entry matches by its key
                if (k >= 0) bLeft.RemoveAt(k); else { miss++; rows.Add(new OdRow { Kind = 1, R = r }); }
            }
            foreach (ObjRec r in bLeft) { extra++; rows.Add(new OdRow { Kind = 2, R = r }); }
            List<string> res = new List<string>();
            if (rows.Count == 0)
            {
                if (none != null) res.Add("cloudedborn: objdiff lot=0x" + lot.ToString("X16") + " via=" + via + " none " + (none.Length > 0 ? none : "-") + " basis=" + basis);
                return res;
            }
            rows.Sort(OdCmp);
            res.Add("cloudedborn: objdiff-sum lot=0x" + lot.ToString("X16") + " via=" + via + " basis=" + basis + " missing=" + miss + " extra=" + extra + " changed=" + chg + " rows=" + rows.Count);
            for (int i = 0; i < rows.Count && i < cap; i++)
            {
                OdRow w = rows[i];
                string fl = (w.F & 1) != 0 ? "key," : ""; if ((w.F & 2) != 0) fl += "pos,"; if ((w.F & 4) != 0) fl += "owner,"; if ((w.F & 8) != 0) fl += "level,"; if ((w.F & 16) != 0) fl += "class,";
                res.Add(ObjRow(lot, w.Kind == 1 ? "missing" : w.Kind == 2 ? "extra" : "changed", w.R, fl.TrimEnd(',')));
            }
            if (rows.Count > cap) res.Add("cloudedborn: objdiff lot=0x" + lot.ToString("X16") + " more=" + (rows.Count - cap));
            return res;
        }

        // docs/370 §145 (kCloudedBornIdentity): one object's fingerprint from BOTH sources of a lot, the native lot vector (Src 1) and
        // the script lot query (Src 2). Spawn 0 none, 1 spawner, 2 spawned by a spawner, 3 one-shot spawn class. InvK 0 none, 1 a Sim's
        // inventory, 2 an object's inventory. Fl 1 destroyed, 2 native entry without a script target, 4 Sim-held. ParKI / InvKI = the
        // parent's / inventory owner's product instance (ids change when a page-in remakes the objects; keys and slots do not).
        public class FpRec : ObjRec
        {
            public byte Src, Spawn, InvK, Fl; public string Name, InvT; public ulong InvId, InvKI, ParKI, LotCur; public uint Slot;
            public bool SamePlace(FpRec o) { return ParKI == o.ParKI && Slot == o.Slot && InvK == o.InvK && InvKI == o.InvKI && LotCur == o.LotCur; }
            public string Text(ulong lot)
            {
                string s = "id=" + (Id == 0 ? "?" : "0x" + Id.ToString("X16")) + " class=" + ObjShort(Class) + " key=" + KeyText().Replace(' ', '_');
                if (!string.IsNullOrEmpty(Name)) s += " name=" + Safe(Name);
                s += " src=" + ((Src & 3) == 3 ? "native+script" : (Src & 1) != 0 ? "native" : "script");
                if (Spawn != 0) s += " spawn=" + (Spawn == 1 ? "spawner" : Spawn == 2 ? "spawned" : "oneshot");
                if (InvK != 0) s += " inv=" + (InvK == 1 ? "sim:" : "obj:") + Safe(InvT ?? "?") + ":0x" + InvId.ToString("X16");
                if (OwnK == 1) s += " parent=" + Safe(OwnT ?? "?") + ":0x" + OwnId.ToString("X16") + " slot=0x" + Slot.ToString("X8");
                s += " lot=" + (LotCur == 0 ? "none" : LotCur == lot ? "this" : "0x" + LotCur.ToString("X16")) + " level=" + Lv + " pos=" + PosText();
                string fl = ((Fl & 1) != 0 ? ",destroyed" : "") + ((Fl & 2) != 0 ? ",no-target" : "") + ((Fl & 4) != 0 ? ",simheld" : "");
                if (fl.Length > 0) s += " flags=" + fl.Substring(1);
                return s;
            }
            static string Safe(string t) { return t.Replace(' ', '_').Replace(';', ',').Replace('[', '(').Replace(']', ')'); }
        }

        // §145: which objects differ between the mark (a) and the page-in (b), matched by identity: same id first, then a remade object
        // by product key + parent key/slot + inventory owner key + lot + tenth-unit position, then by the same without position (moved).
        // Unmatched entries listed by the native vector only go to nativeonly (- = only at the mark, + = only now); a matched entry whose
        // sources changed to or from native-only too (a>b). One line, <= cap entries over all buckets, totals in total=; empty when equal.
        public static string IdentityDiff(ulong lot, string via, List<FpRec> a, List<FpRec> b, int cap)
        {
            IdAcc c = new IdAcc(lot, cap);
            bool[] ua = new bool[a.Count], ub = new bool[b.Count];
            Dictionary<ulong, int> bi = new Dictionary<ulong, int>();
            for (int j = 0; j < b.Count; j++) if (b[j].Id != 0 && !bi.ContainsKey(b[j].Id)) bi[b[j].Id] = j;
            for (int i = 0; i < a.Count; i++) { int j; if (a[i].Id != 0 && bi.TryGetValue(a[i].Id, out j) && !ub[j]) { ua[i] = ub[j] = true; c.Pair(a[i], b[j]); } }
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < a.Count; i++)
                {
                    if (ua[i]) continue;
                    for (int j = 0; j < b.Count; j++)
                        if (!ub[j] && a[i].SameKey(b[j]) && a[i].SamePlace(b[j]) && (pass == 1 || a[i].SamePos(b[j]))) { ua[i] = ub[j] = true; c.Pair(a[i], b[j]); break; }
                }
            for (int i = 0; i < a.Count; i++) if (!ua[i]) c.Add(a[i].Src == 1 ? 3 : 0, a[i].Text(lot) + (a[i].Src == 1 ? " side=-" : ""));
            for (int j = 0; j < b.Count; j++) if (!ub[j]) c.Add(b[j].Src == 1 ? 3 : 1, b[j].Text(lot) + (b[j].Src == 1 ? " side=+" : ""));
            return c.Line(via);
        }
        // buckets of IdentityDiff: 0 missing, 1 extra, 2 moved, 3 nativeonly
        class IdAcc
        {
            readonly ulong lot; readonly int cap; int shown; readonly int[] n = new int[4];
            readonly List<string>[] bk = { new List<string>(), new List<string>(), new List<string>(), new List<string>() };
            public IdAcc(ulong l, int c) { lot = l; cap = c; }
            public void Add(int k, string t) { n[k]++; if (shown < cap) { bk[k].Add(t); shown++; } }
            public void Pair(FpRec x, FpRec y)
            {
                if ((x.Src == 1) != (y.Src == 1)) { Add(3, y.Text(lot) + " side=" + SrcName(x.Src) + ">" + SrcName(y.Src)); return; }
                if (x.SamePlace(y) && x.SamePos(y) && x.Lv == y.Lv) return;
                Add(2, y.Text(lot) + " was=" + (x.OwnK == 1 ? "parent:" + (x.OwnT ?? "?") + ",slot:0x" + x.Slot.ToString("X8") + "," : "") + (x.InvK != 0 ? "inv:" + (x.InvT ?? "?") + "," : "")
                    + "lot:" + (x.LotCur == lot ? "this" : x.LotCur == 0 ? "none" : "0x" + x.LotCur.ToString("X16")) + ",level:" + x.Lv + ",pos:" + x.PosText());
            }
            public string Line(string via)
            {
                int t = n[0] + n[1] + n[2] + n[3];
                if (t == 0) return "";
                string s = "cloudedborn: objdiff lot=0x" + lot.ToString("X16") + " via=" + via + " basis=identity total=" + t + " shown=" + shown;
                string[] names = { "missing", "extra", "moved", "nativeonly" };
                for (int k = 0; k < 4; k++) s += " " + names[k] + "=" + n[k] + "[" + string.Join("; ", bk[k].ToArray()) + "]";
                return s;
            }
        }
        static string SrcName(byte s) { return (s & 3) == 3 ? "both" : (s & 1) != 0 ? "native" : "script"; }
        // §145 memory bound: <= kFpLotMax fingerprints per lot (more = the lot keeps the classcount diff), <= kFpTotalMax held over all
        // marked lots (~100 B each, ~4 MB at the cap); a lot's set is freed at its page-in check, all of them at the next mark
        public const int kFpLotMax = 1024, kFpTotalMax = 40000;
        public static bool FpFits(int lotRecs, int heldNow) { return lotRecs <= kFpLotMax && heldNow + lotRecs <= kFpTotalMax; }

        // docs/370 §104 R1: a native-only entry (no script proxy) of the effect type is an owner's VisualEffect or a saved copy of one;
        // it leaves the lot count at every end, slotted or not (the owner is counted and censused on its own). Only this one type.
        public const uint kFxType = 0x2DA18F83;
        public static bool NativeOnlyOut(uint typeId) { return typeId == kFxType; }

        // §104 R3: the mark's native-only keys as class-only records of the page-in compare list (ObjDiff matches them by key)
        public const string kNoScript = "<no script>";
        public static void AddNoScript(List<ObjRec> l, List<string> keys)
        {
            if (keys == null) return;
            foreach (string k in keys) { ObjRec r = new ObjRec(); r.Class = kNoScript; r.KeyStr = k; l.Add(r); }
        }

        // §104 R2: the ids in any spawner's spawn set, with the spawn sets of spawned spawners up to depth levels (3 at the call)
        public delegate List<KeyValuePair<ulong, object>> SpawnSetOf(object spawner);   // (id, child spawner or null); null = unreadable
        public static Dictionary<ulong, bool> SpawnWalk(List<object> roots, SpawnSetOf setOf, int depth)
        {
            Dictionary<ulong, bool> ids = new Dictionary<ulong, bool>();
            List<object> level = roots;
            for (int d = 0; d < depth && level.Count > 0; d++)
            {
                List<object> next = new List<object>();
                foreach (object s in level)
                {
                    List<KeyValuePair<ulong, object>> set = setOf(s);
                    if (set == null) continue;
                    foreach (KeyValuePair<ulong, object> e in set)
                    {
                        if (ids.ContainsKey(e.Key)) continue;
                        ids[e.Key] = true;
                        if (e.Value != null) next.Add(e.Value);
                    }
                }
                level = next;
            }
            return ids;
        }
        // docs/handoff/gapa2-protest-lights2-1219: the situation props that leave a page-in compare: owned by the lot's protest now, not at
        // check start (pre; null = unknown, none leave) and not in the mark (null = no mark ids: a new object cannot be in it)
        // mutant: ["owned at check start leaves too", "&& !pre.ContainsKey(id)", ""]
        // mutant: ["marked prop leaves too", "&& (mark == null || !mark.Contains(id))", ""]
        // mutant: ["any new object leaves", "if (owned.ContainsKey(id)", "if (true"]
        // mutant: ["unknown origin leaves all owned", "|| pre == null) return r;", ") return r;"]
        public static Dictionary<ulong, bool> SitPropsOut(List<ulong> now, Dictionary<ulong, bool> owned, Dictionary<ulong, bool> pre, List<ulong> mark)
        {
            Dictionary<ulong, bool> r = new Dictionary<ulong, bool>();
            if (now == null || owned == null || pre == null) return r;
            foreach (ulong id in now) if (owned.ContainsKey(id) && !pre.ContainsKey(id) && (mark == null || !mark.Contains(id))) r[id] = true;
            return r;
        }
        // §104 R2: the spawn-set objects leave the parallel id / class / level lists by id; returns how many left (the caller fixes count and census)
        public static int SpawnOut(List<ulong> ids, List<string> classes, List<string> lv, Dictionary<ulong, bool> spawned)
        {
            int n = 0;
            if (spawned == null || spawned.Count == 0) return 0;
            for (int i = ids.Count - 1; i >= 0; i--)
            {
                if (!spawned.ContainsKey(ids[i])) continue;
                ids.RemoveAt(i); classes.RemoveAt(i); lv.RemoveAt(i); n++;
            }
            return n;
        }
        // docs/370 §232: what the spawn-set ids take out of the state, by where each one is. World.GetLotWorth and the native count
        // read only the lot's own list, so only a spawn in it (listValue: id -> value) leaves count and worth. One the lot query
        // lists from the global manager (outIds: a wild bird, bp Butterfly Esplanade 98/99 worth -527) was never in either: it
        // leaves Outside and the stray ids. Any other (held in an inventory outside the list) leaves the id lists only.
        // Call before SpawnOut (it reads ids). A spawn left in Outside would stand in for a lost list object in PageInCountSame.
        // mutant: ["outside spawn leaves count and worth", "if (outIds != null && outIds.Remove(id))", "if (false)"]
        // mutant: ["outside spawn leaves the count (the old rule)", "{ outside++; if (strayIds", "{ count++; outside++; if (strayIds"]
        // mutant: ["outside spawn stays in Outside", "{ outside++; if (strayIds", "{ if (strayIds"]
        // mutant: ["outside spawn stays a stray", "if (strayIds != null) strayIds.Remove(id);", ""]
        // mutant: ["list spawn keeps its count", "{ count++; worth += v; }", "{ worth += v; }"]
        // mutant: ["list spawn keeps its worth", "{ count++; worth += v; }", "{ count++; }"]
        // mutant: ["spawn outside every list leaves the count", "else if (listValue != null && listValue.TryGetValue(id, out v))", "else"]
        // mutant: ["every listed id leaves", "if (!spawned.ContainsKey(id)) continue;", ""]
        public static void SpawnOutParts(List<ulong> ids, Dictionary<ulong, bool> spawned, Dictionary<ulong, int> listValue, List<ulong> outIds, List<ulong> strayIds, out int count, out int worth, out int outside)
        {
            count = 0; worth = 0; outside = 0;
            if (spawned == null || ids == null) return;
            foreach (ulong id in ids)
            {
                int v = 0;
                if (!spawned.ContainsKey(id)) continue;
                if (outIds != null && outIds.Remove(id)) { outside++; if (strayIds != null) strayIds.Remove(id); }
                else if (listValue != null && listValue.TryGetValue(id, out v)) { count++; worth += v; }
            }
        }
        public static string LeftOutLine(ulong lot, string via, int fx, int spawn) { return "cloudedborn: left-out lot=0x" + lot.ToString("X16") + " via=" + via + " fx=" + fx + " spawn=" + spawn; }
        public static string TreeLeftOutLine(ulong lot, ulong id, ulong twin) { return "cloudedborn: left-out lot=0x" + lot.ToString("X16") + " via=treededupe id=0x" + id.ToString("X16") + " twin=0x" + twin.ToString("X16"); }

        // docs/370 §120: EA's save-time SpeedTree merge (0x95EC10, lot imposter build) destroys members 1..n of a same-model tree
        // group on a lot; ts3native records each (lot, removed, kept) by id (TreeDropDiag). A saved id missing after the reload is
        // left out only when a record of this lot names it as removed and its kept twin is alive after the reload; anything else
        // (no record, twin gone, id still alive) stays a diff. Returns the left-out ids; twins gets each one's kept twin.
        // A kept twin that a later merge of the same lot removed in turn (a merge chain R -> K -> K2) is followed to the first
        // tree alive after the reload; that one is the twin. A chain that ends in no live tree (or loops) stays a diff.
        public static List<ulong> TreeMergeLeftOut(ulong lot, List<ulong> saved, List<ulong> reload, List<ulong> recLot, List<ulong> recRemoved, List<ulong> recKept, List<ulong> twins)
        {
            List<ulong> r = new List<ulong>();
            int n = Math.Min(recRemoved.Count, Math.Min(recLot.Count, recKept.Count));
            for (int i = 0; i < n; i++)
            {
                ulong x = recRemoved[i];
                if (recLot[i] != lot || r.Contains(x) || !saved.Contains(x) || reload.Contains(x)) continue;
                ulong k = recKept[i];
                for (int hop = 0; hop < n && !reload.Contains(k); hop++)
                {
                    int j = -1;
                    for (int q = 0; q < n && j < 0; q++) if (recLot[q] == lot && recRemoved[q] == k) j = q;
                    if (j < 0) break;
                    k = recKept[j];
                }
                if (!reload.Contains(k)) continue;
                r.Add(x); twins.Add(k);
            }
            return r;
        }

        // docs/370 §37 (collect-all runs): the class diff with each object's level, as the class entry "<FullName>@L<level>":
        // tokens "+Class@L1 x2" (now holds more than the mark) and "-Class@L0" (now holds fewer), sorted, "" when equal
        public static List<KeyValuePair<string, int>> DiffTokens(List<string> mark, List<string> now)
        {
            List<string> a = new List<string>(mark), b = new List<string>(now);
            a.Sort(string.CompareOrdinal); b.Sort(string.CompareOrdinal);
            Dictionary<string, int> d = new Dictionary<string, int>();
            int i = 0, j = 0;
            while (i < a.Count || j < b.Count)
            {
                int c = i >= a.Count ? 1 : j >= b.Count ? -1 : string.CompareOrdinal(a[i], b[j]);
                if (c == 0) { i++; j++; continue; }
                string k = (c < 0 ? "-" : "+") + ShortName(c < 0 ? a[i++] : b[j++]);
                int n; d.TryGetValue(k, out n); d[k] = n + 1;
            }
            List<KeyValuePair<string, int>> r = new List<KeyValuePair<string, int>>(d);
            r.Sort(delegate(KeyValuePair<string, int> x, KeyValuePair<string, int> y) { return string.CompareOrdinal(x.Key, y.Key); });
            return r;
        }
        static string ShortName(string full) { return full.Substring(full.LastIndexOf('.') + 1); }
        public static string LevelDiff(List<string> mark, List<string> now)
        {
            string r = "";
            foreach (KeyValuePair<string, int> p in DiffTokens(mark, now)) r += (r.Length > 0 ? "," : "") + p.Key + (p.Value > 1 ? " x" + p.Value : "");
            return r;
        }

        // round trip gate, ruled entries (docs/376 §11, live EA churn on a paged-in NPC home, never a silent drop): each one needs
        // a live object as evidence and only covers a class the diff already names.
        //   spawned: full names of EA spawner products on the lot now (Spirit, SpiritMaker.MakeSpiritFromSpawner): removed from
        //            now only beyond the mark's count of that class;
        //   away:    "<full>@L<level>" of the residents' vehicles alive off the lot (rode away with their owner): added to now
        //            only while the mark holds more of that class than now.
        // now / nowLv are changed in place; log gets one "spawned X" / "away X" per entry; returns now's count change.
        public static int RuleRoundTrip(List<string> mark, List<string> now, List<string> nowLv, List<string> spawned, List<string> away, List<string> log)
        {
            int delta = 0;
            foreach (string c in spawned)
                if (Count(now, c) > Count(mark, c))
                {
                    now.Remove(c);
                    int k = nowLv.FindIndex(delegate(string s) { return s.StartsWith(c + "@L", StringComparison.Ordinal); });
                    if (k >= 0) nowLv.RemoveAt(k);
                    log.Add("spawned " + ShortName(c)); delta--;
                }
            foreach (string lv in away)
            {
                int at = lv.LastIndexOf("@L", StringComparison.Ordinal);
                string c = at < 0 ? lv : lv.Substring(0, at);
                if (Count(mark, c) <= Count(now, c)) continue;
                now.Add(c); nowLv.Add(lv);
                log.Add("away " + ShortName(c)); delta++;
            }
            return delta;
        }
        static int Count(List<string> l, string c) { int n = 0; foreach (string s in l) if (s == c) n++; return n; }

        // docs/370 §82: which baseline the round trip gate uses for a lot: the world-file row (no reload of this session's save),
        // the save-time state (live at the save, snapshot after the reload), or its page-in check after the reload (born at the save).
        // §82.1: without a reload, a lot paged in this world is judged by its page-in check; the row only for a lot never paged in
        public const int kRtRow = 0, kRtSave = 1, kRtPageIn = 2;
        public static int RoundTripBase(bool reloaded, bool loadSnap, bool reloadIn, bool pagedIn)
        {
            if (!reloaded) return pagedIn ? kRtPageIn : kRtRow;
            if (loadSnap) return kRtSave;
            return reloadIn ? kRtPageIn : kRtRow;
        }

        // docs/370 §83: the save round trip of a live lot. Objects held in an inventory are not in EA's lot vector after a load
        // (marks and reloads: 0x6C11001FE4606BD0 278 with 48 shelf books, 0x6C11001B51A4D8B0 259 with 32 toy-box toys) but our
        // page-ins leave them there (save 326 / 291): they leave the count and class census and are compared instead as the
        // inventory contents of the lot's objects ("Container>Item" lines), so a duplicated or lost inventory item still differs.
        // docs/370 §84: what an object is to the lot census, by EA's load rule. kHeldLot = in a lot object's inventory (EA's load
        // leaves it out of the lot vector: out of count and census); kHeldSim = in a Sim's inventory or carried by a Sim (EA's load
        // keeps it in the native vector but script queries never list it, c1205c5 PhoneSmart@L0 x4: out of the census only, native
        // count unchanged); kLotContent = everything else.
        public const int kLotContent = 0, kHeldLot = 1, kHeldSim = 2;
        public static int HeldKind(bool inInventory, bool ownerIsSim, bool carriedBySim)
        {
            if (carriedBySim || (inInventory && ownerIsSim)) return kHeldSim;
            return inInventory ? kHeldLot : kLotContent;
        }

        // docs/370 §220.6 / docs/51 §840: a busker's tip container (BandInstrument.TipJar, Violin.CaseTipJar, PerformanceTips, DJ jar)
        // is created at the performance start and destroyed in the interaction's Cleanup, so a reload never has it. It counts as
        // Sim-held only while a Sim on the lot plays the instrument (or runs the interaction) whose private jar field points to it;
        // a jar whose Sim left stays lot content, and a household / selected / unknown-scope Sim's jar (Exempt) keeps today's rule.
        public struct TipPlayer { public bool OnLot, Exempt; public ulong Jar; }
        public static bool TipJarHeld(ulong jar, List<TipPlayer> players)
        {
            if (jar == 0 || players == null) return false;
            foreach (TipPlayer p in players) if (p.OnLot && !p.Exempt && p.Jar == jar) return true;
            return false;
        }

        // docs/370 §85: an inventory-held object is in the lot's own vector (counted by the native count) unless its object manager is
        // the global one (0 reads as global, EA's GameObject.ObjectGroupId)
        public static bool HeldInVector(ulong manager, ulong global) { return manager != 0 && manager != global; }

        // lever1c 1209 (bp/sv MinorPetBirdLarge): save-side world-lot strays (global manager, no parent, not ICanExistNotOnLot) that
        // are not on the lot after the reload. EA's LotManager.CleanupObjectsNotOnLot (a post-world initializer, before our load snap)
        // destroys a world-lot object whose floor position maps to another lot; vanilla loses it too. Strays still there stay compared.
        public static List<ulong> StraysGone(List<ulong> strays, List<ulong> reloadIds)
        {
            List<ulong> r = new List<ulong>();
            if (strays == null) return r;
            foreach (ulong id in strays) if (reloadIds == null || !reloadIds.Contains(id)) r.Add(id);
            return r;
        }

        // bp-treedrop 1209 (Civic Plaza 0xF5900032D8AD2250 14/15, round trip 15/14, diff none): the hidden ids at a page-in are the
        // lot vector entries script does not see (§22) less the ones the check already takes out by another rule: an effect
        // (NativeOnlyOut, §104 R1: a WeatherStone's VisualEffect) or a Sim (NativeLessSims). Counted in both, it left the count twice.
        public static Dictionary<ulong, bool> HiddenIds(ulong[] v, int n, Dictionary<ulong, bool> seen, Dictionary<ulong, bool> ruled)
        {
            Dictionary<ulong, bool> r = new Dictionary<ulong, bool>();
            for (int i = 0; i < n && v != null && i < v.Length; i++)
                if (!seen.ContainsKey(v[i]) && !ruled.ContainsKey(v[i])) r[v[i]] = true;
            return r;
        }

        // docs/370 §86: EA's world-start initializer LotManager.CleanupObjectsNotOnLot, one object of a paged-in lot (the initializer
        // ran before the lot was in). Branch order as EA's: an inventory item is put out of the world (kOowStow; a held umbrella
        // stays); a parented object keeps (chair / plant fixup, kOowParented); out of the world: an IDeletedIfOutOfWorldOnLoad
        // object not in an inventory and not interactions-disabled is destroyed (c1205c8 0x6C11001B51A4D8B0: 32 world-file toys);
        // no floor position or a floor on another lot: destroyed unless it may exist off a lot or a Sim holds it. Sims are never
        // page content (a live Sim on the lot): left to EA (its Sim reset branch is not replayed, household rule).
        public const int kOowKeep = 0, kOowStow = 1, kOowParented = 2, kOowDestroy = 3;
        public static int OowCleanup(bool sim, bool inventoryParent, bool heldUmbrella, bool parented, bool outOfWorld, bool deletableOow,
            bool interactionsDisabled, bool inInventory, bool emptyPos, bool otherLot, bool canExistOffLot, bool simHolds)
        {
            if (sim) return kOowKeep;
            if (inventoryParent) return heldUmbrella ? kOowKeep : kOowStow;
            if (parented) return kOowParented;
            if (outOfWorld) return deletableOow && !interactionsDisabled && !inInventory ? kOowDestroy : kOowKeep;
            if (emptyPos) return kOowDestroy;
            if (!otherLot || canExistOffLot || simHolds) return kOowKeep;
            return kOowDestroy;
        }

        // docs/370 §87: the save round trip's census without the objects whose id the other end holds as Sim content (§84): an NPC's
        // trash bag on the floor at the save and in the Sim's hand after the reload is the same object (c1205c11 0x6C11001ADE9027C0)
        public static uint CensusWithout(List<string> classes, List<ulong> ids, List<ulong> simIds, out int moved)
        {
            List<string> keep = new List<string>();
            moved = 0;
            for (int i = 0; i < classes.Count; i++) if (i < ids.Count && simIds.Contains(ids[i])) moved++; else keep.Add(classes[i]);
            return ClassCensus(keep);
        }

        // docs/370 §99: the page-in check's count against the mark. Listed lot content in the global manager (Outside, §94) is not
        // in the native count; a pre-start page-in's layer load puts it in the lot vector (bp c1205d2: 11 lots objects +1, census
        // equal). Count + Outside at both ends, as the round trip does; markOut < 0 (mark not from this session): plain count.
        public static bool PageInCountSame(int count, int outside, int markN, int markOut)
        {
            return markOut < 0 ? count == markN : count + outside == markN + markOut;
        }

        public static bool RoundTripSame(int countA, int heldA, uint censusA, List<string> invA, int countB, int heldB, uint censusB, List<string> invB)
        {
            if (countA - heldA != countB - heldB || censusA != censusB || invA == null || invB == null || invA.Count != invB.Count) return false;
            List<string> a = new List<string>(invA), b = new List<string>(invB);
            a.Sort(string.CompareOrdinal); b.Sort(string.CompareOrdinal);
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // the session's diff classes, most frequent first: "+Stairs@L1 x2,-Mailbox@L0 x1" (ties by name), at most max tokens
        public static string TopTokens(Dictionary<string, int> d, int max)
        {
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>(d);
            l.Sort(delegate(KeyValuePair<string, int> x, KeyValuePair<string, int> y) { return y.Value != x.Value ? y.Value.CompareTo(x.Value) : string.CompareOrdinal(x.Key, y.Key); });
            string r = "";
            for (int i = 0; i < l.Count && i < max; i++) r += (r.Length > 0 ? "," : "") + l[i].Key + " x" + l[i].Value;
            return r.Length > 0 ? r : "none";
        }
        // the one-line end summary of a clouded run (docs/370 §37); the harness digest and the queue regexes read these keys
        public static string Summary(string world, int lots, int equal, int differs, int pending, int kept, int hidden, int twins, int unpaired, string classes)
        {
            return "clouded summary: world=" + world + " lots=" + lots + " equal=" + equal + " differs=" + differs + " pending=" + pending + " kept=" + kept
                + " hidden=" + hidden + " twins=" + twins + " unpaired=" + unpaired + " classes=" + classes;
        }

        // ---- docs/370 §49: root creation detector (cloudedcreatedetect) ----
        // A created object is judged once it is in the world: on a clouded (born, not paging in) lot outside our own page-in /
        // replay / spawn ops = hit; not on a lot, or on a loaded lot = clear; gone or ours = drop; not placed yet = wait (until maxAge).
        public const int kCdWait = 0, kCdDrop = 1, kCdClear = 2, kCdHit = 3;
        public static int CreateVerdict(bool alive, bool own, bool inWorld, ulong lot, bool lotClouded, int age, int maxAge)
        {
            if (!alive || own) return kCdDrop;
            if (!inWorld) return age >= maxAge ? kCdDrop : kCdWait;
            return lot != 0 && lotClouded ? kCdHit : kCdClear;
        }
        // the lot vector check (every creator, native ones included): the native object count of a clouded lot rose since the
        // last look. 0 = nothing to report (first look is the baseline, count same or lower, or only Sims walked on: the
        // must-load scan pages that lot in), 1 = report the new script objects, 2 = report a native-only object
        public static int VectorVerdict(int prev, int now, int newScript, int simsOn)
        {
            if (prev < 0 || now <= prev) return 0;
            if (newScript > 0) return 1;
            return simsOn > 0 ? 0 : 2;
        }
        // frames that are plumbing, not the creator: the create entry points, their EA wrappers and our own hook
        static readonly string[] kCdPlumbing = { "Sims3.SimIFace.Simulator", "Sims3.SimIFace.Objects", "Sims3.Gameplay.GlobalFunctions", "Ts3Fixes." };
        // the creator of an object: the first stack frame (innermost first) below the create plumbing, "Type.Method"; "unknown" when none
        public static string CreatorOf(string[] types, string[] methods)
        {
            for (int i = 0; types != null && i < types.Length; i++)
            {
                string t = types[i];
                if (string.IsNullOrEmpty(t)) continue;
                bool plumbing = false;
                foreach (string p in kCdPlumbing) if (p.EndsWith(".") ? t.StartsWith(p) : t == p) { plumbing = true; break; }
                if (!plumbing) return Tok(t + "." + (methods != null && i < methods.Length ? methods[i] : "?"));
            }
            return "unknown";
        }
        // one token of a log or seen line: whitespace becomes '_', never empty
        public static string Tok(string s)
        {
            if (string.IsNullOrEmpty(s)) return "?";
            char[] c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++) if (char.IsWhiteSpace(c[i]) || c[i] == '|') c[i] = '_';
            return new string(c);
        }
        // light logging: true for the first n sightings of key (then counters only); counts every sighting
        public static bool FirstN(Dictionary<string, int> d, string key, int n)
        {
            int c; d.TryGetValue(key, out c); d[key] = ++c;
            return c <= n;
        }
        public static string CreateKey(string cls, string creator, string path) { return Tok(cls) + " " + Tok(creator) + " " + Tok(path); }
        public static string CreateLine(ulong lot, string cls, string creator, string path, string phase)
        {
            return "clouded-create: lot=0x" + lot.ToString("X16") + " class=" + Tok(cls) + " creator=" + Tok(creator) + " path=" + Tok(path) + " phase=" + Tok(phase);
        }
        // the summary line (world-load end, every 10 min, world quit); the queue's soft gate reads it
        public static string CreateSummary(string when, int total, int keys, int lots, int pageIns, int pending, int dropped, string top)
        {
            return "clouded-create: summary when=" + Tok(when) + " total=" + total + " keys=" + keys + " lots=" + lots + " pageins=" + pageIns
                + " pending=" + pending + " dropped=" + dropped + " top=" + top;
        }

        // docs/370 §14: a paged-in lot is checked once its objects finished script init (the host's next simulate pass): at least
        // two passes, and lot queries see as many objects as the native lot list holds; after kCheckMaxPasses it is checked anyway
        public const int kCheckMaxPasses = 60;
        public static bool CheckReady(int passes, int visible, int native)
        {
            return passes >= kCheckMaxPasses || (passes >= 2 && visible >= native);
        }

        // docs/370 sec. 233: may EA's Lot.EnsureLotObjects run on a paged-in lot? It counts with the lot query, which lists only objects
        // whose script has started: one it cannot see is not missing, and it would make a second mailbox / trash can beside it.
        // Ready = every object of the lot's own list that has or gets a script is listed, and the list holds no more script-less
        // objects (effects and recorded transients left out by the caller) than the mark did (markNoScript < 0: no mark in this
        // session, none allowed). Pending = start-ups still queued. Unbound = objects whose script never came (a save-load bind
        // that found no reader, sec. 189). Neither is "missing": the lot stays loaded and is asked again.
        public const int kEnsureReady = 0, kEnsurePending = 1, kEnsureUnbound = 2;
        public static int EnsureState(int visible, int scripted, int noScript, int markNoScript)
        {
            if (visible < scripted) return kEnsurePending;
            return noScript > (markNoScript < 0 ? 0 : markNoScript) ? kEnsureUnbound : kEnsureReady;
        }
        // docs/handoff/born-lists-restart-1230: the script-less count rides in ext bits 23-30 of the lot's row (native stores ext as given),
        // so it survives a restart and a save load. 0 = unknown (older files), else count + 1; a count past 253 is unknown.
        // On a kRowCwt row those bits are lot cost: never written, always read as unknown.
        public const int kExtEnsureShift = 23;
        public const uint kExtEnsureMask = 0xFFu << kExtEnsureShift;
        public static uint EnsurePack(uint ext, int noScript)
        {
            if ((ext & kExtRowCwt) != 0) return ext;
            return (ext & ~kExtEnsureMask) | (noScript < 0 || noScript > 253 ? 0u : (uint)(noScript + 1) << kExtEnsureShift);
        }
        public static int EnsureRead(uint ext) { return (ext & kExtRowCwt) != 0 ? -1 : (int)((ext & kExtEnsureMask) >> kExtEnsureShift) - 1; }
        public static string EnsureName(int st) { return st == kEnsureReady ? "ready" : st == kEnsurePending ? "pending" : "unbound"; }
        public const int kEnsureLateEvery = 60;   // steps between two looks at the held lots (a save looks at once)

        // rc1219 C2: a born page-in whose objects are all still proxy-less passes CheckReady (CbStarted drops them from nat) and was
        // judged before EA's start-up made its own objects (SoilAutoPlant plant + seed: rc=-21 short). Before its replay the check
        // holds while the ensure state is unbound, up to the ceiling; a lot still held then is judged by CbEnsureLate once EA's
        // ensure ran, after kJudgeLateLooks looks anyway, or at once when a save is writing
        // mutant: ["hold: held after the replay","!replayed && passes < ceiling && ensureState == kEnsureUnbound","passes < ceiling && ensureState == kEnsureUnbound"]
        // mutant: ["hold: no ceiling","!replayed && passes < ceiling && ensureState == kEnsureUnbound","!replayed && ensureState == kEnsureUnbound"]
        // mutant: ["hold: ceiling off by one","passes < ceiling && ensureState == kEnsureUnbound","passes <= ceiling && ensureState == kEnsureUnbound"]
        // mutant: ["hold: ready held too","passes < ceiling && ensureState == kEnsureUnbound","passes < ceiling && ensureState != kEnsurePending"]
        // mutant: ["hold: pending held too","passes < ceiling && ensureState == kEnsureUnbound","passes < ceiling && ensureState != kEnsureReady"]
        // mutant: ["hold: never","!replayed && passes < ceiling && ensureState == kEnsureUnbound","false"]
        public static bool CheckHoldUnbound(bool replayed, int passes, int ensureState, int ceiling)
        {
            return !replayed && passes < ceiling && ensureState == kEnsureUnbound;
        }
        // [Clouded] UnboundHoldSteps: op 0x20200 bits (0-11 value, 12 answered); household or unknown lots keep the 60
        // mutant: ["ceiling: no answer","(bits & 0x1000) == 0 || !npcLot","!npcLot"]
        // mutant: ["ceiling: household held longer","(bits & 0x1000) == 0 || !npcLot","(bits & 0x1000) == 0"]
        // mutant: ["ceiling: no low clamp","Math.Max(kCheckMaxPasses, Math.Min(600, bits & 0xFFF))","Math.Min(600, bits & 0xFFF)"]
        // mutant: ["ceiling: no high clamp","Math.Max(kCheckMaxPasses, Math.Min(600, bits & 0xFFF))","Math.Max(kCheckMaxPasses, bits & 0xFFF)"]
        public static int HoldCeiling(int bits, bool npcLot)
        {
            return (bits & 0x1000) == 0 || !npcLot ? kCheckMaxPasses : Math.Max(kCheckMaxPasses, Math.Min(600, bits & 0xFFF));
        }
        // the hold-end line's lastbound: the age at the last look whose unbound count was lower than the look before
        // mutant: ["lastbound: first look counts","prevNs >= 0 && ns < prevNs","ns != prevNs"]
        // mutant: ["lastbound: never","prevNs >= 0 && ns < prevNs","false"]
        public static int LastBound(int prevNs, int ns, int age, int last) { return prevNs >= 0 && ns < prevNs ? age : last; }
        public const int kJudgeLateLooks = 5;
        // mutant: ["judge: waits for the looks only","return ensured || saving || looks >= kJudgeLateLooks;","return ensured || looks >= kJudgeLateLooks;"]
        // mutant: ["judge: ensured waits","return ensured || saving || looks >= kJudgeLateLooks;","return saving || looks >= kJudgeLateLooks;"]
        // mutant: ["judge: no looks cap","return ensured || saving || looks >= kJudgeLateLooks;","return ensured || saving;"]
        // mutant: ["judge: looks cap off by one","return ensured || saving || looks >= kJudgeLateLooks;","return ensured || saving || looks > kJudgeLateLooks;"]
        // mutant: ["judge: always","return ensured || saving || looks >= kJudgeLateLooks;","return true;"]
        public static bool JudgeDue(bool ensured, bool saving, int looks) { return ensured || saving || looks >= kJudgeLateLooks; }

        // docs/370 §30: after the world-start replay destroyed the lot's world-builder data objects, the check waits until none is
        // left on the lot (a destroy leaves the lot list a few passes later; rerun3 read `diff extra WorldBuilderDataObject` at
        // passes=6, none at 61); after 2 x kCheckMaxPasses it is checked anyway (fails closed as differs)
        // §41.6 (gapbc BP: 5 lots read differs with one replayed data object still on the lot at 2x the cap, gone by the round
        // trip): wait longer; at the ceiling the caller logs wbd-pending, not differs
        public const int kWbdMaxPasses = 10 * kCheckMaxPasses;

        // docs/370 §168: a data object left on a replayed lot goes when this lot's page-in made it (origin known: not in the world
        // when the page-in started, not a §141 re-cloud keep), whatever the count; never one that was there before. Origin unknown
        // (no start set): today's strict rule, only when the lot's surplus over its mark is exactly its data objects.
        public static bool WbdLateKill(bool originKnown, bool madeByPageIn, bool countIsSurplus)
        {
            return originKnown ? madeByPageIn : countIsSurplus;
        }

        // docs/370 §168: an object whose EA owner lot (GameObject.mOwnerLot, persisted, set at its first lot) is another lot is
        // foreign to this lot's census (an NPC's car parked on a park): out of count, census and worth at every end, as §143 Sim-held.
        // Owner lot unknown or the same lot: counted. Owner lot of the active household, or any household while the active one is
        // unknown outside Play Flow: counted (strict).
        public static bool ForeignOwnedOut(bool ownerKnown, bool ownerIsOtherLot, bool ownerHouseholdExempt)
        {
            return ownerKnown && ownerIsOtherLot && !ownerHouseholdExempt;
        }
        // docs/2016, the hold while cloudedleftovers is off: an object standing on a lot is a household thing. No owner lot: unknown, so
        // household. Owned by the lot it stands on: no. Owner lot with a household: the active one, or any while the active one is unknown.
        // Owner lot without one: an empty home (the household may have moved out of it) or a property the household bought.
        public static bool OwnedHold(bool ownerKnown, bool onOwnerLot, bool ownerHasHousehold, bool activeKnown, bool ownerActive, bool ownerIsHome, bool ownerBought)
        {
            if (!ownerKnown) return true;
            if (onOwnerLot) return false;
            if (ownerHasHousehold) return !activeKnown || ownerActive;
            return ownerIsHome || ownerBought;
        }
        // docs/2016 part 2, objects EA says belong to the lot they are on, when a household Sim leaves it. seen: the lot was read when the
        // first one came; then what was not there is the household's. Not seen: anything a Sim can carry. A spawner's find is nobody's.
        public static bool MadeHere(bool seen, bool wasThere, bool carriable, bool spawned)
        {
            if (spawned) return false;
            return seen ? !wasThere : carriable;
        }
        // no whole record from the save's sidecar: a carriable thing of the lot may be the household's. A shelf's books come with the shelf.
        public static bool UnknownOrigin(bool recordWhole, bool carriable, bool onShelf, bool spawned) { return !recordWhole && carriable && !onShelf && !spawned; }
        // a grave of the household: a Sim who died on the lot leaves one whose owner lot is that lot (Urnstone.mOriginalHouseholdId, 0 = none)
        public static bool GraveHold(bool activeKnown, ulong original, ulong active) { return original != 0 && (!activeKnown || original == active); }
        // docs/2016 census (CloudedOwnedHoldCheck "census"): why a household thing holds its lot; kOwnNone = it does not
        public const int kOwnNone = 0, kOwnGrave = 1, kOwnRecorded = 2, kOwnHouseholdOwner = 3, kOwnReasons = 4;
        public static string OwnReasonName(int r)
        {
            switch (r)
            {
                case kOwnGrave: return "grave";
                case kOwnRecorded: return "recorded";
                case kOwnHouseholdOwner: return "household-owner";
                default: return "none";
            }
        }
        // the take-out's cleared answers hold only for the record and the active household they were asked against (audit 1222 G2-5)
        public static bool OhStale(long seenGen, long gen, ulong seenHousehold, ulong household) { return seenGen != gen || seenHousehold != household; }
        // the census of one world, one line each, no object ids. lots = the lots of other households and community lots; out = clouded;
        // held = in, with a thing of the household; whole = in, with none (it could go whole); perReason[r] = the held lots with a thing of
        // reason r (a lot counts once per reason it has, so the reason lines may sum to more than held)
        public static List<string> OwnCensusLines(string world, int lots, int community, int lotsOut, int held, int heldCommunity, int whole, int[] perReason)
        {
            string w = "ownedhold census world=" + world + " ";
            List<string> r = new List<string>();
            r.Add(w + "lots=" + lots);
            r.Add(w + "community lots=" + community);
            r.Add(w + "lots out=" + lotsOut);
            r.Add(w + "lots held=" + held + " community=" + heldCommunity);
            r.Add(w + "lots whole=" + whole);
            for (int i = kOwnGrave; i < kOwnReasons; i++) r.Add(w + "reason " + OwnReasonName(i) + " lots=" + (perReason != null && i < perReason.Length ? perReason[i] : 0));
            return r;
        }
        public static bool CheckAfterReplay(int passes, int dataObjectsLeft)
        {
            return dataObjectsLeft <= 0 || passes >= kWbdMaxPasses;
        }

        // docs/370 §146: a pre-start page-in (venue arrival during the world load, §92) is checked only after EA's world start
        // (WorldBuilderData.StartupComplete) ran on it: before that the world file's own WorldBuilderDataObject is still in the lot
        // vector with no script proxy, so the data-object wait cannot see it and the count reads N+1/N (r1f bp: 12 lots, passes=5).
        // With the StartupComplete hook in, held until world start, at most kPreStartHoldMaxUs from the first hold (crash-guard
        // ceiling): a pass is one frame, and the load frames ran out the old 600-pass cap minutes before world start (1208o bp
        // treededupe: all 15 pre-start lots `held=600 started=False`, world start ~190 log lines later). Hook missing: at most
        // kWbdMaxPasses passes, then checked as before.
        public const long kPreStartHoldMaxUs = 15L * 60 * 1000 * 1000;
        public static bool PreStartHold(bool preStart, bool worldStarted, bool hookIn, int held, long heldUs)
        {
            if (!preStart || worldStarted) return false;
            return hookIn ? heldUs < kPreStartHoldMaxUs : held < kWbdMaxPasses;
        }

        // docs/370 §53 S3: before EA's save call a normal save waits (one frame per step) while page-in checks are pending, up to
        // kSaveDrainFrames; travel saves never wait (CbStep stands still while travelling). What is left then is forced: each
        // pending check on a lot still in the world that has not had its replay gets it now, then the data-object sweep.
        public const int kSaveDrainFrames = 3 * kCheckMaxPasses;
        public static bool SaveDrainMore(bool travel, int pending, int frames)
        {
            return !travel && pending > 0 && frames < kSaveDrainFrames;
        }
        public static bool SaveForceReplay(bool lotInWorld, bool replayed)
        {
            return lotInWorld && !replayed;
        }

        // DiagLine keeps 470 chars (UserDiag.cs): rerun5's BP "mark blockers" line lost its sole-blocker tail at 470, so long
        // lines go out in pieces, each after the first marked "+ " (docs/370 §23)
        public const int kDiagMax = 470;
        public static List<string> DiagPieces(string s, int max)
        {
            List<string> r = new List<string>();
            int step = max - 2;
            r.Add(s.Length <= max ? s : s.Substring(0, max));
            for (int i = max; i < s.Length; i += step) r.Add("+ " + s.Substring(i, Math.Min(step, s.Length - i)));
            return r;
        }

        // sorted "Class xN" list for the diag lines (count or census differs: which classes)
        public static string ClassList(List<string> classes)
        {
            List<string> l = new List<string>(classes);
            l.Sort(string.CompareOrdinal);
            string r = "";
            for (int i = 0; i < l.Count; )
            {
                int j = i;
                while (j < l.Count && l[j] == l[i]) j++;
                r += (r.Length > 0 ? "," : "") + l[i].Substring(l[i].LastIndexOf('.') + 1) + (j - i > 1 ? "x" + (j - i) : "");
                i = j;
            }
            return r;
        }
    }

    // docs/370 §52 kCloudedReaderProxy: pure rules of the reader proxy (no game types; tools/selftest/cloudedcensus compiles it).
    // A lot whose only pins are reader families served here is born with no object at all (no keep rows); the readers outside
    // the lot get their answer from an early page-in that finishes before the reader runs.
    public static class CloudedReaderProxyCore
    {
        public const uint kFlagProxy = CloudedCore.kFlagProxy;   // 32, mark row: born under the reader proxy (native CL_PROXY); live due rules apply

        // pin keys served by the proxy (CloudedCensus CldHookPin keys / OwnableHold reasons). Everything else still pins.
        // "vehicle owned elsewhere" and "preferred vehicle" are not served: their reader is a Sim that is not a resident.
        public static bool Served(string pinKey)
        {
            return pinKey == "rabbit hole" || pinKey == "role giver" || pinKey == "resident vehicle" || pinKey == "BuildableShell";
        }

        // the lot may be born under the proxy: at least one served pin and no other pin
        public static bool ProxyLot(string[] pins)
        {
            if (pins == null || pins.Length == 0) return false;
            foreach (string p in pins) if (p == null || !Served(p)) return false;
            return true;
        }

        // Minutes until a daily window starting at startHour (0..24), from now (hour of day, 0..24). 0 inside [start, end).
        public static double MinutesUntil(double nowHour, double startHour, double endHour)
        {
            if (nowHour < 0 || nowHour >= 24 || startHour < 0 || startHour > 24) return double.MaxValue;
            if (InWindow(nowHour, startHour, endHour)) return 0;
            double d = startHour - nowHour;
            if (d < 0) d += 24;
            return d * 60.0;
        }

        public static bool InWindow(double h, double start, double end)
        {
            if (start == end) return false;
            return start < end ? h >= start && h < end : h >= start || h < end;   // a window over midnight
        }

        // the window is due for a page-in: it starts within lead sim-minutes, or is running. lead covers the reader's own look-ahead
        // (the commute start before work, the role manager's period) plus one simulate pass of script init.
        public static bool Due(double nowHour, double startHour, double endHour, double leadMinutes)
        {
            return MinutesUntil(nowHour, startHour, endHour) <= leadMinutes;
        }

        // the mark row's record (flag bits 6..22, docs/370 §55; native stores every non-native bit as given): families served on the lot + one daily role window
        public const uint kPxRabbitHole = 64, kPxRoleGiver = 128, kPxVehicle = 256;
        public const double kRoleLeadMinutes = 150;   // >= one page-in + script init; EA's fill pass runs every >= 120 sim-min
        const int kStartShift = 9, kEndShift = 16;   // §55: kinds 6-8 (kFlagProxyKinds), start 9-15 (kFlagProxyWStart), end 16-22 (kFlagProxyWEnd)
        const uint kQ = 0x7F;

        // quarter hours, start rounded down, end rounded up plus one quarter (EA's IsTimeBetweenTimes end bound): a superset
        public static uint EncodeWindow(double start, double end)
        {
            uint s = (uint)Math.Max(0, Math.Min(96, Math.Floor(start * 4))), e = (uint)Math.Max(0, Math.Min(96, Math.Ceiling(end * 4) + 1));
            return (s & kQ) << kStartShift | (e & kQ) << kEndShift;
        }
        public static double WindowStart(uint flags) { return ((flags >> kStartShift) & kQ) / 4.0; }
        public static double WindowEnd(uint flags) { return ((flags >> kEndShift) & kQ) / 4.0; }

        // one daily window [s, e) (over midnight allowed) covering every window [starts[i], ends[i]); false = none short of the
        // whole day, or a bad / empty window (the lot keeps its pin)
        public static bool Cover(double[] starts, double[] ends, out double s, out double e)
        {
            s = e = 0;
            if (starts == null || ends == null || starts.Length == 0 || starts.Length != ends.Length) return false;
            double minS = 24, maxE = 0, maxWrapE = -1;
            for (int i = 0; i < starts.Length; i++)
            {
                double a = starts[i], b = ends[i];
                if (!(a >= 0 && a <= 24 && b >= 0 && b <= 24) || a == b) return false;
                minS = Math.Min(minS, a);
                if (a > b) maxWrapE = Math.Max(maxWrapE, b); else maxE = Math.Max(maxE, b);
            }
            s = minS;
            if (maxWrapE < 0) { e = maxE; return true; }
            e = maxWrapE;   // every window lies in [minS, 24) or [0, maxWrapE)
            return e < s;
        }
    }
}
