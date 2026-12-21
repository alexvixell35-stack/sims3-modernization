using System;
using System.Reflection;
using Sims3.Gameplay.UI;

namespace Ts3Fixes
{
    // docs/2074, savestaleflag (default on, one switch: session UI state, no hh twin). OptionsModel.SaveGame sets mSaveInProgress and the async
    // SaveGameTask clears it at its end; a save started right before travel (NRaas Traveler: SaveGame(false, true, true)) dies with the old world,
    // so the flag stays true in the new world and Mirror / Dresser / TattooChair ... refuse. Once per world load, when the world has finished
    // loading, the flag is cleared. No polling. Rule in SaveStaleFlag1216Core.cs.
    // Counters (PatchCounters): [24600] would (a stale flag seen at world start with the switch off: left as is; the read is the same
    // on and off), [24601] fixed (flag cleared), [24602] errors. SaveStaleFlagCheck: status / result.
    public static partial class Fixes
    {
        static FieldInfo sSsfField;
        static bool sSsfLooked;
        const int kSsfWould = 24600, kSsfFixed = 24601, kSsfErrors = 24602;

        static bool SsfFlag()
        {
            if (!sSsfLooked) { sSsfLooked = true; sSsfField = typeof(OptionsModel).GetField("mSaveInProgress", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); }
            if (sSsfField == null || Responder.Instance == null || Responder.Instance.OptionsModel == null) return false;
            return (bool)sSsfField.GetValue(Responder.Instance.OptionsModel);
        }

        // called from CbWorldLoaded (World.OnWorldLoadFinishedEventHandler)
        static void SsfWorldLoaded()
        {
            int[] c = PatchCounters();
            try
            {
                bool flag = SsfFlag();
                if (flag && !ShortcutOn("savestaleflag")) { c[kSsfWould]++; return; } // switch off: EA's stale flag stays
                if (!SaveStaleFlag1216Core.ShouldClear(ShortcutOn("savestaleflag"), flag)) return;
                sSsfField.SetValue(Responder.Instance.OptionsModel, false);
                c[kSsfFixed]++;
                string w = ""; try { w = Sims3.SimIFace.GameUtils.GetCurrentWorld().ToString(); } catch (Exception) { }
                DiagLine("savestaleflag: cleared a stale save-in-progress flag at world start (world=" + w + ")");
            }
            catch (Exception) { c[kSsfErrors]++; }
        }

        // 'status': switch, cleared count, the current flag value.
        // 'result': one line "savestaleflag result (switch on|off): would 24600=, fixed 24601=, errors 24602=" (also to ts3native.log).
        public static string SaveStaleFlagCheck(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "savestaleflag result (switch " + (ShortcutOn("savestaleflag") ? "on" : "off") + "): would " + kSsfWould + "=" + c[kSsfWould]
                    + ", fixed " + kSsfFixed + "=" + c[kSsfFixed] + ", errors " + kSsfErrors + "=" + c[kSsfErrors];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "savestaleflag <status|result>";
            string flag = "?";
            try { if (sSsfLooked || SsfFlag()) flag = SsfFlag() ? "1" : "0"; } catch (Exception) { }
            return "savestaleflag: status field=" + (sSsfField != null ? "1" : "0") + " cleared=" + c[kSsfFixed] + " flag=" + flag + " errors=" + c[kSsfErrors]
                + " switches=" + (ShortcutOn("savestaleflag") ? "1" : "0");
        }
    }
}
