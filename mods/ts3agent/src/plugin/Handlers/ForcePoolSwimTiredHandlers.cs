using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // poolswimtired_force (repro poolswimtired-force, docs/2167): the autonomous tests of DivingBoard.Dive,
    // WaterSlide.Slide, PoolLadder.GetInPool and Snorkeling pass for a Sim with Exhausted, which EA's GetInPool test refuses.
    //   {op: "setup"}   the active Sim gets EA's Exhausted buff when it has none of Fatigued / Exhausted / ExhaustedPet
    //                   (removed by undo); one diving board, water slide and pool ladder each: one in the world, else a
    //                   catalogue one kept out of the world (the three tests never read their target) and destroyed by undo.
    //   {op: "trigger"} the buff given again when the game has taken it off meanwhile, the counters taken, then each Definition.Test(sim, target, autonomous: true) once through a bind-ok
    //                   delegate (the hooked bodies), Snorkeling's with the Sim's posture container (or no target).
    //   {op: "read"}    line "poolswimtired force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the deltas.
    //                   BROKEN = every test passed and would (98074) went up once per test; FIXED = every test refused and
    //                   its own counter (98070-98073) went up.
    //   {op: "undo"}    the buff removed when setup added it, created objects destroyed.
    public static partial class Handlers
    {
        const int kFgfDive = 98070, kFgfSlide = 98071, kFgfSnorkel = 98072, kFgfLadder = 98073, kFgfWould = 98074, kFgfErr = 98075;
        delegate bool FgfBoardFn(Sim a, DivingBoard target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        delegate bool FgfSlideFn(Sim a, WaterSlide target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        delegate bool FgfLadderFn(Sim a, PoolLadder target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        delegate bool FgfSnorkelFn(Sim a, ISwimLocation target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        static Sim sFgfSim;
        static bool sFgfAddedBuff;
        static readonly List<GameObject> sFgfCreated = new List<GameObject>();
        static DivingBoard sFgfBoard;
        static WaterSlide sFgfSlide;
        static PoolLadder sFgfLadder;
        static string sFgfFacts, sFgfAnswers;
        static int sFgfTests, sFgfPasses;
        static int[] sFgfBase, sFgfEnd;

        static void RegisterForcePoolSwimTired() { Dispatcher.Register("poolswimtired_force", ForcePoolSwimTired); }

        static GameObject FgfObject(Type t, string[] hints, Lot prefer, ref string facts)
        {
            List<GameObject> found = WfxInWorld(t, prefer);
            if (found.Count > 0) { facts += t.Name + " in the world, "; return found[0]; }
            string product;
            GameObject g = WfxCreate(t, hints, 400, out product);
            if (g == null) { facts += "no " + t.Name + ", "; return null; }
            sFgfCreated.Add(g);
            facts += t.Name + " from the catalogue (" + product + "), ";
            return g;
        }

        // The Definition's own Test of an interaction class, bound to that class's Singleton.
        static Delegate FgfBind(Type interaction, Type target, Type fn)
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic;
            Type def = interaction == null ? null : interaction.GetNestedType("Definition", all);
            FieldInfo single = interaction == null ? null : interaction.GetField("Singleton", all | BindingFlags.Static);
            object inst = single == null ? null : single.GetValue(null);
            MethodInfo test = def == null ? null : def.GetMethod("Test", all | BindingFlags.Instance | BindingFlags.DeclaredOnly, null,
                new Type[] { typeof(Sim), target, typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
            if (inst == null || test == null) throw new McpException("poolswimtired_force: Definition.Test or Singleton not found on " + (interaction == null ? "a missing type" : interaction.FullName));
            return Delegate.CreateDelegate(fn, inst, test);  // bind-ok: the Definition's own (DeclaredOnly) concrete override; Invoke on the swapped body throws TargetException
        }

        static object ForcePoolSwimTired(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                bool removed = false;
                if (sFgfSim != null && !sFgfSim.HasBeenDestroyed && sFgfAddedBuff && sFgfSim.BuffManager != null)
                {
                    sFgfSim.BuffManager.RemoveElement(BuffNames.Exhausted);
                    removed = !sFgfSim.BuffManager.HasElement(BuffNames.Exhausted);
                }
                int destroyed = 0;
                foreach (GameObject g in sFgfCreated) if (g != null && !g.HasBeenDestroyed) { g.Destroy(); destroyed++; }
                sFgfCreated.Clear();
                sFgfAddedBuff = false; sFgfBoard = null; sFgfSlide = null; sFgfLadder = null; sFgfBase = null; sFgfEnd = null;
                u["buff_removed"] = removed; u["objects_destroyed"] = destroyed;
                return u;
            }
            if (op == "setup")
            {
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.HasBeenDestroyed || !sim.InWorld || sim.BuffManager == null) throw new McpException("poolswimtired_force: no active Sim in the world");
                sFgfSim = sim; sFgfBase = null; sFgfEnd = null; sFgfAddedBuff = false;
                if (!sim.BuffManager.HasAnyElement(BuffNames.Fatigued, BuffNames.Exhausted, BuffNames.ExhaustedPet))
                {
                    sim.BuffManager.AddElement(BuffNames.Exhausted, Origin.None);
                    if (!sim.BuffManager.HasElement(BuffNames.Exhausted)) throw new McpException("poolswimtired_force: the game refused the Exhausted buff");
                    sFgfAddedBuff = true;
                }
                string facts = "";
                sFgfBoard = FgfObject(typeof(DivingBoard), new string[] { "diving" }, sim.LotCurrent, ref facts) as DivingBoard;
                sFgfSlide = FgfObject(typeof(WaterSlide), new string[] { "slide" }, sim.LotCurrent, ref facts) as WaterSlide;
                sFgfLadder = FgfObject(typeof(PoolLadder), new string[] { "ladder" }, sim.LotCurrent, ref facts) as PoolLadder;
                sFgfFacts = facts + "Exhausted " + (sFgfAddedBuff ? "added" : "already there");
                Dictionary<string, object> r0 = Util.Obj();
                r0["facts"] = sFgfFacts;
                return r0;
            }
            if (sFgfSim == null || sFgfSim.HasBeenDestroyed) throw new McpException("poolswimtired_force: run op setup first");
            if (op == "trigger")
            {
                Sim sim = sFgfSim;
                // SIMULATED: a rested Sim loses the buff again within seconds (r43-ip22), so it is given in the same command as the tests.
                if (!sim.BuffManager.HasAnyElement(BuffNames.Fatigued, BuffNames.Exhausted, BuffNames.ExhaustedPet))
                {
                    sim.BuffManager.AddElement(BuffNames.Exhausted, Origin.None);
                    if (!sim.BuffManager.HasElement(BuffNames.Exhausted)) throw new McpException("poolswimtired_force: the game refused the Exhausted buff");
                    sFgfAddedBuff = true;
                }
                Type snorkel = typeof(GetInPool).Assembly.GetType("Sims3.Gameplay.Pools.Snorkeling");
                FgfSnorkelFn fSnorkel = (FgfSnorkelFn)FgfBind(snorkel, typeof(ISwimLocation), typeof(FgfSnorkelFn));
                FgfBoardFn fBoard = sFgfBoard == null ? null : (FgfBoardFn)FgfBind(typeof(DivingBoard.Dive), typeof(DivingBoard), typeof(FgfBoardFn));
                FgfSlideFn fSlide = sFgfSlide == null ? null : (FgfSlideFn)FgfBind(typeof(WaterSlide.Slide), typeof(WaterSlide), typeof(FgfSlideFn));
                FgfLadderFn fLadder = sFgfLadder == null ? null : (FgfLadderFn)FgfBind(typeof(PoolLadder.GetInPool), typeof(PoolLadder), typeof(FgfLadderFn));
                GreyedOutTooltipCallback cb = null;
                int tests = 0, passes = 0;
                string ans = "";
                sFgfBase = (int[])WfxCounters(kFgfErr, "poolswimtired_force").Clone();
                if (fBoard != null) { bool r = fBoard(sim, sFgfBoard, true, ref cb); tests++; if (r) passes++; ans += "dive " + r + ", "; }
                if (fSlide != null) { bool r = fSlide(sim, sFgfSlide, true, ref cb); tests++; if (r) passes++; ans += "slide " + r + ", "; }
                if (fLadder != null) { bool r = fLadder(sim, sFgfLadder, true, ref cb); tests++; if (r) passes++; ans += "ladder " + r + ", "; }
                { bool r = fSnorkel(sim, sim.Posture == null ? null : sim.Posture.Container as ISwimLocation, true, ref cb); tests++; if (r) passes++; ans += "snorkel " + r; }
                sFgfEnd = (int[])WfxCounters(kFgfErr, "poolswimtired_force").Clone();
                sFgfTests = tests; sFgfPasses = passes; sFgfAnswers = ans;
                Dictionary<string, object> tr = Util.Obj();
                tr["answers"] = ans; tr["tests"] = tests;
                return tr;
            }
            if (op != "read") throw new McpException("poolswimtired_force: op setup|trigger|read|undo");
            if (sFgfEnd == null) throw new McpException("poolswimtired_force: run op trigger before read");
            int would = sFgfEnd[kFgfWould] - sFgfBase[kFgfWould], err = sFgfEnd[kFgfErr] - sFgfBase[kFgfErr];
            int fixd = sFgfEnd[kFgfDive] - sFgfBase[kFgfDive] + sFgfEnd[kFgfSlide] - sFgfBase[kFgfSlide] + sFgfEnd[kFgfSnorkel] - sFgfBase[kFgfSnorkel] + sFgfEnd[kFgfLadder] - sFgfBase[kFgfLadder];
            bool? on = ModOn("poolswimtired");
            string verdict = err > 0 ? "NOBUG" : would == sFgfTests && fixd == 0 && sFgfPasses == sFgfTests ? "BROKEN" : fixd == sFgfTests && would == 0 && sFgfPasses == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "poolswimtired force (switch " + (on == true ? "on" : "off") + "): the active Sim, " + sFgfFacts + "; autonomous tests " + sFgfTests + " (" + sFgfAnswers
                + "); passed " + sFgfPasses + ", would refuse " + would + ", refused " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kFgfWould] = would; res["fixed_" + kFgfDive + "_" + kFgfLadder] = fixd; res["errors_" + kFgfErr] = err;
            return res;
        }
    }
}
