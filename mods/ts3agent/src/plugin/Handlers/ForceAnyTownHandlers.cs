using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros for docs/12141 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test itself says whether the place is in town (Fixes.AtwTestPlace); undo sets it back to -1. No wish is given to a Sim.
    public static partial class Handlers
    {
        static void RegisterForceAnyTown()
        {
            Dispatcher.Register("simfestwishtown_force", delegate (Args a) { return AtfRun(a, 0); });
            Dispatcher.Register("wishplaceexists_force", delegate (Args a) { return AtfRun(a, 1); });
            Dispatcher.Register("petgnomedowntown_force", delegate (Args a) { return AtfRun(a, 2); });
        }

        static readonly string[] kAtfSwitch = { "simfestwishtown", "wishplaceexists", "petgnomedowntown" };
        static readonly int[] kAtfWould = { 112800, 112803, 112806 };
        const BindingFlags kAtfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sAtfBase;
        static bool sAtfSet;
        delegate void AtfVoid();
        delegate int AtfInt();
        delegate ActiveNodeBase.CheckResult AtfCheck(ActiveDreamNode n);
        static Sim sAtfSim;
        static ActiveDreamNode sAtfNode;
        static bool sAtfBug, sAtfGnomes;
        static string sAtfWhat;

        static Type AtfFixes()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null && t.GetField("AtwTestPlace") != null) return t;
            }
            throw new McpException("Fixes.AtwTestPlace not found (older ts3fixes package)");
        }

        // 1 = the place is in town, 0 = it is not, -1 = the fix looks for itself.
        static void AtfPlace(int v) { AtfFixes().GetField("AtwTestPlace").SetValue(null, v); }

        static Delegate AtfOurs(Type d, string m) { return Delegate.CreateDelegate(d, AtfFixes().GetMethod(m)); }  // bind-ok: our own static methods

        // EA's own check functions of the three wishes (they do not read the node).
        static string AtfFest()
        {
            string s = "";
            foreach (string n in new string[] { "Park", "Bistro", "Hangout" })
                s += (s == "" ? "" : " ") + ((AtfCheck)Delegate.CreateDelegate(typeof(AtfCheck), typeof(DreamsAndPromisesDelegateFunctions).GetMethod("SimFest" + n + "VenueExistsInWorldCheck", kAtfAll)))(null);  // bind-ok: static
            return s;
        }

        // A wish of the fix that EA would show this Sim now: cocktail lounge, dive bar, dance club, bistro, movie.
        static ActiveDreamNode AtfWish(Sim a)
        {
            Dictionary<ulong, DreamTree> trees = (Dictionary<ulong, DreamTree>)typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kAtfAll).GetValue(null);
            foreach (uint id in new uint[] { 171552916, 171550418, 171552910, 4034766407, 564008792 })
                foreach (DreamTree t in trees.Values)
                    foreach (DreamNodeInstanceBase b in t.Nodes)
                    {
                        DreamNodeInstance d = b as DreamNodeInstance;
                        if (d == null || d.PrimitiveId != id) continue;
                        ActiveDreamNode n = d.CreateDebugNodeForTesting(a, null) as ActiveDreamNode;
                        if (n != null && n.Test() == ActiveNodeBase.CheckResult.kBecomeActive) return n;
                    }
            throw new McpException("none of these wishes suits the active Sim");
        }

        static object AtfRun(Args a, int part)
        {
            RequireLive();
            string sw = kAtfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { AtfUndo(); sAtfSet = true; AtfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sAtfSet; AtfUndo(); return r; }
            if (!sAtfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112808) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sAtfBase = (int[])c.Clone(); AtfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sAtfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kAtfWould[part];
            int would = c[ws] - sAtfBase[ws], fixd = c[ws + 1] - sAtfBase[ws + 1], err = c[ws + 2] - sAtfBase[ws + 2];
            bool bug;
            string detail = AtfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void AtfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kAtfSwitch[part];
            switch (sw)
            {
                case "simfestwishtown":
                {
                    if (GameUtils.GetCurrentWorld() == WorldName.StarlightShores) throw new McpException("not in Starlight Shores: EA's own answer counts there");
                    AtfPlace(0);
                    sAtfWhat = "no place: " + AtfFest();
                    if (sAtfWhat != "no place: kThrowAway kThrowAway kThrowAway") throw new McpException("without a place the wishes must be dropped: " + sAtfWhat);
                    AtfPlace(1);
                    break;
                }
                case "wishplaceexists":
                {
                    sAtfSim = Sim.ActiveActor;
                    if (sAtfSim == null || sAtfSim.DreamsAndPromisesManager == null) throw new McpException("no active Sim with wishes");
                    AtfPlace(1);
                    sAtfNode = AtfWish(sAtfSim);
                    AtfPlace(0);
                    break;
                }
                case "petgnomedowntown":
                {
                    if (GameUtils.GetCurrentWorldType() != WorldType.Downtown) throw new McpException("needs Bridgeport");
                    if (!GameUtils.IsInstalled(ProductVersion.EP5)) throw new McpException("Pets is not installed");
                    sAtfGnomes = true;
                    break;
                }
            }
        }

        static void AtfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kAtfSwitch[part];
            switch (sw)
            {
                case "simfestwishtown":
                {
                    string s = AtfFest();
                    if (s != "kThrowAway kThrowAway kThrowAway" && s != "kBecomeActive kBecomeActive kBecomeActive") throw new McpException("the three wishes differ: " + s);
                    sAtfBug = s[1] == 'T';
                    sAtfWhat = "the wishes for a SimFest in a park, a bistro and a hangout, the place is in town: " + s + "; " + sAtfWhat;
                    break;
                }
                case "wishplaceexists":
                {
                    ActiveNodeBase.CheckResult fresh = sAtfNode.Test(), kept;
                    List<ActiveDreamNode> shown = (List<ActiveDreamNode>)typeof(DreamsAndPromisesManager).GetField("mDreamNodes", kAtfAll).GetValue(sAtfSim.DreamsAndPromisesManager);
                    shown.Add(sAtfNode);
                    try { kept = sAtfNode.Test(); }
                    finally { shown.Remove(sAtfNode); }
                    if (kept != ActiveNodeBase.CheckResult.kBecomeActive) throw new McpException("a wish that is shown already must stay: " + kept);
                    if (fresh != ActiveNodeBase.CheckResult.kBecomeActive && fresh != ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible) throw new McpException("unexpected answer: " + fresh);
                    sAtfBug = fresh == ActiveNodeBase.CheckResult.kBecomeActive;
                    sAtfWhat = "wish " + sAtfNode.PrimitiveId + ", its place is not in town: new " + fresh + ", shown already " + kept;
                    break;
                }
                case "petgnomedowntown":
                {
                    ((AtfVoid)AtfOurs(typeof(AtfVoid), "AtwGnomes"))();
                    int n = ((AtfInt)AtfOurs(typeof(AtfInt), "AtwGnomesRun"))();
                    if (n != 0 && n != 2) throw new McpException("only one of the two alarms is set");
                    AtfForeignAlarm();
                    sAtfBug = n == 0;
                    sAtfWhat = "the start after a load in Bridgeport: alarms for the cat and dog gnomes " + n;
                    break;
                }
            }
        }

        // The load of another save: the handles kept from the save before are those of somebody else's alarm there. It must stay.
        static void AtfForeignAlarm()
        {
            AlarmManager a = AlarmManager.Global;
            FieldInfo cat = AtfFixes().GetField("sAtwCat", kAtfAll), dog = AtfFixes().GetField("sAtwDog", kAtfAll), owner = AtfFixes().GetField("sAtwOwner", kAtfAll);
            if (cat == null || dog == null || owner == null) throw new McpException("this build does not know whose alarms it keeps");
            AlarmHandle oldCat = (AlarmHandle)cat.GetValue(null), oldDog = (AlarmHandle)dog.GetValue(null);
            AlarmHandle other = a.AddAlarm(12f, TimeUnit.Hours, delegate { }, "Ts3Agent.ForeignAlarm", AlarmType.NeverPersisted, null);
            try
            {
                cat.SetValue(null, other);
                owner.SetValue(null, null);
                ((AtfVoid)AtfOurs(typeof(AtfVoid), "AtwGnomes"))();
                if (a.GetTimeLeft(other, TimeUnit.Hours) <= 0f) throw new McpException("the start after a load removed somebody else's alarm");
            }
            finally
            {
                a.RemoveAlarm(other);
                a.RemoveAlarm(oldCat);
                a.RemoveAlarm(oldDog);
            }
        }

        static string AtfRead(int part, out bool bug)
        {
            bug = sAtfBug;
            return sAtfWhat;
        }

        static void AtfUndo()
        {
            AtfPlace(-1);
            if (sAtfGnomes) ((AtfVoid)AtfOurs(typeof(AtfVoid), "AtwGnomes"))();  // sets or removes the alarms as the switch says now
            sAtfSim = null; sAtfNode = null; sAtfWhat = null; sAtfBug = false;
            sAtfSet = false; sAtfBase = null;
        }
    }
}
