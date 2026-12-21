using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // portalintroretry / portalintroretryhh (docs/2141) [verified, ilspycmd TimePortal]: the Into the Future portal intro
    //   (TimePortal.TrySpawnTimePortal, run by SetupIntroAlarm) first drops its retry alarm (ClearIntroAlarm), then creates
    //   the portal out of world and returns when Sim.ActiveActor or its LotHome is null: no retry is armed, so the intro does
    //   not come back this session, and the new portal object stays out of world. Fix: in that case EA's body is skipped and
    //   EA's own retry is armed the way SetupIntroAlarm does when it cannot spawn yet (10 sim-minutes, "RepeatSpawnPortalAlarm",
    //   NeverPersisted, kept in sRepeatUntilSpawnedAlarm). The portal goes to the active household, so both switches must be on.
    //   Members missing or any error: EA's body runs. Counters [10710] retries armed, [10711] errors (EA ran), [16181] would arm (off).
    public static partial class Fixes
    {
        const BindingFlags kPirAll = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo sPirAlarm = typeof(TimePortal).GetField("sRepeatUntilSpawnedAlarm", kPirAll);
        static readonly MethodInfo sPirSetup = typeof(TimePortal).GetMethod("SetupIntroAlarm", kPirAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sPirClear = typeof(TimePortal).GetMethod("ClearIntroAlarm", kPirAll, null, Type.EmptyTypes, null);

        internal static string PirMissing()
        {
            string m = "";
            if (sPirAlarm == null) m += "sRepeatUntilSpawnedAlarm ";
            if (sPirSetup == null) m += "SetupIntroAlarm ";
            if (sPirClear == null) m += "ClearIntroAlarm ";
            return m.Trim();
        }

        static void ApplyPortalIntroRetry()
        {
            string miss = PirMissing();
            if (miss.Length > 0) { AppliedLog().Add("portalintroretry: not found: " + miss); return; }
            Patch(typeof(TimePortal), "TrySpawnTimePortal", typeof(PortalIntroRetryHook), "SpawnHook", "SpawnOrig");
        }

        public class PortalIntroRetryHook
        {
            public static void SpawnHook()
            {
                bool retry = false;
                try
                {
                    if (!ShortcutOn("portalintroretry") || !ShortcutOn("portalintroretryhh"))
                    {
                        // Off: the same read-only test counts would-fix [16181]; EA's body runs unchanged.
                        Sim offActive = Sim.ActiveActor;
                        if (PortalIntroRetryCore.Retry(true, TimePortal.TimePortalExists(), TimePortal.CanRunIntroSpawn, offActive != null && offActive.LotHome != null))
                            PatchCounters()[16181]++;
                    }
                    else
                    {
                        Sim active = Sim.ActiveActor;
                        retry = PortalIntroRetryCore.Retry(true, TimePortal.TimePortalExists(), TimePortal.CanRunIntroSpawn, active != null && active.LotHome != null);
                        if (retry)
                        {
                            AlarmTimerCallback cb = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), sPirSetup);
                            sPirClear.Invoke(null, null);
                            sPirAlarm.SetValue(null, AlarmManager.Global.AddAlarm(10f, TimeUnit.Minutes, cb, "RepeatSpawnPortalAlarm", AlarmType.NeverPersisted, null));
                            PatchCounters()[10710]++;
                        }
                    }
                }
                catch (Exception) { PatchCounters()[10711]++; retry = false; }
                if (!retry) SpawnOrig();
            }
            public static void SpawnOrig() { }
        }
    }
}
