using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // servicewarm (docs/910 §7, default off). [verified decompiled; cost inferred from docs/890's driver builds, to measure]
    // EA's service pools (maid, repairman, pizza, police, ...) fill during play: the Services task walks AllServices one per
    // wake-up and Service.Simulate > CheckIfSimShouldBeAddedToPool builds one new service NPC when the pool is below its
    // tuning (kMaxNumNPCsInPool, Services.AllowAddNPC): CreateSimDescription, virtual home, traits, the uniform overlay. That
    // is the same kind of build as a taxi driver (~0.5 s in one sim frame, docs/890), and a new game from a world file runs
    // one per service in its first minutes. Pools are saved, so a save load mostly has nothing to add.
    // With the switch on, at World.OnWorldLoadFinished (under the loading screen) every service pool is topped up with EA's
    // own CheckIfSimShouldBeAddedToPool, called until the pool stops growing or reaches its tuning, at most
    // kServiceWarmMax builds per load. EA's gates are kept: the method itself tests Services.AllowAddNPC, and like the
    // Services task nothing runs when autonomy is off for all Sims. FakeMetaAutonomy (venue townies, a lot-dependent pool) and
    // the Grim Reaper keep EA's in-play path. The NPCs are the ones EA would build a few minutes later (random as EA's, not in
    // the world); household Sims are never touched.
    // In-play cost (both arms): a swap of Service.CheckIfSimShouldBeAddedToPool times every call that added an NPC.
    // Counters: [5900] loads acted, [5901] NPCs added at load, [5902] load us, [5903] errors, [5904] services topped up,
    // [5905] largest single add at load (us); in play: [5906] NPCs added, [5907] their us, [5908] largest (us); [5909] pools
    // found short at load.
    public static partial class Fixes
    {
        static readonly int kSwServiceWarm = SwSlot("servicewarm");
        static bool sSwmWarming;

        static void ApplyServiceWarm()
        {
            Patch(typeof(Service), "CheckIfSimShouldBeAddedToPool", Type.EmptyTypes, typeof(ServiceWarmHook), "AddHook", "AddOrig");
            World.OnWorldLoadFinishedEventHandler += delegate { try { if (SwOn(kSwServiceWarm)) SwmTopUp(); } catch (Exception) { PatchCounters()[5903]++; } };
        }

        public class ServiceWarmHook
        {
            public void AddHook()
            {
                Service s = (Service)(object)this;
                if (sSwmWarming) { AddOrig(); return; }
                bool churn = SwOn(kSwServiceChurnLog);
                string gone = churn ? SchGone(s) : null;
                int before = s.PoolStrength;
                uint t0 = TwNow();
                AddOrig();
                if (s.PoolStrength > before && !SwmIsMeta(s))  // FakeMetaAutonomy only borrows an existing NPC (0 ms), not a build
                {
                    int us = (int)unchecked(TwNow() - t0);
                    int[] c = PatchCounters();
                    c[5906]++;
                    c[5907] += us;
                    if (us > c[5908]) c[5908] = us;
                    if (churn && sSchLines++ < 200)
                        DiagLine("servicechurn: " + s.ServiceType + " added an NPC in " + (us / 1000) + " ms, pool " + s.PoolStrength + (gone != null ? "; gone since its last check: " + gone : "; nothing gone (first check or pool was short)"));
                }
                else if (churn && gone != null && sSchLines++ < 200)
                    DiagLine("servicechurn: " + s.ServiceType + " left its pool, no build: " + gone);
                if (churn) SchSnap(s);
            }
            public void AddOrig() { } // receives Service.CheckIfSimShouldBeAddedToPool's original header
        }

        // servicechurnlog (diagnostic, docs/910 §8): which pool NPCs left each service between two of its checks and why, in
        // EA's own removal terms (Service.ShouldSimBeRemovedFromService: days before aging <= 1, age not appropriate, not in the
        // service NPC household, dead), plus disposed and "still fine" (another path: EndService, FireSim, a mod). Counters
        // [5910] pool NPCs gone, [5911] disposed, [5912] not in the service NPC household, [5913] dead, [5914] age rule
        // (birthday within a day or wrong age), [5915] none of EA's reasons, [5916] errors.
        static readonly int kSwServiceChurnLog = SwSlot("servicechurnlog");
        static readonly Dictionary<Service, List<SimDescription>> sSchPools = new Dictionary<Service, List<SimDescription>>();
        static int sSchLines;

        static void SchSnap(Service s)
        {
            try
            {
                List<SimDescription> l;
                if (!sSchPools.TryGetValue(s, out l)) sSchPools[s] = l = new List<SimDescription>();
                l.Clear();
                foreach (SimDescription d in s.Pool) l.Add(d);
            }
            catch (Exception) { PatchCounters()[5916]++; }
        }

        static string SchGone(Service s)
        {
            List<SimDescription> last;
            if (!sSchPools.TryGetValue(s, out last) || last.Count == 0) return null;
            int[] c = PatchCounters();
            System.Text.StringBuilder sb = null;
            try
            {
                Dictionary<SimDescription, bool> now = new Dictionary<SimDescription, bool>();
                foreach (SimDescription d in s.Pool) if (d != null) now[d] = true;
                foreach (SimDescription d in last)
                {
                    if (d == null || now.ContainsKey(d)) continue;
                    c[5910]++;
                    string why = SchWhy(s, d, c);
                    if (sb == null) sb = new System.Text.StringBuilder(); else sb.Append(", ");
                    sb.Append(why);
                }
            }
            catch (Exception) { c[5916]++; }
            return sb == null ? null : sb.ToString();
        }

        static string SchWhy(Service s, SimDescription d, int[] c)
        {
            if (!d.IsValidDescription) { c[5911]++; return "disposed"; }
            string who = d.FullName + " (" + d.Age + ")";
            if (d.Household == null || !d.Household.IsServiceNpcHousehold)
            {
                c[5912]++;
                return who + " household " + (d.Household == null ? "none" : d.Household.Name + (d.Household.IsActive ? " active" : "") + (d.Household.LotHome != null ? " home lot" : ""));
            }
            if (d.DeathStyle != SimDescription.DeathType.None) { c[5913]++; return who + " dead " + d.DeathStyle; }
            if (SwmIsMeta(s)) { c[5915]++; return who + " handed back (FakeMetaAutonomy's rule: assigned by its own service " + (d.CreatedByService != null ? d.CreatedByService.ServiceType.ToString() : "none") + ")"; }
            float days = AgingManager.NumDaysBeforeAging(d);
            bool ageOk = (d.AgeAfterInstantiation & ServiceNPCSpecifications.GetAppropriateAges(s.ServiceType.ToString())) != 0;
            if (days <= 1f || !ageOk) { c[5914]++; return who + " age rule: " + days.ToString("0.0") + " days to birthday, age ok " + ageOk + ", aging " + d.AgingEnabled; }
            c[5915]++;
            return who + " other (service " + (d.Service != null ? d.Service.ServiceType.ToString() : "none") + ", Sim " + (d.CreatedSim != null ? "in world" : "none") + ", in a service pool " + Services.IsSimDescriptionInAnyServicePool(d) + ")";
        }

        // CheckIfSimShouldBeAddedToPool is swapped by AddHook, and MethodInfo.Invoke on a swapped method throws TargetException
        // ("Unable to invoke an invalid target", docs/533; s1524 hit it). So the load fill runs EA's body itself: AllowAddNPC,
        // pool below GetMaxNumNPCsInPool, CreateNewNPCForPool(null) (protected virtual, not swapped, dispatched virtually),
        // AddSimToPool.
        static readonly MethodInfo sSwmAdd = typeof(Service).GetMethod("CreateNewNPCForPool", kInstAll, null, new Type[] { typeof(Lot) }, null);
        static readonly MethodInfo sSwmMax = typeof(Service).GetMethod("GetMaxNumNPCsInPool", kInstAll, null, Type.EmptyTypes, null);

        // FakeMetaAutonomy is internal to the game assembly: matched by name
        static int sSwmErrLines;
        static void SwmError(int[] c, Service s, Exception e)
        {
            c[5903]++;
            Exception inner = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
            if (sSwmErrLines++ < 3) DiagLine("servicewarm: " + (s != null ? s.GetType().Name : "?") + " failed at load: " + inner.GetType().Name + ": " + inner.Message);
        }

        static bool SwmIsMeta(Service s) { return s.GetType().Name == "FakeMetaAutonomy"; }
        static bool SwmSkip(Service s) { return s == null || s is GrimReaper || SwmIsMeta(s); }

        static void SwmTopUp()
        {
            if (sSwmAdd == null || sSwmMax == null) { PatchCounters()[5903]++; DiagLine("servicewarm: Service pool methods not found (add " + (sSwmAdd != null) + ", max " + (sSwmMax != null) + ")"); return; }
            if (AutonomyRestrictions.GetLevel() == AutonomyLevel.OffForAllSims) return;
            int[] c = PatchCounters();
            int budget = Math.Min(Math.Max(Instantiator.kServiceWarmMax, 0), 64);
            List<Service> all = new List<Service>(Services.AllServices);
            uint t0 = TwNow();
            int added = 0, touched = 0;
            sSwmWarming = true;
            try
            {
                foreach (Service s in all)
                {
                    if (SwmSkip(s)) continue;
                    int want;
                    try { want = SmoothCore.ServiceWant(s.PoolStrength, (int)sSwmMax.Invoke(s, null), budget - added); }
                    catch (Exception e) { SwmError(c, s, e); continue; }  // one service's tuning must not stop the others
                    if (want > 0) c[5909]++;
                    bool any = false;
                    for (int i = 0; i < want; i++)
                    {
                        int before = s.PoolStrength;
                        uint a0 = TwNow();
                        if (!Services.AllowAddNPC) break;  // EA's gate in CheckIfSimShouldBeAddedToPool
                        SimDescription made;
                        try { made = sSwmAdd.Invoke(s, new object[] { null }) as SimDescription; }
                        catch (Exception e) { SwmError(c, s, e); break; }
                        if (made == null) break;  // nothing was built
                        s.AddSimToPool(made);
                        if (s.PoolStrength <= before) break;
                        int us = (int)unchecked(TwNow() - a0);
                        if (us > c[5905]) c[5905] = us;
                        added++;
                        any = true;
                    }
                    if (any) touched++;
                    if (added >= budget) break;
                }
            }
            finally { sSwmWarming = false; }
            if (added == 0) { DiagLine("servicewarm: nothing added at world load (" + c[5909] + " pools short, errors " + c[5903] + ")"); return; }
            uint total = unchecked(TwNow() - t0);
            c[5900]++;
            c[5901] += added;
            c[5902] += (int)total;
            c[5904] += touched;
            DiagLine("servicewarm: " + added + " service NPCs added to " + touched + " pools in " + (total / 1000) + " ms at world load");
        }
    }
}
