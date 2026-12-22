using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // dishnoiseactor_force (repro dishnoiseactor-force, docs/5701): a dishwasher run started by a Heavy Sleeper / Turbo Sleep
    // Sim gets no noise reaction broadcaster (Dishwasher.CreateDiswasherNoiseBroadcaster tests the loader's sleep trait).
    //   {op: "setup"}   picks the dishwasher nearest the active Sim on its lot (buy one first with buy_object) and gives the
    //                   active Sim EA's Turbo Sleep buff (or, if that is refused, the Heavy Sleeper trait).
    //   {op: "trigger"} EA's DebugForceRunDishwasher(active Sim) (StartDishwasher's alarm, sound and broadcaster), then reads
    //                   mDishwasherNoiseBroadcast and ends the run again with EA's DishwasherFinishedCallback.
    //   {op: "read"}    line "dishnoiseactor force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = no broadcaster (would up); FIXED = broadcaster made (made up).
    //   {op: "undo"}    takes the buff or trait off again and ends a running cycle.
    public static partial class Handlers
    {
        static void RegisterForceDishNoiseActor() { Dispatcher.Register("dishnoiseactor_force", ForceDishNoiseActor); }

        static Dishwasher sDnfWasher;
        static Sim sDnfMe;
        static bool sDnfBuff, sDnfTrait, sDnfHad, sDnfDone;
        static int[] sDnfBase, sDnfAfter;
        const int kDnfWould = 47810, kDnfMade = 47811, kDnfErr = 47812;

        static int[] DnfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDnfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceDishNoiseActor(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { DnfUndo(); return Util.Obj(); }
            if (op == "setup")
            {
                DnfUndo();
                Sim me = Util.ActiveSim();
                if (me == null || me.LotCurrent == null) throw new McpException("dishnoiseactor_force: no active Sim on a lot");
                Dishwasher best = null;
                float bd = float.MaxValue;
                foreach (Dishwasher d in me.LotCurrent.GetObjects<Dishwasher>())
                {
                    if (d == null || d.HasBeenDestroyed) continue;
                    float x = (d.Position - me.Position).LengthSqr();
                    if (x < bd) { bd = x; best = d; }
                }
                if (best == null) throw new McpException("dishnoiseactor_force: no dishwasher on the active Sim's lot (run buy_object Dishwasher first)");
                if (best.WasherVolume == Dishwasher.Volume.Silent || (best.Upgradable != null && best.Upgradable.Silent))
                    throw new McpException("dishnoiseactor_force: the dishwasher is silent (EA makes no broadcaster for it either way)");
                sDnfWasher = best; sDnfMe = me;
                if (!me.TraitManager.HasElement(TraitNames.HeavySleeper) && !me.BuffManager.HasElement(BuffNames.TurboSleep))
                {
                    sDnfBuff = me.BuffManager.AddElement(BuffNames.TurboSleep, Origin.None);
                    if (!sDnfBuff) sDnfTrait = me.TraitManager.AddElement(TraitNames.HeavySleeper);
                }
                bool blocks = me.TraitManager.HasElement(TraitNames.HeavySleeper) || me.BuffManager.HasElement(BuffNames.TurboSleep);
                if (!blocks) throw new McpException("dishnoiseactor_force: could not give the active Sim Turbo Sleep or Heavy Sleeper");
                sDnfDone = false;
                Dictionary<string, object> r = Util.Obj();
                r["washer"] = best.ObjectId.Value; r["active"] = me.FullName; r["buff_added"] = sDnfBuff; r["trait_added"] = sDnfTrait;
                return r;
            }
            if (sDnfWasher == null || sDnfMe == null || sDnfWasher.HasBeenDestroyed) throw new McpException("dishnoiseactor_force: run op setup first");
            FieldInfo f = typeof(Dishwasher).GetField("mDishwasherNoiseBroadcast", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("dishnoiseactor_force: Dishwasher.mDishwasherNoiseBroadcast not found");
            if (op == "trigger")
            {
                sDnfBase = (int[])DnfCounters().Clone();
                sDnfWasher.DebugForceRunDishwasher(sDnfMe);  // EA's run start with this Sim as the loader
                sDnfAfter = (int[])DnfCounters().Clone();
                sDnfHad = f.GetValue(sDnfWasher) != null;
                sDnfWasher.DishwasherFinishedCallback();  // EA's end of the cycle: broadcaster, FX and sound off
                sDnfDone = true;
                Dictionary<string, object> t = Util.Obj();
                t["broadcaster"] = sDnfHad;
                return t;
            }
            if (op != "read") throw new McpException("dishnoiseactor_force: op setup|trigger|read|undo");
            if (!sDnfDone) throw new McpException("dishnoiseactor_force: run op trigger before read");
            int would = sDnfAfter[kDnfWould] - sDnfBase[kDnfWould], made = sDnfAfter[kDnfMade] - sDnfBase[kDnfMade], err = sDnfAfter[kDnfErr] - sDnfBase[kDnfErr];
            bool? on = ModOn("dishnoiseactor");
            string verdict = err > 0 ? "NOBUG" : !sDnfHad && would > 0 && made == 0 ? "BROKEN" : sDnfHad && made > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "dishnoiseactor force (switch " + (on == true ? "on" : "off") + "): dishwasher run by a Heavy Sleeper / Turbo Sleep Sim: broadcaster " + sDnfHad
                + "; would " + would + ", made " + made + ", errors " + err + "; verdict: " + verdict;
            res["would_47810"] = would; res["made_47811"] = made; res["errors_47812"] = err;
            return res;
        }

        static void DnfUndo()
        {
            try
            {
                if (sDnfMe != null && !sDnfMe.HasBeenDestroyed)
                {
                    if (sDnfBuff) sDnfMe.BuffManager.RemoveElement(BuffNames.TurboSleep);
                    if (sDnfTrait) sDnfMe.TraitManager.RemoveElement(TraitNames.HeavySleeper);
                }
            }
            catch (Exception) { }
            sDnfBuff = false; sDnfTrait = false; sDnfWasher = null; sDnfMe = null; sDnfDone = false;
        }
    }
}
