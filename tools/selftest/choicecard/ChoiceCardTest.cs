using System;
using Ts3Agent;

static class ChoiceCardTest
{
    static int sFails;
    // buttons as "id caption" (tooltip = caption unless given after '|'), all Score 1 unless scores is given
    static void Check(string name, int want, string[] buttons, int[] scores = null)
    {
        int n = buttons.Length;
        uint[] ids = new uint[n]; string[] caps = new string[n], tips = new string[n];
        for (int i = 0; i < n; i++)
        {
            int sp = buttons[i].IndexOf(' '), bar = buttons[i].IndexOf('|');
            ids[i] = uint.Parse(buttons[i].Substring(0, sp));
            caps[i] = bar < 0 ? buttons[i].Substring(sp + 1) : buttons[i].Substring(sp + 1, bar - sp - 1);
            tips[i] = bar < 0 ? caps[i] : buttons[i].Substring(bar + 1);
        }
        if (scores == null) { scores = new int[n]; for (int i = 0; i < n; i++) scores[i] = 1; }
        int got = ChoiceCard.Pick(ids, caps, tips, scores);
        if (got != want) { sFails++; Console.WriteLine("FAIL " + name + ": got " + got + ", want " + want); }
    }
    static int Main()
    {
        // 2026-12-04 SV natural run, minute 21: buttons in registry order #4, #2, #3; the highest ID is the dialog's CancelID
        Check("three-answer card", 0, new[] { "4 Hamster! Hamster!", "2 Dog", "3 Cat" });
        Check("EA two-button card takes the false answer", 1, new[] { "2 Go for it", "3 Play it safe" });
        Check("icon dialog: tooltip is not the caption", -1, new[] { "2 Dog|Adopt a dog", "3 Cat" });
        Check("empty captions", -1, new[] { "2 ", "3 " });
        Check("an accept word scores 2", -1, new[] { "2 Yes", "3 Maybe" }, new[] { 2, 1 });
        Check("a reject word scores -1", -1, new[] { "2 Back", "3 Stay" }, new[] { -1, 1 });
        Check("one button", -1, new[] { "2 Dog" });
        Check("four buttons", -1, new[] { "2 A", "3 B", "4 C", "5 D" });
        Check("not the Two/ThreeButtonDialog IDs", -1, new[] { "2 A", "5 B" });
        Check("duplicate ID", -1, new[] { "2 A", "2 B" });
        Check("move-out answer", -1, new[] { "2 Move Out", "3 Stay" });
        Check("buy answer", -1, new[] { "2 Stay", "3 Buy it" });
        Check("travel answer", -1, new[] { "2 Travel now", "3 Stay" });
        Check("fire answer", -1, new[] { "2 Fire them", "3 Keep" });
        Console.WriteLine(sFails == 0 ? "choicecard self-check: PASS" : "choicecard self-check: " + sFails + " FAIL");
        return sFails == 0 ? 0 : 1;
    }
}
