namespace Ts3Fixes
{
    // Harness check of PetTrain.cs (docs/12490).
    public static partial class Fixes
    {
        // result <switch>: its counter line, also written to ts3native.log.
        public static object PetTrainCheck(string what, string sw)
        {
            int slot = sw == "praisekeeps" ? kPtnPraise : sw == "agetraitrecord" ? kPtnAge : sw == "kittybagtrain" ? kPtnBag : sw == "hairballtimeout" ? kPtnBall : 0;
            if (what != "result" || slot == 0) return "PetTrainCheck result <praisekeeps|agetraitrecord|kittybagtrain|hairballtimeout>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
