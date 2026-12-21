using System;
using System.Reflection;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // unicornalarm (tuning kUnicornAlarm, ON by default, restores EA intent; docs/2624).
    //
    // [verified, decompiled UnicornPool; EA's PostWorldInitializers list (Pets, EP5) runs init="StartSpawnAlarm"
    // shutdown="Shutdown"] StartSpawnAlarm adds two REPEATING alarms (AddAlarmDay, every day) and keeps their handles in
    // sSpawnAlarm / sDespawnAlarm; Shutdown removes both by handle. But SpawnAlarmCallBack sets sSpawnAlarm = kInvalidHandle
    // on every run, and DespawnAlarmCallBack sets sSpawnAlarm (not sDespawnAlarm, a copy-paste slip) = kInvalidHandle too.
    // After the first evening the spawn alarm is still live but its handle is gone, so Shutdown's RemoveAlarm(sSpawnAlarm)
    // misses it: the daily unicorn spawn alarm outlives the world's shutdown. (Whether the next world's alarm manager still
    // holds it depends on the engine's world teardown: AlarmManager's LotId setter copies the old global queue into a new
    // global manager, and ShutdownGlobalAlarmManager has no managed caller. Not proven either way; the handle is wrong in
    // every case.)
    // Fix: the two callbacks keep both handles (a repeating alarm's handle stays valid after it fires); EA's spawn and despawn
    // run unchanged. Shutdown then removes both alarms, as written.
    //
    // Counters: [13840] handles kept after a callback cleared one, [13841] errors.
    public static partial class Fixes
    {
        const int kUaKept = 13840, kUaErrors = 13841;
        static readonly FieldInfo sUaSpawn = typeof(UnicornPool).GetField("sSpawnAlarm", kStaticAll);
        static readonly FieldInfo sUaDespawn = typeof(UnicornPool).GetField("sDespawnAlarm", kStaticAll);

        static void ApplyUnicornAlarm()
        {
            if (!ShortcutOn("unicornalarm")) return;
            if (sUaSpawn == null || sUaDespawn == null) { AppliedLog().Add("unicornalarm: not found: UnicornPool.sSpawnAlarm / sDespawnAlarm (EA's callbacks stay)"); return; }
            Patch(typeof(UnicornPool), "SpawnAlarmCallBack", Type.EmptyTypes, typeof(UaHook), "SpawnHook", "SpawnOrig");
            Patch(typeof(UnicornPool), "DespawnAlarmCallBack", Type.EmptyTypes, typeof(UaHook), "DespawnHook", "DespawnOrig");
        }

        // Pure (also used by the check): the handle to keep after a callback. EA cleared it (after == invalid) while it was set
        // before: put the old one back; anything else EA did stands.
        internal static bool UaRestore(bool validBefore, bool validAfter)
        {
            return validBefore && !validAfter;
        }

        static void UaKeep(FieldInfo f, AlarmHandle before)
        {
            AlarmHandle after = (AlarmHandle)f.GetValue(null);
            if (!UaRestore(before != AlarmHandle.kInvalidHandle, after != AlarmHandle.kInvalidHandle)) return;
            f.SetValue(null, before);
            PatchCounters()[kUaKept]++;
        }

        static void UaAround(bool spawn)
        {
            AlarmHandle s = AlarmHandle.kInvalidHandle, d = AlarmHandle.kInvalidHandle;
            bool on = false;
            try
            {
                on = ShortcutOn("unicornalarm");
                if (on) { s = (AlarmHandle)sUaSpawn.GetValue(null); d = (AlarmHandle)sUaDespawn.GetValue(null); }
            }
            catch (Exception) { PatchCounters()[kUaErrors]++; on = false; }
            try
            {
                if (spawn) UaHook.SpawnOrig(); else UaHook.DespawnOrig();
            }
            finally
            {
                if (on)
                {
                    try { UaKeep(sUaSpawn, s); UaKeep(sUaDespawn, d); }
                    catch (Exception) { PatchCounters()[kUaErrors]++; }
                }
            }
        }

        public class UaHook
        {
            public static void SpawnHook() { UaAround(true); }
            public static void SpawnOrig() { } // receives UnicornPool.SpawnAlarmCallBack's original body
            public static void DespawnHook() { UaAround(false); }
            public static void DespawnOrig() { } // receives UnicornPool.DespawnAlarmCallBack's original body
        }

        // UnicornAlarmCheck run|result (read-only). Rows: a handle EA cleared is put back; a handle that stayed or was never
        // set is left alone. live: both handles and whether the alarm manager still knows them (time left).
        public static object UnicornAlarmCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "unicornalarm: kept 13840=" + c[13840] + ", errors 13841=" + c[13841];
            if (what == "result") return counters;
            if (what != "run") return "unicornalarm <run|result>";
            bool on = ShortcutOn("unicornalarm");
            bool rows = UaRestore(true, false) && !UaRestore(true, true) && !UaRestore(false, false) && !UaRestore(false, true);
            string live = "no handles";
            try
            {
                if (sUaSpawn != null && sUaDespawn != null && AlarmManager.Global != null)
                {
                    AlarmHandle s = (AlarmHandle)sUaSpawn.GetValue(null), d = (AlarmHandle)sUaDespawn.GetValue(null);
                    live = "spawn " + (s == AlarmHandle.kInvalidHandle ? "cleared" : AlarmManager.Global.GetTimeLeft(s, TimeUnit.Hours).ToString("0.0") + " h")
                        + ", despawn " + (d == AlarmHandle.kInvalidHandle ? "cleared" : AlarmManager.Global.GetTimeLeft(d, TimeUnit.Hours).ToString("0.0") + " h");
                }
            }
            catch (Exception e) { live = "error " + e.GetType().Name; }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "unicornalarm check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + live + "; hooks=" + EpSwapCount(typeof(UaHook))
                + "/2; verdict: " + verdict + "; " + counters;
        }
    }
}
