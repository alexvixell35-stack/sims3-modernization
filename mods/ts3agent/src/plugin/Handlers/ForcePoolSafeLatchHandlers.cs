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
        const int kPsfReask = 28648, kPsfSafe = 28649, kPsfWould = 28650, kPsfErr = 28651, kPsfLatched = 28652;
        delegate bool PsfTestFn(Sim sim);
        static GameObject sPsfFixture;
        static bool sPsfCreated, sPsfSaved, sPsfOldDirty, sPsfOldSafe;
        static int sPsfOldTries;
        static string sPsfFacts, sPsfAfter;
        static int[] sPsfBase, sPsfEnd;

        static void RegisterForcePoolSafeLatch() { Dispatcher.Register("poolsafelatch_force", ForcePoolSafeLatch); }

        static FieldInfo PsfField(string name)
        {
            FieldInfo f = sPsfFixture.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new McpException("poolsafelatch_force: field " + name + " not found on " + sPsfFixture.GetType().Name);
            return f;
        }

        static bool PsfAsk(Sim sim)
        {
            MethodInfo m = sPsfFixture.GetType().GetMethod("TestRoutabilitySafety", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Sim) }, null);
            if (m == null) throw new McpException("poolsafelatch_force: TestRoutabilitySafety(Sim) not found on " + sPsfFixture.GetType().Name);
            PsfTestFn fn = (PsfTestFn)Delegate.CreateDelegate(typeof(PsfTestFn), sPsfFixture, m);  // bind-ok: the class's own (DeclaredOnly) non-virtual method; Invoke on the swapped body throws TargetException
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
                if (sPsfFixture != null && !sPsfFixture.HasBeenDestroyed)
                {
                    if (sPsfSaved)
                    {
                        PsfField("mIsRouteSafeDirtyCache").SetValue(sPsfFixture, sPsfOldDirty);
                        PsfField("mIsRouteSafe").SetValue(sPsfFixture, sPsfOldSafe);
                        PsfField("mRouteAttempts").SetValue(sPsfFixture, sPsfOldTries);
                        restored = true;
                    }
                    if (sPsfCreated) { sPsfFixture.Destroy(); destroyed = true; }
                }
                sPsfFixture = null; sPsfCreated = false; sPsfSaved = false; sPsfBase = null; sPsfEnd = null;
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
                sPsfFixture = fixture; sPsfCreated = created; sPsfBase = null; sPsfEnd = null;
                sPsfOldDirty = (bool)PsfField("mIsRouteSafeDirtyCache").GetValue(fixture);
                sPsfOldSafe = (bool)PsfField("mIsRouteSafe").GetValue(fixture);
                sPsfOldTries = (int)PsfField("mRouteAttempts").GetValue(fixture);
                sPsfSaved = true;
                Lot lot = fixture.LotCurrent;
                sPsfFacts = fixture.GetType().Name + " " + how + " on " + (lot == null ? "?" : lot.Name);
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["facts"] = sPsfFacts; r0["cache_before"] = "dirty " + sPsfOldDirty + ", safe " + sPsfOldSafe + ", attempts " + sPsfOldTries;
                return r0;
            }
            if (sPsfFixture == null || sPsfFixture.HasBeenDestroyed) throw new McpException("poolsafelatch_force: run op setup first");
            if (op == "latch")
            {
                PsfField("mIsRouteSafeDirtyCache").SetValue(sPsfFixture, false);
                PsfField("mIsRouteSafe").SetValue(sPsfFixture, false);
                PsfField("mRouteAttempts").SetValue(sPsfFixture, 6);
                sPsfBase = (int[])WfxCounters(kPsfLatched, "poolsafelatch_force").Clone();
                sPsfEnd = null;
                bool r = PsfAsk(sim);
                Dictionary<string, object> l = Util.Obj();
                l["answer"] = r; l["facts"] = sPsfFacts;
                return l;
            }
            if (sPsfBase == null) throw new McpException("poolsafelatch_force: run op latch first");
            if (op == "trigger")
            {
                bool r = PsfAsk(sim);
                sPsfEnd = (int[])WfxCounters(kPsfLatched, "poolsafelatch_force").Clone();
                sPsfAfter = "answer " + r + ", cache after: dirty " + PsfField("mIsRouteSafeDirtyCache").GetValue(sPsfFixture) + ", safe " + PsfField("mIsRouteSafe").GetValue(sPsfFixture)
                    + ", attempts " + PsfField("mRouteAttempts").GetValue(sPsfFixture);
                Dictionary<string, object> tr = Util.Obj();
                tr["after"] = sPsfAfter;
                return tr;
            }
            if (op != "read") throw new McpException("poolsafelatch_force: op setup|latch|trigger|read|undo");
            if (sPsfEnd == null) throw new McpException("poolsafelatch_force: run op trigger before read");
            int would = sPsfEnd[kPsfWould] - sPsfBase[kPsfWould], err = sPsfEnd[kPsfErr] - sPsfBase[kPsfErr], fixd = sPsfEnd[kPsfReask] - sPsfBase[kPsfReask];
            bool? on = ModOn("poolsafelatch");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "poolsafelatch force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + ", " + sPsfFacts + ", latched unsafe then asked after the hold time: " + sPsfAfter
                + "; would ask again " + would + ", asked again " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kPsfWould] = would; res["fixed_" + kPsfReask] = fixd; res["errors_" + kPsfErr] = err;
            return res;
        }
    }
}
