using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // travelsavenote (docs/12658), ON by default (EA bug). No tuning change, nothing new in a save, the trip goes on as before.
    // Leaving a world for a trip, coming home and editing another town all save the world that is left. EA puts the answer of LoadSaveManager.SaveTravel
    // in a local that nothing reads (GameStates.SwitchWorlds twice, EditOtherTownSwitchWorlds), so a failed save goes unnoticed. An ordinary save shows a
    // message for the same answer (OptionsModel.SaveGame): 0 = saved, everything else an eLoadSaveErrorCode, 12 = the world file.
    // The worlds change right after it, so the text waits in a plain static and is shown a minute into the next world. In Edit Town no minute passes;
    // it then waits for the world after that. The hook itself is CbSaveHook.SaveTravelHook (CloudedBorn.cs).
    // The text belongs to one game. Every trip and every step of Edit Town saves with SaveTravel first, so a world that loads without one (a save loaded, a new
    // game) drops it, and so does a world of another game: the game id stays the same over a trip, only the main menu makes a new one (docs/12658).
    public static partial class Fixes
    {
        const int kTsn = 121380;  // failed travel saves (off) / kept for a notice (on) / errors / notices shown / notices dropped, another game was loaded
        internal const string kTsnText = "This was the save made on leaving that town. What happened there since the last good save may be missing. "
            + "Your saved game on disk stays as it was until you save again.";
        static readonly List<string> sTsnPending = new List<string>();
        static ulong sTsnGame;  // the game the waiting texts belong to
        static bool sTsnTrip;   // a travel save ran since the last world was loaded
        static AlarmHandle sTsnAlarm = AlarmHandle.kInvalidHandle;

        static void ApplyTravelSaveNote()
        {
            World.OnWorldLoadFinishedEventHandler -= TsnWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += TsnWorldLoaded;
        }

        // Right after the travel save, the world that was saved is still there.
        static void TsnAfter(uint result)
        {
            sTsnTrip = true;
            if (result == 0) return;
            int[] c = PatchCounters();
            try
            {
                if (!ShortcutOn("travelsavenote")) { c[kTsn]++; return; }
                string town = TsnTown();
                DiagLine("travelsavenote: the save on leaving " + town + " failed: error " + result + " (" + (LoadSaveManager.eLoadSaveErrorCode)result + ")");
                // EA's own text of the ordinary save, in the player's language
                string text = town + ": " + Localization.LocalizeString("Ui/Caption/Options:SaveGameFailErrorCode", (int)result) + "\n\n" + kTsnText;
                ulong game = LoadSaveManager.GetCurrentGameGuid();
                if (game != sTsnGame) sTsnPending.Clear();
                sTsnGame = game;
                if (!sTsnPending.Contains(text)) sTsnPending.Add(text);
                c[kTsn + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTsn + 2]++; }
        }

        static string TsnTown()
        {
            string key = World.GetWorldNameKey();
            string name = string.IsNullOrEmpty(key) ? null : Localization.LocalizeString(key);
            return string.IsNullOrEmpty(name) ? GameStates.GetCurrentWorldName(false) : name;
        }

        static void TsnWorldLoaded(object sender, EventArgs e)
        {
            sTsnAlarm = AlarmHandle.kInvalidHandle;  // the alarm of the world before went with it
            bool trip = sTsnTrip;
            sTsnTrip = false;
            if (sTsnPending.Count == 0) return;
            if (!trip || LoadSaveManager.GetCurrentGameGuid() != sTsnGame)
            {
                DiagLine("travelsavenote: another game was loaded, " + sTsnPending.Count + " waiting notice(s) dropped");
                PatchCounters()[kTsn + 4] += sTsnPending.Count;
                sTsnPending.Clear();
                return;
            }
            if (AlarmManager.Global == null) return;
            sTsnAlarm = AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, TsnShow, "Ts3Fixes.TravelSaveNote", AlarmType.NeverPersisted, null);
        }

        static void TsnShow()
        {
            int[] c = PatchCounters();
            try
            {
                while (sTsnPending.Count > 0)
                {
                    // null while a tutorial runs: it waits for the next world
                    if (StyledNotification.Show(new StyledNotification.Format(sTsnPending[0], StyledNotification.NotificationStyle.kSystemMessage)) == null) return;
                    sTsnPending.RemoveAt(0);
                    c[kTsn + 3]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTsn + 2]++; }
        }
    }
}
