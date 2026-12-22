using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // venuemotivelock_force (repro venuemotivelock-force, docs/2196): an NPC who becomes playable on a lot with the venue
    // NPC motive lock (bars, lounges, dance clubs, ...) keeps Energy / Hygiene decay frozen.
    //   {op: "setup"}   the active Sim stands in for that Sim: finds a lot of the world whose venue tuning has the lock, and
    //                   freezes the decay of the lock's kinds (MetaAutonomyManager.kMotiveLockForNpcAtVenuesMotives), as EA's
    //                   lock did while it was an NPC. Remembers which kinds it froze itself.
    //   {op: "leave"}   calls EA's Sim.FreezeVenueSpecificMotivesForNpcs(that lot, the Sim's own lot's venue type) by reflection:
    //                   the lot change path EA runs when the Sim leaves the venue (the swapped method).
    //   {op: "select"}  calls Ts3Fixes.Fixes.VmlSelectCase(Sim, that lot): the body the OnBecameSelectable hook runs (calling
    //                   OnBecameSelectable on a played Sim would rebuild its managers).
    //   {op: "read"}    line "venuemotivelock force (switch off|on) <case>: ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = the lock's kinds still frozen and the would counter up; FIXED = decay back on every lock kind
    //                   and the fixed counter up.
    //   {op: "own"}     venuemotivelockown case on an NPC of the world: freezes Hygiene as another owner would, runs EA's method
    //                   entering a lock venue (EA freezes Energy, Hygiene was frozen already), then leaving it (to a venue type
    //                   without the lock). Line "venuemotivelock own (own off|on): ...; verdict: SHARED|OWN|NOBUG": SHARED =
    //                   EA's rule, both kinds restored (the other owner's Hygiene freeze ended); OWN = only Energy restored,
    //                   Hygiene kept frozen, kept 29613 up. Then restores, per kind, what the step froze.
    //   {op: "undo"}    restores, per kind, only the kinds setup froze.
    public static partial class Handlers
    {
        static void RegisterForceVenueMotiveLock() { Dispatcher.Register("venuemotivelock_force", ForceVenueMotiveLock); }

        static Sim sVmlSim;
        static Lot sVmlLot;
        static List<CommodityKind> sVmlFroze;
        static int[] sVmlBase, sVmlAfter;
        static string sVmlCase;
        static int sVmlFrozenAfter;

        static int[] VmlCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 29615) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static int VmlFrozenCount(Sim s)
        {
            int n = 0;
            foreach (CommodityKind k in MetaAutonomyManager.kMotiveLockForNpcAtVenuesMotives)
            {
                Motive m = s.Motives.GetMotive(k);
                if (m != null && !m.HasDecay) n++;
            }
            return n;
        }

        delegate void VmlFreezeFn(Lot oldLot, MetaAutonomyVenueType venueType);
        static object ForceVenueMotiveLock(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sVmlSim != null; VmlUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                VmlUndo();
                Sim s = Sim.ActiveActor;
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.Motives == null || s.LotCurrent == null) throw new McpException("venuemotivelock_force: no active Sim in the world");
                Lot venue = null;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || l.IsWorldLot) continue;
                    MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
                    if (t != null && t.HasSpecialMotiveLockForNpcs) { venue = l; break; }
                }
                if (venue == null) throw new McpException("venuemotivelock_force: no lot with the venue NPC motive lock in this world");
                List<CommodityKind> froze = new List<CommodityKind>();
                foreach (CommodityKind k in MetaAutonomyManager.kMotiveLockForNpcAtVenuesMotives)
                {
                    Motive m = s.Motives.GetMotive(k);
                    if (m != null && m.HasDecay && !froze.Contains(k)) { m.FreezeDecay(false); froze.Add(k); }
                }
                if (froze.Count == 0) throw new McpException("venuemotivelock_force: the lock's kinds were already frozen, nothing to force");
                sVmlSim = s; sVmlLot = venue; sVmlFroze = froze; sVmlBase = null; sVmlAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["venue"] = venue.Name + " (" + venue.GetMetaAutonomyVenueType() + ")"; r["frozen"] = froze.Count;
                return r;
            }
            if (sVmlSim == null || sVmlSim.HasBeenDestroyed || sVmlLot == null) throw new McpException("venuemotivelock_force: run op setup first");
            if (op == "own") return VmlOwn();
            if (op == "leave" || op == "select")
            {
                sVmlBase = (int[])VmlCounters().Clone();
                if (op == "leave")
                {
                    MethodInfo mi = typeof(Sim).GetMethod("FreezeVenueSpecificMotivesForNpcs", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    if (mi == null) throw new McpException("venuemotivelock_force: Sim.FreezeVenueSpecificMotivesForNpcs not found");
                    if (sVmlSim.LotCurrent == null) throw new McpException("venuemotivelock_force: the Sim is on no lot");
                    MetaAutonomyVenueType own = sVmlSim.LotCurrent.GetMetaAutonomyVenueType();
                    ((VmlFreezeFn)Delegate.CreateDelegate(typeof(VmlFreezeFn), sVmlSim, mi))(sVmlLot, own);  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                }
                else
                {
                    Type fx = FindType("Ts3Fixes.Fixes");
                    MethodInfo mi = fx == null ? null : fx.GetMethod("VmlSelectCase", BindingFlags.Static | BindingFlags.Public);
                    if (mi == null) throw new McpException("venuemotivelock_force: Ts3Fixes.Fixes.VmlSelectCase not found (older package)");
                    mi.Invoke(null, new object[] { sVmlSim, sVmlLot });
                }
                sVmlAfter = (int[])VmlCounters().Clone();
                sVmlCase = op;
                sVmlFrozenAfter = VmlFrozenCount(sVmlSim);
                Dictionary<string, object> t = Util.Obj();
                t["case"] = op; t["frozen_after"] = sVmlFrozenAfter;
                return t;
            }
            if (op != "read") throw new McpException("venuemotivelock_force: op setup|leave|select|read|undo");
            if (sVmlAfter == null) throw new McpException("venuemotivelock_force: run op leave or select before read");
            bool leave = sVmlCase == "leave";
            int would = sVmlAfter[leave ? 29608 : 29610] - sVmlBase[leave ? 29608 : 29610], fixedN = sVmlAfter[leave ? 29609 : 29611] - sVmlBase[leave ? 29609 : 29611];
            int kinds = sVmlAfter[29612] - sVmlBase[29612], err = sVmlAfter[29615] - sVmlBase[29615];
            bool? on = ModOn("venuemotivelock");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixedN == 0 && sVmlFrozenAfter > 0 ? "BROKEN" : fixedN > 0 && would == 0 && sVmlFrozenAfter == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "venuemotivelock force (switch " + (on == true ? "on" : "off") + ") " + sVmlCase + ": Sim " + sVmlSim.FullName + ", venue " + sVmlLot.Name
                + ", lock kinds frozen by setup " + sVmlFroze.Count + ", still frozen " + sVmlFrozenAfter + "; would " + would + ", fixed " + fixedN + " (kinds " + kinds
                + "), errors " + err + "; verdict: " + verdict;
            res["would"] = would; res["fixed"] = fixedN; res["kinds_29612"] = kinds; res["errors_29615"] = err;
            return res;
        }

        static object VmlOwn()
        {
            Sim npc = null;
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (x != null && !x.HasBeenDestroyed && x.InWorld && !x.IsSelectable && x.IsHuman && x.Motives != null && x.SimDescription != null
                    && x.Motives.GetMotive(CommodityKind.Energy) != null && x.Motives.GetMotive(CommodityKind.Hygiene) != null) { npc = x; break; }
            if (npc == null) throw new McpException("venuemotivelock_force: no NPC human in the world");
            MetaAutonomyVenueType free = sVmlLot.GetMetaAutonomyVenueType(); bool found = false;
            foreach (MetaAutonomyVenueType v in Enum.GetValues(typeof(MetaAutonomyVenueType)))
            {
                MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(v);
                if (t == null || !t.HasSpecialMotiveLockForNpcs) { free = v; found = true; break; }
            }
            if (!found) throw new McpException("venuemotivelock_force: no venue type without the lock");
            MethodInfo mi = typeof(Sim).GetMethod("FreezeVenueSpecificMotivesForNpcs", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (mi == null) throw new McpException("venuemotivelock_force: Sim.FreezeVenueSpecificMotivesForNpcs not found");
            Motive energy = npc.Motives.GetMotive(CommodityKind.Energy), hygiene = npc.Motives.GetMotive(CommodityKind.Hygiene);
            bool eWas = energy.HasDecay, hWas = hygiene.HasDecay;
            npc.Motives.RestoreDecay(CommodityKind.Energy);
            npc.Motives.FreezeDecay(CommodityKind.Hygiene, false); // another owner's freeze
            int[] b = (int[])VmlCounters().Clone();
            VmlFreezeFn freeze = (VmlFreezeFn)Delegate.CreateDelegate(typeof(VmlFreezeFn), npc, mi);  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
            freeze(null, sVmlLot.GetMetaAutonomyVenueType()); // enters a lock venue
            bool eFrozen = !energy.HasDecay;
            freeze(sVmlLot, free); // leaves it
            int[] c = VmlCounters();
            bool eOn = energy.HasDecay, hOn = hygiene.HasDecay;
            int kept = c[29613] - b[29613], err = c[29615] - b[29615];
            // put back the NPC's own state per kind
            if (eWas) npc.Motives.RestoreDecay(CommodityKind.Energy); else npc.Motives.FreezeDecay(CommodityKind.Energy, false);
            if (hWas) npc.Motives.RestoreDecay(CommodityKind.Hygiene); else npc.Motives.FreezeDecay(CommodityKind.Hygiene, false);
            bool? own = ModOn("venuemotivelockown");
            string verdict = err > 0 || !eFrozen ? "NOBUG" : eOn && hOn && kept == 0 ? "SHARED" : eOn && !hOn && kept > 0 ? "OWN" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "venuemotivelock own (own " + (own == true ? "on" : "off") + "): NPC " + npc.FullName + ", Energy frozen on entry " + eFrozen + ", after leaving Energy decay "
                + (eOn ? "on" : "off") + ", Hygiene (other owner) decay " + (hOn ? "on" : "off") + "; kept " + kept + ", errors " + err + "; verdict: " + verdict;
            res["kept_29613"] = kept; res["errors_29615"] = err;
            return res;
        }

        static void VmlUndo()
        {
            if (sVmlSim != null && !sVmlSim.HasBeenDestroyed && sVmlSim.Motives != null && sVmlFroze != null)
                foreach (CommodityKind k in sVmlFroze) sVmlSim.Motives.RestoreDecay(k);
            sVmlSim = null; sVmlLot = null; sVmlFroze = null; sVmlBase = null; sVmlAfter = null; sVmlCase = null;
        }
    }
}
