using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // trafficguard_force (repro trafficguard-force, docs/2742): EA uses Lot.StreetParking with no null test in food truck,
    // ice cream truck and traffic code; the getter answers null for an undocked houseboat lot. One call per arm, for the
    // switch state it finds:
    //   a lot that is not the world lot, the active lot or the household's home and has a StreetParking; its
    //   mStreetParking field set to null for the call (the state EA's getter reports for an undocked houseboat lot), then
    //   EA's own FoodTruckManager.AddTruckIntoWorld(lot) (private static, by reflection: the real unguarded call site).
    //   Afterwards the field is put back and every food truck the call made is destroyed.
    //   Line "trafficguard force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = EA threw a
    //   NullReferenceException and would (29921) is up; FIXED = no throw and fixed (29920) is up.
    public static partial class Handlers
    {
        const int kTgfSpot = 29920, kTgfWould = 29921, kTgfErr = 29922, kTgfNull = 29923;

        static void RegisterForceTrafficGuard() { Dispatcher.Register("trafficguard_force", ForceTrafficGuard); }

        static object ForceTrafficGuard(Args a)
        {
            RequireLive();
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo spF = typeof(Lot).GetField("mStreetParking", any);
            MethodInfo add = typeof(FoodTruckManager).GetMethod("AddTruckIntoWorld", any, null, new Type[] { typeof(Lot) }, null);
            if (spF == null || add == null) throw new McpException("trafficguard_force: Lot.mStreetParking / FoodTruckManager.AddTruckIntoWorld(Lot) not found");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTgfNull) throw new McpException("trafficguard_force: ts3fixes counters too short (this ts3fixes build has no trafficguard)");
            Lot home = Sims3.Gameplay.CAS.Household.ActiveHousehold == null ? null : Sims3.Gameplay.CAS.Household.ActiveHousehold.LotHome, lot = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || l == home || l == LotManager.ActiveLot || l.IsHouseboatLot() || spF.GetValue(l) == null) continue;
                lot = l;
                break;
            }
            if (lot == null) throw new McpException("trafficguard_force: no lot with a StreetParking besides the active and home lots");
            List<ulong> before = new List<ulong>();
            foreach (FoodTruck t in Sims3.Gameplay.Queries.GetObjects<FoodTruck>()) before.Add(t.ObjectId.Value);
            int spot0 = c[kTgfSpot], would0 = c[kTgfWould], err0 = c[kTgfErr], null0 = c[kTgfNull];
            object old = spF.GetValue(lot);
            string threw = "nothing";
            bool nre = false, made = false;
            try
            {
                spF.SetValue(lot, null);
                try { made = add.Invoke(null, new object[] { lot }) != null; }
                catch (TargetInvocationException e)
                {
                    Exception inner = e.InnerException ?? e;
                    nre = inner is NullReferenceException;
                    threw = inner.GetType().Name;
                }
            }
            finally { spF.SetValue(lot, old); }
            int destroyed = 0;
            FieldInfo rtF = typeof(FoodTruckBase).GetField("mRouteToLot", any);
            foreach (FoodTruck t in Sims3.Gameplay.Queries.GetObjects<FoodTruck>())
            {
                if (before.Contains(t.ObjectId.Value) || t.HasBeenDestroyed) continue;
                made = true;
                // EA's BeginRoute queued a one-shot route task for the truck: end it first, as RouteTruckToLot itself does
                object rt = rtF == null ? null : rtF.GetValue(t);
                MethodInfo rtDestroy = rt == null ? null : rt.GetType().GetMethod("Destroy", Type.EmptyTypes);
                if (rtDestroy != null) { rtDestroy.Invoke(rt, null); rtF.SetValue(t, null); }
                t.Destroy();
                destroyed++;
            }
            int spot = c[kTgfSpot] - spot0, would = c[kTgfWould] - would0, err = c[kTgfErr] - err0, repl = c[kTgfNull] - null0;
            bool? on = ModOn("trafficguard");
            string verdict = err > 0 ? "NOBUG" : on == true ? (threw == "nothing" && spot > 0 ? "FIXED" : "NOBUG") : (nre && would > 0 && spot == 0 ? "BROKEN" : "NOBUG");
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "trafficguard force (switch " + (on == true ? "on" : "off") + "): lot " + lot.Name + " with StreetParking null for the call, EA's AddTruckIntoWorld threw " + threw + ", food truck made " + made
                + ", test trucks destroyed " + destroyed + "; would " + would + ", replaced " + repl + ", fixed " + spot + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kTgfWould] = would; res["fixed_" + kTgfSpot] = spot; res["errors_" + kTgfErr] = err;
            return res;
        }
    }
}
