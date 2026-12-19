using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // alarmclockrm harness check (docs/2100). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // AlarmClockRmCheck run: when a Sim's last alarm clock goes and its old wake alarm is still pending in
        //   AlarmManager.Global, the alarm is removed (NPC: alarmclockrm, household: alarmclockrmhh).
        //   Controls: a clock left (handle kept), alarm not pending (already fired / running) -> left alone (EA's code).
        //   off BROKEN = orphan left to start a second chain; on FIXED = removed.
        //   live: Sims with a wake alarm and how many have a clock list.
        //   result  counters 10051-10054
        public static object AlarmClockRmCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "alarmclockrm: removed 10051=" + c[10051] + ", removed hh 10052=" + c[10052] + ", hh left to EA 10053=" + c[10053] + ", errors 10054=" + c[10054];
            if (what == "result") return counters;
            if (what != "run") return "alarmclockrm <run|result>";
            bool on = ShortcutOn("alarmclockrm"), onHh = ShortcutOn("alarmclockrmhh");
            bool npc = AcrDecide(on, onHh, false, true, true) == 1;
            bool hh = AcrDecide(on, onHh, true, true, true) == 1;
            bool control = AcrDecide(on, onHh, false, false, true) != 0 || AcrDecide(on, onHh, false, true, false) != 0
                || AcrDecide(on, onHh, true, false, true) != 0 || AcrDecide(on, onHh, true, true, false) != 0;
            int withAlarm = 0, withClock = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.WakeupAlarm == AlarmHandle.kInvalidHandle) continue;
                withAlarm++;
                if (s.WakeupAlarmClocks != null && s.WakeupAlarmClocks.Count > 0) withClock++;
            }
            bool fixedAll = npc == on && hh == onHh;
            string verdict = control ? "UNEXPECTED" : !on && !onHh ? (npc || hh ? "UNEXPECTED" : "BROKEN") : (fixedAll ? "FIXED" : "UNEXPECTED");
            return "alarmclockrm check (switch " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + "): orphan removed npc=" + npc + " household=" + hh
                + ", controls=" + control + "; live: Sims with a wake alarm " + withAlarm + ", with a clock " + withClock + "; verdict: " + verdict + "; " + counters;
        }
    }
}
