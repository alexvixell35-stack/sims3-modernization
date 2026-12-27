using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Internal calls of ts3native clouded.cpp ([Clouded] Born, docs/370 P2). u64 lot ids as (low, high). Call none of them
    // before viewer code 38 answers 1 (CloudedNative is registered then).
    public static class CloudedNative
    {
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Version();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Count();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern ulong Id(int i);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint Expect(uint lo, uint hi, int what);   // 0 count, 1 census, 2 worth, 3 flags, 4 defer bits, 5 ext (docs/370 §55)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int PageIn(uint lo, uint hi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Done(uint lo, uint hi, int rc, int censusOk);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Mark(int op, uint lo, uint hi, uint count, uint census, uint worth, uint flags);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int MarkExt(uint lo, uint hi, uint ext);   // docs/370 §55: ext word of a row Mark(1) added
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void Clock(uint gLo, uint gHi, uint tLo, uint tHi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Open(string world, uint gLo, uint gHi, uint tLo, uint tHi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Quit();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int LotCount(uint lo, uint hi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern void Log(string line);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Seen(string line);   // docs/370 §49: lw/clouded/clouded-create-seen.txt, deduplicated (0 added, 1 had it)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint ListRow(uint lo, uint hi, int what);   // skip-list row (0 count, 1 census, 2 worth, 3 flags, 5 ext, docs/370 §55); ~0 = none
        // re-cloud (docs/370 §75, CloudedRecloud.cs): page-out begin (0 ok, -1..-8 refused, <= -9 fail, -99 fault), write
        // (0 ok, -20 cycle not ended, -99 fault), abort, lot vector object by index, imposter byte (0 save, 1 restore),
        // row state (-1 no row, else flags: 8 page row, 16 same)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int OutBegin(uint lo, uint hi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int OutWrite(int objectCount, uint census, int same);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int OutAbort();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern ulong LotObject(uint lo, uint hi, int index);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Imposter(uint lo, uint hi, int op);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int PagedState(uint lo, uint hi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Reserve(int op, uint lo, uint hi);   // docs/370 §65.8 id reserve + page-in remap pairs (ops in clouded.cpp)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int Rng(int op);   // docs/370 sec. 69.4: script RNG 0 usable, 1 save, 2 restore (1 = ok)
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint RhRec(int i, int what);   // docs/370 sec. 69: rabbit-hole record i (i < 0 = count; 0/1 lot, 2..9 v0..v7)
        // docs/370 §70.5: the mark's adventure keys ('t' lines of the skip list): add one (after its row), count / ids (0 lot, 1 object) / chars of the list's
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int MarkKey(string key, uint lo, uint hi, uint objLo, uint objHi);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int AdvKeyCount();
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern ulong AdvKeyId(int i, int what);
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int AdvKeyChar(int i, int j);   // skip-list row (0 count, 1 census, 2 worth, 3 flags, 5 ext, docs/370 §55); ~0 = none
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int ScriptPairs();   // docs/370 §64.5: (id, stream index) pairs of the last page-in; -1 off, -2 refill, -3 page file
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern uint ScriptPair(int i, int what);   // 0 id lo, 1 id hi, 2 stream index
    }

    // cloudedborn (docs/370 P2 managed half; tuning kCloudedBorn, vacant homes later only with kCloudedVacant; both off).
    // - Mark: after a first-visit load (a new game from a .world file) with no born set, the skip list of the world file:
    //   every lot CloudedCore.Decide finds cloudable on its lot facts (household, camera and active-lot facts are decided
    //   live at each load), with its vanilla object count, class census and worth. The next new game on that world file
    //   skips those lots at load (native), and this file pages them back in.
    // - Live: once a second every born lot is re-decided on live facts; a must-load lot (household home / property / near,
    //   active, a Sim on it or referring to it, a role / situation / service, camera near, unknown scope, no active
    //   household) pages in at once, one per frame. Unknown scope counts as household.
    // - Fill: the rest page in nearest the camera first, only in live mode, unpaused, and only from a light tick's slack
    //   (CloudedCore.SlackStep: 33 ms target, 8 ms cap per tick, nothing in heavy ticks).
    // - First (Rodney 2026-12-04: real estate, move-in and Edit Town force a lot to load first): Edit Town pages every born
    //   lot in, Play Flow every vacant one; pre-hooks page in before EA reads the lot: Lot.MoveIn (any move-in, player or
    //   NPC), LotManager.SelectRandomLotForNPCMoveIn (the NPC pick: its predicates read beds and worth), RealEstateManager
    //   .ChooseLot (purchase prices), MovingDialog.Show (the player's move dialog lists lots with prices).
    // - Every page-in: Done at once; once the objects finished script init (next simulate pass, docs/370 §14) EnsureLotObjects,
    //   Recompute as Atlas, and the census check (native object count, class census, worth vs the mark).
    // The born set lives in ts3native (skip list, save manifest sidecar; never inside the .sims3). With born lots present the
    // fill runs whatever the switch says: a lot is never left empty. Counters [1952] marks, [1953] page-ins ok, [1954]
    // page-ins failed, [1955] refills, [1956] forced-first loads (real estate, move-in, Edit Town, Play Flow), [1957]
    // manifests read, [1958] unknown-scope page-ins, [1959] census differs, [1960] situations created on a pending lot (docs/370 12.3),
    // [1961] EnsureLotObjects placeholders removed before a page-in (docs/370 §13).
    public static partial class Fixes
    {
        static bool sCbNative, sCbChecked;
        static int sCbTaskEp = -1;   // the world epoch the live clouded task serves (-1 none)
        static bool sCbHold;   // harness "hold": no background fill until the world ends (save mid-fill test); must-loads still run
        static int sCbEpoch;
        static double sCbBank;
        static readonly Dictionary<ulong, long> sCbBackoff = new Dictionary<ulong, long>();   // lot -> retry time (us)
        static readonly Dictionary<ulong, int> sCbFails = new Dictionary<ulong, int>();
        static readonly Dictionary<ulong, int[]> sCbSettle = new Dictionary<ulong, int[]>();   // lot -> {uncounted settle tries, first lag kind} (docs/370 §58)
        static readonly List<KeyValuePair<ulong, int>> sCbMust = new List<KeyValuePair<ulong, int>>();   // lot, must-load reason
        static long sCbNow, sCbNextScan;
        static string sCbMarkedWorld;   // the world this session's mark ran for (harness markworld / markforce)
        static bool sCbMarkPending;   // world loaded with no list: mark after EA's WorldBuilderData.StartupComplete (docs/370 §28)
        static uint sCbLastUs;

        static bool CbVacantOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedVacant; }
        static bool CbOwnablesOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedOwnables; }   // docs/370 sec. 50
        static bool CbKeepOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedKeepObjects; }
        // docs/370 §63 sub-switches (default off; each needs cloudedborn)
        static bool CbFutureReplaysOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedFutureReplays; }
        static bool CbHorseJumpOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedHorseJump; }
        // vacation spawner lots are born without their spawners; EA's pre-spawn runs per lot at page-in (CbVacationPreSpawn,
        // random-equal: Rodney 2026-12-05, EA's own draws, not vanilla's sequence)
        static bool CbSpawnersOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedSpawners && GameUtils.IsOnVacation(); }

        // docs/370 sec. 56: a kept kind = a RabbitHole or an IRoleGiver of EA's own assemblies whose class reads no other lot object
        static bool CbKeepKind(GameObject g)
        {
            if (Array.IndexOf(kCldGameplay, g.GetType().Assembly.GetName().Name) < 0) return false;
            if (!CbKeepOn() || !(g is RabbitHole || g is Sims3.Gameplay.Interfaces.IRoleGiver)) return false;
            for (Type t = g.GetType(); t != null && t != typeof(object); t = t.BaseType) if (CloudedCore.KeepNeedsOthers(t.Name)) return false;
            return true;
        }

        // the lot's cloud ids (every object outside the keep set) when the lot can be born with its kept objects, else null.
        // Objects the lot query does not return (combo rabbit-hole parts, world-file door jigs) are on no list: they load.
        static List<ObjectGuid> CbKeepCloud(Lot lot, bool wbKnown, bool spawnerQuiet)
        {
            List<GameObject> objs = new List<GameObject>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !(g is Sim)) objs.Add(g);
            int n = objs.Count;
            int[] parent = new int[n];
            bool[] kind = new bool[n], pins = new bool[n];
            sCldLiftWb = wbKnown ? 1 : 0; sCldLiftSpawner = spawnerQuiet ? 1 : 0;
            try
            {
                for (int i = 0; i < n; i++)
                {
                    GameObject g = objs[i];
                    string key;
                    pins[i] = CldHookPin(g, false, out key) != null;   // no apartment-unit lift on a keep lot (shell pins stay: conservative)
                    kind[i] = CbKeepKind(g);
                    GameObject p = g.Parent as GameObject;
                    int at = p == null ? -1 : objs.IndexOf(p);
                    parent[i] = g.Parent == null ? -1 : at >= 0 ? at : -2;   // a parent off the lot (or not a GameObject): -2
                }
            }
            finally { sCldLiftWb = sCldLiftSpawner = -1; }
            bool[] keep = CloudedCore.KeepPlan(parent, kind, pins);
            if (keep == null) return null;
            List<ObjectGuid> cloud = new List<ObjectGuid>();
            for (int i = 0; i < n; i++) if (!keep[i]) cloud.Add(objs[i].ObjectId);
            return cloud;
        }

        static void ApplyCloudedBorn()
        {
            World.OnWorldLoadFinishedEventHandler -= CbWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += CbWorldLoaded;
            World.OnWorldQuitEventHandler -= CbWorldQuit;
            World.OnWorldQuitEventHandler += CbWorldQuit;
            LoadSaveManager.ObjectGroupLoaded -= BsGroupLoaded;   // docs/370 §64.5: the capture sentinel rides in the world-file reader
            LoadSaveManager.ObjectGroupLoaded += BsGroupLoaded;
            Patch(typeof(Lot), "MoveIn", new Type[] { typeof(Household), typeof(bool) }, typeof(CbLotHook), "MoveInHook", "MoveInOrig");
            Patch(typeof(Lot), "MoveOut", new Type[] { typeof(Household) }, typeof(CbLotHook), "MoveOutHook", "MoveOutOrig");
            Patch(typeof(LotManager), "SelectRandomLotForNPCMoveIn", typeof(CbHooks), "NpcPickHook", "NpcPickOrig");
            Patch(typeof(RealEstateManager), "ChooseLot", typeof(CbHooks), "ChooseLotHook", "ChooseLotOrig");
            Patch(typeof(Sims3.Gameplay.UI.MovingDialog), "Show", typeof(CbHooks), "MovingShowHook", "MovingShowOrig");
            Patch(typeof(Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData), "StartupComplete", typeof(CbHooks), "WbCompleteHook", "WbCompleteOrig");
            ApplyCloudedIdentity();   // docs/370 §65.7: urn lookups serve held descriptions, only with kCloudedStableIds
            ApplyCloudedTimeStatue();   // docs/370 §72 (CloudedTimeStatue.cs), inert while kCloudedTimeStatue is off
            ApplyCloudedWorldTypes();   // lever 3 (CloudedWorldTypes.cs): CauseEffectService arrival-pass read hook, inert while kCloudedWorldTypes is off
            ApplyCloudedVenueType();   // docs/370 §60 B3
            // docs/370 §60 B4: EA's required-venue placement writes a venue onto a target lot; a born target would get the venue while
            // its own layer is still to page in, so the targets page in first (new game: PlayFlowState; old save: the wizard)
            Patch(typeof(InWorldSubState), "PlaceRequiredEPVenues", typeof(CbEpVenueHook), "RequiredHook", "RequiredOrig");
            Patch(typeof(InWorldSubState), "PlaceLotWizardCheck", typeof(CbEpVenueHook), "WizardHook", "WizardOrig");
            ApplyCloudedTomb();        // docs/370 §60 B2
            ApplyCloudedAdvKeys();     // docs/370 §70.4 (CloudedSpecial.cs): pre-hooks on EA's AdventureKeys readers, inert without kExtAdvKeys rows
            ApplyCloudedWeatherStone();   // docs/370 §63
            ApplyCloudedShell();          // docs/370 §63
            Patch(typeof(Sims3.Gameplay.Objects.Miscellaneous.TreasureChestEP10), "OnHouseholdChanged", typeof(CbChestHooks), "SelHook", "SelOrig");   // docs/370 B1 (section 48)
            Patch(typeof(Lot), "UpdateVirtualResidentialSlots", typeof(CbAptHooks), "SlotsHook", "SlotsOrig");   // docs/370 B2 (section 48)
            Patch(typeof(Lot), "AssignNPCDoors", typeof(CbAptHooks), "DoorsHook", "DoorsOrig");
            Patch(typeof(Lot), "GetAssociatedNPCDoor", typeof(CbAptHooks), "DoorOfHook", "DoorOfOrig");
            // docs/370 §53: food trucks (no Sim, so no Sim destination page-in) read the destination lot's parking after the drive
            Patch(typeof(Sims3.Gameplay.Objects.Vehicles.FoodTruckBase), "OneShotRouteToLot", Type.EmptyTypes, typeof(CbTruckHook), "RouteHook", "RouteOrig");
            Patch(typeof(Sims3.Gameplay.Objects.Vehicles.IceCreamTruck), "OneShotRouteToLot", Type.EmptyTypes, typeof(CbTruckHook), "IceHook", "IceOrig");
            // §53 S3: every save path (menu, sync callers, autosave mods, travel) passes one of EA's two static save calls
            Patch(typeof(LoadSaveManager), "SaveGame", new Type[] { typeof(LoadSaveFileInfo), typeof(bool) }, typeof(CbSaveHook), "SaveGameHook", "SaveGameOrig");
            Patch(typeof(LoadSaveManager), "SaveTravel", Type.EmptyTypes, typeof(CbSaveHook), "SaveTravelHook", "SaveTravelOrig");
        }

        // native first: CloudedNative is registered only when [Clouded] Born=1 went live
        static bool CbLive()
        {
            if (!sCbChecked) { sCbChecked = true; try { sCbNative = ViewerSend(38, 0) && CloudedNative.Version() >= 1; } catch (Exception) { sCbNative = false; } }
            return sCbNative;
        }

        static int CbCount() { try { return CbLive() ? CloudedNative.Count() : -1; } catch (Exception) { return -1; } }
        static uint Lo(ulong v) { return (uint)v; }
        static uint Hi(ulong v) { return (uint)(v >> 32); }

        static void CbClock()
        {
            ulong g = 0; long t = 0;
            try { g = LoadSaveManager.GetCurrentGameGuid(); t = SimClock.CurrentTicks; } catch (Exception) { }
            CloudedNative.Clock(Lo(g), Hi(g), Lo((ulong)t), Hi((ulong)t));
        }

        static void CbWorldLoaded(object sender, EventArgs e)
        {
            SsfWorldLoaded();   // docs/2074 (SaveStaleFlag1216.cs)
            sCbChecked = false; sCbMarkedWorld = null; SpTravelHook();
            RcWorldLoaded();   // re-cloud (CloudedRecloud.cs): this world's state starts empty
            if (!CbLive()) return;
            sCbEpoch++; sCbBornT0 = -1; sCbHold = false; sCbFreezeChecks = false; sCbBank = 0; sCbBackoff.Clear(); sCbFails.Clear(); sCbSettle.Clear(); sCbMust.Clear(); sCbSeenSit.Clear(); sCbChecks.Clear(); sCbKept.Clear(); sCbHidden.Clear(); sCbArch.Clear(); sCbHhBorn.Clear(); sCbWbdOurs.Clear(); sCbWbdForeign.Clear(); sCbNextScan = 0; UdReset(); CbChestReset(); ScReset();
            int n = -1;
            try
            {
                ulong g = LoadSaveManager.GetCurrentGameGuid(); long t = SimClock.CurrentTicks;
                n = CloudedNative.Open(GameUtils.GetCurrentWorld().ToString(), Lo(g), Hi(g), Lo((ulong)t), Hi((ulong)t));
                CiResWorld(n > 0);   // docs/370 §65.8: native id reserve starts empty, born lots' mark ids go in
                if (n > 0 && !GameStates.IsNewGame) PatchCounters()[1957]++;
                if (n > 0 && GameStates.IsNewGame) sCbBornT0 = t;
                CbAdvKeysLoad(n);   // §70.5 the mark's adventure keys, seeded before any opportunity runs   // §54: a new game's born lots are born from this load (a save's: since its day 0)
                // docs/370 §28: this event runs before InWorldState.Startup's PostWorldInitializers (EA's ToInWorldState queues the
                // state change from it), so HasData is not known yet; the mark runs at the end of WorldBuilderData.StartupComplete
                sCbMarkPending = n == 0 && ShortcutOn("cloudedborn");
                BsWorldLoaded(n);   // docs/370 §64.5: held world-file script state kept (new game) or dropped; orphan alarms parked
                BuWorldLoaded(n);   // docs/370 §71.4: world-file urns stranded on born lots parked (kCloudedBornUrns)
            }
            catch (Exception x) { ShortcutLog("cloudedborn: world load threw " + x.GetType().Name + ": " + x.Message); }
            sCbVenueSet = 0;
            CbActiveLotLine("world-load");   // I-660-53
            string wl = "cloudedborn: world " + GameUtils.GetCurrentWorld() + " born lots " + n + " switch " + ShortcutOn("cloudedborn") + " vacant " + CbVacantOn();
            ShortcutLog(wl);
            DiagLine(wl);  // ts3native.log (the ring keeps 40 lines)
            CbEnsureTask();
        }

        // one task per world epoch; also called when a harness re-cloud is queued (a task that ended must not strand it)
        static bool CbEnsureTask()
        {
            if (!RecloudCore.TaskNeeded(sCbTaskEp, sCbEpoch, CbLive())) return sCbTaskEp == sCbEpoch;
            sCbTaskEp = sCbEpoch;
            Simulator.AddObject(new CbTask(sCbEpoch));   // R3 (docs/370 §66): the epoch is fixed at creation
            return true;
        }

        static void CbWorldQuit(object sender, EventArgs e)
        {
            sCbEpoch++; sCbHold = false; sCbFreezeChecks = false; sCbWbData = -1; sCbMarkPending = false; UdReset(); RhReset();
            RcWorldQuit(); ScReset(); sSpRecs.Clear(); BuReset(); BsReset();
            if (!CbLive()) return;
            CdQuit();
            CiResWorld(false);   // docs/370 §65.8
            try { CloudedNative.Quit(); } catch (Exception) { }
            sCbMust.Clear(); sCbSeenSit.Clear(); sCbChecks.Clear();
        }

        // the skip list of this world file (native refuses a save load: no world-file source)
        static void CbMark()
        {
            Lot first = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot) { first = l; break; }
            if (first == null || CloudedNative.Mark(0, Lo(first.LotId), Hi(first.LotId), 0, 0, 0, 0) != 0) return;
            sCbBornT0 = SimClock.CurrentTicks;   // §43.6: lots marked now are born from this clock on
            sCbMarkClasses.Clear(); sCbMarkLv.Clear(); CiMarkClear();
            sCbSumKept = sCbSumHidden = sCbSumTwins = sCbSumUnpaired = sCbSumKeepLots = sCbSumProxy = 0; sCbSumClasses.Clear();
            HbBuildUnits();   // docs/370 §44 lever 2: port + houseboat units (kCloudedHouseboats; nothing when off)
            Lot active = LotManager.ActiveLot;
            Vector3 cam = CameraController.GetTarget();
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            bool refsKnown, scriptKnown;
            Dictionary<ulong, bool> refs = CldSimRefs(sims, out refsKnown), scriptRefs = CldScriptRefs(out scriptKnown);
            bool future = GameUtils.IsFutureWorld(), vacantOn = CbVacantOn();
            // docs/370 §27 replays: world-builder data only when this load's StartupComplete was seen (its HasData goes into each
            // row, flag 8); ObjectSpawner only where its world-start statics are no-ops (no vacation pre-spawn, no warnings)
            bool wbKnown = sCbWbData >= 0 && !Sims3.SimIFace.Environment.HasEditInGameModeSwitch;
            CwtMarkStart(future);   // lever 3b: cause-effect dirty flag + descendant pick records (CloudedWorldTypes.cs)
            bool spawnerQuiet = CwtSpawnerQuiet(future);   // lever 3 off: !future && !vacation && !warnings (CloudedWorldTypesCore)
            uint wbFlag = wbKnown && sCbWbData == 1 ? CloudedCore.kFlagWbData : 0u;
            // docs/370 sec. 50: Vehicle / BikeRack / Crib replayed at page-in; vehicles read from other lots keep theirs (OwnableHold)
            CloudedCore.UrnLift = BuOn(); BuMarkStart();   // docs/370 §71.4 born cemeteries (CloudedBornUrn.cs)
            CloudedCore.OwnablesLift = CbOwnablesOn();
            CloudedCore.SpecialLift = CbSpecialLift();   // docs/370 sec. 70: tombs / festivals / dive sites / beaches (CloudedSpecial.cs)
            CbSpecialMarkStart();
            CloudedCore.FutureReplaysLift = CbFutureReplaysOn();   // docs/370 §63
            CloudedCore.SmallReplaysLift = ShortcutOn("cloudedborn") && Instantiator.kCloudedSmallReplays;   // docs/370 §63
            if (CloudedCore.OwnablesLift) CldVehPicksFill(sims);
            string rl = "cloudedborn: mark replays world-builder data " + (wbKnown ? (sCbWbData == 1 ? "yes" : "none in world") : "unknown (pin kept)") + ", spawner " + (spawnerQuiet ? "quiet" : "pin kept");
            ShortcutLog(rl);
            DiagLine(rl);  // ts3native.log: the queue read-back (rerun2 had it only in the 40-line ring)
            int added = 0, noCount = 0, ensureOnly = 0;
            int[] why = new int[CloudedCore.kReasonCount];
            Dictionary<string, int> pins = new Dictionary<string, int>();
            // every failing rule per refused lot (rerun4 named only the first): lots failing each rule, lots holding each pin
            // class, lots refused by one rule only (the next blocker to lift); per-lot lines capped, Verbose=0-safe
            int[] ruleLots = new int[CloudedCore.kReasonCount];
            Dictionary<string, int> pinLots = new Dictionary<string, int>(), sole = new Dictionary<string, int>();
            int lines = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null) continue;
                try
                {
                    CloudedCore.LotFacts f = new CloudedCore.LotFacts();
                    sCldAllPins = true;
                    sCldLiftWb = wbKnown ? 1 : 0; sCldLiftSpawner = spawnerQuiet ? 1 : 0; CldHooksReset(wbKnown, spawnerQuiet);
                    sCwtMarkFuture = CwtFutureOn(future);
                    try { CldFacts(f, lot, null, active, cam, sims, refs, refsKnown, CwtFutureRefuses(future, lot)); } finally { sCldAllPins = false; sCldLiftWb = sCldLiftSpawner = -1; sCwtMarkFuture = false; }
                    CloudedCore.MarkFacts(f);
                    CldScriptFact(f, lot, scriptRefs, scriptKnown);
                    // docs/370 §42: NPC homes mark too; their Sims are cleared live by UnloadDesim (household decided live, rules 3-5)
                    if (UdOn()) f.DesimClear = CloudedCore.kYes;
                    // docs/370 §60 B3: an untagged venue whose counted type our rule reproduces is stored in the row, not pinned
                    int venueType = 0;
                    if (VnOn() && f.UntaggedVenue == CloudedCore.kYes) { venueType = CbCountedVenueType(lot); if (venueType > 0) f.UntaggedVenue = CloudedCore.kNo; else venueType = 0; }
                    int r = CloudedCore.Decide(f, vacantOn, VnOn());
                    int hbUnit = HbUnitAtMark(lot.LotId);
                    if (hbUnit > 0) r = HbMember(lot, f, vacantOn, r);   // docs/370 §44: the unit's houseboat-lot lift, NPC homes via UnloadDesim
                    // docs/370 sec. 56 kCloudedKeepObjects: a lot pinned only by kept kinds is born with them loaded. Sims on or bound
                    // for it page it in (SimRefers / SimsOn), never de-simmed: the desim lift is dropped for these lots.
                    List<ObjectGuid> cloudIds = null;
                    if (r == CloudedCore.kPinned && hbUnit == 0 && CbKeepOn())
                    {
                        cloudIds = CbKeepCloud(lot, wbKnown, spawnerQuiet);
                        if (cloudIds != null)
                        {
                            f.PinnedObject = null; f.DesimClear = CloudedCore.kUnknown;
                            r = CloudedCore.Decide(f, vacantOn, VnOn());
                            if (r != CloudedCore.kCloudable) cloudIds = null;
                        }
                    }
                    // docs/370 sec. 52 kCloudedReaderProxy: a lot pinned only by served readers is born with no kept objects; the row
                    // carries the families and the role window the live rules read (CbProxyMust, CbRhHold)
                    uint pxRec = 0;
                    if (r == CloudedCore.kPinned && hbUnit == 0 && cloudIds == null && CbProxyOn() && f.Pins != null)
                    {
                        pxRec = CbProxyRecord(lot, f.Pins);
                        if (pxRec != 0)
                        {
                            f.PinnedObject = null;
                            r = CloudedCore.Decide(f, vacantOn, VnOn());
                            if (r != CloudedCore.kCloudable) pxRec = 0;
                        }
                    }
                    if (r >= 0 && r < why.Length) why[r]++;
                    if (r != CloudedCore.kCloudable && r != CloudedCore.kWorldLot) CbRefusedLot(lot, f, vacantOn, ruleLots, pinLots, sole, ref lines);
                    if (r == CloudedCore.kPinned) { int k; pins.TryGetValue(f.PinnedObject, out k); pins[f.PinnedObject] = k + 1; }
                    if (r != CloudedCore.kCloudable) continue;
                    bool vacant = CloudedCore.Decide(f, false, VnOn()) != CloudedCore.kCloudable;
                    int count = CloudedNative.LotCount(Lo(lot.LotId), Hi(lot.LotId));
                    if (count <= 0) { noCount++; continue; }
                    // rerun5: 12 of 18 marked lots held only Mailbox + TrashcanOutside, which EnsureLotObjects recreates on the skipped lot
                    // ponds too (rerun8): EA makes LotPond from the lot's terrain, also on a skipped lot
                    if (CloudedCore.WorldContentOnly(count, CbEnsureObjects(lot).Count, CbPonds(lot).Count)) { ensureOnly++; continue; }
                    // recorded without the random fruit (docs/370 §16): the check compares what every vanilla load gives
                    CbLotState st = CbState(lot, lot.LotId);
                    uint rowFlags = (vacant ? 2u : 0u) | wbFlag | ((uint)venueType << CloudedCore.kFlagVenueShift)
                        | (cloudIds != null ? CloudedCore.kFlagKeeps : 0u) | (pxRec != 0 ? CloudedReaderProxyCore.kFlagProxy | pxRec : 0u);   // §56 keeps, §52 proxy record (§55 layout)
                    uint rowExt = CwtRow(future, lot.LotId)   // docs/370 §55: lever 3c bits ride in the ext word
                        | (sSpKeyLots.ContainsKey(lot.LotId) ? CloudedCore.kExtAdvKeys : 0u);   // §70.4 adventure-key tomb lot (ext bit 31)
                    if (!CbShellExt(lot, ref rowExt)) { CbDiag("cloudedborn: penthouse lot=0x" + lot.LotId.ToString("X16") + " kept (no ext room for the shell record)"); continue; }   // §63
                    if (hbUnit > 0) { HbDefer(hbUnit, lot, st, rowFlags, rowExt); continue; }   // marked after the loop, only whole units
                    if (CloudedNative.Mark(1, Lo(lot.LotId), Hi(lot.LotId), (uint)st.Count, st.Census, st.Worth, rowFlags) > 0)
                    {
                        if (rowExt != 0) CloudedNative.MarkExt(Lo(lot.LotId), Hi(lot.LotId), rowExt);
                        CbSpecialMarkKeys(lot.LotId);   // §70.5 the row's adventure keys
                        CbSpecialState(lot, "mark");  
                        added++;
                        if ((pxRec & CloudedReaderProxyCore.kPxRabbitHole) != 0) RhRecMark(lot);   // docs/370 sec. 69 (CloudedRhQuery.cs)
                        if (cloudIds != null)
                        {
                            int ok = 0;
                            foreach (ObjectGuid o in cloudIds) if (CloudedNative.Mark(6, Lo(lot.LotId), Hi(lot.LotId), Lo(o.Value), Hi(o.Value), 0, 0) > 0) ok++;
                            sCbSumKeepLots++;
                            CbDiag("cloudedborn: keep lot=0x" + lot.LotId.ToString("X16") + " objects=" + st.Count + " clouded=" + ok + "/" + cloudIds.Count + " kept=" + (st.Count - ok));
                        }
                        if (pxRec != 0) { sCbSumProxy++; CbDiag("cloudedborn: proxy lot=0x" + lot.LotId.ToString("X16") + " objects=" + st.Count + " record=0x" + pxRec.ToString("X8") + " pins=" + string.Join(",", f.Pins.ToArray())); }
                        sCbMarkClasses[lot.LotId] = st.Classes; sCbMarkLv[lot.LotId] = st.Lv; CiMark(lot.LotId, st.Ids);
                        if (added <= kCbRefusedLines) CbDiag("cloudedborn: marked lot=0x" + lot.LotId.ToString("X16") + " objects=" + st.Count + " random=" + st.Rand + " classes " + CloudedCore.ClassList(st.Classes));
                        if (lot.LotType != LotType.Residential) CbDiag("cloudedborn: marked-venue lot=0x" + lot.LotId.ToString("X16") + " sub=" + lot.CommercialLotSubType + " type=" + lot.GetMetaAutonomyType);   // §43.4
                    }
                }
                catch (Exception x) { ShortcutLog("cloudedborn: mark lot 0x" + lot.LotId.ToString("X16") + " threw " + x.GetType().Name + " (stays loaded)"); }
            }
            added += HbMarkUnits();
            RhRecMarkAll();   // docs/370 sec. 69.4: every rabbit hole in global query order (CloudedRhQuery.cs)
            if (CloudedNative.Mark(2, 0, 0, 0, 0, 0, 0) >= 0) PatchCounters()[1952]++;
            // why the other lots stay loaded (rerun3 marked 0 with no reason logged): Decide reasons, pins by class, no native count
            string mix = "";
            for (int i = 0; i < why.Length; i++) if (why[i] > 0 && i != CloudedCore.kCloudable) mix += (mix.Length > 0 ? ", " : "") + CloudedCore.Name(i) + " " + why[i];
            foreach (KeyValuePair<string, int> p in pins) mix += "; pin " + p.Key + " " + p.Value;
            string bl = "cloudedborn: mark blockers world " + GameUtils.GetCurrentWorld() + " (every failing rule, lots) ";
            for (int i = 1; i < ruleLots.Length; i++) if (ruleLots[i] > 0) bl += CloudedCore.Name(i) + " " + ruleLots[i] + ", ";
            bl += "| pin classes: " + CbTop(pinLots, 16) + "| sole blocker: " + CbTop(sole, 12);
            ShortcutLog(bl);
            foreach (string p in CloudedCore.DiagPieces(bl, CloudedCore.kDiagMax)) DiagLine(p);
            string ml = "cloudedborn: mark world " + GameUtils.GetCurrentWorld() + " lots " + added + " keep-lots " + sCbSumKeepLots + " proxy-lots " + sCbSumProxy + " vacant-later " + vacantOn + " no-count " + noCount + " ensure-only " + ensureOnly + " refused: " + mix;
            ShortcutLog(ml);
            foreach (string p in CloudedCore.DiagPieces(ml, CloudedCore.kDiagMax)) DiagLine(p);
            sCbMarkedWorld = GameUtils.GetCurrentWorld().ToString();
        }

        // docs/370 §37: every clouded diag line goes out whole, split in "+ " pieces of at most 470 (DiagLine keeps 470)
        static void CbDiag(string s) { foreach (string p in CloudedCore.DiagPieces(s, CloudedCore.kDiagMax)) DiagLine(p); }

        // this session's totals for the end summary (reset with the mark, like sCbMarkClasses)
        static int sCbSumKept, sCbSumHidden, sCbSumTwins, sCbSumUnpaired, sCbSumKeepLots, sCbSumProxy;
        static readonly Dictionary<string, int> sCbSumClasses = new Dictionary<string, int>();
        static void CbSumDiff(List<string> mark, List<string> now)
        {
            foreach (KeyValuePair<string, int> p in CloudedCore.DiffTokens(mark, now)) { int n; sCbSumClasses.TryGetValue(p.Key, out n); sCbSumClasses[p.Key] = n + p.Value; }
        }

        static string CbTop(Dictionary<string, int> d, int max)
        {
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>(d);
            l.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value != a.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key); });
            string r = "";
            for (int i = 0; i < l.Count && i < max; i++) r += l[i].Key + " " + l[i].Value + ", ";
            return r;
        }

        // every lot of the biggest EA world (Isla Paradiso 120): one line per refused lot, once per first visit (docs/370 §23)
        const int kCbRefusedLines = 160;

        // one compact line per refused lot (capped), every failing rule and every pin class; feeds the per-rule counts
        static void CbRefusedLot(Lot lot, CloudedCore.LotFacts f, bool vacantOn, int[] ruleLots, Dictionary<string, int> pinLots, Dictionary<string, int> sole, ref int lines)
        {
            List<int> all = CloudedCore.AllReasons(f, vacantOn, VnOn());
            string rs = "", ps = "";
            foreach (int x in all) { if (x >= 0 && x < ruleLots.Length) ruleLots[x]++; rs += (rs.Length > 0 ? "; " : "") + CloudedCore.Name(x); }
            if (f.Pins != null)
                foreach (string k in f.Pins) { int n; pinLots.TryGetValue(k, out n); pinLots[k] = n + 1; ps += (ps.Length > 0 ? "," : "") + k; }
            if (all.Count == 1)
            {
                string key = CloudedCore.Name(all[0]) + (all[0] == CloudedCore.kPinned ? " " + ps : "");
                int n; sole.TryGetValue(key, out n); sole[key] = n + 1;
            }
            if (lines < kCbRefusedLines)
            {
                lines++;
                string l = "cloudedborn: refused lot=0x" + lot.LotId.ToString("X16") + " objects=" + f.Objects + " rules: " + rs + (ps.Length > 0 ? " | pins: " + ps : "");
                ShortcutLog(l);
                CbDiag(l);
            }
        }

        // docs/370 §16: objects EA creates at random during a lot's load: what hangs on a plant (fruit). HarvestPlant grows a
        // Gaussian count between NumHarvestablesMin and Max with random quality, SoilAutoPlant starts its plant Mature or
        // Harvest by coin flip, so two vanilla loads differ (rerun8 -21 lots: one Ingredient fewer, worth 10 / 30 lower).
        static bool CbRandomObj(GameObject g) { return g.Parent is Sims3.Gameplay.Objects.Gardening.Plant; }

        // the lot as the check compares it: native count, class census and worth without the random objects (Rand of them)
        class CbLotState { public int Count, Rand, Sims, Native; public uint Census, Worth; public List<ulong> Ids = new List<ulong>(); public List<string> Classes = new List<string>(), Lv = new List<string>(); }
        static CbLotState CbState(Lot lot, ulong id)
        {
            CbLotState s = new CbLotState();
            int randValue = 0, keptValue = 0, kept = 0, visible = 0, sims = 0;
            List<ObjectGuid> keep;
            sCbKept.TryGetValue(id, out keep);
            if (lot != null)
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null) continue;
                    if (g is Sim) { sims++; continue; }   // §59: a Sim in the lot vector is no lot content (gape3 bp park 70/69, census equal)
                    visible++;
                    // script spawns kept beside the layer (docs/370 §17) are not lot content: out of count, census and worth
                    if (keep != null && keep.Contains(g.ObjectId)) { kept++; keptValue += g.Value; }
                    else if (CbRandomObj(g)) { s.Rand++; randValue += g.Value; }
                    else { s.Classes.Add(g.GetType().FullName); s.Lv.Add(g.GetType().FullName + "@L" + g.Level); s.Ids.Add(g.ObjectId.Value); }
                }
            s.Census = CloudedCore.ClassCensus(s.Classes);
            // §41.5: a kept spawn lot queries no longer return (moved by CbSettleKept) but still on this lot is still out of the count
            int keptOff = 0;
            if (keep != null && lot != null)
                foreach (ObjectGuid o in keep)
                {
                    GameObject g = GameObject.GetObject<GameObject>(o);
                    if (g == null || g.HasBeenDestroyed || g.LotCurrent != lot) continue;
                    bool seen = false;
                    foreach (GameObject v in lot.GetObjects<GameObject>()) if (v == g) { seen = true; break; }
                    if (!seen) { keptOff++; keptValue += g.Value; }
                }
            int hidden;
            sCbHidden.TryGetValue(id, out hidden);   // native-only objects kept at the page-in (§22)
            // lot.GetObjects walks the same lot vector (docs/121), so a Sim script sees there is one native entry
            int native = CloudedCore.NativeLessSims(CloudedNative.LotCount(Lo(id), Hi(id)), sims);
            s.Sims = sims; s.Native = native;
            // hidden as the lot holds them now, never more (§33)
            s.Count = CloudedCore.CountNow(native, s.Rand, kept, keptOff, hidden, visible);
            s.Worth = (uint)((int)CbWorth(id) - randValue - keptValue);
            return s;
        }

        // each marked lot's classes (diag only: names what a differing page-in or round trip lacks); bounded by one world's marked
        // lots, kept for the session (the round trip after a reload reads them, docs/370 §35), cleared at the next mark
        static readonly Dictionary<ulong, List<string>> sCbMarkClasses = new Dictionary<ulong, List<string>>();
        static readonly Dictionary<ulong, List<string>> sCbMarkLv = new Dictionary<ulong, List<string>>();   // the same with "@L<level>" (§37)

        static List<string> CbClasses(Lot lot)
        {
            List<string> names = new List<string>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !(g is Sim)) names.Add(g.GetType().FullName);
            return names;
        }

        // script spawns kept on a born lot through its page-in (docs/370 §17), per lot for this world session (the check and the
        // round trip both leave them out, §22); bounded by the born lots, cleared at world load
        static readonly Dictionary<ulong, List<ObjectGuid>> sCbKept = new Dictionary<ulong, List<ObjectGuid>>();
        static readonly Dictionary<ulong, int> sCbHidden = new Dictionary<ulong, int>();
        // architecture objects (Stairs, Pool) the lot load's build managers made on a born lot before its page-in (docs/370 §31):
        // lot content, not spawns; the layer's copy at the same spot is dropped after the page-in. Bounded by the born lots.
        static readonly Dictionary<ulong, List<ObjectGuid>> sCbArch = new Dictionary<ulong, List<ObjectGuid>>();
        // docs/370 §41: by hook H1 REC (Stairs, Pool, Platform: the native build-manager helper kinds), not by class
        static bool CbArchObj(GameObject g) { return CloudedCore.Has(CldHooksOf(g.GetType()), CloudedCore.kRuleRec); }

        // everything on the lot that is no EnsureLotObjects placeholder, pond or Sim: made by script after the load (WeatherStone)
        static List<GameObject> CbSpawns(Lot lot)
        {
            List<GameObject> l = new List<GameObject>(), e = CbEnsureObjects(lot), p = CbPonds(lot);
            foreach (GameObject g in lot.GetObjects<GameObject>())
                if (g != null && !(g is Sim) && !g.HasBeenDestroyed && !e.Contains(g) && !p.Contains(g)) l.Add(g);
            return l;
        }

        static List<GameObject> CbPonds(Lot lot)
        {
            List<GameObject> l = new List<GameObject>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !g.HasBeenDestroyed && CloudedCore.Has(CldHooksOf(g.GetType()), CloudedCore.kRuleEng)) l.Add(g);   // H1 ENG (LotPond)
            return l;
        }

        // the classes Lot.EnsureLotObjects creates when missing (docs/370 §13); the houseboat jig is left out (houseboat lots stay loaded)
        static List<GameObject> CbEnsureObjects(Lot lot)
        {
            List<GameObject> l = new List<GameObject>();
            foreach (GameObject g in lot.GetObjects<GameObject>())
                if (g != null && CloudedCore.Has(CldHooksOf(g.GetType()), CloudedCore.kRuleEnsure)) l.Add(g);   // H9 (docs/370 §41): the ensure interfaces + SeasonalLotMarker
            return l;
        }

        // native -7 (objects already on the born lot): when they are only EnsureLotObjects' placeholders on a lot with no household
        // and nobody uses them, destroy them and page in (the world file brings its own; EnsureLotObjects runs after). Terrain
        // ponds (LotPond) are lot content made outside the object layer: kept, and native told to load next to them (Mark 5). A destroy
        // that has not left the lot's native list yet keeps -7: the next try finds the lot empty. `lag` (docs/370 §58): 1 = the first
        // try saw fewer or more objects than the native list (script init pending), 2 = the placeholders were destroyed and are still
        // listed; CbPageIn retries those on a later frame without counting a failure (CloudedCore.SettleWait). 0 = a real refusal.
        static int CbClearEnsure(ulong id, out int lag)
        {
            lag = 0;
            Lot lot = LotManager.GetLot(id);
            if (lot == null) return -7;
            // household lots are never born; a move-in pages in first (CbLotHook), so a household here means that page-in failed and
            // the household now lives on a born lot (docs/370 §38 G10): never touched, logged once so a run shows it
            if (lot.Household != null) { if (!sCbHhBorn.ContainsKey(id)) { sCbHhBorn[id] = true; DiagLine("cloudedborn: household-born lot=0x" + id.ToString("X16") + " tries=" + (sCbFails.ContainsKey(id) ? sCbFails[id] : 0)); } return -7; }
            int n = CloudedNative.LotCount(Lo(id), Hi(id)), tries;
            sCbFails.TryGetValue(id, out tries);
            List<GameObject> e = CbEnsureObjects(lot), p = CbPonds(lot), sp = CbSpawns(lot);
            if (!CloudedCore.KeepBeside(n, e.Count, p.Count, sp.Count, tries > 0))
            {
                // the first try may see a native object before its script init: only a refused retry is a real foreign lot (§22)
                if (tries == 0) lag = CloudedCore.kLagView;
                if (tries == 1) CbDiag("cloudedborn: foreign lot=0x" + id.ToString("X16") + " objects=" + n + " classes " + CloudedCore.ClassList(CbClasses(lot)));
                return -7;
            }
            int hidden = n - e.Count - p.Count - sp.Count;   // native objects script does not see (retry only, §22): not layer content
            foreach (GameObject g in e) if (g.ActorsUsingMe != null && g.ActorsUsingMe.Count > 0) return -7;
            foreach (GameObject g in e) if (!g.HasBeenDestroyed) { g.Destroy(); PatchCounters()[1961]++; }
            if (CloudedNative.LotCount(Lo(id), Hi(id)) != n - e.Count) { lag = CloudedCore.kLagDestroy; return -7; }
            // the terrain ponds stay (their pond ids tie them to the terrain); native loads the object layer next to exactly them,
            // and the check (vanilla count includes them) catches a layer that brought a second copy. Script spawns stay too (§17):
            // the check leaves them out, CbFinish re-places one the layer now overlaps and reads a twin of a layer class as differs.
            if (n - e.Count > 0) CloudedNative.Mark(5, Lo(id), Hi(id), (uint)(n - e.Count), 0, 0, 0);
            List<ObjectGuid> keep = new List<ObjectGuid>(), arch = new List<ObjectGuid>();
            List<GameObject> spKept = new List<GameObject>(), spArch = new List<GameObject>();
            foreach (GameObject g in sp) if (CbArchObj(g)) { arch.Add(g.ObjectId); spArch.Add(g); } else { keep.Add(g.ObjectId); spKept.Add(g); }
            int rc = CloudedNative.PageIn(Lo(id), Hi(id));
            if ((rc == 0 || rc == -21) && keep.Count + hidden > 0)
            {
                sCbKept[id] = keep;
                sCbHidden[id] = hidden;
                sCbSumKept += keep.Count; sCbSumHidden += hidden;
                CbDiag("cloudedborn: kept lot=0x" + id.ToString("X16") + " spawns=" + keep.Count + " hidden=" + hidden + " classes " + CloudedCore.ClassList(CbClassesOf(spKept)));
            }
            if ((rc == 0 || rc == -21) && arch.Count > 0)
            {
                sCbArch[id] = arch;
                CbDiag("cloudedborn: arch lot=0x" + id.ToString("X16") + " objects=" + arch.Count + " classes " + CloudedCore.ClassList(CbClassesOf(spArch)));
            }
            return rc;
        }

        static List<string> CbClassesOf(List<GameObject> objs)
        {
            List<string> names = new List<string>();
            foreach (GameObject g in objs) names.Add(g.GetType().FullName);
            return names;
        }

        // after a page-in: the kept spawns were placed on an empty lot, so one the layer now overlaps is moved to the nearest
        // spot EA's FindGoodLocation accepts (its SamePosition pass tests the current spot first, so a free one stays put); a
        // spawn in use, slotted, a vehicle or no longer in the world is left. Returns the twins (SpawnTwins against the lot's classes).
        static int CbSettleKept(Lot lot, ulong id, List<string> lotClasses)
        {
            List<ObjectGuid> keep;
            if (!sCbKept.TryGetValue(id, out keep)) return 0;   // the entry stays: the round trip leaves the spawns out too (§22)
            List<GameObject> objs = new List<GameObject>();
            foreach (ObjectGuid o in keep) { GameObject g = GameObject.GetObject<GameObject>(o); if (g != null && !g.HasBeenDestroyed) objs.Add(g); }
            int moved = 0, stuck = 0;
            foreach (GameObject g in objs)
            {
                // a vehicle may be a household's car: never moved (household untouched)
                if (g.Parent != null || !g.InWorld || g is Sims3.Gameplay.Objects.Vehicles.IOwnableVehicle || (g.ActorsUsingMe != null && g.ActorsUsingMe.Count > 0)) continue;
                try
                {
                    Vector3 pos = g.Position, fwd = g.ForwardVector, was = pos;
                    if (!GlobalFunctions.FindGoodLocationNearby(g, new ObjectGuid[] { g.ObjectId }, ref pos, ref fwd, 0f, GlobalFunctions.FindGoodLocationStrategies.All, FindGoodLocationBooleans.None)) { stuck++; continue; }
                    if ((pos - was).Length() > 0.05f) { g.SetPosition(pos); g.SetForward(fwd); moved++; }
                }
                catch (Exception) { stuck++; }
            }
            List<string> keptClasses = CbClassesOf(objs), all = new List<string>(lotClasses);
            all.AddRange(keptClasses);
            int twins = lot != null ? CloudedCore.SpawnTwins(all, keptClasses) : 0;
            sCbSumTwins += twins;
            if (moved + stuck + twins > 0)
                CbDiag("cloudedborn: kept-settle lot=0x" + id.ToString("X16") + " moved=" + moved + " stuck=" + stuck + " twins=" + twins);
            return twins;
        }

        // docs/370 §31: for each architecture object that was on the born lot before its page-in (the build managers' own,
        // [inferred] the instance their records point to), the layer's copy of the same class at the same spot is destroyed, so the
        // lot holds one, as vanilla does. An unpaired layer copy stays (count + 1: the check reads differs, fails closed). Born lots
        // only; a lot a household moved into after its page-in included (§38 G9); one in use is left (differs).
        static List<ObjectGuid> CbDropArchTwins(Lot lot, ulong id)
        {
            List<ObjectGuid> dropped = new List<ObjectGuid>(), ids;
            // a household that moved in after the page-in (Lot.MoveIn pre-hook pages in, the drop comes frames later) still gets the
            // drop: the layer copy is an extra object vanilla never has (docs/370 §38 G9); a copy in use stays (busy, differs)
            // §41.11: which pairing ran. defer = the native gates were written (Expect(id, 4) top bit) and the lot had no pre-existing
            // helper, so each record adopted its layer copy by id; position = pre-existing helpers paired by class + spot (fallback)
            uint bits = 0; try { bits = CloudedNative.Expect(Lo(id), Hi(id), 4); } catch (Exception) { }
            if (!sCbArch.TryGetValue(id, out ids))
            {
                CbDiag("cloudedborn: pairing lot=0x" + id.ToString("X16") + " path=" + ((bits & 0x80000000u) != 0 ? "defer" : "none") + " defer=0x" + (bits & 0x7FFFFFFFu).ToString("X"));
                return dropped;
            }
            CbDiag("cloudedborn: pairing lot=0x" + id.ToString("X16") + " path=position defer=0x" + (bits & 0x7FFFFFFFu).ToString("X") + " gates=" + ((bits & 0x80000000u) != 0 ? 1 : 0));
            List<GameObject> arch = new List<GameObject>(), layer = new List<GameObject>();
            foreach (ObjectGuid o in ids) { GameObject g = GameObject.GetObject<GameObject>(o); if (g != null && !g.HasBeenDestroyed) arch.Add(g); }
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !g.HasBeenDestroyed && CbArchObj(g) && !ids.Contains(g.ObjectId)) layer.Add(g);
            string[] ac = new string[arch.Count], lc = new string[layer.Count];
            float[] ap = new float[3 * arch.Count], lp = new float[3 * layer.Count];
            int[] al = new int[arch.Count], ll = new int[layer.Count];
            for (int j = 0; j < arch.Count; j++) { GameObject g = arch[j]; Vector3 v = g.Position; ac[j] = g.GetType().FullName; ap[3 * j] = v.x; ap[3 * j + 1] = v.y; ap[3 * j + 2] = v.z; al[j] = g.Level; }
            for (int i = 0; i < layer.Count; i++) { GameObject g = layer[i]; Vector3 v = g.Position; lc[i] = g.GetType().FullName; lp[3 * i] = v.x; lp[3 * i + 1] = v.y; lp[3 * i + 2] = v.z; ll[i] = g.Level; }
            int[] pair = CloudedCore.ArchTwins(ac, ap, al, lc, lp, ll);
            int busy = 0, rekeyed = 0, wbdKept = 0;
            List<string> unpaired = new List<string>();   // diag (§35): which layer copies found no pre-existing twin
            for (int i = 0; i < layer.Count; i++)
            {
                if (pair[i] < 0) { unpaired.Add(lc[i] + "@L" + ll[i]); continue; }
                GameObject g = layer[i];
                if (g.ActorsUsingMe != null && g.ActorsUsingMe.Count > 0) { busy++; continue; }
                // §38 G1: the layer copy's world-builder data (keyed by its world-file id) moves to the kept twin first
                int rk = CbRekeyWbd(lot, g.ObjectId, arch[pair[i]].ObjectId);
                if (rk < 0) { wbdKept++; continue; }
                rekeyed += rk;
                dropped.Add(g.ObjectId);
                try { g.Destroy(); } catch (Exception) { }
            }
            sCbSumUnpaired += unpaired.Count;
            CbDiag("cloudedborn: arch-twins lot=0x" + id.ToString("X16") + " arch=" + arch.Count + " layer=" + layer.Count + " dropped=" + dropped.Count + " busy=" + busy
                + " wbd=" + rekeyed + (wbdKept > 0 ? " wbdkept=" + wbdKept : "") + (unpaired.Count > 0 ? " unpaired " + CloudedCore.ClassList(unpaired) : ""));
            return dropped;
        }

        static int CbStillOnLot(Lot lot, List<ObjectGuid> ids)
        {
            if (ids == null || ids.Count == 0) return 0;
            int n = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && ids.Contains(g.ObjectId)) n++;
            return n;
        }

        static uint CbWorth(ulong id) { try { return (uint)World.GetLotWorth(id); } catch (Exception) { return 0; } }

        static int CbIndex(ulong id)
        {
            int n = CloudedNative.Count();
            for (int i = 0; i < n; i++) if (CloudedNative.Id(i) == id) return i;
            return -1;
        }

        // P6 Mailbox pin lift: the world-start prune EA's Mailbox.OnPostWorldLoad runs on every mailbox, for the mailboxes of a
        // lot paged in after it (destroyed or invalid objects leave the invisible list)
        static void CbMailboxFixup(Lot lot)
        {
            foreach (Mailbox m in lot.GetObjects<Mailbox>())
                if (m != null && m.InvisibleObjectList != null)
                    m.InvisibleObjectList.RemoveAll(delegate(Sims3.Gameplay.Interfaces.IGameObject o) { return o == null || o.HasBeenDestroyed || !Sims3.SimIFace.Objects.IsValid(o.ObjectId); });
        }

        // a paged-in lot waiting for its check (docs/370 §14): the lot load binds the objects' script proxies, but their init
        // (ScriptProxy.PostLoad: OnLoad, PlaceObjectOnLot, OnStartup) runs in the host's next simulate pass, so until then lot
        // queries see none of them. rerun6: census 811c9dc5 (empty class list) on every page-in, and EnsureLotObjects in the
        // same call found no mailbox / trash can and created a second pair (objects=4 vanilla=2).
        class CbCheck { public ulong Id; public int Rc, Passes, WbdLeft; public uint N, C, W, Flags; public string Why; public double Ms; public bool Replayed; public List<ObjectGuid> Dropped; }
        static readonly List<CbCheck> sCbChecks = new List<CbCheck>();
        // docs/370 §41.11: world-builder data objects first seen while a page-in waits for its replay (ours: vanilla destroyed them at
        // world start) and ones already in the world when a page-in starts with none pending (foreign: never swept)
        static readonly Dictionary<ObjectGuid, bool> sCbWbdOurs = new Dictionary<ObjectGuid, bool>(), sCbWbdForeign = new Dictionary<ObjectGuid, bool>();
        static readonly Dictionary<ulong, bool> sCbHhBorn = new Dictionary<ulong, bool>();   // §38 G10: household-born lots already logged

        // page one born lot in and queue its check against the mark. True when the lot is in (or was not born).
        static bool CbPageIn(ulong id, string why)
        {
            if (CbCount() <= 0 || CbIndex(id) < 0) return true;
            int hbU = sHbPaging ? 0 : HbUnitBorn(id);
            if (hbU > 0) return HbPageUnit(id, hbU, why);   // docs/370 §44: a unit pages in whole, port lot first
            long t0 = CbNowUs();
            CbCheck k = new CbCheck();
            k.Id = id; k.Why = why;
            k.N = CloudedNative.Expect(Lo(id), Hi(id), 0); k.C = CloudedNative.Expect(Lo(id), Hi(id), 1);
            k.W = CloudedNative.Expect(Lo(id), Hi(id), 2); k.Flags = CloudedNative.Expect(Lo(id), Hi(id), 3);
            int rc = -40, lag = 0;
            if (sCbChecks.TrueForAll(c => c.Replayed)) CbWbdNote(sCbWbdForeign, sCbWbdOurs);
            sCdOwn++;   // §49: objects the page-in and its script init make are ours
            try
            {
                RcBeforePageIn(id);   // re-cloud: token counters start fresh, page rows counted
                rc = CloudedNative.PageIn(Lo(id), Hi(id));
                if (rc == -7) rc = CbClearEnsure(id, out lag);
                if (rc == 0) BsBind(id);   // docs/370 §64.5: held world-file script state bound as the world load would (kCloudedBornScriptState)
            }
            // native's census field is not the check any more (that comes after init): the managed pagein line is the result
            finally { sCdOwn--; CloudedNative.Done(Lo(id), Hi(id), rc, 1); }
            k.Rc = rc; k.Ms = (CbNowUs() - t0) / 1000.0;
            // -21 = native's count right after the load, before script init and EnsureLotObjects: the lot is in, the check decides
            int[] st;
            sCbSettle.TryGetValue(id, out st);
            if (rc == 0 || rc == -21)
            {
                int ff;
                if (st != null) DiagLine("cloudedborn: settled lot=0x" + id.ToString("X16") + " tries=" + st[0] + " lag=" + CloudedCore.LagName(st[1]) + " why=" + why);
                // the counted failure + backoff path is the ceiling; a page-in it lets through is never a first-try success (§58)
                if (sCbFails.TryGetValue(id, out ff) && ff > 0) DiagLine("cloudedborn: pagein-forced-retry lot=0x" + id.ToString("X16") + " failed=" + ff + " why=" + why);
                sCbSettle.Remove(id); sCbFails.Remove(id); sCbBackoff.Remove(id); sCbChecks.Add(k); return true;
            }
            // docs/370 §58: a lag is no failure: tried again next frame, no backoff, no line (rc1i/rerun19: 14 vacant lots -7 at Play)
            if (CloudedCore.SettleWait(st == null ? 0 : st[0], lag)) { if (st == null) sCbSettle[id] = st = new int[] { 0, lag }; st[0]++; return false; }
            sCbSettle.Remove(id);
            int f; sCbFails.TryGetValue(id, out f); sCbFails[id] = ++f;
            if (f == 1) PatchCounters()[1954]++;   // lots, not retries (rerun8: failed 23 = 2 lots at -21 + 3 lots' -7 retries)
            sCbBackoff[id] = CbNowUs() + (long)Math.Min(300000000.0, 5000000.0 * Math.Pow(2, Math.Min(f - 1, 6)));   // 5 s doubling to 5 min
            if (f == 1)
                CbDiag("cloudedborn: pagein lot=0x" + id.ToString("X16") + " why=" + why + " rc=" + rc + " ms=" + k.Ms.ToString("F1") + " objects=-1 vanilla=" + k.N
                    + " worth=0 vanilla-worth=" + k.W + " census=none");
            return false;
        }

        // once a frame: lots whose objects finished script init get EA's post-load step and the check against the mark
        // adds the world-builder data objects now in the world to into, except the ones other already holds
        static void CbWbdNote(Dictionary<ObjectGuid, bool> into, Dictionary<ObjectGuid, bool> other)
        {
            foreach (Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject o in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>())
                if (o != null && !other.ContainsKey(o.ObjectId)) into[o.ObjectId] = true;
        }

        // every data object first seen between a page-in and its replay, destroyed (caller: no check waits for its replay)
        static int CbWbdSweep()
        {
            if (sCbWbdOurs.Count == 0) return 0;
            int swept = 0, kept = 0;
            foreach (Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject o in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>())
            {
                if (o == null || o.HasBeenDestroyed) continue;
                if (!sCbWbdOurs.ContainsKey(o.ObjectId)) { kept++; continue; }
                try { o.Destroy(); swept++; } catch (Exception) { }
            }
            sCbWbdOurs.Clear();
            if (swept > 0 || kept > 0) CbDiag("cloudedborn: wbd-sweep destroyed=" + swept + " kept-foreign=" + kept + " checks=" + sCbChecks.Count);
            return swept;
        }

        // docs/370 §53 S3: prefix of EA's static save calls (LoadSaveManager.SaveGame / SaveTravel, every save path passes one, no
        // yield between it and the write). A page-in's arch twins and world-builder data objects go a few passes after it; a save
        // in between wrote them and the reload kept them. A normal save waits for the pending checks (frames, CbStep starts no new
        // page-in meanwhile); leftovers (travel, wait ceiling) get the replay and the sweep now, the rest of the check follows later.
        static bool sCbSaving;
        static void CbSaveFlush(bool travel)
        {
            try { WalkHandSave(); } catch (Exception) { }  // docs/1016 §15: savestackmap's walk-style hand-over, before anything is written
            sCbFreezeChecks = false;
            try { CtsTick(); } catch (Exception) { }   // §72: a changed statue holder pages in before the save (the reload takes the load's holders)
            if (sCbChecks.Count == 0 || !CbLive()) return;
            int pending = sCbChecks.Count, frames = 0, forced = 0, swept = 0;
            sCbSaving = true;
            try
            {
                while (CloudedCore.SaveDrainMore(travel, sCbChecks.Count, frames)) { Simulator.Sleep(0); frames++; }
                if (sCbChecks.Count > 0)
                {
                    if (!GameStates.IsEditTownState) CbWbdNote(sCbWbdOurs, sCbWbdForeign);
                    foreach (CbCheck k in sCbChecks)
                    {
                        Lot lot = LotManager.GetLot(k.Id);
                        if (!CloudedCore.SaveForceReplay(lot != null, k.Replayed)) continue;
                        k.Replayed = true; k.Dropped = CbDropArchTwins(lot, k.Id); CbWorldStartReplay(lot, k.Flags); forced++;
                    }
                    swept = CbWbdSweep();
                }
            }
            catch (Exception x) { ShortcutLog("cloudedborn: save flush threw " + x.GetType().Name); }   // never block a save
            finally { sCbSaving = false; }
            CbDiag("cloudedborn: save-flush " + (travel ? "travel" : "game") + " pending=" + pending + " frames=" + frames + " left=" + sCbChecks.Count + " forced=" + forced + " swept=" + swept);
        }

        public class CbSaveHook
        {
            public static uint SaveGameHook(LoadSaveFileInfo info, bool bIsTravelling)
            {
                long t0 = CbNowUs();
                List<ulong> sc = ScPageInAll();   // docs/370 §67 save-complete (off: empty, no-op)
                CbSaveFlush(bIsTravelling);
                double ms = (CbNowUs() - t0) / 1000.0;
                SkfSaveStrip();   // docs/2039 activityboostsave: no live activity boost in the file
                uint r = 0;
                try { r = SaveGameOrig(info, bIsTravelling); } finally { SkfSaveRestore(); }
                SaveNamesLog("save");
                ScAfterSave(sc, bIsTravelling, r, ms);
                return r;
            }

            // CbSaveHook.SaveGameHook as released in v0.3.4, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap,
            // docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public static uint SaveGameHook_v034(LoadSaveFileInfo info, bool bIsTravelling)
            {
                long t0 = CbNowUs();
                List<ulong> sc = ScPageInAll();   // docs/370 §67 save-complete (off: empty, no-op)
                CbSaveFlush(bIsTravelling);
                double ms = (CbNowUs() - t0) / 1000.0;
                uint r = SaveGameOrig(info, bIsTravelling);
                ScAfterSave(sc, bIsTravelling, r, ms);
                return r;
            }

            // SaveGameHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static uint SaveGameHook_v036(LoadSaveFileInfo info, bool bIsTravelling)
            {
                long t0 = CbNowUs();
                List<ulong> sc = ScPageInAll();   // docs/370 §67 save-complete (off: empty, no-op)
                CbSaveFlush(bIsTravelling);
                double ms = (CbNowUs() - t0) / 1000.0;
                uint r = SaveGameOrig(info, bIsTravelling);
                SaveNamesLog("save");
                ScAfterSave(sc, bIsTravelling, r, ms);
                return r;
            }

            public static uint SaveGameOrig(LoadSaveFileInfo info, bool bIsTravelling) { return 0; } // LoadSaveManager.SaveGame
            public static uint SaveTravelHook() { long t0 = CbNowUs(); List<ulong> sc = ScPageInAll(); CbSaveFlush(true); double ms = (CbNowUs() - t0) / 1000.0; SkfSaveStrip(); uint r = 0; try { r = SaveTravelOrig(); } finally { SkfSaveRestore(); } SaveNamesLog("save"); ScAfterSave(sc, true, r, ms); return r; }

            // CbSaveHook.SaveTravelHook as released in v0.3.4, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap,
            // docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public static uint SaveTravelHook_v034() { long t0 = CbNowUs(); List<ulong> sc = ScPageInAll(); CbSaveFlush(true); double ms = (CbNowUs() - t0) / 1000.0; uint r = SaveTravelOrig(); ScAfterSave(sc, true, r, ms); return r; }

            // SaveTravelHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static uint SaveTravelHook_v036() { long t0 = CbNowUs(); List<ulong> sc = ScPageInAll(); CbSaveFlush(true); double ms = (CbNowUs() - t0) / 1000.0; uint r = SaveTravelOrig(); SaveNamesLog("save"); ScAfterSave(sc, true, r, ms); return r; }

            public static uint SaveTravelOrig() { return 0; } // LoadSaveManager.SaveTravel
        }

        static void CbRunChecks()
        {
            // docs/370 §41.9: EA's StartupComplete destroys every world-builder data object in the world. Our replay destroys the
            // ones whose LotCurrent is its lot; under play flow (many page-ins, then the replays) some settle on a lot later and stay
            // (gapbc IP 0x08F3005343EB3F30: 7 at the round trip). Once no queued page-in waits for its replay, every data object
            // left is one vanilla never has: destroy them all.
            // Only data objects first seen between a page-in and its replay are swept (that page-in's layer load made them); one already
            // in the world before (a library lot's, which vanilla keeps) or first seen in edit town is never touched (fail closed: left).
            if (sCbChecks.Exists(c => !c.Replayed)) { if (!GameStates.IsEditTownState) CbWbdNote(sCbWbdOurs, sCbWbdForeign); }
            else CbWbdSweep();
            for (int i = sCbChecks.Count - 1; i >= 0; i--)
            {
                CbCheck k = sCbChecks[i];
                k.Passes++;
                Lot lot = LotManager.GetLot(k.Id);
                int nat = CloudedNative.LotCount(Lo(k.Id), Hi(k.Id));
                int vis = 0;
                if (lot != null) try { vis = lot.GetObjects<GameObject>().Length; } catch (Exception) { }
                if (lot != null && !CloudedCore.CheckReady(k.Passes, vis, nat)) continue;
                // docs/370 §27: EA's world-start fixups for this lot's objects once they finished init; the check comes a pass
                // later, after the destroyed world-builder data objects left the lot
                // §31: the layer's copies of the pre-existing architecture objects go first, so the replay sees the lot as vanilla has it
                if (lot != null && !k.Replayed) { k.Replayed = true; k.Dropped = CbDropArchTwins(lot, k.Id); CbWorldStartReplay(lot, k.Flags); CwtReplay(lot); continue; }
                if (lot != null) k.WbdLeft = lot.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>().Length + CbStillOnLot(lot, k.Dropped);
                if (lot != null && !CloudedCore.CheckAfterReplay(k.Passes, k.WbdLeft)) continue;
                sCbChecks.RemoveAt(i);
                CbFinish(k, lot);
            }
        }

        static void CbFinish(CbCheck k, Lot lot)
        {
            ulong id = k.Id;
            if (lot != null)
            {
                // EA's post-load step (LotManager.PostLoadLot) after init, so the world file's own mailbox / trash can are seen
                try { lot.EnsureLotObjects(); lot.UpdateVirtualResidentialSlots(); lot.UpdateCachedValues(true); lot.MakeLotMetricsDirty(); lot.RefreshObjectCaches(); CbMailboxFixup(lot);
                      // §43.4 / §43.6 G5 / §60 B3: EA's world-load venue step ran on 0 objects (untagged lots' type and sub type, pet bowls):
                      // an untagged lot gets EA's count with the stored type checked first, then the venue step is redone (idempotent public-meta add)
                      if (lot.LotType != LotType.Residential && lot.CommercialLotSubType == CommercialLotSubType.kCommercialUndefined) { CbVenueRecount(lot, k.Flags); }
                      CbVenueReplay(lot, id); }
                catch (Exception x) { DiagLine("cloudedborn: recompute lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            }
            // a lot re-clouded this session: checked against its census at re-cloud, not the world-file mark (CloudedRecloud.cs)
            if (RcIsOut(id)) { sCbKept.Remove(id); RcFinish(k, lot); return; }
            // without the random fruit, as the mark recorded it (docs/370 §16), and without the kept script spawns (§17)
            CbLotState st = CbState(lot, id);
            int twins = CbSettleKept(lot, id, st.Classes);
            int count = st.Count;
            uint census = lot != null ? st.Census : 0, worth = st.Worth;
            bool refill = (k.Flags & 4) != 0;
            bool ok = refill || (count == (int)k.N && census == k.C && worth == k.W && twins == 0);
            int rc = k.Rc == -21 && ok && !refill ? 0 : k.Rc;
            int[] c = PatchCounters();
            if (rc == 0) { c[1953]++; if (refill) c[1955]++; if (!ok) c[1959]++; }
            else c[1954]++;
            if (!ok && lot != null && k.WbdLeft > 0)   // §41.6: replayed data objects still leaving at the ceiling: not a verdict
                CbDiag("cloudedborn: wbd-pending lot=0x" + id.ToString("X16") + " left=" + k.WbdLeft + " passes=" + k.Passes + " objects=" + count + "/" + k.N);
            else if (!ok && lot != null)
            {
                List<string> mark, markLv;
                string diff = sCbMarkClasses.TryGetValue(id, out mark) ? CloudedCore.ClassDiff(mark, st.Classes) : "mark classes not in this session";
                string lvd = sCbMarkLv.TryGetValue(id, out markLv) ? CloudedCore.LevelDiff(markLv, st.Lv) : "mark classes not in this session";
                if (markLv != null) CbSumDiff(markLv, st.Lv);
                CbDiag("cloudedborn: differs lot=0x" + id.ToString("X16") + " rc=" + rc + " objects=" + count + "/" + k.N + " census " + census.ToString("x8") + "/" + k.C.ToString("x8")
                    + " worth " + worth + "/" + k.W + " random=" + st.Rand + " diff " + (diff.Length > 0 ? diff : "none") + " leveldiff " + (lvd.Length > 0 ? lvd : "none") + " classes " + CloudedCore.ClassList(st.Classes));
            }
            if (rc == 0 && ok && !refill) RcBornPassed(id);   // re-cloud D3 baseline: the census now equals the world file's
            CbDiag("cloudedborn: pagein lot=0x" + id.ToString("X16") + " why=" + k.Why + " rc=" + rc + " ms=" + k.Ms.ToString("F1") + " passes=" + k.Passes + " objects=" + count
                + " vanilla=" + k.N + " random=" + st.Rand + (twins > 0 ? " twins=" + twins : "") + " worth=" + worth + " vanilla-worth=" + k.W + " census=" + (rc != 0 ? "none" : refill ? "refill" : ok ? "equal" : "differs"));
            // §43.6 G6/G7: after the check (world-file state), what vanilla did to these objects while the lot was born
            if (rc == 0 && lot != null) CiPageIn(lot, id, st.Ids, st.Classes, "pagein");   // docs/370 sec. 65: ids against the mark, released holders reattached
            if (rc == 0 && lot != null) { CbDayReplay(lot, id); CxCatchUp(lot, id); }   // §54: then the objects' own missed alarms
            if (rc == 0 && lot != null) CtsReplay(lot, id);   // §72: time statues built as the last pass left them
        }

        static long CbNowUs() { uint u = SrcNowUs(); sCbNow += unchecked(u - sCbLastUs); sCbLastUs = u; return sCbNow; }

        static bool CbBackedOff(ulong id) { long t; return sCbBackoff.TryGetValue(id, out t) && CbNowUs() < t; }

        // every born lot (Edit Town) or every vacant one (Play Flow, move dialog, NPC pick), now
        static void CbPageAll(string why, bool vacantOnly, LotManager.LotPredicate structural)
        {
            if (CbCount() <= 0) return;
            List<ulong> ids = new List<ulong>();
            for (int i = 0; i < CloudedNative.Count(); i++) ids.Add(CloudedNative.Id(i));
            int ep = sCbEpoch;
            foreach (ulong id in ids)
            {
                if (ep != sCbEpoch) break;
                // docs/370 §44: port units page in with the vacant homes (the move dialog's port pick lists loaded gangways only)
                uint fl = CloudedNative.Expect(Lo(id), Hi(id), 3);
                if (vacantOnly && (fl & 2) == 0 && CloudedHouseboatsCore.UnitOf(CloudedNative.Expect(Lo(id), Hi(id), 5)) == 0) continue;
                Lot lot = LotManager.GetLot(id);
                if (structural != null && lot != null && !structural(lot)) continue;
                if (CbBackedOff(id) || CbIndex(id) < 0) continue;
                if (CbPageIn(id, why)) PatchCounters()[1956]++;
            }
        }

        // docs/370 §60 B4: page in every born lot EA's venue placement can target (CloudedCore.EpVenueTargets), before EA reads it.
        // Parse/Shutdown only when EA's own table is not loaded (EA parses again itself; a second Parse would double its rows).
        static readonly int[] sEpAlwaysMissing = { (int)CommercialLotSubType.kSmallPark, (int)CommercialLotSubType.kBigPark,
            (int)CommercialLotSubType.kEP2_ConsignmentStore, (int)CommercialLotSubType.kEP2_FireStation, (int)CommercialLotSubType.kEP2_Junkyard,
            (int)CommercialLotSubType.kEP2_Salon, (int)CommercialLotSubType.kEP3_DiveBarCriminal };
        static int sCbEpRuns, sCbEpBorn;   // harness check "venuetype"
        static void CbEpVenues(string why)
        {
            if (CbCount() <= 0) return;
            sCbEpRuns++;
            List<ulong> targets = null;
            int rows = 0;
            bool own = InWorldSubState.AutoVenuPlacementData.sAutoVenuPlacementData == null;
            try
            {
                if (own) InWorldSubState.AutoVenuPlacementData.Parse();
                string w = World.GetWorldFileName();
                List<InWorldSubState.AutoVenuPlacementData> list;
                if (!InWorldSubState.AutoVenuPlacementData.GetPlacementDataListForWorldName(w, out list) || list == null) targets = new List<ulong>();
                else
                {
                    List<int> types = new List<int>(); List<ulong> lots = new List<ulong>();
                    foreach (InWorldSubState.AutoVenuPlacementData row in list)
                    {
                        if (types.Contains((int)row.VenuType)) continue;
                        InWorldSubState.AutoVenuPlacementData d = InWorldSubState.AutoVenuPlacementData.GetPlacementDataByWorldName(w, row.VenuType);   // EA's pick
                        if (d == null) continue;
                        types.Add((int)row.VenuType); lots.Add(d.LotId);
                    }
                    List<int> world = new List<int>();
                    foreach (object o in LotManager.AllLots) { Lot l = o as Lot; if (l != null && l.LotType == LotType.Commercial) world.Add((int)l.CommercialLotSubType); }
                    rows = types.Count;
                    targets = CloudedCore.EpVenueTargets(types.ToArray(), lots.ToArray(), world.ToArray(), sEpAlwaysMissing);
                }
            }
            catch (Exception x) { ShortcutLog("cloudedborn: " + why + " threw " + x.GetType().Name); targets = null; }
            finally { if (own) try { InWorldSubState.AutoVenuPlacementData.Shutdown(); } catch (Exception) { } }
            if (targets == null) { CbDiag("cloudedborn: " + why + " targets unknown: page all"); CbPageAll(why, false, null); return; }
            int born = 0;
            foreach (ulong id in targets) if (CbIndex(id) >= 0) { born++; CbFirst(LotManager.GetLot(id), why); }
            sCbEpBorn += born;
            CbDiag("cloudedborn: " + why + " rows=" + rows + " targets=" + targets.Count + " born=" + born);
        }

        public class CbEpVenueHook
        {
            public void RequiredHook()
            {
                try { if (InWorldSubState.ShouldPlaceRequiredEPVenues()) CbEpVenues("ep venue placement"); }   // EA's own first gate
                catch (Exception x) { ShortcutLog("cloudedborn: ep venue placement threw " + x.GetType().Name); }
                RequiredOrig();
            }
            public void RequiredOrig() { } // receives InWorldSubState.PlaceRequiredEPVenues's original body

            public void WizardHook()
            {
                try
                {
                    WorldType t = GameUtils.GetCurrentWorldType();   // EA's own first gate of PlaceLotWizardCheck
                    if (!GameStates.IsNewGame && (t == WorldType.Base || t == WorldType.Downtown) && GameStates.PrevInWorldStateId == InWorldState.SubState.None
                        && !GameStates.WorldMoveRequested) CbEpVenues("ep venue wizard");
                }
                catch (Exception x) { ShortcutLog("cloudedborn: ep venue wizard threw " + x.GetType().Name); }
                WizardOrig();
            }
            public void WizardOrig() { } // receives InWorldSubState.PlaceLotWizardCheck's original body
        }

        static void CbFirst(Lot lot, string why)
        {
            if (lot == null || CbCount() <= 0) return;
            try { if (CbIndex(lot.LotId) >= 0 && CbPageIn(lot.LotId, why)) PatchCounters()[1956]++; }
            catch (Exception x) { ShortcutLog("cloudedborn: " + why + " threw " + x.GetType().Name); }
        }

        // the live must-load scan (once a second): lots whose live facts are not cloudable go to sCbMust
        static void CbScan()
        {
            sCbMust.Clear();
            CbCountPendingSituations();
            Household hh = Household.ActiveHousehold;
            Lot active = LotManager.ActiveLot;
            Vector3 cam = CameraController.GetTarget();
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            bool refsKnown, scriptKnown;
            Dictionary<ulong, bool> refs = CldSimRefs(sims, out refsKnown), scriptRefs = CldScriptRefs(out scriptKnown);
            bool future = GameUtils.IsFutureWorld();
            int n = CloudedNative.Count();
            for (int i = 0; i < n; i++)
            {
                ulong id = CloudedNative.Id(i);
                Lot lot = LotManager.GetLot(id);
                int r;
                CloudedCore.LotFacts f = new CloudedCore.LotFacts();
                try
                {
                    if (lot == null) continue;   // gone from the world: nothing to fill (native logs it)
                    CldFacts(f, lot, hh, active, cam, sims, refs, refsKnown, CloudedWorldTypes.FutureRefuses(future, CwtOn(), sCwtHooked, lot.IsResidentialLot, CwtLivePickServed(lot.LotId)));
                    if (f.HouseholdKnown == CloudedCore.kYes) CldScriptFact(f, lot, scriptRefs, scriptKnown);
                    // the lot's contents were judged by the mark; live, only who is near it or needs it can change the answer
                    f.Objects = (int)CloudedNative.Expect(Lo(id), Hi(id), 0); f.ObjectsScanned = CloudedCore.kYes; f.PinnedObject = null;
                    bool vac = (CloudedNative.Expect(Lo(id), Hi(id), 3) & 2) != 0;
                    r = CloudedCore.Decide(f, vac, VnOn());
                    bool keeps = (CloudedNative.Expect(Lo(id), Hi(id), 3) & CloudedCore.kFlagKeeps) != 0;   // docs/370 sec. 56: kept objects in use = page in
                    if (HbUnitBorn(id) > 0) r = HbLive(lot, f, vac, r);   // docs/370 §44 unit member (its NPC homes go through UdLive)
                    else if (r != CloudedCore.kCloudable && UdOn() && !keeps && (UnloadDesimCore.Lifts(r) || (r == CloudedCore.kTombOrShell && f.ApartmentUnit == CloudedCore.kYes))) r = UdLive(lot, f, vac, r);   // docs/370 §42; §48 B2: a vacant apartment unit
                    if (r == CloudedCore.kCloudable) r = CbSpecialMust(lot, id);   // docs/370 sec. 70
                    if (r == CloudedCore.kCloudable) r = CbProxyMust(lot, id);   // docs/370 sec. 52: row-driven due rules
                }
                catch (Exception) { r = CloudedCore.kUnknownFact; }
                if (r != CloudedCore.kCloudable) sCbMust.Add(new KeyValuePair<ulong, int>(id, r));
            }
        }

        // docs/370 12.3 (O4): situations new since the last scan whose lot is still born (a pending lot reads empty to EA code).
        // The set keeps only live situations, so it cannot grow past the game's own list. Counter [1960].
        static Dictionary<Sims3.Gameplay.Autonomy.Situation, bool> sCbSeenSit = new Dictionary<Sims3.Gameplay.Autonomy.Situation, bool>();
        static void CbCountPendingSituations()
        {
            try
            {
                Dictionary<Sims3.Gameplay.Autonomy.Situation, bool> now = new Dictionary<Sims3.Gameplay.Autonomy.Situation, bool>();
                foreach (Sims3.Gameplay.Autonomy.Situation s in new List<Sims3.Gameplay.Autonomy.Situation>(Sims3.Gameplay.Autonomy.Situation.sAllSituations))
                {
                    if (s == null) continue;
                    now[s] = true;
                    if (sCbSeenSit.ContainsKey(s)) continue;
                    Lot l = s.Lot;
                    if (l != null && CbIndex(l.LotId) >= 0) PatchCounters()[1960]++;
                }
                sCbSeenSit = now;
            }
            catch (Exception) { }
        }

        static void CbStep(double tickMs)
        {
            int n = CbCount();
            if (GameStates.IsTravelling || GameStates.IsWorldShuttingDown || GameStates.IsGameShuttingDown) return;
            ScStep();   // docs/370 §67: the save-complete re-cloud hands its next lot to the re-cloud job
            BuSaveDetach();   // docs/370 §71.4: parked urns leave the groups again once the save is written
            RcStep();   // a queued harness re-cloud (docs/370 §29), before the fill: it needs no born lot left
            if (sCbChecks.Count > 0 && !sCbFreezeChecks) { sCdOwn++; try { CbRunChecks(); } finally { sCdOwn--; } }   // also after the last born lot is in; replays are our own ops (§49)
            MtSweep();  // docs/370 sec. 62 map tags of lots paged in by any path reattach
            RhTick();   // docs/370 sec. 52.5 held jobs rebound once their rabbit holes are in
            RhHhTick();   // docs/370 sec. 74 household commute log + late-wait record (no-op when off)
            UdTick();   // docs/370 §42 walk-offs in flight
            CdStep();   // docs/370 §49 create detector (off unless kCloudedCreateDetect)
            CiGhostTick();   // docs/370 §65.11 urn ghosts waiting to go off screen
            CtsTick();  // docs/370 §61 a held time-statue type changed holder: its lot pages in first
            if (n <= 0 || sCbSaving) return;   // §53 S3: a save waits for the pending checks; no new page-in starts meanwhile
            CbClock();
            if (GameStates.IsEditTownState) { CbPageAll("edit town", false, null); return; }
            if (GameStates.IsPlayFlowState) { CbPageAll("play flow", true, null); return; }
            if (!GameStates.IsLiveState) return;
            HbSplitCheck();   // docs/370 §44: once per session, a unit split at load pages in
            long now = CbNowUs();
            if (now >= sCbNextScan) { sCbNextScan = now + 1000000; CbScan(); }
            while (sCbMust.Count > 0)
            {
                ulong id = sCbMust[0].Key; int r = sCbMust[0].Value; sCbMust.RemoveAt(0);
                if (CbBackedOff(id) || CbIndex(id) < 0) continue;
                if (r == CloudedCore.kUnknownFact || r == CloudedCore.kNoHousehold) PatchCounters()[1958]++;   // unknown scope counts as household
                CbPageIn(id, "must-load: " + CloudedCore.Name(r));
                return;   // one per frame
            }
            if (CdPageOne()) return;   // §49: a lot an object was created on, fail-closed, one per frame
            if (sCbHold || Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Pause) return;   // background fill: never while paused (or held)
            ulong best = 0; float bestD = float.MaxValue;
            Vector3 cam = CameraController.GetTarget();
            for (int i = 0; i < n; i++)
            {
                ulong id = CloudedNative.Id(i);
                if (CbBackedOff(id) || RcIsOut(id)) continue;   // a re-clouded lot comes back on a must-load, never by the fill
                Lot lot = LotManager.GetLot(id);
                float d = lot == null ? float.MaxValue - 1 : CldDist(cam, lot);
                if (d < bestD) { bestD = d; best = id; }
            }
            if (best == 0) return;
            double need = CloudedCore.EstimateMs((int)CloudedNative.Expect(Lo(best), Hi(best), 0));
            if (!CloudedCore.SlackStep(ref sCbBank, tickMs, need)) return;
            long t0 = CbNowUs();
            CbPageIn(best, "fill");
            sCbBank -= (CbNowUs() - t0) / 1000.0;
        }

        // real-time loop (Sleep(0): once a frame, also while paused); ends with the world
        class CbTask : Task
        {
            readonly int mEp;
            public CbTask(int ep) { mEp = ep; }
            public override void Simulate()
            {
                int ep = mEp;
                long last = CbNowUs();
                try
                {
                    while (RecloudCore.TaskRuns(ep, sCbEpoch, GameStates.IsWorldShuttingDown))
                    {
                        long now = CbNowUs();
                        double tickMs = (now - last) / 1000.0;
                        last = now;
                        try { CbStep(tickMs); }
                        catch (Exception x) { ShortcutLog("cloudedborn: step threw " + x.GetType().Name + ": " + x.Message); }
                        Simulator.Sleep(0);
                    }
                }
                finally { if (sCbTaskEp == ep) sCbTaskEp = -1; }
            }
        }

        // harness check (reflect_call Ts3Fixes.Fixes.CloudedBornCheck): "status" = born lots left; "npcpick" = EA's NPC
        // move-in pick (null predicate), which pages every vacant born lot in first
        public static int CloudedBornLeft() { return CbCount(); }   // harness until: born lots left (-1 native off)

        public static string CloudedBornCheck(string op)
        {
            if (op == "careers" || op == "careers-base") return CbCareersCheck(op == "careers-base");
            if (op == "rhhh" || op == "rhhhreaders" || op == "commute" || op == "commute-base") return RhHhCheck(op);   // docs/370 sec. 74 (CloudedRabbitHoleHousehold.cs)
            if (op == "rhlive" || op == "rhquery" || op == "rhjoblist" || op == "rhrecloud") return RhLiveCheck(op);
            if (op == "maptagstats") return MtStats();   // docs/370 sec. 62 (CloudedMapTag.cs)
            if (op == "maptagprobe") return MtProbe();
            if (op == "maptagreset" || op == "maptagpos" || op == "maptagpos-base") return MtCheck(op);
            if (op == "rhqstats") return RhqStats();   // docs/370 sec. 69 (CloudedRhQuery.cs)   // docs/370 sec. 68 (CloudedRabbitHoleLive.cs)   // docs/370 sec. 52.5 (CloudedProxy.cs)
            int n = CbCount();
            if (n < 0) return "cloudedborn: REFUSED native born not live";
            // re-cloud on demand (docs/370 §75, CloudedRecloud.cs): recloud[:<hex id>], recloud-in[:<hex id>], recloud-spawn, recloud-status
            if (op != null && op.StartsWith("recloud")) return RcHarness(op) ?? "recloud: REFUSED unknown op " + op;
            if (op == "npcpick")
            {
                int before = PatchCounters()[1956];
                Lot l = LotManager.SelectRandomLotForNPCMoveIn(null);
                string r = "cloudedborn: npcpick lot " + (l == null ? "none" : "0x" + l.LotId.ToString("X16")) + " forced " + (PatchCounters()[1956] - before) + " left " + CbCount();
                DiagLine(r);   // the queue's logRequire reads ts3native.log, not the reflect answer (rerun9: 0 lines though the step ran)
                return r;
            }
            if (op == "roundtrip") return CbRoundTrip();
            if (op == "ids" || op == "idsrefs") return CiCheckOp(op == "idsrefs");   // docs/370 sec. 65 stable ids
            if (op == "urns" || op == "urnsref") return BuUrnsOp(op == "urnsref");   // docs/370 §71.4 dead Sims' relationship / family-tree hash
            if (op == "script" || op == "scriptref") return BsCensusOp(op == "scriptref");   // docs/370 §64.5 per-object script-state hash
            if (op != null && op.StartsWith("deadrel")) return CiDeadRelOp(op);   // docs/370 sec. 65: dead Sim relationships + family tree hash
            if (op == "ghostout" || op == "ghoststate" || op == "ghostspawn") return CiGhostOp(op);   // docs/370 sec. 65.11: ghost rule queue step
            // docs/370 §60 B3/B4: venue-type equality at the mark and at page-in (no = 0 expected), EA venue placement page-ins
            if (op == "venuetype")
            {
                string v = "cloudedborn: venuetype mark yes " + sCbVenueMarkYes + " no " + sCbVenueMarkNo + " page-in yes " + sCbVenuePageYes + " no " + sCbVenueMismatch
                    + " ep-venue runs " + sCbEpRuns + " born " + sCbEpBorn + " left " + n;
                DiagLine(v);
                return v;
            }
            if (op.StartsWith("catchup")) return CxCheck(op);   // docs/370 §54 harness
            if (op == "venuenpc" || op == "venuehh") return VnVisitCheck(op == "venuehh");   // docs/370 §43 lever 1
            if (op.StartsWith("savecomplete-")) return ScHarness(op);   // docs/370 §67
            if (op == "desimhome" || op == "desimhomepos") return UdHomeCheck(op == "desimhomepos");   // docs/370 §42: a de-instantiated resident comes home (destination page-in)
            if (op == "desimstate") return UdState();   // docs/370 §42: fades by kind, inventory stashed / restored, beds released
            // harness (docs/370 §20): force the §17 script spawn on a still-born lot (EA's TrySpawnWeatherStone did not land on one in rerun12).
            // Same shape as EA's: an object made out of the world, placed with FindGoodLocation near a vacant community lot, added to the world.
            if (op == "spawn") { sCdOwn++; try { return CbForceSpawn(); } finally { sCdOwn--; } }   // the harness spawn is our own op (§49)
            // harness (docs/370 §53 S3): page one born lot in (one with architecture first: its twins are what a save mid-check
            // kept) and freeze its check until the next save starts, so the save lands inside the page-in window
            if (op == "pageinsave") return CbPageInForSave();
            if (op == "savedups") return CbSaveDups();
            // harness: keep born lots unfilled so a save lands mid-fill (rerun10: the fill was done in 1 s, no manifest was written)
            if (op == "hold") { sCbHold = true; DiagLine("cloudedborn: hold left " + n); return "cloudedborn: hold left " + n; }
            // harness: did this world's first-visit mark run (a vacation world loads through travel, not a new game)? markforce runs
            // the same mark when the load asked for it (pending) but EA's StartupComplete hook never fired it; nothing else changes
            if (op == "markworld" || op == "markforce")
            {
                string cur = GameUtils.GetCurrentWorld().ToString();
                string how = "";
                if (op == "markforce" && sCbMarkedWorld != cur && sCbMarkPending)
                {
                    sCbMarkPending = false;
                    try { CbMark(); how = " forced=yes"; }
                    catch (Exception x) { how = " forced=threw-" + x.GetType().Name; }
                }
                string m = "cloudedborn: markworld world=" + cur + " marked=" + (sCbMarkedWorld == cur ? "yes" : "no") + " pending=" + (sCbMarkPending ? "yes" : "no")
                    + " born=" + n + " travelling=" + (GameStates.IsTravelling ? "yes" : "no") + " vacation=" + (GameUtils.IsOnVacation() ? "yes" : "no") + how;
                DiagLine(m);
                return m;
            }
            // harness: a repro's first game must be a first visit (the mark); a skip list from an earlier job would make it a born game
            if (op == "clean") return "cloudedborn: clean skip lists " + CloudedNative.Mark(4, 0, 0, 0, 0, 0, 0);
            int[] c = PatchCounters();
            return "cloudedborn: status left " + n + " marks " + c[1952] + " ok " + c[1953] + " failed " + c[1954] + " refills " + c[1955] + " forced " + c[1956]
                + " manifests " + c[1957] + " unknown " + c[1958] + " differs " + c[1959] + " sitpending " + c[1960] + " checks " + sCbChecks.Count;
        }

        static bool sCbFreezeChecks;   // harness pageinsave: checks wait until a save starts (CbSaveFlush clears it)
        static ulong sCbSaveProbe;     // harness: the lot pageinsave paged in; kept across the reload for savedups

        static string CbPageInForSave()
        {
            ulong pick = 0; bool arch = false;
            for (int i = 0; i < CbCount() && !arch; i++)
            {
                ulong id = CloudedNative.Id(i);
                Lot lot = LotManager.GetLot(id);
                if (lot == null || lot.Household != null || CbBackedOff(id)) continue;   // household lots are never forced
                bool a = false;
                foreach (GameObject g in CbSpawns(lot)) if (CbArchObj(g)) { a = true; break; }
                if (pick == 0 || a) { pick = id; arch = a; }
            }
            string r;
            if (pick == 0) r = "cloudedborn: pageinsave none";
            else
            {
                sCbFreezeChecks = true;
                bool ok = CbPageIn(pick, "harness pageinsave");
                if (ok) sCbSaveProbe = pick; else sCbFreezeChecks = false;
                r = "cloudedborn: pageinsave lot=0x" + pick.ToString("X16") + " arch=" + (arch ? 1 : 0) + " in=" + (ok ? 1 : 0) + " checks " + sCbChecks.Count;
            }
            DiagLine(r);
            return r;
        }

        // after the reload: the probe lot holds no architecture pair (same class at the same spot) and no world-builder data object
        static string CbSaveDups()
        {
            Lot lot = sCbSaveProbe == 0 ? null : LotManager.GetLot(sCbSaveProbe);
            string r;
            if (lot == null) r = "cloudedborn: savedups none";
            else
            {
                Dictionary<string, int> seen = new Dictionary<string, int>();
                int twins = 0, arch = 0;
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null || !CbArchObj(g)) continue;
                    arch++;
                    Vector3 p = g.Position;
                    string key = g.GetType().Name + "@" + Math.Round(p.x, 1) + "," + Math.Round(p.y, 1) + "," + Math.Round(p.z, 1);
                    int c; seen.TryGetValue(key, out c); seen[key] = c + 1;
                    if (c > 0) twins++;
                }
                int wbd = lot.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>().Length;
                r = "cloudedborn: savedups lot=0x" + sCbSaveProbe.ToString("X16") + " arch=" + arch + " twins=" + twins + " wbd=" + wbd;
            }
            DiagLine(r);
            return r;
        }

        static string CbForceSpawn()
        {
            int n = CbCount();
            List<string> skips = new List<string>();   // cb1f: the "none placed" answer names each lot's reason (repro polls, never a silent skip)
            for (int i = 0; i < n; i++)
            {
                ulong id = CloudedNative.Id(i);
                Lot lot = LotManager.GetLot(id);
                string skip = lot == null ? "no lot" : lot.Household != null ? "household" : null;   // household / unknown lots are never touched
                if (skip != null) { skips.Add(id.ToString("X16") + " " + skip); continue; }
                // rerun6: the only born lot already held a script spawn, so the kept path is exercised by that object (CbClearEnsure
                // keeps it and logs "kept lot= spawns=N"): answer with it, a real proof, not a refusal. Architecture (Stairs, Pool) is
                // lot content, not a spawn (§31): it does not count, a stone is placed beside it.
                GameObject have = null;
                foreach (GameObject g in CbSpawns(lot)) if (!CbArchObj(g)) { have = g; break; }
                if (have != null)
                {
                    string er = "cloudedborn: spawn lot=0x" + id.ToString("X16") + " class " + have.GetType().Name + " existing left " + CbCount();
                    DiagLine(er);
                    return er;
                }
                GameObject o = null; string cls = "WeatherStone";
                try { o = GlobalFunctions.CreateObjectOutOfWorld("WeatherStone", ProductVersion.EP8, null, null) as GameObject; } catch (Exception) { }
                if (o == null) { cls = "CarServiceSedan"; try { o = GlobalFunctions.CreateObjectOutOfWorld("CarServiceSedan", ProductVersion.BaseGame, null, null) as GameObject; } catch (Exception) { } }
                if (o == null) { skips.Add(id.ToString("X16") + " object not created"); continue; }
                bool placed = false;
                try { placed = GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(lot.Position), false); } catch (Exception) { }
                if (!placed || o.LotCurrent == null || o.LotCurrent.LotId != id) { try { o.Destroy(); } catch (Exception) { } skips.Add(id.ToString("X16") + " no free spot on lot"); continue; }
                // EA's PlaceAtGoodLocation only sets position and facing; TrySpawnWeatherStone adds the stone to the world after it.
                // rerun14: without this the saved stone was out of the world and NRaas ErrorTrap destroyed it on the reload (§22)
                try { o.AddToWorld(); } catch (Exception) { }
                if (!o.InWorld) { try { o.Destroy(); } catch (Exception) { } skips.Add(id.ToString("X16") + " not in world after add"); continue; }
                string r = "cloudedborn: spawn lot=0x" + id.ToString("X16") + " class " + cls + " left " + CbCount();
                DiagLine(r);
                return r;
            }
            string none = "cloudedborn: spawn none placed (born " + n + ") skips " + string.Join("; ", skips.ToArray());
            DiagLine(none);
            return none;
        }

        // save round trip gate: every lot of the world file's skip list (vanilla first-visit count + class census) that is not born
        // now holds exactly its vanilla content; differing lots are named. Worth is not compared (bills and depreciation move it).
        static string CbRoundTrip()
        {
            int listed = 0, equal = 0, pending = 0;
            List<string> diff = new List<string>();
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                uint lo = Lo(lot.LotId), hi = Hi(lot.LotId), count = CloudedNative.ListRow(lo, hi, 0);
                if (count == uint.MaxValue) continue;
                listed++;
                if (CbIndex(lot.LotId) >= 0) { pending++; continue; }
                CbLotState st = CbState(lot, lot.LotId);   // without the random fruit, as marked
                CiPageIn(lot, lot.LotId, st.Ids, st.Classes, "roundtrip");   // docs/370 sec. 65
                int now = st.Count;
                uint census = st.Census, want = CloudedNative.ListRow(lo, hi, 1);
                if (now == (int)count && census == want) equal++;
                else
                {
                    diff.Add("0x" + lot.LotId.ToString("X16") + " objects " + now + "/" + count + " census " + census.ToString("x8") + "/" + want.ToString("x8"));
                    // names the differing classes (docs/370 §35: rerun6 ip 113/105 with no class named); one line per lot (470-char cap)
                    List<string> mark, markLv;
                    string cd = sCbMarkClasses.TryGetValue(lot.LotId, out mark) ? CloudedCore.ClassDiff(mark, st.Classes) : "mark classes not in this session";
                    string lvd = sCbMarkLv.TryGetValue(lot.LotId, out markLv) ? CloudedCore.LevelDiff(markLv, st.Lv) : "mark classes not in this session";
                    if (markLv != null) CbSumDiff(markLv, st.Lv);
                    CbDiag("cloudedborn: roundtrip-diff lot=0x" + lot.LotId.ToString("X16") + " objects " + now + "/" + count + " native " + st.Native + " sims " + st.Sims + " diff " + (cd.Length > 0 ? cd : "none") + " leveldiff " + (lvd.Length > 0 ? lvd : "none"));
                }
            }
            string r = "cloudedborn: roundtrip listed " + listed + " equal " + equal + " differs " + diff.Count + " pending " + pending;
            if (diff.Count > 0) r += " [" + string.Join("; ", diff.ToArray()) + "]";
            CbDiag(r);
            CbDiag(CloudedCore.Summary(GameUtils.GetCurrentWorld().ToString(), listed, equal, diff.Count, pending, sCbSumKept, sCbSumHidden, sCbSumTwins, sCbSumUnpaired, CloudedCore.TopTokens(sCbSumClasses, 12)));
            int[] cc = PatchCounters();
            DiagLine("cloudedborn: counters marks " + cc[1952] + " ok " + cc[1953] + " failed " + cc[1954] + " forced " + cc[1956] + " unknown " + cc[1958] + " differs " + cc[1959] + " sitpending " + cc[1960]);
            return r;
        }

        public class CbLotHook
        {
            public void MoveInHook(Household household, bool bOnLoad)
            {
                if (!bOnLoad) CbFirst((Lot)(object)this, "move-in");   // before EA reads the lot (beds, bills, worth)
                MoveInOrig(household, bOnLoad);
            }
            public void MoveInOrig(Household household, bool bOnLoad) { } // receives Lot.MoveIn(Household,bool)'s original body
            // EA's MoveOut reads the mailbox, house parties and shared inventories on the lot: a born NPC home (desim stub,
            // descendant pick, story progression) pages in first. Household homes are never born (rules 3-5).
            public Household MoveOutHook(Household household)
            {
                CbFirst((Lot)(object)this, "move-out");
                return MoveOutOrig(household);
            }
            public Household MoveOutOrig(Household household) { return null; } // receives Lot.MoveOut(Household)'s original body
        }

        // FoodTruckBase.OneShotRouteToLot and its IceCreamTruck override read mDestinationLot.GetObjects<(Wide)ParkingSpace>() after
        // DoRoute (the drive yields many passes), so a page-in at route start has its script init done before the read [inferred].
        // A null destination is picked inside EA's body (FindLotToEndService); that path never reads parking (the truck fades out).
        public abstract class CbTruckHook : Sims3.Gameplay.Objects.Vehicles.FoodTruckBase
        {
            void PageDest() { Lot l = mDestinationLot; if (l != null && l.IsCommunityLot) CbFirst(l, "food truck destination"); }
            public void RouteHook() { PageDest(); RouteOrig(); }
            public void RouteOrig() { } // receives FoodTruckBase.OneShotRouteToLot's original body
            public void IceHook() { PageDest(); IceOrig(); }
            public void IceOrig() { } // receives IceCreamTruck.OneShotRouteToLot's original body
        }

        public class CbHooks
        {
            // EA's own structural filter of the pick, so only lots it could return load
            static bool NpcCandidate(Lot l) { return !l.IsWorldLot && !l.IsReservedForPlayer && !l.IsApartmentLot && !l.IsDormitoryLot; }

            public static Lot NpcPickHook(LotManager.LotPredicate predicate)
            {
                try { CbPageAll("npc move-in pick", true, NpcCandidate); } catch (Exception x) { ShortcutLog("cloudedborn: npc pick threw " + x.GetType().Name); }
                Lot r = NpcPickOrig(predicate);
                CbFirst(r, "npc move-in lot");   // a null-predicate caller may get a born community lot
                return r;
            }
            public static Lot NpcPickOrig(LotManager.LotPredicate predicate) { return null; } // receives the original body

            public static Lot ChooseLotHook(List<Lot> candidates, Sim sim, string confirmText, bool doFundsCheck)
            {
                if (candidates != null) foreach (Lot l in new List<Lot>(candidates)) CbFirst(l, "real estate");
                return ChooseLotOrig(candidates, sim, confirmText, doFundsCheck);
            }
            public static Lot ChooseLotOrig(List<Lot> candidates, Sim sim, string confirmText, bool doFundsCheck) { return null; } // receives the original body

            public static bool MovingShowHook(IMovingModel model)
            {
                try { CbPageAll("move dialog", true, null); } catch (Exception x) { ShortcutLog("cloudedborn: move dialog threw " + x.GetType().Name); }
                return MovingShowOrig(model);
            }
            public static bool MovingShowOrig(IMovingModel model) { return false; } // receives the original body

            // docs/370 §27: EA's world-start step decides on HasData (any world-builder data object left) before it destroys them
            // all; the mark keeps that answer per lot (flag 8) so a page-in replays it the same way. Read only, then EA's body.
            public static void WbCompleteHook()
            {
                try { if (ShortcutOn("cloudedborn")) sCbWbData = Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.HasData ? 1 : 0; } catch (Exception) { sCbWbData = -1; }
                WbCompleteOrig();
                try { if (ShortcutOn("cloudedborn")) { CbActiveLotLine("world-start"); CbTombWorldStart(); CbAdvKeysSeed("world-start"); DiagLine("cloudedborn: venue-type set from list " + sCbVenueSet + " lots"); } } catch (Exception) { }
                // last post-world initializer done: the mark sees EA's whole world-start state, the one a page-in replay rebuilds
                if (!sCbMarkPending) return;
                sCbMarkPending = false;
                try { if (ShortcutOn("cloudedborn")) CbMark(); }
                catch (Exception x) { string t = "cloudedborn: mark threw " + x.GetType().Name + ": " + x.Message; ShortcutLog(t); DiagLine(t); }
            }
            public static void WbCompleteOrig() { } // receives the original body
        }
    }
}
