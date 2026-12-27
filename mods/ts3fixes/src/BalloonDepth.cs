using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // balloondepth (docs/970 §6, EA crash guard, default off; every Sim). [verified decompiled + logged stack, s1420 bucket
    // "InvalidOperationException @ ActiveTopicData:Get < ActiveTopic:get_CheckRecency < ActiveTopic:CompareTo"]
    // IdleManager.ChooseBalloon picks the thought balloon of an idle (cosmetic). For a Sim in a group talk it goes
    // Sim.GetGroupTalkSpeechBalloonIcon -> SocialComponent.GetTopicsForMainMenu -> SimActiveTopics.BuildUpSortedTopics ->
    // List.Sort (Array.qsort recursion, ActiveTopic.CompareTo -> ActiveTopicData.Get -> Dictionary lookup): about 20 frames.
    // The idle itself can sit deep: the 2026-12-02 stack ran Bicycle.GetOut -> Sim.LoopIdle -> PostureIdle ->
    // StandingPosture.Idle -> StateMachineClient.RequestState/WaitNextEvent/FireEventHandlers -> Sim.ChooseStandingIdle ->
    // IdleManager.ChooseStandingIdle -> ChoosePostureIdle -> ChooseBalloon, and the interpreter's depth limit threw
    // ("The comparer threw an exception. ---> StackOverflowException: The maximum stack depth for the interpreter has been
    // exceeded"). The exception ends the Sim's interaction step and NRaas ErrorTrap / EA reset the Sim (~1 s frame).
    // Guard: ChooseBalloon is swapped; a depth exception (StackOverflowException, itself or as an inner exception) thrown
    // inside EA's body is caught and the idle gets no balloon (EA's own answer when its 50% balloon chance fails). Any other
    // exception passes on unchanged. The swap adds one frame on this path only; the depth error it catches is 20 frames deeper.
    // Counters 5740-5743: [5740] depth errors caught (no balloon), [5741] depth errors seen with the switch off (EA throws),
    // [5742] other exceptions passed on, [5743] check calls where even the guard had no room (the check counts them; the
    // guard itself cannot). Check: BalloonDepthCheck.
    // s1422 (2026-12-04, first build): the guard's catch called two helpers and ShortcutOn, which no longer fit next to the
    // limit (on: caught 0, 4 guard errors); this version makes no call in the catch but SwOn.
    public static partial class Fixes
    {
        const int kBdCaught = 5740, kBdWould = 5741, kBdOther = 5742, kBdNoRoom = 5743;

        static void ApplyBalloonDepth()
        {
            Patch(typeof(IdleManager), "ChooseBalloon", Type.EmptyTypes, typeof(BdHook), "ChooseHook", "ChooseOrig");
        }

        static readonly int kSwBalloonDepth = SwSlot("balloondepth");

        public class BdHook : IdleManager
        {
            public BdHook() : base(null) { }
            // The catch runs right next to the interpreter's depth limit, so it makes as few calls as it can: the type tests
            // inline, the switch through its cached slot (SwOn), the counters through the cached array (no call).
            public object ChooseHook()
            {
                try { return ChooseOrig(); }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    int[] c = sCountersCache;
                    if (!(e is StackOverflowException) && !(e.InnerException is StackOverflowException)) { if (c != null) c[kBdOther]++; throw; }
                    if (!SwOn(kSwBalloonDepth)) { if (c != null) c[kBdWould]++; throw; }
                    if (c != null) c[kBdCaught]++;
                    return null;
                }
            }
            public object ChooseOrig() { return null; }  // receives IdleManager.ChooseBalloon's original body
        }

        static bool BdDepth(Exception e)
        {
            for (int i = 0; e != null && i < 4; i++, e = e.InnerException) if (e is StackOverflowException) return true;
            return false;
        }

        // ---- check (forced repro) ----
        // BalloonDepthCheck 'run': on the first live Sim, a recursion to the interpreter's depth limit, then on the way back up
        // ChooseBalloon is called at each of the 12 frames nearest the limit (through the swap, so the switch decides).
        // Off: EA's body throws the depth error at the frames where it no longer fits (BROKEN). On: those calls return no
        // balloon (FIXED when at least one call was caught); frames so near the limit that the guard's catch has no room still
        // throw, with the switch off as well. Off is BROKEN when the guard saw EA's depth error and let it pass (5741).
        static int sBdThrew, sBdCalls, sBdMax;

        public static object BalloonDepthCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "balloondepth: caught 5740=" + c[kBdCaught] + ", seen off 5741=" + c[kBdWould] + ", other passed on 5742=" + c[kBdOther] + ", no room 5743=" + c[kBdNoRoom];
            if (what == "result") return counters;
            if (what != "run") return "balloondepth <run|result>";
            Sim sim = null;
            foreach (Sim s in LotManager.Actors) if (s != null && !s.HasBeenDestroyed && s.IdleManager != null) { sim = s; break; }
            if (sim == null) return "balloondepth check: no live Sim with an IdleManager (N/A)";
            bool on = ShortcutOn("balloondepth");
            int caught0 = c[kBdCaught], would0 = c[kBdWould];
            sBdThrew = sBdCalls = sBdMax = 0;
            try { BdDown(sim.IdleManager, 0); } catch (Exception) { }
            int caught = c[kBdCaught] - caught0, would = c[kBdWould] - would0;
            c[kBdNoRoom] += on ? sBdThrew : 0;
            // off: EA's body threw at frames where the guard's catch ran (5741 rose). on: the guard caught (5740 rose); the frames
            // that still throw are the ones so near the limit that the catch itself has no room (they throw off too).
            string verdict = sBdCalls == 0 ? "N/A (depth limit not reached)" : on ? (caught > 0 ? "FIXED" : "BROKEN") : (would > 0 ? "BROKEN" : "N/A (no depth error reached the guard)");
            return "balloondepth check (switch " + (on ? "on" : "off") + "): " + sim.FullName + ", limit at depth " + sBdMax + ", ChooseBalloon calls near the limit "
                + sBdCalls + ", threw " + sBdThrew + ", caught by the guard " + caught + ", seen off " + would + "; verdict: " + verdict + "; " + counters;
        }

        // down to the depth limit; each of the 24 frames nearest it calls ChooseBalloon once on the way back up
        static int BdDown(IdleManager m, int depth)
        {
            int left;
            try { left = BdDown(m, depth + 1); }
            catch (Exception e)
            {
                if (!BdDepth(e)) throw;
                sBdMax = depth;
                left = 24;
            }
            if (left > 0)
            {
                sBdCalls++;
                try { m.ChooseBalloon(); }
                catch (Exception e) { if (BdDepth(e)) sBdThrew++; else throw; }
            }
            return left - 1;
        }
    }
}
