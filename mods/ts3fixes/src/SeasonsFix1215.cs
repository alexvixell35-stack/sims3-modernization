using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Decorations;

namespace Ts3Fixes
{
    // docs/2064, one EA seasons bug, default on with a ...hh twin on (EA bugs: household Sims included). Rules in SeasonsFix1215Core.cs.
    //  springdancemail   SpringDanceFloor.CheckForDanceWinners: AddMail delivered the sculpture, then GrantFestivalTickets failed (full
    //                    inventory): EA's else-if TryToAdd's the sculpture that is already in the mailbox, or Destroy()s it, and sends no
    //                    kWinSpringFestival. A hook on CheckForDanceWinners counts "judging"; a hook on GrantFestivalTickets turns a failed grant into
    //                    true while judging (the grant is only called after a successful AddMail). The tickets are still not granted (no room), the
    //                    sculpture stays mailed, the event and the winner notice go out.
    // Counters (block 24000-24039): [24000] would (a grant failed during the judging with the runtime switch off for the winner:
    // EA's inventory-or-destroy path kept; the check is read-only), [24001] grant kept (NPC), [24002] grant kept (household Sim; EA
    // only mails to a selectable winner, so this is the usual one), [24003] errors. SeasonsFix1215Check status / result read them.
    public static partial class Fixes
    {
        static int sSsnJudging, sSsnLogFrom = -1, sSsnLogTo = -1;
        const int kSsnWould = 24000, kSsnNpc = 24001, kSsnHh = 24002, kSsnErrors = 24003;

        static bool Ssn15On(string sw, string hh, Sim a)
        {
            if (!ShortcutOn(sw)) return false;
            return hh == null || ShortcutOn(hh) || a == null || !IsPlayerDesc(a.SimDescription);
        }

        static void ApplySeasonsFix1215()
        {
            sSsnLogFrom = AppliedLog().Count;
            Patch(typeof(SpringDanceFloor), "CheckForDanceWinners", Type.EmptyTypes, typeof(Ssn15DanceHook), "DanceHook", "DanceOrig");
            Type ticket = typeof(SpringDanceFloor).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.FestivalTicket");  // not public
            if (ticket == null) AppliedLog().Add("springdancemail: FestivalTicket not found, not patched");
            else Patch(ticket, "GrantFestivalTickets", new Type[] { typeof(Sim), typeof(int) }, typeof(Ssn15GrantHook), "GrantHook", "GrantOrig");
            sSsnLogTo = AppliedLog().Count;
        }

        public class Ssn15DanceHook
        {
            public void DanceHook()
            {
                sSsnJudging++;
                try { DanceOrig(); }
                finally { sSsnJudging--; }
            }
            public void DanceOrig() { } // receives SpringDanceFloor.CheckForDanceWinners's original body
        }

        public static class Ssn15GrantHook
        {
            public static bool GrantHook(Sim sim, int numberOfTickets)
            {
                bool ok = GrantOrig(sim, numberOfTickets);
                if (ok || sSsnJudging == 0) return ok;
                int[] c = PatchCounters();
                try
                {
                    if (SeasonsFix1215Core.GrantResult(ok, true, Ssn15On("springdancemail", "springdancemailhh", sim)))
                    {
                        c[sim != null && IsPlayerDesc(sim.SimDescription) ? kSsnHh : kSsnNpc]++;
                        return true;
                    }
                    c[kSsnWould]++; // switch off for this winner: EA's else-branch takes the mailed sculpture back or destroys it
                }
                catch (Exception) { c[kSsnErrors]++; }
                return ok;
            }
            public static bool GrantOrig(Sim sim, int numberOfTickets) { return false; } // receives FestivalTicket.GrantFestivalTickets's original body
        }

        static string Ssn15Missed()
        {
            if (sSsnLogFrom < 0 || sSsnLogTo < sSsnLogFrom) return "not-applied";
            System.Collections.Generic.List<object> log = AppliedLog();
            System.Collections.Generic.List<string> m = new System.Collections.Generic.List<string>();
            for (int i = sSsnLogFrom; i < sSsnLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (2 on a full install), refused ones, how often the fix changed EA's result this session
        // 'result': one line "springdancemail result (switch on|off): would 24000=, fixed 24002= (household), fixed npc 24001=, errors 24003="
        //           (also to ts3native.log for the queue's logRequire)
        public static string SeasonsFix1215Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "springdancemail result (switch " + (ShortcutOn("springdancemail") ? "on" : "off") + "): would 24000=" + c[kSsnWould]
                    + ", fixed 24002=" + c[kSsnHh] + " (household), fixed npc 24001=" + c[kSsnNpc] + ", errors 24003=" + c[kSsnErrors];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "seasonsfix1215 <status|result>";
            return "seasonsfix1215: status hooks=" + (EpSwapCount(typeof(Ssn15DanceHook)) + EpSwapCount(typeof(Ssn15GrantHook))) + "/2 missed=" + Ssn15Missed()
                + " mailkept=" + (c[kSsnNpc] + c[kSsnHh]) + " would=" + c[kSsnWould] + " judging=" + sSsnJudging + " errors=" + c[kSsnErrors]
                + " switches=" + (ShortcutOn("springdancemail") ? "1" : "0");
        }
    }
}
