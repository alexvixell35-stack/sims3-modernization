using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §54 (gap G9): a born lot's objects missed every alarm they set for themselves while the lot was out. At page-in
    // (CbFinish, after the census check and the day replay) the lot's own AlarmManager is replayed in virtual time: 0 = the moment
    // the lot was born, dt = now. Every allowed alarm of an object on the lot fires in time order through EA's own callback, the
    // way AlarmManager.Simulate would have fired it on a loaded lot (one-shot: removed first; alarms a callback adds count from the
    // virtual moment of that fire, so a plant's fruit timeout and fade-end run where vanilla runs them). Afterwards each surviving
    // allowed alarm is moved to vanilla's next fire. Pure scheduler: CloudedCore.CatchUpRun (self-test tools/selftest/cloudedcensus).
    //   Switch kCloudedCatchUp (shortcut "cloudedcatchup"), default off; needs cloudedborn.
    //   Allowed = object-only callbacks read in the script decompile (§54 table): plant growth (AutoGrow on every non-household lot,
    //   global RNG), fruit timeout and its fade end, prepared-food spoil steps, trash pile / shred / pumpkin / melted heap / wildflower
    //   ageing, honey and nectar production. Anything else keeps the alarm EA set at the page-in (counts from now, as before).
    //   Global RNG: the draws are EA's own and from EA's distribution, not vanilla's sequence (§54: no per-object stream exists).
    // Household / selected / unknown: household lots never cloud; the active household's lot and an unknown scope (no active
    // household) are skipped and logged. Alarm owners that are Sims are never fired (their alarms live on the global manager anyway).
    public static partial class Fixes
    {
        const int kCxCapFires = 2000;   // per lot; a capped lot keeps EA's page-in alarms for the rest (logged)

        // EA declaring type (or a base) + callback method name
        static readonly string[] kCxAllow = {
            "Plant.EvaluatePlantGrowth", "HarvestPlant.DeleteHarvestables", "HarvestPlant.DeleteHarvestablesEnd",
            "PreparedFood.ForceSpoil", "PreparedFood.FoodSpoilageAlarmHandler",
            "TrashPile.AlarmCallbackFreshToOld", "TrashPile.AlarmCallbackOldToAncient", "HarvestableShreds.AlarmCallbackDecay",
            "CarvedPumpkin.OnPumpkinRotted", "CarvedPumpkin.OnSelfExtinguish", "MeltedHeap.Melt",
            "Wildflower.OnBaseLifespanEnded", "Wildflower.OnLifespanEnded",
            "BeekeepingBox.ProduceHoney", "NectarRack.GenerateDailyBottles" };

        static FieldInfo sCxTimers, sCxTicks, sCxCb, sCxRepLen, sCxOwner, sCxData;
        static PropertyInfo sCxRepeating, sCxUnit, sCxCleared;
        static ulong sCxPick;   // harness: the lot the catch-up check compares (catchuppick)

        // docs/370 §63 kCloudedSpawnerCatchUp (random-equal, own sub-switch): spawner spawn / prune alarms. Spawn picks and
        // positions are EA's own global draws, so the spawned set is from EA's distribution, not vanilla's sequence.
        static readonly string[] kCxAllowSpawner = { "ObjectSpawner.TriggerSpawn", "ObjectSpawner.DeleteOldestUntakenObject" };
        static bool CxOn() { return Instantiator.kCloudedCatchUp && ShortcutOn("cloudedcatchup") && ShortcutOn("cloudedborn"); }

        // the clock the lot was born at: this session's mark or new-game load; a save's list: since its day 0, after 3:00 [inferred]
        static long CbBornSince(long tph) { return CloudedCore.CatchUpT0(-1, sCbBornT0, tph); }

        static string CxAllowed(Delegate cb)
        {
            if (cb == null || cb.Method == null) return null;
            for (Type t = cb.Method.DeclaringType; t != null && t != typeof(object); t = t.BaseType)
            {
                string k = t.Name + "." + cb.Method.Name;
                if (Array.IndexOf(kCxAllow, k) >= 0) return k;
                if (Instantiator.kCloudedSpawnerCatchUp && Array.IndexOf(kCxAllowSpawner, k) >= 0) return k;
                if (CxItemOn(CloudedCore.CatchUpItem(k))) return k;   // docs/370 §54.6: full replay per item switch
            }
            return null;
        }

        // docs/370 §54.6: one FEATURE switch per catch-up item (CloudedCore.kCatchUpItems); off = GC-9 once-fire
        static bool CxItemOn(string item)
        {
            switch (item)
            {
                case "fishingspot": return Instantiator.kCloudedCatchUpFishingSpots;
                case "fishtankdirt": return Instantiator.kCloudedCatchUpFishTankDirt;
                case "coopeggs": return Instantiator.kCloudedCatchUpCoopEggs;   // docs/403 §1b
                default: return GcFamilyOn(CloudedCore.GenericFamily(item));   // docs/403 §4.8 G1-G3: one switch per family
            }
        }

        static bool CxReflect()
        {
            if (sCxTimers != null) return sCxCleared != null && sCxData != null;
            sCxTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
            Type tt = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
            if (sCxTimers == null || tt == null) return false;
            sCxTicks = tt.GetField("AlarmDateAndTime"); sCxCb = tt.GetField("CallBack"); sCxRepLen = tt.GetField("RepeatLength"); sCxOwner = tt.GetField("ObjectRef");
            sCxRepeating = tt.GetProperty("Repeating"); sCxUnit = tt.GetProperty("UnitOfTime");
            if (sCxTicks == null || sCxCb == null || sCxRepLen == null || sCxOwner == null || sCxRepeating == null || sCxUnit == null) return false;
            sCxCleared = tt.GetProperty("Cleared");
            sCxData = tt.GetField("mData", kInstAll);
            return sCxCleared != null && sCxData != null;
        }

        // page-in entry (CbFinish). Re-cloud (§54.3) calls the same with the page-out clock as t0 (CxRecloud).
        // late = the catch-up threw (logged as FAIL; CbFinish fails the lot's check), called once: now, or when a later slice fails
        // (§54.10: the run went on over frames). then = the page-in steps that must see the finished catch-up (§54.10 ordering:
        // CtsReplay + SwPageIn here, CbSeasonRecloud on a re-cloud), run once after late when the run ends: now, in a later slice,
        // at a drain (save / travel / re-cloud page-out) or at a household / unknown-scope cancel; never for a lot gone.
        // docs/418 §4.1: a save-load deferred lot replays from its save clock (CslT0Take), a born lot from CbBornSince
        static void CxCatchUp(Lot lot, ulong id, CxFail late, CxThen then) { long cslT0 = CslT0Take(id); CxAfter(lot == null || !CxOn() ? "off" : CxCatchUp(lot, id, CloudedCore.CatchUpT0(cslT0, sCbBornT0, SimClock.ConvertToTicks(1f, TimeUnit.Hours)), null, late, then), lot, id, late, then); }
        static void CxAfter(string r, Lot lot, ulong id, CxFail late, CxThen then)
        {
            if (r == "pending") return;   // the run owns late and then now (CxDone / CxPump cancel)
            if (r.StartsWith("FAIL ") && late != null) late();
            CxThenRun(then, lot, id);
        }
        // take-once: a job's then is cleared before it runs, so a drain after a pump (or a second drain) never applies it twice
        static void CxThenRun(CxJob j) { CxThen t = j.Then; j.Then = null; CxThenRun(t, j.Lot, j.Id); }
        static void CxThenRun(CxThen then, Lot lot, ulong id)
        {
            if (then == null || lot == null || lot.HasBeenDestroyed) return;
            try { then(); } catch (Exception x) { DiagLine("clouded-catchup: after lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name + ": " + x.Message); }
        }

        // a page-in whose catch-up threw fails its check after the fact (the census ran first, §54 order): counted as differs once,
        // no reload verdict "equal", no re-cloud D3 baseline; the differs line is what every clouded queue forbids
        static void CbCatchUpFailed(ulong id, bool ok, bool refill)
        {
            if (ok) PatchCounters()[6010]++;
            if (sCbReloadIn.ContainsKey(id)) sCbReloadIn[id] = false;
            if (sCbPageIn.ContainsKey(id)) sCbPageIn[id] = false;
            if (ok && !refill) sRcBorn.Remove(id);
            CbDiag("cloudedborn: differs lot=0x" + id.ToString("X16") + " rc=0 catchup-fail (clouded-catchup FAIL line above)");
        }

        internal static string CxCatchUp(Lot lot, ulong id, long t0) { return CxCatchUp(lot, id, t0, null, null, null); }

        // path: null = born (line unchanged); "recloud" = docs/370 §54.3, t0 = the page-out clock (memory only, RcLot.OutT).
        // "pending" = §54.10: the run goes on in later frames (CxPump); its line is logged when it ends
        internal static string CxCatchUp(Lot lot, ulong id, long t0, string path, CxFail late, CxThen then)
        {
            string r;
            CxJob j = null;
            try { r = CxRun(lot, id, t0, path, late, out j); }
            catch (Exception x) { r = "FAIL " + x.GetType().Name + ": " + x.Message; CxUnpark(j); }
            if (r == null) { j.Then = then; sCxJobs.Add(j); PatchCounters()[6477]++; return "pending"; }
            CbDiag("clouded-catchup: lot=0x" + id.ToString("X16") + " " + r + (path != null ? " path=" + path : "") + CxPickTag(id));
            return r;
        }

        // docs/370 §54.3: a re-clouded lot's page-in (RcFinish, after its census and identity diff) replays the same alarms from its
        // page-out moment, not the born clock. Same gates as the born path (CxOn, CxRun's household / unknown-scope exits).
        // late and then as CxCatchUp
        static void CxRecloud(Lot lot, ulong id, long outT, CxFail late, CxThen then) { CxAfter(lot == null || !CxOn() || outT <= 0 ? "off" : CxCatchUp(lot, id, outT, "recloud", late, then), lot, id, late, then); }

        // ---- docs/370 §54.10 catch-up cost: a run over frames (CloudedCore.CatchUpState) and the timer-list cache (CatchUpCache) ----
        // Switch kCloudedCatchUpCost (ON in the clouding fold; kill switch ts3native.ini [Clouded] CatchUpCost=0, asked once through
        // GetOption2 q 17). Off or killed = one unbounded slice and a full timer read per fire (the §54.7 run). On: each slice fires
        // until kCloudedCatchUpFrameUs is used (at least one fire), then the alarms still in the replay that come due within
        // CloudedCore.kParkWithinH are parked (UpdateAlarmTime +kParkH) so the lot's own AlarmManager cannot fire them in between,
        // and CxPump (CbStep, one run a frame) goes on. Saves, travel, re-cloud page-outs and non-live states finish a run at once
        // (CxDrain); a lot gone, the lot now the active household's or no active household cancels it (alarms unparked, no move).
        // Counters 6477-6484 (docs/registry.md fixes-6477): runs deferred, slices, cache hits, cache reads, cache evicts, drains,
        // cancels, cache leaks.
        public delegate void CxFail();
        public delegate void CxThen();
        sealed class CxJob
        {
            public Lot Lot; public ulong Id; public string Path; public CxFail Late; public CxThen Then;
            public AlarmManager Mgr; public long Now0, Tph; public double Dt; public string Head;
            public CloudedCore.CatchUpState St; public CloudedCore.CatchUpCache Cache;
            public CloudedCore.CatchUpSnapshot Snap; public CloudedCore.CatchUpFire Fire;
            public readonly Dictionary<string, int> Fired = new Dictionary<string, int>();
            public readonly Dictionary<GameObject, bool> PlantAlarms = new Dictionary<GameObject, bool>();
            public readonly Dictionary<GameObject, bool> Coops = new Dictionary<GameObject, bool>();   // docs/403 §1b
            public readonly Dictionary<object, int> ProdCalls = new Dictionary<object, int>();   // docs/403 §1b: across slices
            public bool Sj, Cost;
            public int NeverSkip, Threw, SjSkip, SjGrow, SjUpd, ObjsIn, FiresOut, FishFires, Stale, Timers, ParkMax;
            public readonly List<object> Parked = new List<object>();
            public List<object[]> Fo6; public int Fo6Refused;   // docs/385 §9 FO-6 oracle (FarFo6Oracle.cs): rows read before the replay
        }
        static readonly List<CxJob> sCxJobs = new List<CxJob>();
        static int sCxCostKill = -1;   // ts3native [Clouded] CatchUpCost=0 (q 17), asked once a session; an older ts3native answers 0
        static bool CxCostOn()
        {
            if (!Instantiator.kCloudedCatchUpCost) return false;
            if (sCxCostKill < 0) { try { sCxCostKill = HcWould(sYieldProbe, 17) ? 1 : 0; } catch (Exception) { sCxCostKill = 0; } if (sCxCostKill == 1) DiagLine("clouded-catchup: cost killed by ts3native.ini [Clouded] CatchUpCost=0"); }
            return sCxCostKill == 0;
        }
        // a run that must end in this call: no save hook to drain it, a save or travel under way, not live mode (Edit Town, CAS)
        static bool CxSyncNow() { return !sCbSaveHooked || sSaveBarrier || SaveInProgress() || GameStates.IsTravelling || !GameStates.IsLiveState; }

        // null = the run goes on in a later frame (j set); else the line (exits as before, or the end of a one-slice run)
        static string CxRun(Lot lot, ulong id, long t0, string path, CxFail late, out CxJob j)
        {
            j = null;
            long tph = SimClock.ConvertToTicks(1f, TimeUnit.Hours), now = SimClock.CurrentTicks;
            double dt = (double)(now - t0) / tph;
            string head = "dt=" + dt.ToString("F1") + "h";
            GameObject[] objs = lot.GetObjects<GameObject>();
            if (Instantiator.kCloudedGenericCatchUp) GcClassify(lot, id, objs, dt);   // docs/403 §4 G0: one line per page-in, before the scope exits (household = never-hh)
            if (dt <= 0) return "mechanisms=none " + head;
            if (Household.ActiveHousehold == null) { CeExempt(lot); return "mechanisms=none " + head + " unknown-scope"; }
            if (lot.Household != null && lot.Household == Household.ActiveHousehold) { CeExempt(lot); return "mechanisms=none " + head + " household"; }
            AlarmManager mgr = lot.AlarmManager;
            if (mgr == null) return "mechanisms=none " + head + " no-alarm-manager";
            if (!CxReflect()) return "mechanisms=none " + head + " reflect-failed";
            CxDrain(id, "again");   // a lot paged in again while its last run was open (never expected: RcOut drains first)
            CxJob job = new CxJob();
            job.Lot = lot; job.Id = id; job.Path = path; job.Late = late; job.Mgr = mgr; job.Now0 = now; job.Tph = tph; job.Dt = dt; job.Head = head;
            job.Cost = CxCostOn();
            job.Cache = new CloudedCore.CatchUpCache(job.Cost);
            job.ObjsIn = objs.Length;
            Fo6Pre(job, mgr, now);   // docs/385 §9: check-only oracle, debug switch fo6oracle (off); after the scope exits, before the replay
            job.FiresOut = Instantiator.kCloudedCatchUpFireDamp ? CxFireDamp(lot) : 0;   // §54.7: before the replay, so no fire alarm once-fires
            Dictionary<object, AlarmTimerCallback> cbs = new Dictionary<object, AlarmTimerCallback>();
            Dictionary<string, int> fired = job.Fired;
            Dictionary<GameObject, bool> plantAlarms = job.PlantAlarms;
            // docs/370 §54.7: fishing-spot alarms are not replayed; their net state is set once after the first read (CloudedCore.FishNet)
            Dictionary<GameObject, CxFish> fish = new Dictionary<GameObject, CxFish>();
            // docs/370 §54.8: plant growth days read the season of the replayed day (CxSjAction); owners = alarm key -> plant
            bool sj = job.Sj = Instantiator.kCloudedCatchUpSeasonJump && sCxAutoGrow != null && sPfDormant != null && sPrLeafless != null && SeasonsOn();
            Dictionary<object, GameObject> owners = new Dictionary<object, GameObject>();
            Dictionary<GameObject, bool> coops = job.Coops;   // docs/403 §1b: owners of an allowed AddEggs alarm
            Dictionary<object, int> prodCalls = job.ProdCalls;   // docs/403 §1b: producer calls per owner (the storage cap is per coop, not per alarm)
            CloudedCore.CatchUpCache cache = job.Cache;
            List<object> evicted = new List<object>();
            // time left is read from the run's start clock (anchored, §54.10): equal to the old read inside one frame
            CloudedCore.CatchUpSnapshot snap = delegate
            {
                List<CloudedCore.CatchUpAlarm> l = new List<CloudedCore.CatchUpAlarm>();
                IDictionary timers = sCxTimers.GetValue(mgr) as IDictionary;
                if (timers == null) return l;
                cache.BeginPass();
                foreach (DictionaryEntry e in timers)
                {
                    IList ts = e.Value as IList;
                    if (ts == null || ts.Count == 0) continue;
                    object t = ts[0];
                    object hit;
                    if (cache.TryGet(e.Key, t, out hit))   // §54.10: same Timer object = same alarm; only its clock and liveness are read
                    {
                        CloudedCore.CatchUpAlarm c = hit as CloudedCore.CatchUpAlarm;
                        if (c == null || !c.Allowed) continue;   // a Sim's or an ownerless alarm, or one never replayed
                        if ((bool)sCxCleared.GetValue(t, null)) continue;
                        GameObject co = c.Owner as GameObject;
                        if (co == null || co.Proxy == null) continue;
                        c.LeftH = Math.Max(0, (double)(((DateAndTime)sCxTicks.GetValue(t)).Ticks - now) / tph);
                        l.Add(c);
                        continue;
                    }
                    if ((bool)sCxCleared.GetValue(t, null)) continue;
                    GameObject owner = sCxOwner.GetValue(t) as GameObject;
                    if (owner == null || owner is Sim) { cache.Put(e.Key, t, null); continue; }   // object alarms only; never a Sim's
                    if (owner.Proxy == null) continue;   // Simulate drops a destroyed object's alarm without calling it
                    Delegate cb = sCxCb.GetValue(t) as Delegate;
                    string name = CxAllowed(cb);
                    if (name == "Plant.EvaluatePlantGrowth") { plantAlarms[owner] = true; if (sj) owners[e.Key] = owner; }
                    int endSteps = name != null ? CloudedCore.EndSteps(name) : 0;   // docs/403: an end-state item is set once, not replayed
                    bool once = endSteps > 0 || (name == null && ApOnce(cb, owner, lot) && !GcOnceSkip(job, owner));   // docs/376 GC-9: a parked lot-local alarm fires once
                    if (once && endSteps == 0) name = "once:" + ApKey(cb);
                    bool rep = (bool)sCxRepeating.GetValue(t, null);
                    long ticks = ((DateAndTime)sCxTicks.GetValue(t)).Ticks;
                    double period = rep ? (double)SimClock.ConvertToTicks((float)sCxRepLen.GetValue(t), (TimeUnit)sCxUnit.GetValue(t, null)) / tph : 0;
                    CloudedCore.CatchUpAlarm a = new CloudedCore.CatchUpAlarm();
                    a.Key = e.Key; a.Name = name; a.PeriodH = period; a.LeftH = Math.Max(0, (double)(ticks - now) / tph); a.AtOff = CslAtOff(e.Key);
                    a.Allowed = name != null && ((byte)sCxData.GetValue(t) & 0x40) == 0;   // not YieldRequired: a yielding alarm needs its own task, not replayed. EA's getter body, read from mData: get_YieldRequired is swapped (GameSpeed78 AzTimerHook) and Invoke on a swapped method throws TargetException (c1205c8)
                    a.Once = once; a.Steps = endSteps; a.Owner = owner;   // §54.10: the cache hit checks the owner is still live (NegCap 0 = never damped)
                    a.Producer = endSteps > 0 && CloudedCore.IsProducer(name);   // docs/403 §1b: undamped batches (coop eggs)
                    if (a.Producer && a.Allowed && name == kCoopEggsCb) coops[owner] = true;
                    if (once && Instantiator.kCloudedCatchUpStaleOnce) a.SpanH = CloudedCore.OnceSpanH(ApKey(cb));   // docs/404 rank 3: a missed daily alarm fires only inside its active span
                    if (a.Allowed && CloudedCore.CatchUpItem(name) == "fishingspot")
                    {
                        CxFish f;
                        if (!fish.TryGetValue(owner, out f)) fish[owner] = f = new CxFish();
                        f.Set(name, a.LeftH, (AlarmTimerCallback)cb);
                        a.Allowed = false;
                    }
                    if (a.Allowed && !once && Instantiator.kCloudedCatchUpPlausible)
                    {
                        a.WindowH = CloudedCore.CatchUpWindowH(name);
                        a.NegCap = CloudedCore.CatchUpNegCap(name, out a.NegGroup);
                    }
                    if (a.Allowed) cbs[e.Key] = (AlarmTimerCallback)cb;
                    cache.Put(e.Key, t, a);
                    l.Add(a);
                }
                evicted.Clear();
                cache.EndPass(evicted);
                foreach (object k in evicted) { cbs.Remove(k); owners.Remove(k); }
                job.Timers = cache.Live;
                return l;
            };
            CloudedCore.CatchUpFire fire = delegate(CloudedCore.CatchUpAlarm a)
            {
                AlarmTimerCallback cb;
                if (!cbs.TryGetValue(a.Key, out cb)) return;
                if (sj && a.Name == "Plant.EvaluatePlantGrowth")
                {
                    GameObject po; owners.TryGetValue(a.Key, out po);
                    int act = CxSjAction(po as Plant, a.Next, dt, tph, now);
                    int fc; fired.TryGetValue(a.Name, out fc);
                    if (act != CloudedCore.kSjCall) fired[a.Name] = fc + 1;   // the mechanism stays visible in the line
                    if (act == CloudedCore.kSjSkip) { job.SjSkip++; return; }
                    if (act == CloudedCore.kSjGrow)
                    {
                        job.SjGrow++;
                        try { CxSjGrow((Plant)po); } catch (Exception) { job.Threw++; }
                        return;
                    }
                }
                if (a.Producer && a.Owner != null)   // a fed coop (05:00 + 17:00) or a carried twin has two AddEggs alarms: one cap per coop
                {
                    int pc; prodCalls.TryGetValue(a.Owner, out pc);
                    if (pc >= a.Steps) return;
                    prodCalls[a.Owner] = pc + 1;
                }
                if (a.PeriodH <= 0) mgr.RemoveAlarm((AlarmHandle)a.Key);   // Simulate removes a one-shot before its callback
                int n; fired.TryGetValue(a.Name, out n); fired[a.Name] = n + 1;
                GcCount(a.Name);   // docs/403 §4.8: calls per generic family (9330-9332)
                int threw = job.Threw;
                try { cb(); }
                catch (Exception)
                {
                    job.Threw++;
                    if (a.PeriodH > 0) mgr.RemoveAlarm((AlarmHandle)a.Key);   // as Simulate does with a repeating alarm that threw
                }
                if (a.Once && threw == job.Threw && a.Name.StartsWith("once:") && sApFired < 5)
                    CbDiag("clouded-alarmpark: kCloudedAlarmPark fired-once n=" + (++sApFired) + " lot=0x" + id.ToString("X16"));
            };
            job.Snap = snap; job.Fire = fire;
            job.St = new CloudedCore.CatchUpState(dt, kCxCapFires);
            CloudedCore.StaleSkips = 0;
            CloudedCore.CatchUpBegin(job.St, snap);
            CslAtOffDrop(id);   // docs/418 §4.1: the tag counts only at the run's start
            foreach (CxFish f in fish.Values)   // §54.7 net state: the spots are not in the replay, so it is set from the first read
            {
                int bits = CloudedCore.FishNet(f.ActLeft, f.DeactLeft, f.DepLeft, dt);
                int th = job.Threw;
                if ((bits & CloudedCore.kFnDeactivate) != 0) job.FishFires += CxNet(f.Deact, "FishingSpot.DeactivateSpawner", fired, ref th);
                if ((bits & CloudedCore.kFnActivate) != 0) job.FishFires += CxNet(f.Act, "FishingSpot.ActivateSpawner", fired, ref th);
                if ((bits & CloudedCore.kFnDeplete) != 0) job.FishFires += CxNet(f.Dep, "FishingSpotData.DepleteSpot", fired, ref th);
                job.Threw = th;
            }
            j = job;
            return CxSlice(job, true);
        }

        // one slice of a run: null = it goes on (parked), else its line
        static string CxSlice(CxJob j, bool first)
        {
            long cur = SimClock.CurrentTicks;
            double eH = (double)(cur - j.Now0) / j.Tph;
            CxUnpark(j);
            bool sync = !j.Cost || CxSyncNow() || CloudedCore.CatchUpMustDrain(eH);
            long us0 = CbNowUs(), end = us0 + Math.Max(1, Instantiator.kCloudedCatchUpFrameUs);
            CloudedCore.CatchUpMore more = null;
            if (!sync) more = delegate { return CbNowUs() < end; };
            int stale0 = CloudedCore.StaleSkips;
            CloudedCore.StaleSkips = 0;
            bool done;
            try { done = CloudedCore.CatchUpStep(j.St, j.Snap, j.Fire, more, eH); }
            finally { j.Stale += CloudedCore.StaleSkips; CloudedCore.StaleSkips = stale0 + CloudedCore.StaleSkips; }
            if (!first) PatchCounters()[6478]++;
            if (!done) { CxPark(j, eH); return null; }
            return CxEnd(j);
        }

        static void CxPark(CxJob j, double eH)
        {
            foreach (object k in CloudedCore.CatchUpParkKeys(j.St, eH)) { j.Mgr.UpdateAlarmTime((AlarmHandle)k, (float)CloudedCore.kParkH, TimeUnit.Hours); j.Parked.Add(k); }
            if (j.Parked.Count > j.ParkMax) j.ParkMax = j.Parked.Count;
        }
        static void CxUnpark(CxJob j)
        {
            if (j == null || j.Parked.Count == 0) return;
            foreach (object k in j.Parked) { try { j.Mgr.UpdateAlarmTime((AlarmHandle)k, -(float)CloudedCore.kParkH, TimeUnit.Hours); } catch (Exception) { } }   // a removed handle is a no-op in EA
            j.Parked.Clear();
        }

        static string CxEnd(CxJob j)
        {
            Lot lot = j.Lot;
            Dictionary<object, double> shifts = new Dictionary<object, double>();
            CloudedCore.CatchUpShifts(j.St, shifts);
            foreach (KeyValuePair<object, double> s in shifts) j.Mgr.UpdateAlarmTime((AlarmHandle)s.Key, (float)s.Value, TimeUnit.Hours);
            if (j.Sj)   // the seasonal state of today, once, EA's own (UpdateVisuals = UpdateSeasonalState + material): dormant / leafless, fruit of a leafless tree fades as on a loaded lot
                foreach (Plant sp in lot.GetObjects<Plant>()) { try { if (sp != null) { sp.UpdateVisuals(); j.SjUpd++; } } catch (Exception) { j.Threw++; } }
            int plants = 0, noAlarm = 0;
            foreach (Plant p in lot.GetObjects<Plant>()) { plants++; if (!j.PlantAlarms.ContainsKey(p)) noAlarm++; }
            int objsNow = lot.GetObjects<GameObject>().Length;
            List<string> mech = new List<string>();
            foreach (KeyValuePair<string, int> f in j.Fired) mech.Add(f.Key + ":" + f.Value);
            mech.Sort(StringComparer.Ordinal);
            int fires = j.St.Fires + j.FishFires;
            Fo6Post(j);   // docs/385 §9: compares the state after the replay with FO-6's prediction, log only
            return "mechanisms=" + (mech.Count > 0 ? string.Join(",", mech.ToArray()) : "none") + " " + j.Head + " fires=" + fires + " moved=" + shifts.Count
                + " plants=" + plants + " plants-without-alarm=" + noAlarm + " objs=" + j.ObjsIn + "->" + objsNow + " lost=" + Math.Max(0, j.ObjsIn - objsNow)
                + (j.Sj ? " season-skip=" + j.SjSkip + " season-grow=" + j.SjGrow + " season-upd=" + j.SjUpd : "") + (j.FiresOut > 0 ? " fires-out=" + j.FiresOut : "") + (j.NeverSkip > 0 ? " never-skip=" + j.NeverSkip : "") + (j.Stale > 0 ? " stale-skipped=" + j.Stale : "") + (j.St.Capped ? " capped" : "") + (j.Threw > 0 ? " threw=" + j.Threw : "") + CeTail(j.Coops.Count, j.Fired)
                + CxCostTail(j);
        }

        // §54.10 light key logging: slices, the most alarms parked at once, cache reads / hits / evicts, size against the live list
        static string CxCostTail(CxJob j)
        {
            CloudedCore.CatchUpCache c = j.Cache;
            int[] k = PatchCounters();
            k[6479] += c.Hits; k[6480] += c.Reads; k[6481] += c.Evicts;
            if (c.Leak > 0) k[6484]++;
            if (!j.Cost) return " cost=off";
            return " slices=" + j.St.Slices + (j.ParkMax > 0 ? " parked=" + j.ParkMax : "") + " cache=hit:" + c.Hits + ",read:" + c.Reads + ",evict:" + c.Evicts + ",size:" + c.Count + "/" + j.Timers + " cache-leak=" + c.Leak;
        }

        static void CxDone(CxJob j, string r, string why)
        {
            CbDiag("clouded-catchup: lot=0x" + j.Id.ToString("X16") + " " + r + (j.Path != null ? " path=" + j.Path : "") + (why != null ? " ended=" + why : "") + CxPickTag(j.Id));
            if (r.StartsWith("FAIL ") && j.Late != null) { try { j.Late(); } catch (Exception) { } }
            CxThenRun(j);   // §54.10 ordering: the waiting page-in steps, after the failure verdict
        }

        // CbStep, once a frame: the oldest open run gets one slice (cancelled when its lot is gone or is now household / unknown scope)
        static void CxPump()
        {
            if (sCxJobs.Count == 0) return;
            CxJob j = sCxJobs[0];
            string cancel = j.Lot == null || j.Lot.HasBeenDestroyed || LotManager.GetLot(j.Id) != j.Lot ? "lot-gone"
                : Household.ActiveHousehold == null ? "unknown-scope" : j.Lot.Household != null && j.Lot.Household == Household.ActiveHousehold ? "household" : null;
            if (cancel != null)
            {
                sCxJobs.RemoveAt(0);
                CxUnpark(j);
                PatchCounters()[6483]++;
                CbDiag("clouded-catchup: lot=0x" + j.Id.ToString("X16") + " mechanisms=none " + j.Head + " cancelled=" + cancel + " fires=" + j.St.Fires + " slices=" + j.St.Slices + (j.Path != null ? " path=" + j.Path : ""));
                if (cancel != "lot-gone") CxThenRun(j);   // household / unknown scope: the steps still run, as after a sync "none" run
                return;
            }
            string r;
            try { r = CxSlice(j, false); }
            catch (Exception x) { r = "FAIL " + x.GetType().Name + ": " + x.Message; CxUnpark(j); }
            if (r == null) return;
            sCxJobs.RemoveAt(0);
            CxDone(j, r, null);
        }

        // finish one lot's open run now (re-cloud page-out, a second page-in), or every run (save, travel): never a parked alarm saved
        static void CxDrain(ulong id, string why)
        {
            for (int i = 0; i < sCxJobs.Count; i++)
                if (sCxJobs[i].Id == id) { CxJob j = sCxJobs[i]; sCxJobs.RemoveAt(i); CxFinishNow(j, why); return; }
        }
        static void CxDrainAll(string why)
        {
            while (sCxJobs.Count > 0) { CxJob j = sCxJobs[0]; sCxJobs.RemoveAt(0); CxFinishNow(j, why); }
        }
        static void CxFinishNow(CxJob j, string why)
        {
            PatchCounters()[6482]++;
            string r;
            try
            {
                CxUnpark(j);
                if (j.Lot == null || j.Lot.HasBeenDestroyed) r = "mechanisms=none " + j.Head + " cancelled=lot-gone";
                else
                {
                    int stale0 = CloudedCore.StaleSkips; CloudedCore.StaleSkips = 0;
                    try { CloudedCore.CatchUpStep(j.St, j.Snap, j.Fire, null, (double)(SimClock.CurrentTicks - j.Now0) / j.Tph); }
                    finally { j.Stale += CloudedCore.StaleSkips; CloudedCore.StaleSkips = stale0 + CloudedCore.StaleSkips; }
                    r = CxEnd(j);
                }
            }
            catch (Exception x) { r = "FAIL " + x.GetType().Name + ": " + x.Message; CxUnpark(j); }
            CxDone(j, r, why);
        }
        static void CxJobsReset() { sCxJobs.Clear(); }   // world quit: the lots are gone with the world, nothing to unpark

        static readonly MethodInfo sCxAutoGrow = typeof(Plant).GetMethod("AutoGrow", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);

        static bool SeasonsOn()
        {
            try { return Sims3.Gameplay.Seasons.SeasonsManager.Enabled; } catch (Exception) { return false; }
        }

        // docs/370 §54.8: what the replayed growth day tau (virtual hours, dt = now) does for this plant. Shelter as EA's
        // UpdateSeasonalState [verified] plus plantroofshelter's roofed case; frost > 0.5 is EA's dormancy threshold [verified]
        static int CxSjAction(Plant p, double tauH, double dtH, long tph, long now)
        {
            if (p == null) return CloudedCore.kSjCall;
            try
            {
                bool sheltered = World.IsPosInsideGreenhouse(p.Position)
                    || (Sims3.Gameplay.Seasons.SeasonsManager.IsShelteredFromPrecipitation(p) && (!p.IsOutside || ShortcutOn("plantroofshelter")));
                long tick = now - (long)((dtH - tauH) * tph);
                int then = CloudedCore.SeasonAt(sSmSeasonT, sSmSeasonS, sSmSeasonP, sSmLogStart, tick, (int)Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason);
                return CloudedCore.SeasonJumpAction(sheltered, tick >= sSmLogStart, then == CloudedCore.kSeasonWinter,
                    Sims3.Gameplay.Seasons.SeasonsManager.FrostLevel > 0.5f, PlantHelper.IsLotAutoPlantGrow(p.LotCurrent));
            }
            catch (Exception) { return CloudedCore.kSjCall; }
        }

        // a growth day of an auto-grow lot while today is dormant: the seasonal flags of a non-winter day, then EA's AutoGrow
        static void CxSjGrow(Plant p)
        {
            sPfDormant.SetValue(p, false); sPrLeafless.SetValue(p, false);
            sCxAutoGrow.Invoke(p, null);
        }

        // docs/370 §54.7 hazard damping: a fire still burning on an unseen lot at page-in has burnt out by then (EA: 5 min spread,
        // 180 min lifetime). EA's own ExtinguishFire per fire (also drops the spread fires on its burning objects' tiles), then the
        // lot's RemoveAllFires for any left on the record. Objects keep the burn state they already had; nothing new burns.
        static int CxFireDamp(Lot lot)
        {
            int n = 0;
            foreach (Sims3.Gameplay.Objects.Fire f in lot.GetObjects<Sims3.Gameplay.Objects.Fire>())
            {
                if (f == null || f.HasBeenDestroyed) continue;
                try { f.ExtinguishFire(); n++; } catch (Exception) { }
            }
            if (n > 0) CbInvoke0(lot, typeof(Lot).GetMethod("RemoveAllFires", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null));
            return n;
        }

        // docs/370 §54.7: one fishing spot's three daily alarms as the snapshot saw them (left < 0 = absent)
        sealed class CxFish
        {
            public double ActLeft = -1, DeactLeft = -1, DepLeft = -1;
            public AlarmTimerCallback Act, Deact, Dep;
            public void Set(string name, double left, AlarmTimerCallback cb)
            {
                if (name == "FishingSpot.ActivateSpawner") { ActLeft = left; Act = cb; }
                else if (name == "FishingSpot.DeactivateSpawner") { DeactLeft = left; Deact = cb; }
                else if (name == "FishingSpotData.DepleteSpot") { DepLeft = left; Dep = cb; }
            }
        }

        // one net-state call through EA's own callback (counted as a fire of that callback)
        static int CxNet(AlarmTimerCallback cb, string name, Dictionary<string, int> fired, ref int threw)
        {
            if (cb == null) return 0;
            int n; fired.TryGetValue(name, out n); fired[name] = n + 1;
            try { cb(); } catch (Exception) { threw++; }
            return 1;
        }

        // harness (queue clouded-catchup-1205): pick a born-candidate lot with plants in the mark game, log its state there (vanilla
        // control: the lot loaded since the new game) and after its page-in in the born game; the two state lines are compared.
        // docs/370 §220.6: the harness pick's catch-up line ends with " pick=1" (a forbid regex names the picked lot only)
        static string CxPickTag(ulong id) { return sCxPick != 0 && id == sCxPick ? " pick=1" : ""; }

        // docs/370 §220.6: an EA spawner on the lot (InsectSpawner / RockGemMetalSpawner / SeedSpawnerRarity) can roll a Spirit onto
        // it (SpiritMaker.MakeSpiritFromSpawner), and the Spirit's clouded-create pages the lot in before the repro's own page-in
        static bool CxSpiritSpawner(Lot l)
        {
            return l.GetObjects<Sims3.Gameplay.Objects.Spawners.InsectSpawner>().Length > 0 || l.GetObjects<Sims3.Gameplay.Objects.Spawners.RockGemMetalSpawner>().Length > 0
                || l.GetObjects<Sims3.Gameplay.Objects.Gardening.SeedSpawnerRarity>().Length > 0;
        }

        static string CxCheck(string op)
        {
            // catchuppick-nospawner[:item]: the same pick, skipping lots a spawner Spirit can page in early (season-settings r3)
            bool noSpawner = op.StartsWith("catchuppick-nospawner");
            if (noSpawner) op = "catchuppick" + op.Substring("catchuppick-nospawner".Length);
            if (op == "catchuppick" || op.StartsWith("catchuppick:"))
            {
                string item = op.Length > 12 ? op.Substring(12) : null;   // docs/370 §54.6: a lot holding that item's alarm
                List<ulong> ids = new List<ulong>(sCbMarkClasses.Keys);
                ids.Sort();
                sCxPick = 0;
                foreach (ulong id in ids)
                {
                    if (CxPickOk(LotManager.GetLot(id), item, noSpawner)) { sCxPick = id; break; }
                }
                string r = "clouded-catchup: pick lot=" + (sCxPick == 0 ? "none" : "0x" + sCxPick.ToString("X16")) + " marked=" + ids.Count;
                DiagLine(r);
                return r;
            }
            if (op == "catchuppage" || op == "catchuppage-repick")
            {
                // catchuppage-repick (gapb2-rerun4 generic-decay): the weather stone spawn draws any community lot and pages it in before
                // the repro (CbStoneSpawn); a repro that places its own items takes the next still-born lot that passes the same pick test
                string from = "";
                if (op == "catchuppage-repick" && sCxPick != 0 && CbIndex(sCxPick) < 0)
                {
                    List<ulong> ids = new List<ulong>(sCbMarkClasses.Keys);
                    ids.Sort();
                    foreach (ulong id in ids)
                        if (CbIndex(id) >= 0 && CxPickOk(LotManager.GetLot(id), null, false)) { from = " repick-from=0x" + sCxPick.ToString("X16"); sCxPick = id; break; }
                }
                Lot l = sCxPick != 0 ? LotManager.GetLot(sCxPick) : null;
                bool born = l != null && CbIndex(sCxPick) >= 0;
                if (born) CbFirst(l, "catchup");
                string r = "clouded-catchup: page lot=0x" + sCxPick.ToString("X16") + " born=" + born + " left " + CbCount() + from;
                DiagLine(r);
                return r;
            }
            if (op == "catchupstate")
            {
                Lot l = sCxPick != 0 ? LotManager.GetLot(sCxPick) : null;
                string r = "clouded-catchup: state lot=0x" + sCxPick.ToString("X16") + " " + (l == null ? "no-lot" : CxState(l) + " firecount=" + (l.FireManager == null ? 0 : l.FireManager.FireCount))
                    + " born=" + (sCxPick != 0 && CbIndex(sCxPick) >= 0) + " day=" + SimClock.ElapsedTime(TimeUnit.Days).ToString("F2") + " on=" + CxOn();
                DiagLine(r);
                return r;
            }
            if (op == "catchuppick-npc") return CpPickNpc();
            if (op.StartsWith("catchupcontrol:")) return CpControl(op.Substring(15));
            if (op == "catchupcarry") { DiagLine(sAcLast); return sAcLast; }   // docs/clouded-mutations-objtime.md §4
            if (op == "catchupcoop") return CePlace();   // docs/403 §1b
            if (op.StartsWith("catchupalarms:")) return CpAlarms(op.Substring(14));
            if (op.StartsWith("catchupend:")) return CpEnd(op.Substring(11));
            if (op.StartsWith("catchupplace:")) return CpPlace(op.Substring(13));   // docs/403 §4.8 generic families
            return "clouded-catchup: unknown op " + op;
        }

        // test-only, run only when called. firepick starts one fire on a far, loaded, empty community or vacant lot and makes it the
        // catch-up pick.
        static string CxFireCheck(string op)
        {
            List<ulong> ids = new List<ulong>(sCbMarkClasses.Keys);
            ids.Sort();
            sCxPick = 0;
            Vector3 cam = CameraController.GetTarget();
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            foreach (ulong id in ids)
            {
                Lot l = LotManager.GetLot(id);
                if (Household.ActiveHousehold == null || l == null || l.IsWorldLot || l.Household != null || l == LotManager.ActiveLot
                    || (l.LotType != LotType.Residential && l.CommercialLotSubType == CommercialLotSubType.kCommercialUndefined)
                    || sRcLots.ContainsKey(id) || sRcSaved.ContainsKey(id) || CldDist(cam, l) < CldCamNearM() || CxRefused(l)
                    || Array.Exists(sims, s => s != null && !s.HasBeenDestroyed && s.LotCurrent == l)) continue;
                if (Sims3.Gameplay.Controllers.FireManager.AddFire(l.GetCenterPosition(), true) == null) continue;
                sCxPick = id;
                break;
            }
            string r = "clouded-catchup: firepick lot=" + (sCxPick == 0 ? "none" : "0x" + sCxPick.ToString("X16")) + " marked=" + ids.Count;
            DiagLine(r);
            return r;
        }

        // harness: alarms on the lot's own manager whose callback belongs to a catch-up item (switch state ignored)
        static int CxItemAlarms(Lot lot, string item)
        {
            if (lot.AlarmManager == null || !CxReflect()) return 0;
            IDictionary timers = sCxTimers.GetValue(lot.AlarmManager) as IDictionary;
            int n = 0;
            if (timers != null)
                foreach (DictionaryEntry e in timers)
                {
                    IList ts = e.Value as IList;
                    Delegate cb = ts != null && ts.Count > 0 ? sCxCb.GetValue(ts[0]) as Delegate : null;
                    if (cb == null || cb.Method == null) continue;
                    for (Type t = cb.Method.DeclaringType; t != null && t != typeof(object); t = t.BaseType)
                        if (CloudedCore.CatchUpItem(t.Name + "." + cb.Method.Name) == item) { n++; break; }
                }
            return n;
        }

        // an untagged venue is must-load at world load (docs/376): its page-in never waits, so the lot is never clouded in game 2
        static bool CxPickOk(Lot l, string item, bool noSpawner)
        {
            return l != null && l.Household == null && !(l.LotType != LotType.Residential && l.CommercialLotSubType == CommercialLotSubType.kCommercialUndefined)
                && (item == null ? l.GetObjects<Plant>().Length > 0 : CxItemAlarms(l, item) > 0) && !CxRefused(l) && !(noSpawner && CxSpiritSpawner(l));
        }

        // the pick must be a lot the re-cloud accepts (1209f sv-clouded-alarmcarry: a rabbit-hole lot was picked, refused, the job hollow)
        static bool CxRefused(Lot l)
        {
            try { return RcWouldRefuse(l); } catch (Exception) { return true; }
        }
        static string CxState(Lot lot)
        {
            int[] stages = new int[8];
            int plants = 0, dead = 0, weeds = 0, fruit = 0, fruitOff = 0;
            foreach (Plant p in lot.GetObjects<Plant>())
            {
                plants++;
                int s = (int)p.GrowthState;
                if (s >= 0 && s < stages.Length) stages[s]++;
                if (!p.Alive) dead++;
                if (p.HasWeeds) weeds++;
                HarvestPlant h = p as HarvestPlant;
                if (h != null) foreach (Slot sl in h.GetContainmentSlots()) if (h.GetContainedObject(sl) != null) { fruit++; if (!p.Alive || p.GrowthState != PlantGrowthState.Harvest) fruitOff++; }   // §54.7: fruit only on a live Harvest plant
            }
            List<string> st = new List<string>();
            for (int i = 0; i < stages.Length; i++) if (stages[i] > 0) st.Add((PlantGrowthState)i + ":" + stages[i]);
            int food = 0, spoiled = 0, spots = 0, spotsOn = 0, tanks = 0, dirt = 0, fires = lot.GetObjects<Sims3.Gameplay.Objects.Fire>().Length;
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                Sims3.Gameplay.Objects.Fishing.FishingSpot fs = g as Sims3.Gameplay.Objects.Fishing.FishingSpot;   // docs/370 §54.6
                if (fs != null) { spots++; if (fs.HasActiveSpawnedObject) spotsOn++; }
                Sims3.Gameplay.Objects.Decorations.FishTank ft = g as Sims3.Gameplay.Objects.Decorations.FishTank;
                if (ft != null && ft.Cleanable != null) { tanks++; dirt += (int)Math.Round(-ft.Cleanable.DirtyLevel); }   // 0 clean .. 100 filthiest
                Sims3.Gameplay.Objects.CookingObjects.PreparedFood f = g as Sims3.Gameplay.Objects.CookingObjects.PreparedFood;
                if (f == null) continue;
                food++;
                if (f.IsSpoiled) spoiled++;
            }
            int dorm = 0, leafl = 0;
            foreach (Plant sp in lot.GetObjects<Plant>())
            {
                if (sPfDormant != null && (bool)sPfDormant.GetValue(sp)) dorm++;
                if (sPrLeafless != null && (bool)sPrLeafless.GetValue(sp)) leafl++;
            }
            string seas = "none";
            try { if (SeasonsOn()) seas = Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason + "/frost" + Sims3.Gameplay.Seasons.SeasonsManager.FrostLevel.ToString("F2"); } catch (Exception) { }
            return "plants=" + plants + " stages=" + (st.Count > 0 ? string.Join(",", st.ToArray()) : "none") + " dead=" + dead + " weeds=" + weeds + " fruit=" + fruit + " fruit-off-harvest=" + fruitOff + " dormant=" + dorm + " leafless=" + leafl + " season=" + seas + " seasonlog=" + sSmSeasonT.Count
                + " food=" + food + " spoiled=" + spoiled + " spots=" + spotsOn + "/" + spots + " tanks=" + tanks + " dirt=" + dirt + " fires=" + fires + CeState(lot);
        }
    }
}
