namespace Ts3Fixes
{
    // Harness check of NpcParties.cs (docs/12374). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // run: the pure rule and the hooks. result <switch>: its counter line, also written to ts3native.log.
        public static object NpcPartiesCheck(string what)
        {
            int[] c = PatchCounters();
            int slot = what == "holidayparty" ? kNpaHoliday : what == "partydeclined" ? kNpaDeclined : what == "partyhosthome" ? kNpaHost : what == "partyplace" ? kNpaPlace : 0;
            if (slot != 0)
            {
                string line = what + " result (switch " + (ShortcutOn(what) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "NpcPartiesCheck <run|holidayparty|partydeclined|partyhosthome|partyplace>";
            bool rows = NpaWaits(true, 6f, 11, true, false, false) && NpaWaits(true, 6f, 11, false, false, false) && !NpaWaits(false, 6f, 11, true, false, false) && !NpaWaits(true, 11f, 11, true, false, false)
                && !NpaWaits(true, 6f, 11, false, true, false) && !NpaWaits(true, 6f, 11, true, false, true);
            int hooks = 0, n;
            System.Type[] all = { typeof(NpaRollHook), typeof(NpaSeasonHook), typeof(NpaCallHook), typeof(NpaMissedHook), typeof(NpaSoonHook), typeof(NpaLeftHook), typeof(NpaGuestHook), typeof(NpaPutHook) };
            foreach (System.Type t in all) if (sSwapsByHook.TryGetValue(t, out n) && n > 0) hooks++;
            return "npcparties check: rows " + rows + ", hooks " + hooks + " of " + all.Length + "; verdict: " + (rows && hooks == all.Length ? "OK" : "UNEXPECTED");
        }
    }
}
