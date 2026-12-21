using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Seating;

namespace Ts3Agent
{
    // seateatstand_force (repro seateatstand-force, docs/2077): EA's Eat.RunInternal(fromInventory) on a seated Sim takes the
    // seated inventory branch and Ingredient.GetEatIngredientSMC, which knows dining chairs, stools and standing only: on a
    // sofa / living chair it plays the dining-chair eat and the Sim slides back into the sofa pose.
    //   {op: "setup"}   the active Sim gets EA's Sit (player-directed) on a sofa or living chair of its current lot. The next
    //                   step waits for the Sim to sit.
    //   {op: "trigger"} needs the Sim seated on a living seat (SitStyle.Living, not a stool); creates one raw ingredient with EA's
    //                   Ingredient.Create, puts it into the Sim's inventory and queues EA's Eat on it (player-directed), so EA
    //                   runs RunFromInventory -> RunInternal(true). Remembers the counters.
    //   {op: "read"}    line "seateatstand force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas since
    //                   trigger. BROKEN = EA's seated eat ran on the living seat (would 9901 up, nothing stood); FIXED = the Sim
    //                   was stood up first through EA's standing branch (fixed 9900 up).
    public static partial class Handlers
    {
        static void RegisterForceSeatEatStand() { Dispatcher.Register("seateatstand_force", ForceSeatEatStand); }

        static Sim sSefSim;
        static string sSefSeat, sSefFood;
        static int[] sSefBase;
        const int kSefFixed = 9900, kSefWould = 9901, kSefErr = 9902;

        static int[] SefCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSefErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // the living seat the Sim sits on now, or null
        static string SefLivingSeat(Sim s)
        {
            SittingPosture sp = s.Posture as SittingPosture;
            if (sp == null || sp.Part.Target == null || s.Posture.Container is IChairBarStool) return null;
            if (sp.Part.Target.SitStyle != SitStyle.Living) return null;
            GameObject g = s.Posture.Container as GameObject;
            return g != null ? g.GetType().Name : "seat";
        }

        static object ForceSeatEatStand(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim s = Util.ActiveSim();
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.LotCurrent == null) throw new McpException("seateatstand_force: no active Sim in the world");
                GameObject seat = null;
                foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>(s.LotCurrent))
                    if ((g is Sofa || g is ChairLiving) && g.InWorld && (seat == null || (g.Position - s.Position).Length() < (seat.Position - s.Position).Length())) seat = g;
                if (seat == null) throw new McpException("seateatstand_force: no sofa or living chair on " + s.FullName + "'s lot");
                sSefSim = s; sSefSeat = seat.GetType().Name; sSefBase = null;
                bool queued = SefLivingSeat(s) != null
                    || s.InteractionQueue.Add(Sit.Singleton.CreateInstance(seat, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["seat"] = sSefSeat; r["sit_queued"] = queued;
                return r;
            }
            if (sSefSim == null) throw new McpException("seateatstand_force: run op setup first");
            if (op == "trigger")
            {
                string living = SefLivingSeat(sSefSim);
                if (living == null) throw new McpException("seateatstand_force: " + sSefSim.FullName + " is not seated on a sofa or living chair (posture "
                    + (sSefSim.Posture != null ? sSefSim.Posture.GetType().Name : "none") + ")");
                if (sSefSim.GetObjectInRightHand() != null) throw new McpException("seateatstand_force: the Sim holds something (EA returns before the eat)");
                IngredientData data = null;
                if (!IngredientData.NameToDataMap.TryGetValue("Apple", out data))
                    foreach (IngredientData d in IngredientData.NameToDataMap.Values) { if (d != null) { data = d; break; } }
                if (data == null) throw new McpException("seateatstand_force: no ingredient data loaded");
                Ingredient food = Ingredient.Create(data);
                if (food == null) throw new McpException("seateatstand_force: Ingredient.Create gave nothing");
                if (!sSefSim.Inventory.TryToAdd(food)) { food.Destroy(); throw new McpException("seateatstand_force: the Sim's inventory took no ingredient"); }
                Type eat = typeof(Ingredient).Assembly.GetType("Sims3.Gameplay.Objects.FoodObjects.Eat");
                System.Reflection.FieldInfo f = eat != null ? eat.GetField("Singleton", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static) : null;
                InteractionDefinition def = f != null ? f.GetValue(null) as InteractionDefinition : null;
                if (def == null) { sSefSim.Inventory.TryToRemove(food); food.Destroy(); throw new McpException("seateatstand_force: EA's FoodObjects.Eat.Singleton not found"); }
                sSefFood = food.GetType().Name + " " + data.Key;
                sSefBase = (int[])SefCounters().Clone();
                bool queued = sSefSim.InteractionQueue.Add(def.CreateInstance(food, sSefSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                Dictionary<string, object> t = Util.Obj();
                t["seat"] = living; t["food"] = sSefFood; t["eat_queued"] = queued;
                return t;
            }
            if (op != "read") throw new McpException("seateatstand_force: op setup|trigger|read");
            if (sSefBase == null) throw new McpException("seateatstand_force: run op trigger before read");
            int[] c = SefCounters();
            int would = c[kSefWould] - sSefBase[kSefWould], stood = c[kSefFixed] - sSefBase[kSefFixed], err = c[kSefErr] - sSefBase[kSefErr];
            bool? on = ModOn("seateatstand");
            string verdict = err > 0 ? "NOBUG" : would > 0 && stood == 0 ? "BROKEN" : stood > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "seateatstand force (switch " + (on == true ? "on" : "off") + "): " + sSefSim.FullName + " on a " + sSefSeat + " eats " + sSefFood
                + " from the inventory; EA's seated eat on the living seat " + would + ", stood up first " + stood + ", errors " + err
                + ", posture now " + (sSefSim.Posture != null ? sSefSim.Posture.GetType().Name : "none") + "; verdict: " + verdict;
            res["would_9901"] = would; res["fixed_9900"] = stood; res["errors_9902"] = err;
            return res;
        }
    }
}
