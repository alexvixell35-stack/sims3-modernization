using System;

namespace Ts3Agent
{
    // Career chance cards for the autopilot (Handlers/HarnessHandlers.cs AutoDialog). EA's card (Career.EventChoice) asks through
    // Occupation.ShowCareerOptionDialog = TwoButtonDialog (buttons 2 and 3); a three-answer card ("At the coffee machine, your coworker ...",
    // 2026-12-02 and 12-04 natural runs, ~21 min) came in a ThreeButtonDialog (buttons 2, 3, 4). No answer has a safe word, so the runs
    // stopped, yet a player always answers one and any answer only nudges job performance. Game-independent: tools/selftest/choicecard.
    public static class ChoiceCard
    {
        // a button naming one of these changes the household or its money: never taken blind, the dialog stays a "no safe button" stop
        static readonly string[] kRefuse = { "move", "buy", "purchase", "pay", "sell", "travel", "delete", "quit", "leave", "adopt", "fire" };

        // Index of the button to click, or -1 when the dialog is not a card. A card has 2 or 3 enabled buttons with IDs 2..n+1 (the Two/ThreeButtonDialog
        // layout), each caption equal to its tooltip (both dialogs set the two from one caller string), every Score 1 (no accept, reject or safe word)
        // and no kRefuse word. The pick is the highest ID, the dialog's own CancelID (what Esc gives): on EA's card the "no" answer, which skips the win/lose roll.
        public static int Pick(uint[] ids, string[] captions, string[] tips, int[] scores)
        {
            int n = ids.Length, pick = -1;
            if (n < 2 || n > 3) return -1;
            bool[] seen = new bool[n];
            for (int i = 0; i < n; i++)
            {
                string c = captions[i];
                if (ids[i] < 2 || ids[i] > n + 1 || seen[ids[i] - 2] || string.IsNullOrEmpty(c) || c != tips[i] || scores[i] != 1) return -1;
                seen[ids[i] - 2] = true;
                string w = c.ToLowerInvariant();
                foreach (string r in kRefuse) if (w.IndexOf(r, StringComparison.Ordinal) >= 0) return -1;
                if (ids[i] == n + 1) pick = i;
            }
            return pick;
        }
    }
}
