using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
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
                int before = s.PoolStrength;
                uint t0 = TwNow();
                AddOrig();
                if (s.PoolStrength > before)
                {
                    int us = (int)unchecked(TwNow() - t0);
                    int[] c = PatchCounters();
                    c[5906]++;
                    c[5907] += us;
                    if (us > c[5908]) c[5908] = us;
                }
            }
            public void AddOrig() { } // receives Service.CheckIfSimShouldBeAddedToPool's original header
        }

        static readonly MethodInfo sSwmAdd = typeof(Service).GetMethod("CheckIfSimShouldBeAddedToPool", kInstAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sSwmMax = typeof(Service).GetMethod("GetMaxNumNPCsInPool", kInstAll, null, Type.EmptyTypes, null);

        // FakeMetaAutonomy is internal to the game assembly: matched by name
        static int sSwmErrLines;
        static void SwmError(int[] c, Service s, Exception e)
        {
            c[5903]++;
            Exception inner = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
            if (sSwmErrLines++ < 3) DiagLine("servicewarm: " + (s != null ? s.GetType().Name : "?") + " failed at load: " + inner.GetType().Name + ": " + inner.Message);
        }

        static bool SwmSkip(Service s) { return s == null || s is GrimReaper || s.GetType().Name == "FakeMetaAutonomy"; }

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
                        try { sSwmAdd.Invoke(s, null); }
                        catch (Exception e) { SwmError(c, s, e); break; }
                        if (s.PoolStrength <= before) break;  // EA's gate said no (AllowAddNPC) or nothing was built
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
