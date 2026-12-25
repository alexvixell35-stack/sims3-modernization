using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Agent
{
    // Forced repro blockedreplan-force (docs/12401), SIMULATED: nobody walks. {op: "trigger", who: "npc" | "household"} puts a test Sim
    // in the open, sets the walker (another test Sim, or the active Sim) on the same spot as if a walk had ended there, and makes the
    // calls of SimRoutingComponent.DoRoute in EA's order: who stands here, plan again with Sims as obstacles, who stands here.
    // {op: "read", who} gives the verdict line, {op: "undo"} cleans up. Run on a save that is not kept.
    public static partial class Handlers
    {
        static readonly List<SimDescription> sDbrSims = new List<SimDescription>();
        static readonly Dictionary<string, string> sDbrLines = new Dictionary<string, string>();

        static void RegisterForceBlockedReplan() { Dispatcher.Register("blockedreplan_force", ForceBlockedReplan); }

        static object ForceBlockedReplan(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read"), who = a.Str("who", "npc"), line;
            bool hh = who == "household";
            string name = hh ? "blockedreplanhh" : "blockedreplan";
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { DbrUndo(); res["undone"] = true; return res; }
            if (op == "read") { res["line"] = sDbrLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119640) throw new McpException("setup: ts3fixes counters missing or too short");
            int slot = hh ? 119624 : 119621, w0 = c[slot], f0 = c[slot + 1], e0 = c[slot + 2];
            bool control, good, bad, on = DbrSwitch(name);
            string text;
            try { text = DbrBody(hh, out control, out good, out bad); }
            finally { DbrUndo(); }
            int would = c[slot] - w0, done = c[slot + 1] - f0, errors = c[slot + 2] - e0;
            line = name + " force SIMULATED (switch " + (on ? "on" : "off") + "): " + text + "; controls " + (control ? "ok" : "failed") + "; would " + would + ", fixed " + done + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && done == 0 ? "BROKEN" : good && done > 0 ? "FIXED" : "NOBUG");
            sDbrLines[name] = line;
            res["line"] = line;
            return res;
        }

        static bool DbrSwitch(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("ShortcutOn", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (m != null) return (bool)m.Invoke(null, new object[] { name });
            }
            throw new McpException("setup: Ts3Fixes.Fixes.ShortcutOn not found (older ts3fixes package)");
        }

        static void DbrUndo()
        {
            foreach (SimDescription d in sDbrSims)
            {
                try { if (d.CreatedSim != null) d.CreatedSim.Destroy(); } catch (Exception) { }
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sDbrSims.Clear();
        }

        static Sim DbrMake(Household h, Vector3 at)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = CASAgeGenderFlags.Adult; s.Gender = CASAgeGenderFlags.Female;
            s.GivenName = "Made" + sDbrSims.Count; s.FamilyName = "Dbr";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sDbrSims.Add(d);
            h.Add(d);
            Sim sim = d.Instantiate(at);
            if (sim == null || sim.SimRoutingComponent == null) throw new McpException("setup: the test Sim did not come into the world");
            return sim;
        }

        // One pass of EA's block. planned = the new plan is good; taken = EA would walk it; clear = nobody stands at its end.
        static void DbrAsk(Sim walker, Sim there, Route r, out bool planned, out bool taken, out bool clear, out float dist)
        {
            if (r.IsPointObstructedBySim(walker.PositionOnFloor) != there.ObjectId) throw new McpException("setup: the game does not see the test Sim who stands on the spot");
            bool was = r.GetOption(Route.RouteOption.BlockedByPeople);
            r.SetOption(Route.RouteOption.BlockedByPeople, true);
            r.Replan();
            r.SetOption(Route.RouteOption.BlockedByPeople, was);
            planned = r.PlanResult.Succeeded();
            taken = planned && r.IsPointObstructedBySim(walker.PositionOnFloor) == ObjectGuid.InvalidObjectGuid;
            Vector3 goal = r.GetDestPoint();
            clear = planned && r.IsPointObstructedBySim(goal) == ObjectGuid.InvalidObjectGuid;
            dist = planned ? (goal - walker.PositionOnFloor).Length() : 0f;
        }

        static Route DbrRing(Sim walker, Vector3 middle)
        {
            Route r = walker.CreateRoute();
            RadialRangeDestination d = new RadialRangeDestination();
            d.mCenterPoint = middle; d.mfMinRadius = 1f; d.mfMaxRadius = 3f;
            r.AddDestination(d);
            return r;
        }

        static string DbrBody(bool hh, out bool control, out bool good, out bool bad)
        {
            Sim player = Sim.ActiveActor;
            if (player == null || !player.IsHuman || player.LotHome == null) throw new McpException("setup: no active human Sim with a home");
            if (hh && (player.IsRouting || player.HasExitReason())) throw new McpException("setup: the active Sim is walking or ending an order, try again");
            Household h = Household.Create();
            h.Name = "Dbr";
            Sim there = DbrMake(h, player.Position), walker = hh ? player : DbrMake(h, player.Position);
            TstgPlace(there, player.LotHome);
            Vector3 from = walker.Position, fwd = walker.ForwardVector;
            try
            {
                walker.SetPosition(there.Position);
                there.SimRoutingComponent.UpdateDynamicFootprint(there, true);
                bool planned, taken, clear, p2, t2, c2, again; float dist, d2;
                Route ring = DbrRing(walker, there.PositionOnFloor);
                DbrAsk(walker, there, ring, out planned, out taken, out clear, out dist);
                if (!planned || !clear) throw new McpException("setup: no free goal around the test Sim (planned " + planned + ", free " + clear + ")");
                // control 1: the same route once more in place keeps EA's answer, so EA's loop has an end
                DbrAsk(walker, there, ring, out p2, out again, out c2, out d2);
                // control 2: the taken spot is the only goal
                Route spot = walker.CreateRoute();
                PointDestination pd = new PointDestination();
                pd.mPoint = there.PositionOnFloor;
                spot.AddDestination(pd);
                DbrAsk(walker, there, spot, out p2, out t2, out c2, out d2);
                // control 3: a cancelled Sim (test Sim only)
                bool gone = false;
                if (!hh)
                {
                    walker.AddExitReason(ExitReason.Canceled);
                    DbrAsk(walker, there, DbrRing(walker, there.PositionOnFloor), out p2, out gone, out c2, out d2);
                }
                control = !again && !t2 && !gone;
                good = taken; bad = !taken;
                return "new goal " + dist.ToString("0.0") + " m away, nobody there, " + (taken ? "walked to" : "dropped") + "; same route again " + (again ? "walked" : "ended") + ", only goal taken " + (t2 ? "walked" : "ended")
                    + (hh ? "" : ", cancelled Sim " + (gone ? "walked" : "ended"));
            }
            finally
            {
                if (hh) { walker.SetPosition(from); walker.SetForward(fwd); }
            }
        }
    }
}
