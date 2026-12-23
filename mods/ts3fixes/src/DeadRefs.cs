using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // EA fields that keep disposed SimDescriptions and destroyed Sims, so the object graph behind them goes into every save
    // (issue #91, docs/205). Holders read in the decompiled game code [verified] unless marked; the per-holder counts are the
    // reporter's [community]. Two switches, both default ON since 2026-11-18 (save-matrix bundle):
    //   deadrefguards: Relationship.Get(SimDescription) makes no new entry for an invalid description (it re-adds one for any
    //     description asked about, e.g. from Dispose's own later steps after RemoveSimDescriptionRelationships); an existing
    //     entry is still returned, so EA's removal walks see it. AgingManager.IsAgingStateValid is false for an invalid
    //     description (EA checks only null), so the day pass no longer ages or alarms a dead state. [393] Get refusals,
    //     [394] aging states refused.
    //   deadrefsweep: holders cleaned spread over ticks (~2 ms slices in one script task, cursor per phase, each item
    //     re-tested at its turn) once per sim hour, plus a cheap final pass before each save over the three big dictionaries
    //     (relationship keys, aging states, alarm owners). Changes save data. Every pass stands down while travelling, on
    //     vacation, saving, outside live mode, when an active-household member is invalid, or when most of a holder is "gone"
    //     (DeadRefsCore.LooksLikeLoad: a pass running before SimDescription.Fixup would see every member invalid; the
    //     reporter's warning, verified: mIsValidDescription is [Persistable(false)]).
    //     Phases: 1 relationship keys (gone key: both sides removed; live key: entries naming a gone description dropped),
    //     2 aging states of gone descriptions (AgingManager.RemoveSimDescription: state out, its alarms cancelled), 3 alarm
    //     owners that are gone descriptions (AlarmManager.OnDispose), 4 household descriptions (occupation and school
    //     Coworkers, FormerBoss, chess challenger, pregnancy dad, empty-outfit count for #100), 5 Sims (LookAtManager react
    //     times, unforgettable topics, push requester, last talking partner, reserved vehicle), 6 fish (fisher), 7 cars and
    //     boats (previous passengers), 8 horseshoe courts (throwers and scores), 9 dartboards (gone players quit through EA's
    //     Quit, gone current player and cheating Sim cleared; #166 build 42, docs/516), 10 object use, reference and
    //     routing-reference lists (gone Sims removed through EA's own Remove methods; #166 build 40, docs/517), 11 object owner
    //     components (a gone owner or thief Sim relinked to its live instance, a reward giver with none dropped; #166 build 43, docs/519),
    //     12 ObjectDisposed handlers of relationships nobody holds (a deleted description, or a decayed relationship; #166 build 41, docs/522),
    //     13 celebrity waiting-to-react lists (gone reactors removed through EA's RemoveSimFromWaitingToReactList; docs/523),
    //     14 CookingProcess handlers left on an appliance's ObjectDisposed (own switch deadrefcooking, default off; docs/205 §4),
    //     15 gone Sims in a live NPC conversation's members (own switch deadrefconvo, default off; docs/517 §4). Both need
    //     deadrefsweep on too.
    //     [395] relationship keys removed, [396] relationship entries removed, [397] aging states removed, [398] alarm owners
    //     cleared, [399] react-time entries, [400] coworker / boss / chess entries, [401] topics, [402] fishers, [403] Sim
    //     fields (pusher, talking, vehicle, dad), [404] passenger and horseshoe entries, [2045] dartboard entries, [2046] use-list entries, [2047] owner entries, [2048] disposed handlers, [2049] celebrity reactors, [994] cooking handlers, [995] conversation members, [996] conversations skipped (household), [405] passes finished, [406] slices,
    //     [407] longest slice us, [408] total pass ms, [409] longest save pass us, [410] passes refused or stopped (unsafe state, switch off) and items that threw.
    //   Not built (docs/205 §4): adoption pool pets, Service.mPreferredServiceNpc (= preferredservice, #86).
    public static partial class Fixes
    {
        static readonly FieldInfo sAgingStates = typeof(AgingManager).GetField("AgingStates", kInstAll);
        static readonly FieldInfo sAgingDesc = typeof(AgingState).GetField("SimDescription", kInstAll);
        static readonly FieldInfo sAlarmIndex = typeof(AlarmManager).GetField("mGameObjectIndex", kInstAll);
        static readonly FieldInfo sLastReact = typeof(LookAtManager).GetField("mLastReactTime", kInstAll);
        static readonly FieldInfo sSimTopics = typeof(SocialComponent).GetField("mActiveTopics", kInstAll);
        static readonly FieldInfo sUnforgettable = typeof(SimActiveTopics).GetField("mUnforgettableTopics", kInstAll);
        static readonly FieldInfo sLastTalking = typeof(SocialComponent).GetField("mLastTalkingTo", kInstAll);
        static readonly FieldInfo sPusher = typeof(SimRoutingComponent).GetField("mPusherSim", kInstAll);
        static readonly FieldInfo sReservedVehicle = typeof(Sim).GetField("ReservedVehicle", kInstAll);
        static readonly FieldInfo sPregDad = typeof(Pregnancy).GetField("mDad", kInstAll);
        static readonly MethodInfo sPregCheckDad = typeof(Pregnancy).GetMethod("CheckForDad", kInstAll);
        static readonly FieldInfo sFisher = typeof(Fish).GetField("mFishingSim", kInstAll);
        static readonly FieldInfo sCarPrev = typeof(CarOwnable).GetField("mPreviousPassengers", kInstAll);
        static readonly FieldInfo sCarPrevCarried = typeof(CarOwnable).GetField("mPreviousCarriedPassengers", kInstAll);
        static readonly FieldInfo sBoatPrev = typeof(BoatOwnable).GetField("mPreviousPassengers", kInstAll);
        static readonly FieldInfo sBoatPrevCarried = typeof(BoatOwnable).GetField("mPreviousCarriedPassengers", kInstAll);
        static readonly FieldInfo sShoeThrown = typeof(HorseshoeCourt).GetField("mPlayersWhoHaveThrown", kInstAll);
        static readonly FieldInfo sShoeScores = typeof(HorseshoeCourt).GetField("mScores", kInstAll);
        delegate void DrCancelAgingFn(AgingState state);
        static readonly MethodInfo sCancelAging = typeof(AgingManager).GetMethod("CancelAgingAlarmsForSim", kInstAll, null, new Type[] { typeof(AgingState) }, null);
        static readonly Dictionary<SimDescription, Relationship> sNoRelationships = new Dictionary<SimDescription, Relationship>();

        static AlarmHandle sDeadRefAlarm = AlarmHandle.kInvalidHandle;
        static ObjectGuid sDeadRefTask = ObjectGuid.InvalidObjectGuid;
        static StopWatch sDeadRefWatch;
        static long sDeadRefTotalUs;
        // Phases 10-12 and 14 walk every GameObject. They share one walk and run only when a Sim object was destroyed or a description
        // disposed since the last walk (EA's kSimDestroyed / kSimDescriptionDisposed), else once per kDeadRefObjHours: phase 12's
        // decayed-relationship case sends no event (docs/205 §2.3a). [2055] walks, [2056] ms in finished walks, [2057] walks an
        // event asked for (the first walk after a load counts as asked).
        const float kDeadRefObjHours = 24f;
        static EventListener sDeadRefDestroyedListener, sDeadRefDisposedListener;
        static bool sDeadRefObjDue = true;
        static float sDeadRefObjLastH;
        static long sDeadRefObjUs;

        // docs/330 deadrefcadence (default ON, sub-switch of deadrefsweep; off = the pass as before 2026-11-22, for A/B):
        //  - one world snapshot (GetObjects<GameObject>) per pass feeds every object phase; before, phases 5-9, 13 and 15 each
        //    ran their own typed world query (Sim three times), each a walk of every world object;
        //  - phases 10-12 and 14 run as one step per object (one HasBeenDestroyed test, the four holders in order, each in
        //    its own try); a use list is copied only when it holds a gone Sim;
        //  - the slice clock is read every kDeadRefClockEvery items (one StopWatch icall per item before);
        //  - the description-only phases (1-3 relationship keys / aging states / alarm owners, 6 fish) run only when a
        //    description was disposed since their last start (kSimDescriptionDisposed: SimDescription.Dispose sends it right
        //    after clearing mIsValidDescription, the only place a live description goes invalid [verified decompiled]), when
        //    their last run removed something, or every kDeadRefIdleHours sim hours; the other phases the same way, dirtied by
        //    either event (they test gone Sims and gone descriptions). The pre-save pass is unchanged.
        // [1543-1557] ms per phase 1-15 (the merged object step counts as phase 10), [1558-1572] items stepped per phase,
        // [1573] description-group runs skipped, [1574] Sim-group runs skipped, [1575] world snapshots, [1576] objects in the
        // last snapshot.
        const float kDeadRefIdleHours = 4f;
        const int kDeadRefClockEvery = 8;
        static bool sDrDescDirty = true, sDrSimDirty = true, sDrDescFound, sDrSimFound;
        static float sDrDescLastH, sDrSimLastH;
        static readonly long[] sDrPhaseUs = new long[15];
        static int sDrPhase = -1;
        // phases array index -> the phase number of the header list (index 12 is phase 14, cooking; 13 is phase 13)
        static readonly int[] kDrPhaseNo = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 14, 13, 15 };

        // docs/334 deadrefexact (default OFF, LC-1 of docs/333; needs deadrefcadence on, which it refines): exact cuts, the same
        // items and removals as the cadence pass:
        //  (a) one pass over the world snapshot fills the Sim, Fish, car / boat, horseshoe and dartboard lists (each in snapshot
        //      order, as each filter made it) instead of five filter passes; the pass is sliced like the phases (clock every
        //      kDeadRefClockEvery items, Sleep(0) and the unsafe re-check between slices, so a pass can now stop there, flags
        //      re-set by the finally as at any slice) and timed to the phase that asks first; only on passes that run the Sim
        //      group (a description-only pass keeps the fish filter);
        //  (b) the merged object step reads ObjectDisposed and builds its invocation list once for the handler and cooking
        //      holders, again only when the handler holder changed the field (LoopCostCore.SharedDrop, each part its own try);
        //  (c) the deadrefcooking switch and the counter array are read once per slice, not per object: a flip applies from the
        //      next slice. sDrC / sDrCookOn are set before every slice of the merged step, its only caller.
        // [1658] partition passes, [1659] objects in the last one, [1660] objects whose cooking part reused the handler part's
        // list, [1661] re-reads after a handler removal.
        static bool DrExact() { return ShortcutOn("deadrefexact"); }
        static bool sDrCookOn;
        static int[] sDrC;
        static readonly LoopCostCore.EvGet sDrEvGet = delegate(object h) { return sObjDisposed.GetValue(h) as Delegate; };
        static readonly LoopCostCore.EvSet sDrEvSet = delegate(object h, Delegate v) { sObjDisposed.SetValue(h, v); };
        static readonly LoopCostCore.EvTest sDrRelGone = delegate(Delegate d, object h) { GameObjectRelationship r = d.Target as GameObjectRelationship; return r != null && RelGone(r); };
        static readonly LoopCostCore.EvTest sDrCpStale = delegate(Delegate d, object h) { CookingProcess cp = d.Target as CookingProcess; return cp != null && CpStale(cp, h as GameObject); };
        static readonly LoopCostCore.EvDropped sDrCpDropped = delegate(Delegate d, object h)
        {
            CookingProcess cp = (CookingProcess)d.Target;
            GameObject o = (GameObject)h;
            if (cp.ObjectClickedOn == o) cp.ObjectClickedOn = null; // dead process: what EA's handler does at disposal
            if (cp.ObjectClickedOn == null) CpDropListener(cp);
        };

        // phase index (p) whose list comes from the partition: 4 Sims, 5 fish, 6 vehicles, 7 horseshoe, 8 darts, 13 celebrity, 14 convo
        static bool DrTypedPhase(int p) { return (p >= 4 && p <= 8) || p == 13 || (p == 14 && ShortcutOn("deadrefconvo")); }

        // the partition list bits, in the order of the lists: Sim, Fish, CarOwnable or BoatOwnable, HorseshoeCourt, Dartboard
        static int DrTypeMask(object o)
        {
            int m = 0;
            if (o is Sim) m |= 1;
            if (o is Fish) m |= 2;
            if (o is CarOwnable || o is BoatOwnable) m |= 4;
            if (o is HorseshoeCourt) m |= 8;
            if (o is Dartboard) m |= 16;
            return m;
        }

        // (a): false when the state turned unsafe between slices (the caller stops the pass)
        static bool DrPartition(List<object> all, List<object>[] parts, int[] c)
        {
            for (int i = 0; i < parts.Length; i++) parts[i] = new List<object>();
            // an index loop, no per-item delegate: the list is the pass's own snapshot and never changes
            for (int i = 0, n = all.Count; i < n; i++)
            {
                object o = all[i];
                int m = DrTypeMask(o);
                if (m != 0) LoopCostCore.PartitionAdd(o, m, parts);
                // the last part-slice runs on into the phase's first slice, as the gather did
                if (i + 1 < n && (i + 1) % kDeadRefClockEvery == 0 && sDeadRefWatch.GetElapsedTime() >= EaSpreadCore.kSliceUs)
                {
                    DeadRefSliceDone(c);
                    Simulator.Sleep(0);
                    if (DeadRefUnsafe(false) != null) return false;
                    sDeadRefWatch.Restart();
                }
            }
            c[1658]++;
            c[1659] = all.Count;
            if (ShortcutOn("deadrefexactverify")) DrPartitionVerify(all, parts, c);
            return true;
        }

        // deadrefexactverify (default OFF, test only): the five filter passes of the cadence pass run as well, unsliced, and
        // each must equal its partition list (same items, same order; household Sims included). [1669] lists compared,
        // [1670] lists that differed (must stay 0).
        static void DrPartitionVerify(List<object> all, List<object>[] parts, int[] c)
        {
            List<object> v = new List<object>();
            foreach (object o in all) if (o is CarOwnable || o is BoatOwnable) v.Add(o);
            List<object>[] want = { DrOfType<Sim>(all), DrOfType<Fish>(all), v, DrOfType<HorseshoeCourt>(all), DrOfType<Dartboard>(all) };
            for (int k = 0; k < want.Length; k++) { c[1669]++; if (!LoopCostCore.SameItems(want[k], parts[k])) c[1670]++; }
        }

        static bool DrCadence() { return !sDrTravelOff && ShortcutOn("deadrefcadence"); }

        // LC-7g (docs/336 §16): our deadref hooks that run inside EA's travel import (InWorldState.Startup:
        // ImportTravellingHousehold .. PostTravelingFixUp, one catch (Exception) {} in EA, so a throw or a stop there leaves
        // the return home half done). Each logs its first enter / done per travel load to ts3native.log, so the last line is
        // the last step reached. A throw of our bookkeeping is logged once and turns the cadence work (delta, per-lot, desc
        // index) off for the session: the sweep then walks everything, as with deadrefcadence off. The game's call is unchanged.
        static readonly Dictionary<string, bool> sDrTravelSteps = new Dictionary<string, bool>();
        static bool sDrTravelOff;
        static void DrTravelStep(string hook, string step)
        {
            try
            {
                if (!GameStates.IsTravelling || sDrTravelSteps.Count >= 64 || !DrIndexSwitches()) return;
                string k = hook + " " + step;
                if (sDrTravelSteps.ContainsKey(k)) return;
                sDrTravelSteps[k] = true;
                if (!DiagLine("deadref travel step: " + k)) ShortcutLog("deadref travel step: " + k);
            }
            catch (Exception) { PatchCounters()[410]++; }
        }
        static bool DrIndexSwitches() { return ShortcutOn("deadrefdelta") || ShortcutOn("deadrefperlot") || ShortcutOn("deadrefdescrev"); } // steps only with an index switch on
        static void DrTravelImported() { DrTravelStep("PostTravelingFixUp", "reached (import done)"); } // GameStates.TravelComplete
        static void DrTravelFail(string hook, Exception e)
        {
            PatchCounters()[410]++;
            if (sDrTravelOff) return;
            sDrTravelOff = true;
            string l = "deadref travel FAIL: " + hook + ": " + e.GetType().Name + ": " + e.Message + "; deadref cadence work off for the session (full walks, as deadrefcadence off)";
            try { if (!DiagLine(l)) ShortcutLog(l); } catch (Exception) { ShortcutLog(l); }
        }
        static bool DrDescPhase(int p) { return p <= 2 || p == 5; }

        // every removal counter of the sweep's phases: a run that moved one found something
        static int DrRemovedSum(int[] c)
        {
            int n = c[994] + c[995];
            for (int i = 395; i <= 404; i++) n += c[i];
            for (int i = 2045; i <= 2049; i++) n += c[i];
            return n;
        }

        // the agent's "sweep": every group runs on the next pass
        static void DrAllDue() { sDeadRefObjDue = sDrDescDirty = sDrSimDirty = true; }

        static List<object> DrOfType<T>(List<object> all) where T : class
        {
            List<object> l = new List<object>();
            foreach (object o in all) if (o is T) l.Add(o);
            return l;
        }

        static void ApplyDeadRefs()
        {
            Patch(typeof(Relationship), "Get", new Type[] { typeof(SimDescription) }, typeof(RelGetHook), "GetHook", "GetOrig");
            Patch(typeof(AgingManager), "IsAgingStateValid", typeof(AgingValidHook), "ValidHook", "ValidOrig");
            Patch(typeof(Political), "PoliticalTakeARisk", typeof(TakeARiskHook), "Hook", "Orig");  // TakeARiskGuard.cs, docs/529 §4
            ApplyDeadRefDelta();  // DeadRefsDelta.cs, docs/336
            ApplyDeadRefPerLot();  // DeadRefsPerLot.cs, docs/336 §9
            ApplyDeadRefDescRev();  // DeadRefsDescRev.cs, docs/333 LC-7
        }

        static bool DescGone(SimDescription d) { return d == null || !d.IsValidDescription; }
        static bool SimGone(Sim s) { return s == null || s.HasBeenDestroyed; }

        // ---- deadrefguards ----

        public static class RelGetHook
        {
            public static IEnumerable<Relationship> GetHook(SimDescription d)
            {
                // only a new key for an invalid description is refused; null keeps EA's throw, an existing key EA's answer
                if (d != null && !d.IsValidDescription && !Relationship.sAllRelationships.ContainsKey(d) && ShortcutOn("deadrefguards"))
                {
                    PatchCounters()[393]++;
                    return sNoRelationships.Values;
                }
                return GetOrig(d);
            }
            public static IEnumerable<Relationship> GetOrig(SimDescription d) { return null; } // Relationship.Get(SimDescription)
        }

        public class AgingValidHook
        {
            public bool ValidHook(AgingState state)
            {
                if (state != null && sAgingDesc != null && ShortcutOn("deadrefguards"))
                {
                    SimDescription d = sAgingDesc.GetValue(state) as SimDescription;
                    if (d != null && !d.IsValidDescription && GameStates.IsInWorld() && !GameStates.IsTravelling) { PatchCounters()[394]++; return false; }
                }
                return ValidOrig(state);
            }
            public bool ValidOrig(AgingState state) { return false; } // receives AgingManager.IsAgingStateValid's original header
        }

        // ---- deadrefsweep ----

        // Called on every world load (Instantiator). NeverPersisted: not written into the save.
        public static void StartDeadRefSweep()
        {
            if (AlarmManager.Global == null) return;
            if (sDeadRefAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sDeadRefAlarm);
            sDeadRefTask = ObjectGuid.InvalidObjectGuid;
            if (sDeadRefDestroyedListener != null) EventTracker.RemoveListener(sDeadRefDestroyedListener);
            if (sDeadRefDisposedListener != null) EventTracker.RemoveListener(sDeadRefDisposedListener);
            sDeadRefDestroyedListener = EventTracker.AddListener(EventTypeId.kSimDestroyed, OnDeadRefObjEvent);
            sDeadRefDisposedListener = EventTracker.AddListener(EventTypeId.kSimDescriptionDisposed, OnDeadRefDescEvent);
            if (sDdPregListener != null) EventTracker.RemoveListener(sDdPregListener);
            sDdPregListener = EventTracker.AddListener(EventTypeId.kGotPregnant, OnDdPregEvent); // LC-7b: a pregnancy start notes the mother
            sDrTravelSteps.Clear(); // LC-7g: steps are logged once per load
            if (GameStates.IsTravelling && DrIndexSwitches()) { DrTravelStep("ImportTravellingHousehold", "load finished"); GameStates.TravelComplete += DrTravelImported; } // EA clears the event with the travel data
            DrIdxLoadReset(); DdLoadReset(); // docs/336, docs/333 LC-7: a new world; the first object pass walks every object and seeds the index
            DrAllDue(); // descriptions a load left invalid (no Fixup) sent no event: the first pass runs everything
            sDeadRefAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Hours, delegate { DeadRefSweepStart(); }, 1f, TimeUnit.Hours, "Ts3Fixes.DeadRefSweep", AlarmType.NeverPersisted, null);
        }

        // Null when a pass may act; else why not.
        static string DeadRefUnsafe(bool atSave)
        {
            if (WorldGone() || GameStates.IsGameShuttingDown) return "no world";
            if (GameStates.IsTravelling || GameStates.IsOnVacation) return "travelling or on vacation";
            if (!atSave && (SaveInProgress() || !GameStates.IsLiveState)) return "saving or not live";
            if (!ShortcutOn("deadrefsweep")) return "switch off";
            Household active = Household.ActiveHousehold;
            if (active == null) return "no active household";
            foreach (SimDescription d in active.AllSimDescriptions) if (DescGone(d)) return "active household member invalid (load not fixed up)";
            return null;
        }

        // docs/205 §2.3b (audit 2026-11-23): paused, or the clock stopped (minimized window), the pass waits a frame at a time and
        // keeps its place and due flags, so it resumes after unpause; leaving live mode (CAS, Buy/Build, Edit Town, travel)
        // still ends it. -1 = unsafe (stop), 0 = act now, 1 = acted after waiting. [1727] frames waited.
        static int DrWaitWhileFrozen(int[] c)
        {
            return WaitWhileFrozen(1727, delegate { return DeadRefUnsafe(false) != null; });
        }

        // Starts the spread pass (the hourly alarm, or the agent). False when one is running or the state is unsafe.
        public static bool DeadRefSweepStart()
        {
            if (!ShortcutOn("deadrefsweep") || TaskAlive(sDeadRefTask)) return false;
            if (DeadRefUnsafe(false) != null) { PatchCounters()[410]++; return false; }
            sDeadRefTask = Simulator.AddObject(new LoopTask(DeadRefSweepRun));
            return true;
        }

        // Sim.Destroy (a townie leaving, a reset) and SimDescription.Dispose: the next pass walks the objects.
        static ListenerAction OnDeadRefObjEvent(Sims3.Gameplay.EventSystem.Event e)
        {
            DrIdxMarkEvent(e); DdMarkEvent(e); // docs/336, LC-7: that Sim's holders are due on the next delta pass
            sDeadRefObjDue = true;
            sDrSimDirty = true;
            return ListenerAction.Keep;
        }

        static ListenerAction OnDeadRefDescEvent(Sims3.Gameplay.EventSystem.Event e)
        {
            DrIdxMarkEvent(e); DdMarkEvent(e); // docs/336, LC-7
            sDeadRefObjDue = true;
            sDrSimDirty = sDrDescDirty = true;
            return ListenerAction.Keep;
        }

        delegate List<object> Gather();

        static void DeadRefSweepRun()
        {
            int[] c = PatchCounters();
            if (sDeadRefWatch == null) sDeadRefWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            bool cad = DrCadence(), exact = cad && DrExact();
            bool delta = cad && ShortcutOn("deadrefdelta"); // docs/336
            if (!delta && (sDrIdx.Seeded || sDrIdx.Seeding)) sDrIdx.Reset(); // the hooks add nothing while off
            bool deltaPass = false;
            List<object> objs = null, sims = null;
            List<object>[] parts = exact ? new List<object>[5] : null; // filled by DrPartition before the first typed phase
            bool perlot = cad && ShortcutOn("deadrefperlot"); // docs/336 §9: typed phases gather from per-lot lists
            if (!perlot && sPl.Seeded) { sPl.Reset(); DrPlGauges(c); }
            List<object>[] typed = null, snapTyped = null;
            Gather objWalk = delegate
            {
                if (objs == null)
                {
                    objs = Objects<GameObject>();
                    if (cad) { c[1575]++; c[1576] = objs.Count; } else c[2055]++;
                    if (perlot) snapTyped = DrPlSeed(objs); // every snapshot re-seeds: the floor walk catches bypass writers
                }
                return objs;
            };
            Converter<int, List<object>> typedOf = delegate(int k)
            {
                if (typed == null)
                {
                    bool verify = ShortcutOn("deadrefdeltaverify");
                    if (!sPl.Seeded || objs != null) { objWalk(); typed = snapTyped; } // unseeded, or this pass already has the snapshot
                    else if (!verify) typed = DrPlGather();
                    else { List<object>[] mine = DrPlGather(); objWalk(); typed = snapTyped; DrPlVerify(mine, typed, objs.Count); }
                    if (sPl.Seeded && c[1576] > 0 && sPl.OverCap(c[1576])) DrPlGauges(c); // the next typed gather takes a snapshot
                }
                return typed[k];
            };
            Gather simList = delegate { if (!cad) return Objects<Sim>(); if (exact && parts[0] != null) return parts[0]; if (perlot) return typedOf(0); if (sims == null) sims = DrOfType<Sim>(objWalk()); return sims; };
            bool objByEvent = sDeadRefObjDue, objOpen = false;
            float nowH = SimClock.ElapsedTime(TimeUnit.Hours);
            bool objRun = objByEvent || nowH - sDeadRefObjLastH >= kDeadRefObjHours;
            bool descRun = !cad || LoopCostCore.GroupDue(sDrDescDirty, sDrDescFound, nowH - sDrDescLastH, kDeadRefIdleHours);
            bool simRun = !cad || LoopCostCore.GroupDue(sDrSimDirty, sDrSimFound, nowH - sDrSimLastH, kDeadRefIdleHours);
            bool descOpen = false, simOpen = false;
            int descGot = 0, simGot = 0;
            if (!descRun) c[1573]++;
            if (!simRun) c[1574]++;
            long objUs0 = 0;
            Gather[] phases = {
                delegate { return ToObjects(Relationship.sAllRelationships.Keys); },
                delegate { return AgingStatesToCheck(); },
                delegate { return AlarmOwnersToCheck(); },
                delegate { return DdGather(cad); }, // docs/333 LC-7: every description, or only the holders due (deadrefdescrev)
                simList,
                delegate { return exact && parts[0] != null ? parts[1] : cad ? (perlot ? typedOf(1) : DrOfType<Fish>(objWalk())) : Objects<Fish>(); },
                delegate
                {
                    if (exact && parts[0] != null) return parts[2];
                    if (perlot) return typedOf(2);
                    if (cad) { List<object> v = new List<object>(); foreach (object o in objWalk()) if (o is CarOwnable || o is BoatOwnable) v.Add(o); return v; }
                    List<object> l = Objects<CarOwnable>(); l.AddRange(Objects<BoatOwnable>()); return l;
                },
                delegate { return exact && parts[0] != null ? parts[3] : cad ? (perlot ? typedOf(3) : DrOfType<HorseshoeCourt>(objWalk())) : Objects<HorseshoeCourt>(); },
                delegate { return exact && parts[0] != null ? parts[4] : cad ? (perlot ? typedOf(4) : DrOfType<Dartboard>(objWalk())) : Objects<Dartboard>(); },
                objWalk,
                objWalk,
                objWalk,
                objWalk, // phase 14 (cooking handlers): its own switch is tested per item
                simList,
                delegate { return ShortcutOn("deadrefconvo") ? simList() : new List<object>(); },
            };
            try
            {
                for (int p = 0; p < phases.Length; p++)
                {
                    if (p >= 9 && p <= 12) // phases 10-12 and 14
                    {
                        if (!objRun) continue;
                        if (cad && p > 9) continue; // run inside phase 10's merged step
                        if (p == 9) { sDeadRefObjDue = false; objOpen = true; objUs0 = sDeadRefTotalUs; if (cad) c[2055]++; } // an event from here on asks again
                        if (p == 9 && delta)
                        {
                            bool slim = ShortcutOn("deadrefslimuse");
                            deltaPass = DeadRefsCore.UseIndex(true, sDrIdx.Seeded && sDrIdx.SeedSlim == slim, objByEvent); // a use set kept for the other slim setting re-seeds
                            if (deltaPass) DrDeltaBegin(slim, c[1576]);
                            else sDrIdx.BeginSeed(slim); // first pass after a load, 24 h floor, or unseeded
                        }
                    }
                    else if (cad)
                    {
                        bool desc = DrDescPhase(p);
                        if (!(desc ? descRun : simRun)) continue;
                        if (desc && !descOpen) { descOpen = true; sDrDescDirty = false; } // an event from here on asks again
                        if (!desc && !simOpen) { simOpen = true; sDrSimDirty = false; }
                    }
                    int got0 = DrRemovedSum(c);
                    sDrPhase = p;
                    sDeadRefWatch.Restart();
                    // only when the Sim group runs: a description-only pass needs the fish list alone and keeps its one filter
                    if (exact && simRun && parts[0] == null && DrTypedPhase(p) && !DrPartition(objWalk(), parts, c)) { c[410]++; return; }
                    List<object> items = deltaPass && p == 9 ? DrDeltaItems(objWalk) : phases[p]();
                    if (p < 3)
                    {
                        int gone = 0;
                        if (p == 0) { foreach (object o in items) if (DescGone(o as SimDescription)) gone++; }
                        else gone = items.Count; // phases 2-3 gather gone items only
                        if (DeadRefsCore.LooksLikeLoad(gone, p == 0 ? items.Count : PhaseTotal(p))) { c[410]++; return; }
                    }
                    if (p == 3) sNoOutfitSeen = 0;
                    SlicedPass<object> pass = new SlicedPass<object>(items);
                    int phase = p;
                    bool merged = cad && p == 9;
                    Action<object> step = merged ? (deltaPass ? (Action<object>)DrDeltaStep : exact ? (Action<object>)DrObjectStepExact : DrObjectStep) : delegate(object o) { DeadRefStep(phase, o); };
                    while (true)
                    {
                        int w = DrWaitWhileFrozen(c);
                        if (w < 0) { c[410]++; return; } // left live mode (or unsafe): stop; the finally keeps the groups due
                        if (w > 0) sDeadRefWatch.Restart(); // the wait is not slice time
                        if (merged && exact) { sDrCookOn = ShortcutOn("deadrefcooking"); sDrC = c; } // (c): once per slice
                        int n = cad ? pass.RunSliceEvery(step, int.MaxValue, EaSpreadCore.kSliceUs, delegate { return sDeadRefWatch.GetElapsedTime(); }, kDeadRefClockEvery)
                                    : pass.RunSlice(step, int.MaxValue, EaSpreadCore.kSliceUs, delegate { return sDeadRefWatch.GetElapsedTime(); });
                        c[1557 + kDrPhaseNo[p]] += n;
                        DeadRefSliceDone(c);
                        if (pass.Done) break;
                        Simulator.Sleep(0);
                        sDeadRefWatch.Restart(); // the re-check before acting again is DrWaitWhileFrozen at the loop top
                    }
                    sDrPhase = -1;
                    int got = DrRemovedSum(c) - got0;
                    if (DrDescPhase(p)) descGot += got; else if (p < 9 || p > 12) simGot += got;
                    if (p == 3) { if (!DdDeltaOpen()) c[392] = sNoOutfitSeen; DdPhaseEnd(); } // #100 end state (full walks only), counted here so the count is spread too
                    if (p == 12 || merged)
                    {
                        objOpen = false;
                        sDeadRefObjLastH = SimClock.ElapsedTime(TimeUnit.Hours);
                        sDeadRefObjUs += sDeadRefTotalUs - objUs0;
                        c[2056] = (int)(sDeadRefObjUs / 1000);
                        if (objByEvent) c[2057]++;
                        if (sDrIdx.Seeding) { if (ShortcutOn("deadrefdelta")) { sDrIdx.EndSeed(); c[1676]++; } else sDrIdx.Reset(); DrIdxGauges(c); }
                        if (deltaPass) DrDeltaEnd();
                    }
                    Simulator.Sleep(0);
                    if (DeadRefUnsafe(false) != null) { c[410]++; return; }
                }
                c[405]++;
                HeldPassEnd();
                float endH = SimClock.ElapsedTime(TimeUnit.Hours);
                if (descOpen) { descOpen = false; sDrDescLastH = endH; sDrDescFound = descGot > 0; }
                if (simOpen) { simOpen = false; sDrSimLastH = endH; sDrSimFound = simGot > 0; }
            }
            finally
            {
                sDeadRefTask = ObjectGuid.InvalidObjectGuid;
                sDrPhase = -1;
                if (objOpen) sDeadRefObjDue = true; // stopped inside phases 10-12 or 14: walk again next pass
                DdStopped(); // LC-7: a stopped phase 4 leaves its index unseeded
                if (sDrIdx.Seeding) sDrIdx.Reset(); // a stopped seed walk leaves the index unseeded: the next pass walks again
                if (objOpen && deltaPass) { sDrIdx.Reset(); DrDeltaEnd(); } // a stopped delta pass took keys it did not finish: walk again
                if (descOpen) sDrDescDirty = true;  // stopped inside a group: it runs again next pass
                if (simOpen) sDrSimDirty = true;
            }
        }

        // docs/330: phases 10-12 and 14 of one object in one step (deadrefcadence). The holders act on this object only and
        // none destroys it, so one HasBeenDestroyed test serves all four; each keeps its own try, as its own phase had.
        static void DrObjectStep(object x)
        {
            GameObject o = x as GameObject;
            int[] c = PatchCounters();
            try { if (o == null || o.HasBeenDestroyed) return; } catch (Exception) { c[410]++; return; }
            try { if (UseListGone(o) > 0) UseListBody(o); } catch (Exception) { c[410]++; } // copies only when a gone Sim is listed
            try { OwnerBody(o); } catch (Exception) { c[410]++; }
            try { HandlerBody(o); } catch (Exception) { c[410]++; }
            try { if (ShortcutOn("deadrefcooking")) CookingBody(o); } catch (Exception) { c[410]++; }
            try { if (sDrIdx.Seeding) DrIdxSeedNote(o); } catch (Exception) { c[410]++; } // docs/336 seed walk
        }

        // DrObjectStep with the deadrefexact cuts (b) and (c): the same holders in the same order and the same tries.
        static void DrObjectStepExact(object x)
        {
            GameObject o = x as GameObject;
            int[] c = sDrC;
            try { if (o == null || o.HasBeenDestroyed) return; } catch (Exception) { c[410]++; return; }
            try { if (UseListGone(o) > 0) UseListBody(o); } catch (Exception) { c[410]++; }
            try { OwnerBody(o); } catch (Exception) { c[410]++; }
            if (sObjDisposed == null) return; // HandlerBody and CookingBody both stood down
            LoopCostCore.SharedDrop(o, sDrEvGet, sDrEvSet, sRelDesc != null ? sDrRelGone : null, sDrCookOn ? sDrCpStale : null, sDrCpDropped, c, 2048, 994, 410, 1660, 1661);
        }

        static void DeadRefSliceDone(int[] c)
        {
            long us = sDeadRefWatch.GetElapsedTime();
            c[406]++;
            if (us > c[407]) c[407] = (int)Math.Min(us, int.MaxValue);
            sDeadRefTotalUs += us;
            if (sDrPhase >= 0) { sDrPhaseUs[sDrPhase] += us; c[1542 + kDrPhaseNo[sDrPhase]] = (int)(sDrPhaseUs[sDrPhase] / 1000); }
            c[408] = (int)(sDeadRefTotalUs / 1000);
        }

        static List<object> ToObjects(IEnumerable items)
        {
            List<object> l = new List<object>();
            foreach (object o in items) l.Add(o);
            return l;
        }

        static List<object> Objects<T>() where T : class
        {
            List<object> l = new List<object>();
            foreach (T o in Sims3.Gameplay.Queries.GetObjects<T>()) l.Add(o);
            return l;
        }

        static int PhaseTotal(int p)
        {
            if (p == 0) return Relationship.sAllRelationships.Count;
            if (p == 1) { IList states = sAgingStates != null && AgingManager.Singleton != null ? sAgingStates.GetValue(AgingManager.Singleton) as IList : null; return states != null ? states.Count : 0; }
            IDictionary idx = sAlarmIndex != null && AlarmManager.Global != null ? sAlarmIndex.GetValue(AlarmManager.Global) as IDictionary : null;
            return idx != null ? idx.Count : 0;
        }

        static List<object> AgingStatesToCheck()
        {
            List<object> l = new List<object>();
            IList states = sAgingStates != null && AgingManager.Singleton != null ? sAgingStates.GetValue(AgingManager.Singleton) as IList : null;
            if (states == null || sAgingDesc == null) return l;
            foreach (AgingState s in states) if (s != null && DescGone(sAgingDesc.GetValue(s) as SimDescription)) l.Add(s);
            return l;
        }

        static List<object> AlarmOwnersToCheck()
        {
            List<object> l = new List<object>();
            IDictionary idx = sAlarmIndex != null && AlarmManager.Global != null ? sAlarmIndex.GetValue(AlarmManager.Global) as IDictionary : null;
            if (idx == null) return l;
            foreach (object owner in idx.Keys) { SimDescription d = owner as SimDescription; if (d != null && !d.IsValidDescription) l.Add(d); }
            return l;
        }

        // One item of one phase, re-tested at its turn.
        static void DeadRefStep(int phase, object o)
        {
            try
            {
                switch (phase)
                {
                    case 0: if (DescGone(o as SimDescription)) RelRemoveKey(o as SimDescription); else RelDropGoneEntries(o as SimDescription); break;
                    case 1: AgingRemove(o as AgingState); break;
                    case 2: AlarmOwnerClear(o as SimDescription); break;
                    case 3: DdStep(o as SimDescription); break; // DescriptionHolders + LC-7 bookkeeping
                    case 4: SimHolders(o as Sim); break;
                    case 5: FishHolder(o as Fish); break;
                    case 6: VehicleHolders(o); break;
                    case 7: HorseshoeHolders(o as HorseshoeCourt); break;
                    case 8: DartboardHolders(o as Dartboard); break;
                    case 9: UseListHolders(o as GameObject); break;
                    case 10: OwnerHolders(o as GameObject); break;
                    case 11: HandlerHolders(o as GameObject); break;
                    case 12: CookingHandlers(o as GameObject); break;
                    case 13: CelebrityHolders(o as Sim); break;
                    case 14: ConversationHolders(o as Sim); break;
                }
            }
            catch (Exception) { PatchCounters()[410]++; }
        }

        static void RelRemoveKey(SimDescription d)
        {
            Dictionary<SimDescription, Relationship> mine;
            if (!DescGone(d) || !Relationship.sAllRelationships.TryGetValue(d, out mine)) return;
            int n = 0;
            if (mine != null)
                foreach (KeyValuePair<SimDescription, Relationship> kv in mine)
                {
                    Dictionary<SimDescription, Relationship> theirs;
                    if (kv.Key != null && kv.Key != d && Relationship.sAllRelationships.TryGetValue(kv.Key, out theirs) && theirs != null && theirs.Remove(d)) n++;
                }
            Relationship.sAllRelationships.Remove(d);
            PatchCounters()[395]++;
            PatchCounters()[396] += n;
        }

        static void RelDropGoneEntries(SimDescription d)
        {
            Dictionary<SimDescription, Relationship> mine;
            if (DescGone(d) || !Relationship.sAllRelationships.TryGetValue(d, out mine) || mine == null) return;
            PatchCounters()[396] += DeadRefsCore.DropKeys(mine, DescGone);
        }

        static void AgingRemove(AgingState s)
        {
            SimDescription d = s != null && sAgingDesc != null ? sAgingDesc.GetValue(s) as SimDescription : null;
            if (d == null || !DescGone(d) || AgingManager.Singleton == null) return;
            if (d.AgingState == s) AgingManager.Singleton.RemoveSimDescription(d); // EA's own removal: state out, alarms cancelled
            else
            {
                IList states = sAgingStates.GetValue(AgingManager.Singleton) as IList;
                if (states == null || !states.Contains(s)) return;
                // a delegate, not MethodInfo.Invoke: agingalarmcancel swaps CancelAgingAlarmsForSim (tools/selftest/swapinvoke)
                if (sCancelAging != null) ((DrCancelAgingFn)Fixes.Bind(typeof(DrCancelAgingFn), AgingManager.Singleton, sCancelAging))(s);
                states.Remove(s);
            }
            PatchCounters()[397]++;
        }

        static void AlarmOwnerClear(SimDescription d)
        {
            if (d == null || d.IsValidDescription || AlarmManager.Global == null) return;
            AlarmManager.Global.OnDispose(d); // what SimDescription.Dispose itself calls; removes the owner's alarms
            PatchCounters()[398]++;
        }

        static void DescriptionHolders(SimDescription d) { DescriptionHolders(d, DescWriterScan.KAll); }

        // kinds: DescWriterScan.K* bits (docs/336 §11: an untrusted kind is stepped alone on every description); KAll also
        // counts the #100 empty outfit
        static void DescriptionHolders(SimDescription d, int kinds)
        {
            if (DescGone(d)) return;
            int[] c = PatchCounters();
            CareerManager cm = (kinds & (DescWriterScan.KCoworkers | DescWriterScan.KFormerBoss)) != 0 ? d.CareerManager : null;
            if (cm != null)
            {
                foreach (Occupation job in new Occupation[] { cm.Occupation, cm.School })
                {
                    if (job == null) continue;
                    if ((kinds & DescWriterScan.KCoworkers) != 0) c[400] += DeadRefsCore.DropAll(job.Coworkers, DescGone); // not RemoveCoworker: its other side reaches the dead one's CareerManager
                    if ((kinds & DescWriterScan.KFormerBoss) != 0 && job.FormerBoss != null && DescGone(job.FormerBoss)) { job.FormerBoss = null; c[400]++; }
                }
            }
            if ((kinds & DescWriterScan.KChess) != 0 && d.SkillManager != null)
            {
                LogicSkill logic = d.SkillManager.GetSkill<LogicSkill>(SkillNames.Logic);
                if (logic != null && logic.mChessRankingNextChallenger != null && DescGone(logic.mChessRankingNextChallenger)) { logic.mChessRankingNextChallenger = null; c[400]++; } // the getter repicks
            }
            Pregnancy preg = (kinds & DescWriterScan.KPregnancy) != 0 ? d.Pregnancy : null;
            if (preg != null && sPregDad != null)
            {
                Sim dad = sPregDad.GetValue(preg) as Sim;
                if (HeldGone(dad)) sHeldDads[dad.SimDescription.SimDescriptionId] = true; // HeldRefs.cs: he returns, DsBuilt links his new body
                else if (dad != null && dad.HasBeenDestroyed)
                {
                    sPregDad.SetValue(preg, null);
                    if (sPregCheckDad != null) sPregCheckDad.Invoke(preg, null); // EA's own lookup by DadDescriptionId
                    c[403]++;
                }
            }
            if (kinds == DescWriterScan.KAll && d.IsValidDescription && d.GetOutfitCount(Sims3.SimIFace.CAS.OutfitCategories.Naked) == 0 && d.GetOutfitCount(Sims3.SimIFace.CAS.OutfitCategories.Everyday) == 0)
                sNoOutfitSeen++;
        }
        static int sNoOutfitSeen;

        static void SimHolders(Sim s)
        {
            if (SimGone(s)) return;
            int[] c = PatchCounters();
            if (s.LookAtManager != null && sLastReact != null)
                c[399] += DeadRefsCore.DropKeys(sLastReact.GetValue(s.LookAtManager) as Dictionary<SimDescription, DateAndTime>, DescGone);
            SocialComponent social = s.SocialComponent;
            if (social != null)
            {
                SimActiveTopics topics = sSimTopics != null ? sSimTopics.GetValue(social) as SimActiveTopics : null;
                if (topics != null && sUnforgettable != null)
                    c[401] += DeadRefsCore.DropAll(sUnforgettable.GetValue(topics) as List<ActiveTopic>, delegate(ActiveTopic t) { return t != null && t.Parameter != null && DescGone(t.Parameter); });
                if (sLastTalking != null) { Sim other = sLastTalking.GetValue(social) as Sim; if (other != null && other.HasBeenDestroyed) { sLastTalking.SetValue(social, null); c[403]++; } }
            }
            SimRoutingComponent routing = s.SimRoutingComponent;
            if (routing != null && sPusher != null) { Sim p = sPusher.GetValue(routing) as Sim; if (p != null && p.HasBeenDestroyed) { sPusher.SetValue(routing, null); c[403]++; } }
            if (sReservedVehicle != null)
            {
                Sims3.Gameplay.Abstracts.GameObject v = sReservedVehicle.GetValue(s) as Sims3.Gameplay.Abstracts.GameObject;
                if (v != null && v.HasBeenDestroyed) { sReservedVehicle.SetValue(s, null); c[403]++; }
            }
        }

        static void FishHolder(Fish f)
        {
            if (f == null || f.HasBeenDestroyed || sFisher == null) return;
            SimDescription d = sFisher.GetValue(f) as SimDescription;
            if (d != null && DescGone(d)) { sFisher.SetValue(f, null); PatchCounters()[402]++; } // EA tests the fisher for null everywhere
        }

        static void VehicleHolders(object v)
        {
            FieldInfo prev = v is CarOwnable ? sCarPrev : v is BoatOwnable ? sBoatPrev : null;
            FieldInfo carried = v is CarOwnable ? sCarPrevCarried : v is BoatOwnable ? sBoatPrevCarried : null;
            int[] c = PatchCounters();
            if (prev != null)
            {
                int removed;
                Sim[] kept = DeadRefsCore.Without(prev.GetValue(v) as Sim[], SimGone, out removed);
                if (kept != null) { prev.SetValue(v, kept); c[404] += removed; } // a new array: GetSimsThatGoHomeWithActor reads every slot
            }
            if (carried != null) c[404] += DeadRefsCore.DropAll(carried.GetValue(v) as List<Sim>, SimGone);
        }

        static void HorseshoeHolders(HorseshoeCourt court)
        {
            if (court == null || court.HasBeenDestroyed) return;
            int[] c = PatchCounters();
            if (sShoeThrown != null) c[404] += DeadRefsCore.DropAll(sShoeThrown.GetValue(court) as List<Sim>, SimGone);
            if (sShoeScores != null) c[404] += DeadRefsCore.DropKeys(sShoeScores.GetValue(court) as Dictionary<Sim, int>, SimGone);
        }

        // Phase 9 (issue #166 build 42, docs/516): EA clears a dartboard's lists only in DoFinishGame. Quit(sim), which every
        // Wait / TakeTurnThrowingDarts cleanup calls, takes the Sim out of its team and Players but leaves CurrentPlayer and
        // CheatingSim; a Sim reset or destroyed mid-game never reaches Quit, and the fields are saved with the board. Gone
        // players leave through EA's Quit (team turn index kept right, an empty team removed, ActorsUsingMe); a gone
        // CurrentPlayer / CheatingSim is cleared (EA tests both for null before use). [2045] entries.
        static void DartboardHolders(Dartboard board)
        {
            if (board == null || board.HasBeenDestroyed) return;
            int[] c = PatchCounters();
            foreach (Sim s in new List<Sim>(board.Players)) if (SimGone(s)) { board.Quit(s); c[2045]++; }
            if (board.CurrentPlayer != null && SimGone(board.CurrentPlayer)) { board.CurrentPlayer = null; c[2045]++; }
            if (board.CheatingSim != null && SimGone(board.CheatingSim)) { board.CheatingSim = null; c[2045]++; }
        }

        static int DartGone(Dartboard b)
        {
            int n = 0;
            foreach (Sim s in b.Players) if (SimGone(s)) n++;
            if (b.CurrentPlayer != null && SimGone(b.CurrentPlayer)) n++;
            if (b.CheatingSim != null && SimGone(b.CheatingSim)) n++;
            return n;
        }

        // Agent check for docs/516 (repro dart-gone-check), a hard state built and undone:
        //   "seed":   a dartboard made out of world holds one townie as team player, CurrentPlayer and CheatingSim; that Sim
        //             object is then destroyed (what a reset does; the description stays and is instantiated again at the
        //             end). The Sim: not selectable, no pet, not of the active household, not on its home lot, no role or service.
        //   "state":  DartState: gone entries on that board, players, teams, the current / cheating flags, destroyed.
        //   "expect left" (switch off) / "expect cleaned" (switch on): throws unless the board still holds the three gone
        //             entries (left) or none, with Players and Teams empty (cleaned). Either way the board is destroyed
        //             and the townie put back where it stood.
        public class DartState { public int gone, players, teams; public bool current, cheating, destroyed; }
        static Dartboard sDartBoard;
        static Sim sDartSim; // the seeded Sim object: its description may get a new one during the wait
        static SimDescription sDartDesc;
        static Vector3 sDartPos;

        public static object DeadRefDartCheck(string what)
        {
            if (what == "seed")
            {
                // the Late Night catalog names: DartboardCheap, DartboardExpensive; the one-argument overload builds a base-game key
                Dartboard board = GlobalFunctions.CreateObjectOutOfWorld("DartboardCheap", ProductVersion.EP3) as Dartboard;
                if (board == null) throw new InvalidOperationException("dart seed: CreateObjectOutOfWorld(\"DartboardCheap\", EP3) made nothing");
                Sim victim = DrPickTownie();
                if (victim == null) { board.Destroy(); throw new InvalidOperationException("dart seed: no townie to use"); }
                Dartboard.Team team = new Dartboard.Team();
                team.AddPlayerToTeam(victim, board);
                board.Teams.Add(team); board.CurrentTeam = team; board.CurrentPlayer = victim; board.CheatingSim = victim;
                sDartBoard = board; sDartSim = victim; sDartDesc = victim.SimDescription; sDartPos = victim.Position;
                string name = victim.FullName;
                victim.Destroy();
                return "dart seed: " + name + " on the board as player, current player and cheating Sim, then destroyed";
            }
            Dartboard b = sDartBoard;
            if (b == null) throw new InvalidOperationException("dart " + what + ": no seed");
            if (what == "state")
            {
                DartState st = new DartState();
                st.gone = DartGone(b); st.players = b.Players.Count; st.teams = b.Teams.Count;
                st.current = b.CurrentPlayer != null; st.cheating = b.CheatingSim != null;
                st.destroyed = SimGone(sDartSim);
                return st;
            }
            if (what != "expect left" && what != "expect cleaned") return "dart <seed|state|expect left|expect cleaned>";
            bool on = ShortcutOn("deadrefsweep");
            int gone = DartGone(b), players = b.Players.Count, teams = b.Teams.Count;
            bool ok = what == "expect left" ? !on && gone == 3 : on && gone == 0 && players == 0 && teams == 0 && b.CurrentPlayer == null && b.CheatingSim == null;
            string line = "gone " + gone + ", players " + players + ", teams " + teams + ", current " + (b.CurrentPlayer != null) + ", cheating " + (b.CheatingSim != null) + " (switch " + on + ")";
            sDartBoard = null; sDartSim = null;
            b.Destroy();
            string back = DrPutBack(sDartDesc, sDartPos);
            if (!ok) throw new InvalidOperationException("dart " + what + ": wrong outcome; " + line + "; " + sDartDesc.FullName + " " + back);
            return "as expected; " + line + "; " + sDartDesc.FullName + " " + back;
        }

        // Phase 10 (issue #166 build 40, docs/517): GameObject.mActorsUsingMe, mReferenceList and mRoutingReferenceList are
        // persisted List<Sim>s; a Sim reset or destroyed while using, referencing or routing to an object never runs the
        // paired Remove, so the destroyed Sim object stays in the list and goes into every save. Gone Sims leave through
        // EA's own RemoveFromUseList (science component, SimLine queue), RemoveFromReferenceList and
        // RemoveFromRoutingReferenceList, one call per occurrence. [2046] entries.
        static void UseListHolders(GameObject o)
        {
            if (o == null || o.HasBeenDestroyed) return;
            UseListBody(o);
        }

        static void UseListBody(GameObject o)
        {
            int[] c = PatchCounters();
            foreach (Sim s in new List<Sim>(o.ActorsUsingMe)) if (SimGone(s)) { o.RemoveFromUseList(s); c[2046]++; }
            foreach (Sim s in new List<Sim>(o.ReferenceList)) if (SimGone(s)) { o.RemoveFromReferenceList(s); c[2046]++; }
            List<Sim> routing = o.RoutingReferenceList; // null until the first route to the object
            if (routing != null) foreach (Sim s in new List<Sim>(routing)) if (SimGone(s)) { o.RemoveFromRoutingReferenceList(s); c[2046]++; }
        }

        static int UseListGone(GameObject o)
        {
            int n = 0;
            foreach (Sim s in o.ActorsUsingMe) if (SimGone(s)) n++;
            foreach (Sim s in o.ReferenceList) if (SimGone(s)) n++;
            List<Sim> routing = o.RoutingReferenceList;
            if (routing != null) foreach (Sim s in routing) if (SimGone(s)) n++;
            return n;
        }

        // Agent check for docs/517 (repro use-list-gone-check), a hard state built and undone, like DeadRefDartCheck:
        //   "seed":   a social jig made out of world holds one townie in its use list, reference list and routing reference
        //             list; that Sim object is then destroyed (the description stays; put back at the end).
        //   "state":  UseState: gone entries on that object, the three list counts, destroyed.
        //   "expect left" (switch off) / "expect cleaned" (switch on): throws unless the object still holds the three gone
        //             entries (left) or none, with all three lists empty (cleaned). Either way the jig is destroyed and
        //             the townie put back.
        public class UseState { public int gone, use, reference, routing; public bool destroyed; }
        static GameObject sUseObj;
        static Sim sUseSim; // the seeded Sim object, as sDartSim
        static SimDescription sUseDesc;
        static Vector3 sUsePos;

        public static object DeadRefUseListCheck(string what)
        {
            if (what == "seed")
            {
                GameObject jig = GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as GameObject;
                if (jig == null) throw new InvalidOperationException("use seed: CreateObjectOutOfWorld(\"SocialJigTwoPerson\") made nothing");
                Sim victim = DrPickTownie();
                if (victim == null) { jig.Destroy(); throw new InvalidOperationException("use seed: no townie to use"); }
                jig.AddToUseList(victim); jig.AddToReferenceList(victim); jig.AddToRoutingReferenceList(victim);
                sUseObj = jig; sUseSim = victim; sUseDesc = victim.SimDescription; sUsePos = victim.Position;
                string name = victim.FullName;
                victim.Destroy();
                return "use seed: " + name + " in the jig's use, reference and routing reference lists, then destroyed";
            }
            GameObject o = sUseObj;
            if (o == null) throw new InvalidOperationException("use " + what + ": no seed");
            if (what == "state")
            {
                UseState st = new UseState();
                st.gone = UseListGone(o); st.use = o.ActorsUsingMe.Count; st.reference = o.ReferenceList.Count;
                st.routing = o.RoutingReferenceList != null ? o.RoutingReferenceList.Count : 0;
                st.destroyed = SimGone(sUseSim);
                return st;
            }
            if (what != "expect left" && what != "expect cleaned") return "use <seed|state|expect left|expect cleaned>";
            bool on = ShortcutOn("deadrefsweep");
            int gone = UseListGone(o), use = o.ActorsUsingMe.Count, reference = o.ReferenceList.Count, routing = o.RoutingReferenceList != null ? o.RoutingReferenceList.Count : 0;
            bool ok = what == "expect left" ? !on && gone == 3 : on && gone == 0 && use == 0 && reference == 0 && routing == 0;
            string line = "gone " + gone + ", use " + use + ", reference " + reference + ", routing " + routing + " (switch " + on + ")";
            sUseObj = null; sUseSim = null;
            o.Destroy();
            string back = DrPutBack(sUseDesc, sUsePos);
            if (!ok) throw new InvalidOperationException("use " + what + ": wrong outcome; " + line + "; " + sUseDesc.FullName + " " + back);
            return "as expected; " + line + "; " + sUseDesc.FullName + " " + back;
        }

        // Phase 11 (issue #166 build 43, docs/519): ObjectOwnerComponent.mOwner (the Sim a reward came from, the tooltip's
        // "from <Sim>", or a theft's victim) and mThief are saved by description id and re-read at load as that description's
        // CreatedSim; in a running world nothing updates them when that Sim object is destroyed (a townie leaving, a reset).
        // As EA's ImportContent would at the next load: a gone Sim becomes the live instance of its description when there
        // is one; a reward giver with no live instance drops the component (RemoveComponent disposes it, which takes the
        // Return To Owner interaction away); a theft with no live instance is left, the stolen state belongs to it. [2047].
        static readonly FieldInfo sOwnerOwner = typeof(ObjectOwnerComponent).GetField("mOwner", kInstAll);
        static readonly FieldInfo sOwnerThief = typeof(ObjectOwnerComponent).GetField("mThief", kInstAll);

        static void OwnerHolders(GameObject o)
        {
            if (o == null || o.HasBeenDestroyed) return;
            OwnerBody(o);
        }

        // true = kept for a held Sim (HeldRefs.cs): asked again when it has a body, and after each pass
        static bool OwnerBody(GameObject o)
        {
            if (sOwnerOwner == null || sOwnerThief == null) return false;
            ObjectOwnerComponent c = o.ObjectOwnerComponent;
            if (c == null) return false;
            Sim owner = sOwnerOwner.GetValue(c) as Sim, thief = sOwnerThief.GetValue(c) as Sim;
            bool ownerGone = owner != null && owner.HasBeenDestroyed, thiefGone = thief != null && thief.HasBeenDestroyed;
            if (!ownerGone && !thiefGone) return false;
            int[] n = PatchCounters();
            Sim liveOwner = ownerGone ? LiveSim(owner) : null, liveThief = thiefGone ? LiveSim(thief) : null;
            bool held = HeldGone(owner) || HeldGone(thief);
            if (held) HeldOwnerNote(o);
            if (!held && ownerGone && liveOwner == null && thief == null) { o.RemoveComponent<ObjectOwnerComponent>(); n[2047]++; return false; }
            if (ownerGone && liveOwner != null) { sOwnerOwner.SetValue(c, liveOwner); n[2047]++; }
            if (thiefGone && liveThief != null) { sOwnerThief.SetValue(c, liveThief); n[2047]++; }
            return held;
        }

        // The live Sim object of a gone Sim's description, or null (a destroyed Sim keeps its description).
        static Sim LiveSim(Sim gone)
        {
            SimDescription d = gone != null ? gone.SimDescription : null;
            return d != null && d.IsValidDescription && d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed ? d.CreatedSim : null;
        }

        static int OwnerGone(GameObject o)
        {
            ObjectOwnerComponent c = o != null && !o.HasBeenDestroyed && sOwnerOwner != null ? o.ObjectOwnerComponent : null;
            if (c == null) return 0;
            Sim owner = sOwnerOwner.GetValue(c) as Sim, thief = sOwnerThief.GetValue(c) as Sim;
            return (owner != null && owner.HasBeenDestroyed && !HeldGone(owner) ? 1 : 0) + (thief != null && thief.HasBeenDestroyed && !HeldGone(thief) ? 1 : 0); // a held one is no leak
        }

        // Agent check for docs/519 (repro object-owner-gone-check), a hard state built and undone, like DeadRefDartCheck:
        //   "seed":    two social jigs made out of world, each a reward from one townie (SetRewardGiver); both Sim objects
        //              are then destroyed, as a reset does.
        //   "putback": the first townie's Sim object again where it stood (a live instance for the relink case; the second
        //              stays gone, the drop case).
        //   "state":   OwnerState: gone entries on the two jigs, relinked (the first jig's owner is the live Sim of that
        //              description), dropped (the second jig has no owner component), both Sims destroyed, the first live.
        //   "expect left" (switch off) / "expect cleaned" (switch on): throws unless both gone entries are still there
        //              (left) or the first jig was relinked and the second dropped (cleaned). Either way the jigs are
        //              destroyed and the second townie put back.
        public class OwnerState { public int gone; public bool relinked, dropped, destroyed, live; }
        static GameObject sOwnJigA, sOwnJigB;
        static SimDescription sOwnDescA, sOwnDescB;
        static Vector3 sOwnPosA, sOwnPosB;

        // The reward-giver component by hand: EA's GameObject.SetRewardGiver passes a null thief, and AddComponentInternal
        // types every argument with GetType() to find the constructor, so that call throws NullReferenceException for any
        // Sim [verified live 2026-11-02, repro run 1]. The one-argument constructor and the owner field by reflection instead.
        static void DrGiveReward(GameObject jig, Sim s)
        {
            if (!jig.AddComponent<ObjectOwnerComponent>(new object[0]) || jig.ObjectOwnerComponent == null) throw new InvalidOperationException("owner seed: AddComponent<ObjectOwnerComponent> refused on " + jig.GetType().Name);
            sOwnerOwner.SetValue(jig.ObjectOwnerComponent, s);
            DrIdxNote(jig); // our own writer bypasses SetRewardGiver: index it as the hooks do (docs/336)
        }

        public static object DeadRefOwnerCheck(string what)
        {
            if (what == "seed")
            {
                Sim a = DrPickTownie(null), b = a != null ? DrPickTownie(a.SimDescription) : null;
                if (b == null) throw new InvalidOperationException("owner seed: fewer than two townies to use");
                GameObject jigA = GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as GameObject;
                GameObject jigB = GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as GameObject;
                if (jigA == null || jigB == null) throw new InvalidOperationException("owner seed: CreateObjectOutOfWorld(\"SocialJigTwoPerson\") made nothing");
                DrGiveReward(jigA, a); DrGiveReward(jigB, b);
                sOwnJigA = jigA; sOwnJigB = jigB; sOwnDescA = a.SimDescription; sOwnDescB = b.SimDescription; sOwnPosA = a.Position; sOwnPosB = b.Position;
                string names = a.FullName + " and " + b.FullName;
                a.Destroy(); b.Destroy();
                // the destroy completes at the end of the tick (CreatedSim is cleared then): "putback" follows a destroyed poll
                return "owner seed: rewards from " + names + ", both Sim objects destroyed";
            }
            GameObject ja = sOwnJigA, jb = sOwnJigB;
            if (ja == null || jb == null) throw new InvalidOperationException("owner " + what + ": no seed");
            if (what == "putback") return "owner putback: " + sOwnDescA.FullName + " " + DrPutBack(sOwnDescA, sOwnPosA);
            Sim liveA = sOwnDescA.CreatedSim != null && !sOwnDescA.CreatedSim.HasBeenDestroyed ? sOwnDescA.CreatedSim : null;
            ObjectOwnerComponent ca = ja.ObjectOwnerComponent;
            bool relinked = liveA != null && ca != null && sOwnerOwner.GetValue(ca) == liveA, dropped = jb.ObjectOwnerComponent == null;
            int gone = OwnerGone(ja) + OwnerGone(jb);
            if (what == "state")
            {
                OwnerState st = new OwnerState();
                st.gone = gone; st.relinked = relinked; st.dropped = dropped; st.live = liveA != null;
                st.destroyed = (sOwnDescA.CreatedSim == null || sOwnDescA.CreatedSim.HasBeenDestroyed) && (sOwnDescB.CreatedSim == null || sOwnDescB.CreatedSim.HasBeenDestroyed);
                return st;
            }
            if (what != "expect left" && what != "expect cleaned") return "owner <seed|putback|state|expect left|expect cleaned>";
            bool on = ShortcutOn("deadrefsweep");
            bool ok = what == "expect left" ? !on && gone == 2 && !relinked && !dropped : on && gone == 0 && relinked && dropped;
            string line = "gone " + gone + ", relinked " + relinked + ", dropped " + dropped + " (switch " + on + ")";
            sOwnJigA = sOwnJigB = null;
            ja.Destroy(); jb.Destroy();
            string back = DrPutBack(sOwnDescB, sOwnPosB);
            if (!ok) throw new InvalidOperationException("owner " + what + ": wrong outcome; " + line + "; " + sOwnDescB.FullName + " " + back);
            return "as expected; " + line + "; " + sOwnDescB.FullName + " " + back;
        }

        // Phase 12 (issue #166 build 41, docs/522): GameObjectRelationship's constructor subscribes its GameObjectDisposed handler
        // to the object's ObjectDisposed event (a car's or a bird's) and nothing unsubscribes it: SimDescription.Dispose leaves
        // GameObjectRelationships alone and a decayed relationship (RemoveRelationship) only leaves the Sim's list. The handler
        // is saved with the object, so a deleted description, or a relationship nobody holds, stays reachable from the object
        // (a load-time graph reset then resets the car). Such handlers leave the invocation list; run at disposal they would
        // only remove the relationship from a list that no longer has it, or from a deleted description's list. [2048].
        static readonly FieldInfo sObjDisposed = typeof(GameObject).GetField("ObjectDisposed", kInstAll);
        static readonly FieldInfo sRelDesc = typeof(GameObjectRelationship).GetField("mSimDesc", kInstAll);

        static bool RelGone(GameObjectRelationship r)
        {
            SimDescription d = sRelDesc != null ? sRelDesc.GetValue(r) as SimDescription : null;
            return d == null || !d.IsValidDescription || d.GameObjectRelationships == null || !d.GameObjectRelationships.Contains(r);
        }

        static void HandlerHolders(GameObject o)
        {
            if (o == null || o.HasBeenDestroyed) return;
            HandlerBody(o);
        }

        static void HandlerBody(GameObject o)
        {
            if (sObjDisposed == null || sRelDesc == null) return;
            Delegate ev = sObjDisposed.GetValue(o) as Delegate;
            if (ev == null) return;
            int[] c = PatchCounters(); bool changed = false;
            foreach (Delegate d in ev.GetInvocationList())
            {
                GameObjectRelationship r = d.Target as GameObjectRelationship;
                if (r == null || !RelGone(r)) continue;
                ev = Delegate.Remove(ev, d); c[2048]++; changed = true;
            }
            if (changed) sObjDisposed.SetValue(o, ev);
        }

        static int HandlerGone(GameObject o)
        {
            Delegate ev = o != null && !o.HasBeenDestroyed && sObjDisposed != null && sRelDesc != null ? sObjDisposed.GetValue(o) as Delegate : null;
            if (ev == null) return 0;
            int n = 0;
            foreach (Delegate d in ev.GetInvocationList()) { GameObjectRelationship r = d.Target as GameObjectRelationship; if (r != null && RelGone(r)) n++; }
            return n;
        }

        // Agent check for docs/522 (repro disposed-handler-gone-check), a hard state built and undone without destroying anything:
        //   "seed":   a car relationship of one townie's description with a vehicle of the world, made through EA's own
        //             Vehicle.GetNewRelationship (which subscribes the handler) and never added to the description's list:
        //             the decayed-relationship case of RelGone.
        //   "state":  HandlerState: gone handlers on that vehicle, mine (our relationship's handler still subscribed), handlers.
        //   "expect left" (switch off) / "expect cleaned" (switch on): throws unless our handler is still there (left) or gone
        //             (cleaned). Either way a handler of ours that is still subscribed is removed.
        public class HandlerState { public int gone, handlers; public bool mine, destroyed; }
        static GameObject sHdObj; static GameObjectRelationship sHdRel; static bool sHdMade;

        static bool HdMine(GameObject o)
        {
            Delegate ev = sObjDisposed.GetValue(o) as Delegate;
            if (ev == null) return false;
            foreach (Delegate d in ev.GetInvocationList()) if (d.Target == sHdRel) return true;
            return false;
        }

        public static object DeadRefHandlerCheck(string what)
        {
            if (sObjDisposed == null || sRelDesc == null) throw new InvalidOperationException("handler check: ObjectDisposed or mSimDesc field not found");
            if (what == "seed")
            {
                // a car made out of world, as the dart seed makes its board: a vehicle of the world may be a taxi or a carpool
                // that despawns within the minute (run 1 lost its LightweightTaxi 20 s after the seed, and a destroyed object
                // is outside the pass), destroyed again at "expect"; the pick of a world vehicle is the fallback
                Vehicle car = GlobalFunctions.CreateObjectOutOfWorld("CarHatchback") as Vehicle;
                sHdMade = car != null;
                if (car == null) foreach (Vehicle v in Sims3.Gameplay.Queries.GetObjects<Vehicle>()) if (!v.HasBeenDestroyed && (v.InInventory || v.LotCurrent != null) && !(v is CarNpc) && !(v is CarpoolWithDriver)) { car = v; break; }
                Sim townie = DrPickTownie();
                if (car == null || townie == null) throw new InvalidOperationException("handler seed: no vehicle or no townie");
                GameObjectRelationship rel = car.GetNewRelationship(townie.SimDescription);
                if (rel == null) throw new InvalidOperationException("handler seed: GetNewRelationship returned null");
                sHdObj = car; sHdRel = rel;
                return "handler seed: a car relationship of " + townie.FullName + " with " + car.GetType().Name + (sHdMade ? " made out of world" : " of the world") + ", subscribed and not in the description's list";
            }
            GameObject o = sHdObj;
            if (o == null || sHdRel == null) throw new InvalidOperationException("handler " + what + ": no seed");
            bool mine = HdMine(o);
            Delegate all = sObjDisposed.GetValue(o) as Delegate;
            if (what == "state") { HandlerState st = new HandlerState(); st.gone = HandlerGone(o); st.mine = mine; st.destroyed = o.HasBeenDestroyed; st.handlers = all != null ? all.GetInvocationList().Length : 0; return st; }
            if (what != "expect left" && what != "expect cleaned") return "handler <seed|state|expect left|expect cleaned>";
            if (o.HasBeenDestroyed) { sHdObj = null; sHdRel = null; throw new InvalidOperationException("handler " + what + ": the seeded vehicle was destroyed meanwhile (the hard state is gone, not cleaned)"); }
            bool on = ShortcutOn("deadrefsweep");
            bool ok = what == "expect left" ? !on && mine : on && !mine;
            string line = "mine " + mine + ", gone " + HandlerGone(o) + " (switch " + on + ")";
            if (mine) { foreach (Delegate d in all.GetInvocationList()) if (d.Target == sHdRel) all = Delegate.Remove(all, d); sObjDisposed.SetValue(o, all); }
            if (sHdMade) o.Destroy();
            sHdObj = null; sHdRel = null; sHdMade = false;
            if (!ok) throw new InvalidOperationException("handler " + what + ": wrong outcome; " + line);
            return "as expected; " + line + (mine ? "; our handler removed" : "");
        }

        // Phase 13 (issue #166, docs/205 §4 item, docs/523): a celebrity Sim's Celebrity object (Sim.mCelebrity, made when the
        // celebrity broadcaster starts) keeps mWaitingToReact, the Sims who rolled a reaction to the celebrity and have not
        // reacted yet. A reactor reset or destroyed before its reaction never leaves (only the reaction's own end removes it),
        // and the list is saved with the Sim. Gone reactors leave through EA's own RemoveSimFromWaitingToReactList. [2049].
        static readonly FieldInfo sSimCelebrity = typeof(Sim).GetField("mCelebrity", kInstAll);
        static readonly FieldInfo sCelebWaiting = typeof(Celebrity).GetField("mWaitingToReact", kInstAll);

        static List<Sim> CelebWaiting(Sim s)
        {
            Celebrity c = s != null && !s.HasBeenDestroyed && sSimCelebrity != null && sCelebWaiting != null ? sSimCelebrity.GetValue(s) as Celebrity : null;
            return c != null ? sCelebWaiting.GetValue(c) as List<Sim> : null;
        }

        static void CelebrityHolders(Sim s)
        {
            List<Sim> waiting = CelebWaiting(s);
            if (waiting == null || waiting.Count == 0) return;
            Celebrity c = (Celebrity)sSimCelebrity.GetValue(s);
            int[] n = PatchCounters();
            foreach (Sim r in new List<Sim>(waiting)) if (SimGone(r)) { c.RemoveSimFromWaitingToReactList(r); n[2049]++; }
        }

        static int CelebrityGone(Sim s)
        {
            List<Sim> waiting = CelebWaiting(s); int n = 0;
            if (waiting != null) foreach (Sim r in waiting) if (SimGone(r)) n++;
            return n;
        }

        // Agent check for docs/523 (repro celebrity-waiting-gone-check), a hard state built and undone, like DeadRefDartCheck:
        //   "seed":   a Sim of the world whose Celebrity object exists (a celebrity whose broadcaster has run) gets one townie
        //             in its waiting-to-react list; that townie's Sim object is then destroyed (put back at the end).
        //   "state":  CelebState: gone entries in that list, its count, destroyed.
        //   "expect left" (switch off) / "expect cleaned" (switch on): throws unless the gone entry is still there (left) or
        //             gone (cleaned). Either way an entry of ours still there is removed and the townie put back.
        public class CelebState { public int gone, waiting; public bool destroyed; }
        static Sim sCeHost; static SimDescription sCeDesc; static Vector3 sCePos;

        public static object DeadRefCelebrityCheck(string what)
        {
            if (sSimCelebrity == null || sCelebWaiting == null) throw new InvalidOperationException("celebrity check: mCelebrity or mWaitingToReact field not found");
            if (what == "seed")
            {
                Sim host = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (CelebWaiting(s) != null) { host = s; break; }
                Sim victim = DrPickTownie(host != null ? host.SimDescription : null);
                if (host == null || victim == null) throw new InvalidOperationException("celebrity seed: no Sim with a Celebrity object, or no townie");
                CelebWaiting(host).Add(victim);
                sCeHost = host; sCeDesc = victim.SimDescription; sCePos = victim.Position;
                string names = victim.FullName + " waiting to react to " + host.FullName;
                victim.Destroy();
                return "celebrity seed: " + names + ", the reactor's Sim object destroyed";
            }
            Sim h = sCeHost;
            if (h == null || sCeDesc == null) throw new InvalidOperationException("celebrity " + what + ": no seed");
            List<Sim> w = CelebWaiting(h);
            int gone = w != null ? CelebrityGone(h) : 0;
            if (what == "state")
            {
                CelebState st = new CelebState(); st.gone = gone; st.waiting = w != null ? w.Count : 0;
                st.destroyed = sCeDesc.CreatedSim == null || sCeDesc.CreatedSim.HasBeenDestroyed; return st;
            }
            if (what != "expect left" && what != "expect cleaned") return "celebrity <seed|state|expect left|expect cleaned>";
            bool on = ShortcutOn("deadrefsweep");
            bool ok = what == "expect left" ? !on && gone >= 1 : on && gone == 0;
            string line = "gone " + gone + ", waiting " + (w != null ? w.Count : 0) + " (switch " + on + ")";
            if (w != null) foreach (Sim r in new List<Sim>(w)) if (SimGone(r)) w.Remove(r);
            sCeHost = null;
            string back = DrPutBack(sCeDesc, sCePos);
            if (!ok) throw new InvalidOperationException("celebrity " + what + ": wrong outcome; " + line + "; " + sCeDesc.FullName + " " + back);
            return "as expected; " + line + "; " + sCeDesc.FullName + " " + back;
        }

        // Phase 14 (docs/205 §4, issue #91, switch deadrefcooking): CookingProcess subscribes ObjectClickedOnDestroyed to the
        // clicked appliance's (stove, BBQ, fridge) ObjectDisposed and adds a state listener. Nothing unsubscribes while the
        // appliance lives: ClearObjectListeners runs only from the disposal handler itself (after it nulled ObjectClickedOn),
        // and the state-changed path and the Prepare steps (FoodTray, Pot, FryingPan, BakingDish, Microwave set
        // ObjectClickedOn = null) leave the handler, so the process, its ingredients and the eaten dish stay reachable from the
        // appliance and go into every save [verified: CookingProcess AddObjectListeners / ClearObjectListeners; the same in
        // simler90's core]. A handler goes when its process no longer names this object, or when the process is dead (no
        // owner, or its owner object destroyed; then ObjectClickedOn is cleared as EA's handler would at disposal). A process
        // that names no object also loses its state listener. No Sim is touched. [994] handlers.
        static readonly MethodInfo sCpAddListeners = typeof(CookingProcess).GetMethod("AddObjectListeners", kInstAll);
        delegate void CpAddFn(); // CookClickListener.cs swaps AddObjectListeners: MethodInfo.Invoke with a target would throw (swapinvoke selftest)
        static readonly FieldInfo sCpStateListener = typeof(CookingProcess).GetField("mStateChangedListener", kInstAll);

        // shortcut: a live owner whose CookingProcess is another process still counts as live; tighten if load scans show such handlers
        static bool CpDead(CookingProcess cp)
        {
            GameObject owner = cp.Owner as GameObject;
            return cp.Owner == null || (owner != null && owner.HasBeenDestroyed);
        }

        static bool CpStale(CookingProcess cp, GameObject o) { return cp.ObjectClickedOn != o || CpDead(cp); }

        static void CookingHandlers(GameObject o)
        {
            if (o == null || o.HasBeenDestroyed || !ShortcutOn("deadrefcooking")) return;
            CookingBody(o);
        }

        static void CookingBody(GameObject o)
        {
            if (sObjDisposed == null) return;
            Delegate ev = sObjDisposed.GetValue(o) as Delegate;
            if (ev == null) return;
            int[] c = PatchCounters();
            foreach (Delegate d in ev.GetInvocationList())
            {
                CookingProcess cp = d.Target as CookingProcess;
                if (cp == null || !CpStale(cp, o)) continue;
                sObjDisposed.SetValue(o, Delegate.Remove(sObjDisposed.GetValue(o) as Delegate, d));
                if (cp.ObjectClickedOn == o) cp.ObjectClickedOn = null; // dead process: what EA's handler does at disposal
                if (cp.ObjectClickedOn == null) CpDropListener(cp); // its listener can only name an object it already let go
                c[994]++;
            }
        }

        static void CpDropListener(CookingProcess cp)
        {
            EventListener l = cp != null && sCpStateListener != null ? sCpStateListener.GetValue(cp) as EventListener : null;
            if (l == null) return;
            EventTracker.RemoveListener(l);
            sCpStateListener.SetValue(cp, null);
        }

        static int CookingGone(GameObject o)
        {
            Delegate ev = o != null && !o.HasBeenDestroyed && sObjDisposed != null ? sObjDisposed.GetValue(o) as Delegate : null;
            if (ev == null) return 0;
            int n = 0;
            foreach (Delegate d in ev.GetInvocationList()) { CookingProcess cp = d.Target as CookingProcess; if (cp != null && CpStale(cp, o)) n++; }
            return n;
        }

        // Agent check for phase 14 (repro cooking-handler-gone-check), a hard state built and undone:
        //   "seed":   two CookingProcesses (EA's empty constructor) subscribed to one fridge through EA's own AddObjectListeners:
        //             one then lets go of the fridge as a Prepare step does (ObjectClickedOn = null), the other keeps naming it
        //             with no owner (a dead process).
        //   "state":  CookState: stale cooking handlers on that fridge, ours still subscribed.
        //   "expect left" (switches off) / "expect cleaned" (deadrefsweep and deadrefcooking on): throws unless both of ours are
        //             still there (left) or gone with the dead one's listener (cleaned). Either way ours still there are removed.
        public class CookState { public int gone, mine; }
        static GameObject sCkObj; static CookingProcess sCkA, sCkB;

        static int CkMine(GameObject o)
        {
            Delegate ev = sObjDisposed.GetValue(o) as Delegate; int n = 0;
            if (ev != null) foreach (Delegate d in ev.GetInvocationList()) if (d.Target == sCkA || d.Target == sCkB) n++;
            return n;
        }

        public static object DeadRefCookingCheck(string what)
        {
            if (sObjDisposed == null || sCpAddListeners == null || sCpStateListener == null) throw new InvalidOperationException("cooking check: ObjectDisposed, AddObjectListeners or mStateChangedListener not found");
            if (what == "seed")
            {
                GameObject host = null;
                foreach (Sims3.Gameplay.Objects.Appliances.Fridge f in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Appliances.Fridge>()) if (!f.HasBeenDestroyed && f.LotCurrent != null) { host = f; break; }
                if (host == null) throw new InvalidOperationException("cooking seed: no fridge in the world");
                CookingProcess a = new CookingProcess(), b = new CookingProcess();
                a.ObjectClickedOn = host; ((CpAddFn)Fixes.Bind(typeof(CpAddFn), a, sCpAddListeners))(); a.ObjectClickedOn = null;
                b.ObjectClickedOn = host; ((CpAddFn)Fixes.Bind(typeof(CpAddFn), b, sCpAddListeners))();
                sCkObj = host; sCkA = a; sCkB = b;
                return "cooking seed: two processes on " + host.GetType().Name + " " + host.ObjectId.Value + ", one let go, one dead";
            }
            GameObject o = sCkObj;
            if (o == null) throw new InvalidOperationException("cooking " + what + ": no seed");
            int mine = CkMine(o);
            if (what == "state") { CookState st = new CookState(); st.gone = CookingGone(o); st.mine = mine; return st; }
            if (what != "expect left" && what != "expect cleaned") return "cooking <seed|state|expect left|expect cleaned>";
            bool on = ShortcutOn("deadrefsweep") && ShortcutOn("deadrefcooking");
            bool ok = what == "expect left" ? !on && mine == 2 : on && mine == 0 && sCpStateListener.GetValue(sCkB) == null;
            string line = "mine " + mine + ", gone " + CookingGone(o) + " (switches " + on + ")";
            Delegate ev = sObjDisposed.GetValue(o) as Delegate;
            if (ev != null) foreach (Delegate d in ev.GetInvocationList()) if (d.Target == sCkA || d.Target == sCkB) ev = Delegate.Remove(ev, d);
            sObjDisposed.SetValue(o, ev);
            CpDropListener(sCkA); CpDropListener(sCkB);
            sCkObj = null; sCkA = sCkB = null;
            if (!ok) throw new InvalidOperationException("cooking " + what + ": wrong outcome; " + line);
            return "as expected; " + line;
        }

        // Phase 15 (docs/517 §4, issue #166 core build 40, switch deadrefconvo): Conversation.mMembers (saved with the
        // conversation, reached from each member's SocialComponent.Conversation) keeps a Sim reset or destroyed mid-talk. EA's
        // RemoveSim needs the leaving Sim's BuffManager and SocialComponent, which a destroyed Sim no longer has, and when the
        // last live member leaves later, RemoveSim's one-member exit takes the gone Sim as the partner and throws [verified:
        // Conversation.RemoveSim, the same in simler90's core]. Gone members leave the list and the discourage region, the
        // turn and talked-last fields move to a live member, their topical-socials keys go; the live member's own later leave
        // is then EA's normal empty-conversation exit. Household too since 2026-11-18 (docs/289): a conversation with a
        // household live member is cleaned like any other. [995] members removed, [996] unused since 2026-11-18 (household too, docs/289).
        static readonly FieldInfo sConvMembers = typeof(Conversation).GetField("mMembers", kInstAll);
        static readonly FieldInfo sConvTurn = typeof(Conversation).GetField("mWhoseTurn", kInstAll);
        static readonly FieldInfo sConvTalked = typeof(Conversation).GetField("mWhoTalkedLast", kInstAll);
        static readonly FieldInfo sConvTopical = typeof(Conversation).GetField("mTopicalSocialsAlreadyUsed", kInstAll);

        static List<Sim> ConvMembers(Sim s)
        {
            Conversation cv = !SimGone(s) && s.SocialComponent != null && sConvMembers != null ? s.SocialComponent.Conversation : null;
            return cv != null ? sConvMembers.GetValue(cv) as List<Sim> : null;
        }

        static void ConversationHolders(Sim s)
        {
            if (!ShortcutOn("deadrefconvo")) return;
            List<Sim> m = ConvMembers(s);
            if (m == null) return;
            Conversation cv = s.SocialComponent.Conversation;
            List<Sim> gone = new List<Sim>();
            foreach (Sim x in m) { if (HhAuditCore.DeadHolderDrop(true, SimGone(x))) gone.Add(x); }  // household members too (docs/289)
            if (gone.Count == 0) return;
            int[] c = PatchCounters();
            foreach (Sim x in gone)
            {
                try { if (cv.DiscourageRegion != null) cv.DiscourageRegion.RemoveMember(x); } catch (Exception) { } // a destroyed Sim's id may be cleared already
                m.Remove(x); c[995]++;
                CvCount(cv);  // repro conversation-gone-check: removals per seeded conversation
            }
            Sim first = m.Count > 0 ? m[0] : null;
            foreach (FieldInfo f in new FieldInfo[] { sConvTurn, sConvTalked })
            {
                Sim who = f != null ? f.GetValue(cv) as Sim : null;
                if (who != null && SimGone(who)) f.SetValue(cv, first);
            }
            IDictionary topical = sConvTopical != null ? sConvTopical.GetValue(cv) as IDictionary : null;
            if (topical != null) foreach (Sim x in gone) topical.Remove(x);
        }

        static int ConversationGone(Sim s)
        {
            List<Sim> m = ConvMembers(s); int n = 0;
            if (m != null) foreach (Sim x in m) if (SimGone(x)) n++;
            return n;
        }

        // Agent check for phase 15 (repro conversation-gone-check), a hard state built and undone:
        //   "seed":   a conversation (EA's own empty constructor) with two townies as members, reached from the first one's
        //             SocialComponent.Conversation; the second one's Sim object is then destroyed (put back at the end).
        //             The two have no relationship: SocialComponent.Dispose -> Relationship.RemoveReferencesToSim takes a
        //             destroyed Sim out of the conversations of the Sims it has a relationship with, and RemoveSim then
        //             ends a two-member conversation (members 0; 2026-11-15 run picked two Joneses). The stale entry stays
        //             only where that walk does not reach (#166).
        //   "state":  ConvState: gone members of that conversation, its member count, destroyed (the seeded Sim object; its
        //             description may get a new Sim object meanwhile, which is not in the conversation).
        //   "expect left" (switches off) / "expect cleaned" (deadrefsweep and deadrefconvo on): throws unless the gone member
        //             is still there (left) or gone (cleaned). Either way the conversation is taken off the first townie.
        //             Since 2026-11-23: kCvSamples conversations per arm, judged per sample (DeadRefsCore.ConvSampleVerdict:
        //             an empty list counts as cleaned only with this conversation's own phase-15 removal; a host that left
        //             before the check is n/a), arm verdict DeadRefsCore.ConvArmVerdict (no fail, >= 3 conclusive).
        public class ConvState { public int gone, members, samples, goneSamples, pending; public bool destroyed, goneAll; }
        // one seeded conversation (several per arm since 2026-11-23, Rodney: one bad sample must not decide the run)
        class CvSample { public Sim host, victim; public Conversation conv; public SimDescription desc; public Vector3 pos; }
        static List<CvSample> sCvSamples;
        static Dictionary<Conversation, int> sCvRemoved; // phase 15 removals per seeded conversation (ConversationHolders)
        const int kCvSamples = 5;

        static int CvRemovedHere(Conversation cv) { int n; return sCvRemoved != null && cv != null && sCvRemoved.TryGetValue(cv, out n) ? n : 0; }
        static bool CvHostLeft(CvSample x) { return SimGone(x.host) || x.host.SocialComponent == null || x.host.SocialComponent.Conversation != x.conv; }
        static void CvCount(Conversation cv)
        {
            if (sCvRemoved == null || sCvSamples == null) return;
            foreach (CvSample y in sCvSamples) if (y.conv == cv) { int n; sCvRemoved.TryGetValue(cv, out n); sCvRemoved[cv] = n + 1; return; }
        }

        public static object DeadRefConversationCheck(string what)
        {
            if (sConvMembers == null) throw new InvalidOperationException("conversation check: mMembers not found");
            if (what == "seed clean")
            {
                // Repro-only entry point (docs/330 §8.3 try 4): seed, then run phase 15's per-Sim step over every Sim at once in
                // this same agent call (one sim-thread call: no host can run an interaction and leave in between). Same
                // ConversationHolders body the pass runs (switch deadrefconvo checked inside), same unsafe-state refusal; the pass
                // itself and its cadence are untouched.
                string seeded = (string)DeadRefConversationCheck("seed");
                string why = DeadRefsCore.ConvSeedCleanGate(ShortcutOn("deadrefsweep"), DeadRefUnsafe(false));
                if (why != null) return seeded + "; phase 15 now: not run (" + why + ")";
                int[] c = PatchCounters(); int r0 = c[995], sims = 0;
                foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    sims++;
                    try { ConversationHolders(x); } catch (Exception) { c[410]++; }
                }
                return seeded + "; phase 15 now: " + sims + " Sims stepped, " + (c[995] - r0) + " members removed";
            }
            if (what == "seed")
            {
                // kCvSamples unrelated (host, victim) pairs of distinct townies; hosts not talking already
                List<Sim> used = new List<Sim>(); List<CvSample> ss = new List<CvSample>();
                sCvRemoved = new Dictionary<Conversation, int>();
                for (int tries = 0; ss.Count < kCvSamples && tries < 4 * kCvSamples; tries++)
                {
                    Sim host = DrPickTownieNot(used, null);
                    if (host == null) break;
                    used.Add(host);
                    if (host.SocialComponent == null || host.SocialComponent.Conversation != null) continue;
                    Sim victim = DrPickTownieNot(used, host);
                    if (victim == null) break;
                    used.Add(victim);
                    Conversation cv = (Conversation)Activator.CreateInstance(typeof(Conversation), true);
                    List<Sim> m = (List<Sim>)sConvMembers.GetValue(cv);
                    m.Add(host); m.Add(victim);
                    host.SocialComponent.Conversation = cv; // the field only: SetConversation would touch the host's posture and UI
                    CvSample x = new CvSample(); x.host = host; x.victim = victim; x.conv = cv; x.desc = victim.SimDescription; x.pos = victim.Position;
                    ss.Add(x);
                }
                if (ss.Count < 3)
                {
                    foreach (CvSample x in ss) x.host.SocialComponent.Conversation = null;
                    throw new InvalidOperationException("conversation seed: only " + ss.Count + " unrelated townie pairs (need 3)");
                }
                sCvSamples = ss;
                List<string> names = new List<string>();
                foreach (CvSample x in ss) { names.Add(x.host.FullName + " with " + x.victim.FullName); x.victim.Destroy(); }
                return "conversation seed: " + ss.Count + " samples (" + string.Join("; ", names.ToArray()) + "), the second Sim objects destroyed";
            }
            if (sCvSamples == null) throw new InvalidOperationException("conversation " + what + ": no seed");
            if (what == "state")
            {
                ConvState st = new ConvState(); st.destroyed = true; st.goneAll = true; st.samples = sCvSamples.Count;
                foreach (CvSample x in sCvSamples)
                {
                    List<Sim> mm = (List<Sim>)sConvMembers.GetValue(x.conv);
                    int g = 0; foreach (Sim y in mm) if (SimGone(y)) g++;
                    st.gone += g; st.members += mm.Count;
                    if (g > 0) st.goneSamples++; else st.goneAll = false;
                    if (!SimGone(x.victim)) st.destroyed = false;
                    if (g > 0 && !CvHostLeft(x)) st.pending++;  // not cleaned yet and the host still there to be cleaned
                }
                return st;
            }
            if (what != "expect left" && what != "expect cleaned") return "conversation <seed|state|expect left|expect cleaned>";
            bool on = ShortcutOn("deadrefsweep") && ShortcutOn("deadrefconvo");
            bool expectLeft = what == "expect left";
            int pass = 0, fail = 0, na = 0; List<string> lines = new List<string>();
            foreach (CvSample x in sCvSamples)
            {
                List<Sim> mm = (List<Sim>)sConvMembers.GetValue(x.conv);
                int g = 0; foreach (Sim y in mm) if (SimGone(y)) g++;
                bool left = CvHostLeft(x); int rh = CvRemovedHere(x.conv);
                string v = DeadRefsCore.ConvSampleVerdict(expectLeft, on, g, mm.Count, rh, left);
                if (v == "pass") pass++; else if (v == "fail") fail++; else na++;
                lines.Add(x.host.FullName + ": " + v + " (gone " + g + ", members " + mm.Count + ", removedHere " + rh + (left ? ", host left" : "") + ")");
                if (!left && x.host.SocialComponent != null) x.host.SocialComponent.Conversation = null;
                mm.Clear();
            }
            List<string> back = new List<string>();
            foreach (CvSample x in sCvSamples) back.Add(x.desc.FullName + " " + DrPutBack(x.desc, x.pos));
            sCvSamples = null; sCvRemoved = null;
            string verdict = DeadRefsCore.ConvArmVerdict(pass, fail, na);
            string line = verdict + ": " + pass + " pass, " + fail + " fail, " + na + " n/a (switches " + on + "); " + string.Join("; ", lines.ToArray()) + "; " + string.Join("; ", back.ToArray());
            if (verdict != "pass") throw new InvalidOperationException("conversation " + what + ": " + line);
            return "as expected; " + line;
        }

        // A townie not in `used` (DrPickTownie's rules); unrelatedTo: no relationship to that Sim either, nor to any used Sim
        // (one Destroy must not reach another sample's conversation through Relationship.RemoveReferencesToSim).
        static Sim DrPickTownieNot(List<Sim> used, Sim unrelatedTo)
        {
            Household active = Household.ActiveHousehold;
            Lot home = active != null ? active.LotHome : null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (used.Contains(s)) continue;
                SimDescription d = s.SimDescription;
                if (IsPlayerSim(s) || s.IsPet || !d.IsValidDescription || !d.TeenOrAbove) continue;  // PlayerSims.cs: d != null after it
                if ((home != null && s.LotCurrent == home) || d.AssignedRole != null || d.CreatedByService != null) continue;
                if (unrelatedTo != null && Relationship.Get(unrelatedTo, s, false) != null) continue;
                bool rel = false;
                foreach (Sim u in used) if (Relationship.Get(u, s, false) != null) { rel = true; break; }
                if (rel) continue;
                return s;
            }
            return null;
        }

        // A townie for a hard state: not selectable, no pet, teen or older, not of the active household, not on its home
        // lot, no role or service, a valid description.
        static Sim DrPickTownie() { return DrPickTownie(null, null); }
        static Sim DrPickTownie(SimDescription except) { return DrPickTownie(except, null); }
        // unrelatedTo: skip Sims with a relationship to that Sim (conversation seed).
        static Sim DrPickTownie(SimDescription except, Sim unrelatedTo)
        {
            Household active = Household.ActiveHousehold;
            Lot home = active != null ? active.LotHome : null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SimDescription d = s.SimDescription;
                if (IsPlayerSim(s) || s.IsPet || d == except || !d.IsValidDescription || !d.TeenOrAbove) continue;  // PlayerSims.cs: d != null after it
                if ((home != null && s.LotCurrent == home) || d.AssignedRole != null || d.CreatedByService != null) continue;
                if (unrelatedTo != null && Relationship.Get(unrelatedTo, s, false) != null) continue;
                return s;
            }
            return null;
        }

        // The townie's Sim object again where it stood (what a reset does after its Destroy).
        static string DrPutBack(SimDescription d, Vector3 pos)
        {
            if (d == null || !d.IsValidDescription) return "not put back (description gone)";
            if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) return "already in the world";
            return d.Instantiate(pos) != null ? "put back" : "Instantiate returned null";
        }

        // Before a save (DisposeSaveHook): the three big dictionaries only, gone entries only (field reads per entry; the
        // spread pass did the rest during play). Returns the work line.
        public static string DeadRefSavePass()
        {
            if (!ShortcutOn("deadrefsweep")) return "off";
            int[] c = PatchCounters();
            string why = DeadRefUnsafe(true);
            if (why != null) { c[410]++; return "refused: " + why; }
            if (sDeadRefWatch == null) sDeadRefWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            sDeadRefWatch.Restart();
            int k0 = c[395], a0 = c[397], o0 = c[398];
            List<object> keys = new List<object>();
            foreach (SimDescription d in Relationship.sAllRelationships.Keys) if (DescGone(d)) keys.Add(d);
            if (DeadRefsCore.LooksLikeLoad(keys.Count, Relationship.sAllRelationships.Count)) { c[410]++; return "refused: most relationship keys invalid"; }
            foreach (object d in keys) RelRemoveKey(d as SimDescription);
            foreach (object s in AgingStatesToCheck()) AgingRemove(s as AgingState);
            foreach (object d in AlarmOwnersToCheck()) AlarmOwnerClear(d as SimDescription);
            long us = sDeadRefWatch.GetElapsedTime();
            if (us > c[409]) c[409] = (int)Math.Min(us, int.MaxValue);
            return "save pass: -" + (c[395] - k0) + " relationship keys, -" + (c[397] - a0) + " aging states, -" + (c[398] - o0) + " alarm owners, " + us + " us";
        }

        // Agent checks (repros bp-deadrefs-check, bp-deadrefs-sweep). No game state is changed except by "sweep"/"savepass"
        // and the made-up description of "relget" / "aging" (removed again).
        //   "count":    gone entries per holder now (no change).
        //   "relget":   Relationship.Get on a new, never-valid SimDescription: off = EA adds a key (removed again), on = none.
        //   "aging":    AgingManager.IsAgingStateValid on an AgingState of that kind of description: off true, on false.
        //   "sweep":    starts the spread pass now (deadrefsweep must be on); counters show it finish.
        //   "savepass": the pre-save pass now.
        delegate bool AgingValidFn(AgingState state);

        public static string DeadRefCheck(string what)
        {
            switch (what)
            {
                case "count": return DeadRefCounts();
                case "relget":
                {
                    SimDescription fake = new SimDescription(); // never Fixup'd: IsValidDescription false
                    try { Relationship.Get(fake); return "relget: key added " + Relationship.sAllRelationships.ContainsKey(fake); }
                    finally { Relationship.sAllRelationships.Remove(fake); }
                }
                case "aging":
                {
                    ConstructorInfo ctor = typeof(AgingState).GetConstructor(kInstAll, null, new Type[] { typeof(SimDescription) }, null);
                    MethodInfo valid = typeof(AgingManager).GetMethod("IsAgingStateValid", kInstAll);
                    if (ctor == null || valid == null || AgingManager.Singleton == null) return "aging: not found";
                    object state = ctor.Invoke(new object[] { new SimDescription() });
                    // swapped method: a delegate, not MethodInfo.Invoke (see EaFixes PrefRemoveFn)
                    return "aging: valid " + ((AgingValidFn)Fixes.Bind(typeof(AgingValidFn), AgingManager.Singleton, valid))((AgingState)state);
                }
                case "sweep": DrAllDue(); return "sweep: started " + DeadRefSweepStart() + " (" + (DeadRefUnsafe(false) ?? "safe") + ")";
                case "savepass": return DeadRefSavePass();
                case "pausemark": sDrPauseMark = DrPauseNow(); return "pausemark: " + DrPauseState();
                case "pausestate": return "pausestate: " + DrPauseState(); // pause-cas-buy-check: counts since the last pausemark
                default: return "unknown check " + what + " (count, relget, aging, sweep, savepass, pausemark, pausestate; dartboards: DeadRefDartCheck, use lists: DeadRefUseListCheck, owner components: DeadRefOwnerCheck, disposed handlers: DeadRefHandlerCheck, celebrity reactors: DeadRefCelebrityCheck, cooking handlers: DeadRefCookingCheck, conversations: DeadRefConversationCheck)";
            }
        }

        static int[] sDrPauseMark = new int[5];
        static int[] DrPauseNow()
        {
            int[] k = PatchCounters();
            Household hh = Household.ActiveHousehold;
            return new int[] { k[406], k[405], k[410], k[1727], hh != null ? hh.AllSimDescriptions.Count : -1 };
        }

        static string DrPauseState()
        {
            int[] n = DrPauseNow(), m = sDrPauseMark;
            return "slices +" + (n[0] - m[0]) + ", passes +" + (n[1] - m[1]) + ", refused +" + (n[2] - m[2]) + ", pausedwaits +" + (n[3] - m[3]) + ", household " + m[4] + "->" + n[4]
                + ", task " + (TaskAlive(sDeadRefTask) ? "alive" : "none") + ", frozen " + SimFrozenOrNotLive() + " | " + (DeadRefUnsafe(false) ?? "safe");
        }

        static string DeadRefCounts()
        {
            int relGone = 0, relEntries = 0;
            foreach (KeyValuePair<SimDescription, Dictionary<SimDescription, Relationship>> kv in Relationship.sAllRelationships)
            {
                if (DescGone(kv.Key)) relGone++;
                else if (kv.Value != null) foreach (SimDescription o in kv.Value.Keys) if (DescGone(o)) relEntries++;
            }
            int react = 0, topics = 0, coworkers = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s.LookAtManager != null && sLastReact != null)
                {
                    Dictionary<SimDescription, DateAndTime> r = sLastReact.GetValue(s.LookAtManager) as Dictionary<SimDescription, DateAndTime>;
                    if (r != null) foreach (SimDescription k in r.Keys) if (DescGone(k)) react++;
                }
                SimActiveTopics t = s.SocialComponent != null && sSimTopics != null ? sSimTopics.GetValue(s.SocialComponent) as SimActiveTopics : null;
                List<ActiveTopic> u = t != null && sUnforgettable != null ? sUnforgettable.GetValue(t) as List<ActiveTopic> : null;
                if (u != null) foreach (ActiveTopic a in u) if (a != null && a.Parameter != null && DescGone(a.Parameter)) topics++;
            }
            int uselists = 0, owners = 0, handlers = 0;
            int celebs = 0, convs = 0, cooking = 0;
            foreach (Sim cs in Sims3.Gameplay.Queries.GetObjects<Sim>()) { celebs += CelebrityGone(cs); convs += ConversationGone(cs); }
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>()) { uselists += UseListGone(g); owners += OwnerGone(g); handlers += HandlerGone(g); cooking += CookingGone(g); }
            int darts = 0;
            foreach (Dartboard b in Sims3.Gameplay.Queries.GetObjects<Dartboard>()) darts += DartGone(b);
            foreach (SimDescription d in Household.EverySimDescription())
            {
                if (d == null || d.CareerManager == null) continue;
                foreach (Occupation job in new Occupation[] { d.CareerManager.Occupation, d.CareerManager.School })
                    if (job != null && job.Coworkers != null) foreach (SimDescription w in job.Coworkers) if (DescGone(w)) coworkers++;
            }
            return "count: relationship keys gone " + relGone + "/" + Relationship.sAllRelationships.Count + ", entries naming gone " + relEntries
                + ", aging states gone " + AgingStatesToCheck().Count + ", alarm owners gone " + AlarmOwnersToCheck().Count
                + ", react times gone " + react + ", topics gone " + topics + ", coworkers gone " + coworkers + ", dartboard entries gone " + darts + ", use-list entries gone " + uselists + ", owner entries gone " + owners + ", disposed handlers gone " + handlers + ", celebrity reactors gone " + celebs + ", cooking handlers stale " + cooking + ", conversation members gone " + convs
                + ", no-outfit descriptions " + NoOutfitDescriptions().Count + " | " + (DeadRefUnsafe(false) ?? "safe");
        }
    }
}
