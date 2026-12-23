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
            Dispatcher.Register("gradstuckbatch_force", delegate (Args a) { return FgsqRun(a, 0); });
        }

        static readonly string[] kFgsqSwitch = { "gradstuckbatch" };
        static readonly int[] kFgsqWould = { 110030 };
        const BindingFlags kFgsqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgsqBase;
        static bool sFgsqSet;
        static object FgsqGet(object o, Type t, string f) { return t.GetField(f, kFgsqAll).GetValue(o); }
        static void FgsqSet(object o, Type t, string f, object v) { t.GetField(f, kFgsqAll).SetValue(o, v); }
        delegate void FgsqGradFn(SimDescription d);
        static readonly FieldInfo sFgsqTable = typeof(School).GetField("sGraduatingSims", kFgsqAll);
        static SimDescription sFgsqDead, sFgsqNpc;
        static ulong sFgsqDeadId, sFgsqNpcId, sFgsqFamilyId;
        static bool sFgsqOurs;
        static string sFgsqCount;
        static int sFgsqEntries, sFgsqAlarms;  // straight after the trigger

        static SimDescription FgsqFamily()
        {
            foreach (Sim s in Household.ActiveHousehold.Sims) if (s != null && s.InWorld && s.IsHuman) return s.SimDescription;
            return null;
        }

        // The pending alarms of a graduation (EA's two callbacks).
        static int FgsqPending()
        {
            int n = 0;
            foreach (System.Collections.IList list in ((System.Collections.IDictionary)FgsqGet(AlarmManager.Global, typeof(AlarmManager), "mTimers")).Values)
                foreach (object timer in list)
                {
                    Delegate c = timer.GetType().GetField("CallBack").GetValue(timer) as Delegate;
                    if (c != null && c.Method.DeclaringType == typeof(School) && (c.Method.Name == "ShowGraduationMessageCallback" || c.Method.Name == "StartGraduationCallback")) n++;
                }
            return n;
        }

        // The table as a ceremony that has gone wrong leaves it: entries, no alarm.
        static void FgsqStick(params SimDescription[] who)
        {
            if (sFgsqTable.GetValue(null) != null || FgsqPending() > 0) throw new McpException("a graduation is under way in this save");
            System.Collections.IDictionary t = (System.Collections.IDictionary)Activator.CreateInstance(sFgsqTable.FieldType);
            foreach (SimDescription d in who)
            {
                object info = Activator.CreateInstance(typeof(School).GetNestedType("GraduationInformation", kFgsqAll));
                FgsqSet(info, info.GetType(), "State", School.GraduationState.None);
                t[d] = info;
            }
            sFgsqTable.SetValue(null, t);
            sFgsqOurs = true;
        }

        static string FgsqCount()
        {
            int pairs = 0;
            foreach (KeyValuePair<SimDescription, Dictionary<SimDescription, Sims3.Gameplay.Socializing.Relationship>> p in Sims3.Gameplay.Socializing.Relationship.sAllRelationships) pairs += p.Value.Count;
            return "households " + Household.sHouseholdList.Count + ", Sims " + Household.EverySimDescription().Count + ", relationships " + pairs + ", urns " + Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Urnstone>().Length;
        }

        // do stick: a dead Sim, an NPC and a family Sim are stuck; do count: remember the numbers, before the save;
        // do after: what the load has made of it.
        static object FgsqDo(string what, Dictionary<string, object> r)
        {
            if (what == "stick")
            {
                foreach (Sims3.Gameplay.Objects.Urnstone u in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Urnstone>()) if (u.DeadSimsDescription != null && u.DeadSimsDescription.IsValidDescription) sFgsqDead = u.DeadSimsDescription;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdult && s.Service == null && s.Household != null && !s.SimDescription.IsDead) sFgsqNpc = s.SimDescription;
                SimDescription mine = FgsqFamily();
                if (sFgsqDead == null || sFgsqNpc == null || mine == null) throw new McpException("needs an urn, a young adult NPC and a family Sim");
                sFgsqNpc.GraduationType = GraduationType.None; mine.GraduationType = GraduationType.None;
                sFgsqDeadId = sFgsqDead.SimDescriptionId; sFgsqNpcId = sFgsqNpc.SimDescriptionId; sFgsqFamilyId = mine.SimDescriptionId;
                FgsqStick(sFgsqDead, sFgsqNpc, mine);
                sFgsqDead = null; sFgsqNpc = null;  // the world goes away
                r["stuck"] = 3;
                return r;
            }
            if (what == "count") { sFgsqCount = FgsqCount(); r["count"] = sFgsqCount; return r; }
            if (what != "after") throw new McpException("do stick|count|after");
            System.Collections.IDictionary t = sFgsqTable.GetValue(null) as System.Collections.IDictionary;
            bool dead = false, npc = false, family = false;
            if (t != null) foreach (object k in t.Keys)
            {
                ulong id = ((SimDescription)k).SimDescriptionId;
                dead |= id == sFgsqDeadId; npc |= id == sFgsqNpcId; family |= id == sFgsqFamilyId;
            }
            SimDescription n = SimDescription.Find(sFgsqNpcId);
            bool graduated = n != null && n.GraduationType != GraduationType.None;
            int alarms = FgsqPending();
            string now = FgsqCount();
            r["line"] = "gradstuckbatch load (switch " + (ModOn("gradstuckbatch") == true ? "on" : "off") + "): dead in the table " + dead + ", NPC in the table " + npc + " graduated " + graduated + ", family Sim waits " + family + ", alarms " + alarms
                + "; before " + sFgsqCount + "; now " + now + "; verdict: " + (now != sFgsqCount ? "CHANGED" : dead && npc && family && alarms == 0 ? "BROKEN" : !dead && !npc && graduated && family && alarms == 1 ? "FIXED" : "NOBUG");
            return r;
        }

        static object FgsqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgsqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgsqUndo(); sFgsqSet = true; FgsqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgsqSet; FgsqUndo(); return r; }
            if (op == "do") return FgsqDo(a.Str("what"), r);  // also after a load
            if (!sFgsqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 110032) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgsqBase = (int[])c.Clone(); FgsqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFgsqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgsqWould[part];
            int would = c[ws] - sFgsqBase[ws], fixd = c[ws + 1] - sFgsqBase[ws + 1], err = c[ws + 2] - sFgsqBase[ws + 2];
            bool bug;
            string detail = FgsqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgsqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgsqSwitch[part];
            switch (sw)
            {
                case "gradstuckbatch":
                {
                    FgsqStick(new SimDescription());  // a Sim without a household: nobody can bring him to the ceremony any more
                    r["pending"] = FgsqPending();
                    break;
                }
            }
        }

        static void FgsqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgsqSwitch[part];
            switch (sw)
            {
                case "gradstuckbatch":
                {
                    SimDescription d = FgsqFamily();
                    if (d == null) throw new McpException("no family Sim in the world");
                    FgsqGradFn go = (FgsqGradFn)Delegate.CreateDelegate(typeof(FgsqGradFn), typeof(School).GetMethod("GraduateSim", kFgsqAll));  // bind-ok: static
                    go(d);
                    // Read at once and take the alarm away: after 6:30 EA's message alarm is overdue when it is armed and has run a second later.
                    System.Collections.IDictionary t = sFgsqTable.GetValue(null) as System.Collections.IDictionary;
                    sFgsqEntries = t == null ? 0 : t.Count;
                    sFgsqAlarms = FgsqPending();
                    FgsqDropAlarms();
                    break;
                }
            }
        }

        static string FgsqRead(int part, out bool bug)
        {
            bug = sFgsqAlarms == 0;
            return "the next graduate is entered: entries " + sFgsqEntries + ", alarms " + sFgsqAlarms;
        }

        // The pending message alarms, only those: a table was not there before the test, so they are the test's.
        static void FgsqDropAlarms()
        {
            System.Collections.IDictionary timers = (System.Collections.IDictionary)FgsqGet(AlarmManager.Global, typeof(AlarmManager), "mTimers");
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

        static void FgsqUndo()
        {
            if (sFgsqOurs)
            {
                sFgsqTable.SetValue(null, null);
                FgsqDropAlarms();
            }
            sFgsqOurs = false; sFgsqDead = null; sFgsqNpc = null;
            sFgsqSet = false; sFgsqBase = null;
        }
    }
}
