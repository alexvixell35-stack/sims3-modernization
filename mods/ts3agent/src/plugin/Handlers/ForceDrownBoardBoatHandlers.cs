using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // drownboardboat_force (repro drownboardboat-force, docs/2188): a Sim that starts drowning in the ocean swims to the
    // shore (EA's GetOutOfPool -> Ocean.RouteToEdge) even when its own boat floats right beside it.
    //   {op: "setup"}   picks an NPC (known non-active household, human, teen or older, not pregnant, home lot, not used by an
    //                   earlier setup), makes it its own speedboat (owner lot = its home lot, EA's BoardBoat test) on the sea
    //                   ~30 m off the shore nearest the active Sim (BoatGetOutStressHandlers' BgsShore / BgsBoat), puts the
    //                   Sim on land next to it (AGENTS.md "Repro Sim setup", autonomy off) and queues EA's Board Boat.
    //   {op: "jump"}    aboard: queues EA's Get Out Into Water (the Sim gets the boat's LastBoat / reserved boat state).
    //   {op: "trigger"} the Sim swims in the ocean: EA's BuffManager.AddElement(Fatigued) (BuffFatigued.OnAddition adds Drowning,
    //                   BuffDrowning.OnAddition queues GetOutOfPool); Drowning directly when Fatigued was refused. Counters are
    //                   taken around this synchronous call, so "read" shows only its deltas.
    //   {op: "read"}    line "drownboardboat force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas, the queue
    //                   right after the trigger and the Sim's posture now. BROKEN = own boat nearer, EA's test passed, EA's
    //                   shore swim kept (would up); FIXED = Board Boat queued before GetOutOfPool (fixed up).
    //   {op: "undo"}    removes Drowning / Fatigued, Energy back to >= 0, destroys the boat unless the Sim sits in it.
    public static partial class Handlers
    {
        static void RegisterForceDrownBoardBoat() { Dispatcher.Register("drownboardboat_force", ForceDrownBoardBoat); }

        static Sim sDbfSim;
        static BoatOwnable sDbfBoat;
        static int[] sDbfBase, sDbfAfter;
        static string sDbfQueue, sDbfDist;
        static readonly List<ulong> sDbfUsed = new List<ulong>();
        const int kDbfNpc = 28880, kDbfHh = 28881, kDbfWould = 28882, kDbfErr = 28883, kDbfLast = 28887;

        static int[] DbfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDbfLast) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceDrownBoardBoat(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                DbfUndo();
                Sim me = Util.ActiveSim();
                Vector3 shore, dir;
                if (!BgsShore(me.Position, out shore, out dir)) throw new McpException("drownboardboat_force: no sea within 400 m of " + me.FullName);
                Sim pick = null;
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    if (!BgsNpc(s) || s.HasBeenDestroyed || !s.InWorld || s.LotHome == null || s.Posture is SittingInVehicle || s.Posture is SittingInBoat) continue;
                    if (!s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove || s.SimDescription.IsPregnant || sDbfUsed.Contains(s.SimDescription.SimDescriptionId)) continue;
                    pick = s; break;
                }
                if (pick == null) throw new McpException("drownboardboat_force: no NPC fits (known non-active household, human teen or older, home lot, not used yet)");
                BgsSim b = new BgsSim();
                b.S = pick; b.Npc = true; b.Shore = shore; b.Sea = shore + dir * 30f;
                BgsBoat(b);
                if (b.Boat == null) throw new McpException("drownboardboat_force: no boat could be placed on the sea");
                sDbfUsed.Add(pick.SimDescription.SimDescriptionId);
                sDbfSim = pick; sDbfBoat = b.Boat; sDbfBase = sDbfAfter = null; sDbfQueue = sDbfDist = null;
                SetupSimsAt(new List<Sim> { pick }, null, b.Shore, true, true, true, false);
                pick.InteractionQueue.Add(Boat.BoardBoat.Singleton.CreateInstance(b.Boat, pick, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                r["sim"] = pick.FullName; r["boat_m"] = (int)(b.Boat.Position - b.Shore).Length();
                return r;
            }
            if (op == "undo") { r["undone"] = DbfUndo(); return r; }
            if (sDbfSim == null || sDbfBoat == null) throw new McpException("drownboardboat_force: run op setup first");
            Sim sim = sDbfSim;
            SwimmingInPool sp = sim.Posture as SwimmingInPool;
            SittingInBoat sib = sim.Posture as SittingInBoat;
            if (op == "jump")
            {
                if (sib == null || sib.Container != sDbfBoat) throw new McpException("drownboardboat_force: " + sim.FullName + " is not aboard its boat (posture " + DbfPosture(sim) + ")");
                sim.InteractionQueue.Add(Boat.GetOutOfBoat.GetOutIntoWaterSingleton.CreateInstance(sDbfBoat, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                r["queued"] = "GetOutIntoWater";
                return r;
            }
            if (op == "trigger")
            {
                Ocean ocean = sp != null ? sp.ContainerPool as Ocean : null;
                if (ocean == null) throw new McpException("drownboardboat_force: " + sim.FullName + " does not swim in the ocean (posture " + DbfPosture(sim) + ")");
                Vector3 sh = ocean.GetPositionOnShoreLine(sim.Position);
                sDbfDist = "boat " + (int)(sDbfBoat.Position - sim.Position).Length() + " m, shore " + (sh == Vector3.Invalid ? "none" : (int)(sh - sim.Position).Length() + " m");
                foreach (BuffNames bn in new BuffNames[] { BuffNames.Drowning, BuffNames.Fatigued })
                    if (sim.BuffManager.HasElement(bn)) sim.BuffManager.RemoveElement(bn);
                sDbfBase = (int[])DbfCounters().Clone();
                sim.BuffManager.AddElement(BuffNames.Fatigued, Origin.FromSwimming);
                if (!sim.BuffManager.HasElement(BuffNames.Drowning)) sim.BuffManager.AddElement(BuffNames.Drowning, Origin.FromSwimming);
                sDbfAfter = (int[])DbfCounters().Clone();
                List<string> q = new List<string>();
                foreach (InteractionInstance ii in sim.InteractionQueue.InteractionList) q.Add(ii != null ? ii.GetType().Name : "null");
                sDbfQueue = string.Join(" > ", q.ToArray());
                r["queue"] = sDbfQueue; r["dist"] = sDbfDist; r["drowning"] = sim.BuffManager.HasElement(BuffNames.Drowning);
                return r;
            }
            if (op != "read") throw new McpException("drownboardboat_force: op setup|jump|trigger|read|undo");
            if (sDbfAfter == null) throw new McpException("drownboardboat_force: run op trigger before read");
            int[] c = sDbfAfter;
            int would = c[kDbfWould] - sDbfBase[kDbfWould], fixd = c[kDbfNpc] - sDbfBase[kDbfNpc] + c[kDbfHh] - sDbfBase[kDbfHh], err = c[kDbfErr] - sDbfBase[kDbfErr];
            int kept = 0;
            for (int k = kDbfErr + 1; k <= kDbfLast; k++) kept += c[k] - sDbfBase[k];
            bool? on = ModOn("drownboardboat");
            bool aboard = sib != null && sib.Container == sDbfBoat;
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            r["line"] = "drownboardboat force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + " drowning in the ocean, " + sDbfDist
                + "; queue after the trigger: " + sDbfQueue + "; own boat nearer and EA's shore swim kept " + would + ", Board Boat queued first " + fixd
                + ", kept for another reason " + kept + ", errors " + err + "; now " + DbfPosture(sim) + (aboard ? " (aboard its boat)" : "") + "; verdict: " + verdict;
            r["would_28882"] = would; r["fixed_28880_28881"] = fixd; r["errors_28883"] = err; r["kept_28884_28887"] = kept; r["aboard"] = aboard;
            return r;
        }

        static string DbfPosture(Sim s) { return s.Posture != null ? s.Posture.GetType().Name : "null"; }

        static bool DbfUndo()
        {
            bool did = false;
            Sim s = sDbfSim;
            if (s != null && !s.HasBeenDestroyed)
            {
                foreach (BuffNames bn in new BuffNames[] { BuffNames.Drowning, BuffNames.Fatigued })
                    if (s.BuffManager.HasElement(bn)) { s.BuffManager.RemoveElement(bn); did = true; }
                if (s.Motives.GetValue(CommodityKind.Energy) < 0f) s.Motives.SetValue(CommodityKind.Energy, 0f);
            }
            try
            {
                SittingInBoat sib = s != null ? s.Posture as SittingInBoat : null;
                if (sDbfBoat != null && !sDbfBoat.HasBeenDestroyed && (sib == null || sib.Container != sDbfBoat)) { sDbfBoat.Destroy(); did = true; }
            }
            catch (Exception) { }
            sDbfSim = null; sDbfBoat = null;
            return did;
        }
    }
}
