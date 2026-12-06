using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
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
        static long CbBornSince(long tph) { return sCbBornT0 >= 0 ? sCbBornT0 : 3 * tph; }

        static string CxAllowed(Delegate cb)
        {
            if (cb == null || cb.Method == null) return null;
            for (Type t = cb.Method.DeclaringType; t != null && t != typeof(object); t = t.BaseType)
            {
                string k = t.Name + "." + cb.Method.Name;
                if (Array.IndexOf(kCxAllow, k) >= 0) return k;
                if (Instantiator.kCloudedSpawnerCatchUp && Array.IndexOf(kCxAllowSpawner, k) >= 0) return k;
            }
            return null;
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

        // page-in entry (CbFinish). Re-cloud (§54.3) calls the same with the page-out clock as t0.
        // false = the catch-up itself threw (logged as FAIL; CbFinish fails the lot's check)
        static bool CxCatchUp(Lot lot, ulong id) { return lot == null || !CxOn() || !CxCatchUp(lot, id, CbBornSince(SimClock.ConvertToTicks(1f, TimeUnit.Hours))).StartsWith("FAIL "); }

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

        internal static string CxCatchUp(Lot lot, ulong id, long t0)
        {
            string r;
            try { r = CxRun(lot, t0); } catch (Exception x) { r = "FAIL " + x.GetType().Name + ": " + x.Message; }
            CbDiag("clouded-catchup: lot=0x" + id.ToString("X16") + " " + r);
            return r;
        }

        static string CxRun(Lot lot, long t0)
        {
            long tph = SimClock.ConvertToTicks(1f, TimeUnit.Hours), now = SimClock.CurrentTicks;
            double dt = (double)(now - t0) / tph;
            string head = "dt=" + dt.ToString("F1") + "h";
            if (dt <= 0) return "mechanisms=none " + head;
            if (Household.ActiveHousehold == null) return "mechanisms=none " + head + " unknown-scope";
            if (lot.Household != null && lot.Household == Household.ActiveHousehold) return "mechanisms=none " + head + " household";
            AlarmManager mgr = lot.AlarmManager;
            if (mgr == null) return "mechanisms=none " + head + " no-alarm-manager";
            if (!CxReflect()) return "mechanisms=none " + head + " reflect-failed";
            Dictionary<object, AlarmTimerCallback> cbs = new Dictionary<object, AlarmTimerCallback>();
            Dictionary<string, int> fired = new Dictionary<string, int>();
            Dictionary<GameObject, bool> plantAlarms = new Dictionary<GameObject, bool>();
            int threw = 0;
            CloudedCore.CatchUpSnapshot snap = delegate
            {
                List<CloudedCore.CatchUpAlarm> l = new List<CloudedCore.CatchUpAlarm>();
                IDictionary timers = sCxTimers.GetValue(mgr) as IDictionary;
                if (timers == null) return l;
                cbs.Clear();
                long nowT = SimClock.CurrentTicks;
                foreach (DictionaryEntry e in timers)
                {
                    IList ts = e.Value as IList;
                    if (ts == null || ts.Count == 0) continue;
                    object t = ts[0];
                    if ((bool)sCxCleared.GetValue(t, null)) continue;
                    GameObject owner = sCxOwner.GetValue(t) as GameObject;
                    if (owner == null || owner is Sim) continue;   // object alarms only; never a Sim's
                    if (owner.Proxy == null) continue;   // Simulate drops a destroyed object's alarm without calling it
                    Delegate cb = sCxCb.GetValue(t) as Delegate;
                    string name = CxAllowed(cb);
                    if (name == "Plant.EvaluatePlantGrowth") plantAlarms[owner] = true;
                    bool once = name == null && ApOnce(cb, owner, lot);   // docs/376 GC-9: a parked lot-local alarm fires once
                    if (once) name = "once:" + ApKey(cb);
                    bool rep = (bool)sCxRepeating.GetValue(t, null);
                    long ticks = ((DateAndTime)sCxTicks.GetValue(t)).Ticks;
                    double period = rep ? (double)SimClock.ConvertToTicks((float)sCxRepLen.GetValue(t), (TimeUnit)sCxUnit.GetValue(t, null)) / tph : 0;
                    CloudedCore.CatchUpAlarm a = new CloudedCore.CatchUpAlarm();
                    a.Key = e.Key; a.Name = name; a.PeriodH = period; a.LeftH = Math.Max(0, (double)(ticks - nowT) / tph);
                    a.Allowed = name != null && ((byte)sCxData.GetValue(t) & 0x40) == 0;   // not YieldRequired: a yielding alarm needs its own task, not replayed. EA's getter body, read from mData: get_YieldRequired is swapped (GameSpeed78 AzTimerHook) and Invoke on a swapped method throws TargetException (c1205c8)
                    a.Once = once;
                    if (a.Allowed) cbs[e.Key] = (AlarmTimerCallback)cb;
                    l.Add(a);
                }
                return l;
            };
            CloudedCore.CatchUpFire fire = delegate(CloudedCore.CatchUpAlarm a)
            {
                AlarmTimerCallback cb;
                if (!cbs.TryGetValue(a.Key, out cb)) return;
                if (a.PeriodH <= 0) mgr.RemoveAlarm((AlarmHandle)a.Key);   // Simulate removes a one-shot before its callback
                int n; fired.TryGetValue(a.Name, out n); fired[a.Name] = n + 1;
                try { cb(); }
                catch (Exception)
                {
                    threw++;
                    if (a.PeriodH > 0) mgr.RemoveAlarm((AlarmHandle)a.Key);   // as Simulate does with a repeating alarm that threw
                }
            };
            Dictionary<object, double> shifts = new Dictionary<object, double>();
            bool capped;
            int fires = CloudedCore.CatchUpRun(snap, fire, dt, kCxCapFires, shifts, out capped);
            foreach (KeyValuePair<object, double> s in shifts) mgr.UpdateAlarmTime((AlarmHandle)s.Key, (float)s.Value, TimeUnit.Hours);
            int plants = 0, noAlarm = 0;
            foreach (Plant p in lot.GetObjects<Plant>()) { plants++; if (!plantAlarms.ContainsKey(p)) noAlarm++; }
            List<string> mech = new List<string>();
            foreach (KeyValuePair<string, int> f in fired) mech.Add(f.Key + ":" + f.Value);
            mech.Sort(StringComparer.Ordinal);
            return "mechanisms=" + (mech.Count > 0 ? string.Join(",", mech.ToArray()) : "none") + " " + head + " fires=" + fires + " moved=" + shifts.Count
                + " plants=" + plants + " plants-without-alarm=" + noAlarm + (capped ? " capped" : "") + (threw > 0 ? " threw=" + threw : "");
        }

        // harness (queue clouded-catchup-1205): pick a born-candidate lot with plants in the mark game, log its state there (vanilla
        // control: the lot loaded since the new game) and after its page-in in the born game; the two state lines are compared.
        static string CxCheck(string op)
        {
            if (op == "catchuppick")
            {
                List<ulong> ids = new List<ulong>(sCbMarkClasses.Keys);
                ids.Sort();
                sCxPick = 0;
                foreach (ulong id in ids)
                {
                    Lot l = LotManager.GetLot(id);
                    // an untagged venue is must-load at world load (docs/376): its page-in never waits, so the lot is never clouded in game 2
                    if (l != null && l.Household == null && !(l.LotType != LotType.Residential && l.CommercialLotSubType == CommercialLotSubType.kCommercialUndefined)
                        && l.GetObjects<Plant>().Length > 0) { sCxPick = id; break; }
                }
                string r = "clouded-catchup: pick lot=" + (sCxPick == 0 ? "none" : "0x" + sCxPick.ToString("X16")) + " marked=" + ids.Count;
                DiagLine(r);
                return r;
            }
            if (op == "catchuppage")
            {
                Lot l = sCxPick != 0 ? LotManager.GetLot(sCxPick) : null;
                bool born = l != null && CbIndex(sCxPick) >= 0;
                if (born) CbFirst(l, "catchup");
                string r = "clouded-catchup: page lot=0x" + sCxPick.ToString("X16") + " born=" + born + " left " + CbCount();
                DiagLine(r);
                return r;
            }
            if (op == "catchupstate")
            {
                Lot l = sCxPick != 0 ? LotManager.GetLot(sCxPick) : null;
                string r = "clouded-catchup: state lot=0x" + sCxPick.ToString("X16") + " " + (l == null ? "no-lot" : CxState(l))
                    + " born=" + (sCxPick != 0 && CbIndex(sCxPick) >= 0) + " day=" + SimClock.ElapsedTime(TimeUnit.Days).ToString("F2") + " on=" + CxOn();
                DiagLine(r);
                return r;
            }
            return "clouded-catchup: unknown op " + op;
        }

        static string CxState(Lot lot)
        {
            int[] stages = new int[8];
            int plants = 0, dead = 0, weeds = 0, fruit = 0;
            foreach (Plant p in lot.GetObjects<Plant>())
            {
                plants++;
                int s = (int)p.GrowthState;
                if (s >= 0 && s < stages.Length) stages[s]++;
                if (!p.Alive) dead++;
                if (p.HasWeeds) weeds++;
                HarvestPlant h = p as HarvestPlant;
                if (h != null) foreach (Slot sl in h.GetContainmentSlots()) if (h.GetContainedObject(sl) != null) fruit++;
            }
            List<string> st = new List<string>();
            for (int i = 0; i < stages.Length; i++) if (stages[i] > 0) st.Add((PlantGrowthState)i + ":" + stages[i]);
            int food = 0, spoiled = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                Sims3.Gameplay.Objects.CookingObjects.PreparedFood f = g as Sims3.Gameplay.Objects.CookingObjects.PreparedFood;
                if (f == null) continue;
                food++;
                if (f.IsSpoiled) spoiled++;
            }
            return "plants=" + plants + " stages=" + (st.Count > 0 ? string.Join(",", st.ToArray()) : "none") + " dead=" + dead + " weeds=" + weeds + " fruit=" + fruit
                + " food=" + food + " spoiled=" + spoiled;
        }
    }
}
