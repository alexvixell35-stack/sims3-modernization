using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // askless_force (repro askless-force, docs/2986). Asks Camera.GetClosestVisibleLot, MinorPet.CanSpawnMoreMinorPetsInWorld and
    // Wildflower.CanSpawnWildflowers many times, with the switches off and as the repro set them, and compares the time and the answers.
    // The two spawn limits are set to 1 for the test, so that the town is full, and put back.
    //   {op: "run"}    does it
    //   {op: "read"}   BROKEN = every answer costs as much as EA's, FIXED = less than half of it, with the same answers
    public static partial class Handlers
    {
        delegate Lot AskfLot(Lot home, ref Vector3 at);
        delegate bool AskfOne(int i);
        static Dictionary<string, object> sAskf;

        static void RegisterForceAskLess() { Dispatcher.Register("askless_force", ForceAskLess); }

        static void AskfSwitch(string name, bool on)
        {
            ((Dictionary<string, bool>)AppDomain.CurrentDomain.GetData("ts3fixes.switches"))[name] = on;
            Util.SwitchesChanged();
        }

        // microseconds a question; wrong = answers that are not "one" (true = as expected)
        static double AskfCost(int times, AskfOne one, ref int wrong)
        {
            Simulator.Sleep(0u);
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int i = 0; i < times; i++) if (!one(i)) wrong++;
            double us = (double)w.GetElapsedTime() / times;
            w.Dispose();
            return us;
        }

        static bool AskfCompare(Dictionary<string, object> r, string what, string sw, int times, AskfOne one)
        {
            bool state = ModOn(sw) == true;
            int wrong = 0;
            double ea, now;
            AskfSwitch(sw, false);
            try { ea = AskfCost(times, one, ref wrong); }
            finally { AskfSwitch(sw, state); }
            now = AskfCost(times, one, ref wrong);
            r[what] = "EA " + ea.ToString("F0") + " us a question, now " + now.ToString("F0") + " us, " + wrong + " wrong answers";
            if (wrong > 0) throw new McpException(what + ": " + r[what]);
            return now < ea / 2;
        }

        static object ForceAskLess(Args a)
        {
            RequireLive();
            if (a.Str("op", "read") == "run")
            {
                if (sAskf != null && !sAskf.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sAskf = Util.Obj();
                RunAsync("askless_force", delegate
                {
                    int flowers = Wildflower.kMaxWildflowersInWorld;
                    int[] pets = MinorPet.kMinorPetsAllowedInWildNonEP5Worlds;
                    try
                    {
                        // an own camera script object: it is never added to the simulator, so nothing but this test asks it
                        const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                        Camera cam = new Camera();
                        AskfLot ask = (AskfLot)Delegate.CreateDelegate(typeof(AskfLot), cam, typeof(Camera).GetMethod("GetClosestVisibleLot", any));  // bind-ok: EA's method, swapped or not
                        FieldInfo last = typeof(Camera).GetField("mPreviousTarget", any);
                        Lot home = Util.ActiveSim().LotHome, there = LotManager.ActiveLot;
                        if (there == null || there.IsWorldLot) throw new McpException("setup: the camera is not at a lot");
                        Vector3 mid = there.GetCenterPosition();
                        bool lot = AskfCompare(r, "lot under the camera", "camlotpace", 100, delegate(int i)
                        {
                            Vector3 at = mid + new Vector3(0.05f * i, 0f, 0f);
                            return ask(home, ref at) == there;
                        });

                        // far away at once, and at the same place once the 200 ms are over: the game's own answer
                        bool on = ModOn("camlotpace") == true;
                        Lot far = null, got = null;
                        Vector3 p = mid;
                        foreach (Lot l in LotManager.AllLots)
                        {
                            p = l.GetCenterPosition();
                            if ((p - mid).Length() < 100f) continue;
                            AskfSwitch("camlotpace", false);
                            far = ask(home, ref p);
                            AskfSwitch("camlotpace", on);
                            if (far == null || far == there) continue;
                            Vector3 q = mid;
                            ask(home, ref q);  // an answer that could be kept
                            got = ask(home, ref p);
                            break;
                        }
                        if (far == null || far == there) throw new McpException("setup: no other lot far away");
                        if (got != far) throw new McpException("the camera jumped to " + far.Name + " and got another lot");
                        p = mid; ask(home, ref p);
                        bool kept = false;
                        if (on)
                        {
                            last.SetValue(cam, mid);
                            ask(home, ref p);
                            kept = (Vector3)last.GetValue(cam) != mid;
                            if (!kept) throw new McpException("a kept answer must make the camera ask again on its next pass");
                            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Milliseconds);
                            w.Start();
                            while (w.GetElapsedTime() < 300) Simulator.Sleep(0u);
                            w.Dispose();
                            last.SetValue(cam, mid);
                            ask(home, ref p);
                            if ((Vector3)last.GetValue(cam) != mid) throw new McpException("the answer was still kept after 300 ms");
                        }
                        r["camera"] = "a jump gets its own answer" + (kept ? ", a kept answer ends after 200 ms" : "");

                        Wildflower.kMaxWildflowersInWorld = 1;
                        MinorPet.kMinorPetsAllowedInWildNonEP5Worlds = new int[] { 1, 1, 1, 1 };
                        if (Wildflower.CanSpawnWildflowers() || MinorPet.CanSpawnMoreMinorPetsInWorld()) throw new McpException("setup: the town has no wildflower or no small animal");
                        bool full = AskfCompare(r, "room for a wildflower", "spawncapmemo", 100, delegate { return !Wildflower.CanSpawnWildflowers(); });
                        full &= AskfCompare(r, "room for a small animal", "spawncapmemo", 100, delegate { return !MinorPet.CanSpawnMoreMinorPetsInWorld(); });
                        Wildflower.kMaxWildflowersInWorld = 100000;
                        MinorPet.kMinorPetsAllowedInWildNonEP5Worlds = new int[] { 100000, 100000, 100000, 100000 };
                        bool state = ModOn("spawncapmemo") == true;
                        AskfSwitch("spawncapmemo", false);  // forgets the "no"
                        bool yes = Wildflower.CanSpawnWildflowers() | MinorPet.CanSpawnMoreMinorPetsInWorld();
                        AskfSwitch("spawncapmemo", state);
                        if (yes) r["room again"] = (Wildflower.CanSpawnWildflowers() | MinorPet.CanSpawnMoreMinorPetsInWorld()) ? "yes" : "no";
                        r["lot"] = lot; r["full"] = full;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    finally
                    {
                        Wildflower.kMaxWildflowersInWorld = flowers;
                        MinorPet.kMinorPetsAllowedInWildNonEP5Worlds = pets;
                    }
                    r["done"] = true;
                });
                return "started";
            }
            if (sAskf == null) throw new McpException("not started");
            if (!sAskf.ContainsKey("done")) throw new McpException("still running");
            if (sAskf.ContainsKey("error")) throw new McpException((string)sAskf["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (KeyValuePair<string, object> k in sAskf) if (k.Key != "done" && k.Key != "lot" && k.Key != "full") o[k.Key] = k.Value;
            bool camera = (bool)sAskf["lot"], spawn = (bool)sAskf["full"];
            if (camera != spawn) throw new McpException("only one of the two is cheaper: camera " + camera + ", spawners " + spawn);
            o["line"] = "askless force (switch " + (ModOn("camlotpace") == true && ModOn("spawncapmemo") == true ? "on" : "off") + "); verdict: " + (camera ? "FIXED" : "BROKEN");
            return o;
        }
    }
}
