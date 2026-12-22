using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DynamicChallenges;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.ChallengeDelegates;

namespace Ts3Fixes
{
    // shellbottle harness check (docs/2951). Read-only: the events are built here and never sent, no challenge changes.
    public static partial class Fixes
    {
        // ShellBottleCheck force: binds a delegate to the start function (the same static method EA's
        //   DynamicChallengeLeafCircumstance binds by name), calls it for the three bottle types and for a real shell (Conch), and runs
        //   EA's rule on the answers: a subject equal to the event's type is counted.
        //   BROKEN = a bottle is counted; FIXED = no bottle is counted and the shell still is.
        //   result  one line "shellbottle result (switch on|off): would 31011=, fixed 31010=, errors 31012=" (also to ts3native.log)
        public static object ShellBottleCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("shellbottle");
            if (what == "result")
            {
                string line = "shellbottle result (switch " + (on ? "on" : "off") + "): would 31011=" + c[kShbWould] + ", fixed 31010=" + c[kShbFixed] + ", errors 31012=" + c[kShbErrors];
                DiagLine(line);
                return line;
            }
            if (what != "force") return "shellbottle <force|result>";
            bool rows = ShbIsBottle(SeashellTypes.MessageInABottle) && ShbIsBottle(SeashellTypes.MessageInABottleMapFrag) && ShbIsBottle(SeashellTypes.MessageInABottlePlumbobIsland)
                && !ShbIsBottle(SeashellTypes.Conch) && !ShbIsBottle(SeashellTypes.Undefined);
            int w0 = c[kShbWould], f0 = c[kShbFixed], e0 = c[kShbErrors];
            System.Reflection.MethodInfo m = typeof(ChallengeDelegateFunctions).GetMethod("ForcedMatchSeashellTypeIfNotBottle", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            ChallengePotentialStartCheckFunctionDelegate fn = m == null ? null : Delegate.CreateDelegate(typeof(ChallengePotentialStartCheckFunctionDelegate), m) as ChallengePotentialStartCheckFunctionDelegate;
            if (fn == null) return "shellbottle force: the start function could not be bound; verdict: UNEXPECTED";
            SeashellTypes[] types = { SeashellTypes.MessageInABottle, SeashellTypes.MessageInABottleMapFrag, SeashellTypes.MessageInABottlePlumbobIsland, SeashellTypes.Conch };
            int bottlesCounted = 0;
            bool shellCounted = false;
            string subjects = "";
            for (int i = 0; i < types.Length; i++)
            {
                List<ChallengeNodeSubject> l = fn(new GuidEvent<SeashellTypes>(EventTypeId.kShellCollected, Sim.ActiveActor, types[i]), null, Sim.ActiveActor);
                ulong subject = l != null && l.Count == 1 && l[0] != null ? l[0].EnumValue : ulong.MaxValue;
                bool counted = subject == (ulong)types[i];   // SeashellTypeMatchesSubjectFeedbackFunction's test
                if (i < 3) { if (counted) bottlesCounted++; } else shellCounted = counted;
                subjects += (i > 0 ? ", " : "") + types[i] + " -> " + subject;
            }
            string verdict = !rows || !shellCounted ? "UNEXPECTED" : bottlesCounted == 3 ? "BROKEN" : bottlesCounted == 0 ? "FIXED" : "UNEXPECTED";
            return "shellbottle force (switch " + (on ? "on" : "off") + "): rows=" + rows + "; subjects: " + subjects + "; bottles counted " + bottlesCounted + " of 3, shell counted " + shellCounted
                + "; would 31011 +" + (c[kShbWould] - w0) + ", fixed 31010 +" + (c[kShbFixed] - f0) + ", errors 31012 +" + (c[kShbErrors] - e0) + "; verdict: " + verdict;
        }
    }
}
