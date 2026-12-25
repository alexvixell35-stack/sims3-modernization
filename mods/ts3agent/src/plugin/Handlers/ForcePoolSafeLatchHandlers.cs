using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // poolsafelatch_force (repro poolsafelatch-force, docs/2148): WaterSlide / DivingBoard.TestRoutabilitySafety stores one
    // Sim's route verdict for every Sim and stops asking after the sixth failure, until Build/Buy is left.
    //   {op: "setup"}   a diving board or water slide (one in the world, else a catalogue one put down near the active Sim
    //                   and destroyed by undo); its three cache fields are remembered.
    //   {op: "run"}     one command, SIMULATED, nothing walks and the clock is not moved: the cache fields set to the state
    //                   EA's own code leaves after six failed asks (not dirty, unsafe, 6 attempts), EA's
    //                   TestRoutabilitySafety(active Sim) once through a bind-ok delegate (the hooked body): the fix sees
    //                   the latch. Then the fix's own note of when it saw it is set two sim-hours back (past the 30
    //                   sim-minute hold) and EA's method is asked once more. The cache fields are put back at once.
    //                   line "poolsafelatch force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the deltas.
    //                   BROKEN = still latched (6 attempts, not dirty, unsafe) and would (28650) up; FIXED = asked again
    //                   (28648 up) and the old latch is gone: EA planned afresh for this Sim.
    //   {op: "undo"}    the cache fields back to what setup found, a created object destroyed.
    public static partial class Handlers
    {
        const int kPsfqReask = 28648, kPsfqSafe = 28649, kPsfqWould = 28650, kPsfqErr = 28651, kPsfqLatched = 28652;
        delegate bool PsfqTestFn(Sim sim);
        static GameObject sPsfqFixture;
        static bool sPsfqCreated, sPsfqSaved, sPsfqOldDirty, sPsfqOldSafe;
        static int sPsfqOldTries;
        static string sPsfqFacts;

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
                sPsfqFixture = null; sPsfqCreated = false; sPsfqSaved = false;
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
                sPsfqFixture = fixture; sPsfqCreated = created;
                sPsfqOldDirty = (bool)PsfqField("mIsRouteSafeDirtyCache").GetValue(fixture);
                sPsfqOldSafe = (bool)PsfqField("mIsRouteSafe").GetValue(fixture);
                sPsfqOldTries = (int)PsfqField("mRouteAttempts").GetValue(fixture);
                sPsfqSaved = true;
                Lot lot = fixture.LotCurrent;
                sPsfqFacts = fixture.GetType().Name + " " + how + " on " + (lot == null ? "?" : lot.Name);
                Dictionary<string, object> r0 = Util.Obj();
                r0["facts"] = sPsfqFacts; r0["cache_before"] = "dirty " + sPsfqOldDirty + ", safe " + sPsfqOldSafe + ", attempts " + sPsfqOldTries;
                return r0;
            }
            if (sPsfqFixture == null || sPsfqFixture.HasBeenDestroyed) throw new McpException("poolsafelatch_force: run op setup first");
            if (op != "run") throw new McpException("poolsafelatch_force: op setup|run|undo");
            Type fixes = FindType("Ts3Fixes.Fixes");
            FieldInfo noteField = fixes == null ? null : fixes.GetField("sPslLatch", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            Dictionary<ulong, long> notes = noteField == null ? null : noteField.GetValue(null) as Dictionary<ulong, long>;
            if (notes == null) throw new McpException("poolsafelatch_force: the fix's latch table (sPslLatch) was not found");
            ulong id = sPsfqFixture.ObjectId.Value;
            bool first, again, dirty, safe;
            int tries;
            int[] start, end;
            try
            {
                notes.Remove(id);
                PsfqField("mIsRouteSafeDirtyCache").SetValue(sPsfqFixture, false);
                PsfqField("mIsRouteSafe").SetValue(sPsfqFixture, false);
                PsfqField("mRouteAttempts").SetValue(sPsfqFixture, 6);
                start = (int[])WfxCounters(kPsfqLatched, "poolsafelatch_force").Clone();
                first = PsfqAsk(sim);
                long seen;
                if (!notes.TryGetValue(id, out seen)) throw new McpException("poolsafelatch_force: the fix did not note the latch on the first ask (hook not entered)");
                notes[id] = seen - SimClock.ConvertToTicks(2f, TimeUnit.Hours);
                again = PsfqAsk(sim);
                end = (int[])WfxCounters(kPsfqLatched, "poolsafelatch_force").Clone();
                dirty = (bool)PsfqField("mIsRouteSafeDirtyCache").GetValue(sPsfqFixture);
                safe = (bool)PsfqField("mIsRouteSafe").GetValue(sPsfqFixture);
                tries = (int)PsfqField("mRouteAttempts").GetValue(sPsfqFixture);
            }
            finally
            {
                PsfqField("mIsRouteSafeDirtyCache").SetValue(sPsfqFixture, sPsfqOldDirty);
                PsfqField("mIsRouteSafe").SetValue(sPsfqFixture, sPsfqOldSafe);
                PsfqField("mRouteAttempts").SetValue(sPsfqFixture, sPsfqOldTries);
                notes.Remove(id);
            }
            int would = end[kPsfqWould] - start[kPsfqWould], err = end[kPsfqErr] - start[kPsfqErr], fixd = end[kPsfqReask] - start[kPsfqReask];
            bool? on = ModOn("poolsafelatch");
            bool latched = !dirty && !safe && tries >= 6;
            string verdict = err > 0 || first ? "NOBUG" : latched && !again && would > 0 && fixd == 0 ? "BROKEN" : !latched && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "poolsafelatch force (switch " + (on == true ? "on" : "off") + "): SIMULATED, " + sPsfqFacts + ", latched unsafe then asked after the hold time: answer " + again
                + ", cache after: dirty " + dirty + ", safe " + safe + ", attempts " + tries + "; would ask again " + would + ", asked again " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kPsfqWould] = would; res["fixed_" + kPsfqReask] = fixd; res["errors_" + kPsfqErr] = err;
            return res;
        }
    }
}
