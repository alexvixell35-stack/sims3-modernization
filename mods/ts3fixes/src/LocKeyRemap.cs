using System;
using System.Reflection;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lockeyremap (tuning kLocKeyRemap, on by default; docs/2202). EA bug fix: text the player never sees.
    //
    // [verified, decompiled + string tables] Two texts EA's running code asks for have no English text in any installed pack
    // (base, EP1-EP11, SP1-SP9), so the game shows an empty notice or tooltip; the text EA wrote for the same message is
    // under a sibling key (LocKeyRemapCore.kPairs). Each is asked through a private LocalizeString(name, ...) of its own
    // class that puts the class's path in front, and the hooks sit there. Localization.GetLocalizeSpeciesString, where the hook was first,
    // is compiled before ts3fixes loads and refuses every hook (in every load that logged it). A key a strings mod adds is
    // kept (looked up first). Text only: no Sim, household or save data, so no hh variant. Installed from Apply, before
    // either class shows its first text; the switch is read at each call.
    //
    // Counters: [11800] keys swapped, [11801] asked key kept (it has text now), [11802] errors, [16250] would (switch off:
    // a listed key without text asked, EA's empty text kept).
    // Check: tools/selftest/lockeyremap (offline rule).
    public static partial class Fixes
    {
        static void ApplyLocKeyRemap()
        {
            Type[] sig = new Type[] { typeof(string), typeof(object[]) };
            Patch(typeof(LongTermRelationship), "LocalizeString", sig, typeof(LkrHook), "BffHook", "BffOrig");
            Patch(typeof(VideoGameSystemBase).GetNestedType("PlayVideoGameSystem", BindingFlags.NonPublic), "LocalizeString", sig, typeof(LkrHook), "GameHook", "GameOrig");
        }

        static bool LkrHas(string key)
        {
            string s;
            return StringTable.GetLocalizedString(key, out s);
        }

        // The sibling key when it is to be used, else null (EA's own lookup runs).
        static string LkrSibling(string prefix, string name)
        {
            if (name == null) return null;
            try
            {
                string key = prefix + name;
                if (!LocKeyRemapCore.Map().ContainsKey(key)) return null;
                string to = LocKeyRemapCore.Pick(true, key, LkrHas);
                if (to == key) { PatchCounters()[11801]++; return null; }
                if (!ShortcutOn("lockeyremap")) { PatchCounters()[16250]++; return null; }
                PatchCounters()[11800]++;
                return to;
            }
            catch (Exception) { PatchCounters()[11802]++; return null; }
        }

        public class LkrHook
        {
            public static string BffHook(string name, params object[] parameters)
            {
                string to = LkrSibling(LocKeyRemapCore.kBffPrefix, name);
                return to != null ? Localization.LocalizeString(to, parameters) : BffOrig(name, parameters);
            }
            public static string BffOrig(string name, params object[] parameters) { return null; } // receives LongTermRelationship.LocalizeString's original body

            public static string GameHook(string name, params object[] parameters)
            {
                string to = LkrSibling(LocKeyRemapCore.kGamePrefix, name);
                return to != null ? Localization.LocalizeString(to, parameters) : GameOrig(name, parameters);
            }
            public static string GameOrig(string name, params object[] parameters) { return null; } // receives VideoGameSystemBase.PlayVideoGameSystem.LocalizeString's original body
        }
    }
}
