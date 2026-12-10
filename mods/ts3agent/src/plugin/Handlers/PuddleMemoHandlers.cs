using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Set-up of the forced reachmemopuddle repro (reachmemo-puddle-force): rain puddles where the repro wants them, and
    // EA's autonomous Splash in Puddle asked and queued as autonomy does. TEST-ONLY.
    public static partial class Handlers
    {
        static void RegisterPuddleMemo()
        {
            Dispatcher.Register("rain_puddle", RainPuddle);
            Dispatcher.Register("splash_puddle", SplashPuddle);
        }

        // rain_puddle {near, points: [[forward, right], ...], clear?: false}: the RainPuddle floor feature (the flag the
        // weather's puddles carry, World.HasRainPuddle / GetRainPuddles) set (clear: removed) on the tile at each point, the
        // way World.SetPuddle sets the Puddle flag (IWorld.SetFloorFeatures, all mask bits). Answers the lot's rain puddles
        // and how many Splash in Puddle's own filter accepts (Terrain.SplashInPuddle.IsPuddleValid, outdoors only).
        static object RainPuddle(Args a)
        {
            RequireLive();
            GameObject t = FindTarget(a, "near");
            Vector3 f = t.ForwardVector;
            f.y = 0f;
            float len = f.Length();
            if (len < 0.001f) throw new McpException("the target has no facing");
            f = f * (1f / len);
            Vector3 right = new Vector3(-f.z, 0f, f.x);
            FieldInfo gw = typeof(World).GetField("gWorld", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            object world = gw != null ? gw.GetValue(null) : null;
            MethodInfo set = world != null ? world.GetType().GetMethod("SetFloorFeatures", new Type[] { typeof(ulong), typeof(LotLocation), typeof(FloorFeatureFlags), typeof(bool), typeof(ushort) }) : null;
            if (set == null) throw new McpException("rain_puddle: IWorld.SetFloorFeatures not found");
            bool on = !a.Bool("clear", false);
            List<object> pts = a.List("points") ?? new List<object>();
            ulong lotId = 0UL;
            int setN = 0;
            foreach (object o in pts)
            {
                List<object> fr = o as List<object>;
                if (fr == null || fr.Count < 2) throw new McpException("points: [[forward, right], ...]");
                Vector3 p = t.Position + f * Convert.ToSingle(fr[0]) + right * Convert.ToSingle(fr[1]);
                LotLocation loc = LotLocation.Invalid;
                ulong id = World.GetLotLocation(p, ref loc);
                if (id == 0UL || id == ulong.MaxValue) throw new McpException("rain_puddle: no lot at " + Pos(p));
                lotId = id;
                set.Invoke(world, new object[] { id, loc, FloorFeatureFlags.RainPuddle, on, ushort.MaxValue });
                setN++;
            }
            Dictionary<string, object> r = Util.Obj();
            r["set"] = setN;
            if (lotId == 0UL) return r;
            List<Vector3> all = World.GetRainPuddles(lotId);
            int valid = 0;
            foreach (Vector3 p in all) if (Terrain.SplashInPuddle.IsPuddleValid(p, false, true)) valid++;
            r["puddles"] = all.Count;
            r["valid"] = valid;
            return r;
        }

        // splash_puddle {sim, test?: false}: Sim.AutonomousSplashInPuddle as autonomy has it. test: its Definition's Test with
        // autonomous parameters (the call the autonomy search makes, so a patched Test answers); else the interaction is
        // queued with autonomous priority and flag (its Run plans the nearest valid puddles).
        static object SplashPuddle(Args a)
        {
            RequireLive();
            Sim s = Util.FindSim(a, "sim");
            Type ia = typeof(Sim).GetNestedType("AutonomousSplashInPuddle", BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo sf = ia != null ? ia.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
            InteractionDefinition def = sf != null ? sf.GetValue(null) as InteractionDefinition : null;
            if (def == null) throw new McpException("splash_puddle: Sim.AutonomousSplashInPuddle.Singleton not found");
            InteractionPriority pri = new InteractionPriority(InteractionPriorityLevel.Autonomous);
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = s.FullName;
            r["lot_puddles"] = s.LotCurrent != null ? World.GetRainPuddles(s.LotCurrent.LotId).Count : 0;
            if (a.Bool("test", false))
            {
                InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(def, s), s, pri, true, true);
                GreyedOutTooltipCallback cb = null;
                r["test"] = def.Test(ref ip, ref cb).ToString();
                return r;
            }
            InteractionInstance i = def.CreateInstance(s, s, pri, true, true);
            r["queued"] = i != null && s.InteractionQueue.Add(i);
            return r;
        }
    }
}
