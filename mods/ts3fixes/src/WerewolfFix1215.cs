using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // docs/2068, one EA werewolf bug. werewolfbiteelig + werewolfbiteelighh (default on, EA bug: household too). Rules in WerewolfFix1215Core.cs.
    //  werewolfbiteelig  The werewolf bite adds BuffOnceBittenTwiceShy (SocialCallback, AddElement -> BuffManager.AddBuff -> Buff.ShouldAdd); when it ends,
    //                    OnRemoval makes the Sim a werewolf and forces the transformation. Both ShouldAdd and OnRemoval test only
    //                    CurrentOccultTypes == None. EA's own OccultWerewolf.CanBecomeWerewolf(desc, false) (used by the story-progression
    //                    AddWerewolves) also refuses a ghost, a pregnant Sim, a robot, an imaginary friend. Hooks: ShouldAdd returns false
    //                    when it refuses (no buff, no curse); OnRemoval skips the occult add + transformation when it refuses now (a
    //                    pregnancy that began after the bite), the buff is still removed by Buff.OnRemoval as in EA.
    // The bite social's own test (SocialTest.TestSimIsAWerewolfAndCanBite) is left alone: the buff refusing is enough.
    // Counters (PatchCounters, block 24240-24279): [24240] would (bite buff for a Sim CanBecomeWerewolf refuses, runtime switch off or
    // household Sim with werewolfbiteelighh off: EA's ShouldAdd answer kept), [24241] buff refused (NPC), [24242] buff refused (household
    // Sim), [24243] errors, [24244] turn skipped at the buff's end, [24245] would turn at the buff's end (switch off). The detection
    // (EA's CanBecomeWerewolf, read-only) runs the same way on and off.
    public static partial class Fixes
    {
        const int kWwWould = 24240, kWwNpc = 24241, kWwHh = 24242, kWwErrors = 24243, kWwSkipped = 24244, kWwWouldTurn = 24245;
        static int sWwLogFrom = -1, sWwLogTo = -1;

        static void ApplyWerewolfFix1215()
        {
            sWwLogFrom = AppliedLog().Count;
            Patch(typeof(BuffOnceBittenTwiceShy), "ShouldAdd", new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) }, typeof(Ww15Hook), "AddHook", "AddOrig");
            Patch(typeof(BuffOnceBittenTwiceShy), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(Ww15Hook), "RemHook", "RemOrig");
            sWwLogTo = AppliedLog().Count;
        }

        // True when the switches let the fix act for this Sim (household Sims need the hh twin too).
        static bool Ww15On(Sim actor, out bool hh)
        {
            hh = actor != null && IsPlayerDesc(actor.SimDescription);
            if (!ShortcutOn("werewolfbiteelig")) return false;
            return !hh || ShortcutOn("werewolfbiteelighh");
        }

        // Derives from Buff so `base.OnRemoval` is EA's Buff.OnRemoval (non-virtual call); at run time `this` is the BuffOnceBittenTwiceShy.
        public abstract class Ww15Hook : Buff
        {
            protected Ww15Hook() : base(null) { }

            public bool AddHook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                bool r = AddOrig(bm, axisEffected, moodValue);
                if (!r) return false;
                int[] c = PatchCounters();
                try
                {
                    if (!WerewolfFix1215Core.ShouldAdd(true, true, OccultWerewolf.CanBecomeWerewolf(bm.Actor.SimDescription, false)))
                    {
                        bool hh;
                        if (!Ww15On(bm.Actor, out hh)) { c[kWwWould]++; return r; } // EA's answer kept
                        c[hh ? kWwHh : kWwNpc]++;
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWwErrors]++; }
                return r;
            }
            public bool AddOrig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return false; } // BuffOnceBittenTwiceShy.ShouldAdd

            public void RemHook(BuffManager bm, BuffInstance bi)
            {
                int[] c = PatchCounters();
                bool skip = false;
                try
                {
                    if (!OccultWerewolf.CanBecomeWerewolf(bm.Actor.SimDescription, false))
                    {
                        bool hh;
                        if (Ww15On(bm.Actor, out hh)) skip = true;
                        else c[kWwWouldTurn]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWwErrors]++; skip = false; }
                if (!skip) { RemOrig(bm, bi); return; }
                c[kWwSkipped]++;
                base.OnRemoval(bm, bi);  // EA's body minus the occult add and ForceTransformation
            }
            public void RemOrig(BuffManager bm, BuffInstance bi) { } // BuffOnceBittenTwiceShy.OnRemoval
        }

        static string Ww15Missed()
        {
            if (sWwLogFrom < 0 || sWwLogTo < sWwLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sWwLogFrom; i < sWwLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (2 on a full install), refused ones, the counters.
        // 'result': one line "werewolfbiteelig result (switch on|off): would 24240=, fixed 24241=, fixed hh 24242=, errors 24243=, turn skipped 24244=, would turn 24245="
        //           (also to ts3native.log for the queue's logRequire).
        public static string WerewolfFix1215Check(string op)
        {
            int[] c = PatchCounters();
            string counts = "would 24240=" + c[kWwWould] + ", fixed 24241=" + c[kWwNpc] + ", fixed hh 24242=" + c[kWwHh] + ", errors 24243=" + c[kWwErrors]
                + ", turn skipped 24244=" + c[kWwSkipped] + ", would turn 24245=" + c[kWwWouldTurn];
            if (op == "result")
            {
                string line = "werewolfbiteelig result (switch " + (ShortcutOn("werewolfbiteelig") ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (op != "status") return "werewolffix1215 <status|result>";
            return "werewolffix1215: status hooks=" + EpSwapCount(typeof(Ww15Hook)) + "/2 missed=" + Ww15Missed()
                + " " + counts + " switches=" + (ShortcutOn("werewolfbiteelig") ? "1" : "0");
        }
    }
}
