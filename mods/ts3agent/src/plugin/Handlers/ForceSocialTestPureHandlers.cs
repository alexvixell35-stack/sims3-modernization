using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.UI.Hud;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/7004 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   socialtestpure_force:   two NPCs who do not know each other; trigger asks EA's SocialTest.SimsAreNotEnemies. BROKEN = they know each
    //                           other now.
    //   mermaidtestfirst_force: the same two, neither a mermaid; trigger asks EA's MermaidLandBeAskedAboutSecretSocialProcTest 200 times.
    //                           BROKEN = the world was searched each time (the fix's counter did not move); the time is shown.
    // undo removes the relationship that EA's test made.
    public static partial class Handlers
    {
        static void RegisterForceSocialTestPure()
        {
            Dispatcher.Register("socialtestpure_force", delegate (Args a) { return StfqRun(a, 0); });
            Dispatcher.Register("mermaidtestfirst_force", delegate (Args a) { return StfqRun(a, 1); });
        }

        static readonly string[] kStfqSwitch = { "socialtestpure", "mermaidtestfirst" };
        static readonly int[] kStfqWould = { 59080, 59083 };
        const BindingFlags kStfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sStfqBase;
        static bool sStfqSet;
        static Sim sStfqA, sStfqB;
        static bool sStfqBug;
        static string sStfqWhat;

        static bool StfqFits(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.SimDescription.IsValidDescription
                && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot;
        }

        static object StfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kStfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { StfqUndo(); sStfqSet = true; StfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sStfqSet; StfqUndo(); return r; }
            if (!sStfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 59085) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sStfqBase = (int[])c.Clone(); StfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sStfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kStfqWould[part];
            int would = c[ws] - sStfqBase[ws], fixd = c[ws + 1] - sStfqBase[ws + 1], err = c[ws + 2] - sStfqBase[ws + 2];
            bool bug;
            string detail = StfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void StfqSetup(int part, Dictionary<string, object> r)
        {
            foreach (Sim a in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!StfqFits(a)) continue;
                foreach (Sim b in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (b != a && StfqFits(b) && Relationship.Get(a, b, false) == null) { sStfqA = a; sStfqB = b; break; }
                if (sStfqB != null) break;
            }
            if (sStfqB == null) throw new McpException("no two NPC adults on lots who do not know each other");
            r["sim"] = sStfqA.FullName; r["other"] = sStfqB.FullName;
        }

        static void StfqTrigger(int part, Dictionary<string, object> r)
        {
            GreyedOutTooltipCallback cb = null;
            if (part == 0)
            {
                bool fine = SocialTest.SimsAreNotEnemies(sStfqA, sStfqB, null, false, ref cb);
                sStfqBug = Relationship.Get(sStfqA, sStfqB, false) != null;
                sStfqWhat = "strangers not enemies " + fine + ", know each other after the test " + sStfqBug;
                return;
            }
            int before = sStfqBase[59084];
            bool any = false;
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int i = 0; i < 200; i++) any |= SocialTest.MermaidLandBeAskedAboutSecretSocialProcTest(sStfqA, sStfqB, null, true, ref cb);
            int us = (int)w.GetElapsedTime();
            w.Stop(); w.Dispose();
            sStfqBug = (AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[])[59084] == before;
            sStfqWhat = "200 mermaid tests for two humans: answer " + any + ", " + us + " us, world searched " + sStfqBug;
        }

        static string StfqRead(int part, out bool bug)
        {
            bug = sStfqBug;
            return sStfqWhat;
        }

        static void StfqUndo()
        {
            if (sStfqA != null && sStfqB != null && !sStfqA.HasBeenDestroyed && !sStfqB.HasBeenDestroyed)
            {
                Relationship made = Relationship.Get(sStfqA, sStfqB, false);
                if (made != null) Relationship.RemoveRelationship(made);
            }
            sStfqA = null; sStfqB = null; sStfqBug = false; sStfqWhat = null;
            sStfqSet = false; sStfqBase = null;
        }
    }
}
