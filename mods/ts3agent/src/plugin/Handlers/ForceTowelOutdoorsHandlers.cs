using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // toweloutdoors_force (repro toweloutdoors-force, docs/2160): BeachTowelPosture+AutonomousEnterBeachTowel+Definition.Test passes
    // for a Sim anywhere on a beach venue (indoors, in a pool, on a slope), because every placement test of EnterBeachTowel sits
    // inside `if (!parameters.Autonomous)`; the towel then lands on the first outdoor spot found from the Sim's feet.
    //   {op: "setup"}   the active Sim and a beach venue (Lot.MetaAutonomyType BeachVenue) of the world with one spot that EA's player
    //                   test (Fixes.ToPlayerTest: EnterBeachTowel.Definition.Test, Autonomous false, terrain hit) refuses for a
    //                   placement reason (a room first, else a slope / pool / blocked tile) and one spot it passes (control);
    //                   EA's Teleport Me Here (setup_sims) queued onto the refused spot, so LotCurrent follows.
    //   {op: "trigger"} gate: the Sim is on that lot (else an error: the teleport did not land). In one call: the Sim's
    //                   interactions cancelled, the Sim set down on the refused spot, the counters taken, EA's Definition.Test(sim,
    //                   sim, autonomous: true) called through a bind-ok delegate (the hooked body); then the same on the control
    //                   spot; counters taken again.
    //   {op: "read"}    line "toweloutdoors force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + deltas.
    //                   BROKEN = EA's true kept at the refused spot (would up, refused 0); FIXED = refused up, would 0, and the
    //                   control spot kept EA's true (kept up), so autonomy still offers towels on open sand.
    //   {op: "undo"}    Teleport Me Here back to the Sim's first spot.
    public static partial class Handlers
    {
        const int kTofRefused = 28696, kTofWould = 28697, kTofErr = 28698, kTofKept = 28699;
        delegate bool TofTestFn(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        static Sim sTofSim;
        static Lot sTofLot, sTofHomeLot;
        static Vector3 sTofHome, sTofBad, sTofGood;
        static string sTofBadWhy, sTofFacts;
        static bool sTofMoved;
        static int[] sTofBase, sTofAfter;

        static void RegisterForceTowelOutdoors() { Dispatcher.Register("toweloutdoors_force", ForceTowelOutdoors); }

        static int[] TofCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTofKept) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without TowelOutdoors.cs counters)");
            return c;
        }

        static MethodInfo sTofPlayerTest;
        static InteractionTestResult TofPlayerTest(Sim s, Vector3 p)
        {
            if (sTofPlayerTest == null)
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type fx = asm.GetType("Ts3Fixes.Fixes", false);
                    MethodInfo m = fx == null ? null : fx.GetMethod("ToPlayerTest", BindingFlags.Public | BindingFlags.Static);
                    if (m != null) { sTofPlayerTest = m; break; }
                }
            if (sTofPlayerTest == null) throw new McpException("toweloutdoors_force: Ts3Fixes.Fixes.ToPlayerTest not found (a package without TowelOutdoors.cs)");
            return (InteractionTestResult)sTofPlayerTest.Invoke(null, new object[] { s, p });
        }

        static bool TofPlacement(InteractionTestResult r) { return r == InteractionTestResult.GenericFail || r == InteractionTestResult.Gen_BadTerrainType; }

        static void TofTeleport(Sim s, Lot lot, Vector3 p)
        {
            SetupSimsAt(new List<Sim> { s }, lot, p, true, true, false, true);
        }

        static object ForceTowelOutdoors(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                bool back = false;
                if (sTofSim != null && !sTofSim.HasBeenDestroyed && sTofMoved) { TofTeleport(sTofSim, sTofHomeLot, sTofHome); back = true; }
                sTofMoved = false; sTofAfter = null;
                u["teleport_back_queued"] = back;
                return u;
            }
            if (op == "setup")
            {
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.HasBeenDestroyed || !sim.InWorld) throw new McpException("toweloutdoors_force: no active Sim in the world");
                sTofSim = sim; sTofHome = sim.Position; sTofHomeLot = sim.LotCurrent; sTofBase = null; sTofAfter = null; sTofFacts = null; sTofLot = null;
                int lots = 0, tried = 0;
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.IsWorldLot || lot.GetMetaAutonomyType != Lot.MetaAutonomyType.BeachVenue) continue;
                    lots++;
                    Vector3 c = lot.GetCenterPosition();
                    bool haveBad = false, badIsRoom = false, haveGood = false;
                    Vector3 bad = c, good = c; string why = null;
                    for (int r = 0; r <= 40 && !(haveGood && badIsRoom); r += 2)
                        for (int k = 0; k < (r == 0 ? 1 : 16) && !(haveGood && badIsRoom); k++)
                        {
                            double ang = k * Math.PI / 8.0;
                            Vector3 p = new Vector3(c.x + (float)(Math.Cos(ang) * r), 0f, c.z + (float)(Math.Sin(ang) * r));
                            p.y = World.GetTerrainHeight(p.x, p.z);
                            if (LotManager.GetLotAtPoint(p) != lot) continue;
                            tried++;
                            InteractionTestResult t = TofPlayerTest(sim, p);
                            bool room = World.GetRoomId(p) != 0;
                            if (TofPlacement(t))
                            {
                                if (!haveBad || (room && !badIsRoom)) { bad = p; haveBad = true; badIsRoom = room; why = t + (room ? " (room)" : " (outdoors)"); }
                            }
                            else if (t == InteractionTestResult.Pass && !room && !haveGood) { good = p; haveGood = true; }
                        }
                    if (haveBad && haveGood && (badIsRoom || sTofLot == null))
                    {
                        sTofLot = lot; sTofBad = bad; sTofGood = good; sTofBadWhy = why;
                        if (badIsRoom) break;
                    }
                }
                if (sTofLot == null) throw new McpException("toweloutdoors_force: no beach venue with a spot EA's player towel test refuses and one it passes (" + lots + " beach venues, " + tried + " spots tried)");
                TofTeleport(sim, sTofLot, sTofBad);
                sTofMoved = true;
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["lot"] = sTofLot.Name; r0["refused_spot"] = sTofBad.x.ToString("F1") + "," + sTofBad.z.ToString("F1") + " " + sTofBadWhy;
                r0["control_spot"] = sTofGood.x.ToString("F1") + "," + sTofGood.z.ToString("F1"); r0["beach_venues"] = lots; r0["spots_tried"] = tried;
                return r0;
            }
            if (sTofSim == null || sTofSim.HasBeenDestroyed || sTofLot == null) throw new McpException("toweloutdoors_force: run op setup first");
            if (op == "trigger")
            {
                if (sTofSim.LotCurrent != sTofLot) throw new McpException("toweloutdoors_force: setup gate: " + sTofSim.FullName + " is on " + (sTofSim.LotCurrent == null ? "no lot" : sTofSim.LotCurrent.Name) + ", not " + sTofLot.Name + " (Teleport Me Here did not land)");
                Type def = typeof(BeachTowelPosture.AutonomousEnterBeachTowel).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
                object inst = BeachTowelPosture.AutonomousEnterBeachTowel.Singleton;
                MethodInfo test = def == null ? null : def.GetMethod("Test", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null,
                    new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
                if (inst == null || test == null) throw new McpException("toweloutdoors_force: AutonomousEnterBeachTowel+Definition.Test or its Singleton not found");
                TofTestFn fn = (TofTestFn)Delegate.CreateDelegate(typeof(TofTestFn), inst, test);  // bind-ok: the Definition's own (DeclaredOnly) concrete override; Invoke on the swapped body throws TargetException
                if (sTofSim.InteractionQueue != null) sTofSim.InteractionQueue.CancelAllInteractions();
                sTofSim.SetPosition(sTofBad);
                InteractionTestResult badNow = TofPlayerTest(sTofSim, sTofSim.Position);
                GreyedOutTooltipCallback cb = null;
                sTofBase = (int[])TofCounters().Clone();
                bool resBad = fn(sTofSim, sTofSim, true, ref cb);
                sTofSim.SetPosition(sTofGood);
                InteractionTestResult goodNow = TofPlayerTest(sTofSim, sTofSim.Position);
                cb = null;
                bool resGood = fn(sTofSim, sTofSim, true, ref cb);
                sTofAfter = (int[])TofCounters().Clone();
                sTofFacts = "lot " + sTofLot.Name + ", refused spot: player test " + badNow + " (" + sTofBadWhy + "), autonomous test returned " + resBad
                    + "; control spot: player test " + goodNow + ", autonomous test returned " + resGood;
                Dictionary<string, object> tr = Util.Obj();
                tr["facts"] = sTofFacts; tr["test_refused_spot"] = resBad; tr["test_control_spot"] = resGood;
                return tr;
            }
            if (op != "read") throw new McpException("toweloutdoors_force: op setup|trigger|read|undo");
            if (sTofAfter == null) throw new McpException("toweloutdoors_force: run op trigger before read");
            int would = sTofAfter[kTofWould] - sTofBase[kTofWould], err = sTofAfter[kTofErr] - sTofBase[kTofErr];
            int fixd = sTofAfter[kTofRefused] - sTofBase[kTofRefused], kept = sTofAfter[kTofKept] - sTofBase[kTofKept];
            bool? on = ModOn("toweloutdoors");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 && kept > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "toweloutdoors force (switch " + (on == true ? "on" : "off") + "): " + sTofSim.FullName + ", " + sTofFacts
                + "; case seen and EA's true kept " + would + ", fix refused " + fixd + ", control kept " + kept + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kTofWould] = would; res["fixed_" + kTofRefused] = fixd; res["kept_" + kTofKept] = kept; res["errors_" + kTofErr] = err;
            return res;
        }
    }
}
