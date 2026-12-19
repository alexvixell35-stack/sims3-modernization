using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cavetentacle (tuning kCaveTentacle, off by default; docs/2153). EA bug fixes in Island Paradise's underwater caves.
    //
    // [verified, ilspycmd UnderwaterCave] Two paths stop a cave's tentacle for good:
    //  a) TentacleWaveUpdate (the cave's own AlwaysPersisted alarm callback) removes its alarm first, then returns early
    //     when StateMachineClient.Acquire returns null, without adding the alarm again. mTentacleWaveAlarm keeps the
    //     removed handle (not kInvalidHandle), so OnStartup does not add it again either.
    //     Fix: when EA's call ends with the handle unchanged (every other path ends in AddAlarm), the alarm is added
    //     again with EA's own interlude tunables and callback.
    //  b) Explore.AttemptToWarpDestinations adds the actor to the destination cave's mActorsReferencingMe. When the player
    //     declines the tunnel dialog, EA nulls mDestinationToWarpTo, so Cleanup never removes the actor from that list,
    //     and TentacleWaveUpdate waves only while the list is empty.
    //     Fix: after a declined warp (destination was a cave, now null), the actor is removed from that cave's list.
    // Object state only (EA's own alarm and list), no household or Sim data, so no hh twin.
    //
    // Counters: [10910] alarms added again after a failed acquire, [10911] actors dropped from a declined destination,
    // [10912] left to EA (switch off), [10913] errors. Check: CaveTentacleChecks.cs.
    public static partial class Fixes
    {
        const BindingFlags kCtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type sCtnExplore = typeof(UnderwaterCave).GetNestedType("Explore", kCtAll);
        static readonly FieldInfo sCtnDest = sCtnExplore == null ? null : sCtnExplore.GetField("mDestinationToWarpTo", kCtAll);
        static readonly FieldInfo sCtnAlarm = typeof(UnderwaterCave).GetField("mTentacleWaveAlarm", kCtAll);
        static readonly FieldInfo sCtnActors = typeof(UnderwaterCave).GetField("mActorsReferencingMe", kCtAll);
        static readonly FieldInfo sCtnMin = typeof(UnderwaterCave).GetField("kMinTentacleWaveInterlude", kCtAll);
        static readonly FieldInfo sCtnMax = typeof(UnderwaterCave).GetField("kMaxTentacleWaveInterlude", kCtAll);
        static readonly MethodInfo sCtnWave = typeof(UnderwaterCave).GetMethod("TentacleWaveUpdate", kCtAll, null, Type.EmptyTypes, null);

        internal static string CtMissing()
        {
            string m = "";
            if (sCtnExplore == null) m += "UnderwaterCave+Explore ";
            if (sCtnDest == null) m += "Explore.mDestinationToWarpTo ";
            if (sCtnAlarm == null) m += "UnderwaterCave.mTentacleWaveAlarm ";
            if (sCtnActors == null) m += "UnderwaterCave.mActorsReferencingMe ";
            if (sCtnMin == null || sCtnMax == null) m += "UnderwaterCave.k*TentacleWaveInterlude ";
            if (sCtnWave == null) m += "UnderwaterCave.TentacleWaveUpdate ";
            return m.Trim();
        }

        static void ApplyCaveTentacle()
        {
            string m = CtMissing();
            if (m.Length > 0) { AppliedLog().Add("cavetentacle: members not found (" + m + "), not patched"); return; }
            Patch(typeof(UnderwaterCave), "TentacleWaveUpdate", Type.EmptyTypes, typeof(CtWaveHook), "WaveHook", "WaveOrig");
            Patch(sCtnExplore, "AttemptToWarpDestinations", Type.EmptyTypes, typeof(CtWarpHook), "WarpHook", "WarpOrig");
        }

        // Pure: a) 0 = nothing, 1 = add the alarm again, 2 = left to EA (off)
        internal static int CtRearm(bool on, bool handleUnchanged, bool caveLive)
        {
            if (!handleUnchanged || !caveLive) return 0;
            return on ? 1 : 2;
        }

        // Pure: b) 0 = nothing, 1 = drop the actor from the destination cave's list, 2 = left to EA (off)
        internal static bool CtDeclined(bool destWasCave, bool destNowNull) { return destWasCave && destNowNull; }
        internal static int CtDrop(bool on, bool declined, bool actorListed)
        {
            if (!declined || !actorListed) return 0;
            return on ? 1 : 2;
        }

        public class CtWaveHook
        {
            public void WaveHook()
            {
                UnderwaterCave cave = (UnderwaterCave)(object)this;
                AlarmHandle before = AlarmHandle.kInvalidHandle;
                bool read = false;
                try { before = (AlarmHandle)sCtnAlarm.GetValue(cave); read = true; }
                catch (Exception) { PatchCounters()[10913]++; }
                WaveOrig();
                if (!read) return;
                try
                {
                    AlarmHandle after = (AlarmHandle)sCtnAlarm.GetValue(cave);
                    int d = CtRearm(ShortcutOn("cavetentacle"), after == before, cave.InWorld && !cave.HasBeenDestroyed);
                    if (d == 2) PatchCounters()[10912]++;
                    else if (d == 1)
                    {
                        float time = RandomUtil.GetFloat((float)sCtnMin.GetValue(null), (float)sCtnMax.GetValue(null));
                        AlarmTimerCallback cb = (AlarmTimerCallback)Fixes.Bind(typeof(AlarmTimerCallback), cave, sCtnWave);
                        sCtnAlarm.SetValue(cave, cave.AddAlarm(time, TimeUnit.Hours, cb, "Alarm for Underwater Cave Tentacle Wave", AlarmType.AlwaysPersisted));
                        PatchCounters()[10910]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[10913]++; }
            }

            public void WaveOrig() { } // UnderwaterCave.TentacleWaveUpdate
        }

        public abstract class CtWarpHook : Interaction<Sim, UnderwaterCave>
        {
            public bool WarpHook()
            {
                UnderwaterCave dest = null;
                try { dest = sCtnDest.GetValue(this) as UnderwaterCave; }
                catch (Exception) { PatchCounters()[10913]++; }
                bool result = WarpOrig();
                if (dest == null) return result;
                try
                {
                    Sim sim = Actor;
                    List<Sim> list = sCtnActors.GetValue(dest) as List<Sim>;
                    bool declined = CtDeclined(true, sCtnDest.GetValue(this) == null);
                    int d = CtDrop(ShortcutOn("cavetentacle"), declined, sim != null && list != null && list.Contains(sim));
                    if (d == 2) PatchCounters()[10912]++;
                    else if (d == 1)
                    {
                        while (list.Remove(sim)) { }  // EA may have added it twice (after WaitForTentacle reset the cave)
                        PatchCounters()[10911]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[10913]++; }
                return result;
            }

            public bool WarpOrig() { return false; } // UnderwaterCave+Explore.AttemptToWarpDestinations
        }
    }
}
