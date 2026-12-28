namespace Ts3Fixes
{
    // Harness check of OppPlaces.cs (docs/12570).
    public static partial class Fixes
    {
        public static object OppplacesCheck(string what)
        {
            if (what != "result") return "oppplaces <result>";
            int[] c = PatchCounters();
            string line = "oppplaces result (switch " + (ShortcutOn("oppplaces") ? "on" : "off") + "): would 120597=" + c[kOppPlaces] + ", fixed 120598=" + c[kOppPlaces + 1] + ", errors 120599=" + c[kOppPlaces + 2];
            DiagLine(line);
            return line;
        }
    }
}
