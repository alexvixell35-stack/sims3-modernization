using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // skintandup (tuning kSkinTanDup, ON: performance, exact; docs/4705).
    //
    // [verified, decompiled 1.67] SimTemperature.AddGetSkinColorChangeInteraction is reached from the SimUpdate
    // temperature block (every 2 sim-minutes per Sim out in strong sun or frost). Each call builds a new
    // GetSkinColorChange.Definition, an instance and, for sun buffs, three posture precondition objects, and then
    // InteractionQueue.AddAfterCheckingForDuplicates drops them all when the queue already holds an interaction of that
    // definition type with the same actor and target (DoesQueueContainDuplicateInteraction). While one is queued (a busy
    // Sim keeps it queued for a long time) every call is garbage.
    // Fix: before EA's body, the same duplicate test EA makes (definition type, actor, target) on the Sim's queue; when
    // it holds, return: EA would add nothing either, and nothing else in the method has an effect. The hook goes in
    // only when the switch is on at load.
    // Counters: [41850] calls answered early (on), [41851] calls EA would drop (switch off), [41852] errors.
    public static partial class Fixes
    {
        const int kSkdFixed = 41850, kSkdWould = 41851, kSkdErrors = 41852;
        static readonly Type sSkdInter = typeof(SimTemperature).GetNestedType("GetSkinColorChange", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sSkdDef = sSkdInter != null ? sSkdInter.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic) : null;

        static void ApplySkinTanDup()
        {
            if (!ShortcutOn("skintandup")) return;
            if (sSkdDef == null) { AppliedLog().Add("skintandup: SimTemperature.GetSkinColorChange.Definition not found, not patched"); return; }
            Patch(typeof(SimTemperature), "AddGetSkinColorChangeInteraction", new Type[] { typeof(Sim), typeof(BuffNames) }, typeof(SkdHook), "AddHook", "AddOrig");
        }

        // Pure (also used by the check): EA's duplicate rule for one queue entry.
        internal static bool SkdDup(bool sameDefType, bool sameActor, bool sameTarget) { return sameDefType && sameActor && sameTarget; }

        // EA's DoesQueueContainDuplicateInteraction for a GetSkinColorChange of this Sim on itself.
        static bool SkdQueued(Sim sim)
        {
            if (sim == null || sim.InteractionQueue == null) return false;
            foreach (InteractionInstance i in sim.InteractionQueue.InteractionList)
                if (i != null && i.InteractionDefinition != null && SkdDup(i.InteractionDefinition.GetType() == sSkdDef, ReferenceEquals(i.InstanceActor, sim), ReferenceEquals(i.Target, sim))) return true;
            return false;
        }

        public static class SkdHook
        {
            public static void AddHook(Sim sim, BuffNames buffToAdd)
            {
                bool dup = false;
                try { dup = SkdQueued(sim); } catch (Exception) { PatchCounters()[kSkdErrors]++; }
                if (dup)
                {
                    if (ShortcutOn("skintandup")) { PatchCounters()[kSkdFixed]++; return; }
                    PatchCounters()[kSkdWould]++;
                }
                AddOrig(sim, buffToAdd);
            }
            public static void AddOrig(Sim sim, BuffNames buffToAdd) { } // receives SimTemperature.AddGetSkinColorChangeInteraction's original header
        }

        // SkinTanDupCheck run     rule rows
        //                 force   the active Sim: the Suntanned moodlet removed, EA's AddGetSkinColorChangeInteraction(Suntanned)
        //                         once (queues one, unless the Sim is immune: NOBUG), then 3 more calls; "skintandup force (switch on|off):
        //                         queued <n>, early +a, would +b; verdict: FIXED|BROKEN|NOBUG". The queued one runs as EA's.
        //                 result  "skintandup result (switch on|off): would 41851=<n>, fixed 41850=<n>, errors 41852=<n>"
        public static object SkinTanDupCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("skintandup");
            if (what == "result")
            {
                string line = "skintandup result (switch " + (on ? "on" : "off") + "): would 41851=" + c[kSkdWould] + ", fixed 41850=" + c[kSkdFixed] + ", errors 41852=" + c[kSkdErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = SkdDup(true, true, true) && !SkdDup(false, true, true) && !SkdDup(true, false, true) && !SkdDup(true, true, false);
                return "skintandup check: rows=" + rows + ", definition found " + (sSkdDef != null) + "; verdict: " + (rows && sSkdDef != null ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "skintandup <run|result|force>";
            Sim sim = Sim.ActiveActor;
            MethodInfo add = typeof(SimTemperature).GetMethod("AddGetSkinColorChangeInteraction", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (sim == null || add == null || sSkdDef == null) return "skintandup force: no active Sim or method; verdict: NOBUG";
            if (sim.BuffManager != null) sim.BuffManager.RemoveElement(BuffNames.Suntanned);  // a Sim already tanned makes EA return before the queue
            int f0 = c[kSkdFixed], w0 = c[kSkdWould], e0 = c[kSkdErrors];
            add.Invoke(null, new object[] { sim, BuffNames.Suntanned });
            bool queued = SkdQueued(sim);
            int f1 = c[kSkdFixed], w1 = c[kSkdWould];
            for (int i = 0; i < 3; i++) add.Invoke(null, new object[] { sim, BuffNames.Suntanned });
            int n = 0;
            foreach (InteractionInstance i in sim.InteractionQueue.InteractionList) if (i != null && i.InteractionDefinition != null && i.InteractionDefinition.GetType() == sSkdDef) n++;
            int early = c[kSkdFixed] - f1, would = c[kSkdWould] - w1, err = c[kSkdErrors] - e0;
            string verdict = !queued || err > 0 || n != 1 ? "NOBUG" : on ? (early == 3 ? "FIXED" : "NOBUG") : (would == 3 && early == 0 ? "BROKEN" : "NOBUG");
            string line2 = "skintandup force (switch " + (on ? "on" : "off") + "): " + sim.FullName + ", queued " + n + " (first call " + (queued ? "queued one" : "queued none") + "), early +" + early + ", would +" + would + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
