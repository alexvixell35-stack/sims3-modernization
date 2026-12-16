using System;
using System.Reflection;
using Sims3.Gameplay.UI;

namespace Ts3Fixes
{
    // docs/2074, savestaleflag (default on, one switch: session UI state, no hh twin). OptionsModel.SaveGame sets mSaveInProgress and the async
    // SaveGameTask clears it at its end; a save started right before travel (NRaas Traveler: SaveGame(false, true, true)) dies with the old world,
    // so the flag stays true in the new world and Mirror / Dresser / TattooChair ... refuse. Once per world load, when the world has finished
    // loading, the flag is cleared. No polling. Rule in SaveStaleFlag1216Core.cs; numbers are statics read by SaveStaleFlagCheck.
    public static partial class Fixes
    {
        static FieldInfo sSsfField;
        static bool sSsfLooked;
        static int sSsfCleared, sSsfErrors;

        static bool SsfFlag()
        {
            if (!sSsfLooked) { sSsfLooked = true; sSsfField = typeof(OptionsModel).GetField("mSaveInProgress", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); }
            if (sSsfField == null || Responder.Instance == null || Responder.Instance.OptionsModel == null) return false;
            return (bool)sSsfField.GetValue(Responder.Instance.OptionsModel);
        }

        // called from CbWorldLoaded (World.OnWorldLoadFinishedEventHandler)
        static void SsfWorldLoaded()
        {
            try
            {
                if (!SaveStaleFlag1216Core.ShouldClear(ShortcutOn("savestaleflag"), SsfFlag())) return;
                sSsfField.SetValue(Responder.Instance.OptionsModel, false);
                sSsfCleared++;
                string w = ""; try { w = Sims3.SimIFace.GameUtils.GetCurrentWorld().ToString(); } catch (Exception) { }
                DiagLine("savestaleflag: cleared a stale save-in-progress flag at world start (world=" + w + ")");
            }
            catch (Exception) { sSsfErrors++; }
        }

        // 'status': switch, cleared count, the current flag value
        public static string SaveStaleFlagCheck(string op)
        {
            if (op != "status") return "savestaleflag <status>";
            string flag = "?";
            try { if (sSsfLooked || SsfFlag()) flag = SsfFlag() ? "1" : "0"; } catch (Exception) { }
            return "savestaleflag: status field=" + (sSsfField != null ? "1" : "0") + " cleared=" + sSsfCleared + " flag=" + flag + " errors=" + sSsfErrors
                + " switches=" + (ShortcutOn("savestaleflag") ? "1" : "0");
        }
    }
}
