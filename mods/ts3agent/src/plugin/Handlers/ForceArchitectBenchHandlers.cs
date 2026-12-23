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
using System.Collections;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;

namespace Ts3Agent
{
    // Forced repros for docs/8803 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceArchitectBench()
        {
            Dispatcher.Register("renonoclient_force", delegate (Args a) { return FabRun(a, 0); });
            Dispatcher.Register("renojobs_force", delegate (Args a) { return FabRun(a, 1); });
            Dispatcher.Register("renoreserve_force", delegate (Args a) { return FabRun(a, 2); });
            Dispatcher.Register("benchmodel_force", delegate (Args a) { return FabRun(a, 3); });
            Dispatcher.Register("widgetwish_force", delegate (Args a) { return FabRun(a, 4); });
            Dispatcher.Register("timeexit_force", delegate (Args a) { return FabRun(a, 5); });
        }

        static readonly string[] kFabSwitch = { "renonoclient", "renojobs", "renoreserve", "benchmodel", "widgetwish", "timeexit" };
        static readonly int[] kFabWould = { 75090, 75093, 75096, 75099, 75102, 75105 };
        const BindingFlags kFabAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFabBase;
        static bool sFabSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FabPick(params Sim[] not)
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
        static T FabObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n, ProductVersion.EP2) as GameObject;  // without the pack the name is not found
                T t = g as T;
                if (t != null) { sFabMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFabMade = new List<GameObject>();
        delegate void FabVoidFn();
        static object FabGet(object o, Type t, string f) { return t.GetField(f, kFabAll).GetValue(o); }
        static void FabSet(object o, Type t, string f, object v) { t.GetField(f, kFabAll).SetValue(o, v); }
        static Delegate FabFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFabAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FabMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFabAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFabHired;
        static Sim FabHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFabHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FabFire()
        {
            Sim s = sFabHired;
            sFabHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FabSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FabSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FabBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FabGet(sFabHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FabSet(sFabHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FabSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FabSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        delegate ListenerAction FabEventFn(Sims3.Gameplay.EventSystem.Event e);
        delegate FeedbackResult FabWishFn(Sims3.Gameplay.EventSystem.Event e, ActiveDreamNode node);
        static readonly Sim[] sFabSims = new Sim[1];
        static InventionWorkbench sFabBench;
        static bool sFabBug;
        static string sFabWhat;
        static Sim FabHomed()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.LotHome != null && s.LotHome.IsResidentialLot && s.Household != null) return s;
            throw new McpException("no NPC with a home");
        }

        static object FabRun(Args a, int part)
        {
            RequireLive();
            string sw = kFabSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FabUndo(); sFabSet = true; FabSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFabSet; FabUndo(); return r; }
            if (!sFabSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 75107) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFabBase = (int[])c.Clone(); FabTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFabBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFabWould[part];
            int would = c[ws] - sFabBase[ws], fixd = c[ws + 1] - sFabBase[ws + 1], err = c[ws + 2] - sFabBase[ws + 2];
            bool bug;
            string detail = FabRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FabSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFabSwitch[part];
            switch (sw)
            {
                case "renoreserve":
                {
                    Sim s = FabHire(OccupationNames.InteriorDesigner, 1);
                    break;
                }
                case "benchmodel":
                {
                    sFabBench = FabObj<InventionWorkbench>("workbenchInvention");
                    break;
                }
                case "widgetwish":
                {
                    sFabSims[0] = FabPick();
                    break;
                }
            }
        }

        static void FabTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFabSwitch[part];
            switch (sw)
            {
                case "renonoclient":
                {
                    Type spec = typeof(InteriorDesigner).GetNestedType("RenovationCreationSpec", kFabAll), ears = typeof(InteriorDesigner).GetNestedType("InteriorDesignerEventListener", kFabAll);
                    IList list = (IList)FabGet(null, typeof(InteriorDesigner), "sPendingJobData");
                    object bad = spec.GetConstructor(kFabAll, null, new Type[] { typeof(JobId), typeof(ulong) }, null).Invoke(new object[] { JobId.AgeUpRedesign, FabHomed().LotHome.LotId });  // the birthday of a child without parents
                    list.Insert(0, bad);
                    try { ((FabVoidFn)Delegate.CreateDelegate(typeof(FabVoidFn), ears.GetMethod("PrunePendingJobData", kFabAll)))(); }  // bind-ok: EA's static method; the first step of every new job
                    catch (NullReferenceException) { sFabBug = true; }
                    finally { if (list.Contains(bad)) list.Remove(bad); }
                    sFabWhat = "the choice of new jobs ended with a script error " + sFabBug;
                    break;
                }
                case "renojobs":
                {
                    Type ears = typeof(InteriorDesigner).GetNestedType("InteriorDesignerEventListener", kFabAll);
                    IList list = (IList)FabGet(null, typeof(InteriorDesigner), "sPendingJobData");
                    object[] was = new object[list.Count];
                    list.CopyTo(was, 0);
                    list.Clear();
                    Sim s = FabHomed();
                    try
                    {
                        object ear = Activator.CreateInstance(ears, true);
                        ((FabEventFn)FabFn(typeof(FabEventFn), ear, ears, "ProcessEvent"))(new Sims3.Gameplay.EventSystem.Event(Sims3.Gameplay.EventSystem.EventTypeId.kMovedInTogether, s));
                        bool room = false;
                        foreach (object o in list) room |= ((JobCreationSpec)o).mJobId == JobId.NewRoommateAddition;
                        sFabBug = list.Count > 0 && !room;
                        sFabWhat = "jobs noted after a Sim moved in " + (list.Count > 0) + ", a new room among them " + room;
                    }
                    finally { list.Clear(); foreach (object o in was) list.Add(o); }
                    break;
                }
                case "renoreserve":
                {
                    Sim s = sFabHired;
                    Type spec = typeof(InteriorDesigner).GetNestedType("RenovationCreationSpec", kFabAll), rt = typeof(InteriorDesigner.Renovation);
                    object data = spec.GetConstructor(kFabAll, null, new Type[] { typeof(InteriorDesigner), typeof(JobId), typeof(ulong) }, null).Invoke(new object[] { s.Occupation, JobId.KitchenRedesign, FabHomed().LotHome.LotId });
                    InteriorDesigner.Renovation job = (InteriorDesigner.Renovation)rt.GetConstructor(kFabAll, null, new Type[] { spec }, null).Invoke(new object[] { data });
                    Inventory inv = s.Household.SharedFamilyInventory.Inventory;
                    GameObject item = GlobalFunctions.CreateObjectOutOfWorld("scrapPile", ProductVersion.EP2) as GameObject;
                    sFabMade.Add(item);
                    if (!inv.TryToAdd(item)) throw new McpException("renoreserve_force: the family inventory refused the item");
                    inv.SetInUse(item);  // too expensive for what is left of the budget
                    ((List<GameObject>)FabGet(job, rt, "mReservedItems")).Add(item);
                    FabSet(job, rt, "mOldFamilyFundsMakeChangeCallback", World.FamilyFundsMakeChangeCallback);  // the end puts these back
                    FabSet(job, rt, "mOldFamilyFundsQueryAvailableCallback", World.FamilyFundsQueryAvailableCallback);
                    ((FabVoidFn)FabFn(typeof(FabVoidFn), job, rt, "OnExitBuildBuy"))();
                    sFabBug = !inv.FindAll<GameObject>(true).Contains(item);
                    sFabWhat = "after the renovation the item of the family inventory is still locked " + sFabBug;
                    inv.SetNotInUse(item);
                    break;
                }
                case "benchmodel":
                {
                    Type t = typeof(InventionWorkbench);
                    string key = null;
                    foreach (string k in InventingSkill.kInventionDataMap.Keys) { key = k; break; }
                    FabSet(sFabBench, t, "mInventionKey", key);
                    FabSet(sFabBench, t, "mInventionProgress", 0.5f);
                    FabSet(sFabBench, t, "mDummyModel", null);  // the bench came out of a moving van
                    try { sFabBench.ForceFinishInventionByGnome(); }
                    catch (NullReferenceException) { sFabBug = true; }
                    sFabWhat = "going on with the invention ended with a script error " + sFabBug;
                    break;
                }
                case "widgetwish":
                {
                    InventionData d = null;
                    foreach (InventionData k in InventingSkill.kInventionDataMap.Values) if (k.InventType == InventionType.Widget) { d = k; break; }
                    if (d == null) throw new McpException("widgetwish_force: no widget in the data");
                    Widget w = GlobalFunctions.CreateObject(d.MedatorName, d.ProdVersion, Vector3.OutOfWorld, 0, Vector3.UnitZ, null, new WidgetInitParameters(Widget.Awesomeness.Masterful, sFabSims[0].SimDescription, d.InventType, d.MedatorName)) as Widget;
                    if (w == null) throw new McpException("widgetwish_force: no widget");
                    sFabMade.Add(w);
                    CreatedInventionEvent e = new CreatedInventionEvent(Sims3.Gameplay.EventSystem.EventTypeId.kCreatedInvention, sFabSims[0], w, InventionType.Widget, false);  // as the workbench sends it
                    FeedbackResult got = ((FabWishFn)Delegate.CreateDelegate(typeof(FabWishFn), typeof(Sims3.Gameplay.Objects.DreamsAndPromises.DreamsAndPromisesDelegateFunctions).GetMethod("BuildImprovedWidgetFeedbackFunction", kFabAll)))(e, null);  // bind-ok: EA's static method
                    sFabBug = !got.Result;
                    sFabWhat = "a masterful widget fulfils the wish for an improved one " + got.Result;
                    break;
                }
                case "timeexit":
                {
                    throw new McpException("no forced repro");
                    break;
                }
            }
        }

        static string FabRead(int part, out bool bug)
        {
            bug = sFabBug;
            return sFabWhat;
        }

        static void FabUndo()
        {
            if (sFabBench != null && !sFabBench.HasBeenDestroyed) ((FabVoidFn)FabFn(typeof(FabVoidFn), sFabBench, typeof(InventionWorkbench), "ScrapCurrentInvention"))();
            FabFire();
            foreach (GameObject g in sFabMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFabMade.Clear();
            sFabSims[0] = null; sFabBench = null; sFabWhat = null; sFabBug = false;
            sFabSet = false; sFabBase = null;
        }
    }
}
