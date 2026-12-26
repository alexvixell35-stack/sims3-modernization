using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/746: three default-off EA fixes from the 2026-12-09 log leads. Built from code, not run in game. Rules in
    // EaCachesCore.cs (tools/selftest/eacaches). Counters [8720-8739].
    //
    // agingscan (kAgingScan). [verified, decompiled] Household.IsSomeActiveSimAging asks Queries.GetObjects<ICake>() (every
    // cake object in the world) on each call; InWorldSubState.IsEditTownValid calls it from interaction tests (move-in
    // socials, travel, phone / computer moves). Stall watch: 178-289 ms per call (phase-20261207-0312). The only writer of
    // Cake.mbSimCurrentlyAgingUp = true is the Run of the two birthday-cake interactions, which call
    // Gameflow.DisableSave(this, ...) on the next line with no yield in between, and clear the flag in Cleanup before
    // EnableSave(this). So with no save lock held no cake can be flagged by a running interaction: the answer is false
    // without the scan. With any save lock held, EA's scan runs. A flag left true with no interaction (a forced save
    // mid-ceremony, then a load) is caught by one EA scan per world with no locks held: if that finds a flagged cake the
    // shortcut stays off for the world (counter 8723). Same answer as EA's otherwise. Not Sim behaviour: no hh variant.
    // Counters [8720] answered false without the scan, [8721] EA's scan (save lock held), [8722] verify scans,
    // [8723] stale flag found (shortcut off this world), [8724] errors.
    //
    // startdup (kStartDup). [verified, decompiled] GameObject startup after a load runs OnLoad then OnStartup. Persisted
    // alarms (AlarmType < NeverPersisted) and lot reaction broadcasters (Lot.mSavedData.mReactions) come back from the save,
    // and these OnStartup bodies add them again with no check, so each save+load adds one more copy:
    //   Stadium.OnStartupRabbitHole: up to 11 DeleteOnReset day alarms (games and concerts simulated once per copy;
    //     the player's Overwatch log: 11 "Removed Duplicate Alarm ... (Stadium)").
    //   SolarPanel.OnStartup: the two AlwaysPersisted sunrise / sunset alarms.
    //   Pool.OnStartup (and BuildableFountain, a Pool): an unstored EnterPoolArea broadcaster (Overwatch "Duplicate Enter
    //     Broadcaster" Pool / BuildableFountain x4).
    //   FireSource.OnStartup: mReactToFire is [Persistable(false)], so after a load it is null and a second fire broadcaster
    //     is made while the saved one stays on the lot (Overwatch "Duplicate Enter Broadcaster: FireSource").
    //   Siblings (tools/static sweep, same shape): FridgeReward.OnStartup (mBroadcaster [Persistable(false)]),
    //     ChocolateFountain.OnStartup and PlaypenClassic.OnStartup (field saved, but OnStartup overwrites it with a new one,
    //     so the saved broadcaster stays on the lot with nothing pointing at it).
    // Fix (runtime only, no save edit): around EA's body the owner's alarms / broadcasters are listed before and after.
    //   An alarm EA just added whose callback (method and target) an older alarm of the owner already has: the older one
    //   is removed (EA's fresh one keeps EA's timing for today, e.g. the season's sunrise).
    //   A broadcaster EA just added with the same pulse radius, callbacks and interaction as an older one of the owner: the new
    //   one is disposed (it has no Sims yet, so no exit callbacks run) and FireSource.mReactToFire points at the kept one.
    // Objects created in play have nothing older: untouched. Object-level, no Sim targeted: no hh variant.
    // Counters [8725] older duplicate alarms removed, [8726] new duplicate broadcasters disposed, [8727] object field
    // re-pointed, [8728] errors.
    //
    // activeactornull (kActiveActorNull). [verified, decompiled] Urnstone (last selectable Sim dies) and the social worker's
    // game over call PlumbBob.ForceSelectActor(null) while live mode still runs; world alarms keep firing. These read the
    // active / selected Sim with no null check (sweep: tools/static/activeactor-sweep.py, 132 unchecked of 362):
    //   LunarCycleManager.PossiblySpawnZombie (repeating alarm all full-moon night): null -> no spawn (it spawns near the
    //     selected Sim).
    //   GrimReaperSituation.ShouldDoDeathEvent: null selected -> EA's first two terms (the third cannot hold).
    //   FishTank.OnShouldFeedAutonomously (alarm on every tank): null active, tank off the active lot -> EA's own feed
    //     branch (a null home lot is never the tank's lot).
    //   StoryProgression Notifications.PlaceNotificationCall: null active -> no call (no household to ring).
    //   ProSports.GetWorkersForGameDayPickup / GetWorkersForGameDayTakeHome (the game-day carpools' rider callbacks, run by
    //     CarpoolManager's alarms): null active -> no riders (EA lists the active household's pro athletes; there is none),
    //     the carpool's own no-riders path, as carpoolactornull does for the carpool Run (docs/657).
    // The rest of the sweep is UI, interaction Run/Test (an actor exists) or already guarded (elvisgnomeguard, docs/587).
    // Reach filter (tools/static/activeactor-reach-sweep.py, 2026-12-10): leads in docs/746 §5b.
    // Only the exact null case changes; nothing to exempt (no active household exists then).
    // Counters [8730] zombie spawns skipped, [8731] death-event tests answered, [8732] fish tanks fed, [8733] calls
    // skipped, [8734] errors, [8735] game-day rider lists answered empty; 8736-8739 spare.
    // Would counters (switch off, EA's path ran on the case): [27290] agingscan (EA's cake scan with no save lock held),
    // [27291] startdup (duplicate left in place), [27292] activeactornull (no active / selected Sim at a guarded site).
    // Check: EaCachesCheck(sw, run|result) (result also writes "<sw> result (switch on|off): would ..." to the log).
    // Forced repros agingscan-force, startdup-force, activeactornull-force (queue force-pr1029-1221).
    public static partial class Fixes
    {
        const int kEac = 8720;
        // would counters (switch off, EA's path ran on the case the fix changes): agingscan / startdup / activeactornull
        const int kEacWould = 27290;
        const BindingFlags kEacAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // ---- agingscan ----
        static readonly FieldInfo sAsLocks = typeof(Sims3.Gameplay.Gameflow).GetField("mSaveGameLocks", kEacAll);
        static object sAsWorld;          // AlarmManager.Global of the world the verdict below belongs to
        static bool sAsVerified, sAsStale;

        static void ApplyAgingScan()
        {
            if (!Instantiator.kAgingScan) return;
            if (sAsLocks == null) { AppliedLog().Add("agingscan: not found: Gameflow.mSaveGameLocks"); return; }
            bool ok = Patch(typeof(Household), "get_IsSomeActiveSimAging", Type.EmptyTypes, typeof(AsHook), "AgingHook", "AgingOrig");
            TunedLog("kAgingScan", ok, "agingscan Household.IsSomeActiveSimAging hook");
        }

        public class AsHook
        {
            public static bool AgingHook()
            {
                int[] c = PatchCounters();
                int v;
                bool would = false;
                try
                {
                    if (!ReferenceEquals(sAsWorld, AlarmManager.Global)) { sAsWorld = AlarmManager.Global; sAsVerified = sAsStale = false; }
                    IList locks = sAsLocks.GetValue(Sims3.SimIFace.Gameflow.Singleton) as IList;
                    bool on = ShortcutOn("agingscan"), empty = locks == null || locks.Count == 0;
                    v = EaCachesCore.AgingDecide(on, empty, sAsVerified, sAsStale);
                    would = !on && empty;  // off: EA's world scan with no save lock held (the on path skips it once verified)
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kEac + 4]++; v = EaCachesCore.kAgeEa; }
                if (v == EaCachesCore.kAgeFalse) { c[kEac]++; return false; }
                bool ea = AgingOrig();
                if (v == EaCachesCore.kAgeVerify)
                {
                    c[kEac + 2]++;
                    if (ea) { sAsStale = true; c[kEac + 3]++; DiagLine("agingscan: a cake is flagged aging with no save lock held; EA's scan kept for this world"); }
                    else sAsVerified = true;
                }
                else if (would) c[kEacWould]++;
                else c[kEac + 1]++;
                return ea;
            }
            public static bool AgingOrig() { return false; }  // receives Household.IsSomeActiveSimAging's getter
        }

        // ---- startdup ----
        static readonly FieldInfo sSdIndex = typeof(AlarmManager).GetField("mGameObjectIndex", kEacAll);
        static readonly FieldInfo sSdTimers = typeof(AlarmManager).GetField("mTimers", kEacAll);
        static readonly FieldInfo sSdLotData = typeof(Lot).GetField("mSavedData", kEacAll);
        static readonly FieldInfo sSdEnterCb = typeof(ReactionBroadcaster).GetField("mOnEnterCallback", kEacAll);
        static readonly FieldInfo sSdExitCb = typeof(ReactionBroadcaster).GetField("mOnExitCallback", kEacAll);
        static readonly FieldInfo sSdEnterIop = typeof(ReactionBroadcaster).GetField("mOnEnterInteraction", kEacAll);
        static readonly FieldInfo sSdFire = typeof(FireSource).GetField("mReactToFire", kEacAll);
        static FieldInfo sSdReactions;
        static readonly FieldInfo sSdFridge = typeof(FridgeReward).GetField("mBroadcaster", kEacAll);
        static readonly FieldInfo sSdChoco = typeof(ChocolateFountain).GetField("mImpressedByChocolateFountainBroadcast", kEacAll);
        static readonly FieldInfo sSdPlaypen = typeof(PlaypenClassic).GetField("mPerturbedByPlaypenBroadcaster", kEacAll);

        static void ApplyStartDup()
        {
            if (!Instantiator.kStartDup) return;
            if (sSdLotData != null) sSdReactions = sSdLotData.FieldType.GetField("mReactions", kEacAll);
            string miss = (sSdIndex == null ? "AlarmManager.mGameObjectIndex " : "") + (sSdTimers == null ? "AlarmManager.mTimers " : "")
                + (sSdReactions == null ? "Lot.mSavedData.mReactions " : "") + (sSdEnterCb == null || sSdExitCb == null || sSdEnterIop == null ? "ReactionBroadcaster callbacks " : "")
                + (sSdFire == null || sSdFridge == null || sSdChoco == null || sSdPlaypen == null ? "broadcaster fields (FireSource / FridgeReward / ChocolateFountain / PlaypenClassic)" : "");
            if (miss.Length > 0) { AppliedLog().Add("startdup: not found: " + miss.Trim()); return; }
            bool ok = Patch(typeof(Stadium), "OnStartupRabbitHole", Type.EmptyTypes, typeof(SdStadiumHook), "StartHook", "StartOrig");
            ok &= Patch(typeof(SolarPanel), "OnStartup", Type.EmptyTypes, typeof(SdSolarHook), "StartHook", "StartOrig");
            ok &= Patch(typeof(Pool), "OnStartup", Type.EmptyTypes, typeof(SdPoolHook), "StartHook", "StartOrig");
            ok &= Patch(typeof(FireSource), "OnStartup", Type.EmptyTypes, typeof(SdFireHook), "StartHook", "StartOrig");
            ok &= Patch(typeof(FridgeReward), "OnStartup", Type.EmptyTypes, typeof(SdFridgeHook), "StartHook", "StartOrig");
            ok &= Patch(typeof(ChocolateFountain), "OnStartup", Type.EmptyTypes, typeof(SdChocoHook), "StartHook", "StartOrig");
            ok &= Patch(typeof(PlaypenClassic), "OnStartup", Type.EmptyTypes, typeof(SdPlaypenHook), "StartHook", "StartOrig");
            TunedLog("kStartDup", ok, "startdup hooks (Stadium.OnStartupRabbitHole, SolarPanel / Pool / FireSource / FridgeReward / ChocolateFountain / PlaypenClassic.OnStartup)");
        }

        static string SdDelegateKey(Delegate d) { return d == null ? "-" : d.Method.DeclaringType.FullName + "." + d.Method.Name + "@" + (d.Target == null ? 0 : d.Target.GetHashCode()); }

        // the alarm managers that may hold the owner's alarms (GameObject.AddAlarm* uses the lot's, or Global)
        static List<AlarmManager> SdManagers(GameObject o)
        {
            List<AlarmManager> r = new List<AlarmManager>();
            if (AlarmManager.Global != null) r.Add(AlarmManager.Global);
            Lot lot = o.LotCurrent;
            if (lot != null && lot.AlarmManager != null && !ReferenceEquals(lot.AlarmManager, AlarmManager.Global)) r.Add(lot.AlarmManager);
            return r;
        }

        sealed class SdAlarm { public AlarmManager M; public AlarmHandle H; public string Key; }
        sealed class SdSnap { public List<SdAlarm> Alarms = new List<SdAlarm>(); public List<ReactionBroadcaster> Reactions = new List<ReactionBroadcaster>(); }

        static List<SdAlarm> SdAlarms(GameObject o)
        {
            List<SdAlarm> r = new List<SdAlarm>();
            foreach (AlarmManager m in SdManagers(o))
            {
                IDictionary index = sSdIndex.GetValue(m) as IDictionary, timers = sSdTimers.GetValue(m) as IDictionary;
                if (index == null || timers == null || !index.Contains(o)) continue;
                IList handles = index[o] as IList;
                if (handles == null) continue;
                foreach (object h in handles)
                {
                    IList l = timers.Contains(h) ? timers[h] as IList : null;
                    object t = l != null && l.Count > 0 ? l[0] : null;
                    FieldInfo cbf = t != null ? t.GetType().GetField("CallBack", kEacAll) : null;
                    Delegate cb = cbf != null ? cbf.GetValue(t) as Delegate : null;
                    if (cb == null) continue;
                    SdAlarm a = new SdAlarm();
                    a.M = m; a.H = (AlarmHandle)h; a.Key = SdDelegateKey(cb);
                    r.Add(a);
                }
            }
            return r;
        }

        static IList SdLotReactions(GameObject o)
        {
            Lot lot = o.LotCurrent ?? LotManager.GetWorldLot();  // ReactionBroadcaster.Init: the world lot when off lot
            object data = lot != null ? sSdLotData.GetValue(lot) : null;
            return data != null ? sSdReactions.GetValue(data) as IList : null;
        }

        static List<ReactionBroadcaster> SdReactions(GameObject o)
        {
            List<ReactionBroadcaster> r = new List<ReactionBroadcaster>();
            IList all = SdLotReactions(o);
            if (all == null) return r;
            foreach (object x in all)
            {
                ReactionBroadcaster b = x as ReactionBroadcaster;
                if (b != null && ReferenceEquals(b.BroadcastingObject, o)) r.Add(b);
            }
            return r;
        }

        static string SdReactionKey(ReactionBroadcaster b)
        {
            InteractionObjectPair iop = sSdEnterIop.GetValue(b) as InteractionObjectPair;
            // params by value: the saved broadcaster holds its own loaded copy of EA's static params object
            return (b.BroadcasterParams == null ? "-" : b.BroadcasterParams.PulseRadius.ToString("R")) + "|" + SdDelegateKey(sSdEnterCb.GetValue(b) as Delegate) + "|"
                + SdDelegateKey(sSdExitCb.GetValue(b) as Delegate) + "|" + (iop != null && iop.InteractionDefinition != null ? iop.InteractionDefinition.GetType().FullName : "-");
        }

        static SdSnap SdBefore(GameObject o)
        {
            // read-only snapshot also with the switch off (the hooks run at load only, for these 7 types): SdAfter then counts
            // the duplicates EA added as "would" and leaves them
            try
            {
                SdSnap s = new SdSnap();
                s.Alarms = SdAlarms(o);
                s.Reactions = SdReactions(o);
                return s;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEac + 8]++; return null; }
        }

        // The snapshot waits here, not in the hook's frame: that frame can be saved asleep in EA's startup, and a class of ours
        // cannot be saved. After a load in mid-startup there is none, and SdAfter does nothing.
        static readonly Dictionary<ulong, SdSnap> sSdPending = new Dictionary<ulong, SdSnap>();
        static void SdKeep(GameObject o) { SdSnap s = SdBefore(o); if (s != null) sSdPending[o.ObjectId.Value] = s; }
        static SdSnap SdTake(GameObject o)
        {
            SdSnap s;
            if (sSdPending.TryGetValue(o.ObjectId.Value, out s)) sSdPending.Remove(o.ObjectId.Value);
            return s;
        }
        static void SdFinish(GameObject o) { SdAfter(o, SdTake(o), null); }
        static void SdFinishHeld(GameObject o, FieldInfo field) { SdAfterHeld(o, SdTake(o), field); }
        internal static void SdWorldQuit() { sSdPending.Clear(); }  // a task dropped mid-startup never reaches the finally

        // After EA's startup: drop the duplicates EA just added. Returns the broadcaster kept in place of a disposed new one
        // (for the field that held the new one), else null.
        static ReactionBroadcaster SdAfter(GameObject o, SdSnap s, ReactionBroadcaster heldNew)
        {
            if (s == null) return null;
            int[] c = PatchCounters();
            ReactionBroadcaster keptForHeld = null;
            bool on = ShortcutOn("startdup");
            int was = c[kEac + 5] + c[kEac + 6] + c[kEacWould + 1];
            try
            {
                if (s.Alarms.Count > 0)
                {
                    List<SdAlarm> now = SdAlarms(o);
                    List<string> before = new List<string>(), after = new List<string>();
                    List<bool> added = new List<bool>();
                    foreach (SdAlarm a in s.Alarms) before.Add(a.Key);
                    foreach (SdAlarm a in now)
                    {
                        after.Add(a.Key);
                        bool isOld = false;
                        foreach (SdAlarm b in s.Alarms) if (b.H == a.H && ReferenceEquals(b.M, a.M)) { isOld = true; break; }
                        added.Add(!isOld);
                    }
                    foreach (int i in EaCachesCore.AddedDuplicates(before, after, added))
                    {
                        if (!on) { c[kEacWould + 1]++; continue; }
                        // keep EA's fresh alarm, remove one older alarm with the same callback
                        for (int j = 0; j < s.Alarms.Count; j++)
                        {
                            SdAlarm old = s.Alarms[j];
                            if (old.Key != after[i]) continue;
                            old.M.RemoveAlarm(old.H);
                            s.Alarms.RemoveAt(j);
                            c[kEac + 5]++;
                            break;
                        }
                    }
                }
                if (s.Reactions.Count > 0)
                {
                    List<ReactionBroadcaster> now = SdReactions(o);
                    List<string> before = new List<string>(), after = new List<string>();
                    List<bool> added = new List<bool>();
                    foreach (ReactionBroadcaster b in s.Reactions) before.Add(SdReactionKey(b));
                    foreach (ReactionBroadcaster b in now) { after.Add(SdReactionKey(b)); added.Add(!s.Reactions.Contains(b)); }
                    foreach (int i in EaCachesCore.AddedDuplicates(before, after, added))
                    {
                        if (!on) { c[kEacWould + 1]++; continue; }
                        ReactionBroadcaster fresh = now[i], kept = null;
                        foreach (ReactionBroadcaster b in s.Reactions) if (SdReactionKey(b) == after[i]) { kept = b; break; }
                        if (kept == null) continue;
                        fresh.Dispose();  // no Sim considered yet: no exit callback runs
                        s.Reactions.Remove(kept);
                        c[kEac + 6]++;
                        if (ReferenceEquals(fresh, heldNew)) keptForHeld = kept;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kEac + 8]++; }
            if (c[kEac + 5] + c[kEac + 6] + c[kEacWould + 1] != was)
                DiagLine("startdup: " + o.GetType().Name + " 0x" + o.ObjectId.Value.ToString("X") + ": totals alarms removed " + c[kEac + 5] + ", broadcasters disposed " + c[kEac + 6]
                    + ", left (switch off) " + c[kEacWould + 1]);
            return keptForHeld;
        }

        public abstract class SdStadiumHook : Stadium
        {
            public void StartHook() { SdKeep(this); try { StartOrig(); SdFinish(this); } finally { SdTake(this); } }
            public void StartOrig() { }  // receives Stadium.OnStartupRabbitHole
        }

        public abstract class SdSolarHook : SolarPanel
        {
            public void StartHook() { SdKeep(this); try { StartOrig(); SdFinish(this); } finally { SdTake(this); } }
            public void StartOrig() { }  // receives SolarPanel.OnStartup
        }

        public abstract class SdPoolHook : Pool
        {
            public void StartHook() { SdKeep(this); try { StartOrig(); SdFinish(this); } finally { SdTake(this); } }
            public void StartOrig() { }  // receives Pool.OnStartup
        }

        // After EA's startup of an object that holds its broadcaster in `field`: a disposed new duplicate is replaced in the
        // field by the saved one that stays, so the object's own Dispose / stop paths reach it.
        static void SdAfterHeld(GameObject o, SdSnap s, FieldInfo field)
        {
            if (s == null) return;
            ReactionBroadcaster held = null;
            try { held = field.GetValue(o) as ReactionBroadcaster; } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kEac + 8]++; }
            ReactionBroadcaster kept = SdAfter(o, s, held);
            if (kept == null) return;
            try { field.SetValue(o, kept); PatchCounters()[kEac + 7]++; }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEac + 8]++; }
        }

        public abstract class SdFireHook : FireSource
        {
            public void StartHook() { SdKeep(this); try { StartOrig(); SdFinishHeld(this, sSdFire); } finally { SdTake(this); } }
            public void StartOrig() { }  // receives FireSource.OnStartup
        }

        public abstract class SdFridgeHook : FridgeReward
        {
            public void StartHook() { SdKeep(this); try { StartOrig(); SdFinishHeld(this, sSdFridge); } finally { SdTake(this); } }
            public void StartOrig() { }  // receives FridgeReward.OnStartup
        }

        public abstract class SdChocoHook : ChocolateFountain
        {
            public void StartHook() { SdKeep(this); try { StartOrig(); SdFinishHeld(this, sSdChoco); } finally { SdTake(this); } }
            public void StartOrig() { }  // receives ChocolateFountain.OnStartup
        }

        public abstract class SdPlaypenHook : PlaypenClassic
        {
            public void StartHook() { SdKeep(this); try { StartOrig(); SdFinishHeld(this, sSdPlaypen); } finally { SdTake(this); } }
            public void StartOrig() { }  // receives PlaypenClassic.OnStartup
        }

        // ---- activeactornull ----
        static readonly MethodInfo sAanFeed = typeof(FishTank).GetMethod("FeedAllFish", kEacAll, null, new Type[] { typeof(bool) }, null);
        static readonly Type sAanNotif = typeof(Household).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");

        static void ApplyActiveActorNull()
        {
            if (!Instantiator.kActiveActorNull) return;
            bool ok = Patch(typeof(LunarCycleManager), "PossiblySpawnZombie", Type.EmptyTypes, typeof(AanHook), "ZombieHook", "ZombieOrig");
            ok &= Patch(typeof(GrimReaperSituation), "ShouldDoDeathEvent", new Type[] { typeof(Sim) }, typeof(AanHook), "DeathHook", "DeathOrig");
            if (sAanFeed != null) ok &= Patch(typeof(FishTank), "OnShouldFeedAutonomously", Type.EmptyTypes, typeof(AanFishHook), "FeedHook", "FeedOrig");
            else { ok = false; AppliedLog().Add("activeactornull: not found: FishTank.FeedAllFish(bool)"); }
            if (sAanNotif != null)
                ok &= Patch(sAanNotif, "PlaceNotificationCall", new Type[] { typeof(Household), typeof(Sims3.UI.CAS.IMiniSimDescription), typeof(string), typeof(string) },
                    typeof(AanHook), "CallHook", "CallOrig");
            else { ok = false; AppliedLog().Add("activeactornull: not found: StoryProgression.Notifications"); }
            Type[] riders = new Type[] { typeof(Lot), typeof(Lot), typeof(bool) };
            ok &= Patch(typeof(ProSports), "GetWorkersForGameDayPickup", riders, typeof(AanProHook), "PickHook", "PickOrig");
            ok &= Patch(typeof(ProSports), "GetWorkersForGameDayTakeHome", riders, typeof(AanProHook), "HomeHook", "HomeOrig");
            TunedLog("kActiveActorNull", ok, "activeactornull hooks (PossiblySpawnZombie, ShouldDoDeathEvent, FishTank feed alarm, PlaceNotificationCall, ProSports game-day riders)");
        }

        // true = take the fix's no-Sim answer; with the switch off the case is counted as "would" and EA's body runs
        static bool AanOn()
        {
            if (ShortcutOn("activeactornull")) return true;
            PatchCounters()[kEacWould + 2]++;
            return false;
        }

        public class AanHook
        {
            public static void ZombieHook()
            {
                if (PlumbBob.SelectedActor == null && AanOn()) { PatchCounters()[kEac + 10]++; return; }
                ZombieOrig();
            }
            public static void ZombieOrig() { }  // receives LunarCycleManager.PossiblySpawnZombie

            public static bool DeathHook(Sim deadSim)
            {
                if (PlumbBob.SelectedActor != null || !AanOn()) return DeathOrig(deadSim);
                PatchCounters()[kEac + 11]++;
                try
                {
                    return EaCachesCore.DeathEventNoSelected(deadSim != null, deadSim != null && deadSim.Household != null && deadSim.Household.IsActive,
                        deadSim != null && deadSim.LotCurrent == LotManager.ActiveLot);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEac + 14]++; return false; }
            }
            public static bool DeathOrig(Sim deadSim) { return false; }  // receives GrimReaperSituation.ShouldDoDeathEvent

            public static void CallHook(Household subjectHousehold, Sims3.UI.CAS.IMiniSimDescription subjectSimDescription, string answerKey, string missedKey)
            {
                if (Sim.ActiveActor == null && AanOn()) { PatchCounters()[kEac + 13]++; return; }
                CallOrig(subjectHousehold, subjectSimDescription, answerKey, missedKey);
            }
            public static void CallOrig(Household subjectHousehold, Sims3.UI.CAS.IMiniSimDescription subjectSimDescription, string answerKey, string missedKey) { }  // receives Notifications.PlaceNotificationCall
        }

        // ProSports' game-day carpool rider lists: no active Sim, no active household's athletes to list
        public class AanProHook
        {
            public List<Sim> PickHook(Lot startLot, Lot destLot, bool bCheckCurrentLot)
            {
                if (Sim.ActiveActor == null && AanOn()) { PatchCounters()[kEac + 15]++; return new List<Sim>(); }
                return PickOrig(startLot, destLot, bCheckCurrentLot);
            }
            public List<Sim> PickOrig(Lot startLot, Lot destLot, bool bCheckCurrentLot) { return null; }  // receives ProSports.GetWorkersForGameDayPickup

            public List<Sim> HomeHook(Lot startLot, Lot destLot, bool bCheckCurrentLot)
            {
                if (Sim.ActiveActor == null && AanOn()) { PatchCounters()[kEac + 15]++; return new List<Sim>(); }
                return HomeOrig(startLot, destLot, bCheckCurrentLot);
            }
            public List<Sim> HomeOrig(Lot startLot, Lot destLot, bool bCheckCurrentLot) { return null; }  // receives ProSports.GetWorkersForGameDayTakeHome
        }

        public abstract class AanFishHook : FishTank
        {
            public void FeedHook()
            {
                Lot lot = LotCurrent;
                if (Sim.ActiveActor == null && lot != null && EaCachesCore.FeedNoActive(lot.IsActive) && AanOn())
                {
                    PatchCounters()[kEac + 12]++;
                    try { sAanFeed.Invoke(this, new object[] { false }); }  // EA's branch: feed all fish, no effects
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kEac + 14]++; }
                    return;
                }
                FeedOrig();
            }
            public void FeedOrig() { }  // receives FishTank.OnShouldFeedAutonomously
        }

        // EaCachesCheck(sw, "result"): one line per switch, also written to the log (queue logRequire reads ts3native.log):
        // "<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n, ...". "run": the same without the log line.
        public static string EaCachesCheck(string sw, string what)
        {
            int[] c = PatchCounters();
            string line;
            if (sw == "agingscan")
                line = "would " + kEacWould + "=" + c[kEacWould] + ", fixed " + kEac + "=" + c[kEac] + ", errors " + (kEac + 4) + "=" + c[kEac + 4]
                    + ", ea scan (lock held) " + (kEac + 1) + "=" + c[kEac + 1] + ", verify " + (kEac + 2) + "=" + c[kEac + 2] + ", stale " + (kEac + 3) + "=" + c[kEac + 3];
            else if (sw == "startdup")
                line = "would " + (kEacWould + 1) + "=" + c[kEacWould + 1] + ", fixed " + (kEac + 5) + ".." + (kEac + 6) + "=" + (c[kEac + 5] + c[kEac + 6])
                    + ", errors " + (kEac + 8) + "=" + c[kEac + 8] + ", alarms removed " + (kEac + 5) + "=" + c[kEac + 5] + ", broadcasters disposed " + (kEac + 6) + "=" + c[kEac + 6]
                    + ", field repointed " + (kEac + 7) + "=" + c[kEac + 7];
            else if (sw == "activeactornull")
                line = "would " + (kEacWould + 2) + "=" + c[kEacWould + 2] + ", fixed " + (kEac + 10) + ".." + (kEac + 15) + "=" + (c[kEac + 10] + c[kEac + 11] + c[kEac + 12] + c[kEac + 13] + c[kEac + 15])
                    + ", errors " + (kEac + 14) + "=" + c[kEac + 14] + ", zombie " + (kEac + 10) + "=" + c[kEac + 10] + ", death " + (kEac + 11) + "=" + c[kEac + 11]
                    + ", fish " + (kEac + 12) + "=" + c[kEac + 12] + ", call " + (kEac + 13) + "=" + c[kEac + 13] + ", riders " + (kEac + 15) + "=" + c[kEac + 15];
            else return "EaCachesCheck <agingscan|startdup|activeactornull> <run|result>";
            line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): " + line;
            if (what == "result") DiagLine(line);
            else if (what != "run") return "EaCachesCheck <agingscan|startdup|activeactornull> <run|result>";
            return line;
        }
    }
}
