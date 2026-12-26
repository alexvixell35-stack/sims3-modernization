using System;
using System.Reflection;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // antitvorder harness check (docs/3112). Read-only.
    public static partial class Fixes
    {
        // AntiTvOrderCheck run: the type test. Rows: null and a plain object are not a TV (answered without EA's body);
        //   EA's callback is found with the signature the swap needs.
        //   result  one line "antitvorder result (switch on|off): would 32296=, skipped 32297=, errors 32298="
        //           (also to ts3native.log for the queue's logRequire)
        public static object AntiTvOrderCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("antitvorder");
            string tail = "would 32296=" + c[kAtvWould] + ", skipped 32297=" + c[kAtvSkipped] + ", errors 32298=" + c[kAtvErrors];
            if (what == "result")
            {
                string line = "antitvorder result (switch " + (on ? "on" : "off") + "): " + tail;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "antitvorder <run|result>";
            MethodInfo m = typeof(TraitListener).GetMethod("OnObjectDeletedForAntiTV", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Event) }, null);
            bool rows = !AtvIsTv(null) && !AtvIsTv(new object()) && !AtvIsTv("tv") && m != null && m.ReturnType == typeof(ListenerAction);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "antitvorder check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; " + tail;
        }
    }
}
