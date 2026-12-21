namespace Ts3Fixes
{
    // loyaldoghuman harness check (docs/2563). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // LoyalDogHumanCheck run: rows of the candidate rule (human child or older -> yes; pet, the dog itself, toddler -> no).
        //   result: counters 13530-13532.
        public static object LoyalDogHumanCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "loyaldoghuman: aimed at a human 13530=" + c[13530] + ", no human in room 13531=" + c[13531] + ", errors 13532=" + c[13532];
            if (what == "result") return counters;
            if (what != "run") return "loyaldoghuman <run|result>";
            bool on = ShortcutOn("loyaldoghuman");
            bool rows = LdhCandidate(false, true, true) && !LdhCandidate(false, true, false) && !LdhCandidate(true, true, false) && !LdhCandidate(false, false, true);
            bool found = sLdhChance != null;
            string verdict = !rows || !found ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "loyaldoghuman check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", kHumanFollowChance found=" + found + "; verdict: " + verdict + "; " + counters;
        }
    }
}
