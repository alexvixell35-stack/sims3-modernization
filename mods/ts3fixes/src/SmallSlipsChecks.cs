namespace Ts3Fixes
{
    // Harness check of SmallSlips.cs (docs/12470).
    public static partial class Fixes
    {
        // result <switch>: its counter line, also written to ts3native.log.
        public static object SmallSlipsCheck(string what, string sw)
        {
            int slot = sw == "promfirstkissboth" ? kSlsKiss : sw == "dishcharred" ? kSlsDish : sw == "chessnoopp" ? kSlsChess
                : sw == "oneshotcry" ? kSlsCry : sw == "brawlsoloreset" ? kSlsBrawl : sw == "weddingdaymood" ? kSlsWed : 0;
            if (what != "result" || slot == 0) return "SmallSlipsCheck result <promfirstkissboth|dishcharred|chessnoopp|oneshotcry|brawlsoloreset|weddingdaymood>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
