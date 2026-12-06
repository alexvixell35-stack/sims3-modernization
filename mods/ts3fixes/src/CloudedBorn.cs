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
        [MethodImpl(MethodImplOptions.InternalCall)] public static extern int PagedExt(uint lo, uint hi, uint ext);   // docs/370 §78.2: ext word of a re-cloud page row (-1 no row, -2 not paged)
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
    // fill runs whatever the switch says: a lot is never left empty. Counters [6003] marks, [6004] page-ins ok, [6005]
    // page-ins failed, [6006] refills, [6007] forced-first loads (real estate, move-in, Edit Town, Play Flow), [6008]
    // manifests read, [6009] unknown-scope page-ins, [6010] census differs, [6011] situations created on a pending lot (docs/370 12.3),
    // [6012] EnsureLotObjects placeholders removed before a page-in (docs/370 §13).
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
            ApplyCloudedTimePortal();  // docs/370 §77, inert while kCloudedTimePortal is off (counts only)
            ApplyCloudedAdvKeys();     // docs/370 §70.4 (CloudedSpecial.cs): pre-hooks on EA's AdventureKeys readers, inert without kExtAdvKeys rows
            ApplyCloudedWeatherStone();   // docs/370 §63
            ApplyCloudedSpawnerSweep();   // docs/380 S5 S6 S9 S21 S24 (CloudedSpawnerSweep.cs), inert while its sub-switches are off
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
            sCbChecked = false; sCbMarkedWorld = null; SpTravelHook();
            RcWorldLoaded();   // re-cloud (CloudedRecloud.cs): this world's state starts empty
            if (!CbLive()) return;
            sCbEpoch++; sCbBornT0 = -1; sCbHold = false; sCbFreezeChecks = false; sCbBank = 0; sCbBackoff.Clear(); sCbFails.Clear(); sCbSettle.Clear(); sCbMust.Clear(); sCbSeenSit.Clear(); sCbHhBorn.Clear(); sCbNextScan = 0; UdReset(); CbChestReset(); ScReset();
            // docs/370 §92: a travel / save load pages born lots in before this event (Sim.InternalOnSetLotCurrent -> VnDest; OL
            // c1205c13: 20 of 28). Their checks, kept / arch lists and data-object notes stay (CbWorldQuit drops the last world's);
            // EA's world start still runs on those lots, so their check skips our replay of it. sCbPageIn holds this load's checks only.
            sCbChecks.RemoveAll(c => LotManager.GetLot(c.Id) == null);
            foreach (CbCheck c in sCbChecks) c.PreStart = true;
            sCbPageIn.Clear();
            int n = -1;
            try
            {
                ulong g = LoadSaveManager.GetCurrentGameGuid(); long t = SimClock.CurrentTicks;
                n = CloudedNative.Open(GameUtils.GetCurrentWorld().ToString(), Lo(g), Hi(g), Lo((ulong)t), Hi((ulong)t));
                CiResWorld(n > 0);   // docs/370 §65.8: native id reserve starts empty, born lots' mark ids go in
                if (n > 0 && !GameStates.IsNewGame) PatchCounters()[6008]++;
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
            RcWorldQuit(); ScReset(); sSpRecs.Clear(); BuReset(); BsReset(); TpWorldQuit();
            sCbChecks.Clear(); sCbKept.Clear(); sCbHidden.Clear(); sCbArch.Clear(); sCbWbdOurs.Clear(); sCbWbdForeign.Clear();   // §92: not at the next load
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
            sCbMarkClasses.Clear(); sCbMarkLv.Clear(); CiMarkClear(); CbSnapClear(); sCbPageIn.Clear();
            sCbSumKept = sCbSumHidden = sCbSumTwins = sCbSumUnpaired = sCbSumKeepLots = sCbSumProxy = sCbSumNpcHomes = 0; sCbSumClasses.Clear();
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
            CloudedCore.GenericLift = GnOn(); GnSnapReset();   // docs/376 GC-2 (CloudedGeneric.cs)
            CloudedCore.SmallReplaysLift = ShortcutOn("cloudedborn") && Instantiator.kCloudedSmallReplays;   // docs/370 §63
            CloudedCore.TimePortalLift = TpOn();   // docs/370 §77 (CloudedTimePortal.cs)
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
                    bool vacant = CloudedCore.VacantRow(f, vacantOn);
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
                        if (vacant && f.Occupied == CloudedCore.kYes) sCbSumNpcHomes++;   // NPC home row (VacantRow under unloaddesim)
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
            if (CloudedNative.Mark(2, 0, 0, 0, 0, 0, 0) >= 0) PatchCounters()[6003]++;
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
            CbDiag("cloudedborn: npc-homes world " + GameUtils.GetCurrentWorld() + " marked " + sCbSumNpcHomes + " unloaddesim " + UdOn());   // NPC home rows (CloudedCore.VacantRow)
            sCbMarkedWorld = GameUtils.GetCurrentWorld().ToString();
        }

        // docs/370 §37: every clouded diag line goes out whole, split in "+ " pieces of at most 470 (DiagLine keeps 470)
        static void CbDiag(string s) { foreach (string p in CloudedCore.DiagPieces(s, CloudedCore.kDiagMax)) DiagLine(p); }

        // this session's totals for the end summary (reset with the mark, like sCbMarkClasses)
        static int sCbSumKept, sCbSumHidden, sCbSumTwins, sCbSumUnpaired, sCbSumKeepLots, sCbSumProxy, sCbSumNpcHomes;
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
        static bool CbRandomObj(GameObject g) { return g.Parent is Sims3.Gameplay.Objects.Gardening.Plant || SwStock(g); }   // docs/380 S21: pedestal stock

        // the lot as the check compares it: native count, class census and worth without the random objects (Rand of them)
        // docs/370 §84: EA's load rule for one object (CloudedCore.HeldKind); the parent walk is bounded (slot chains are short)
        static int CbHeldKind(GameObject g)
        {
            Inventory inv = g.ItemComp != null ? g.ItemComp.InventoryParent : null;
            bool carried = false;
            Sims3.Gameplay.Interfaces.IGameObject p = g.Parent;
            for (int i = 0; p != null && i < 8 && !carried; i++) { carried = p is Sim; GameObject pg = p as GameObject; p = pg != null ? pg.Parent : null; }
            return CloudedCore.HeldKind(g.InInventory, inv != null && inv.Owner is Sim, carried);
        }

        class CbLotState { public int Count, Rand, Sims, Native, Held, SimHeld, Outside; public List<string> Odd = new List<string>();public uint Census, Worth, HeldCensus; public List<string> Inv = new List<string>(); public List<ulong> Ids = new List<ulong>(); public List<string> Classes = new List<string>(), Lv = new List<string>(); public List<string> Rt; public List<ulong> RtIds = new List<ulong>(), SimIds = new List<ulong>(); public List<ObjectGuid> Kept; public List<CloudedCore.ObjRec> Recs; }
        static CbLotState CbState(Lot lot, ulong id) { return CbState(lot, id, null); }
        // carried: kept spawn ids of the save snap (§91): the same objects after the reload stay out, as they were at the save
        static CbLotState CbState(Lot lot, ulong id, List<ObjectGuid> carried)
        {
            CbLotState s = new CbLotState();
            int randValue = 0, keptValue = 0, kept = 0, visible = 0, sims = 0;
            List<string> rt = new List<string>();   // §83: the classes without inventory-held objects
            List<ObjectGuid> keep;
            sCbKept.TryGetValue(id, out keep);
            if (carried != null && carried.Count > 0)
            {
                keep = keep == null ? new List<ObjectGuid>() : new List<ObjectGuid>(keep);
                foreach (ObjectGuid o in carried) if (!keep.Contains(o)) keep.Add(o);
            }
            if (keep != null) s.Kept = new List<ObjectGuid>(keep);
            if (lot != null)
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null) continue;
                    if (g is Sim) { sims++; continue; }   // §59: a Sim in the lot vector is no lot content (gape3 bp park 70/69, census equal)
                    if (g is PlumbBob) continue;   // the selected Sim's global singleton (ICanExistNotOnLot, not in the native count): no lot content (c1205b: marked on a new-game lot, gone at the check)
                    visible++;
                    // script spawns kept beside the layer (docs/370 §17) are not lot content: out of count, census and worth
                    if (keep != null && keep.Contains(g.ObjectId)) { kept++; keptValue += g.Value; }
                    else if (CbRandomObj(g)) { s.Rand++; randValue += g.Value; }
                    else
                    {
                        int held = CbHeldKind(g);
                        if (held == CloudedCore.kHeldSim) { s.SimHeld++; s.SimIds.Add(g.ObjectId.Value); continue; }   // §84: Sim content (EA's load: native keeps it, script never lists it)
                        s.Classes.Add(g.GetType().FullName); s.Lv.Add(g.GetType().FullName + "@L" + g.Level); s.Ids.Add(g.ObjectId.Value);
                        // §83: an inventory-held object (round trip compares it as inventory content). §85: Held counts only the ones in
                        // this lot's own vector (the native Count holds them); one in the global manager (inv-home, EA's load) is listed by
                        // the lot query's world-lot pass but never counted, so subtracting it made save 278-48 vs reload 278-0 (c1205c7)
                        if (held == CloudedCore.kHeldLot) { if (CloudedCore.HeldInVector(World.GetManagerIdForObject(g.ObjectId), World.GlobalObjectManagerId.Value)) s.Held++; continue; }
                        rt.Add(g.GetType().FullName); s.RtIds.Add(g.ObjectId.Value);
                        // §94: listed by the lot query's world-lot pass (global manager, §85) but not in the native count; EA's load puts
                        // it in the lot's vector, so the reload's native count holds it. The round trip counts it at both ends.
                        if (!CloudedCore.HeldInVector(World.GetManagerIdForObject(g.ObjectId), World.GlobalObjectManagerId.Value)) { s.Outside++; s.Odd.Add(g.GetType().Name + "@global"); }
                        Inventory inv = g.Inventory;
                        if (inv != null)
                            foreach (InventoryStack st in inv.InventoryItems.Values)
                                if (st != null && st.List != null)
                                    foreach (InventoryItem it in st.List) s.Inv.Add(g.GetType().Name + ">" + (it == null || it.Object == null ? "<empty>" : it.Object.GetType().Name));
                    }
                }
            s.Census = CloudedCore.ClassCensus(s.Classes);
            s.HeldCensus = CloudedCore.ClassCensus(rt); s.Rt = rt;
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
            // §94 diag: the native vector's entries with no script object (in the count, never in the class census), by product key
            int vn = CloudedNative.LotCount(Lo(id), Hi(id));
            for (int i = 0; i < vn && s.Odd.Count < 16; i++)
            {
                ObjectGuid o = new ObjectGuid(CloudedNative.LotObject(Lo(id), Hi(id), i));
                if (Simulator.GetProxy(o) != null) continue;
                string key; try { key = World.ObjectGetProductKey(o).ToString(); } catch (Exception x) { key = x.GetType().Name; }
                s.Odd.Add("<no script> " + key);
            }
            // hidden as the lot holds them now, never more (§33)
            s.Count = CloudedCore.CountNow(native, s.Rand, kept, keptOff, hidden, visible);
            s.Worth = (uint)((int)CbWorth(id) - randValue - keptValue);
            return s;
        }

        // docs/370 §96: per-object detail for the object diff, numbers only (id, class ref, product key, tenth-unit position, parent / other owner lot, level).
        // Built at the save for every listed lot (its objects are gone by the reload compare), and on a lot whose check differs; never an equal lot at
        // the reload. The "<no script>" native entries of Odd follow as class-only keys.
        static List<CloudedCore.ObjRec> CbRecs(Lot lot, CbLotState s)
        {
            List<CloudedCore.ObjRec> l = new List<CloudedCore.ObjRec>(s.Ids.Count + 4);
            for (int i = 0; i < s.Ids.Count; i++)
            {
                CloudedCore.ObjRec r = new CloudedCore.ObjRec(); r.Id = s.Ids[i]; r.Class = i < s.Classes.Count ? s.Classes[i] : "";
                try
                {
                    GameObject g = GameObject.GetObject<GameObject>(new ObjectGuid(r.Id));
                    if (g != null)
                    {
                        ResourceKey rk = World.ObjectGetProductKey(g.ObjectId); r.HasKey = true; r.KT = rk.TypeId; r.KG = rk.GroupId; r.KI = rk.InstanceId;
                        Vector3 p = g.Position; r.HasPos = true; r.PX = (int)Math.Round(p.x * 10); r.PY = (int)Math.Round(p.y * 10); r.PZ = (int)Math.Round(p.z * 10);
                        r.Lv = g.Level;
                        Sims3.Gameplay.Interfaces.IGameObject par = g.Parent;
                        if (par != null) { r.OwnK = 1; r.OwnT = par.GetType().Name; r.OwnId = par.ObjectId.Value; }
                        else { Lot ol = g.GetOwnerLot(); if (ol != null && lot != null && ol != lot) { r.OwnK = 2; r.OwnId = ol.LotId; } }
                    }
                }
                catch (Exception) { }
                l.Add(r);
            }
            foreach (string o in s.Odd)
                if (o.StartsWith("<no script> ")) { CloudedCore.ObjRec r = new CloudedCore.ObjRec(); r.Class = "<no script>"; r.KeyStr = o.Substring(12); l.Add(r); }
            return l;
        }

        // §96 caps: <= 20 differing lots logged per pass (0 = the save-vs-reload pass, 1 = page-in checks this world); the rest are counted
        const int kCbOdLots = 20;
        static readonly int[] sCbOdLogged = new int[2], sCbOdMore = new int[2];
        // b's records are built here, only for a lot that differs and is under the cap; none = the check fields that differ, for a lot with no object row
        static void CbObjDiff(Lot lot, ulong id, string via, List<CloudedCore.ObjRec> a, CbLotState b, string none)
        {
            int w = via == "pagein" ? 1 : 0;
            if (sCbOdLogged[w] >= kCbOdLots) { sCbOdMore[w]++; return; }
            sCbOdLogged[w]++;
            try
            {
                if (b.Recs == null) b.Recs = CbRecs(lot, b);
                foreach (string ln in CloudedCore.ObjDiff(id, via, a, b.Recs, 40, w == 1 ? "classcount" : "id", none)) CbDiag(ln);
            }
            catch (Exception x) { DiagLine("cloudedborn: objdiff lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }
        // one differing check field for the "objdiff ... none" line (now/mark), only when it differs; "-" while none does
        static string CbF(string acc, string name, string now, string mark, bool differs) { return differs ? (acc.Length > 0 ? acc + " " : "") + name + "=" + now + (mark != null ? "/" + mark : "") : acc; }
        static void CbObjDiffMore(int w)
        {
            if (sCbOdMore[w] > 0) CbDiag("cloudedborn: objdiff more-lots=" + sCbOdMore[w] + (w == 1 ? " via=pagein" : ""));
            sCbOdMore[w] = 0; if (w == 0) sCbOdLogged[0] = 0;
        }

        // each marked lot's classes (diag only: names what a differing page-in or round trip lacks); bounded by one world's marked
        // lots, kept for the session (the round trip after a reload reads them, docs/370 §35), cleared at the next mark
        static readonly Dictionary<ulong, List<string>> sCbMarkClasses = new Dictionary<ulong, List<string>>();
        static readonly Dictionary<ulong, List<string>> sCbMarkLv = new Dictionary<ulong, List<string>>();   // the same with "@L<level>" (§37)

        static List<string> CbClasses(Lot lot)
        {
            List<string> names = new List<string>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !(g is Sim) && !(g is PlumbBob)) names.Add(g.GetType().FullName);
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
                if (g != null && !(g is Sim) && !(g is PlumbBob) && !g.HasBeenDestroyed && !e.Contains(g) && !p.Contains(g)) l.Add(g);   // PlumbBob: c1205b foreign lot (global singleton parked there)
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
            // NPC homes (VacantRow under unloaddesim) are born with a Household: they page in like a vacant home once the active
            // household is known (play flow: none yet; live: set). Unknown (still loading) stays -7 unlogged: the play flow / live retry pages it.
            Household ah = Household.ActiveHousehold;
            bool hhKnown = ah != null || GameStates.IsPlayFlowState;
            if (lot.Household != null && !hhKnown) return -7;
            if (!CloudedCore.BornHouseholdPageIn(lot.Household != null, hhKnown, lot.Household == ah, lot == LotManager.ActiveLot)) { if (!sCbHhBorn.ContainsKey(id)) { sCbHhBorn[id] = true; DiagLine("cloudedborn: household-born lot=0x" + id.ToString("X16") + " tries=" + (sCbFails.ContainsKey(id) ? sCbFails[id] : 0)); } return -7; }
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
            foreach (GameObject g in e) if (!g.HasBeenDestroyed) { g.Destroy(); PatchCounters()[6012]++; }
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

        // a script spawn placed on a born lot after its page-in but before its check (sv-smoke c1205c13 0x7D6F0014C9E07310: the
        // §63 stone path pages the drawn lot in, then places the stone on it; the check frames later read it as extra): kept like
        // one that was there before the page-in (§17), so check and round trip leave it out. Pending checks only (a finished
        // lot is plain world content, as in vanilla).
        static void CbKeepLate(GameObject g)
        {
            if (g == null || g.HasBeenDestroyed || g.LotCurrent == null) return;
            ulong id = g.LotCurrent.LotId;
            if (!sCbChecks.Exists(c => c.Id == id)) return;
            List<ObjectGuid> keep;
            if (!sCbKept.TryGetValue(id, out keep)) sCbKept[id] = keep = new List<ObjectGuid>();
            if (keep.Contains(g.ObjectId)) return;
            keep.Add(g.ObjectId);
            sCbSumKept++;
            int hidden; sCbHidden.TryGetValue(id, out hidden);
            CbDiag("cloudedborn: kept lot=0x" + id.ToString("X16") + " spawns=" + keep.Count + " hidden=" + hidden + " classes " + CloudedCore.ClassList(CbClassesOf(new List<GameObject> { g })) + " late");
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

        // docs/370 §89: a lot whose page-in check is still queued (CbRunChecks has not run CbFinish: arch twins, replay, reload-in)
        // is not judged yet; the round trip, the id check and the re-cloud status count it pending (c13 rerun2 read its row early)
        static bool CbNotDone(ulong id) { return CbIndex(id) >= 0 || sCbChecks.Exists(c => c.Id == id); }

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
        class CbCheck { public ulong Id; public int Rc, Passes, WbdLeft; public uint N, C, W, Flags; public string Why; public double Ms; public bool Replayed, PreStart; public int ReplayFail; public List<ObjectGuid> Dropped; }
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
            if (f == 1) PatchCounters()[6005]++;   // lots, not retries (rerun8: failed 23 = 2 lots at -21 + 3 lots' -7 retries)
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

        // docs/370 §93: EA's StartupComplete destroys every world-builder data object; one that settled on a paged-in lot after its
        // replay (bp c1205c13: 11 lots wbd-pending left=1, objects = mark + 1) was saved, and the reload's StartupComplete found it
        // (HasData) and destroyed it: 11 of 14 round-trip diffs. Destroyed only when it is exactly the lot's surplus over its mark,
        // never on a household lot. Returns how many went.
        static int CbWbdLateKill(Lot lot, CbCheck k)
        {
            if (lot.Household != null) return 0;
            List<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject> w = new List<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>();
            foreach (Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject o in lot.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>())
                if (o != null && !o.HasBeenDestroyed) w.Add(o);
            if (w.Count == 0 || CbState(lot, k.Id).Count - w.Count != (int)k.N) return 0;
            int n = 0;
            foreach (Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject o in w) try { o.Destroy(); n++; } catch (Exception) { }
            CbDiag("cloudedborn: wbd-late lot=0x" + k.Id.ToString("X16") + " destroyed=" + n + " passes=" + k.Passes);
            return n;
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
            sCbFreezeChecks = false;
            try { CtsTick(); } catch (Exception) { }   // §72: a changed statue holder pages in before the save (the reload takes the load's holders)
            if (sCbChecks.Count == 0 || !CbLive()) CbSaveSnapAfterFlush(travel);   // nothing to drain: the §82 snapshot now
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
                        k.Replayed = true; k.Dropped = CbDropArchTwins(lot, k.Id); k.ReplayFail = CbWorldStartReplay(lot, k.Flags); forced++;
                    }
                    swept = CbWbdSweep();
                }
            }
            catch (Exception x) { ShortcutLog("cloudedborn: save flush threw " + x.GetType().Name); }   // never block a save
            finally { sCbSaving = false; CbSaveSnapAfterFlush(travel); }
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
                uint r = SaveGameOrig(info, bIsTravelling);
                ScAfterSave(sc, bIsTravelling, r, ms);
                return r;
            }
            public static uint SaveGameOrig(LoadSaveFileInfo info, bool bIsTravelling) { return 0; } // LoadSaveManager.SaveGame
            public static uint SaveTravelHook() { long t0 = CbNowUs(); List<ulong> sc = ScPageInAll(); CbSaveFlush(true); double ms = (CbNowUs() - t0) / 1000.0; uint r = SaveTravelOrig(); ScAfterSave(sc, true, r, ms); return r; }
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
                if (lot != null && !k.Replayed) { k.Replayed = true; k.Dropped = CbDropArchTwins(lot, k.Id); if (!k.PreStart) { k.ReplayFail = CbWorldStartReplay(lot, k.Flags); CwtReplay(lot); } continue; }   // §92: EA's own world start ran on a pre-start lot
                if (lot != null) k.WbdLeft = lot.GetObjects<Sims3.Gameplay.WorldBuilderUtil.WorldBuilderData.WorldBuilderDataObject>().Length + CbStillOnLot(lot, k.Dropped);

                // docs/370 §93: a data object that settled on the lot after its replay never leaves; at the ceiling it goes (once:
                // a destroyed one is not counted again), then the check waits one more cap for it to leave the lot
                if (lot != null && k.WbdLeft > 0 && k.Passes >= CloudedCore.kWbdMaxPasses && CbWbdLateKill(lot, k) > 0) { k.Passes = CloudedCore.kWbdMaxPasses - CloudedCore.kCheckMaxPasses; continue; }
                if (lot != null && !CloudedCore.CheckAfterReplay(k.Passes, k.WbdLeft)) continue;
                sCbChecks.RemoveAt(i);
                CbFinish(k, lot);
            }
        }

        // docs/370 §84: a page-in sets a container's lot after its OnStartup filled the inventory (ToyBox, Bookshelf) or after a
        // re-cloud reattached kept items, so GameObject.InternalOnSetLotCurrent -> Inventory.MoveItemsToManager(lot) moved the items
        // into the lot's object vector (lot +0x14, World_MoveObjectToObjectManager 0x789420). EA's load fills them with the lot
        // already set: the items stay in the global object manager. EA's own call moves them back there, so the vector, the census
        // and every mod reading lot objects see the vanilla state. Lot containers only (a Sim's inventory follows EA's Sim rules).
        static void CbHomeInventories(Lot lot, ulong id)
        {
            ulong global = World.GlobalObjectManagerId.Value;
            int moved = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g is Sim || g.HasBeenDestroyed || !g.InInventory) continue;
                Inventory inv = g.ItemComp != null ? g.ItemComp.InventoryParent : null;
                if (inv == null || inv.Owner is Sim || g.Proxy == null) continue;
                World.MoveObjectToObjectManager(g.ObjectId, global);   // the per-item step of EA's Inventory.MoveItemsToManager
                moved++;
            }
            if (moved > 0) CbDiag("cloudedborn: inv-home lot=0x" + id.ToString("X16") + " moved=" + moved);
        }

        // docs/370 §85 (diag only): a differing lot's listed level-MaxInt objects that are not inventory-held (c1205c7 0x6C11001B51A4D8B0:
        // 32 toys, inv-home moved 0, Held 0): where each one hangs (inventory flag, owner, object manager, parent); 8 named per lot
        static void CbOowDiag(Lot lot, ulong id)
        {
            ulong global = World.GlobalObjectManagerId.Value;
            int n = 0;
            List<string> parts = new List<string>();
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g is Sim || g.Level != int.MaxValue || CbHeldKind(g) != CloudedCore.kLotContent) continue;
                n++;
                if (parts.Count >= 8) continue;
                Inventory inv = g.ItemComp != null ? g.ItemComp.InventoryParent : null;
                parts.Add(g.GetType().Name + " inv=" + (g.InInventory ? 1 : 0) + " owner=" + (inv == null || inv.Owner == null ? "none" : inv.Owner.GetType().Name)
                    + " mgr=" + (CloudedCore.HeldInVector(World.GetManagerIdForObject(g.ObjectId), global) ? "lot" : "global") + " parent=" + (g.Parent == null ? "none" : g.Parent.GetType().Name)
                    + " proxy=" + (g.Proxy != null ? 1 : 0));
            }
            if (n > 0) CbDiag("cloudedborn: oow lot=0x" + id.ToString("X16") + " n=" + n + " [" + string.Join("; ", parts.ToArray()) + "]");
        }

        static void CbFinish(CbCheck k, Lot lot)
        {
            ulong id = k.Id;
            if (lot != null)
                try { CbHomeInventories(lot, id); }
                catch (Exception x) { DiagLine("cloudedborn: inv-home lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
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
            // §82: a re-cloud row of this session's save, reloaded: its row holds the native-vector count and RecloudCore census, not
            // the born formula (c1205c4 0x6C11001AFEEEF710 152/153 "diff none"): judged by its classes at the save
            bool rcRow = sRcSaved.ContainsKey(id);
            bool ok = k.ReplayFail == 0 && (refill || (rcRow ? RcReloadSame(id) && twins == 0 : count == (int)k.N && census == k.C && worth == k.W && twins == 0));
            if (sCbReloaded && sCbSaveBorn.Contains(id)) sCbReloadIn[id] = k.Rc == 0 || k.Rc == -21 ? ok : false;
            sCbPageIn[id] = k.Rc == 0 || k.Rc == -21 ? ok : false;   // §82.1: the no-reload round trip judges this check
            int rc = k.Rc == -21 && ok && !refill ? 0 : k.Rc;
            int[] c = PatchCounters();
            if (rc == 0) { c[6004]++; if (refill) c[6006]++; if (!ok) c[6010]++; }
            else c[6005]++;
            if (!ok && lot != null && k.WbdLeft > 0)   // §41.6: replayed data objects still leaving at the ceiling: not a verdict
                CbDiag("cloudedborn: wbd-pending lot=0x" + id.ToString("X16") + " left=" + k.WbdLeft + " passes=" + k.Passes + " objects=" + count + "/" + k.N);
            else if (!ok && lot != null)
            {
                List<string> mark, markLv;
                string diff = sCbMarkClasses.TryGetValue(id, out mark) ? CloudedCore.ClassDiff(mark, st.Classes) : "mark classes not in this session";
                string lvd = sCbMarkLv.TryGetValue(id, out markLv) ? CloudedCore.LevelDiff(markLv, st.Lv) : "mark classes not in this session";
                if (markLv != null) CbSumDiff(markLv, st.Lv);
                CbDiag("cloudedborn: differs lot=0x" + id.ToString("X16") + " rc=" + rc + (rcRow ? " rcrow" : "") + " objects=" + count + "/" + k.N + " census " + census.ToString("x8") + "/" + k.C.ToString("x8")
                    + " worth " + worth + "/" + k.W + (k.ReplayFail > 0 ? " replay-fail=" + k.ReplayFail : "") + " random=" + st.Rand + " diff " + (diff.Length > 0 ? diff : "none") + " leveldiff " + (lvd.Length > 0 ? lvd : "none") + " classes " + CloudedCore.ClassList(st.Classes));
                CbOowDiag(lot, id);
                if (mark != null)
                {
                    List<CloudedCore.ObjRec> ma = new List<CloudedCore.ObjRec>();
                    foreach (string mc in mark) { CloudedCore.ObjRec mr = new CloudedCore.ObjRec(); mr.Class = mc; ma.Add(mr); }
                    CbObjDiff(lot, id, "pagein", ma, st, CbF(CbF(CbF(CbF(CbF("", "census", census.ToString("x8"), k.C.ToString("x8"), census != k.C), "worth", worth.ToString(), k.W.ToString(), worth != k.W), "level", lvd.Replace(' ', '_'), null, lvd.Length > 0), "random", st.Rand.ToString(), "0", st.Rand != 0), "objects", count.ToString(), k.N.ToString(), count != (int)k.N));   // §96: the mark holds classes only: counted by class, extras by id
                }
            }
            if (rc == 0 && ok && !refill) RcBornPassed(id);   // re-cloud D3 baseline: the census now equals the world file's
            CbDiag("cloudedborn: pagein lot=0x" + id.ToString("X16") + " why=" + k.Why + " rc=" + rc + " ms=" + k.Ms.ToString("F1") + " passes=" + k.Passes + " objects=" + count
                + " vanilla=" + k.N + " random=" + st.Rand + (twins > 0 ? " twins=" + twins : "") + (k.ReplayFail > 0 ? " replay-fail=" + k.ReplayFail : "") + " worth=" + worth + " vanilla-worth=" + k.W + " census=" + (rc != 0 ? "none" : refill ? "refill" : ok ? "equal" : "differs"));
            // §43.6 G6/G7: after the check (world-file state), what vanilla did to these objects while the lot was born
            if (rc == 0 && lot != null) CiPageIn(lot, id, st.Ids, st.Classes, "pagein");   // docs/370 sec. 65: ids against the mark, released holders reattached
            if (rc == 0 && lot != null) { CbDayReplay(lot, id); if (!CxCatchUp(lot, id)) CbCatchUpFailed(id, ok, refill); }   // §54: then the objects' own missed alarms
            if (rc == 0 && lot != null) CtsReplay(lot, id);   // §72: time statues built as the last pass left them
            if (rc == 0 && lot != null) SwPageIn(lot);   // docs/380 S5 / S9: spawner catch-ups after the check (plain world content then)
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
                if (CbPageIn(id, why)) PatchCounters()[6007]++;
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
            try { if (CbIndex(lot.LotId) >= 0 && CbPageIn(lot.LotId, why)) PatchCounters()[6007]++; }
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
            HpScanBegin(sims);   // docs/376 �11.6: household routes + camera eye (no-op when kCloudedHouseholdPlan is off)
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
                    // the venue type is a content fact too: the mark stored it in the row or pinned the lot (never born), and a re-cloud
                    // keeps the loaded type. Live, a born lot reads its sub type as kCommercialUndefined (sv-rhaway-sp-c1205c: all 4
                    // Sunset Valley rabbit-hole lots, Fort Gnome's kMisc_NoVisitors included, paged in at Play as "untagged venue type")
                    f.UntaggedVenue = CloudedCore.kNo;
                    bool vac = (CloudedNative.Expect(Lo(id), Hi(id), 3) & 2) != 0;
                    r = CloudedCore.Decide(f, vac, VnOn());
                    bool keeps = (CloudedNative.Expect(Lo(id), Hi(id), 3) & CloudedCore.kFlagKeeps) != 0;   // docs/370 sec. 56: kept objects in use = page in
                    if (HbUnitBorn(id) > 0) r = HbLive(lot, f, vac, r);   // docs/370 §44 unit member (its NPC homes go through UdLive)
                    else if (r != CloudedCore.kCloudable && UdOn() && !keeps && (UnloadDesimCore.Lifts(r) || (r == CloudedCore.kTombOrShell && f.ApartmentUnit == CloudedCore.kYes))) r = UdLive(lot, f, vac, r);   // docs/370 §42; §48 B2: a vacant apartment unit
                    if (r == CloudedCore.kCloudable) r = CbSpecialMust(lot, id);   // docs/370 sec. 70
                    if (r == CloudedCore.kCloudable) r = CbProxyMust(lot, id);   // docs/370 sec. 52: row-driven due rules
                    if (r == CloudedCore.kCloudable) r = HpMust(lot, id);   // docs/376 �11.6: household route-through, camera fly-over
                }
                catch (Exception) { r = CloudedCore.kUnknownFact; }
                if (r != CloudedCore.kCloudable) sCbMust.Add(new KeyValuePair<ulong, int>(id, r));
            }
        }

        // docs/370 12.3 (O4): situations new since the last scan whose lot is still born (a pending lot reads empty to EA code).
        // The set keeps only live situations, so it cannot grow past the game's own list. Counter [6011].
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
                    if (l != null && CbIndex(l.LotId) >= 0) PatchCounters()[6011]++;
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
                if (r == CloudedCore.kUnknownFact || r == CloudedCore.kNoHousehold) PatchCounters()[6009]++;   // unknown scope counts as household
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
        // harness until: born lots left plus page-in checks still queued (-1 native off); frozen checks (pageinsave) wait for the save
        public static int CloudedBornLeft() { int n = CbCount(); return n < 0 ? n : n + (sCbFreezeChecks ? 0 : sCbChecks.Count); }

        public static string CloudedBornCheck(string op)
        {
            if (op == "careers" || op == "careers-base") return CbCareersCheck(op == "careers-base");
            if (op == "rhhh" || op == "rhhhreaders" || op == "commute" || op == "commute-base") return RhHhCheck(op);   // docs/370 sec. 74 (CloudedRabbitHoleHousehold.cs)
            if (op == "rhlive" || op == "rhquery" || op == "rhjoblist" || op == "rhrecloud") return RhLiveCheck(op);
            if (op == "maptagstats") return MtStats();   // docs/370 sec. 62 (CloudedMapTag.cs)
            if (op == "maptagprobe") return MtProbe();
            if (op == "maptagreset" || op == "maptagpos" || op == "maptagpos-base") return MtCheck(op);
            if (op == "rhaway") return RhAwayStats();   // docs/370 sec. 77 (CloudedRhAway.cs)
            if (op == "prosports-join") return RhAwayProSportsJoin();
            if (op == "prosports-join-result") return RhAwayProSportsJoinResult();
            if (op == "rhqstats") return RhqStats();   // docs/370 sec. 69 (CloudedRhQuery.cs)   // docs/370 sec. 68 (CloudedRabbitHoleLive.cs)   // docs/370 sec. 52.5 (CloudedProxy.cs)
            int n = CbCount();
            if (n < 0) return "cloudedborn: REFUSED native born not live";
            // re-cloud on demand (docs/370 §75, CloudedRecloud.cs): recloud[:<hex id>], recloud-in[:<hex id>], recloud-spawn, recloud-status
            if (op != null && op.StartsWith("recloud")) return RcHarness(op) ?? "recloud: REFUSED unknown op " + op;
            if (op == "npcpick")
            {
                int before = PatchCounters()[6007];
                Lot l = LotManager.SelectRandomLotForNPCMoveIn(null);
                string r = "cloudedborn: npcpick lot " + (l == null ? "none" : "0x" + l.LotId.ToString("X16")) + " forced " + (PatchCounters()[6007] - before) + " left " + CbCount();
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
            // harness: end the hold without a reload (a repro that drops the save/reload steps; a rewind snapshot keeps sCbHold)
            if (op == "unhold") { bool was = sCbHold; sCbHold = false; string u = "cloudedborn: unhold left " + n + " was " + (was ? "held" : "free"); DiagLine(u); return u; }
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
            return "cloudedborn: status left " + n + " marks " + c[6003] + " ok " + c[6004] + " failed " + c[6005] + " refills " + c[6006] + " forced " + c[6007]
                + " manifests " + c[6008] + " unknown " + c[6009] + " differs " + c[6010] + " sitpending " + c[6011] + " checks " + sCbChecks.Count;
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

        // docs/370 §82: the save round trip compares only what the save and the reload can change. A lot live at the save: its state
        // at the save against its state right after the reload (world start, before any sim time). A lot born at the save: its
        // page-in check after the reload. The world-file row only without a save in this session: live play on a paged-in lot
        // (cars driven away, social jigs, Sims' native objects; c1205c4 18 of 19 diffs) is EA churn, not the round trip.
        static readonly Dictionary<ulong, CbLotState> sCbSaveSnap = new Dictionary<ulong, CbLotState>(), sCbLoadSnap = new Dictionary<ulong, CbLotState>();
        static readonly List<ulong> sCbSaveBorn = new List<ulong>();
        static readonly Dictionary<ulong, bool> sCbReloadIn = new Dictionary<ulong, bool>();
        // §82.1: every page-in check of this world (cleared at the mark). Without a reload a paged-in lot is judged by its page-in
        // check (same row: count, census, worth), not the row after live play (OL c1205c: 10 of 28 lots HoloPet / car / caregiver churn)
        static readonly Dictionary<ulong, bool> sCbPageIn = new Dictionary<ulong, bool>();
        static ulong sCbSaveGuid;
        static bool sCbReloaded;

        static void CbSnapClear() { sCbSaveSnap.Clear(); sCbLoadSnap.Clear(); sCbSaveBorn.Clear(); sCbReloadIn.Clear(); sCbReloaded = false; sCbSaveGuid = 0; }

        // a game save only (travel keeps its own path); never blocks a save
        static void CbSaveSnapAfterFlush(bool travel)
        {
            if (travel) return;
            try { if (CbLive()) CbSaveSnapTake(); } catch (Exception) { }
        }

        static void CbSaveSnapTake()
        {
            CbSnapClear();
            try { sCbSaveGuid = LoadSaveManager.GetCurrentGameGuid(); } catch (Exception) { sCbSaveGuid = 0; }
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || CloudedNative.ListRow(Lo(lot.LotId), Hi(lot.LotId), 0) == uint.MaxValue) continue;
                if (CbIndex(lot.LotId) >= 0) sCbSaveBorn.Add(lot.LotId); else { CbLotState ss = CbState(lot, lot.LotId); ss.Recs = CbRecs(lot, ss); sCbSaveSnap[lot.LotId] = ss; }
            }
            CbDiag("cloudedborn: save-snap live " + sCbSaveSnap.Count + " born " + sCbSaveBorn.Count + " guid " + (sCbSaveGuid != 0 ? "set" : "none"));
        }

        static void CbLoadSnapTake()
        {
            if (sCbSaveSnap.Count == 0 && sCbSaveBorn.Count == 0) return;
            ulong g = 0;
            try { g = LoadSaveManager.GetCurrentGameGuid(); } catch (Exception) { }
            if (g == 0 || g != sCbSaveGuid) { CbSnapClear(); return; }   // another game: the row path
            sCbLoadSnap.Clear(); sCbReloadIn.Clear(); sCbReloaded = true;
            foreach (KeyValuePair<ulong, CbLotState> e in sCbSaveSnap)
            {
                Lot lot = LotManager.GetLot(e.Key);
                if (lot == null || CbIndex(e.Key) >= 0) continue;
                // §91: sCbKept starts empty each world load, so a spawn kept at the save (left out of the save snap) would count
                // as lot content now (sv-smoke c1205c13 0xF57B0023FE0B9190: kept-late WeatherStone, native 4/4, objects 4/3).
                // Matched by id only: a new object of the same class is not in the list and still differs.
                CbLotState b = CbState(lot, e.Key, e.Value.Kept);
                sCbLoadSnap[e.Key] = b;
                if (e.Value.Kept != null && e.Value.Kept.Count > 0)
                {
                    int found = 0;
                    foreach (ObjectGuid o in e.Value.Kept) { GameObject k = GameObject.GetObject<GameObject>(o); if (k != null && !k.HasBeenDestroyed && k.LotCurrent == lot) found++; }
                    CbDiag("cloudedborn: load-snap kept-at-save lot=0x" + e.Key.ToString("X16") + " ids=" + e.Value.Kept.Count + " on-lot=" + found);
                }
            }
            CbDiag("cloudedborn: load-snap live " + sCbLoadSnap.Count + "/" + sCbSaveSnap.Count + " born " + sCbSaveBorn.Count);
        }

        // save round trip gate: every lot of the world file's skip list (vanilla first-visit count + class census) that is not born
        // now holds exactly its vanilla content; differing lots are named. Worth is not compared (bills and depreciation move it).
        static string CbRtIds(ulong lot, CbLotState a, CbLotState b)
        {
            List<ulong> mark; sCiMark.TryGetValue(lot, out mark);
            Dictionary<string, int> more = new Dictionary<string, int>();   // class -> save count minus reload count
            foreach (string c in a.Classes) { int n; more.TryGetValue(c, out n); more[c] = n + 1; }
            foreach (string c in b.Classes) { int n; more.TryGetValue(c, out n); more[c] = n - 1; }
            string r = "";
            for (int i = 0; i < a.Classes.Count && i < a.Ids.Count && r.Length < 400; i++)
            {
                if (more[a.Classes[i]] <= 0) continue;
                r += a.Classes[i].Substring(a.Classes[i].LastIndexOf('.') + 1) + ":" + a.Ids[i].ToString("X16") + (mark != null && mark.Contains(a.Ids[i]) ? " m" : "") + (b.Ids.Contains(a.Ids[i]) ? " r" : "") + ";";
            }
            return r;
        }

        static string CbRoundTrip()
        {
            int listed = 0, equal = 0, pending = 0, ruled = 0, viaSave = 0, viaIn = 0;
            sCbOdLogged[0] = 0; sCbOdMore[0] = 0;
            List<string> diff = new List<string>();
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                uint lo = Lo(lot.LotId), hi = Hi(lot.LotId), count = CloudedNative.ListRow(lo, hi, 0);
                if (count == uint.MaxValue) continue;
                listed++;
                if (CbNotDone(lot.LotId)) { pending++; continue; }
                CbLotState st = CbState(lot, lot.LotId);   // without the random fruit, as marked
                CiPageIn(lot, lot.LotId, st.Ids, st.Classes, "roundtrip");   // docs/370 sec. 65
                int via = CloudedCore.RoundTripBase(sCbReloaded, sCbLoadSnap.ContainsKey(lot.LotId), sCbReloadIn.ContainsKey(lot.LotId), sCbPageIn.ContainsKey(lot.LotId));
                if (via == CloudedCore.kRtSave)
                {
                    viaSave++;
                    CbLotState a = sCbSaveSnap[lot.LotId], b = sCbLoadSnap[lot.LotId];
                    // §87: an object (same id) placed at one end and Sim-held at the other is Sim content on both (c1205c11 TrashPile)
                    int ma, mb;
                    uint ca = CloudedCore.CensusWithout(a.Rt, a.RtIds, b.SimIds, out ma), cb = CloudedCore.CensusWithout(b.Rt, b.RtIds, a.SimIds, out mb);
                    // §94: an object listed from the global manager at one end counts there too (same object set at both ends)
                    if (CloudedCore.RoundTripSame(a.Count + a.Outside, a.Held, ca, a.Inv, b.Count + b.Outside, b.Held, cb, b.Inv))
                    {
                        equal++;
                        if (ma + mb > 0) CbDiag("cloudedborn: roundtrip simheld lot=0x" + lot.LotId.ToString("X16") + " placed at the save " + ma + " at the reload " + mb);
                        continue;
                    }
                    diff.Add("0x" + lot.LotId.ToString("X16") + " save objects " + (b.Count - b.Held) + "/" + (a.Count - a.Held) + " census " + b.HeldCensus.ToString("x8") + "/" + a.HeldCensus.ToString("x8") + " inv " + b.Inv.Count + "/" + a.Inv.Count);
                    string sd = CloudedCore.ClassDiff(a.Classes, b.Classes), sl = CloudedCore.LevelDiff(a.Lv, b.Lv), si = CloudedCore.ClassDiff(a.Inv, b.Inv);
                    CbDiag("cloudedborn: roundtrip-diff lot=0x" + lot.LotId.ToString("X16") + " via=save objects " + b.Count + "/" + a.Count + " held " + b.Held + "/" + a.Held + " native " + b.Native + "/" + a.Native + " sims " + b.Sims + "/" + a.Sims + " simheld " + b.SimHeld + "/" + a.SimHeld + " diff " + (sd.Length > 0 ? sd : "none") + " leveldiff " + (sl.Length > 0 ? sl : "none") + " invdiff " + (si.Length > 0 ? si : "none")
                        + " outside " + b.Outside + "/" + a.Outside + " odd [" + string.Join(",", b.Odd.ToArray()) + "]/[" + string.Join(",", a.Odd.ToArray()) + "]");
                    // §94 diag: each save-side id of a class the reload lacks, m = in the world-file mark, r = alive after the reload
                    if (sd.Length > 0) CbDiag("cloudedborn: roundtrip-ids lot=0x" + lot.LotId.ToString("X16") + " " + CbRtIds(lot.LotId, a, b));
                    CbObjDiff(lot, lot.LotId, "save", a.Recs, b, CbF(CbF(CbF(CbF(CbF(CbF("", "census", b.HeldCensus.ToString("x8"), a.HeldCensus.ToString("x8"), b.HeldCensus != a.HeldCensus), "worth", b.Worth.ToString(), a.Worth.ToString(), b.Worth != a.Worth),
                        "level", sl.Replace(' ', '_'), null, sl.Length > 0), "random", b.Rand.ToString(), a.Rand.ToString(), b.Rand != a.Rand), "objects", b.Count.ToString(), a.Count.ToString(), b.Count != a.Count), "inv", b.Inv.Count.ToString(), a.Inv.Count.ToString(), si.Length > 0));   // docs/370 §96: which objects, by id
                    continue;
                }
                if (via == CloudedCore.kRtPageIn)
                {
                    viaIn++;
                    if (sCbReloaded ? sCbReloadIn[lot.LotId] : sCbPageIn[lot.LotId]) { equal++; continue; }
                    diff.Add("0x" + lot.LotId.ToString("X16") + " pagein differs (cloudedborn: differs line)");
                    CbDiag("cloudedborn: roundtrip-diff lot=0x" + lot.LotId.ToString("X16") + " via=pagein (" + (sCbReloaded ? "born at the save, its page-in check after the reload" : "its page-in check this world") + " failed: see its differs line)");
                    continue;
                }
                int now = st.Count;
                uint census = st.Census, want = CloudedNative.ListRow(lo, hi, 1);
                List<string> mk;
                if ((now != (int)count || census != want) && sCbMarkClasses.TryGetValue(lot.LotId, out mk))
                {
                    List<string> why = new List<string>();
                    now += CloudedCore.RuleRoundTrip(mk, st.Classes, st.Lv, CbSpawnedNow(lot), CbAwayVehicles(lot), why);
                    census = CloudedCore.ClassCensus(st.Classes);
                    if (why.Count > 0)
                    {
                        ruled++;
                        CbDiag("cloudedborn: roundtrip-ruled lot=0x" + lot.LotId.ToString("X16") + " " + string.Join(",", why.ToArray()) + " -> objects " + now + "/" + count + (now == (int)count && census == want ? " equal" : " still differs"));
                    }
                }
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
            CbObjDiffMore(0); CbObjDiffMore(1);
            foreach (string g in RcGrew()) diff.Add(g + " (page-in created objects)");   // §83: fails the gate whatever the census says
            string r = "cloudedborn: roundtrip listed " + listed + " equal " + equal + " differs " + diff.Count + " pending " + pending + " ruled " + ruled
                + " via save " + viaSave + " pagein " + viaIn + " row " + (listed - pending - viaSave - viaIn);
            if (diff.Count > 0) r += " [" + string.Join("; ", diff.ToArray()) + "]";
            CbDiag(r);
            CbDiag(CloudedCore.Summary(GameUtils.GetCurrentWorld().ToString(), listed, equal, diff.Count, pending, sCbSumKept, sCbSumHidden, sCbSumTwins, sCbSumUnpaired, CloudedCore.TopTokens(sCbSumClasses, 12)));
            int[] cc = PatchCounters();
            DiagLine("cloudedborn: counters marks " + cc[6003] + " ok " + cc[6004] + " failed " + cc[6005] + " forced " + cc[6007] + " unknown " + cc[6009] + " differs " + cc[6010] + " sitpending " + cc[6011]);
            return r;
        }

        // round trip evidence (CloudedCore.RuleRoundTrip): EA spawner spirits on the lot now (InsectSpawner / RockGemMetalSpawner /
        // SeedSpawnerRarity call SpiritMaker.MakeSpiritFromSpawner(LotCurrent), 10 % day / 25 % night: live churn on a paged-in lot)
        static List<string> CbSpawnedNow(Lot lot)
        {
            List<string> l = new List<string>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g is Sims3.Gameplay.Interfaces.ISpirit && !g.HasBeenDestroyed) l.Add(g.GetType().FullName);
            return l;
        }

        // the lot's vehicles alive elsewhere: owner lot is this lot, or a resident's preferred / reserved vehicle (driven or ridden away)
        static List<string> CbAwayVehicles(Lot lot)
        {
            List<string> l = new List<string>();
            List<Sims3.Gameplay.Interfaces.IGameObject> res = new List<Sims3.Gameplay.Interfaces.IGameObject>();
            if (lot.Household != null)
                foreach (SimDescription d in lot.Household.AllSimDescriptions)
                {
                    if (d == null) continue;
                    Sims3.Gameplay.Interfaces.IGameObject p = d.GetPreferredVehicle(); if (p != null) res.Add(p);
                    if (d.CreatedSim != null) { GameObject r = d.CreatedSim.GetReservedVehicle(); if (r != null) res.Add(r); }
                }
            foreach (Sims3.Gameplay.Objects.Vehicles.Vehicle v in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Vehicles.Vehicle>())
            {
                if (v == null || v.HasBeenDestroyed || v.LotCurrent == lot) continue;
                if (v.GetOwnerLot() == lot || res.Contains(v)) l.Add(v.GetType().FullName + "@L" + v.Level);
            }
            return l;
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
                try { if (ShortcutOn("cloudedborn")) CbLoadSnapTake(); } catch (Exception) { }   // §82: the reloaded lots before any sim time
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
