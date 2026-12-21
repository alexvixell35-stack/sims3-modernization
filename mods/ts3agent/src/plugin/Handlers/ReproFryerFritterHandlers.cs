using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // repro_fryerfritter {} (repro-1221; forced repro fryerfritter-forced, docs/2169).
    //   Sends EA's "fritter got its ice cream" event (custom EventTypeId 287454023) the way
    //   IceCreamMaker+MakeDeepFriedIceCreamFritter.Run sends it: EventTracker.SendEvent(id, cook, closest deep fryer), with the
    //   active Sim as the cook and the DeepFryerVegas closest to it as the target. Every loaded DeepFryerVegas listens for it
    //   globally (OnStartup) and OnFritterGotIceCream has no target test, so EA runs the handler on every fryer. The fryers the
    //   repro bought never served, so mFoodContainer is null and the active Sim is on no plate: each one is a fryer the fix
    //   leaves alone (switch off: would-fix counted, EA's handler throws and EventTracker drops that fryer's listener; switch
    //   on: fixed counted, listener kept). The event goes through EA's EventTracker, synchronously.
    //   Answer {"fryers":N,"no_plate":K,"target":<object id>,"cook":<Sim>,"sent":true}. The Store type is looked up by name
    //   (no reference to Sims3StoreObjects); no DeepFryerVegas in the world is an error. The switch is flipped by the repro's
    //   `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproFryerFritter() { Dispatcher.Register("repro_fryerfritter", ReproFryerFritter); }

        static object ReproFryerFritter(Args a)
        {
            RequireLive();
            Sim cook = Util.ActiveSim();
            if (cook == null) throw new McpException("repro_fryerfritter: no active Sim");
            int fryers = 0, noPlate = 0;
            GameObject best = null;
            float bestD = float.MaxValue;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                Type t = o.GetType();
                if (t.Name != "DeepFryerVegas" || o.HasBeenDestroyed) continue;
                fryers++;
                FieldInfo f = t.GetField("mFoodContainer", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null && f.GetValue(o) == null) noPlate++;
                float d = (o.Position - cook.Position).LengthSqr();
                if (d < bestD) { bestD = d; best = o; }
            }
            if (best == null) throw new McpException("repro_fryerfritter: no DeepFryerVegas in the world (Store object: buy_object type DeepFryerVegas first)");
            Dictionary<string, object> r = Util.Obj();
            r["fryers"] = fryers;
            r["no_plate"] = noPlate;
            r["target"] = best.ObjectId.Value.ToString();
            r["cook"] = cook.FullName;
            EventTracker.SendEvent((EventTypeId)287454023, cook, best);
            r["sent"] = true;
            return r;
        }
    }
}
