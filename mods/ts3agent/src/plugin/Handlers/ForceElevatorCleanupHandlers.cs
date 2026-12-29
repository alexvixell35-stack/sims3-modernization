using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.SimIFace;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Agent
{
    // owelevride_force (repro owelevride-force, docs/2999): NRaas Overwatch's nightly elevator cleanup, twice. A Sim of the town has one elevator door on
    // its way, another door nobody is at is left half open. The Sim must stay on its way in the first pass, the other door must be reset, and in the
    // second pass, where the same Sim is still at the same door, that door is reset as well.
    //   {op: "run"}    sets it up and runs both passes
    //   {op: "read"}   the result
    public static partial class Handlers
    {
        delegate object EcCheck(string what);
        static string sEcText, sEcError;

        static void RegisterForceElevatorCleanup() { Dispatcher.Register("owelevride_force", ForceElevatorCleanup); }

        static bool EcAt(ElevatorDoors d, Sim s) { return d.RoutingReferenceList != null && d.RoutingReferenceList.Contains(s); }

        static void EcPass(EcCheck check)
        {
            check("run");  // Overwatch's own alarm
            Simulator.Sleep(30u);
        }

        static void EcRun()
        {
            EcCheck check = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) check = (EcCheck)Delegate.CreateDelegate(typeof(EcCheck), t.GetMethod("OwElevIdleCheck", BindingFlags.Static | BindingFlags.Public));
            }
            FieldInfo moving = typeof(ElevatorDoors).GetField("mIsAnimating", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (check == null || moving == null) { sEcError = "OwElevIdleCheck or ElevatorDoors.mIsAnimating not found"; return; }
            ElevatorDoors used = null, free = null;
            int doors = 0, busy = 0;
            foreach (ElevatorDoors d in Queries.GetObjects<ElevatorDoors>())
            {
                doors++;
                if (d.ActorsUsingMe.Count + d.ReferenceList.Count + (d.RoutingReferenceList == null ? 0 : d.RoutingReferenceList.Count) > 0) { busy++; continue; }
                if (used == null) used = d;
                else if (free == null && d.LotCurrent != used.LotCurrent) free = d;
            }
            Sim sim = null;
            foreach (Sim s in Queries.GetObjects<Sim>()) if (!s.IsSelectable && s.InWorld && !s.IsRouting && s.Parent == null) { sim = s; break; }
            if (free == null || sim == null) { sEcError = "needs two buildings with an elevator and a Sim of the town (" + doors + " doors)"; return; }
            used.AddToRoutingReferenceList(sim);
            moving.SetValue(free, true);
            EcPass(check);
            bool kept = EcAt(used, sim), cleaned = !(bool)moving.GetValue(free);
            EcPass(check);
            bool gone = !EcAt(used, sim);
            if (!gone) used.RemoveFromRoutingReferenceList(sim);
            sEcText = doors + " doors, " + busy + " with Sims at them; first night: the Sim " + (kept ? "goes on" : "is reset with the door")
                + ", the free door is reset " + cleaned + "; second night: the same Sim still there is reset " + gone + "; verdict: " + (!cleaned || !gone ? "WRONG" : kept ? "FIXED" : "BROKEN");
        }

        static object ForceElevatorCleanup(Args a)
        {
            RequireLive();
            if (a.Str("op") == "run")
            {
                sEcText = sEcError = null;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try { EcRun(); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sEcError = DescribeError(e); }
                }));
                return "started";
            }
            if (sEcError != null) throw new McpException(sEcError);
            if (sEcText == null) throw new McpException("not ready yet");
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["line"] = "owelevride force (switch " + (ModOn("owelevride") == true ? "on" : "off") + "): " + sEcText;
            return r;
        }
    }
}
