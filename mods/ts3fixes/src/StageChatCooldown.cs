using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // stagechatcooldown (tuning kStageChatCooldown, ON by default, restores EA intent; docs/2136).
    //
    // [verified, decompiled ShowStage+ChatWithAudience] The stage keeps the Chat With Audience cooldown state: a handle
    // (SimChatCoolDownAlarm) and a count of chats left (SimChatCount). Run arms the 15-minute cooldown alarm only when the handle
    // is invalid; while it is set every chat takes one off the count and a chat at count <= 0 fails. Only the alarm's callback
    // (ChatCoolDownFinished: handle invalid, count back to kNumChatWithAudience) and the stage's Dispose reset the state. The alarm
    // is owned by the performer Sim object (AlarmManager.Global, owner Actor), so when that Sim object goes within the 15 minutes
    // (an NPC performer goes home and despawns, a household is rebuilt after a trip) AlarmManager drops the alarm and the stage
    // keeps the handle for good: after the count runs out every later chat on that stage fails, for every performer.
    // Second defect, same members: the count starts at 0 on a new stage, not at kNumChatWithAudience, so the first chat gives
    // no performance progress and the second one fails until the first cooldown has run.
    // Fix: before EA's Run, a set handle under which AlarmManager.Global keeps no ChatCoolDownFinished timer for this stage is
    // treated as the finished cooldown (EA's callback result: handle invalid, count kNumChatWithAudience), and an invalid
    // handle with a count of 0 or less gets the full count. Then EA's Run. A pending timer or an unreadable table keeps EA's state.
    // The stage is a world object, not Sim data: no household variant.
    //
    // Counters: [28620] stale handle repaired, [28621] zero count repaired (new stage), [28622] would (either case seen with the
    // runtime switch off: EA's state kept), [28623] errors. Check: StageChatCooldownChecks.cs.
    public static partial class Fixes
    {
        const int kScdStale = 28620, kScdZero = 28621, kScdWould = 28622, kScdErrors = 28623;
        static readonly FieldInfo sScdTimers = typeof(AlarmManager).GetField("mTimers", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyStageChatCooldown()
        {
            if (!ShortcutOn("stagechatcooldown")) return;
            if (sScdTimers == null) { AppliedLog().Add("stagechatcooldown: AlarmManager.mTimers not found, not patched"); return; }
            Patch(typeof(ShowStage.ChatWithAudience), "Run", Type.EmptyTypes, typeof(ScdHook), "RunHook", "RunOrig");
        }

        // Pure (also used by the check): 0 = leave EA's state, 1 = stale handle (as EA's callback: handle invalid, full count),
        // 2 = never-started count (full count).
        internal static int ScdDecide(bool handleSet, bool tableKnown, bool pending, int count)
        {
            if (handleSet) return tableKnown && !pending ? 1 : 0;
            return count <= 0 ? 2 : 0;
        }

        // Does AlarmManager.Global keep a ChatCoolDownFinished timer for this stage under the handle? known = false: table unreadable.
        internal static bool ScdPending(IShowController stage, AlarmHandle h, out bool known)
        {
            known = false;
            AlarmManager m = AlarmManager.Global;
            IDictionary timers = m == null || sScdTimers == null ? null : sScdTimers.GetValue(m) as IDictionary;
            if (timers == null) return true;
            known = true;
            IList list = timers.Contains(h) ? timers[h] as IList : null;
            if (list == null) return false;
            foreach (object t in list)
            {
                FieldInfo cbf = t == null ? null : t.GetType().GetField("CallBack", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                Delegate cb = cbf == null ? null : cbf.GetValue(t) as Delegate;
                if (cb == null || cb.Method.Name != "ChatCoolDownFinished") continue;
                ShowStage.ChatWithAudience owner = cb.Target as ShowStage.ChatWithAudience;
                if (owner == null || owner.Target == null || object.ReferenceEquals(owner.Target, stage)) return true;
            }
            return false;
        }

        // The repair before EA's Run (also what the forced repro reaches through EA's Run).
        static void ScdRepair(IShowController stage)
        {
            if (stage == null) return;
            int[] c = PatchCounters();
            try
            {
                AlarmHandle h = stage.SimChatCoolDownAlarm;
                bool set = h != AlarmHandle.kInvalidHandle, known = true, pending = false;
                if (set) pending = ScdPending(stage, h, out known);
                int d = ScdDecide(set, known, pending, stage.SimChatCount);
                if (d == 0) return;
                if (!ShortcutOn("stagechatcooldown")) { c[kScdWould]++; return; } // runtime switch off: EA's state kept
                if (d == 1) stage.SimChatCoolDownAlarm = AlarmHandle.kInvalidHandle;
                stage.SimChatCount = ShowStage.kNumChatWithAudience;
                c[d == 1 ? kScdStale : kScdZero]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kScdErrors]++; }
        }

        public class ScdHook
        {
            public bool RunHook()
            {
                ScdRepair(((ShowStage.ChatWithAudience)(object)this).Target);
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives ShowStage+ChatWithAudience.Run's original body
        }
    }
}
