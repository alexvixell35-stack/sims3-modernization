using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // crystalrearm (tuning kCrystalRearm, ON by default, restores EA intent; docs/2114).
    //
    // [verified, decompiled CrystalPlant] A charged crystal plant loses kLostChargeEPU (-10) every kLostChargeTime (8 h): ModifyEPUs
    // starts the "ReduceChargeAlarm" (AlarmType.DeleteOnReset) while the level stays above 0, and its callback calls ModifyEPUs
    // again. ModifyEPUs is the only caller of StartReduceChargeAlarm. DoReset runs the base reset (which deletes the alarm) and
    // then Cleanup -> ClearReduceChargeAlarm; the charge level and type are kept and nothing starts the alarm again. OnStartup
    // only adds interactions. So after any reset of the plant (a Sim using it is reset, a debug or mod reset, stuck recovery) the
    // plant keeps its charge and charge type for good and keeps charging its flowers. The alarm is persisted (DeleteOnReset is
    // below NeverPersisted), so a healthy plant keeps it over save and load, and a plant saved in the broken state stays broken.
    // Fix: (a) after EA's DoReset, a charged plant (type not Neutral, level above 0) whose handle is invalid gets EA's own
    // StartReduceChargeAlarm(kLostChargeTime), the call ModifyEPUs makes; (b) at each world load, one pass over the world's
    // crystal plants does the same for a plant saved without its alarm. A destroyed plant is left alone (Dispose is not hooked).
    // No Sim is touched. The DoReset hook goes in only when the switch is on at load; the load pass counts either way.
    //
    // Counters: [27408] would (a charged plant left without its alarm, switch off: after a reset or seen at load), [27409] alarm
    // started again after a reset, [27410] alarm started again at world load, [27411] errors. Check: CrystalRearmChecks.cs.
    public static partial class Fixes
    {
        const int kCprWould = 27408, kCprReset = 27409, kCprLoad = 27410, kCprErrors = 27411;

        static readonly FieldInfo sCprLevel = typeof(CrystalPlant).GetField("mCurrentEPULevel", kInstAll);
        static readonly FieldInfo sCprType = typeof(CrystalPlant).GetField("mCurrentChargeType", kInstAll);
        static readonly FieldInfo sCprHandle = typeof(CrystalPlant).GetField("mReduceChargeAlarmHandle", kInstAll);
        static readonly MethodInfo sCprStart = typeof(CrystalPlant).GetMethod("StartReduceChargeAlarm", kInstAll, null, new Type[] { typeof(float) }, null);

        static bool CprMembers() { return sCprLevel != null && sCprType != null && sCprHandle != null && sCprStart != null; }

        static void ApplyCrystalRearm()
        {
            if (!ShortcutOn("crystalrearm")) return;
            if (!CprMembers()) { AppliedLog().Add("crystalrearm: not found: CrystalPlant members, not patched"); return; }
            Type ri = typeof(GameObject).GetNestedType("ResetInformation", BindingFlags.Public | BindingFlags.NonPublic);
            if (ri == null) { AppliedLog().Add("crystalrearm: not found: GameObject+ResetInformation, not patched"); return; }
            Patch(typeof(CrystalPlant), "DoReset", new Type[] { ri }, typeof(CprHook), "ResetHook", "ResetOrig");
        }

        // Pure (also used by the check): 0 leave alone, 1 would (switch off), 2 start EA's alarm again.
        internal static int CprAction(bool on, bool destroyed, bool neutral, float level, bool handleValid)
        {
            if (destroyed || neutral || !(level > 0f) || handleValid) return 0;
            return on ? 2 : 1;
        }

        // Reads the plant and, when it is charged with no alarm, starts EA's alarm again (on) or counts it (off).
        static int CprFix(CrystalPlant p, int fixedSlot)
        {
            if (p == null || !CprMembers()) return 0;
            bool neutral = (CrystalPlant.ChargeTypes)sCprType.GetValue(p) == CrystalPlant.ChargeTypes.Neutral;
            bool valid = (AlarmHandle)sCprHandle.GetValue(p) != AlarmHandle.kInvalidHandle;
            int act = CprAction(ShortcutOn("crystalrearm"), p.HasBeenDestroyed, neutral, (float)sCprLevel.GetValue(p), valid);
            int[] c = PatchCounters();
            if (act == 1) c[kCprWould]++;
            else if (act == 2)
            {
                sCprStart.Invoke(p, new object[] { CrystalPlant.kLostChargeTime });
                c[fixedSlot]++;
            }
            return act;
        }

        // Every world load: a charged plant saved without its alarm (reset before the save) gets it back.
        internal static void CrystalRearmWorldLoad()
        {
            try
            {
                if (!CprMembers()) return;
                foreach (CrystalPlant p in Sims3.Gameplay.Queries.GetObjects<CrystalPlant>())
                {
                    try { CprFix(p, kCprLoad); }
                    catch (Exception) { PatchCounters()[kCprErrors]++; }
                }
            }
            catch (Exception) { PatchCounters()[kCprErrors]++; }
        }

        public class CprHook
        {
            public void ResetHook(object resetInformation)
            {
                ResetOrig(resetInformation);
                try { CprFix((object)this as CrystalPlant, kCprReset); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCprErrors]++; }
            }
            public void ResetOrig(object resetInformation) { } // receives CrystalPlant.DoReset's original body
        }
    }
}
