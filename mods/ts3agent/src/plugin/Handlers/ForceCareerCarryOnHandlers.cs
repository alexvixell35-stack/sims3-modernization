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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/9103 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are NPCs; ts3fixes takes the hired one for a Sim of the player (sAcoTest). ambcarry_play really plays: it gives
    // one order and lets the Sim work; ops start (kind child, gnome, banish, spirit, dust, report), read, undo.
    public static partial class Handlers
    {
        static void RegisterForceCareerCarryOn()
        {
            Dispatcher.Register("carrychild_force", delegate (Args a) { return FccRun(a, 0); });
            Dispatcher.Register("carrygnome_force", delegate (Args a) { return FccRun(a, 1); });
            Dispatcher.Register("carrybanish_force", delegate (Args a) { return FccRun(a, 2); });
            Dispatcher.Register("carryspirit_force", delegate (Args a) { return FccRun(a, 3); });
            Dispatcher.Register("carrysnoop_force", delegate (Args a) { return FccRun(a, 4); });
            Dispatcher.Register("carrydust_force", delegate (Args a) { return FccRun(a, 5); });
            Dispatcher.Register("carryreport_force", delegate (Args a) { return FccRun(a, 6); });
            Dispatcher.Register("ambcarry_play", FccPlay);
        }

        static readonly string[] kFccSwitch = { "carrychild", "carrygnome", "carrybanish", "carryspirit", "carrysnoop", "carrydust", "carryreport" };
        static readonly int[] kFccWould = { 78114, 78117, 78120, 78123, 78126, 78129, 78132 };
        const BindingFlags kFccAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFccBase;
        static bool sFccSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FccPick(params Sim[] not)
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
        static T FccObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFccMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFccMade = new List<GameObject>();
        delegate void FccVoidFn();
        static object FccGet(object o, Type t, string f) { return t.GetField(f, kFccAll).GetValue(o); }
        static void FccSet(object o, Type t, string f, object v) { t.GetField(f, kFccAll).SetValue(o, v); }
        static Delegate FccFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFccAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FccMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFccAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFccHired;
        static Sim FccHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFccHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FccFire()
        {
            Sim s = sFccHired;
            sFccHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FccSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FccSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FccBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FccGet(sFccHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FccSet(sFccHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FccSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FccSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        static Job sFccJob;
        static bool sFccBug, sFccPlay;
        static string sFccWhat;
        static IGameObject sFccFirst;
        static Lot sFccLot;
        static Sim sFccChild;
        static Vector3 sFccWas;
        static bool sFccStill;
        static readonly List<IGameObject> sFccAll = new List<IGameObject>();
        delegate bool FccGhostFn(Vector3 position, out SimDescription ghost);
        static Delegate FccFn(Type d, object o, Type t, string m, Type[] args) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFccAll, null, args, null)); }  // bind-ok: EA's concrete methods

        static Type FccFixes()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes is not loaded");
        }

        static void FccTest(Sim s) { FieldInfo f = FccFixes().GetField("sAcoTest", kFccAll); if (f == null) throw new McpException("an older ts3fixes without sAcoTest"); f.SetValue(null, s); }
        static string FccStats(bool reset) { return (string)FccFixes().GetMethod("AcoStats", kFccAll).Invoke(null, new object[] { sFccHired, reset }); }

        // An order with the mark of a menu click.
        static InteractionInstance FccOrder(InteractionDefinition d, IGameObject target)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, target), sFccHired, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
            InteractionInstance i = d.CreateInstanceFromParameters(ref p);
            if (!sFccHired.InteractionQueue.Add(i)) throw new McpException("the game refused the order " + d.GetType().FullName);
            return i;
        }

        static InteractionDefinition FccDef(Type outer, string nested) { return (InteractionDefinition)outer.GetNestedType(nested, kFccAll).GetField("Singleton", kFccAll | BindingFlags.DeclaredOnly).GetValue(null); }

        static T FccNew<T>(string name, ProductVersion v) where T : GameObject
        {
            T o = GlobalFunctions.CreateObjectOutOfWorld(name, v) as T;
            if (o == null) throw new McpException("no object " + name);
            sFccMade.Add(o);
            if (!GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(sFccHired.Position), false)) throw new McpException("no place for " + name);
            o.AddToWorld();
            sFccAll.Add(o);
            return o;
        }

        static Job FccFireJob(JobId id, params TaskId[] tasks)
        {
            JobCreationSpec spec = new JobCreationSpec(sFccHired.Occupation, id);
            spec.mLot = sFccLot;
            spec.mHoursAvailable = 4;
            Job j = (Job)typeof(FireFightingJob).GetConstructor(kFccAll, null, new Type[] { typeof(JobCreationSpec) }, null).Invoke(new object[] { spec });
            FccBook(j, sFccLot, tasks);
            FccSet(sFccHired.Occupation, typeof(Occupation), "mCurrentJobLocation", sFccLot);
            return j;
        }

        // A case step of EA's kind for these targets, without the rest of the case.
        static void FccCase(InteractionDefinition d, List<IGameObject> targets, int count)
        {
            Sim s = sFccHired;
            if (s.OpportunityManager == null) FccSet(s, typeof(Sim), "mOpportunityManager", Activator.CreateInstance(typeof(OpportunityManager), kFccAll, null, new object[] { s }, null));
            Opportunity from = null;
            foreach (Opportunity o in ((Dictionary<ulong, Opportunity>)FccGet(null, typeof(Sims3.Gameplay.Utilities.GenericManager<OpportunityNames, Opportunity, Opportunity>), "sDictionary")).Values) if (o.OpportunityCategory == OpportunityCategory.Career) { from = o; break; }
            if (from == null) throw new McpException("no career opportunities in the data");
            Opportunity c = from.Clone();
            c.Actor = s;
            OpportunityInteractionCompleteListener l = new OpportunityInteractionCompleteListener(EventTypeId.kInteractionSuccess, delegate { return ListenerAction.Keep; }, s, targets, d.GetType(), null);
            l.NumRequired = count;
            System.Collections.ArrayList all = new System.Collections.ArrayList();
            all.Add(l);
            FccSet(c, typeof(Opportunity), "mListenerList", all);
            ((Dictionary<ulong, Opportunity>)FccGet(s.OpportunityManager, typeof(Sims3.Gameplay.Utilities.GenericManager<OpportunityNames, Opportunity, Opportunity>), "mValues"))[(ulong)OpportunityCategory.Career] = c;
        }

        static void FccBegin(OccupationNames career, int level)
        {
            Sim s = FccHire(career, level);
            sFccLot = s.LotCurrent;
            s.GreetSimOnLot(sFccLot);
            FccTest(s);
            if (!sFccPlay) { s.Autonomy.IncrementAutonomyDisabled(); sFccStill = true; }
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder }) s.Motives.SetMax(k);
        }

        static void FccMake(int kind)
        {
            int n = sFccPlay ? 3 : 2;
            switch (kind)
            {
                case 0:
                {
                    FccBegin(OccupationNames.Firefighter, 1);
                    foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (sFccChild == null && c.SimDescription.Child && c.IsHuman && !c.IsSelectable && c.InWorld && c.Parent == null && !c.IsSleeping && c.Service == null) sFccChild = c;
                    if (sFccChild == null) throw new McpException("no child NPC in the world");
                    sFccWas = sFccChild.Position;
                    sFccChild.InteractionQueue.CancelAllInteractions();
                    sFccJob = FccFireJob(JobId.SmallFires, TaskId.TrappedSims);
                    GlobalFunctions.PlaceAtGoodLocation(sFccChild, new World.FindGoodLocationParams(sFccHired.Position), false);
                    List<Sim> trapped = new List<Sim>();
                    trapped.Add(sFccChild);
                    FirefighterEmergencySituation f = FirefighterEmergencySituation.CreateFirefighterEmergencySituation(sFccLot, trapped, null, (FireFightingJob)sFccJob);
                    if (!f.Firefighters.Contains(sFccHired)) f.Firefighters.Add(sFccHired);
                    FccSet(sFccJob, typeof(FireFightingJob), "mSituation", f);
                    break;
                }
                case 1:
                {
                    FccBegin(OccupationNames.Firefighter, 1);
                    sFccJob = FccFireJob(JobId.GnomeInvasion, TaskId.AngryGnomes, TaskId.AngryGnomes, TaskId.AngryGnomes);
                    for (int k = 0; k < n; k++) { Sims3.Gameplay.Objects.Environment.MagicGnomeBase g = FccNew<Sims3.Gameplay.Objects.Environment.MagicGnomeBase>("MagicGnome", ProductVersion.BaseGame); g.IsAngry = true; g.DestroyOnGrab = true; }
                    break;
                }
                case 2:
                {
                    FccBegin(OccupationNames.GhostHunter, 10);
                    JobCreationSpec spec = new JobCreationSpec(sFccHired.Occupation, JobId.GhostInvasion);
                    spec.mLot = sFccLot;
                    sFccJob = new GhostHunter.GhostHunterJob(spec);
                    FccBook(sFccJob, sFccLot, TaskId.EvictGhost, TaskId.EvictGhost, TaskId.EvictGhost);
                    FccSet(sFccHired.Occupation, typeof(Occupation), "mCurrentJobLocation", sFccLot);
                    for (int k = 0; k < n; k++)
                    {
                        SimDescription ghost;
                        if (!((FccGhostFn)FccFn(typeof(FccGhostFn), sFccJob, typeof(GhostHunter.GhostHunterJob), "CreateAngryGhost", new Type[] { typeof(Vector3), typeof(SimDescription).MakeByRefType() }))(sFccHired.Position, out ghost)) throw new McpException("no angry ghost");
                        sFccAll.Add(ghost.CreatedSim);
                    }
                    break;
                }
                case 3:
                {
                    FccBegin(OccupationNames.GhostHunter, 10);
                    for (int k = 0; k < n; k++)
                    {
                        ISpirit p;
                        if (!Sims3.Gameplay.Objects.SpiritMaker.MakeSpirit(sFccLot, false, out p, false)) throw new McpException("no place for a spirit");
                        sFccMade.Add((GameObject)p);
                        GlobalFunctions.PlaceAtGoodLocation(p, new World.FindGoodLocationParams(sFccHired.Position), false);
                        sFccAll.Add(p);
                    }
                    break;
                }
                case 4:
                {
                    FccBegin(OccupationNames.PrivateEye, 2);
                    foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && l != sFccLot && sFccAll.Count < 3) sFccAll.Add(l);
                    if (sFccAll.Count < 2) throw new McpException("fewer than two community lots");
                    FccCase(PrivateEyeInteractions.SnoopForClues.Singleton, sFccAll, 3);
                    break;
                }
                case 5:
                {
                    FccBegin(OccupationNames.PrivateEye, 4);
                    foreach (ICanBeDusted o in sFccLot.GetObjects<ICanBeDusted>()) if (o.InWorld && sFccAll.Count < 3) sFccAll.Add(o);
                    if (sFccAll.Count < 2) throw new McpException("fewer than two objects to dust on this lot");
                    FccCase(PrivateEyeInteractions.DustForPrints.Singleton, sFccAll, 3);
                    break;
                }
                case 6:
                {
                    FccBegin(OccupationNames.PrivateEye, 2);
                    foreach (Sims3.Gameplay.Objects.Electronics.Computer c in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Electronics.Computer>()) if (sFccAll.Count == 0 && c.InWorld && !c.InUse && c.IsComputerUsable(sFccHired, true, false, false)) sFccAll.Add(c);
                    if (sFccAll.Count == 0) throw new McpException("no free computer in the world");
                    ((PrivateEye)sFccHired.Occupation).ReportsToWrite = 2;
                    ((PrivateEye)sFccHired.Occupation).ReportProgress = 0f;
                    break;
                }
            }
        }

        static InteractionInstance FccFirst(int kind)
        {
            switch (kind)
            {
                case 0: return FccOrder((InteractionDefinition)typeof(ActiveFireFighter).Assembly.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.RespondToEmegency").GetField("Singleton", kFccAll).GetValue(null), sFccLot);  // work of the job; nobody orders the child
                case 1: return FccOrder(FccDef(typeof(Sims3.Gameplay.Objects.Environment.MagicGnomeBase), "GrabAngryGnome"), sFccAll[0]);
                case 2: return FccOrder(FccDef(typeof(GhostHunter), "BanishWithGhostGun"), sFccAll[0]);
                case 3: return FccOrder(FccDef(typeof(Sims3.Gameplay.Objects.Spawners.Spirit), "CaptureSpirit"), sFccAll[0]);
                case 4: return FccOrder(PrivateEyeInteractions.SnoopForClues.Singleton, sFccAll[0]);
                case 5: return FccOrder(PrivateEyeInteractions.DustForPrints.Singleton, sFccAll[0]);
                default:
                {
                    Type d = typeof(Sims3.Gameplay.Objects.Electronics.Computer.WriteStakeoutReport).GetNestedType("Definition", kFccAll);
                    return FccOrder((InteractionDefinition)d.GetConstructor(new Type[] { typeof(string), typeof(bool), typeof(bool) }).Invoke(new object[] { "Write Stakeout Report", false, false }), sFccAll[0]);
                }
            }
        }


        static object FccPlay(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "start")
            {
                FccUndo();
                string kind = "carry" + a.Str("kind", "gnome");
                int part = Array.IndexOf(kFccSwitch, kind);
                if (part < 0 || part == 4) throw new McpException("ambcarry_play: kind child, gnome, banish, spirit, dust or report");
                sFccSet = true; sFccPlay = true;
                FccMake(part);
                FccStats(true);
                FccFirst(part);
                r["started"] = kind;
                return r;
            }
            if (op == "undo") { r["undone"] = sFccSet; FccUndo(); return r; }
            if (op != "read" || sFccHired == null) throw new McpException("ambcarry_play: op start|read|undo (start first)");
            r["line"] = "ambcarry play (switches " + (ModOn("carryonfire") == true && ModOn("carryonghost") == true && ModOn("carryonpi") == true ? "on" : "off") + "): " + FccStats(false);
            return r;
        }

        static object FccRun(Args a, int part)
        {
            RequireLive();
            string sw = kFccSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FccUndo(); sFccSet = true; FccSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFccSet; FccUndo(); return r; }
            if (!sFccSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 78137) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFccBase = (int[])c.Clone(); FccTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFccBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFccWould[part];
            int would = c[ws] - sFccBase[ws], fixd = c[ws + 1] - sFccBase[ws + 1], err = c[ws + 2] - sFccBase[ws + 2];
            bool bug;
            string detail = FccRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FccSetup(int part, Dictionary<string, object> r)
        {
            sFccPlay = false;
            FccMake(part);
        }

        static void FccTrigger(int part, Dictionary<string, object> r)
        {
            Sim s = sFccHired;
            if (!s.InteractionQueue.IsInteractionQueueEmpty()) throw new McpException(kFccSwitch[part] + "_force: the Sim is still busy (longer waitS after setup)");
            FccFirst(part);
            if (part == 5 || part == 4) sFccFirst = sFccAll[0];
            if (part == 5 || part == 4) sFccAll.RemoveAt(0);  // done: EA takes it off the list
            if (part == 6) ((PrivateEye)s.Occupation).ReportsToWrite = 1;
            s.InteractionQueue.DeQueue(true);  // the ordered task is finished
            InteractionInstance next = s.InteractionQueue.GetHeadInteraction();
            sFccBug = next == null;
            sFccWhat = "one task was ordered and is done, one is left, the Sim stands there " + sFccBug;
            if (next != null) r["next"] = next.GetType().FullName;
            s.InteractionQueue.CancelAllInteractions();
        }

        static string FccRead(int part, out bool bug)
        {
            bug = sFccBug;
            return sFccWhat;
        }

        static void FccUndo()
        {
            if (sFccHired != null && !sFccHired.HasBeenDestroyed)
            {
                if (sFccStill) sFccHired.Autonomy.DecrementAutonomyDisabled();
                FccStats(true);
                if (sFccHired.OpportunityManager != null) ((Dictionary<ulong, Opportunity>)FccGet(sFccHired.OpportunityManager, typeof(Sims3.Gameplay.Utilities.GenericManager<OpportunityNames, Opportunity, Opportunity>), "mValues")).Remove((ulong)OpportunityCategory.Career);
            }
            FccTest(null);
            if (sFccJob is GhostHunter.GhostHunterJob) ((FccVoidFn)FccFn(typeof(FccVoidFn), sFccJob, typeof(GhostHunter.GhostHunterJob), "ShutDown"))();
            if (sFccJob is FireFightingJob)
            {
                FirefighterEmergencySituation f = (FirefighterEmergencySituation)FccGet(sFccJob, typeof(FireFightingJob), "mSituation");
                if (f != null) { FccSet(sFccJob, typeof(FireFightingJob), "mSituation", null); f.Exit(); }
            }
            if (sFccChild != null && !sFccChild.HasBeenDestroyed) sFccChild.SetPosition(sFccWas);
            FccFire();
            foreach (GameObject g in sFccMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFccMade.Clear(); sFccAll.Clear();
            sFccJob = null; sFccChild = null; sFccLot = null; sFccFirst = null; sFccWhat = null; sFccBug = false; sFccPlay = false; sFccStill = false;
            sFccSet = false; sFccBase = null;
        }
    }
}
