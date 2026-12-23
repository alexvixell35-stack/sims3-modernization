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
using Sims3.Gameplay.Careers;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12301 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The table is stuck by hand, as a ceremony that has gone wrong leaves it. op do is for the repro through a save and a load.
    public static partial class Handlers
    {
        static void RegisterForceGradStuck()
        {
            Dispatcher.Register("gradstuckbatch_force", delegate (Args a) { return FgsRun(a, 0); });
        }

        static readonly string[] kFgsSwitch = { "gradstuckbatch" };
        static readonly int[] kFgsWould = { 110030 };
        const BindingFlags kFgsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgsBase;
        static bool sFgsSet;
        static object FgsGet(object o, Type t, string f) { return t.GetField(f, kFgsAll).GetValue(o); }
        static void FgsSet(object o, Type t, string f, object v) { t.GetField(f, kFgsAll).SetValue(o, v); }
        delegate void FgsGradFn(SimDescription d);
        static readonly FieldInfo sFgsTable = typeof(School).GetField("sGraduatingSims", kFgsAll);
        static SimDescription sFgsDead, sFgsNpc;
        static ulong sFgsDeadId, sFgsNpcId, sFgsFamilyId;
        static bool sFgsOurs;
        static string sFgsCount;

        static SimDescription FgsFamily()
        {
            foreach (Sim s in Household.ActiveHousehold.Sims) if (s != null && s.InWorld && s.IsHuman) return s.SimDescription;
            return null;
        }

        // The pending alarms of a graduation (EA's two callbacks).
        static int FgsPending()
        {
            int n = 0;
            foreach (System.Collections.IList list in ((System.Collections.IDictionary)FgsGet(AlarmManager.Global, typeof(AlarmManager), "mTimers")).Values)
                foreach (object timer in list)
                {
                    Delegate c = timer.GetType().GetField("CallBack").GetValue(timer) as Delegate;
                    if (c != null && c.Method.DeclaringType == typeof(School) && (c.Method.Name == "ShowGraduationMessageCallback" || c.Method.Name == "StartGraduationCallback")) n++;
                }
            return n;
        }

        // The table as a ceremony that has gone wrong leaves it: entries, no alarm.
        static void FgsStick(params SimDescription[] who)
        {
            if (sFgsTable.GetValue(null) != null || FgsPending() > 0) throw new McpException("a graduation is under way in this save");
            System.Collections.IDictionary t = (System.Collections.IDictionary)Activator.CreateInstance(sFgsTable.FieldType);
            foreach (SimDescription d in who)
            {
                object info = Activator.CreateInstance(typeof(School).GetNestedType("GraduationInformation", kFgsAll));
                FgsSet(info, info.GetType(), "State", School.GraduationState.None);
                t[d] = info;
            }
            sFgsTable.SetValue(null, t);
            sFgsOurs = true;
        }

        static string FgsCount()
        {
            int pairs = 0;
            foreach (KeyValuePair<SimDescription, Dictionary<SimDescription, Sims3.Gameplay.Socializing.Relationship>> p in Sims3.Gameplay.Socializing.Relationship.sAllRelationships) pairs += p.Value.Count;
            return "households " + Household.sHouseholdList.Count + ", Sims " + Household.EverySimDescription().Count + ", relationships " + pairs + ", urns " + Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Urnstone>().Length;
        }

        // do stick: a dead Sim, an NPC and a family Sim are stuck; do count: remember the numbers, before the save;
        // do after: what the load has made of it.
        static object FgsDo(string what, Dictionary<string, object> r)
        {
            if (what == "stick")
            {
                foreach (Sims3.Gameplay.Objects.Urnstone u in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Urnstone>()) if (u.DeadSimsDescription != null && u.DeadSimsDescription.IsValidDescription) sFgsDead = u.DeadSimsDescription;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdult && s.Service == null && s.Household != null && !s.SimDescription.IsDead) sFgsNpc = s.SimDescription;
                SimDescription mine = FgsFamily();
                if (sFgsDead == null || sFgsNpc == null || mine == null) throw new McpException("needs an urn, a young adult NPC and a family Sim");
                sFgsNpc.GraduationType = GraduationType.None; mine.GraduationType = GraduationType.None;
                sFgsDeadId = sFgsDead.SimDescriptionId; sFgsNpcId = sFgsNpc.SimDescriptionId; sFgsFamilyId = mine.SimDescriptionId;
                FgsStick(sFgsDead, sFgsNpc, mine);
                sFgsDead = null; sFgsNpc = null;  // the world goes away
                r["stuck"] = 3;
                return r;
            }
            if (what == "count") { sFgsCount = FgsCount(); r["count"] = sFgsCount; return r; }
            if (what != "after") throw new McpException("do stick|count|after");
            System.Collections.IDictionary t = sFgsTable.GetValue(null) as System.Collections.IDictionary;
            bool dead = false, npc = false, family = false;
            if (t != null) foreach (object k in t.Keys)
            {
                ulong id = ((SimDescription)k).SimDescriptionId;
                dead |= id == sFgsDeadId; npc |= id == sFgsNpcId; family |= id == sFgsFamilyId;
            }
            SimDescription n = SimDescription.Find(sFgsNpcId);
            bool graduated = n != null && n.GraduationType != GraduationType.None;
            int alarms = FgsPending();
            string now = FgsCount();
            r["line"] = "gradstuckbatch load (switch " + (ModOn("gradstuckbatch") == true ? "on" : "off") + "): dead in the table " + dead + ", NPC in the table " + npc + " graduated " + graduated + ", family Sim waits " + family + ", alarms " + alarms
                + "; before " + sFgsCount + "; now " + now + "; verdict: " + (now != sFgsCount ? "CHANGED" : dead && npc && family && alarms == 0 ? "BROKEN" : !dead && !npc && graduated && family && alarms == 1 ? "FIXED" : "NOBUG");
            return r;
        }

        static object FgsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgsUndo(); sFgsSet = true; FgsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgsSet; FgsUndo(); return r; }
            if (op == "do") return FgsDo(a.Str("what"), r);  // also after a load
            if (!sFgsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 110032) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgsBase = (int[])c.Clone(); FgsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFgsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgsWould[part];
            int would = c[ws] - sFgsBase[ws], fixd = c[ws + 1] - sFgsBase[ws + 1], err = c[ws + 2] - sFgsBase[ws + 2];
            bool bug;
            string detail = FgsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgsSwitch[part];
            switch (sw)
            {
                case "gradstuckbatch":
                {
                    FgsStick(new SimDescription());  // a Sim without a household: nobody can bring him to the ceremony any more
                    r["pending"] = FgsPending();
                    break;
                }
            }
        }

        static void FgsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgsSwitch[part];
            switch (sw)
            {
                case "gradstuckbatch":
                {
                    SimDescription d = FgsFamily();
                    if (d == null) throw new McpException("no family Sim in the world");
                    FgsGradFn go = (FgsGradFn)Delegate.CreateDelegate(typeof(FgsGradFn), typeof(School).GetMethod("GraduateSim", kFgsAll));  // bind-ok: static
                    go(d);
                    break;
                }
            }
        }

        static string FgsRead(int part, out bool bug)
        {
            System.Collections.IDictionary t = sFgsTable.GetValue(null) as System.Collections.IDictionary;
            int alarms = FgsPending();
            bug = alarms == 0;
            return "the next graduate is entered: entries " + (t == null ? 0 : t.Count) + ", alarms " + alarms;
        }

        static void FgsUndo()
        {
            if (sFgsOurs)
            {
                sFgsTable.SetValue(null, null);
                System.Collections.IDictionary timers = (System.Collections.IDictionary)FgsGet(AlarmManager.Global, typeof(AlarmManager), "mTimers");
                // copied by hand: the game's mscorlib casts the target array in KeyCollection's CopyTo, so new ArrayList(Keys) throws
                System.Collections.Generic.List<AlarmHandle> handles = new System.Collections.Generic.List<AlarmHandle>(timers.Count);
                foreach (AlarmHandle h in timers.Keys) handles.Add(h);
                foreach (AlarmHandle h in handles)
                {
                    System.Collections.IList l = (System.Collections.IList)timers[h];
                    Delegate c = l.Count == 0 ? null : l[0].GetType().GetField("CallBack").GetValue(l[0]) as Delegate;
                    if (c != null && c.Method.DeclaringType == typeof(School) && c.Method.Name == "ShowGraduationMessageCallback") AlarmManager.Global.RemoveAlarm(h);
                }
            }
            sFgsOurs = false; sFgsDead = null; sFgsNpc = null;
            sFgsSet = false; sFgsBase = null;
        }
    }
}
