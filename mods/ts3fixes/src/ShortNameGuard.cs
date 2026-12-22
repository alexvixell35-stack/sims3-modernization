using System;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // shortnameguard (tuning kShortNameGuard, ON by default, crash guard; docs/4401).
    //
    // [verified, decompiled InteractionDefinitionUtilities.GuessShortInteractionNameFromType] the helper takes the definition
    // type's full name, cuts it after the last '.', then calls Substring(0, LastIndexOf('+')). For a definition class that is
    // not nested inside its interaction class there is no '+', so that is Substring(0, -1): ArgumentOutOfRangeException.
    // Two paths reach it: the base InteractionDefinition<,,>.GetInteractionName when the pair has no tuning, and
    // GetInteractionLocalizationKey when the tuning's ShortInteractionName is empty. [inferred] Every EA definition is a nested
    // Definition class, so the trigger is a mod's top-level definition class: the pie menu or the queue UI then throws a
    // script error naming the interaction.
    // Fix: a top-level definition class keeps its own short type name (what EA's code returns for the outer class of a
    // nested one). A nested definition goes through EA's body unchanged. The hook goes in only when the switch is on at load.
    //
    // Counters: [40010] top-level definition named (switch on), [40011] spare, [40012] errors, [40013] would (switch off:
    // EA's body runs and throws).
    public static partial class Fixes
    {
        const int kSngFixed = 40010, kSngErrors = 40012, kSngWould = 40013;

        static void ApplyShortNameGuard()
        {
            if (!ShortcutOn("shortnameguard")) return;
            Patch(typeof(InteractionDefinitionUtilities), "GuessShortInteractionNameFromType", null, typeof(SngHook), "GuessHook", "GuessOrig");
        }

        // Pure (also used by the check): the short name of a top-level definition type's full name; null when it is nested
        // (EA's own body handles those).
        internal static string SngTopLevelName(string fullName)
        {
            if (fullName == null) return null;
            string s = fullName.Substring(fullName.LastIndexOf('.') + 1);
            return s.IndexOf('+') < 0 ? s : null;
        }

        public static class SngHook
        {
            public static string GuessHook(InteractionObjectPair iop)
            {
                string top = null;
                try { if (iop != null && iop.InteractionDefinition != null) top = SngTopLevelName(iop.InteractionDefinition.GetType().FullName); }
                catch (Exception) { PatchCounters()[kSngErrors]++; }
                if (top == null) return GuessOrig(iop);
                if (!ShortcutOn("shortnameguard")) { PatchCounters()[kSngWould]++; return GuessOrig(iop); }  // EA's body throws here
                PatchCounters()[kSngFixed]++;
                return top;
            }
            public static string GuessOrig(InteractionObjectPair iop) { return null; } // the original
        }

        // ShortNameGuardCheck run|result (docs/4401). Read-only.
        public static object ShortNameGuardCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("shortnameguard");
            string line = "shortnameguard result (switch " + (on ? "on" : "off") + "): would 40013=" + c[kSngWould] + ", fixed 40010=" + c[kSngFixed]
                + ", fixed hh 40011=" + c[40011] + ", errors 40012=" + c[kSngErrors];
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "shortnameguard <run|result>";
            bool rows = SngTopLevelName("Ts3Mod.MyDefinition") == "MyDefinition" && SngTopLevelName("Sims3.Gameplay.Objects.Bed+Sleep+Definition") == null
                && SngTopLevelName("TopNoNamespace") == "TopNoNamespace";
            return "shortnameguard check: rows=" + rows + "; " + line;
        }
    }
}
