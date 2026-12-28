using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // hotlookups_force (repro hotlookups-force, docs/2107): four EA functions that run all the time, same answers with less work?
    //   {op: "run"}    asks the parent and the lot of every Sim and of the objects around them, and compares with the way EA asks; times both;
    //                  starts 40 timers of 6 seconds; then lets the town live for 20 seconds and compares the start flags of the walks
    //   {op: "read"}   the result, one line per switch
    public static partial class Handlers
    {
        delegate RouteStartFlags HlfFlagsFn();
        static Dictionary<string, object> sHlf;

        static void RegisterForceHotLookups() { Dispatcher.Register("hotlookups_force", ForceHotLookups); }

        static GameObject HlfParent(GameObject o) { return GameObject.GetObject(Sims3.SimIFace.Slots.GetParentId(o.ObjectId)); }

        static Lot HlfLot(GameObject o)  // GameObject.LotCurrent as EA wrote it
        {
            for (GameObject up = HlfParent(o); up != null; up = HlfParent(o))
            {
                if (o is Sim) return o.InternalLotCurrent;
                o = up;
            }
            return o.InternalLotCurrent;
        }

        static void HlfSwitch(string n, bool on)
        {
            ((Dictionary<string, bool>)AppDomain.CurrentDomain.GetData("ts3fixes.switches"))[n] = on;
            Util.SwitchesChanged();
        }

        // the walk that this Sim does now: the same start flags with the switch off and on?
        static bool HlfSameFlags(Sim s, bool on, int[] c, ref int asked, ref int mine)
        {
            FollowRouteAction walk = s.RoutingComponent == null ? null : s.RoutingComponent.GetCurrentRouteAction() as FollowRouteAction;
            // the action has no route any more once the walk is over
            if (walk == null || typeof(FollowRouteAction).GetField("mRoute", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(walk) == null) return true;
            MethodInfo m = typeof(FollowRouteAction).GetMethod("GetDefaultRouteStartFlags", BindingFlags.Instance | BindingFlags.NonPublic);
            HlfFlagsFn flags = (HlfFlagsFn)Delegate.CreateDelegate(typeof(HlfFlagsFn), walk, m);  // bind-ok: EA's method, swapped or not
            try
            {
                HlfSwitch("routepeekonce", false);
                RouteStartFlags ea = flags();
                HlfSwitch("routepeekonce", true);
                asked++;
                int before = c[63016];
                bool same = flags() == ea;
                mine += c[63016] - before;
                return same;
            }
            finally { HlfSwitch("routepeekonce", on); }
        }

        static void HlfRun(Dictionary<string, object> r)
        {
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            bool peekOn = ModOn("routepeekonce") == true;
            List<GameObject> all = new List<GameObject>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                all.Add(s);
                if (s.Inventory != null) foreach (GameObject o in s.Inventory.FindAll<GameObject>(false)) all.Add(o);
            }
            all.AddRange(Household.ActiveHousehold.LotHome.GetObjects<GameObject>());
            int wrong = 0, withParent = 0, sims = 0, before = c[63015];
            foreach (GameObject o in all)
            {
                if (!ReferenceEquals(o.Parent, HlfParent(o)) || !ReferenceEquals(o.LotCurrent, HlfLot(o))) wrong++;
                if (o.Parent != null) withParent++;
                if (o is Sim) sims++;
            }
            r["objects"] = all.Count + " (" + sims + " Sims, " + withParent + " with a parent), other answers: " + wrong;
            r["parent"] = wrong == 0 && sims != 0 && c[63015] - before >= sims;

            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            float t0 = w.GetElapsedTimeFloat();
            for (int i = 0; i < 20; i++) foreach (GameObject o in all) HlfLot(o);
            float t1 = w.GetElapsedTimeFloat();
            for (int i = 0; i < 20; i++) foreach (GameObject o in all) { Lot l = o.LotCurrent; }
            float t2 = w.GetElapsedTimeFloat();
            r["time per LotCurrent"] = "EA's way " + ((t1 - t0) / (20 * all.Count)).ToString("F2") + " us, now " + ((t2 - t1) / (20 * all.Count)).ToString("F2") + " us";

            List<float> fired = new List<float>();
            StopWatch sec = StopWatch.Create(StopWatch.TickStyles.Seconds);
            sec.Start();
            for (int i = 0; i < 40; i++)
                Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(delegate { fired.Add(sec.GetElapsedTimeFloat()); }, StopWatch.TickStyles.Seconds, 6f, true, true));
            int skipped = c[63018], peeks = c[63016], clears = c[63017], asked = 0, mine = 0, other = 0;
            while (sec.GetElapsedTimeFloat() < 20f)
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (!HlfSameFlags(s, peekOn, c, ref asked, ref mine)) other++;
                Ticks(10);
            }
            float first = 999f, last = 0f;
            foreach (float f in fired) { first = Math.Min(first, f); last = Math.Max(last, f); }
            bool inTime = fired.Count == 40 && first >= 6f && last < 7f;
            r["timers"] = fired.Count + " of 40 timers of 6 s went off after " + first.ToString("F2") + " to " + last.ToString("F2") + " s, ticks skipped " + (c[63018] - skipped);
            r["walks"] = asked + " walks asked with the switch off and on (" + mine + " with more than one part), other start flags: " + other;
            r["counted"] = "actions not built " + (c[63016] - peeks - mine) + ", empty clears " + (c[63017] - clears);
            r["peek"] = asked != 0 && other == 0 && c[63016] - peeks > mine;
            r["clear"] = c[63017] > clears;
            r["timer"] = inTime && c[63018] > skipped;
        }

        static string HlfLine(string name, string key)
        {
            return name + " force (switch " + (ModOn(name) == true ? "on" : "off") + "); verdict: " + ((bool)sHlf[key] ? "FIXED" : "BROKEN");
        }

        static object ForceHotLookups(Args a)
        {
            if (a.Str("op", "read") == "run")
            {
                RequireLive();
                if (sHlf != null && !sHlf.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sHlf = Util.Obj();
                RunAsync("hotlookups_force", delegate
                {
                    try { HlfRun(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sHlf == null) throw new McpException("not started");
            if (!sHlf.ContainsKey("done")) throw new McpException("still running");
            if (sHlf.ContainsKey("error")) throw new McpException((string)sHlf["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (KeyValuePair<string, object> k in sHlf) if (k.Value is string) o[k.Key] = k.Value;
            o["1"] = HlfLine("parentfast", "parent");
            o["2"] = HlfLine("routepeekonce", "peek");
            o["3"] = HlfLine("overlayempty", "clear");
            o["4"] = HlfLine("noticewait", "timer");
            return o;
        }
    }
}
