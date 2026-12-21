using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;

namespace Ts3Agent
{
    // ageuplock_force (forced repro ageuplock-force, docs/2548). Test set-up only.
    // EA (decompiled AgeUp): AgeUp.Run sets the static ActiveAgingInteraction flag, then RunNonPersistable calls StandardEntry;
    // Cleanup clears the flag with no condition, also for an instance that never got it (privacy failed, travel request,
    // left the wait loop). The step builds that state with EA's own objects: Sim A holds an AgeUp mid-transition (its current
    // interaction, state StandardEntry, the flag set) and Sim B's AgeUp that never ran is cleaned up by EA's Cleanup.
    // Off: EA clears A's flag (BROKEN). On: ageuplock sets it again (FIXED). The fake head entry on A's queue and the flag are
    // put back in the same call (no script yields in between), so nothing else sees them and no real aging runs.
    //   op setup: pick two Sims (NPCs first), take the counter base. trigger: the case above. read: the line + counter deltas.
    // The 2026-12-21 run (an older local copy of this step) showed the flag cleared on both arms and no counter, which alone
    // cannot say why. trigger therefore checks the faked state through EA's own StandardEntryCalled / StandardExitCalled and
    // asks the fix's own reader (Fixes.AgeUpLockCheck run) inside the faked window; read adds a diagnosis: "fix reader saw
    // no mid-transition AgeUp" (the fake does not reach the fix's path) or "hook not reached" (the reader saw A, yet neither
    // would 14230 nor fixed 13474 moved: the swapped AgeUp.Cleanup body did not run for this call).
    public static partial class Handlers
    {
        const BindingFlags kAulAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static Sim sAulA, sAulB;
        static int[] sAulBase;
        static string sAulFacts, sAulReader;
        static bool? sAulKept;
        static int sAulReaderUp = -1;

        static void RegisterForceAgeUpLock() { Dispatcher.Register("ageuplock_force", ForceAgeUpLock); }

        static int[] AulCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14230) throw new McpException("ageuplock_force: ts3fixes counters missing or too short (ts3fixes not loaded or an old build)");
            return new int[] { c[14230], c[13474], c[13475], c[13476] };
        }

        // Fixes.AgeUpLockCheck("run") of ts3fixes, and its mid-transition AgeUp count (-1 when not readable).
        static string AulReader(out int up)
        {
            up = -1;
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type ty = asm.GetType("Ts3Fixes.Fixes", false);
                    MethodInfo m = ty == null ? null : ty.GetMethod("AgeUpLockCheck", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (m == null) continue;
                    string s = Convert.ToString(m.Invoke(null, new object[] { "run" }));
                    const string key = "mid-transition AgeUp ";
                    int i = s.IndexOf(key);
                    if (i >= 0)
                    {
                        int j = i + key.Length, k = j;
                        while (k < s.Length && char.IsDigit(s[k])) k++;
                        if (k > j) up = int.Parse(s.Substring(j, k - j));
                    }
                    return s;
                }
            }
            catch (Exception x) { return "reader threw " + x.GetType().Name; }
            return null;
        }

        static object ForceAgeUpLock(Args a)
        {
            string op = a.Str("op", "read");
            FieldInfo flag = typeof(Sims3.Gameplay.ActorSystems.AgeUp).GetField("ActiveAgingInteraction", kAulAll);
            FieldInfo state = typeof(InteractionInstance).GetField("mInteractionState", kAulAll);
            FieldInfo list = typeof(InteractionQueue).GetField("mInteractionList", kAulAll);
            FieldInfo head = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kAulAll);
            if (flag == null || state == null || list == null || head == null) throw new McpException("ageuplock_force: EA members not found (AgeUp.ActiveAgingInteraction, mInteractionState, mInteractionList, mIsHeadInteractionActive)");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                if ((bool)flag.GetValue(null)) throw new McpException("ageuplock_force: a real age transition is running (AgeUp flag set); try again later");
                sAulA = null; sAulB = null;
                for (int pass = 0; pass < 2 && sAulB == null; pass++)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.InteractionQueue == null || !s.SimDescription.IsHuman) continue;
                        if (pass == 0 && s.IsSelectable) continue;
                        if (s == sAulA) continue;
                        if (sAulA == null) sAulA = s; else { sAulB = s; break; }
                    }
                if (sAulA == null || sAulB == null) throw new McpException("ageuplock_force: fewer than two human Sims in the world");
                sAulBase = AulCounters(); sAulFacts = null; sAulKept = null; sAulReader = null; sAulReaderUp = -1;
                r["a"] = sAulA.FullName; r["b"] = sAulB.FullName;
                return r;
            }
            if (op == "trigger")
            {
                if (sAulA == null || sAulB == null || sAulA.HasBeenDestroyed || sAulB.HasBeenDestroyed) throw new McpException("ageuplock_force: run op setup first (Sims gone)");
                if ((bool)flag.GetValue(null)) throw new McpException("ageuplock_force: a real age transition is running (AgeUp flag set)");
                InteractionPriority pr = new InteractionPriority(InteractionPriorityLevel.High);
                Sims3.Gameplay.ActorSystems.AgeUp mid = Sims3.Gameplay.ActorSystems.AgeUp.Singleton.CreateInstance(sAulA, sAulA, pr, true, true) as Sims3.Gameplay.ActorSystems.AgeUp;
                Sims3.Gameplay.ActorSystems.AgeUp never = Sims3.Gameplay.ActorSystems.AgeUp.Singleton.CreateInstance(sAulB, sAulB, pr, true, true) as Sims3.Gameplay.ActorSystems.AgeUp;
                if (mid == null || never == null) throw new McpException("ageuplock_force: AgeUp.Singleton.CreateInstance gave no AgeUp");
                state.SetValue(mid, Enum.ToObject(state.FieldType, 1)); // StandardEntry: entered, not yet exited
                if (!mid.StandardEntryCalled || mid.StandardExitCalled) throw new McpException("ageuplock_force: the faked StandardEntry state did not take on Sim A's AgeUp");
                List<InteractionInstance> q = list.GetValue(sAulA.InteractionQueue) as List<InteractionInstance>;
                if (q == null) throw new McpException("ageuplock_force: Sim A's interaction list not readable");
                bool headWas = (bool)head.GetValue(sAulA.InteractionQueue);
                bool after;
                q.Insert(0, mid);
                head.SetValue(sAulA.InteractionQueue, true);
                try
                {
                    if (sAulA.CurrentInteraction != mid) throw new McpException("ageuplock_force: Sim A's current interaction is not the mid-transition AgeUp");
                    flag.SetValue(null, true); // what A's AgeUp.Run does before RunNonPersistable
                    sAulReader = AulReader(out sAulReaderUp); // the fix's own view of this state, before EA's Cleanup
                    never.Cleanup();           // EA's Cleanup of B's instance that never got the flag
                    after = (bool)flag.GetValue(null);
                }
                finally
                {
                    q.Remove(mid);
                    head.SetValue(sAulA.InteractionQueue, headWas);
                    flag.SetValue(null, false); // as before the set-up: no transition runs
                }
                sAulKept = after;
                sAulFacts = sAulA.FullName + "'s AgeUp mid-transition held the flag; " + sAulB.FullName + "'s unstarted AgeUp.Cleanup ran; flag after Cleanup " + (after ? "kept" : "cleared");
                r["kept"] = after;
                return r;
            }
            if (op != "read") throw new McpException("ageuplock_force: op must be setup, trigger or read");
            bool? on = ModOn("ageuplock");
            int[] now = AulCounters();
            int[] b = sAulBase ?? new int[4];
            string verdict = sAulKept == null ? "NOBUG" : sAulKept.Value ? "FIXED" : "BROKEN";
            bool hookMoved = now[0] - b[0] > 0 || now[1] - b[1] > 0 || now[3] - b[3] > 0;
            string why = sAulKept == null || hookMoved ? "-" : sAulReaderUp == 0 ? "fix reader saw no mid-transition AgeUp (the fake does not reach the fix's path)"
                : sAulReaderUp > 0 ? "hook not reached (the reader saw A mid-transition, no counter moved)" : "fix reader not available";
            string line = "ageuplock force (switch " + (on == true ? "on" : "off") + "): " + (sAulFacts ?? "not triggered") + "; verdict: " + verdict
                + "; deltas would 14230=" + (now[0] - b[0]) + ", fixed 13474=" + (now[1] - b[1]) + ", fixed down 13475=" + (now[2] - b[2]) + ", errors 13476=" + (now[3] - b[3])
                + "; reader: " + (sAulReader ?? "-") + "; diagnosis: " + why;
            r["line"] = line;
            return r;
        }
    }
}
