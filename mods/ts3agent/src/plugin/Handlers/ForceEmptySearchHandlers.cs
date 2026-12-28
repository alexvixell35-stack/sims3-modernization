using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // emptysearch_force (repro emptysearch-force, docs/2972): do idle Sims search for an action again and again with nothing changed?
    //   {op: "run"}    counts the action searches of the town for 90 sim-minutes: all, those that found nothing, and those that found nothing
    //                  again although the Sim did nothing in between. Run it with the switch off first: that count is what "on" is compared with
    //   {op: "read"}   the result
    public static partial class Handlers
    {
        static Dictionary<string, object> sEsf;
        static float sEsfAgain, sEsfFound;  // per sim-hour, with the switch off

        static void RegisterForceEmptySearch() { Dispatcher.Register("emptysearch_force", ForceEmptySearch); }

        static void EsfRun(Dictionary<string, object> r)
        {
            Type fixes = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) fixes = fixes ?? asm.GetType("Ts3Fixes.Fixes", false);
            long[] n = (long[])fixes.GetField("sNpwN", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            bool on = ModOn("nopickwait") == true;
            Simulator.Sleep(300u);  // searches that wait from before
            long[] was = (long[])n.Clone();
            DateAndTime t0 = SimClock.CurrentTime();
            for (int i = 0; i < 20000 && SimClock.ElapsedTime(TimeUnit.Minutes, t0) < 90f; i++) Simulator.Sleep(30u);
            float h = SimClock.ElapsedTime(TimeUnit.Hours, t0);
            float all = (n[0] - was[0]) / h, found = (n[0] - was[0] - n[1] + was[1]) / h, again = (n[2] - was[2]) / h;
            r["line"] = LotManager.Actors.Count + " Sims, " + h.ToString("F2") + " sim-hours; searches an hour " + all.ToString("F0") + ", that found something " + found.ToString("F0")
                + ", that found nothing again with nothing done in between " + again.ToString("F0") + "; asks refused " + (n[3] - was[3]);
            if (!on)
            {
                sEsfAgain = again; sEsfFound = found;
                if (again < all * 0.25f) throw new McpException("too few repeated searches to judge: " + r["line"]);
                r["ok"] = false;
                return;
            }
            if (sEsfAgain <= 0f) throw new McpException("run it with the switch off first");
            if (found < sEsfFound * 0.6f) throw new McpException("fewer searches found something: " + r["line"]);
            r["ok"] = again < sEsfAgain * 0.5f;
        }

        static object ForceEmptySearch(Args a)
        {
            if (a.Str("op", "read") == "run")
            {
                RequireLive();
                if (sEsf != null && !sEsf.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sEsf = Util.Obj();
                RunAsync("emptysearch_force", delegate
                {
                    try { EsfRun(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sEsf == null) throw new McpException("not started");
            if (!sEsf.ContainsKey("done")) throw new McpException("still running");
            if (sEsf.ContainsKey("error")) throw new McpException((string)sEsf["error"]);
            return "nopickwait force (switch " + (ModOn("nopickwait") == true ? "on" : "off") + "): " + sEsf["line"] + "; verdict: " + ((bool)sEsf["ok"] ? "FIXED" : "BROKEN");
        }
    }
}
