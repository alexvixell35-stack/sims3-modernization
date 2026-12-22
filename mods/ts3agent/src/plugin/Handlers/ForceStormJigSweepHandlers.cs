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
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // Forced repros for docs/8403 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The four objects are made for the test.
    public static partial class Handlers
    {
        static void RegisterForceStormJigSweep()
        {
            Dispatcher.Register("stormjigsweep_force", delegate (Args a) { return FsjRun(a, 0); });
        }

        static readonly string[] kFsjSwitch = { "stormjigsweep" };
        static readonly int[] kFsjWould = { 71090 };
        const BindingFlags kFsjAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsjBase;
        static bool sFsjSet;
        static readonly List<GameObject> sFsjMade = new List<GameObject>();
        static bool sFsjBug;
        static string sFsjWhat;

        static object FsjRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsjSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsjUndo(); sFsjSet = true; FsjSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsjSet; FsjUndo(); return r; }
            if (!sFsjSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 71092) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsjBase = (int[])c.Clone(); FsjTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsjBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsjWould[part];
            int would = c[ws] - sFsjBase[ws], fixd = c[ws + 1] - sFsjBase[ws + 1], err = c[ws + 2] - sFsjBase[ws + 2];
            bool bug;
            string detail = FsjRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsjSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsjSwitch[part];
            switch (sw)
            {
                case "stormjigsweep":
                {
                    for (int n = 0; n < 3; n++) sFsjMade.Add(GlobalFunctions.CreateObject("SocialJigOnePerson", Vector3.Empty, 0, Vector3.UnitZ) as GameObject);  // what three bolts leave
                    GameObject other = GlobalFunctions.CreateObject("SocialJigOnePerson", new Vector3(12f, 0f, 12f), 0, Vector3.UnitZ) as GameObject;  // the same object at a real place
                    sFsjMade.Add(other);
                    break;
                }
            }
        }

        static void FsjTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsjSwitch[part];
            switch (sw)
            {
                case "stormjigsweep":
                {
                    foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        Type t = a.GetType("Ts3Fixes.Fixes");
                        MethodInfo m = t != null ? t.GetMethod("SjsSweep", kFsjAll) : null;
                        if (m != null) { m.Invoke(null, null); break; }  // the look a minute after a load
                    }
                    sFsjWhat = "the look has not ended";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        Simulator.Sleep(30u);
                        int left = 0;
                        for (int n = 0; n < 3; n++) if (!sFsjMade[n].HasBeenDestroyed) left++;
                        bool kept = !sFsjMade[3].HasBeenDestroyed;
                        sFsjBug = left > 0 || !kept;
                        sFsjWhat = "objects of old bolts left after a load " + left + " of 3, the one at another place kept " + kept;
                    }));
                    break;
                }
            }
        }

        static string FsjRead(int part, out bool bug)
        {
            bug = sFsjBug;
            return sFsjWhat;
        }

        static void FsjUndo()
        {
            foreach (GameObject g in sFsjMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFsjMade.Clear();
            sFsjWhat = null; sFsjBug = false;
            sFsjSet = false; sFsjBase = null;
        }
    }
}
