using System;

namespace Ts3Fixes
{
    // docs/370 §201 careers settle (2026-12-10): one invariant instead of park / hold / mask / lend / gate layers.
    //   A RabbitHole object is never out. Its lot is born only as a keep lot (docs/370 §56: the rabbit hole and its linked objects
    //   load at EA's own lot load, the rest of the lot clouds) and only when ts3native's keep load runs; otherwise the lot loads
    //   whole. So RabbitHole.OnLoad registers every CareerLocation before EA's first career fixup, exactly as vanilla, and no EA
    //   career path (load fixup, join, leave, death, promotion, alarms, carpool, coworkers, story progression) ever sees a missing
    //   building. Nothing here reads or writes a Sim, a career or a save: no household rule is needed, every scope equals vanilla.
    // Three managed rule sites call this file (mark, live scan, re-cloud); ts3native enforces the same rule at the lot load
    // (clouded.cpp ClStaysIn, why 13), before any managed code of the session has run. Offline self-test: tools/selftest/careerssettle.
    public static class CloudedCareersSettleCore
    {
        public const string kWhy = "rabbit hole (never out, docs/370 sec. 201)";

        // mark: may a lot with this pin be born under the reader proxy (no kept objects)? A rabbit hole: never.
        public static bool ProxyAllowed(string pin) { return pin != "rabbit hole"; }

        // live scan: a rabbit-hole proxy row that is still out (a list of an older build read by an older ts3native) is must-load
        // at once, whatever the old live rules say.
        public static bool MustLoad(uint rowFlags)
        {
            return (rowFlags & CloudedReaderProxyCore.kFlagProxy) != 0 && (rowFlags & CloudedReaderProxyCore.kPxRabbitHole) != 0;
        }

        // re-cloud: a lot holding a rabbit hole never pages out (its CareerLocation would be disposed: EA rebinds or quits every
        // worker). A failed read counts as a rabbit hole (fail closed).
        public static string RecloudRefusal(int rabbitHoles, bool known)
        {
            return !known || rabbitHoles > 0 ? kWhy : null;
        }

        // ts3native's rule (clouded.cpp ClStaysIn), mirrored for the parity test: does a listed row load whole at the lot load?
        // keepOn = [Clouded] KeepObjects=1 and its call site patched; cloudCount = the row's cloud list size.
        public static bool StaysIn(uint rowFlags, bool keepOn, int cloudCount)
        {
            if (MustLoad(rowFlags)) return true;
            return (rowFlags & CloudedCore.kFlagKeeps) != 0 && !(keepOn && cloudCount > 0);
        }

        // the three states a rabbit-hole lot can be in after a load; kOut must be unreachable
        public const int kWhole = 0, kKept = 1, kOut = 2;
        public static int LotState(bool listed, uint rowFlags, bool keepOn, int cloudCount, bool rabbitHoleInKeepSet)
        {
            if (!listed || StaysIn(rowFlags, keepOn, cloudCount)) return kWhole;
            if ((rowFlags & CloudedCore.kFlagKeeps) != 0) return rabbitHoleInKeepSet ? kKept : kOut;
            return kOut;
        }
    }
}
