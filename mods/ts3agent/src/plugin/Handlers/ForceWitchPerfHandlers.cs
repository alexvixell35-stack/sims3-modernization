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
            Dispatcher.Register("witchspellgate_force", delegate (Args a) { return WpfRun(a, 0); });
            Dispatcher.Register("haswandfast_force", delegate (Args a) { return WpfRun(a, 1); });
        }

        static readonly string[] kWpfSwitch = { "witchspellgate", "haswandfast" };
        static readonly int[] kWpfWould = { 51060, 51063 };
        const BindingFlags kWpfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWpfBase;
        static bool sWpfSet;
        static Sim sWpfA, sWpfB;
        static bool sWpfWitch, sWpfWith, sWpfWithout;
        static string sWpfResult = "", sWpfGated = "";
        static long sWpfMs;

        static Sim WpfNpc(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && s.Inventory != null && s.Inventory.AmountIn<MagicWand>() == 0 && s.Inventory.AmountIn<MagicBroom>() == 0) return s;
            throw new McpException("force: not enough adult NPCs without an occult, a wand and a broom");
        }

        static string WpfSync()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod("WitchSpellGateSync", BindingFlags.Static | BindingFlags.Public) : null;
                if (m != null) return m.Invoke(null, null) as string;
            }
            throw new McpException("witchspellgate_force: Ts3Fixes.Fixes.WitchSpellGateSync not found");
        }

        static object WpfRun(Args a, int part)
        {
            RequireLive();
            string sw = kWpfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WpfUndo(); sWpfSet = true; WpfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWpfSet; WpfUndo(); return r; }
            if (!sWpfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 51065) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWpfBase = (int[])c.Clone(); WpfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWpfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWpfWould[part];
            int would = c[ws] - sWpfBase[ws], fixd = c[ws + 1] - sWpfBase[ws + 1], err = c[ws + 2] - sWpfBase[ws + 2];
            bool bug;
            string detail = WpfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WpfSetup(int part, Dictionary<string, object> r)
        {
            sWpfA = WpfNpc(null);
            r["sim"] = sWpfA.FullName;
            if (part == 0) { sWpfB = WpfNpc(sWpfA); r["target"] = sWpfB.FullName; return; }
            if (!sWpfA.OccultManager.AddOccultType(OccultTypes.Witch, false, false, false)) throw new McpException("haswandfast_force: could not make the NPC a witch for the test");
            sWpfWitch = true;
            if (sWpfA.Inventory.AmountIn<MagicWand>() == 0) throw new McpException("haswandfast_force: the new witch has no wand");
        }

        static void WpfTrigger(int part, Dictionary<string, object> r)
        {
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            if (part == 0)
            {
                sWpfGated = WpfSync();
                InteractionDefinition def = MagicWand.CastGoodLuckCharm.Singleton;
                InteractionObjectPair iop = new InteractionObjectPair(def, sWpfB);
                InteractionInstanceParameters p = new InteractionInstanceParameters(iop, sWpfA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                GreyedOutTooltipCallback tip = null;
                w.Start();
                for (int i = 0; i < 200; i++) sWpfResult = def.Test(ref p, ref tip).ToString();
                w.Stop();
                sWpfMs = (long)(w.GetElapsedTimeFloat() / 1000f); w.Dispose(); r["result"] = sWpfResult; r["ms"] = sWpfMs;
                return;
            }
            w.Start();
            for (int i = 0; i < 500; i++) sWpfWith = MagicWand.HasWand(sWpfA);
            w.Stop();
            sWpfMs = (long)(w.GetElapsedTimeFloat() / 1000f); w.Dispose(); r["ms"] = sWpfMs;
            List<MagicWand> all = sWpfA.Inventory.FindAll<MagicWand>(false);
            foreach (MagicWand x in all) sWpfA.Inventory.RemoveByForce(x);
            try { sWpfWithout = MagicWand.HasWand(sWpfA); }
            finally { foreach (MagicWand x in all) sWpfA.Inventory.ForceAdd(x); }
        }

        static string WpfRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = sWpfResult != "Tuning_OccultTypeNotAllowed";
                if (sWpfResult == "Pass") throw new McpException("witchspellgate_force: a Sim that is no witch passed the spell's Test");
                return sWpfA.FullName + " on " + sWpfB.FullName + ": " + sWpfResult + ", 200 tests " + sWpfMs + " ms, " + sWpfGated;
            }
            if (!sWpfWith || sWpfWithout) throw new McpException("haswandfast_force: wrong answer, with a wand " + sWpfWith + ", without " + sWpfWithout);
            bug = ModOn("haswandfast") != true;
            return sWpfA.FullName + ": with a wand " + sWpfWith + ", without " + sWpfWithout + ", 500 calls " + sWpfMs + " ms, list built " + bug;
        }

        static void WpfUndo()
        {
            if (sWpfB != null) WpfSync();
            if (sWpfWitch && !sWpfA.HasBeenDestroyed)
            {
                List<GameObject> made = new List<GameObject>();  // it had none of these before the test
                foreach (MagicBroom b in sWpfA.Inventory.FindAll<MagicBroom>(false)) made.Add(b);
                foreach (MagicWand x in sWpfA.Inventory.FindAll<MagicWand>(false)) made.Add(x);
                sWpfA.OccultManager.RemoveOccultType(OccultTypes.Witch);
                foreach (GameObject o in made)
                    if (!o.HasBeenDestroyed) { if (sWpfA.Inventory.Contains(o)) sWpfA.Inventory.RemoveByForce(o); o.Destroy(); }
            }
            sWpfA = sWpfB = null; sWpfWitch = sWpfWith = sWpfWithout = false; sWpfResult = sWpfGated = "";
            sWpfSet = false; sWpfBase = null;
        }
    }
}
