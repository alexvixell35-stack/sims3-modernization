using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // stagechatcooldown harness check (docs/2136). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // StageChatCooldownCheck run: decision rows (stale handle -> 1, pending or unreadable -> 0, invalid handle and count 0 -> 2,
        //   invalid handle and a count -> 0) and live: the ShowStages in the world, how many hold a stale handle or a zero count.
        //   result  one line "stagechatcooldown result (switch on|off): would 28622=, fixed 28620=, fixed zero 28621=, errors 28623="
        //           (also to ts3native.log for the queue's logRequire)
        public static object StageChatCooldownCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("stagechatcooldown");
            if (what == "result")
            {
                string line = "stagechatcooldown result (switch " + (on ? "on" : "off") + "): would 28622=" + c[kScdWould]
                    + ", fixed 28620=" + c[kScdStale] + ", fixed zero 28621=" + c[kScdZero] + ", errors 28623=" + c[kScdErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "stagechatcooldown <run|result>";
            bool rows = ScdDecide(true, true, false, 1) == 1 && ScdDecide(true, true, true, 1) == 0 && ScdDecide(true, false, false, 1) == 0
                && ScdDecide(false, true, false, 0) == 2 && ScdDecide(false, true, false, 3) == 0;
            int stages = 0, stale = 0, zero = 0;
            foreach (ShowStage s in Sims3.Gameplay.Queries.GetObjects<ShowStage>())
            {
                if (s == null || s.HasBeenDestroyed) continue;
                stages++;
                AlarmHandle h = s.SimChatCoolDownAlarm;
                bool known;
                if (h != AlarmHandle.kInvalidHandle) { if (!ScdPending(s, h, out known) && known) stale++; }
                else if (s.SimChatCount <= 0) zero++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "stagechatcooldown check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + stages + " stages, " + stale
                + " with a stale cooldown handle, " + zero + " with a zero count; verdict: " + verdict + "; would 28622=" + c[kScdWould]
                + ", stale 28620=" + c[kScdStale] + ", zero 28621=" + c[kScdZero] + ", errors 28623=" + c[kScdErrors];
        }
    }
}
