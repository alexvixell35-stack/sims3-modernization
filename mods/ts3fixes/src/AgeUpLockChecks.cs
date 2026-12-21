using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // ageuplock harness check (docs/2548). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // AgeUpLockCheck run: rows for the pure decision (keep only with the switch on, the flag set and another instance
        //   mid-transition; StandardEntry is state 1), the members found, the live flags and the Sims mid-transition now.
        //   result  counters 13474-13476 + 14230, also written to ts3native.log (DiagLine) for the queue's logRequire
        public static object AgeUpLockCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "ageuplock: up kept 13474=" + c[13474] + ", down kept 13475=" + c[13475] + ", errors 13476=" + c[13476] + ", would 14230=" + c[14230];
            if (what == "result")
            {
                string line = "ageuplock result (switch " + (ShortcutOn("ageuplock") ? "on" : "off") + "): would 14230=" + c[kAulWould]
                    + ", fixed 13474=" + c[kAulUp] + ", fixed down 13475=" + c[kAulDown] + ", errors 13476=" + c[kAulErrors] + ", hook entries up " + sAulEnteredUp + " down " + sAulEnteredDown
                    // a verdict like the run line's (the repro checker reads one from every "(switch ...)" answer): off = EA's
                    // clear would have happened (would > 0), on = the lock was kept (fixed > 0); NOT REACHED otherwise
                    + "; verdict: " + (ShortcutOn("ageuplock") ? (c[kAulUp] + c[kAulDown] > 0 ? "FIXED" : "NOT REACHED") : (c[kAulWould] > 0 ? "BROKEN" : "NOT REACHED"));
                DiagLine(line);
                return line;
            }
            if (what != "run") return "ageuplock <run|result>";
            bool on = ShortcutOn("ageuplock");
            bool rows = AulKeep(true, true, true) && !AulKeep(false, true, true) && !AulKeep(true, false, true) && !AulKeep(true, true, false)
                && AulMid(1) && !AulMid(0) && !AulMid(2) && !AulMid(3);
            bool members = sAulUpFlag != null && sAulDownFlag != null && sAulState != null;
            int up = 0, down = 0;
            if (members)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    InteractionInstance cur = s == null ? null : s.CurrentInteraction;
                    if (cur == null || !AulMid(Convert.ToInt32(sAulState.GetValue(cur)))) continue;
                    if (cur is AgeUp) up++; else if (cur is AgeDown) down++;
                }
            string flags = members ? "AgeUp flag " + sAulUpFlag.GetValue(null) + ", AgeDown flag " + sAulDownFlag.GetValue(null) : "members missing";
            string verdict = !rows || !members ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "ageuplock check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", members=" + members + "; live: " + flags
                + ", mid-transition AgeUp " + up + ", AgeDown " + down + "; verdict: " + verdict + "; " + counters + ", hook entries up " + sAulEnteredUp + " down " + sAulEnteredDown;
        }
    }
}
