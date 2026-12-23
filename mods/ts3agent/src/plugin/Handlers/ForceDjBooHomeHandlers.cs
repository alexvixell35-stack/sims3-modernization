using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // djboohome_force {op: "setup"|"trigger"|"read"}: forced repro of djboohome (ts3fixes DjBooHome.cs, docs/2582). Test set-up
    // only. setup: a townie with no home lot (a lot-less, non-special household; instantiated next to the DJ booth when none is in
    // the world) stands at a DJTurntable. trigger: EA's own leave branch of DJTurntable.BooDJ.Run: the Sim's boo entry is set to
    // now (EA's HasBooTimeExpired then says "not expired"), kChanceBooingSimWillLeave = 1 for this call only, and BooDJ.Run runs
    // on an autonomous BooDJ instance (called directly: its Test needs a playing booth, the Run body does not). read: the go-home
    // interactions in the Sim's queue, the boo entry and the counter deltas since setup.
    public static partial class Handlers
    {
        delegate bool DjbfRunFn();
        static void RegisterForceDjBooHome() { Dispatcher.Register("djboohome_force", ForceDjBooHome); }

        static ulong sDjbfSim;
        static int[] sDjbfBase;
        static bool sDjbfRan;
        static readonly int[] sDjbfSlots = { 14510, 13620, 13621, 13622 };  // would, fixed (virtual home), cancellable, errors

        static int[] DjbfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[sDjbfSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > sDjbfSlots[i] ? c[sDjbfSlots[i]] : 0;
            return r;
        }

        static DJTurntable DjbfBooth()
        {
            foreach (DJTurntable dj in Sims3.Gameplay.Queries.GetObjects<DJTurntable>())
                if (dj != null && dj.InWorld) return dj;
            throw new McpException("djboohome_force: no DJ booth (DJTurntable) in this world; use a save with a club (Baseline-BP-Spring)");
        }

        static bool DjbfHomeless(SimDescription sd)
        {
            Household hh = sd == null ? null : sd.Household;
            return hh != null && hh.LotHome == null && !hh.IsSpecialHousehold && hh != Household.ActiveHousehold
                && sd.IsHuman && sd.TeenOrAbove && !sd.IsGhost && !sd.IsPregnant;
        }

        static Sim DjbfSim()
        {
            if (sDjbfSim == 0) throw new McpException("djboohome_force: run op setup first");
            SimDescription sd = SimDescription.Find(sDjbfSim);
            if (sd == null || sd.CreatedSim == null || sd.CreatedSim.HasBeenDestroyed) throw new McpException("djboohome_force: the set-up Sim left the world");
            return sd.CreatedSim;
        }

        static object ForceDjBooHome(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                DJTurntable dj = DjbfBooth();
                Sim sim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && s.InWorld && !s.HasBeenDestroyed && s.LotHome == null && !s.IsSelectable && !s.IsPerformingAService && DjbfHomeless(s.SimDescription)) { sim = s; break; }
                if (sim == null)
                    foreach (Household hh in Household.sHouseholdList)
                    {
                        if (hh == null || hh.SimDescriptions == null) continue;
                        foreach (SimDescription sd in hh.SimDescriptions)
                            if (DjbfHomeless(sd) && sd.CreatedSim == null) { sim = sd.Instantiate(dj.Position); break; }
                        if (sim != null) break;
                    }
                if (sim == null || sim.LotHome != null) throw new McpException("djboohome_force: no townie without a home lot found (every lot-less household is special or empty)");
                if (sim.InteractionQueue != null) sim.InteractionQueue.CancelAllInteractions();
                sDjbfSim = sim.SimDescription.SimDescriptionId;
                sDjbfBase = DjbfCounters();
                sDjbfRan = false;
                r["sim"] = sim.FullName;
                r["booth"] = dj.ObjectId.Value;
                r["line"] = "djboohome force setup: " + sim.FullName + " (no home lot) at the DJ booth on " + (dj.LotCurrent == null ? "?" : dj.LotCurrent.Name);
                return r;
            }
            if (op == "trigger")
            {
                Sim sim = DjbfSim();
                DJTurntable dj = DjbfBooth();
                ulong id = sim.SimDescription.SimDescriptionId;
                dj.SimBooWaitTime[id] = SimClock.CurrentTime();
                InteractionInstance inst = DJTurntable.BooDJ.Singleton.CreateInstance(dj, sim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                MethodInfo run = typeof(DJTurntable.BooDJ).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (inst == null || run == null) throw new McpException("djboohome_force: BooDJ instance or its Run not found");
                float chance = DJTurntable.BooDJ.kChanceBooingSimWillLeave;
                DJTurntable.BooDJ.kChanceBooingSimWillLeave = 1f;
                try { ((DjbfRunFn)Delegate.CreateDelegate(typeof(DjbfRunFn), inst, run))(); }  // bind-ok: concrete; hooked, so Invoke would throw
                finally { DJTurntable.BooDJ.kChanceBooingSimWillLeave = chance; }
                sDjbfRan = true;
                r["line"] = "djboohome force trigger: BooDJ.Run on " + sim.FullName + ", boo entry left " + dj.SimBooWaitTime.ContainsKey(id);
                return r;
            }
            if (op != "read") throw new McpException("djboohome_force: op is setup, trigger or read");
            {
                Sim sim = DjbfSim();
                DJTurntable dj = DjbfBooth();
                if (!sDjbfRan) throw new McpException("djboohome_force: run op trigger first");
                int virt = 0, lot = 0;
                InteractionInstance cur = sim.InteractionQueue == null ? null : sim.InteractionQueue.GetCurrentInteraction();
                List<InteractionInstance> all = new List<InteractionInstance>();
                if (sim.InteractionQueue != null) all.AddRange(sim.InteractionQueue.InteractionList);
                if (cur != null && !all.Contains(cur)) all.Add(cur);
                foreach (InteractionInstance ii in all)
                {
                    if (ii is Sim.GoToVirtualHome) virt++;
                    else if (ii is GoToLot) lot++;
                }
                bool entryGone = !dj.SimBooWaitTime.ContainsKey(sim.SimDescription.SimDescriptionId);
                int[] now = DjbfCounters();
                int[] d = new int[now.Length];
                for (int i = 0; i < d.Length; i++) d[i] = now[i] - (sDjbfBase == null ? 0 : sDjbfBase[i]);
                bool? on = ModOn("djboohome");
                string verdict = !entryGone ? "NOBUG" : virt + lot == 0 ? "BROKEN" : virt > 0 ? "FIXED" : "NOBUG";
                string line = "djboohome force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + " no home lot, leave branch "
                    + (entryGone ? "taken" : "not taken") + ", go-homes queued: virtual home " + virt + ", lot " + lot
                    + "; would +" + d[0] + ", fixed +" + d[1] + ", errors +" + d[3] + "; verdict: " + verdict;
                r["line"] = line;
                r["would"] = d[0];
                r["fixed"] = d[1];
                r["cancellable"] = d[2];
                r["errors"] = d[3];
                return r;
            }
        }
    }
}
