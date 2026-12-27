using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // djboohome_force {op: "setup"|"trigger"|"read"|"clean"}: forced repro of djboohome (ts3fixes DjBooHome.cs, docs/2582). Test set-up
    // only; makes a booth (Showtime) at the home lot when the world has none. setup: a townie with no home lot (a lot-less, non-special household; instantiated next to the DJ booth when none is in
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
        static object sDjbfSeen;  // read taken by op trigger right after the Run: a townie with no home lot can be gone a moment later
        static readonly int[] sDjbfSlots = { 14510, 13620, 13621, 13622 };  // would, fixed (virtual home), cancellable, errors

        static int[] DjbfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[sDjbfSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > sDjbfSlots[i] ? c[sDjbfSlots[i]] : 0;
            return r;
        }

        static DJTurntable sDjbfMade;  // the booth this test made, removed by op clean

        static DJTurntable DjbfBooth(bool make)
        {
            foreach (DJTurntable dj in Sims3.Gameplay.Queries.GetObjects<DJTurntable>())
                if (dj != null && dj.InWorld) return dj;
            if (!make) throw new McpException("djboohome_force: the DJ booth is gone");
            Lot home = Sim.ActiveActor == null ? null : Sim.ActiveActor.LotHome;
            if (home == null) throw new McpException("djboohome_force: no DJ booth in this world and no home lot to put one on");
            foreach (string name in new string[] { "DjTurntableUltra", "DJTurntableOld" })  // Showtime's two booths
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(name, ProductVersion.EP6) as GameObject;
                DJTurntable dj = g as DJTurntable;
                if (dj == null) { if (g != null) g.Destroy(); continue; }
                Vector3 at, fwd;
                if (!GlobalFunctions.FindGoodLocation(dj, new World.FindGoodLocationParams(home.EntryPoint()), out at, out fwd)) { dj.Destroy(); throw new McpException("djboohome_force: no free place for a DJ booth at the home lot"); }
                dj.SetPosition(at);
                dj.SetForward(fwd);
                dj.AddToWorld();
                sDjbfMade = dj;
                return dj;
            }
            throw new McpException("djboohome_force: no DJ booth in this world and none could be made (Showtime is needed)");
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
            if (op == "clean")
            {
                r["removed"] = sDjbfMade != null && !sDjbfMade.HasBeenDestroyed;
                if (sDjbfMade != null && !sDjbfMade.HasBeenDestroyed) sDjbfMade.Destroy();
                sDjbfMade = null;
                return r;
            }
            if (op == "setup")
            {
                DJTurntable dj = DjbfBooth(op == "setup");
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
                sDjbfSeen = null;
                r["booth"] = dj.ObjectId.Value;
                r["line"] = "djboohome force setup: a townie (no home lot) at the DJ booth on " + (dj.LotCurrent == null ? "?" : dj.LotCurrent.Name);
                return r;
            }
            if (op == "trigger")
            {
                Sim sim = DjbfSim();
                DJTurntable dj = DjbfBooth(op == "setup");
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
                sDjbfSeen = DjbfRead(sim, dj);
                r["line"] = "djboohome force trigger: BooDJ.Run on the townie, boo entry left " + dj.SimBooWaitTime.ContainsKey(id);
                return r;
            }
            if (op != "read") throw new McpException("djboohome_force: op is setup, trigger, read or clean");
            if (!sDjbfRan) throw new McpException("djboohome_force: run op trigger first");
            return sDjbfSeen;
        }

        static object DjbfRead(Sim sim, DJTurntable dj)
        {
            Dictionary<string, object> r = Util.Obj();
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
            string line = "djboohome force (switch " + (on == true ? "on" : "off") + "): a townie with no home lot, leave branch "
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
