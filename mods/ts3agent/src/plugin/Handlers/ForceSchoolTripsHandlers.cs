using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12202 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The trip is EA's own; the clock is moved on before the bus can come. The parent is a made entry of the family tree, taken out again.
    public static partial class Handlers
    {
        static void RegisterForceSchoolTrips()
        {
            Dispatcher.Register("fieldtripend_force", delegate (Args a) { return FsyqRun(a, 0); });
            Dispatcher.Register("failwarnparent_force", delegate (Args a) { return FsyqRun(a, 1); });
        }

        static readonly string[] kFsyqSwitch = { "fieldtripend", "failwarnparent" };
        static readonly int[] kFsyqWould = { 109060, 109063 };
        const BindingFlags kFsyqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsyqBase;
        static bool sFsyqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsyqPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        delegate void FsyqVoidFn();
        static object FsyqGet(object o, Type t, string f) { return t.GetField(f, kFsyqAll).GetValue(o); }
        static void FsyqSet(object o, Type t, string f, object v) { t.GetField(f, kFsyqAll).SetValue(o, v); }
        static Delegate FsyqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsyqAll)); }  // bind-ok: EA's concrete methods
        static Sim sFsyqSim;
        static FieldTripSituation sFsyqTrip;
        static Genealogy sFsyqParent;
        static bool sFsyqWarned, sFsyqBug;
        static float sFsyqGrade;
        static string sFsyqWhat;

        static void FsyqPupil()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.IsNPC && s.SimDescription.Child && s.School != null && s.School.CareerLoc != null && s.LotHome != null && s.SimDescription.Genealogy != null
                    && FieldTripSituation.GetFieldTripSituation(s) == null) { sFsyqSim = s; return; }
            throw new McpException("no NPC child with a school in this town");
        }

        // The hourly look of ts3fixes, now
        static void FsyqPass()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t == null ? null : t.GetMethod("SchoolTripPass", kFsyqAll);
                if (m != null) { m.Invoke(null, null); return; }
            }
            throw new McpException("SchoolTripPass not found (older ts3fixes package)");
        }

        static object FsyqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsyqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsyqUndo(); sFsyqSet = true; FsyqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsyqSet; FsyqUndo(); return r; }
            if (!sFsyqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109065) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsyqBase = (int[])c.Clone(); FsyqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsyqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsyqWould[part];
            int would = c[ws] - sFsyqBase[ws], fixd = c[ws + 1] - sFsyqBase[ws + 1], err = c[ws + 2] - sFsyqBase[ws + 2];
            bool bug;
            string detail = FsyqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsyqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsyqSwitch[part];
            switch (sw)
            {
                case "fieldtripend":
                {
                    FsyqPupil();
                    RabbitHole hole = null;
                    foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                        if (h is IFieldTrippable && h.RabbitHoleProxy != null && h.RabbitHoleProxy.LotCurrent != null && !h.RabbitHoleProxy.LotCurrent.IsWorldLot) { hole = h; break; }
                    if (hole == null) throw new McpException("no place for a field trip in this town");
                    for (int i = 0; i < 24 && SimClock.Hours24 != 10; i++) SimClock.AddOneHour();
                    List<SimDescription> pupils = new List<SimDescription>();
                    pupils.Add(sFsyqSim.SimDescription);
                    sFsyqTrip = FieldTripSituation.Create(pupils, CASAgeGenderFlags.Child, sFsyqSim.School, hole);
                    if (sFsyqTrip.SituationExited || FieldTripSituation.GetFieldTripSituation(sFsyqSim) != sFsyqTrip) throw new McpException("EA's trip found no adult");
                    r["school_ends"] = sFsyqSim.School.FinishTime;
                    break;
                }
                case "failwarnparent":
                {
                    FsyqPupil();
                    School s = sFsyqSim.School;
                    sFsyqWarned = (bool)FsyqGet(s, typeof(School), "mReceivedFailingWarning");
                    sFsyqGrade = (float)FsyqGet(s, typeof(Career), "mPerformance");
                    // a parent of whom only the family tree knows, as after a move to another world
                    sFsyqParent = new Genealogy(FsyqPick().SimDescription);
                    FsyqSet(sFsyqParent, typeof(Genealogy), "mSim", null);
                    if (sFsyqParent.SimDescription != null) throw new McpException("the parent still has a description");
                    sFsyqSim.SimDescription.Genealogy.Parents.Insert(0, sFsyqParent);
                    FsyqSet(s, typeof(School), "mReceivedFailingWarning", false);
                    FsyqSet(s, typeof(Career), "mPerformance", -100f);
                    break;
                }
            }
        }

        static void FsyqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsyqSwitch[part];
            switch (sw)
            {
                case "fieldtripend":
                {
                    int late = ((int)sFsyqSim.School.FinishTime + 2) % 24;
                    for (int i = 0; i < 24 && SimClock.Hours24 != late; i++) SimClock.AddOneHour();
                    FsyqPass();
                    sFsyqBug = FieldTripSituation.GetFieldTripSituation(sFsyqSim) != null;
                    sFsyqWhat = "a child two hours after school: still on the field trip " + sFsyqBug + ", trip over " + sFsyqTrip.SituationExited;
                    break;
                }
                case "failwarnparent":
                {
                    School s = sFsyqSim.School;
                    SimDescription d = sFsyqSim.SimDescription;
                    Household home = d.Household;
                    FsyqVoidFn end = (FsyqVoidFn)FsyqFn(typeof(FsyqVoidFn), s, typeof(School), "RegularWorkDayEndAlarmHandler");
                    string error = "none";
                    FsyqSet(s, typeof(Occupation), "mTookDayOff", true);
                    FsyqSet(d, typeof(SimDescription), "mHousehold", Sim.ActiveActor.Household);  // one of the player's children for this call: the warning is for them only
                    try { end(); }
                    catch (NullReferenceException e) { error = e.GetType().Name; }
                    finally { FsyqSet(d, typeof(SimDescription), "mHousehold", home); }
                    bool rest = !(bool)FsyqGet(s, typeof(Occupation), "mTookDayOff");
                    sFsyqBug = error != "none" || !rest;
                    sFsyqWhat = "a failing child with a parent in another world: script error " + error + ", the rest of the day's end was done " + rest;
                    break;
                }
            }
        }

        static string FsyqRead(int part, out bool bug)
        {
            bug = sFsyqBug;
            return sFsyqWhat;
        }

        static void FsyqUndo()
        {
            if (sFsyqTrip != null && !sFsyqTrip.SituationExited) sFsyqTrip.Exit();
            if (sFsyqParent != null)
            {
                sFsyqSim.SimDescription.Genealogy.Parents.Remove(sFsyqParent);
                FsyqSet(sFsyqSim.School, typeof(School), "mReceivedFailingWarning", sFsyqWarned);
                FsyqSet(sFsyqSim.School, typeof(Career), "mPerformance", sFsyqGrade);
            }
            sFsyqTrip = null; sFsyqParent = null; sFsyqSim = null; sFsyqWhat = null; sFsyqBug = false;
            sFsyqSet = false; sFsyqBase = null;
        }
    }
}
