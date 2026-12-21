using System;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lockeyremap (tuning kLocKeyRemap, off by default; docs/2202). EA bug fix: text the player never sees.
    //
    // [verified, decompiled + string tables] Eleven keys EA code asks for have no English text in any installed pack
    // (base, EP1-EP11, SP1-SP9), so the game shows an empty tooltip, notice, menu name or dialog line; the text EA wrote for
    // the same message is under a sibling key (LocKeyRemapCore.kPairs). Every Localization.LocalizeString overload first
    // calls Localization.GetLocalizeSpeciesString(ref entryKey, ...), and goes on with entryKey after it, so the hook there
    // swaps the key once for all of them. A key a strings mod adds is kept (looked up first). Text only: no Sim,
    // household or save data, so no hh variant. Installed only when the package turns the switch on (ApplyTuned).
    //
    // Counters: [11800] keys swapped, [11801] asked key kept (it has text now), [11802] errors, [16250] would (switch off:
    // a listed key without text asked, EA's empty text kept).
    // Check: tools/selftest/lockeyremap (offline rule).
    public static partial class Fixes
    {
        static void ApplyLocKeyRemap()
        {
            if (!Instantiator.kLocKeyRemap) return;  // installed only when the package turns it on (called from ApplyTuned)
            Patch(typeof(Localization), "GetLocalizeSpeciesString", new Type[] { typeof(string).MakeByRefType(), typeof(string).MakeByRefType(), typeof(object[]) },
                typeof(LkrHook), "SpeciesHook", "SpeciesOrig");
        }

        static bool LkrHas(string key)
        {
            string s;
            return StringTable.GetLocalizedString(key, out s);
        }

        public class LkrHook
        {
            public static bool SpeciesHook(ref string entryKey, out string localizedString, params object[] parameters)
            {
                if (entryKey != null && LocKeyRemapCore.Map().ContainsKey(entryKey))
                {
                    try
                    {
                        string to = LocKeyRemapCore.Pick(true, entryKey, LkrHas);
                        if (!ShortcutOn("lockeyremap")) { if ((object)to != (object)entryKey) PatchCounters()[16250]++; }  // would (switch off): EA's empty key kept
                        else if ((object)to != (object)entryKey) { entryKey = to; PatchCounters()[11800]++; }
                        else PatchCounters()[11801]++;
                    }
                    catch (Exception) { PatchCounters()[11802]++; }
                }
                return SpeciesOrig(ref entryKey, out localizedString, parameters);
            }
            public static bool SpeciesOrig(ref string entryKey, out string localizedString, params object[] parameters) { localizedString = null; return false; } // receives Localization.GetLocalizeSpeciesString's original body
        }
    }
}
