using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // vehplayerflag_force (repro vehplayerflag-force, docs/3800): a car keeps EA's native player-object flag after its last
    // active-household rider leaves while that rider no longer counts as active (no Sim selected, or a household switch).
    //   {op: "setup"}   picks a parked owned car (CarOwnable, in the world, nobody in it), the selected Sim A and an NPC Sim B.
    //   {op: "trigger"} EA's own Car.AddToVehiclePassenger for B, then for A (OnSimAddedToCar sets the flag: A is the first
    //                   active rider); then PlumbBob.SelectActor(null) (the state travel, Edit Town or a dead selected Sim
    //                   leave), EA's Car.ReleaseSim(A) (A no longer counts: EA's count is 0 before and after, so EA keeps
    //                   the flag), A selected again, B taken out with EA's ReleaseSimRef (B keeps the car from being released).
    //                   Nobody moves: only the car's rider lists change. Counters are taken around ReleaseSim only.
    //   {op: "read"}    "vehplayerflag force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the deltas.
    //   {op: "undo"}    clears the car's flag (EA's Route.SetIsPlayerObject false) and empties its rider lists if needed.
    public static partial class Handlers
    {
        static void RegisterForceVehPlayerFlag() { Dispatcher.Register("vehplayerflag_force", ForceVehPlayerFlag); }

        static CarOwnable sVpfCar;
        static Sim sVpfA, sVpfB;
        static int[] sVpfBase, sVpfAfter;
        const int kVpfWouldA = 36400, kVpfFixedA = 36401, kVpfErrA = 36402;
        const BindingFlags kVpfAll = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static int[] VpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kVpfErrA) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        delegate Slot VpfAddFn(Sim a);
        delegate void VpfReleaseFn(Sim s, bool immediate);

        // EA's protected Car methods through a delegate bound to the concrete override: ReleaseSim is hooked by vehplayerflag,
        // and MethodInfo.Invoke on a hooked method throws TargetException (12-22 load)
        static MethodInfo VpfMethod(object o, string m)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                MethodInfo mi = t.GetMethod(m, kVpfAll | BindingFlags.DeclaredOnly);
                if (mi != null && !mi.IsAbstract) return mi;
            }
            throw new McpException("vehplayerflag_force: no method " + m + " on " + o.GetType().Name);
        }

        static void VpfAdd(Vehicle car, Sim s) { ((VpfAddFn)Delegate.CreateDelegate(typeof(VpfAddFn), car, VpfMethod(car, "AddToVehiclePassenger")))(s); } // bind-ok: Car.AddToVehiclePassenger is a concrete override
        static void VpfRelease(Vehicle car, Sim s, bool immediate) { ((VpfReleaseFn)Delegate.CreateDelegate(typeof(VpfReleaseFn), car, VpfMethod(car, "ReleaseSim")))(s, immediate); } // bind-ok: Car.ReleaseSim is a concrete override

        static object ForceVehPlayerFlag(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                VpfUndo();
                Sim sel = PlumbBob.SelectedActor;
                if (sel == null || sel.Household == null) throw new McpException("vehplayerflag_force: no selected Sim");
                CarOwnable car = null;
                foreach (CarOwnable c in Sims3.Gameplay.Queries.GetObjects<CarOwnable>())
                    if (c != null && !c.HasBeenDestroyed && c.InWorld && c.Driver == null && c.Passengers.Length == 0 && c.ActorsUsingMe.Count == 0) { car = c; break; }
                Sim npc = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.Household != sel.Household && !s.IsSelectable) { npc = s; break; }
                if (car == null || npc == null) throw new McpException("vehplayerflag_force: need a parked owned car with nobody in it and an NPC Sim in the world");
                sVpfCar = car; sVpfA = sel; sVpfB = npc;
                sVpfBase = (int[])VpfCounters().Clone(); sVpfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["car"] = car.GetType().Name; r["a"] = sel.FullName; r["b"] = npc.FullName;
                return r;
            }
            if (op == "undo") { bool had = sVpfCar != null; VpfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sVpfCar == null || sVpfBase == null) throw new McpException("vehplayerflag_force: run op setup first");
            if (op == "trigger")
            {
                VpfAdd(sVpfCar, sVpfB);
                VpfAdd(sVpfCar, sVpfA);
                Sim prev = PlumbBob.SelectedActor;
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                Util.SelectGuard(prev, a);
                PlumbBob.SelectActor(null);
                try
                {
                    sVpfBase = (int[])VpfCounters().Clone();
                    VpfRelease(sVpfCar, sVpfA, true);
                    sVpfAfter = (int[])VpfCounters().Clone();
                }
                finally
                {
                    // A is selected again even when the release threw: a lost selection ends the household for every later repro
                    if (Array.IndexOf(sVpfCar.Passengers, sVpfA) >= 0) try { sVpfCar.ReleaseSimRef(sVpfA); } catch (Exception) { }
                    PlumbBob.ForceSelectActor(prev); // forced: with no active household IsSelectable is false and SelectActor refuses
                }
                sVpfCar.ReleaseSimRef(sVpfB);
                Dictionary<string, object> t = Util.Obj();
                t["riders_after"] = sVpfCar.Passengers.Length + (sVpfCar.Driver != null ? 1 : 0);
                return t;
            }
            if (op != "read") throw new McpException("vehplayerflag_force: op setup|trigger|read|undo");
            if (sVpfAfter == null) throw new McpException("vehplayerflag_force: run op trigger before read");
            int would = sVpfAfter[kVpfWouldA] - sVpfBase[kVpfWouldA], fixd = sVpfAfter[kVpfFixedA] - sVpfBase[kVpfFixedA], err = sVpfAfter[kVpfErrA] - sVpfBase[kVpfErrA];
            bool? on = ModOn("vehplayerflag");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "vehplayerflag force (switch " + (on == true ? "on" : "off") + "): " + sVpfCar.GetType().Name + ", " + sVpfA.FullName
                + " (selected) released with no Sim selected, NPC " + sVpfB.FullName + " still riding; stale flag kept " + would
                + ", cleared " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_36400"] = would; res["fixed_36401"] = fixd; res["errors_36402"] = err;
            return res;
        }

        static void VpfUndo()
        {
            try
            {
                if (sVpfCar != null && !sVpfCar.HasBeenDestroyed)
                {
                    if (sVpfA != null && Array.IndexOf(sVpfCar.Passengers, sVpfA) >= 0) sVpfCar.ReleaseSimRef(sVpfA);
                    if (sVpfB != null && Array.IndexOf(sVpfCar.Passengers, sVpfB) >= 0) sVpfCar.ReleaseSimRef(sVpfB);
                    Route.SetIsPlayerObject(sVpfCar.ObjectId, false);
                }
            }
            finally { sVpfCar = null; sVpfA = null; sVpfB = null; }
        }
    }
}
