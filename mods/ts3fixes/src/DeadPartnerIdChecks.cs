using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // deadpartnerid harness check (docs/2545). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // DeadPartnerIdCheck run: decision rows, then the live count of stale mini partner ids the census would zero now
        //   (both Sims in this world, SimDescription.Partner differs); result: one would / fixed / errors line (also to the log), counters 13443-13448, 14190-14191.
        public static object DeadPartnerIdCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "deadpartnerid: death npc 13443=" + c[kDpiDeathNpc] + ", death hh 13444=" + c[kDpiDeathHh] + ", census npc 13445=" + c[kDpiCensusNpc]
                + ", census hh 13446=" + c[kDpiCensusHh] + ", hh left 13447=" + c[kDpiHhLeft] + ", errors 13448=" + c[kDpiErrors];
            if (what == "result")
            {
                // one log line per call (queue logRequire reads ts3native.log): would / fixed / errors first
                string line = "deadpartnerid result (switch " + (ShortcutOn("deadpartnerid") ? "on" : "off")
                    + "): would 14190=" + c[kDpiWould] + ", fixed 13443=" + c[kDpiDeathNpc] + ", errors 13448=" + c[kDpiErrors] + ", fixed hh 13444=" + c[kDpiDeathHh]
                    + ", hh left 13447=" + c[kDpiHhLeft] + ", census would 14191=" + c[kDpiCensusWould] + ", census zeroed 13445=" + c[kDpiCensusNpc]
                    + ", census zeroed hh 13446=" + c[kDpiCensusHh] + ", pairs would 14192=" + c[kDpiPairWould] + ", pairs repaired 14193=" + c[kDpiPairFixed] + ", core mod " + (DpiCoreMod() ? 1 : 0) + ", hh switch " + (ShortcutOn("deadpartneridhh") ? "on" : "off");
                DiagLine(line);
                return line;
            }
            if (what != "run") return "deadpartnerid <run|result>";
            bool on = ShortcutOn("deadpartnerid");
            bool rows = DpiNeedsCleanup(false, true, false) && DpiNeedsCleanup(false, false, true) && DpiNeedsCleanup(true, true, false) && !DpiNeedsCleanup(true, false, false) && !DpiNeedsCleanup(false, false, false)
                && DpiEarlierBits(true, true) == kDpiEarlier && DpiEarlierBits(false, true) == LongTermRelationship.InteractionBits.MakeCommitment && DpiEarlierBits(false, false) == LongTermRelationship.InteractionBits.None
                && DpiPairLeft(kDpiEarlier | LongTermRelationship.InteractionBits.Divorce, true, false) && !DpiPairLeft(kDpiEarlier, true, false) && !DpiPairLeft(kDpiEarlier | LongTermRelationship.InteractionBits.Divorce, false, false)
                && !DpiPairLeft(kDpiEarlier | LongTermRelationship.InteractionBits.Divorce, true, true)
                && DpiCensusZero(5, true, true, false) && !DpiCensusZero(5, true, true, true) && !DpiCensusZero(5, true, false, false)
                && !DpiCensusZero(5, false, true, false) && !DpiCensusZero(0, true, true, false);
            int stale = sDpiMinis != null ? DpiCensus(false) : -1, pairs = DpiPairs(false);
            string verdict = !rows || sDpiBreakUpCleanUp == null || sDpiMinis == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "deadpartnerid check (switch " + (on ? "on" : "off") + ", hh " + (ShortcutOn("deadpartneridhh") ? "on" : "off") + "): rows=" + rows
                + "; live stale mini partner ids: " + stale + ", couples left by a death: " + pairs + "; verdict: " + verdict + "; " + counters;
        }
    }
}
