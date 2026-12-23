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
            Dispatcher.Register("fieldtripend_force", delegate (Args a) { return FsyRun(a, 0); });
            Dispatcher.Register("failwarnparent_force", delegate (Args a) { return FsyRun(a, 1); });
        }

        static readonly string[] kFsySwitch = { "fieldtripend", "failwarnparent" };
        static readonly int[] kFsyWould = { 109060, 109063 };
        const BindingFlags kFsyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsyBase;
        static bool sFsySet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsyPick(params Sim[] not)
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

        delegate void FsyVoidFn();
        static object FsyGet(object o, Type t, string f) { return t.GetField(f, kFsyAll).GetValue(o); }
        static void FsySet(object o, Type t, string f, object v) { t.GetField(f, kFsyAll).SetValue(o, v); }
        static Delegate FsyFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsyAll)); }  // bind-ok: EA's concrete methods
        static Sim sFsySim;
        static FieldTripSituation sFsyTrip;
        static Genealogy sFsyParent;
        static bool sFsyWarned, sFsyBug;
        static float sFsyGrade;
        static string sFsyWhat;

        static void FsyPupil()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.IsNPC && s.SimDescription.Child && s.School != null && s.School.CareerLoc != null && s.LotHome != null && s.SimDescription.Genealogy != null
                    && FieldTripSituation.GetFieldTripSituation(s) == null) { sFsySim = s; return; }
            throw new McpException("no NPC child with a school in this town");
        }

        // The hourly look of ts3fixes, now
        static void FsyPass()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t == null ? null : t.GetMethod("SchoolTripPass", kFsyAll);
                if (m != null) { m.Invoke(null, null); return; }
            }
            throw new McpException("SchoolTripPass not found (older ts3fixes package)");
        }

        static object FsyRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsySwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsyUndo(); sFsySet = true; FsySetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsySet; FsyUndo(); return r; }
            if (!sFsySet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109065) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsyBase = (int[])c.Clone(); FsyTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFsyBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsyWould[part];
            int would = c[ws] - sFsyBase[ws], fixd = c[ws + 1] - sFsyBase[ws + 1], err = c[ws + 2] - sFsyBase[ws + 2];
            bool bug;
            string detail = FsyRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsySetup(int part, Dictionary<string, object> r)
        {
            string sw = kFsySwitch[part];
            switch (sw)
            {
                case "fieldtripend":
                {
                    FsyPupil();
                    RabbitHole hole = null;
                    foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                        if (h is IFieldTrippable && h.RabbitHoleProxy != null && h.RabbitHoleProxy.LotCurrent != null && !h.RabbitHoleProxy.LotCurrent.IsWorldLot) { hole = h; break; }
                    if (hole == null) throw new McpException("no place for a field trip in this town");
                    for (int i = 0; i < 24 && SimClock.Hours24 != 10; i++) SimClock.AddOneHour();
                    List<SimDescription> pupils = new List<SimDescription>();
                    pupils.Add(sFsySim.SimDescription);
                    sFsyTrip = FieldTripSituation.Create(pupils, CASAgeGenderFlags.Child, sFsySim.School, hole);
                    if (sFsyTrip.SituationExited || FieldTripSituation.GetFieldTripSituation(sFsySim) != sFsyTrip) throw new McpException("EA's trip found no adult");
                    r["school_ends"] = sFsySim.School.FinishTime;
                    break;
                }
                case "failwarnparent":
                {
                    FsyPupil();
                    School s = sFsySim.School;
                    sFsyWarned = (bool)FsyGet(s, typeof(School), "mReceivedFailingWarning");
                    sFsyGrade = (float)FsyGet(s, typeof(Career), "mPerformance");
                    // a parent of whom only the family tree knows, as after a move to another world
                    sFsyParent = new Genealogy(FsyPick().SimDescription);
                    FsySet(sFsyParent, typeof(Genealogy), "mSim", null);
                    if (sFsyParent.SimDescription != null) throw new McpException("the parent still has a description");
                    sFsySim.SimDescription.Genealogy.Parents.Insert(0, sFsyParent);
                    FsySet(s, typeof(School), "mReceivedFailingWarning", false);
                    FsySet(s, typeof(Career), "mPerformance", -100f);
                    break;
                }
            }
        }

        static void FsyTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFsySwitch[part];
            switch (sw)
            {
                case "fieldtripend":
                {
                    int late = ((int)sFsySim.School.FinishTime + 2) % 24;
                    for (int i = 0; i < 24 && SimClock.Hours24 != late; i++) SimClock.AddOneHour();
                    FsyPass();
                    sFsyBug = FieldTripSituation.GetFieldTripSituation(sFsySim) != null;
                    sFsyWhat = "a child two hours after school: still on the field trip " + sFsyBug + ", trip over " + sFsyTrip.SituationExited;
                    break;
                }
                case "failwarnparent":
                {
                    School s = sFsySim.School;
                    SimDescription d = sFsySim.SimDescription;
                    Household home = d.Household;
                    FsyVoidFn end = (FsyVoidFn)FsyFn(typeof(FsyVoidFn), s, typeof(School), "RegularWorkDayEndAlarmHandler");
                    string error = "none";
                    FsySet(s, typeof(Occupation), "mTookDayOff", true);
                    FsySet(d, typeof(SimDescription), "mHousehold", Sim.ActiveActor.Household);  // one of the player's children for this call: the warning is for them only
                    try { end(); }
                    catch (NullReferenceException e) { error = e.GetType().Name; }
                    finally { FsySet(d, typeof(SimDescription), "mHousehold", home); }
                    bool rest = !(bool)FsyGet(s, typeof(Occupation), "mTookDayOff");
                    sFsyBug = error != "none" || !rest;
                    sFsyWhat = "a failing child with a parent in another world: script error " + error + ", the rest of the day's end was done " + rest;
                    break;
                }
            }
        }

        static string FsyRead(int part, out bool bug)
        {
            bug = sFsyBug;
            return sFsyWhat;
        }

        static void FsyUndo()
        {
            if (sFsyTrip != null && !sFsyTrip.SituationExited) sFsyTrip.Exit();
            if (sFsyParent != null)
            {
                sFsySim.SimDescription.Genealogy.Parents.Remove(sFsyParent);
                FsySet(sFsySim.School, typeof(School), "mReceivedFailingWarning", sFsyWarned);
                FsySet(sFsySim.School, typeof(Career), "mPerformance", sFsyGrade);
            }
            sFsyTrip = null; sFsyParent = null; sFsySim = null; sFsyWhat = null; sFsyBug = false;
            sFsySet = false; sFsyBase = null;
        }
    }
}
