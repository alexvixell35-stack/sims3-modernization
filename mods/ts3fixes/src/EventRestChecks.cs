using System;
using System.Runtime.InteropServices;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of EventRest.cs (docs/12232). Read-only, but for EvrHookedRoll, which puts everything back, and EvrCleanNote.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PromdateageCheck(string what) { return EvrCheck("promdateage", what, kEvrProm); }
        public static object BoothflirtyCheck(string what) { return EvrCheck("boothflirty", what, kEvrBooth); }
        public static object BachelorleftCheck(string what) { return EvrCheck("bachelorleft", what, kEvrLeft); }
        public static object BachelorretryCheck(string what) { return EvrCheck("bachelorretry", what, kEvrRetry); }
        public static object CelebinvitelostCheck(string what) { return what == "hooked" ? EvrHookedRoll() : what == "clean" ? EvrCleanNote() : EvrCheck("celebinvitelost", what, kEvrCeleb); }

        // After a test: the note says again what the request of the running game says, so a note left by the test goes.
        static object EvrCleanNote()
        {
            if (sEvrAsked == null || sEvrRoll == null || sEvrLength == null) return "celebinvitelost clean: skipped: the fix is not installed";
            if (AlarmManager.Global == null) return "celebinvitelost clean: skipped: no world";
            int before = EvrNotes().Count;
            EvrWriteNote();
            uint level = EvrLevel();
            int left = EvrNotes().Count;
            string line = "celebinvitelost clean (switch " + (ShortcutOn("celebinvitelost") ? "on" : "off") + "): request of level " + level + ", notes before " + before + ", notes left " + left
                + "; verdict: " + (left == (level == 0 ? 0 : 1) ? "CLEAN" : "LEFT OVER");
            DiagLine(line);
            return line;
        }

        // The note must be found while another fix hooks EA's daily roll, which then answers to that hook's class. Without such a fix
        // the class word is changed for the length of this test (nothing runs in between), and put back.
        static object EvrHookedRoll()
        {
            if (sEvrAsked == null || sEvrRoll == null || sEvrLength == null) return "celebinvitelost hooked: skipped: the fix is not installed";
            if (AlarmManager.Global == null) return "celebinvitelost hooked: skipped: no world";
            bool on = ShortcutOn("celebinvitelost"), real = sEvrRoll.DeclaringType != typeof(NpcParty);
            IntPtr word = new IntPtr(sEvrRoll.MethodHandle.Value.ToInt32() + 8), was = Marshal.ReadIntPtr(word);
            if (!real && was != Marshal.ReadIntPtr(typeof(NpcParty).TypeHandle.Value)) return "celebinvitelost hooked: skipped: the class word of EA's daily roll is not where it should be";
            int errors = PatchCounters()[kEvrCeleb + 2], asked, again = -1, after = -1;
            uint level = EvrLevel(), loaded;
            string owner;
            try
            {
                sEvrAsked.SetValue(null, 0u);
                EvrWriteNote();
                NpcParty.ForceNpcPartyFromGreatHouseParty(3u);  // EA's own way to earn it; the note is made before the class word changes
                if (EvrLevel() != 3u) return "celebinvitelost hooked: skipped: EA did not take the request";
                asked = EvrNotes().Count;
                if (!real) Marshal.WriteIntPtr(word, Marshal.ReadIntPtr(typeof(EvrAskHook).TypeHandle.Value));
                owner = sEvrRoll.DeclaringType.Name;
                sEvrAsked.SetValue(null, 0u);  // a new session
                EvrLoaded(null, EventArgs.Empty);
                loaded = EvrLevel();
                if (loaded == 3u)
                {
                    EvrWriteNote();
                    again = EvrNotes().Count;
                    sEvrAsked.SetValue(null, 0u);  // the party exists
                    EvrWriteNote();
                    after = EvrNotes().Count;
                }
            }
            finally
            {
                if (!real) Marshal.WriteIntPtr(word, was);
                sEvrAsked.SetValue(null, level);
                EvrWriteNote();
            }
            errors = PatchCounters()[kEvrCeleb + 2] - errors;
            bool hooked = owner != typeof(NpcParty).Name;
            string line = "celebinvitelost hooked (switch " + (on ? "on" : "off") + "): EA's daily roll answers to class " + owner + (real ? " (a fix hooks it)" : " (set for this test)")
                + "; notes after the request " + asked + ", level after a new session " + loaded + ", notes after a second look " + again + ", notes after the party " + after + ", errors " + errors
                + "; verdict: " + (!hooked || errors != 0 ? "UNEXPECTED" : loaded == 3u && asked == 1 && again == 1 && after == 0 ? "FIXED" : loaded == 0u ? "BROKEN" : "UNEXPECTED");
            DiagLine(line);
            return line;
        }

        // would / fixed / errors are three slots in a row
        static object EvrCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = !EvrApart(true, true) && !EvrApart(false, false) && EvrApart(true, false) && EvrApart(false, true) && EvrLarger(4f, 1.3f) == 4f && EvrLarger(1.3f, 4f) == 4f && EvrCancelled(false, true) && !EvrCancelled(true, true) && !EvrCancelled(false, false);
            string live = sw == "boothflirty" ? EpLive(typeof(EvrBoothHook), 1) : "";  // a hook that Patch refused shows here
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows || live.Length > 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + (live.Length > 0 ? " (live path: " + live + ")" : "");
        }
    }
}
