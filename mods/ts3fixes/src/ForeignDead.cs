using System;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // foreigndead (tuning kForeignDead, ON by default, EA bug fix; docs/3602).
    //
    // [verified, decompiled Phone.Call.CanCallForeignSim / CanCallSim] CanCallSim (local Sims) starts with EA's dead rule:
    // (receiver.IsDead && !receiver.IsPlayableGhost) || (actor.IsDead && !actor.IsPlayableGhost) -> false. Its foreign twin
    // CanCallForeignSim (Sims from other worlds, MiniSimDescription) has every other test (contactable, toddler, future world,
    // pet) but not that one, and dying does not clear a mini's Contactable flag (only service, tomb and time-machine code set
    // it). So GetAllValidForeignCallees lists dead foreign Sims (MiniSimDescription.IsDead: mDeathStyle != None) for
    // CallChatForeign and CallInviteOverForeignVisitors, which then builds a ForeignVisitorsSituation for a dead Sim.
    // Fix: CanCallForeignSim also applies CanCallSim's own dead rule (a playable ghost stays callable, as in CanCallSim).
    // Picker lists only; no Sim is moved, no tuning changed.
    //
    // Counters: [35220] would (a dead foreign Sim passed, runtime switch off), [35221] dead foreign Sims refused, [35222] errors.
    public static partial class Fixes
    {
        const int kFdWould = 35220, kFdFixed = 35221, kFdErrors = 35222;

        static void ApplyForeignDead()
        {
            if (!ShortcutOn("foreigndead")) return;
            Patch(typeof(Phone.Call), "CanCallForeignSim", typeof(ForeignDeadHook), "CanHook", "CanOrig");
        }

        // Pure (also used by the check): CanCallSim's dead rule.
        internal static bool FdDeadRefused(bool actorDead, bool actorGhost, bool receiverDead, bool receiverGhost)
        {
            return (receiverDead && !receiverGhost) || (actorDead && !actorGhost);
        }

        public class ForeignDeadHook
        {
            public static bool CanHook(SimDescription actor, MiniSimDescription receiver)
            {
                bool r = CanOrig(actor, receiver);
                if (!r || actor == null || receiver == null) return r;
                try
                {
                    if (!FdDeadRefused(actor.IsDead, actor.IsPlayableGhost, receiver.IsDead, receiver.IsPlayableGhost)) return r;
                    if (!ShortcutOn("foreigndead")) { PatchCounters()[kFdWould]++; return r; }
                    PatchCounters()[kFdFixed]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFdErrors]++; }
                return r;
            }
            public static bool CanOrig(SimDescription actor, MiniSimDescription receiver) { return false; } // the original
        }

        // ForeignDeadCheck run: the pure rows plus the dead foreign Sims in this save; result: the counter line.
        public static object ForeignDeadCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "foreigndead result (switch " + (ShortcutOn("foreigndead") ? "on" : "off") + "): would 35220=" + c[kFdWould]
                    + ", fixed 35221=" + c[kFdFixed] + ", errors 35222=" + c[kFdErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "foreigndead <run|result>";
            bool on = ShortcutOn("foreigndead");
            bool rows = FdDeadRefused(false, false, true, false) && !FdDeadRefused(false, false, true, true) && FdDeadRefused(true, false, false, false)
                && !FdDeadRefused(false, false, false, false);
            int minis = 0, dead = 0;
            System.Collections.IDictionary all = typeof(MiniSimDescription).GetField("sMiniSims", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null) as System.Collections.IDictionary;
            if (all != null) foreach (object o in all.Values) { MiniSimDescription m = o as MiniSimDescription; if (m == null) continue; minis++; if (m.IsDead && !m.IsPlayableGhost && m.IsContactable) dead++; }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "foreigndead check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + minis + " foreign Sims, " + dead
                + " dead and still contactable; verdict: " + verdict + "; would 35220=" + c[kFdWould] + ", fixed 35221=" + c[kFdFixed] + ", errors 35222=" + c[kFdErrors];
        }
    }
}
