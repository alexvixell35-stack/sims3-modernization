using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // promlimo_force (repro promlimo-force, docs/2995).
    //   {op: "run"}    a prom of today, a new teen of the played household at home, a teen of the town as the date; the real limousine comes
    //   {op: "read"}   three checks: a date who was left behind, the house the limousine drives to, a date who comes after the limousine set out
    public static partial class Handlers
    {
        const BindingFlags kPlf = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void PlfSim(Sim s);
        delegate void PlfGo();
        static Dictionary<string, object> sPromLimo;

        static void RegisterForcePromLimo() { Dispatcher.Register("promlimo_force", ForcePromLimo); }

        static void PlfFree(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            WaitReady(delegate { return s.InteractionQueue.Count == 0; }, 600);
        }

        static void PlfRun(Dictionary<string, object> r)
        {
            Type t = typeof(PromSituation);
            FieldInfo one = t.GetField("sInstance", kPlf), start = t.GetField("kTimeOfEventStart", kPlf), last = t.GetField("sLastScheduledTime", kPlf);
            if (one.GetValue(null) != null) throw new McpException("setup: a prom is planned already");
            float hour = (float)start.GetValue(null); object lastTime = last.GetValue(null);
            Lot home = Household.ActiveHousehold.LotHome, other = null;
            foreach (Lot l in LotManager.AllLots) if (l.LotType == LotType.Residential && l != home && l.Household != null && (other == null || l.LotId < other.LotId)) other = l;
            Sim date = null;
            foreach (SimDescription d in Household.EveryHumanSimDescription())
                if (d.Teen && d.CreatedSim != null && !d.CreatedSim.IsSelectable && d.LotHome != null && d.LotHome != home && d.CreatedSim.LotCurrent != home) { date = d.CreatedSim; break; }
            if (date == null || other == null) throw new McpException("setup: no teen of the town is about");
            SimDescription td = Genetics.MakeSim(CASAgeGenderFlags.Teen, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            td.FirstName = "Test"; td.LastName = "Limo";
            PromSituation prom = null;
            Sim teen = null;
            try
            {
                Household.ActiveHousehold.Add(td);
                teen = td.Instantiate(home.GetRandomPosition(false, true, TerrainType.LotTerrain, (sbyte)0));
                Ticks(30);
                teen.Autonomy.IncrementAutonomyDisabled(); date.Autonomy.IncrementAutonomyDisabled();
                PlfFree(teen); PlfFree(date);
                start.SetValue(null, SimClock.HoursPassedOfDay + 1f);  // the limousine is due now and leaves in an hour
                PromSituation.Create();
                prom = (PromSituation)one.GetValue(null);
                if (prom == null) throw new McpException("setup: no school for a prom in this town");
                t.GetField("mDay", kPlf).SetValue(prom, SimClock.CurrentDayOfWeek);
                t.GetField("mPushNpcsOneShot", kPlf).SetValue(prom, new OneShotFunction(delegate { }));  // EA's own guard: the teens of the town stay where they are
                PromSituation.AddPromDate(td, date.SimDescription);

                ((PlfSim)Delegate.CreateDelegate(typeof(PlfSim), t.GetMethod("AddSim", kPlf)))(teen);  // bind-ok: EA's method, swapped or not
                bool alone = date.InteractionQueue.HasInteractionOfType(PromSituation.GoToProm.Singleton);
                r["the played teen is at the prom, the date is not"] = alone ? "the date is sent there" : "nobody tells the date";
                PlfFree(date);

                CarpoolManager.CarpoolData pool = (CarpoolManager.CarpoolData)t.GetField("mCarpool", kPlf).GetValue(prom);
                FieldInfo house = typeof(CarpoolManager.CarpoolData).GetField("mStartLotId", kPlf);
                house.SetValue(pool, other.LotId);  // the household lived there when the prom was planned
                ((PlfGo)Delegate.CreateDelegate(typeof(PlfGo), pool, typeof(CarpoolManager.CarpoolData).GetMethod("PickupSims", kPlf)))();  // bind-ok: EA's method, swapped or not
                bool here = pool.StartLotId == home.LotId;
                r["the household has moved"] = here ? "the limousine comes to the new house" : "the limousine drives to the old house";
                house.SetValue(pool, home.LotId);
                if (!WaitReady(delegate { return pool.Car != null; }, 900)) throw new McpException("setup: no limousine");
                Ticks(30);
                date.SetPosition(home.GetRandomPosition(false, true, TerrainType.LotTerrain, (sbyte)0));  // the date comes after the list of riders was made
                Ticks(5);
                if (date.LotCurrent != home || teen.LotCurrent != home) throw new McpException("setup: the two are not at home");
                if (!WaitReady(delegate { return teen.InteractionQueue.HasInteractionOfType(CarpoolManager.GetInCarpool.Singleton) || Array.IndexOf(pool.Car.Passengers, teen) >= 0; }, 3000)) throw new McpException("setup: the limousine did not come");
                bool told = date.InteractionQueue.HasInteractionOfType(CarpoolManager.GetInCarpool.Singleton);
                bool rides = WaitReady(delegate { return pool.Car != null && Array.IndexOf(pool.Car.Passengers, date) >= 0 || date.InteractionQueue.HasInteractionOfType(PromSituation.GoToProm.Singleton); }, told ? 2400 : 600);
                r["the date comes late"] = (told ? "told to get in" : "not told to get in") + ", " + (rides ? "gets into the limousine" : "stays behind");
                r["played teen"] = "told by EA, control: " + (pool.Car != null && Array.IndexOf(pool.Car.Passengers, teen) >= 0 ? "in the limousine" : teen.InteractionQueue.HasInteractionOfType(PromSituation.GoToProm.Singleton) ? "goes to the prom" : "still walking");
                r["ok"] = alone && here && told && rides;
                t.GetField("mPushNpcsOneShot", kPlf).SetValue(prom, null);
            }
            finally
            {
                start.SetValue(null, hour);
                if (prom != null) { prom.Exit(); one.SetValue(null, null); }
                last.SetValue(null, lastTime);
                date.Autonomy.DecrementAutonomyDisabled();
            }
        }

        static object ForcePromLimo(Args a)
        {
            RequireLive();
            if (a.Str("op", "read") == "run")
            {
                if (sPromLimo != null && !sPromLimo.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sPromLimo = Util.Obj();
                RunAsync("promlimo_force", delegate
                {
                    try { PlfRun(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sPromLimo == null) throw new McpException("not started");
            if (!sPromLimo.ContainsKey("done")) throw new McpException("still running");
            if (sPromLimo.ContainsKey("error")) throw new McpException((string)sPromLimo["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (KeyValuePair<string, object> k in sPromLimo) if (k.Key != "ok" && k.Key != "done") o[k.Key] = k.Value;
            o["line"] = "promlimo force (switch " + (ModOn("promlimo") == true ? "on" : "off") + "); verdict: " + ((bool)sPromLimo["ok"] ? "FIXED" : "BROKEN");
            return o;
        }
    }
}
