using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // startupalarmdup_force (repro startupalarmdup-force, docs/2179): SolarPanel.OnStartup adds its TurnOn / TurnOff day
    // alarms again at every load, on top of the saved ones.
    //   {op: "setup"}   a solar panel is created out of the world from the catalog (EA's CreateObjectOutOfWorld; its
    //                   OnStartup adds the first TurnOn + TurnOff pair, on the world alarm manager). It must hold exactly
    //                   one of each: the state a save holds.
    //   {op: "trigger"} EA's own SolarPanel.OnStartup on that panel, the call the load makes while the saved pair is still
    //                   in the alarm manager. The counters are read right around the call.
    //   {op: "read"}    line "startupalarmdup force (switch off|on): ...; verdict: BROKEN|FIXED|UNEXPECTED" + counter deltas.
    //                   BROKEN = 2 TurnOn + 2 TurnOff alarms and the would counter up; FIXED = 1 + 1 and removed up.
    //   {op: "undo"}    destroys the panel (EA's dispose removes its alarms).
    // The alarms are counted here with the agent's own read of AlarmManager's maps, not with the fix's code.
    public static partial class Handlers
    {
        static void RegisterForceStartupAlarmDup() { Dispatcher.Register("startupalarmdup_force", ForceStartupAlarmDup); }

        static SolarPanel sSafPanel;
        static int[] sSafBase, sSafAfter;
        const int kSafRemoved = 29370, kSafWould = 29371, kSafErr = 29372;

        static int[] SafCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSafErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // the panel's alarms on the world alarm manager whose callback is its method `method`
        static int SafAlarms(GameObject owner, string method)
        {
            BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            AlarmManager mgr = AlarmManager.Global;
            IDictionary index = (IDictionary)typeof(AlarmManager).GetField("mGameObjectIndex", all).GetValue(mgr);
            IDictionary timers = (IDictionary)typeof(AlarmManager).GetField("mTimers", all).GetValue(mgr);
            List<AlarmHandle> mine = index.Contains(owner) ? index[owner] as List<AlarmHandle> : null;  // the indexer throws for an absent key
            int n = 0;
            if (mine != null)
                foreach (AlarmHandle h in mine)
                {
                    IEnumerable list = timers.Contains(h) ? timers[h] as IEnumerable : null;
                    if (list == null) continue;
                    foreach (object t in list)
                    {
                        AlarmTimerCallback cb = t == null ? null : t.GetType().GetField("CallBack", all).GetValue(t) as AlarmTimerCallback;
                        if (cb != null && object.ReferenceEquals(cb.Target, owner) && cb.Method.Name == method) { n++; break; }
                    }
                }
            return n;
        }

        static object ForceStartupAlarmDup(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo")
            {
                bool had = sSafPanel != null && !sSafPanel.HasBeenDestroyed;
                if (had) sSafPanel.Destroy();
                sSafPanel = null;
                r["undone"] = had;
                return r;
            }
            if (op == "setup")
            {
                if (sSafPanel != null && !sSafPanel.HasBeenDestroyed) sSafPanel.Destroy();
                BuildBuyProduct prod = LayProduct("solar", typeof(SolarPanel), null, null);
                sSafPanel = GlobalFunctions.CreateObjectOutOfWorld(prod.ProductResourceKey) as SolarPanel;
                if (sSafPanel == null) throw new McpException("startupalarmdup_force: the game could not create a solar panel");
                int on0 = SafAlarms(sSafPanel, "TurnOn"), off0 = SafAlarms(sSafPanel, "TurnOff");
                if (on0 != 1 || off0 != 1) throw new McpException("startupalarmdup_force: a new solar panel holds " + on0 + " TurnOn and " + off0 + " TurnOff alarms, expected 1 + 1");
                sSafBase = (int[])SafCounters().Clone();
                sSafAfter = null;
                r["panel"] = prod.CatalogName;
                return r;
            }
            if (sSafPanel == null || sSafPanel.HasBeenDestroyed || sSafBase == null) throw new McpException("startupalarmdup_force: run op setup first");
            if (op == "trigger")
            {
                sSafBase = (int[])SafCounters().Clone();
                sSafPanel.OnStartup();
                sSafAfter = (int[])SafCounters().Clone();
                return r;
            }
            if (op != "read") throw new McpException("startupalarmdup_force: op setup|trigger|read|undo");
            if (sSafAfter == null) throw new McpException("startupalarmdup_force: run op trigger before read");
            int turnOn = SafAlarms(sSafPanel, "TurnOn"), turnOff = SafAlarms(sSafPanel, "TurnOff");
            int would = sSafAfter[kSafWould] - sSafBase[kSafWould], removed = sSafAfter[kSafRemoved] - sSafBase[kSafRemoved], err = sSafAfter[kSafErr] - sSafBase[kSafErr];
            bool? on = ModOn("startupalarmdup");
            string verdict = err > 0 ? "UNEXPECTED" : turnOn == 2 && turnOff == 2 && would == 2 && removed == 0 ? "BROKEN"
                : turnOn == 1 && turnOff == 1 && removed == 2 && would == 0 ? "FIXED" : "UNEXPECTED";
            r["line"] = "startupalarmdup force (switch " + (on == true ? "on" : "off") + "): solar panel after a second EA SolarPanel.OnStartup: "
                + turnOn + " TurnOn + " + turnOff + " TurnOff alarms; older copies left " + would + ", removed " + removed + ", errors " + err + "; verdict: " + verdict;
            r["would_29371"] = would; r["fixed_29370"] = removed; r["errors_29372"] = err;
            return r;
        }
    }
}
