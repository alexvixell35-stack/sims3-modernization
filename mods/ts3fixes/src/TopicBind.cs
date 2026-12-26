using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // topicbind (tuning kTopicBind, ON by default, perf with EA's answer; docs/3406).
    //
    // [verified, decompiled ActiveTopic.PassesTestFunction, ActiveTopicData] Every check of a conversation topic
    // (Conversation topic lists, SocialComponent, SimActiveTopics, ActiveTopic's own list walk) runs the topic's test
    // through MethodInfo.Invoke with a new object[2] per call: reflection argument checks, boxing of the bool result.
    // Topics are checked for both Sims on every social pick.
    // Fix: a swap of PassesTestFunction (installed only when the switch is on at load) with EA's body, except that the test
    // runs through a typed delegate made once per MethodInfo (static bool (SimDescription parameter, SimDescription active)).
    // The cache is keyed by the MethodInfo the topic holds at the call, so topictestnull's wrappers (Batch582hLogic.cs,
    // which re-point TestFunction at world load) are used as they are. A method whose signature does not fit, or that a
    // delegate cannot bind, keeps EA's Invoke. An exception from the test is rethrown wrapped in a
    // TargetInvocationException, as Invoke does (a ResetException passes unwrapped).
    // Not changed (lead "MethodInfo.Invoke per call"): Conversation.cs:810 (inside the large IsSuitable, whose rule pick
    // SocialRules hooks), IdleManager.cs:1368 (already IL-patched by idleparams-lazy-array), ActionData.cs:438/511 and
    // ThoughtBalloonManager.cs:522 (once per pie menu, social start or balloon; cold) - docs/3406 §5.
    //
    // Counters: [34060] would (tests run through Invoke, runtime switch off), [34061] fixed (tests run through a delegate),
    // [34062] errors (binding failed; Invoke then runs). 34063-34069 spare. Check: TopicBindChecks.cs.
    public static partial class Fixes
    {
        const int kTbWould = 34060, kTbFixed = 34061, kTbErrors = 34062;
        static readonly int kSwTopicBind = SwSlot("topicbind");
        public delegate bool TbTestFn(SimDescription parameter, SimDescription active);
        static readonly Dictionary<MethodInfo, TbTestFn> sTbFns = new Dictionary<MethodInfo, TbTestFn>();

        static void ApplyTopicBind()
        {
            if (!ShortcutOn("topicbind")) return;
            Patch(typeof(ActiveTopic), "PassesTestFunction", Type.EmptyTypes, typeof(TpbHook), "PassHook", "PassOrig");
        }

        // The delegate for a topic test, or null (keep Invoke). Public: the repro reads it.
        public static TbTestFn TbFn(MethodInfo m)
        {
            TbTestFn f;
            if (sTbFns.TryGetValue(m, out f)) return f;
            f = null;
            try
            {
                ParameterInfo[] ps = m.GetParameters();
                if (m.IsStatic && m.ReturnType == typeof(bool) && ps.Length == 2 && ps[0].ParameterType == typeof(SimDescription) && ps[1].ParameterType == typeof(SimDescription))
                    f = (TbTestFn)Delegate.CreateDelegate(typeof(TbTestFn), m);
            }
            catch (ResetException) { throw; }
            catch (Exception) { f = null; }
            if (f == null) PatchCounters()[kTbErrors]++;
            sTbFns[m] = f;
            return f;
        }

        // Runs the topic's test through its delegate: 1 true, 0 false, -1 not run (switch off or no delegate; EA's body then runs).
        // The delegate stays in here, so the hook's frame does not hold it while EA's body runs (a sleeping frame with a
        // delegate cannot be saved).
        static int TbRun(ActiveTopic self, MethodInfo m)
        {
            if (!SwOn(kSwTopicBind)) { PatchCounters()[kTbWould]++; return -1; }
            TbTestFn f = TbFn(m);
            if (f == null) return -1;
            PatchCounters()[kTbFixed]++;
            try { return f(self.Parameter, self.Active) ? 1 : 0; }
            catch (ResetException) { throw; }
            catch (Exception x) { throw new TargetInvocationException(x); }
        }

        public class TpbHook
        {
            public bool PassHook()
            {
                ActiveTopic self = (ActiveTopic)(object)this;
                ActiveTopicData data = self.Data;
                float duration = data.Duration;
                if (duration != 0f && SimClock.ElapsedTime(TimeUnit.Hours) - self.Recency > duration) return false;
                MethodInfo m = data.TestFunction;
                if (m == null) return true;
                int r = TbRun(self, m);
                return r < 0 ? PassOrig() : r != 0;   // PassOrig: EA's body (Invoke)
            }
            public bool PassOrig() { return false; } // receives ActiveTopic.PassesTestFunction's body
        }
    }
}
