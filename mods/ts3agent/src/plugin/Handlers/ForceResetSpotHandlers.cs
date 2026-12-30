using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // resetspot_force (repro resetspot-force, docs/2284): Sims of the town are put on a safe spot as in a reset (Sim.AttemptToPutInSafeLocation).
    // Counted are the routes that are planned inside of it (counter 66 of routablecache, which the repro switches on). One more Sim is put into a hidden room
    // of a Bridgeport building before, where no route leads out.
    //   {op:"put"} does it with the clock paused; {op:"check"}, after the clock has run, says where that Sim is now and gives the verdict.
    public static partial class Handlers
    {
        static readonly List<Sim> sRstSims = new List<Sim>();
        static Sim sRstShut;       // the Sim in the hidden room
        static GameObject sRstBox; // an object in that room
        static int sRstPlans, sRstBad;
        static float sRstMs;

        static void RegisterForceResetSpot() { Dispatcher.Register("resetspot_force", ForceResetSpot); }

        static int RstField(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t == null ? null : t.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
                if (f != null) return (int)f.GetValue(null);
            }
            throw new McpException("ts3fixes has no " + name);
        }

        static GameObject RstHidden()
        {
            foreach (Lot lot in LotManager.AllLots)
                if (!lot.IsWorldLot)
                    foreach (GameObject o in lot.GetObjects<GameObject>())
                        if (o.InWorld && !(o is Sim) && !LotManager.RoomIdIsOutside(o.RoomId) && lot.IsRoomHidden(o.RoomId)) return o;
            return null;
        }

        static void RstPut(Sim s, int[] c)
        {
            int before = c[66];
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            s.AttemptToPutInSafeLocation(false);
            sRstMs += w.GetElapsedTimeFloat() / 1000f;
            w.Dispose();
            sRstPlans += c[66] - before;
        }

        static object ForceResetSpot(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = new Dictionary<string, object>();
            bool on = ModOn("resetspot") == true;
            if (a.Str("op") == "put")
            {
                if (sRstSims.Count == 0)
                {
                    sRstBox = RstHidden();
                    if (sRstBox == null) throw new McpException("no hidden room in this world: use a Bridgeport save");
                    for (int i = 0; i < 13; i++)
                    {
                        Sim s = TbNpc(delegate(Sim x) { return x.LotCurrent != null && !x.LotCurrent.IsWorldLot && x.Parent == null && x.SimDescription.YoungAdultOrAdult; });
                        if (s != null) sRstSims.Add(s);
                    }
                    if (sRstSims.Count < 4) throw new McpException("only " + sRstSims.Count + " Sims of the town stand on a lot");
                    sRstShut = sRstSims[0];
                    sRstSims.RemoveAt(0);
                }
                int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                sRstPlans = 0; sRstMs = 0f; sRstBad = RstField("sRspBad");
                foreach (Sim s in sRstSims) if (!s.HasBeenDestroyed) RstPut(s, c);
                r["sims"] = sRstSims.Count; r["plans_in_the_reset"] = sRstPlans; r["ms"] = sRstMs;
                sRstShut.SetPosition(sRstBox.Position);
                RstPut(sRstShut, c);
                r["plans_with_hidden_room"] = sRstPlans;
                r["shut_in_hidden_room"] = sRstShut.LotCurrent != null && sRstShut.LotCurrent.IsRoomHidden(sRstShut.RoomId);
                return r;
            }
            bool shut = !sRstShut.HasBeenDestroyed && sRstShut.LotCurrent != null && !sRstShut.LotCurrent.IsWorldLot && sRstShut.LotCurrent.IsRoomHidden(sRstShut.RoomId);
            int again = RstField("sRspBad") - sRstBad;
            r["reset_again"] = again;
            r["shut_in_hidden_room"] = shut;
            r["line"] = "resetspot force (switch " + (on ? "on" : "off") + "): " + sRstSims.Count + " Sims put on a spot in " + sRstMs.ToString("0.0") + " ms, " + sRstPlans
                + " routes planned meanwhile, " + again + " reset again, the Sim from the hidden room is " + (shut ? "still there" : "out of it") + "; verdict: "
                + (sRstPlans > 0 ? "BROKEN" : !shut && RstField("sRspTaken") > 0 ? "FIXED" : "WRONG");
            return r;
        }
    }
}
