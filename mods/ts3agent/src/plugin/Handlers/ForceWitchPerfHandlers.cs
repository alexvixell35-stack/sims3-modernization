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
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6203 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   witchspellgate_force: two NPCs without an occult; trigger brings the spell tunings in line with the switch
    //                         (Fixes.WitchSpellGateSync) and runs EA's Test of the Good Luck Charm. BROKEN = refused only by the
    //                         spell's own Test or a later shared test; FIXED = refused by EA's occult filter. The time is for information.
    //   haswandfast_force:    an NPC made a witch; trigger asks HasWand with and without a wand. BROKEN = EA's list way was used;
    //                         a wrong answer is an error in both arms.
    // undo brings the tunings back in line with the switch and takes back the occult and what came with it.
    public static partial class Handlers
    {
        static void RegisterForceWitchPerf()
        {
            Dispatcher.Register("witchspellgate_force", delegate (Args a) { return WpfwRun(a, 0); });
            Dispatcher.Register("haswandfast_force", delegate (Args a) { return WpfwRun(a, 1); });
        }

        static readonly string[] kWpfwSwitch = { "witchspellgate", "haswandfast" };
        static readonly int[] kWpfwWould = { 51060, 51063 };
        const BindingFlags kWpfwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWpfwBase;
        static bool sWpfwSet;
        static Sim sWpfwA, sWpfwB;
        static bool sWpfwWitch, sWpfwWith, sWpfwWithout;
        static string sWpfwResult = "", sWpfwGated = "";
        static long sWpfwMs;

        static Sim WpfwNpc(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && s.Inventory != null && s.Inventory.AmountIn<MagicWand>() == 0 && s.Inventory.AmountIn<MagicBroom>() == 0) return s;
            throw new McpException("force: not enough adult NPCs without an occult, a wand and a broom");
        }

        static string WpfwSync()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod("WitchSpellGateSync", BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) return m.Invoke(null, null) as string;
            }
            throw new McpException("witchspellgate_force: Ts3Fixes.Fixes.WitchSpellGateSync not found");
        }

        static object WpfwRun(Args a, int part)
        {
            RequireLive();
            string sw = kWpfwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WpfwUndo(); sWpfwSet = true; WpfwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWpfwSet; WpfwUndo(); return r; }
            if (!sWpfwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 51065) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWpfwBase = (int[])c.Clone(); WpfwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWpfwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWpfwWould[part];
            int would = c[ws] - sWpfwBase[ws], fixd = c[ws + 1] - sWpfwBase[ws + 1], err = c[ws + 2] - sWpfwBase[ws + 2];
            bool bug;
            string detail = WpfwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WpfwSetup(int part, Dictionary<string, object> r)
        {
            sWpfwA = WpfwNpc(null);
            r["sim"] = sWpfwA.FullName;
            if (part == 0) { sWpfwB = WpfwNpc(sWpfwA); r["target"] = sWpfwB.FullName; return; }
            if (!sWpfwA.OccultManager.AddOccultType(OccultTypes.Witch, false, false, false)) throw new McpException("haswandfast_force: could not make the NPC a witch for the test");
            sWpfwWitch = true;
            if (sWpfwA.Inventory.AmountIn<MagicWand>() == 0) throw new McpException("haswandfast_force: the new witch has no wand");
        }

        static void WpfwTrigger(int part, Dictionary<string, object> r)
        {
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            if (part == 0)
            {
                sWpfwGated = WpfwSync();
                InteractionDefinition def = MagicWand.CastGoodLuckCharm.Singleton;
                InteractionObjectPair iop = new InteractionObjectPair(def, sWpfwB);
                InteractionInstanceParameters p = new InteractionInstanceParameters(iop, sWpfwA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                GreyedOutTooltipCallback tip = null;
                w.Start();
                for (int i = 0; i < 200; i++) sWpfwResult = def.Test(ref p, ref tip).ToString();
                w.Stop();
                sWpfwMs = (long)(w.GetElapsedTimeFloat() / 1000f); w.Dispose(); r["result"] = sWpfwResult; r["ms"] = sWpfwMs;
                return;
            }
            w.Start();
            for (int i = 0; i < 500; i++) sWpfwWith = MagicWand.HasWand(sWpfwA);
            w.Stop();
            sWpfwMs = (long)(w.GetElapsedTimeFloat() / 1000f); w.Dispose(); r["ms"] = sWpfwMs;
            List<MagicWand> all = sWpfwA.Inventory.FindAll<MagicWand>(false);
            foreach (MagicWand x in all) sWpfwA.Inventory.RemoveByForce(x);
            try { sWpfwWithout = MagicWand.HasWand(sWpfwA); }
            finally { foreach (MagicWand x in all) sWpfwA.Inventory.ForceAdd(x); }
        }

        static string WpfwRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = sWpfwResult != "Tuning_OccultTypeNotAllowed";
                if (sWpfwResult == "Pass") throw new McpException("witchspellgate_force: a Sim that is no witch passed the spell's Test");
                return sWpfwA.FullName + " on " + sWpfwB.FullName + ": " + sWpfwResult + ", 200 tests " + sWpfwMs + " ms, " + sWpfwGated;
            }
            if (!sWpfwWith || sWpfwWithout) throw new McpException("haswandfast_force: wrong answer, with a wand " + sWpfwWith + ", without " + sWpfwWithout);
            bug = ModOn("haswandfast") != true;
            return sWpfwA.FullName + ": with a wand " + sWpfwWith + ", without " + sWpfwWithout + ", 500 calls " + sWpfwMs + " ms, list built " + bug;
        }

        static void WpfwUndo()
        {
            if (sWpfwB != null) WpfwSync();
            if (sWpfwWitch && !sWpfwA.HasBeenDestroyed)
            {
                List<GameObject> made = new List<GameObject>();  // it had none of these before the test
                foreach (MagicBroom b in sWpfwA.Inventory.FindAll<MagicBroom>(false)) made.Add(b);
                foreach (MagicWand x in sWpfwA.Inventory.FindAll<MagicWand>(false)) made.Add(x);
                sWpfwA.OccultManager.RemoveOccultType(OccultTypes.Witch);
                foreach (GameObject o in made)
                    if (!o.HasBeenDestroyed) { if (sWpfwA.Inventory.Contains(o)) sWpfwA.Inventory.RemoveByForce(o); o.Destroy(); }
            }
            sWpfwA = sWpfwB = null; sWpfwWitch = sWpfwWith = sWpfwWithout = false; sWpfwResult = sWpfwGated = "";
            sWpfwSet = false; sWpfwBase = null;
        }
    }
}
