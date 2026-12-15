using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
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
    // Numbers are statics read by WerewolfFix1215Check.
    public static partial class Fixes
    {
        static int sWwLogFrom = -1, sWwLogTo = -1, sWwRefused, sWwSkipped, sWwErrors;

        static void ApplyWerewolfFix1215()
        {
            sWwLogFrom = AppliedLog().Count;
            Patch(typeof(BuffOnceBittenTwiceShy), "ShouldAdd", new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) }, typeof(Ww15Hook), "AddHook", "AddOrig");
            Patch(typeof(BuffOnceBittenTwiceShy), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(Ww15Hook), "RemHook", "RemOrig");
            sWwLogTo = AppliedLog().Count;
        }

        static bool Ww15On(Sim actor)
        {
            if (!ShortcutOn("werewolfbiteelig")) return false;
            return ShortcutOn("werewolfbiteelighh") || actor == null || !IsPlayerDesc(actor.SimDescription);
        }

        // Derives from Buff so `base.OnRemoval` is EA's Buff.OnRemoval (non-virtual call); at run time `this` is the BuffOnceBittenTwiceShy.
        public abstract class Ww15Hook : Buff
        {
            protected Ww15Hook() : base(null) { }

            public bool AddHook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                bool r = AddOrig(bm, axisEffected, moodValue);
                if (!r) return false;
                try
                {
                    if (Ww15On(bm.Actor) && !WerewolfFix1215Core.ShouldAdd(true, true, OccultWerewolf.CanBecomeWerewolf(bm.Actor.SimDescription, false)))
                    {
                        sWwRefused++;
                        return false;
                    }
                }
                catch (Exception) { sWwErrors++; }
                return r;
            }
            public bool AddOrig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return false; } // BuffOnceBittenTwiceShy.ShouldAdd

            public void RemHook(BuffManager bm, BuffInstance bi)
            {
                bool skip = false;
                try
                {
                    if (Ww15On(bm.Actor) && !OccultWerewolf.CanBecomeWerewolf(bm.Actor.SimDescription, false)) skip = true;
                }
                catch (Exception) { sWwErrors++; skip = false; }
                if (!skip) { RemOrig(bm, bi); return; }
                sWwSkipped++;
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

        // 'status': swaps in place (2 on a full install), refused ones, how often the fix acted
        public static string WerewolfFix1215Check(string op)
        {
            if (op != "status") return "werewolffix1215 <status>";
            return "werewolffix1215: status hooks=" + EpSwapCount(typeof(Ww15Hook)) + "/2 missed=" + Ww15Missed()
                + " refused=" + sWwRefused + " skippedTurns=" + sWwSkipped + " errors=" + sWwErrors
                + " switches=" + (ShortcutOn("werewolfbiteelig") ? "1" : "0");
        }
    }
}
