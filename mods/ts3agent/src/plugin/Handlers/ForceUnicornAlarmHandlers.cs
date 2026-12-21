using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // unicornalarm_force (docs/2624 forced repro): {op: "setup"|"trigger"|"read"}.
    //   setup: EA's UnicornPool.StartSpawnAlarm (adds the daily spawn / despawn alarms when a handle is unset); a spawn alarm
    //          an earlier arm left live without its handle is removed first.
    //   trigger: EA's DespawnAlarmCallBack by reflection (the callback that clears sSpawnAlarm by mistake; it only despawns a
    //            unicorn if one is out, so no random spawn).
    //   read: sSpawnAlarm after; BROKEN = cleared while the alarm behind it is still live, FIXED = kept with the switch on;
    //         counter deltas since setup.
    public static partial class Handlers
    {
        static void RegisterForceUnicornAlarm() { Dispatcher.Register("unicornalarm_force", ForceUnicornAlarm); }

        static int[] sFuaC0;
        static AlarmHandle sFuaBefore = AlarmHandle.kInvalidHandle;
        static bool sFuaTriggered;

        static object ForceUnicornAlarm(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            bool? on = ModOn("unicornalarm");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14480) throw new McpException("ts3fixes counters missing or too short (need slot 14480)");
            BindingFlags st = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo fSpawn = typeof(UnicornPool).GetField("sSpawnAlarm", st);
            MethodInfo despawn = typeof(UnicornPool).GetMethod("DespawnAlarmCallBack", st, null, Type.EmptyTypes, null);
            if (fSpawn == null || despawn == null) throw new McpException("UnicornPool.sSpawnAlarm / DespawnAlarmCallBack not found");
            if (AlarmManager.Global == null) throw new McpException("no global alarm manager");
            string sw = "switch " + (on == true ? "on" : "off");
            Dictionary<string, object> r = new Dictionary<string, object>();
            if (op == "setup")
            {
                if (Household.PetHousehold == null) throw new McpException("no PetHousehold (Pets not loaded)");
                AlarmHandle cur = (AlarmHandle)fSpawn.GetValue(null);
                if (sFuaBefore != AlarmHandle.kInvalidHandle && cur != sFuaBefore) AlarmManager.Global.RemoveAlarm(sFuaBefore);  // the earlier arm's orphan
                UnicornPool.StartSpawnAlarm();
                sFuaBefore = (AlarmHandle)fSpawn.GetValue(null);
                if (sFuaBefore == AlarmHandle.kInvalidHandle || !(AlarmManager.Global.GetTimeLeft(sFuaBefore, TimeUnit.Hours) > 0f))
                    throw new McpException("StartSpawnAlarm left no live spawn alarm");
                sFuaC0 = (int[])c.Clone();
                sFuaTriggered = false;
                r["line"] = "unicornalarm force setup (" + sw + "): spawn alarm live, " + AlarmManager.Global.GetTimeLeft(sFuaBefore, TimeUnit.Hours).ToString("0.0") + " h left";
                return r;
            }
            if (sFuaC0 == null) throw new McpException("run op setup first");
            if (op == "trigger")
            {
                despawn.Invoke(null, null);
                sFuaTriggered = true;
                r["line"] = "unicornalarm force trigger (" + sw + "): DespawnAlarmCallBack ran";
                return r;
            }
            if (!sFuaTriggered) throw new McpException("run op trigger first");
            AlarmHandle after = (AlarmHandle)fSpawn.GetValue(null);
            bool live = AlarmManager.Global.GetTimeLeft(sFuaBefore, TimeUnit.Hours) > 0f;
            int would = c[14480] - sFuaC0[14480], kept = c[13840] - sFuaC0[13840], err = c[13841] - sFuaC0[13841];
            string verdict = after == AlarmHandle.kInvalidHandle && live ? "BROKEN" : on == true && after == sFuaBefore && kept > 0 ? "FIXED" : "NOBUG";
            r["line"] = "unicornalarm force (" + sw + "): spawn handle " + (after == AlarmHandle.kInvalidHandle ? "cleared" : after == sFuaBefore ? "kept" : "changed")
                + ", alarm " + (live ? "still live" : "gone") + "; deltas would 14480=" + would + ", fixed 13840=" + kept + ", errors 13841=" + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = kept; r["errors"] = err; r["verdict"] = verdict;
            return r;
        }
    }
}
