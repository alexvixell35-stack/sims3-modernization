using System;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // jazzparamremap (tuning kJazzParamRemap, off by default; docs/2211). EA bug fix: an animation choice that never
    // reaches the animation.
    //
    // [verified, decompiled + ilspycmd + JAZZ resources] Two interactions set a jazz parameter by a name their state
    // machine does not define, so the value is dropped and the machine plays its default branch
    // (JazzParamRemapCore.kPairs): pool PerformForTips always plays the trick-success animation (default yes), the pet
    // rock's Play always plays the counter-height animation (default Counter). The hooks sit on
    // StateMachineClient.SetParameter(string, YesOrNo) (every bool overload ends there) and SetParameter(string, object)
    // (enum values) and swap only the listed name for the listed machine; everything else passes through. Animation
    // only: no Sim, household or save data, so no hh variant. Installed only when the package turns the switch on
    // (ApplyTuned).
    //
    // Counters: [11950] names swapped, [11951] listed name seen while the switch is off at runtime, [11952] errors.
    // Check: tools/selftest/jazzparamremap (offline rule).
    public static partial class Fixes
    {
        static void ApplyJazzParamRemap()
        {
            if (!Instantiator.kJazzParamRemap) return;  // installed only when the package turns it on (called from ApplyTuned)
            Patch(typeof(StateMachineClient), "SetParameter", new Type[] { typeof(string), typeof(YesOrNo) }, typeof(JprHook), "YesNoHook", "YesNoOrig");
            Patch(typeof(StateMachineClient), "SetParameter", new Type[] { typeof(string), typeof(object) }, typeof(JprHook), "ObjHook", "ObjOrig");
        }

        // The listed pairs are rare, so the switch is read only after a pair matched.
        static string JprName(object smc, string paramName)
        {
            if (paramName == null) return paramName;
            try
            {
                StateMachineClient c = smc as StateMachineClient;
                if (c == null) return paramName;
                string to = JazzParamRemapCore.Pick(true, c.Name, paramName);
                if ((object)to == (object)paramName) return paramName;
                if (!ShortcutOn("jazzparamremap")) { PatchCounters()[11951]++; return paramName; }
                PatchCounters()[11950]++;
                return to;
            }
            catch (Exception) { PatchCounters()[11952]++; return paramName; }
        }

        public class JprHook
        {
            public void YesNoHook(string paramName, YesOrNo paramValue)
            {
                YesNoOrig(JprName(this, paramName), paramValue);
            }
            public void YesNoOrig(string paramName, YesOrNo paramValue) { } // receives StateMachineClient.SetParameter(string, YesOrNo)'s original body

            public void ObjHook(string paramName, object paramValue)
            {
                ObjOrig(JprName(this, paramName), paramValue);
            }
            public void ObjOrig(string paramName, object paramValue) { } // receives StateMachineClient.SetParameter(string, object)'s original body
        }
    }
}
