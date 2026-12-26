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
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/11302 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Job, child and babysitters are made for the test; undo deletes them and puts EA's lists back.
    // daycaresitterclean_save: the save test (ops setup, read).
    public static partial class Handlers
    {
        static void RegisterForceDaycareCare()
        {
            Dispatcher.Register("daycaresitterreuse_force", delegate (Args a) { return FdyRun(a, 0); });
            Dispatcher.Register("daycaresitterclean_force", delegate (Args a) { return FdyRun(a, 1); });
            Dispatcher.Register("daycareweekendnull_force", delegate (Args a) { return FdyRun(a, 2); });
            Dispatcher.Register("daycarehugnull_force", delegate (Args a) { return FdyRun(a, 3); });
            Dispatcher.Register("daycaresitterclean_save", FdySave);
            Dispatcher.Register("daycarehistory_force", delegate (Args a) { return FdyRun(a, 4); });
        }

        static readonly string[] kFdySwitch = { "daycaresitterreuse", "daycaresitterclean", "daycareweekendnull", "daycarehugnull", "daycarehistory" };
        static readonly int[] kFdyWould = { 100020, 100023, 100026, 100029, 100032 };
        const BindingFlags kFdyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFdyBase;
        static bool sFdySet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FdyPick(params Sim[] not)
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

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FdyObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFdyMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFdyMade = new List<GameObject>();
        delegate void FdyVoidFn();
        static object FdyGet(object o, Type t, string f) { return t.GetField(f, kFdyAll).GetValue(o); }
        static void FdySet(object o, Type t, string f, object v) { t.GetField(f, kFdyAll).SetValue(o, v); }
        static Delegate FdyFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFdyAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FdyMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFdyAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static readonly FieldInfo sFdyList = typeof(DaycareToddlerTransportSituation).GetField("sBabysittersCreatedForDaycare", kFdyAll);
        static object sFdyListWas;
        static bool sFdyListSet;
        static Sim sFdySim;
        static SimDescription sFdyKid;
        static Daycare sFdyJob;
        static DaycareChildManager sFdyMgr;
        static ulong sFdyFirst, sFdyProblem;
        static Sim sFdyBoss;
        static object sFdyBossJob;
        static bool sFdyBossSet, sFdyBug;
        static string sFdyWhat;
        delegate Sim FdySitterFn(Sim child);
        delegate bool FdyValidFn(SimDescription child);
        delegate void FdyScoreFn(float score);
        delegate void FdyDayFn(int score);

        static PairedListDictionary<ulong, bool> FdyTable() { return (PairedListDictionary<ulong, bool>)sFdyList.GetValue(null); }

        // EA's list of babysitters is empty for the test; undo deletes those of the test and puts the old list back.
        static void FdyEmptyTable()
        {
            sFdyListWas = sFdyList.GetValue(null);
            sFdyListSet = true;
            sFdyList.SetValue(null, null);
        }

        static DaycareToddlerTransportSituation FdyRide() { return (DaycareToddlerTransportSituation)Activator.CreateInstance(typeof(DaycareToddlerDropoffSituation), true); }

        // A new babysitter, made by EA's own method, whose ride is over: home again, out of the world, free.
        static SimDescription FdySitter(Sim child)
        {
            if (FdyTable() == null) sFdyList.SetValue(null, new PairedListDictionary<ulong, bool>());
            Sim s = ((FdySitterFn)FdyFn(typeof(FdySitterFn), FdyRide(), typeof(DaycareToddlerTransportSituation), "CreateTownieBabysitterForChild"))(child);
            SimDescription d = s.SimDescription;
            s.Destroy();
            FdyTable()[d.SimDescriptionId] = false;
            return d;
        }

        static Daycare FdyNewJob(Sim owner)
        {
            Daycare c = CareerManager.GetStaticOccupation(OccupationNames.Daycare) as Daycare;
            if (c == null) throw new McpException("no day care career (Generations is not installed)");
            c = (Daycare)c.Clone();
            FdySet(c, typeof(Daycare), "mDaycareChildManagers", new Dictionary<ulong, DaycareChildManager>());
            c.OwnerDescription = owner.SimDescription;
            return c;
        }

        static object FdyNewManager(Type t, SimDescription kid)
        {
            object m = Activator.CreateInstance(t, true);
            FdySet(m, typeof(DaycareChildManager), "mChildSimDescId", kid != null ? kid.SimDescriptionId : 0ul);
            FdySet(m, typeof(DaycareChildManager), "mDaycare", sFdyJob);
            return m;
        }

        // The save test: op setup before the save, op read after the load. Everything is found again by its name.
        static object FdySave(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            Household home = Household.ActiveHousehold;
            if (a.Str("op", "read") == "setup")
            {
                Sim boss = null;
                foreach (Sim s in home.Sims) if (boss == null && s.SimDescription.YoungAdultOrAbove) boss = s;
                if (boss == null || !boss.AcquireOccupation(new AcquireOccupationParameters(OccupationNames.Daycare, false, false)) || Daycare.GetDaycareActiveCareer() == null) throw new McpException("no Sim of the household can take the day care job");
                Sim child = FdyPick();
                for (int i = 0; i < 12; i++)
                {
                    SimDescription d = FdySitter(child);
                    d.FirstName = i == 0 ? "Known" + home.AllSimDescriptions.Count : "Left";
                    d.LastName = "Savetest";
                    if (i == 0) Relationship.Get(boss.SimDescription, d, true);
                }
                r["sitters"] = FdyTable().Count;
                return r;
            }
            int left = 0, known = 0, was = -1;
            foreach (SimDescription d in Household.NpcHousehold.AllSimDescriptions)
            {
                if (d.LastName != "Savetest") continue;
                if (d.FirstName == "Left") left++;
                else { known++; was = int.Parse(d.FirstName.Substring(5)); }
            }
            Daycare job = Daycare.GetDaycareActiveCareer();
            int kids = job != null ? ((System.Collections.ICollection)FdyGet(job, typeof(Daycare), "mDaycareChildManagers")).Count : -1;
            bool ok = job != null && known == 1 && was == home.AllSimDescriptions.Count && left <= kids;
            r["line"] = "daycaresitterclean save test: household had " + was + " Sims, has " + home.AllSimDescriptions.Count + ", sitter who is known " + known + ", others left " + left + " of 11, children " + kids + "; verdict: " + (ok ? "KEPT" : "LOST");
            return r;
        }

        static object FdyRun(Args a, int part)
        {
            RequireLive();
            string sw = kFdySwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FdyUndo(); sFdySet = true; FdySetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFdySet; FdyUndo(); return r; }
            if (!sFdySet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 100034) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFdyBase = (int[])c.Clone(); FdyTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFdyBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFdyWould[part];
            int would = c[ws] - sFdyBase[ws], fixd = c[ws + 1] - sFdyBase[ws + 1], err = c[ws + 2] - sFdyBase[ws + 2];
            bool bug;
            string detail = FdyRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FdySetup(int part, Dictionary<string, object> r)
        {
            string sw = kFdySwitch[part];
            switch (sw)
            {
                case "daycaresitterreuse":
                {
                    sFdySim = FdyPick();
                    FdyEmptyTable();
                    sFdyFirst = FdySitter(sFdySim).SimDescriptionId;
                    break;
                }
                case "daycaresitterclean":
                {
                    sFdySim = FdyPick();
                    sFdyJob = FdyNewJob(sFdySim);
                    if (Daycare.GetDaycareActiveCareer() != null) throw new McpException("daycaresitterclean_force: the household runs a real day care");
                    foreach (Sim s in Household.ActiveHousehold.Sims) if (sFdyBoss == null && s.CareerManager != null) sFdyBoss = s;
                    FdyEmptyTable();
                    sFdyFirst = FdySitter(sFdySim).SimDescriptionId;
                    FdySitter(sFdySim);
                    break;
                }
                case "daycareweekendnull":
                {
                    sFdySim = FdyPick();
                    sFdyJob = FdyNewJob(sFdySim);
                    break;
                }
                case "daycarehugnull":
                {
                    sFdySim = FdyPick();
                    sFdyJob = FdyNewJob(sFdySim);
                    sFdyKid = Genetics.MakeSim(CASAgeGenderFlags.Child);
                    sFdyKid.FirstName = "Problem"; sFdyKid.LastName = "Test";
                    Household.NpcHousehold.Add(sFdyKid);
                    sFdyMgr = (DaycareChildManager)FdyNewManager(typeof(DaycareChildManagerProblemChild), sFdyKid);
                    if (sFdyMgr.GetParentSimDesc() == null) throw new McpException("daycarehugnull_force: the child has no parent");
                    sFdyProblem = DaycareChildManagerProblemChild.GetProblemChildSimDescriptionId();
                    break;
                }
                case "daycarehistory":
                {
                    sFdySim = FdyPick();
                    sFdyJob = FdyNewJob(sFdySim);
                    sFdyMgr = (DaycareChildManager)FdyNewManager(typeof(DaycareChildManager), null);
                    FdySet(sFdyMgr, typeof(DaycareChildManager), "mScoringRecordsHistory", new List<int>());
                    break;
                }
            }
        }

        static void FdyTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFdySwitch[part];
            switch (sw)
            {
                case "daycaresitterreuse":
                {
                    Sim s = ((FdySitterFn)FdyFn(typeof(FdySitterFn), FdyRide(), typeof(DaycareToddlerTransportSituation), "GetTownieBabysitterForChild"))(sFdySim);  // the next ride
                    sFdyBug = s.SimDescription.SimDescriptionId != sFdyFirst;
                    sFdyWhat = "a free babysitter is there True, the next ride gets a new one " + sFdyBug + ", babysitters on the list " + FdyTable().Count;
                    break;
                }
                case "daycaresitterclean":
                {
                    sFdyBossJob = FdyGet(sFdyBoss.CareerManager, typeof(CareerManager), "mJob");
                    sFdyBossSet = true;
                    FdySet(sFdyBoss.CareerManager, typeof(CareerManager), "mJob", sFdyJob);  // the household has a day care, for the moment of the call
                    try { DaycareToddlerTransportSituation.OnStartupDisposeBabysittersIfNecessary(); }
                    finally { FdySet(sFdyBoss.CareerManager, typeof(CareerManager), "mJob", sFdyBossJob); sFdyBossSet = false; }
                    int n = FdyTable() != null ? FdyTable().Count : 0;
                    sFdyBug = n > 0;
                    sFdyWhat = "babysitters without a ride before the load 2, children 0, babysitters after it " + n;
                    if (n > 0) foreach (ulong id in new List<ulong>(FdyTable().Keys))  // what the fix asks of each
                    {
                        SimDescription d = SimDescription.Find(id);
                        if (d == null) { sFdyWhat += "; one without a description"; continue; }
                        int knows = 0;
                        foreach (Relationship k in Relationship.Get(d)) knows++;
                        sFdyWhat += "; one: has a ride " + FdyTable()[id] + ", in the world " + (d.CreatedSim != null) + ", dead " + d.IsDead + ", made by " + (d.CreatedByService == null ? "nobody" : d.CreatedByService.GetType().Name) + ", in the service household " + (d.Household == Household.NpcHousehold)
                            + ", partner " + (d.Partner != null) + ", pregnant " + d.IsPregnant + ", role " + (d.AssignedRole != null) + ", parents " + (d.Genealogy == null ? 0 : d.Genealogy.Parents.Count) + ", children " + (d.Genealogy == null ? 0 : d.Genealogy.Children.Count) + ", relations " + knows;
                    }
                    break;
                }
                case "daycareweekendnull":
                {
                    bool answer = false, threw = false;
                    try { answer = ((FdyValidFn)FdyFn(typeof(FdyValidFn), sFdyJob, typeof(Daycare), "IsValidAfterschoolChild"))(null); }  // SimDescription.Find gives null for a child who is gone
                    catch (NullReferenceException) { threw = true; }
                    sFdyBug = threw;
                    sFdyWhat = "the weekend list has a child who is gone True, the start of the day ends with an error " + threw + ", answer " + answer;
                    break;
                }
                case "daycarehugnull":
                {
                    FdySet(sFdyMgr, typeof(DaycareChildManagerProblemChild), "mProblemChildScore", 95f);
                    FdySet(null, typeof(DaycareChildManagerProblemChild), "ProblemChildSimDescId", sFdyKid.SimDescriptionId);
                    bool threw = false;
                    try { ((FdyScoreFn)FdyFn(typeof(FdyScoreFn), sFdyMgr, typeof(DaycareChildManagerProblemChild), "AddProblemChildScore"))(10f); }
                    catch (NullReferenceException) { threw = true; }
                    sFdyBug = threw || DaycareChildManagerProblemChild.HasProblemChild();
                    sFdyWhat = "the problem child is at home and cured " + ((DaycareChildManagerProblemChild)sFdyMgr).IsSolved + ", the pay-out ends with an error " + threw + ", still marked as a problem " + DaycareChildManagerProblemChild.HasProblemChild();
                    break;
                }
                case "daycarehistory":
                {
                    FdyDayFn day = (FdyDayFn)FdyFn(typeof(FdyDayFn), sFdyMgr, typeof(DaycareChildManager), "UpdateScoreRecords");
                    for (int i = 0; i < 9; i++) day(1000);  // nine good days
                    int n = ((List<int>)FdyGet(sFdyMgr, typeof(DaycareChildManager), "mScoringRecordsHistory")).Count;
                    r["limit"] = Daycare.kNumScoringRecordsHistory;
                    sFdyBug = n > Daycare.kNumScoringRecordsHistory;
                    sFdyWhat = "days to remember " + Daycare.kNumScoringRecordsHistory + ", days remembered " + n;
                    break;
                }
            }
        }

        static string FdyRead(int part, out bool bug)
        {
            bug = sFdyBug;
            return sFdyWhat;
        }

        static void FdyUndo()
        {
            if (sFdyBossSet && sFdyBoss != null) FdySet(sFdyBoss.CareerManager, typeof(CareerManager), "mJob", sFdyBossJob);
            if (sFdyListSet)
            {
                PairedListDictionary<ulong, bool> made = FdyTable();
                List<ulong> ids = made != null ? new List<ulong>(made.Keys) : new List<ulong>();
                if (sFdyFirst != 0 && !ids.Contains(sFdyFirst)) ids.Add(sFdyFirst);
                foreach (ulong id in ids)
                {
                    SimDescription d = SimDescription.Find(id);
                    if (d == null) continue;
                    if (d.CreatedSim != null) d.CreatedSim.Destroy();
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose();
                }
                sFdyList.SetValue(null, sFdyListWas);
            }
            if (sFdyKid != null)
            {
                FdySet(null, typeof(DaycareChildManagerProblemChild), "ProblemChildSimDescId", sFdyProblem);
                if (sFdySim != null && !sFdySim.HasBeenDestroyed) sFdySim.InteractionQueue.CancelAllInteractions();
                if (sFdyKid.Household != null) sFdyKid.Household.Remove(sFdyKid);
                sFdyKid.Dispose();
            }
            sFdyListWas = null; sFdyListSet = false; sFdySim = null; sFdyKid = null; sFdyJob = null; sFdyMgr = null; sFdyFirst = 0; sFdyBoss = null; sFdyBossJob = null; sFdyBossSet = false; sFdyWhat = null; sFdyBug = false;
            sFdySet = false; sFdyBase = null;
        }
    }
}
