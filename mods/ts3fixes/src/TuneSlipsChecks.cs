namespace Ts3Fixes
{
    // Harness check of docs/12352. Read-only.
    public static partial class Fixes
    {
        // TuneSlipsCheck "run": hooks in, rules right. "result <switch>": the switch's counters (also to ts3native.log).
        public static object TuneSlipsCheck(string what)
        {
            int[] c = PatchCounters();
            if (what != null && what.StartsWith("result "))
            {
                string sw = what.Substring(7);
                int s = sw == "conjureapplecrit" ? kTslApple : sw == "botshopprice" ? kTslBot : sw == "surftopskill" ? kTslSurf : sw == "gradgnomestudy" ? kTslGnome : sw == "feelingbluemusic" ? kTslBlue : 0;
                if (s == 0) return "no such switch: " + sw;
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + s + "=" + c[s] + ", fixed " + (s + 1) + "=" + c[s + 1] + ", errors " + (s + 2) + "=" + c[s + 2]
                    + (s == kTslBlue ? ", guard " + kTslBlueGuard + "=" + c[kTslBlueGuard] : "");
                DiagLine(line);
                return line;
            }
            float[] ap = { 0.33f, 0.1f, 0.9f, 0.8f, 0.7f, 0.6f, 0.5f, 0.4f, 0.3f, 0.2f, 0.1f }, su = { 5f, 4f, 3f, 2f, 1f, 0.75f, 0.5f, 0.25f, 0.15f, 0.1f, 0.5f };
            float[] sib = { 50f, 1250f, 2500f, 4000f }, bot = { 50f, 1250f, 2500f, 400f };
            float[] a = TslAppleRule(ap), w = TslSurfRule(su), b = TslBotRule(bot, sib);
            bool rules = a != null && a[0] == 0.33f && a[1] == 0.1f && TslNear(a[2], 0.09f) && TslNear(a[10], 0.01f) && TslAppleRule(a) == null && ap[2] == 0.9f
                && w != null && w[10] == 0.1f && w[9] == 0.1f && w[0] == 5f && TslSurfRule(w) == null
                && b != null && b[3] == 4000f && TslBotRule(sib, sib) == null && TslBotRule(new float[] { 50f, 100f, 500f, 400f }, sib) == null
                && TslGnomeRule(3f, 0.25f) == 0.25f && TslGnomeRule(3f, 0f) == 3f && TslGnomeRule(0.2f, 0.1f) == 0.2f && TslGnomeRule(0f, 0f) == 0f
                && TslBlueRule(2.25f) == 1.25f && TslBlueRule(0.5f) == 0f && TslBlueRule(0f) == 0f;
            return "tuneslips check: hooks missing: " + (sTslMissing.Length == 0 ? "none" : sTslMissing) + "; rules " + (rules ? "right" : "WRONG") + "; verdict: " + (rules && sTslMissing.Length == 0 ? "OK" : "UNEXPECTED");
        }

        static bool TslNear(float a, float b) { return System.Math.Abs(a - b) < 0.0001f; }
    }
}
