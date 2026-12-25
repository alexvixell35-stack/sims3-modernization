namespace Ts3Fixes
{
    // workpushretry harness check (docs/2816). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // WorkPushRetryCheck run: the pure window and decision rules (rows), whether the hook is in, and how many watches run.
        //   result  one line "workpushretry result (switch on|off): would 30260=, fixed 30261=, fixed hh 30262=, errors 30263=, armed 30264=,
        //           asked 30265=, refused 30266=, player 30267=, user cancel 30268=, ended 30269=" (also to ts3native.log for the queue)
        //   fire <sim description id>  test only: the watch's own alarm body now instead of at its next alarm (WprFire, twice when the first
        //           look is still open), "fire: <what each fire did>" or "fire: no watch"
        public static object WorkPushRetryCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("workpushretry");
            string counters = "would 30260=" + c[30260] + ", fixed 30261=" + c[30261] + ", fixed hh 30262=" + c[30262] + ", errors 30263=" + c[30263]
                + ", armed 30264=" + c[30264] + ", asked 30265=" + c[30265] + ", refused 30266=" + c[30266] + ", player 30267=" + c[30267]
                + ", user cancel 30268=" + c[30268] + ", ended 30269=" + c[30269];
            if (what == "result")
            {
                string line = "workpushretry result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what.StartsWith("fire ", System.StringComparison.Ordinal))
            {
                WprWatch w;
                if (!sWpr.TryGetValue(ulong.Parse(what.Substring(5)), out w)) return "fire: no watch";
                string did = "fire:";
                bool look = w.Observe;
                for (int n = look ? 2 : 1; n > 0; n--)
                {
                    WprRemoveAlarm(w);
                    WprFire(w);
                    did += " " + w.Did;
                }
                return did;
            }
            if (what != "run") return "workpushretry <run|result|fire id>";
            float p, e;
            WprWindow(7f, 9f, 1f, 30f, out p, out e);        // 2 h before a 9:00 start, 1 h travel: push in 60 min, window to 150 min
            bool rows = p == 60f && e == 150f;
            WprWindow(8.5f, 9f, 1f, 30f, out p, out e);      // later than the travel lead: push now
            rows = rows && p == 0f && e == 60f;
            WprWindow(23f, 1f, 1f, 30f, out p, out e);       // across midnight
            rows = rows && p == 60f && e == 150f;
            //                     stale  gone   atWork pastEnd dayOff userCx inst  queued obs    player allowed ea    on
            rows = rows && WprDecide(true, false, false, false, false, false, true, false, false, false, true, true, true) == WprAct.Drop
                && WprDecide(false, true, false, false, false, false, true, false, false, false, true, true, true) == WprAct.End
                && WprDecide(false, false, true, false, false, false, true, false, false, false, true, true, true) == WprAct.End
                && WprDecide(false, false, false, true, false, false, true, false, false, false, true, true, true) == WprAct.End
                && WprDecide(false, false, false, false, true, false, true, false, false, false, true, true, true) == WprAct.End
                && WprDecide(false, false, false, false, false, true, true, false, false, false, true, true, true) == WprAct.UserCancel
                && WprDecide(false, false, false, false, false, false, false, false, false, false, true, true, true) == WprAct.Wait
                && WprDecide(false, false, false, false, false, false, true, true, false, false, true, true, true) == WprAct.Wait
                && WprDecide(false, false, false, false, false, false, true, false, true, false, true, true, true) == WprAct.Wait
                && WprDecide(false, false, false, false, false, false, true, false, false, true, true, true, true) == WprAct.Player
                && WprDecide(false, false, false, false, false, false, true, false, false, false, false, true, true) == WprAct.Wait
                && WprDecide(false, false, false, false, false, false, true, false, false, false, true, false, true) == WprAct.Wait
                && WprDecide(false, false, false, false, false, false, true, false, false, false, true, true, false) == WprAct.Would
                && WprDecide(false, false, false, false, false, false, true, false, false, false, true, true, true) == WprAct.Ask;
            rows = rows && PlcRows();
            bool bound = WprBind();
            // the career's own push, not Occupation's empty one (docs/2816)
            bool own = bound && BodyOn(typeof(Sims3.Gameplay.Careers.Career), sWprPush).MethodHandle.Value != sWprPush.MethodHandle.Value;
            string verdict = !rows || !own ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "workpushretry check (switch " + (on ? "on" : "off") + "): rows=" + rows + " bound=" + bound + " own push=" + own + " hook=" + EpSwapCount(typeof(WprHook))
                + " " + PlcState() + " watches=" + WprCount() + "; verdict: " + verdict + "; " + counters;
        }
    }
}
