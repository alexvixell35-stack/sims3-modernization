using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // slidelounger_force (repro slideloungerwait-force, docs/2147): WaterSlide / DivingBoard
    // GetStateAndConfigureSMCForSimEnteringPool waits for as long as any PoolLounger is in the query's answer, used or not.
    // SIMULATED, one command, no Sim takes part: EA's loop runs only inside the slide animation, so the fix is asked at its own place.
    // The wait of a slide (or board) is opened as our hook does (SlwqEnter), and the hook's answer to EA's query (SlwqAnswer) is
    // asked twice for a stand-in query result that holds a lounger with nobody on it; before the second time the start of the wait is
    // set back by 31 ticks. EA's loop goes on for as long as a lounger is in the answer.
    // Slide and lounger come from the world or, if there is none, from the Buy catalogue; those are destroyed again.
    // Answer: "slideloungerwait force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas of this one call.
    public static partial class Handlers
    {
        const int kSllwIdle = 28640, kSllwHard = 28641, kSllwWould = 28642, kSllwErr = 28643, kSllwWaits = 28644;
        const long kSllwPassed = 31;  // one more than the fix's kSlwqIdleTicks
        const BindingFlags kSllwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceSlideLounger() { Dispatcher.Register("slidelounger_force", ForceSlideLounger); }

        static Type SllwFixes()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                if (t != null && t.GetMethod("SlwqAnswer", kSllwAll) != null) return t;
            }
            throw new McpException("slidelounger_force: the fix is not in the loaded ts3fixes");
        }

        // An object of class t that nobody uses: from the world, else a new one (added to made).
        static GameObject SllwObject(Type t, string[] hints, List<GameObject> made)
        {
            foreach (GameObject g in WfxInWorld(t, null)) if (!g.InUse && (g.ActorsUsingMe == null || g.ActorsUsingMe.Count == 0)) return g;
            string product;
            GameObject n = WfxCreate(t, hints, 400, out product);
            if (n != null) made.Add(n);
            return n;
        }

        static bool SllwLoungerIn(GameObject[] answer)
        {
            foreach (GameObject g in answer) if (g is PoolLounger) return true;
            return false;
        }

        static object ForceSlideLounger(Args a)
        {
            RequireLive();
            int[] c = WfxCounters(kSllwWaits, "slidelounger_force");
            Type fixes = SllwFixes();
            IDictionary waits = (IDictionary)fixes.GetField("sSlwq", kSllwAll).GetValue(null);
            MethodInfo enter = fixes.GetMethod("SlwqEnter", kSllwAll), answer = fixes.GetMethod("SlwqAnswer", kSllwAll);
            List<GameObject> made = new List<GameObject>();
            ulong id = 0;
            int[] was;
            bool goesOn;
            string kind;
            try
            {
                GameObject slide = SllwObject(typeof(WaterSlide), new string[] { "slide" }, made);
                if (slide == null) slide = SllwObject(typeof(DivingBoard), new string[] { "diving" }, made);
                GameObject lounger = SllwObject(typeof(PoolLounger), new string[] { "lounger", "poollounge" }, made);
                if (slide == null || lounger == null) throw new McpException("slidelounger_force: no water slide or diving board, or no pool lounger, in the world or the Buy catalogue");
                if (waits.Contains(slide.ObjectId.Value)) throw new McpException("slidelounger_force: a Sim is on the slide now");
                kind = slide.GetType().Name;
                was = (int[])c.Clone();
                id = (ulong)enter.Invoke(null, new object[] { slide });
                if (id == 0) throw new McpException("slidelounger_force: the wait could not be opened");
                object[] ask = new object[] { id, new GameObject[] { lounger } };
                if (!SllwLoungerIn((GameObject[])answer.Invoke(null, ask))) throw new McpException("slidelounger_force: the lounger was left out before any wait");
                object wait = waits[id];
                foreach (string f in new string[] { "Start", "IdleSince" })
                {
                    FieldInfo fi = wait.GetType().GetField(f, kSllwAll);
                    fi.SetValue(wait, (long)fi.GetValue(wait) - kSllwPassed);
                }
                goesOn = SllwLoungerIn((GameObject[])answer.Invoke(null, ask));
            }
            finally
            {
                if (id != 0) waits.Remove(id);
                foreach (GameObject g in made) if (!g.HasBeenDestroyed) g.Destroy();
            }
            int would = c[kSllwWould] - was[kSllwWould], err = c[kSllwErr] - was[kSllwErr], seen = c[kSllwWaits] - was[kSllwWaits];
            int fixd = c[kSllwIdle] - was[kSllwIdle] + c[kSllwHard] - was[kSllwHard];
            string verdict = err > 0 ? "NOBUG" : goesOn && would > 0 && fixd == 0 ? "BROKEN" : !goesOn && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "slideloungerwait force (switch " + (ModOn("slideloungerwait") == true ? "on" : "off") + "): SIMULATED, an unused lounger in the way of a " + kind + ": EA's wait goes on " + goesOn
                + "; waits on a lounger " + seen + ", would end " + would + ", ended " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kSllwWould] = would; res["fixed_" + kSllwIdle + "_" + kSllwHard] = fixd; res["errors_" + kSllwErr] = err;
            return res;
        }
    }
}
