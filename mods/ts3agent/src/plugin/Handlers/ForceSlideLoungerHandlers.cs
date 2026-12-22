using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // slidelounger_force (repro slideloungerwait-force, docs/2147): WaterSlide / DivingBoard
    // GetStateAndConfigureSMCForSimEnteringPool waits for as long as any PoolLounger intersects the slide, used or not.
    //   {op: "setup"}   a water slide (else a diving board) that is in the world and has a pool; the active Sim set down
    //                   next to it; a pool lounger from the Buy catalogue put, with nobody on it, where EA's own query
    //                   (Queries.GetObjectsIntersectingObject(slide)) reports it. Throws when no such object or spot exists:
    //                   the case cannot be shown in this save.
    //   {op: "trigger"} the Sim's queue cleared, the counters taken, EA's Slide / Dive pushed as a player order (the real
    //                   interaction, the real wait loop).
    //   {op: "read"}    line "slideloungerwait force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the deltas since
    //                   trigger. BROKEN = the Sim is still inside the interaction and would (28642) is up, nothing ended;
    //                   FIXED = a wait was ended (28640 or 28641). The repro reads once with the switch off, turns it on
    //                   (the same wait is then ended at its next poll) and reads again.
    //   {op: "undo"}    the lounger destroyed, the Sim's queue cleared, the Sim back to its first spot.
    public static partial class Handlers
    {
        const int kSlfIdle = 28640, kSlfHard = 28641, kSlfWould = 28642, kSlfErr = 28643, kSlfWaits = 28644;
        const uint kSlfInsideSlot = 2918633207u;
        static Sim sSlfSim;
        static GameObject sSlfFixture, sSlfLounger;
        static Vector3 sSlfHome;
        static bool sSlfMoved;
        static string sSlfFacts;
        static int[] sSlfBase;

        static void RegisterForceSlideLounger() { Dispatcher.Register("slidelounger_force", ForceSlideLounger); }

        static bool SlfHasPool(GameObject g)
        {
            try { PoolPortalObject p = g as PoolPortalObject; return p != null && p.GetSwimmingPool() != null; }
            catch (Exception) { return false; }
        }

        static bool SlfInInteraction(Sim sim)
        {
            InteractionInstance cur = sim.InteractionQueue == null ? null : sim.InteractionQueue.GetCurrentInteraction();
            return cur != null && cur.Target == sSlfFixture && (cur is WaterSlide.Slide || cur is DivingBoard.Dive);
        }

        static object ForceSlideLounger(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                bool gone = false, back = false;
                if (sSlfLounger != null && !sSlfLounger.HasBeenDestroyed) { sSlfLounger.Destroy(); gone = true; }
                sSlfLounger = null;
                if (sSlfSim != null && !sSlfSim.HasBeenDestroyed)
                {
                    if (sSlfSim.InteractionQueue != null) sSlfSim.InteractionQueue.CancelAllInteractions();
                    if (sSlfMoved && !(sSlfSim.Posture is SwimmingInPool)) { sSlfSim.SetPosition(sSlfHome); back = true; }
                }
                sSlfMoved = false; sSlfBase = null;
                u["lounger_destroyed"] = gone; u["moved_back"] = back;
                return u;
            }
            if (op == "setup")
            {
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.HasBeenDestroyed || !sim.InWorld) throw new McpException("slidelounger_force: no active Sim in the world");
                GameObject fixture = null;
                foreach (GameObject g in WfxInWorld(typeof(WaterSlide), sim.LotHome)) if (SlfHasPool(g)) { fixture = g; break; }
                if (fixture == null) foreach (GameObject g in WfxInWorld(typeof(DivingBoard), sim.LotHome)) if (SlfHasPool(g)) { fixture = g; break; }
                if (fixture == null) throw new McpException("slidelounger_force: no water slide or diving board with a pool in this world (the case cannot be shown in this save)");
                string product;
                GameObject lounger = WfxCreate(typeof(PoolLounger), new string[] { "lounger", "poollounge" }, 400, out product);
                if (lounger == null) throw new McpException("slidelounger_force: no PoolLounger product in the Buy catalogue (400 products tried)");
                Vector3 slot = fixture.GetPositionOfSlot((Slot)kSlfInsideSlot), at = slot;
                bool hit = false;
                lounger.SetForward(fixture.ForwardVector);
                for (int k = 0; k <= 4 && !hit; k++)
                {
                    float f = k / 4f;  // from EA's landing slot towards the slide itself
                    at = new Vector3(slot.x + (fixture.Position.x - slot.x) * f, slot.y, slot.z + (fixture.Position.z - slot.z) * f);
                    lounger.SetPosition(at);
                    if (!lounger.InWorld) lounger.AddToWorld();
                    hit = WfxIntersects(fixture, lounger);
                }
                if (!hit) { lounger.Destroy(); throw new McpException("slidelounger_force: EA's query does not report a lounger between the landing slot and the " + fixture.GetType().Name + " (5 spots tried): the case cannot be forced here"); }
                sSlfSim = sim; sSlfFixture = fixture; sSlfLounger = lounger; sSlfHome = sim.Position; sSlfBase = null;
                if (sim.InteractionQueue != null) sim.InteractionQueue.CancelAllInteractions();
                Vector3 p = fixture.Position, fwd = fixture.ForwardVector;
                sSlfMoved = false;
                if (sim.LotCurrent != fixture.LotCurrent || (sim.Position - fixture.Position).Length() > 12f)
                {
                    if (!GlobalFunctions.FindGoodLocationNearby(sim, ref p, ref fwd)) { lounger.Destroy(); sSlfLounger = null; throw new McpException("slidelounger_force: no free spot for the Sim near the " + fixture.GetType().Name); }
                    sim.SetPosition(p);
                    sSlfMoved = true;
                }
                Lot lot = fixture.LotCurrent;
                sSlfFacts = fixture.GetType().Name + " on " + (lot == null ? "?" : lot.Name) + ", lounger " + product + " at " + at.x.ToString("F1") + "," + at.z.ToString("F1") + " (users " + lounger.ActorsUsingMe.Count + ")";
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["facts"] = sSlfFacts; r0["sim_moved"] = sSlfMoved; r0["lot_residential"] = lot != null && lot.IsResidentialLot;
                return r0;
            }
            if (sSlfSim == null || sSlfSim.HasBeenDestroyed || sSlfFixture == null || sSlfFixture.HasBeenDestroyed || sSlfLounger == null) throw new McpException("slidelounger_force: run op setup first");
            if (op == "trigger")
            {
                if (!WfxIntersects(sSlfFixture, sSlfLounger)) throw new McpException("slidelounger_force: the lounger no longer intersects the " + sSlfFixture.GetType().Name);
                InteractionDefinition def = sSlfFixture is WaterSlide ? WaterSlide.Slide.Singleton : DivingBoard.Dive.Singleton;
                if (sSlfSim.InteractionQueue != null) sSlfSim.InteractionQueue.CancelAllInteractions();
                sSlfBase = (int[])WfxCounters(kSlfWaits, "slidelounger_force").Clone();
                InteractionInstance inst = def.CreateInstance(sSlfFixture, sSlfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                bool queued = sSlfSim.InteractionQueue.Add(inst);
                if (!queued) throw new McpException("slidelounger_force: the Sim's queue refused " + def.GetType().FullName);
                Dictionary<string, object> tr = Util.Obj();
                tr["pushed"] = def.GetType().FullName; tr["facts"] = sSlfFacts;
                return tr;
            }
            if (op != "read") throw new McpException("slidelounger_force: op setup|trigger|read|undo");
            if (sSlfBase == null) throw new McpException("slidelounger_force: run op trigger before read");
            int[] c = WfxCounters(kSlfWaits, "slidelounger_force");
            int would = c[kSlfWould] - sSlfBase[kSlfWould], err = c[kSlfErr] - sSlfBase[kSlfErr], waits = c[kSlfWaits] - sSlfBase[kSlfWaits];
            int fixd = c[kSlfIdle] - sSlfBase[kSlfIdle] + c[kSlfHard] - sSlfBase[kSlfHard];
            bool inside = SlfInInteraction(sSlfSim);
            bool? on = ModOn("slideloungerwait");
            string verdict = err > 0 ? "NOBUG" : on == true ? (fixd > 0 ? "FIXED" : "NOBUG") : (would > 0 && fixd == 0 && inside ? "BROKEN" : "NOBUG");
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "slideloungerwait force (switch " + (on == true ? "on" : "off") + "): " + sSlfSim.FullName + ", " + sSlfFacts + ", Sim in the interaction " + inside
                + ", posture " + (sSlfSim.Posture == null ? "none" : sSlfSim.Posture.GetType().Name) + "; waits on a lounger " + waits + ", would end " + would + ", ended " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kSlfWould] = would; res["fixed_" + kSlfIdle + "_" + kSlfHard] = fixd; res["errors_" + kSlfErr] = err;
            return res;
        }
    }
}
