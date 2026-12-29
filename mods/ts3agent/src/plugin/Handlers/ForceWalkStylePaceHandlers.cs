using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Agent
{
    // walkstylepace_force (repro walkstylepace-force, docs/2998): "how does this Sim walk?", EA's own method, asked 100 times for a planned route of up to
    // 12 Sims of the town who are far from the household and the camera, and of a household Sim. When a Sim is told to run, the answer must be
    // EA's at once.
    //   {op: "run"}    plans the routes and asks
    //   {op: "read"}   the result
    public static partial class Handlers
    {
        static string sWpText, sWpError;

        static void RegisterForceWalkStylePace() { Dispatcher.Register("walkstylepace_force", ForceWalkStylePace); }

        static Route WpRoute(Sim s)
        {
            Route r = s.CreateRoute();
            r.PlanToPointRadialRange(s.Position, 3f, 9f);
            return r.PlanResult.Succeeded() ? r : null;
        }

        static float WpAsk(Sim s, Route r)
        {
            SimWalkStyleRules rules = new SimWalkStyleRules(s);
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int i = 0; i < 100; i++) rules.GetAdjustedWalkStyleForRoute(r);
            float us = w.GetElapsedTimeFloat() / 100f;
            w.Dispose();
            return us;
        }

        static void WpRun()
        {
            Sim me = Sim.ActiveActor;
            Route mine = WpRoute(me);
            if (mine == null) { sWpError = "no route for the household Sim"; return; }
            Vector3 cam = CameraController.GetPosition();
            Dictionary<string, bool> sw = (Dictionary<string, bool>)AppDomain.CurrentDomain.GetData("ts3fixes.switches");
            bool on = ModOn("walkstylepace") == true;
            int far = 0, late = 0;
            float us = 0f;
            foreach (Sim s in Queries.GetObjects<Sim>())
            {
                if (far == 12) break;
                if (s.IsSelectable || !s.InWorld || (s.Position - me.Position).Length() < 150f || (s.Position - cam).Length() < 150f) continue;
                Route r = WpRoute(s);
                if (r == null) continue;
                far++;
                us += WpAsk(s, r);
                if (s.SimWalkStyle != Sim.WalkStyle.AutoSelect) continue;
                s.RequestWalkStyle(Sim.WalkStyle.Run);
                Sim.WalkStyle told = new SimWalkStyleRules(s).GetAdjustedWalkStyleForRoute(r), ea = told;
                if (on)  // robots and tired Sims do not run: EA's own answer counts
                {
                    sw["walkstylepace"] = false; Util.SwitchesChanged();
                    try { ea = new SimWalkStyleRules(s).GetAdjustedWalkStyleForRoute(r); }
                    finally { sw["walkstylepace"] = true; Util.SwitchesChanged(); }
                }
                s.UnrequestWalkStyle(Sim.WalkStyle.Run);
                if (told != ea) late++;
            }
            if (far < 5) { sWpError = "only " + far + " Sims far away with a route"; return; }
            float home = WpAsk(me, mine);
            us /= far;
            sWpText = far + " Sims far away: " + us.ToString("0.0") + " us per answer, another answer than EA when told to run " + late + "; household Sim " + home.ToString("0.0")
                + " us; verdict: " + (late > 0 ? "WRONG ANSWER" : us > home / 3f ? "BROKEN" : "FIXED");
        }

        static object ForceWalkStylePace(Args a)
        {
            RequireLive();
            if (a.Str("op") == "run")
            {
                sWpText = sWpError = null;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try { WpRun(); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sWpError = DescribeError(e); }
                }));
                return "started";
            }
            if (sWpError != null) throw new McpException(sWpError);
            if (sWpText == null) throw new McpException("not asked yet");
            Dictionary<string, object> r2 = new Dictionary<string, object>();
            r2["line"] = "walkstylepace force (switch " + (ModOn("walkstylepace") == true ? "on" : "off") + "): " + sWpText;
            return r2;
        }
    }
}
