using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // poolsafelatch_force (repro poolsafelatch-force, docs/2148): WaterSlide / DivingBoard.TestRoutabilitySafety stores one
    // Sim's route verdict for every Sim and stops asking after the sixth failure, until Build/Buy is left.
    //   {op: "setup"}   a diving board or water slide (one in the world, else a catalogue one put down near the active Sim
    //                   and destroyed by undo); its three cache fields are remembered.
    //   {op: "latch"}   the cache fields set to the state EA's own code leaves after six failed asks (not dirty, unsafe,
    //                   6 attempts), the counters taken, then EA's TestRoutabilitySafety(active Sim) once through a bind-ok
    //                   delegate (the hooked body): the fix sees the latch for the first time.
    //                   The repro then moves the sim clock two hours on (clock_hour), past the fix's 30 sim-minute hold.
    //   {op: "trigger"} EA's TestRoutabilitySafety(active Sim) once more; the answer and the cache fields after it are kept.
    //   {op: "read"}    line "poolsafelatch force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the deltas since latch.
    //                   BROKEN = still latched (6 attempts, not dirty) and would (28650) up; FIXED = asked again (28648 up:
    //                   EA planned afresh for this Sim, attempts back to 0 or 1).
    //   {op: "undo"}    the cache fields back to what setup found, a created object destroyed.
    public static partial class Handlers
    {
        const int kPsfqReask = 28648, kPsfqSafe = 28649, kPsfqWould = 28650, kPsfqErr = 28651, kPsfqLatched = 28652;
        delegate bool PsfqTestFn(Sim sim);
        static GameObject sPsfqFixture;
        static bool sPsfqCreated, sPsfqSaved, sPsfqOldDirty, sPsfqOldSafe;
        static int sPsfqOldTries;
        static string sPsfqFacts, sPsfqAfter;
        static int[] sPsfqBase, sPsfqEnd;

        static void RegisterForcePoolSafeLatch() { Dispatcher.Register("poolsafelatch_force", ForcePoolSafeLatch); }

        static FieldInfo PsfqField(string name)
        {
            FieldInfo f = sPsfqFixture.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new McpException("poolsafelatch_force: field " + name + " not found on " + sPsfqFixture.GetType().Name);
            return f;
        }

        static bool PsfqAsk(Sim sim)
        {
            MethodInfo m = sPsfqFixture.GetType().GetMethod("TestRoutabilitySafety", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Sim) }, null);
            if (m == null) throw new McpException("poolsafelatch_force: TestRoutabilitySafety(Sim) not found on " + sPsfqFixture.GetType().Name);
            PsfqTestFn fn = (PsfqTestFn)Delegate.CreateDelegate(typeof(PsfqTestFn), sPsfqFixture, m);  // bind-ok: the class's own (DeclaredOnly) non-virtual method; Invoke on the swapped body throws TargetException
            return fn(sim);
        }

        static object ForcePoolSafeLatch(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                bool restored = false, destroyed = false;
                if (sPsfqFixture != null && !sPsfqFixture.HasBeenDestroyed)
                {
                    if (sPsfqSaved)
                    {
                        PsfqField("mIsRouteSafeDirtyCache").SetValue(sPsfqFixture, sPsfqOldDirty);
                        PsfqField("mIsRouteSafe").SetValue(sPsfqFixture, sPsfqOldSafe);
                        PsfqField("mRouteAttempts").SetValue(sPsfqFixture, sPsfqOldTries);
                        restored = true;
                    }
                    if (sPsfqCreated) { sPsfqFixture.Destroy(); destroyed = true; }
                }
                sPsfqFixture = null; sPsfqCreated = false; sPsfqSaved = false; sPsfqBase = null; sPsfqEnd = null;
                u["fields_restored"] = restored; u["object_destroyed"] = destroyed;
                return u;
            }
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.HasBeenDestroyed || !sim.InWorld) throw new McpException("poolsafelatch_force: no active Sim in the world");
            if (op == "setup")
            {
                GameObject fixture = null;
                string how = "in the world";
                List<GameObject> found = WfxInWorld(typeof(DivingBoard), sim.LotCurrent);
                if (found.Count == 0) found = WfxInWorld(typeof(WaterSlide), sim.LotCurrent);
                if (found.Count > 0) fixture = found[0];
                bool created = false;
                if (fixture == null)
                {
                    string product;
                    fixture = WfxCreate(typeof(DivingBoard), new string[] { "diving", "divingboard" }, 400, out product);
                    if (fixture == null) fixture = WfxCreate(typeof(WaterSlide), new string[] { "slide", "waterslide" }, 400, out product);
                    if (fixture == null) throw new McpException("poolsafelatch_force: no diving board or water slide in the world or in the Buy catalogue");
                    Vector3 p = sim.Position, fwd = sim.ForwardVector;
                    if (!GlobalFunctions.FindGoodLocationNearby(fixture, ref p, ref fwd)) { fixture.Destroy(); throw new McpException("poolsafelatch_force: no spot near the Sim for " + product); }
                    fixture.SetPosition(p);
                    fixture.SetForward(fwd);
                    fixture.AddToWorld();
                    created = true;
                    how = "from the catalogue (" + product + ")";
                }
                sPsfqFixture = fixture; sPsfqCreated = created; sPsfqBase = null; sPsfqEnd = null;
                sPsfqOldDirty = (bool)PsfqField("mIsRouteSafeDirtyCache").GetValue(fixture);
                sPsfqOldSafe = (bool)PsfqField("mIsRouteSafe").GetValue(fixture);
                sPsfqOldTries = (int)PsfqField("mRouteAttempts").GetValue(fixture);
                sPsfqSaved = true;
                Lot lot = fixture.LotCurrent;
                sPsfqFacts = fixture.GetType().Name + " " + how + " on " + (lot == null ? "?" : lot.Name);
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["facts"] = sPsfqFacts; r0["cache_before"] = "dirty " + sPsfqOldDirty + ", safe " + sPsfqOldSafe + ", attempts " + sPsfqOldTries;
                return r0;
            }
            if (sPsfqFixture == null || sPsfqFixture.HasBeenDestroyed) throw new McpException("poolsafelatch_force: run op setup first");
            if (op == "latch")
            {
                PsfqField("mIsRouteSafeDirtyCache").SetValue(sPsfqFixture, false);
                PsfqField("mIsRouteSafe").SetValue(sPsfqFixture, false);
                PsfqField("mRouteAttempts").SetValue(sPsfqFixture, 6);
                sPsfqBase = (int[])WfxCounters(kPsfqLatched, "poolsafelatch_force").Clone();
                sPsfqEnd = null;
                bool r = PsfqAsk(sim);
                Dictionary<string, object> l = Util.Obj();
                l["answer"] = r; l["facts"] = sPsfqFacts;
                return l;
            }
            if (sPsfqBase == null) throw new McpException("poolsafelatch_force: run op latch first");
            if (op == "trigger")
            {
                bool r = PsfqAsk(sim);
                sPsfqEnd = (int[])WfxCounters(kPsfqLatched, "poolsafelatch_force").Clone();
                sPsfqAfter = "answer " + r + ", cache after: dirty " + PsfqField("mIsRouteSafeDirtyCache").GetValue(sPsfqFixture) + ", safe " + PsfqField("mIsRouteSafe").GetValue(sPsfqFixture)
                    + ", attempts " + PsfqField("mRouteAttempts").GetValue(sPsfqFixture);
                Dictionary<string, object> tr = Util.Obj();
                tr["after"] = sPsfqAfter;
                return tr;
            }
            if (op != "read") throw new McpException("poolsafelatch_force: op setup|latch|trigger|read|undo");
            if (sPsfqEnd == null) throw new McpException("poolsafelatch_force: run op trigger before read");
            int would = sPsfqEnd[kPsfqWould] - sPsfqBase[kPsfqWould], err = sPsfqEnd[kPsfqErr] - sPsfqBase[kPsfqErr], fixd = sPsfqEnd[kPsfqReask] - sPsfqBase[kPsfqReask];
            bool? on = ModOn("poolsafelatch");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "poolsafelatch force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + ", " + sPsfqFacts + ", latched unsafe then asked after the hold time: " + sPsfqAfter
                + "; would ask again " + would + ", asked again " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kPsfqWould] = would; res["fixed_" + kPsfqReask] = fixd; res["errors_" + kPsfqErr] = err;
            return res;
        }
    }
}
