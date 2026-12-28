using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // promaway_force (repro promaway-force, docs/2979).
    //   {op: "run"}    two new teens of the played household, one in town and one at home; a prom of today, and the moment when EA sends the teens of the town
    //   {op: "read"}   who has "Go to Prom" in the queue. The teens of the town are left out; the new teens and the prom are removed at the end.
    public static partial class Handlers
    {
        const BindingFlags kPaf = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void PafPush();
        static Dictionary<string, object> sPaf;

        static void RegisterForcePromAway() { Dispatcher.Register("promaway_force", ForcePromAway); }

        static Sim PafTeen(Lot lot)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Teen, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = "Test"; d.LastName = "Prom";
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(lot.GetRandomPosition(false, true, TerrainType.LotTerrain, (sbyte)0));
            Ticks(30);
            if (s == null || s.LotCurrent != lot) throw new McpException("setup: the new teen is not on the lot");
            s.Autonomy.IncrementAutonomyDisabled();
            s.InteractionQueue.CancelAllInteractions();
            return s;
        }

        static void PafGone(Sim s)
        {
            if (s == null) return;
            SimDescription d = s.SimDescription;
            s.Destroy();
            Household.ActiveHousehold.Remove(d);
            d.Dispose();
        }

        static void PafRun(Dictionary<string, object> r)
        {
            Type t = typeof(PromSituation);
            FieldInfo one = t.GetField("sInstance", kPaf), start = t.GetField("kTimeOfEventStart", kPaf);
            if (one.GetValue(null) != null) throw new McpException("setup: a prom is planned already");
            float hour = (float)start.GetValue(null);
            object last = t.GetField("sLastScheduledTime", kPaf).GetValue(null);
            Lot park = null;
            foreach (Lot l in LotManager.AllLots)
                if (!l.IsWorldLot && l.LotType == LotType.Commercial && l.CommercialLotSubType == CommercialLotSubType.kBigPark && (park == null || l.LotId < park.LotId)) park = l;
            if (park == null) throw new McpException("setup: no park in this town");
            Sim away = null, home = null;
            PromSituation prom = null;
            try
            {
                away = PafTeen(park); home = PafTeen(Household.ActiveHousehold.LotHome);
                PromSituation.Create();
                prom = (PromSituation)one.GetValue(null);
                if (prom == null) throw new McpException("setup: no school for a prom in this town");
                t.GetField("mDay", kPaf).SetValue(prom, SimClock.CurrentDayOfWeek);
                start.SetValue(null, SimClock.HoursPassedOfDay + 0.5f);
                FieldInfo busy = t.GetField("mPushNpcsOneShot", kPaf);
                busy.SetValue(prom, new Sims3.Gameplay.OneShotFunction(delegate { }));  // EA's own guard: the teens of the town stay where they are
                PafPush push = (PafPush)Delegate.CreateDelegate(typeof(PafPush), prom, t.GetMethod("PushAllNpcTeensToLocation", kPaf));  // bind-ok: EA's method, swapped or not
                push();
                bool goes = away.InteractionQueue.HasInteractionOfType(PromSituation.GoToProm.Singleton);
                push();
                int times = 0;
                foreach (InteractionInstance i in away.InteractionQueue.InteractionList) if (i.InteractionDefinition.GetType() == PromSituation.GoToProm.Singleton.GetType()) times++;
                bool wait = !home.InteractionQueue.HasInteractionOfType(PromSituation.GoToProm.Singleton);
                r["teen in the park"] = "goes to the prom " + goes + ", " + times + " time(s)";
                r["control"] = "the teen at home waits for the limousine " + wait;
                r["ok"] = goes && times == 1 && wait;
                busy.SetValue(prom, null);
            }
            finally
            {
                start.SetValue(null, hour);
                if (prom != null) { prom.Exit(); one.SetValue(null, null); }
                t.GetField("sLastScheduledTime", kPaf).SetValue(null, last);
                PafGone(away); PafGone(home);
            }
        }

        static object ForcePromAway(Args a)
        {
            RequireLive();
            if (a.Str("op", "read") == "run")
            {
                if (sPaf != null && !sPaf.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sPaf = Util.Obj();
                RunAsync("promaway_force", delegate
                {
                    try { PafRun(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sPaf == null) throw new McpException("not started");
            if (!sPaf.ContainsKey("done")) throw new McpException("still running");
            if (sPaf.ContainsKey("error")) throw new McpException((string)sPaf["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (KeyValuePair<string, object> k in sPaf) if (k.Key != "ok" && k.Key != "done") o[k.Key] = k.Value;
            o["line"] = "promaway force (switch " + (ModOn("promaway") == true ? "on" : "off") + "); verdict: " + ((bool)sPaf["ok"] ? "FIXED" : "BROKEN");
            return o;
        }
    }
}
