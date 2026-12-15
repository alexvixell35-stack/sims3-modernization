using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of UniFix1215.cs (docs/2055). Self-check: tools/selftest/unifix1215.
    public static class UniFix1215Core
    {
        // scholarshipprobation: EA sets onProbation on the first term under C and never clears it after a passing term.
        // Clear it when the term passed (credits earned, grade at or over C) and the aid is still a scholarship.
        public static bool ClearProbation(bool stillScholarship, int creditsEarned, float gradePercent, float gradeC)
        {
            return stillScholarship && creditsEarned > 0 && gradePercent >= gradeC;
        }

        // classsocializetime: EA keeps one "last time" for the one shared tone object. The fix keeps one per interaction
        // instance: the stored time when there is one, else EA's shared value (a Sim already in the tone at load).
        public static T LastFor<T>(Dictionary<object, T> perInstance, object instance, T shared)
        {
            T t;
            return instance != null && perInstance.TryGetValue(instance, out t) ? t : shared;
        }
    }
}
