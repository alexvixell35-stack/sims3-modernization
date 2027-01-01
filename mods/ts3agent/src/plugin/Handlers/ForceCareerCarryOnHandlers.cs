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
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/9103 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are NPCs; ts3fixes takes the hired one for a Sim of the player (sAcoTest). ambcarry_play really plays: it gives
    // one order and lets the Sim work; ops start (kind child, gnome, banish, spirit, dust, report), read, undo.
    // carryreport has more: called (after op setup) kind reaction, click, route: the running report ends for that reason.
    public static partial class Handlers
    {
        static void RegisterForceCareerCarryOn()
        {
            Dispatcher.Register("carrychild_force", delegate (Args a) { return FccwRun(a, 0); });
            Dispatcher.Register("carrygnome_force", delegate (Args a) { return FccwRun(a, 1); });
            Dispatcher.Register("carrybanish_force", delegate (Args a) { return FccwRun(a, 2); });
            Dispatcher.Register("carryspirit_force", delegate (Args a) { return FccwRun(a, 3); });
            Dispatcher.Register("carrysnoop_force", delegate (Args a) { return FccwRun(a, 4); });
            Dispatcher.Register("carrydust_force", delegate (Args a) { return FccwRun(a, 5); });
            Dispatcher.Register("carryreport_force", delegate (Args a) { return FccwRun(a, 6); });
            Dispatcher.Register("ambcarry_play", FccwPlay);
        }

        static readonly string[] kFccwSwitch = { "carrychild", "carrygnome", "carrybanish", "carryspirit", "carrysnoop", "carrydust", "carryreport" };
        static readonly int[] kFccwWould = { 78114, 78117, 78120, 78123, 78126, 78129, 78132 };
        const BindingFlags kFccwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFccwBase;
        static bool sFccwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FccwPick(params Sim[] not)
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
        static T FccwObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFccwMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFccwMade = new List<GameObject>();
        delegate void FccwVoidFn();
        static object FccwGet(object o, Type t, string f) { return t.GetField(f, kFccwAll).GetValue(o); }
        static void FccwSet(object o, Type t, string f, object v) { t.GetField(f, kFccwAll).SetValue(o, v); }
        static Delegate FccwFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFccwAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FccwMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFccwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFccwHired;
        static Sim FccwHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null
                    && c.Autonomy != null && c.Motives != null && c.BuffManager != null && FccwFits(c))
                { s = c; break; }
            if (s == null) throw new McpException("setup: no idle NPC without a job on a lot whom the fix would let go on (no urgent need, awake)");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFccwHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FccwFire()
        {
            Sim s = sFccwHired;
            sFccwHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FccwSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FccwSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FccwBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FccwGet(sFccwHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FccwSet(sFccwHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FccwSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FccwSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        static Job sFccwJob;
        static bool sFccwBug, sFccwPlay;
        static string sFccwWhat;
        static IGameObject sFccwFirst;
        static Lot sFccwLot;
        static Sim sFccwChild;
        static Vector3 sFccwWas, sFccwSpot;
        static bool sFccwStill, sFccwChildStill;
        static readonly List<IGameObject> sFccwAll = new List<IGameObject>();
        delegate bool FccwGhostFn(Vector3 position, out SimDescription ghost);
        static Delegate FccwFn(Type d, object o, Type t, string m, Type[] args) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFccwAll, null, args, null)); }  // bind-ok: EA's concrete methods

        static Type FccwFixes()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes is not loaded");
        }

        static void FccwTest(Sim s) { FieldInfo f = FccwFixes().GetField("sAcoTest", kFccwAll); if (f == null) throw new McpException("an older ts3fixes without sAcoTest"); f.SetValue(null, s); }
        static string FccwStats(bool reset) { return (string)FccwFixes().GetMethod("AcoStats", kFccwAll).Invoke(null, new object[] { sFccwHired, reset }); }

        // An order with the mark of a menu click.
        static InteractionInstance FccwOrder(InteractionDefinition d, IGameObject target)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, target), sFccwHired, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
            InteractionInstance i = d.CreateInstanceFromParameters(ref p);
            string gone = FccwAgain(d, target);
            if (!sFccwHired.InteractionQueue.Add(i)) throw new McpException("the game refused the order " + d.GetType().FullName + FrspWhy(i, sFccwHired) + gone);
            return i;
        }

        static InteractionDefinition FccwDef(Type outer, string nested) { return (InteractionDefinition)outer.GetNestedType(nested, kFccwAll).GetField("Singleton", kFccwAll | BindingFlags.DeclaredOnly).GetValue(null); }

        // The tool EA's test asks for in the pocket; an NPC who is given the career has none.
        static void FccwTool<T>(ulong instance) where T : class
        {
            if (sFccwHired.Inventory.ContainsType(typeof(T), 1)) return;
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(instance, 0x319E4F1D, 0x18000000)) as GameObject;
            if (!(o is T)) throw new McpException("setup: the game made no " + typeof(T).Name);
            sFccwMade.Add(o);
            // TryToAdd destroys what is put in the pocket of a Sim nobody plays, and still answers true
            if (!sFccwHired.Inventory.TryToAddTemporary(o) || !sFccwHired.Inventory.ContainsType(typeof(T), 1)) throw new McpException("setup: the " + typeof(T).Name + " is not in the pocket");
        }

        // EA's test of a case step wants the tool in the pocket and the step in the Sim's cases. What got lost since the setup is given again, and
        // the answer names it.
        static string FccwAgain(InteractionDefinition d, IGameObject target)
        {
            bool snoop = d is PrivateEyeInteractions.SnoopForClues.Definition, dust = d is PrivateEyeInteractions.DustForPrints.Definition;
            if (!snoop && !dust) return "";
            string s = "";
            if (!(snoop ? sFccwHired.Inventory.ContainsType(typeof(IMagnifyingGlass), 1) : sFccwHired.Inventory.ContainsType(typeof(IDustingKit), 1)))
            {
                s += "; the tool was gone from the pocket";
                if (snoop) FccwTool<IMagnifyingGlass>(0x989CB1); else FccwTool<IDustingKit>(0x989CF0);
            }
            if (sFccwHired.OpportunityManager == null || !sFccwHired.OpportunityManager.TestStillValid(sFccwHired, target, d))
            {
                s += "; the case was " + (sFccwHired.OpportunityManager == null ? "gone with its manager" : "not valid");
                FccwCase(d, sFccwAll, 3);
                if (!sFccwHired.OpportunityManager.TestStillValid(sFccwHired, target, d)) s += ", and is not after a new one";
            }
            return s;
        }

        // What keeps the second gnome or ghost from being taken: printed when the case does not show.
        static string FccwLeft(int part)
        {
            string s = "";
            foreach (IGameObject o in sFccwAll)
            {
                Sims3.Gameplay.Objects.Environment.MagicGnomeBase g = o as Sims3.Gameplay.Objects.Environment.MagicGnomeBase;
                Sim ghost = o as Sim;
                s += "[" + (o.LotCurrent == sFccwHired.LotCurrent ? "same lot" : "OTHER LOT") + (o.InUse ? ", in use" : "") + (g != null && !g.IsAngry ? ", NOT ANGRY" : "")
                    + (ghost != null && ghost.InteractionQueue.Count > 0 ? ", " + ghost.InteractionQueue.Count + " orders" : "") + "]";
            }
            return ", targets " + s;
        }

        static T FccwNew<T>(string name, ProductVersion v) where T : GameObject
        {
            T o = GlobalFunctions.CreateObjectOutOfWorld(name, v) as T;
            if (o == null) throw new McpException("no object " + name);
            sFccwMade.Add(o);
            if (!GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(sFccwHired.Position), false)) throw new McpException("no place for " + name);
            o.AddToWorld();
            sFccwAll.Add(o);
            return o;
        }

        // Dressers of the test's own beside the Sim, until there are this many objects to dust. The game's list of products names them.
        static void FccwDusty(int want)
        {
            foreach (object x in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                if (sFccwAll.Count >= want) return;
                BuildBuyProduct p = x as BuildBuyProduct;
                if (p == null || (p.ObjectInstanceName ?? "").IndexOf("dresser", StringComparison.OrdinalIgnoreCase) < 0) continue;
                while (sFccwAll.Count < want)
                {
                    GameObject o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                    if (o == null) break;
                    sFccwMade.Add(o);
                    if (!(o is ICanBeDusted) || !GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(sFccwHired.Position), false)) break;
                    o.AddToWorld();
                    sFccwAll.Add(o);
                }
            }
        }

        static Job FccwFireJob(JobId id, params TaskId[] tasks)
        {
            JobCreationSpec spec = new JobCreationSpec(sFccwHired.Occupation, id);
            spec.mLot = sFccwLot;
            spec.mHoursAvailable = 4;
            Job j = (Job)typeof(FireFightingJob).GetConstructor(kFccwAll, null, new Type[] { typeof(JobCreationSpec) }, null).Invoke(new object[] { spec });
            FccwBook(j, sFccwLot, tasks);
            FccwSet(sFccwHired.Occupation, typeof(Occupation), "mCurrentJobLocation", sFccwLot);
            return j;
        }

        // A case step of EA's kind for these targets, without the rest of the case.
        static void FccwCase(InteractionDefinition d, List<IGameObject> targets, int count)
        {
            Sim s = sFccwHired;
            if (s.OpportunityManager == null) FccwSet(s, typeof(Sim), "mOpportunityManager", Activator.CreateInstance(typeof(OpportunityManager), kFccwAll, null, new object[] { s }, null));
            Opportunity from = null;
            foreach (Opportunity o in ((Dictionary<ulong, Opportunity>)FccwGet(null, typeof(Sims3.Gameplay.Utilities.GenericManager<OpportunityNames, Opportunity, Opportunity>), "sDictionary")).Values) if (o.OpportunityCategory == OpportunityCategory.Career) { from = o; break; }
            if (from == null) throw new McpException("no career opportunities in the data");
            Opportunity c = from.Clone();
            c.Actor = s;
            OpportunityInteractionCompleteListener l = new OpportunityInteractionCompleteListener(EventTypeId.kInteractionSuccess, delegate { return ListenerAction.Keep; }, s, targets, d.GetType(), null);
            l.NumRequired = count;
            System.Collections.ArrayList all = new System.Collections.ArrayList();
            all.Add(l);
            FccwSet(c, typeof(Opportunity), "mListenerList", all);
            ((Dictionary<ulong, Opportunity>)FccwGet(s.OpportunityManager, typeof(Sims3.Gameplay.Utilities.GenericManager<OpportunityNames, Opportunity, Opportunity>), "mValues"))[(ulong)OpportunityCategory.Career] = c;
        }

        // Free will that is only switched off is not enough: EA's search then finds nothing and sends a townsperson home. A Sim who counts as
        // waiting for the search is left alone by it.
        static void FccwStay(Sim s, bool on)
        {
            if (on)
            {
                s.Autonomy.IncrementAutonomyDisabled();
                Sims3.Gameplay.Autonomy.AutonomyManager.RemoveActor(s);
            }
            else s.Autonomy.DecrementAutonomyDisabled();
            s.Autonomy.InAutonomyManagerQueue = on;
        }

        static void FccwBegin(OccupationNames career, int level)
        {
            Sim s = FccwHire(career, level);
            if (s.HasBeenDestroyed || s.Autonomy == null || s.LotCurrent == null) throw new McpException("setup: the hired Sim " + (s.HasBeenDestroyed ? "was removed from the world" : s.Autonomy == null ? "has no autonomy" : "is on no lot") + " by the hiring");
            sFccwLot = s.LotCurrent;
            sFccwSpot = s.Position;
            s.GreetSimOnLot(sFccwLot);
            FccwTest(s);
            if (!sFccwPlay) { FccwStay(s, true); sFccwStill = true; }
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder }) s.Motives.SetMax(k);
        }

        static void FccwMake(int kind)
        {
            int n = sFccwPlay ? 3 : 2;
            switch (kind)
            {
                case 0:
                {
                    FccwBegin(OccupationNames.Firefighter, 1);
                    foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (sFccwChild == null && c.SimDescription.Child && c.IsHuman && !c.IsSelectable && c.InWorld && c.Parent == null && !c.IsSleeping && c.Service == null) sFccwChild = c;
                    if (sFccwChild == null) throw new McpException("no child NPC in the world");
                    sFccwWas = sFccwChild.Position;
                    if (!sFccwPlay) { FccwStay(sFccwChild, true); sFccwChildStill = true; }
                    sFccwChild.InteractionQueue.CancelAllInteractions();
                    sFccwJob = FccwFireJob(JobId.SmallFires, TaskId.TrappedSims);
                    GlobalFunctions.PlaceAtGoodLocation(sFccwChild, new World.FindGoodLocationParams(sFccwHired.Position), false);
                    List<Sim> trapped = new List<Sim>();
                    trapped.Add(sFccwChild);
                    FirefighterEmergencySituation f = FirefighterEmergencySituation.CreateFirefighterEmergencySituation(sFccwLot, trapped, null, (FireFightingJob)sFccwJob);
                    if (!f.Firefighters.Contains(sFccwHired)) f.Firefighters.Add(sFccwHired);
                    FccwSet(sFccwJob, typeof(FireFightingJob), "mSituation", f);
                    break;
                }
                case 1:
                {
                    FccwBegin(OccupationNames.Firefighter, 1);
                    sFccwJob = FccwFireJob(JobId.GnomeInvasion, TaskId.AngryGnomes, TaskId.AngryGnomes, TaskId.AngryGnomes);
                    for (int k = 0; k < n; k++) { Sims3.Gameplay.Objects.Environment.MagicGnomeBase g = FccwNew<Sims3.Gameplay.Objects.Environment.MagicGnomeBase>("MagicGnome", ProductVersion.BaseGame); g.IsAngry = true; g.DestroyOnGrab = true; }
                    break;
                }
                case 2:
                {
                    FccwBegin(OccupationNames.GhostHunter, 10);
                    JobCreationSpec spec = new JobCreationSpec(sFccwHired.Occupation, JobId.GhostInvasion);
                    spec.mLot = sFccwLot;
                    sFccwJob = new GhostHunter.GhostHunterJob(spec);
                    FccwBook(sFccwJob, sFccwLot, TaskId.EvictGhost, TaskId.EvictGhost, TaskId.EvictGhost);
                    FccwSet(sFccwHired.Occupation, typeof(Occupation), "mCurrentJobLocation", sFccwLot);
                    for (int k = 0; k < n; k++)
                    {
                        SimDescription ghost;
                        if (!((FccwGhostFn)FccwFn(typeof(FccwGhostFn), sFccwJob, typeof(GhostHunter.GhostHunterJob), "CreateAngryGhost", new Type[] { typeof(Vector3), typeof(SimDescription).MakeByRefType() }))(sFccwHired.Position, out ghost)) throw new McpException("no angry ghost");
                        sFccwAll.Add(ghost.CreatedSim);
                    }
                    break;
                }
                case 3:
                {
                    FccwBegin(OccupationNames.GhostHunter, 10);
                    for (int k = 0; k < n; k++)
                    {
                        ISpirit p;
                        if (!Sims3.Gameplay.Objects.SpiritMaker.MakeSpirit(sFccwLot, false, out p, false)) throw new McpException("no place for a spirit");
                        sFccwMade.Add((GameObject)p);
                        GlobalFunctions.PlaceAtGoodLocation(p, new World.FindGoodLocationParams(sFccwHired.Position), false);
                        sFccwAll.Add(p);
                    }
                    break;
                }
                case 4:
                {
                    FccwBegin(OccupationNames.PrivateEye, 2);
                    foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && l != sFccwLot && sFccwAll.Count < 3) sFccwAll.Add(l);
                    if (sFccwAll.Count < 2) throw new McpException("fewer than two community lots");
                    FccwTool<IMagnifyingGlass>(0x989CB1);
                    FccwCase(PrivateEyeInteractions.SnoopForClues.Singleton, sFccwAll, 3);
                    break;
                }
                case 5:
                {
                    FccwBegin(OccupationNames.PrivateEye, 4);
                    foreach (ICanBeDusted o in sFccwLot.GetObjects<ICanBeDusted>()) if (o.InWorld && sFccwAll.Count < 3) sFccwAll.Add(o);
                    FccwDusty(3);
                    if (sFccwAll.Count < 2) throw new McpException("setup: fewer than two objects to dust on this lot, and no dresser could be made (objects tried " + sFccwMade.Count + ")");
                    FccwTool<IDustingKit>(0x989CF0);
                    FccwCase(PrivateEyeInteractions.DustForPrints.Singleton, sFccwAll, 3);
                    break;
                }
                case 6:
                {
                    FccwBegin(OccupationNames.PrivateEye, 2);
                    Sims3.Gameplay.Objects.Electronics.Computer quiet = null;  // where the fewest people are: they like to sit down at it
                    foreach (Sims3.Gameplay.Objects.Electronics.Computer c in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Electronics.Computer>()) if (c.InWorld && !c.InUse && c.LotCurrent != null && (quiet == null || FccwBusy(c.LotCurrent) < FccwBusy(quiet.LotCurrent)) && c.IsComputerUsable(sFccwHired, true, false, false)) quiet = c;
                    if (quiet != null) sFccwAll.Add(quiet);
                    if (sFccwAll.Count == 0) throw new McpException("no free computer in the world");
                    // EA's tuning takes the order only at a community lot or as a greeted guest, and the fix goes on only on the same lot
                    FrspStand(sFccwHired, sFccwAll[0].Position);
                    sFccwLot = sFccwHired.LotCurrent;
                    ((PrivateEye)sFccwHired.Occupation).ReportsToWrite = 2;
                    ((PrivateEye)sFccwHired.Occupation).ReportProgress = 0f;
                    break;
                }
            }
        }

        static int FccwBusy(Lot l) { int n = l.IsCommunityLot ? 0 : 1000; foreach (Sim o in l.GetSims()) n++; return n; }  // a home last: a stranger may not use its computer

        // Somebody else at the computer is sent off; he needs a moment, and the harness asks again.
        static void FccwFree(Sim s)
        {
            GameObject c = (GameObject)sFccwAll[0];
            if (!c.InUse) return;
            foreach (Sim o in new List<Sim>(c.ActorsUsingMe)) if (o != null && o != s) o.InteractionQueue.CancelAllInteractions();
            throw new McpException("setup: the computer is still busy (longer waitS after setup)");
        }

        static InteractionInstance FccwFirst(int kind)
        {
            switch (kind)
            {
                case 0: return FccwOrder((InteractionDefinition)typeof(ActiveFireFighter).Assembly.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.RespondToEmegency").GetField("Singleton", kFccwAll).GetValue(null), sFccwLot);  // work of the job; nobody orders the child
                case 1: return FccwOrder(FccwDef(typeof(Sims3.Gameplay.Objects.Environment.MagicGnomeBase), "GrabAngryGnome"), sFccwAll[0]);
                case 2: return FccwOrder(FccwDef(typeof(GhostHunter), "BanishWithGhostGun"), sFccwAll[0]);
                case 3: return FccwOrder(FccwDef(typeof(Sims3.Gameplay.Objects.Spawners.Spirit), "CaptureSpirit"), sFccwAll[0]);
                case 4: return FccwOrder(PrivateEyeInteractions.SnoopForClues.Singleton, sFccwAll[0]);
                case 5: return FccwOrder(PrivateEyeInteractions.DustForPrints.Singleton, sFccwAll[0]);
                default:
                {
                    Type d = typeof(Sims3.Gameplay.Objects.Electronics.Computer.WriteStakeoutReport).GetNestedType("Definition", kFccwAll);
                    return FccwOrder((InteractionDefinition)d.GetConstructor(new Type[] { typeof(string), typeof(bool), typeof(bool) }).Invoke(new object[] { "Write Stakeout Report", false, false }), sFccwAll[0]);
                }
            }
        }


        static object FccwPlay(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "start")
            {
                FccwUndo();
                string kind = "carry" + a.Str("kind", "gnome");
                int part = Array.IndexOf(kFccwSwitch, kind);
                if (part < 0 || part == 4) throw new McpException("ambcarry_play: kind child, gnome, banish, spirit, dust or report");
                sFccwSet = true; sFccwPlay = true;
                FccwMake(part);
                FccwStats(true);
                FccwFirst(part);
                r["started"] = kind;
                return r;
            }
            if (op == "undo") { r["undone"] = sFccwSet; FccwUndo(); return r; }
            if (op != "read" || sFccwHired == null) throw new McpException("ambcarry_play: op start|read|undo (start first)");
            r["line"] = "ambcarry play (switches " + (ModOn("carryonfire") == true && ModOn("carryonghost") == true && ModOn("carryonpi") == true ? "on" : "off") + "): " + FccwStats(false);
            return r;
        }

        static object FccwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFccwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FccwUndo(); sFccwSet = true; FccwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFccwSet; FccwUndo(); return r; }
            if (part == 6 && op == "called" && sFccwSet) return FccwCalled(a.Str("kind", "reaction"));
            if (!sFccwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 78137) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFccwBase = (int[])c.Clone(); FccwTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFccwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFccwWould[part];
            int would = c[ws] - sFccwBase[ws], fixd = c[ws + 1] - sFccwBase[ws + 1], err = c[ws + 2] - sFccwBase[ws + 2] + c[78107] - sFccwBase[78107];  // 78107: an exception in the fix's queue hooks
            bool bug;
            string detail = FccwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FccwSetup(int part, Dictionary<string, object> r)
        {
            sFccwPlay = false;
            FccwMake(part);
        }

        // The fix leaves a Sim alone who has an urgent need, sleeps or may not act on his own. The needs are filled again, and a Sim who is still
        // unfit ends the test here: he would stand there with and without the fix.
        static bool FccwFits(Sim s)
        {
            FccwFill(s);
            MethodInfo fit = FccwFixes().GetMethod("AcoFit", kFccwAll);
            return fit == null || (bool)fit.Invoke(null, new object[] { s });
        }

        // Every need of the fix's own list (also those of an occult or a robot), and the moodlets it reads as an urgent need.
        static void FccwFill(Sim s)
        {
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Fun }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            FieldInfo kinds = FccwFixes().GetField("sUrnKinds", kFccwAll), moods = FccwFixes().GetField("sUrnMoodlets", kFccwAll);
            CommodityKind[] all = kinds == null ? null : kinds.GetValue(null) as CommodityKind[];
            if (all != null) foreach (CommodityKind k in all) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            BuffNames[] bad = moods == null ? null : moods.GetValue(null) as BuffNames[];
            if (bad != null) foreach (BuffNames b in bad) if (s.BuffManager.HasElement(b)) s.BuffManager.RemoveElement(b);
        }

        static void FccwFitNow(Sim s)
        {
            FccwFill(s);
            MethodInfo fit = FccwFixes().GetMethod("AcoFit", kFccwAll), need = FccwFixes().GetMethod("UrgentNeed", kFccwAll);
            if (fit == null || need == null) throw new McpException("setup: an older ts3fixes without AcoFit or UrgentNeed");
            if (!(bool)fit.Invoke(null, new object[] { s })) throw new McpException("setup: the Sim is not fit to go on by himself (urgent need " + need.Invoke(null, new object[] { s }) + ", asleep " + s.IsSleeping + ")");
        }

        static void FccwTrigger(int part, Dictionary<string, object> r)
        {
            Sim s = sFccwHired;
            if (!s.InteractionQueue.IsInteractionQueueEmpty()) throw new McpException(kFccwSwitch[part] + "_force: the Sim is still busy (longer waitS after setup)");
            // he may have walked off to another lot since the setup; EA takes the order, and the fix goes on, only on the lot of the target
            if ((part == 1 || part == 3 || part == 5 || part == 6) && s.LotCurrent != sFccwAll[0].LotCurrent) FrspStand(s, sFccwAll[0].Position);
            if (part == 0)
            {
                if (sFccwChild == null || sFccwChild.HasBeenDestroyed) throw new McpException("setup: the child was removed from the world since the setup");
                if (s.LotCurrent != sFccwLot) FrspStand(s, sFccwSpot);
                sFccwChild.InteractionQueue.CancelAllInteractions();
                if (sFccwChild.LotCurrent != sFccwLot) FrspStand(sFccwChild, sFccwSpot);
                if (s.LotCurrent != sFccwLot || sFccwChild.LotCurrent != sFccwLot) throw new McpException("setup: the firefighter or the child is not on the lot of the job");
            }
            // the fix rightly leaves a computer alone that somebody else sits at; the harness asks again
            if (part == 6) FccwFree(s);
            // an angry ghost insults or slaps the hunter first and the fix waits for that; here none may be at it
            if (part == 2)
            {
                if (s.LotCurrent != sFccwLot) FrspStand(s, sFccwSpot);  // the job is booked for this lot
                foreach (IGameObject o in sFccwAll)
                {
                    Sim ghost = (Sim)o;
                    if (ghost.HasBeenDestroyed) throw new McpException("setup: a ghost was removed from the world since the setup");
                    ghost.InteractionQueue.CancelAllInteractions();
                    if (ghost.LotCurrent != sFccwLot) FrspStand(ghost, sFccwSpot);
                    if (s.LotCurrent != sFccwLot || ghost.LotCurrent != sFccwLot) throw new McpException("setup: the hunter or a ghost is not on the lot of the job");
                }
            }
            string left = part == 1 || part == 2 ? FccwLeft(part) : "";
            FccwFitNow(s);
            // put on the lot of a stranger a moment ago, EA may have given him the order to go home already; nothing of it has begun
            if (!s.InteractionQueue.IsInteractionQueueEmpty()) s.InteractionQueue.CancelAllInteractions();
            InteractionInstance first = FccwFirst(part), head = s.InteractionQueue.GetHeadInteraction();
            // DeQueue below ends the head; with anything else there the order would still wait and look like the fix's work
            if (head != first) throw new McpException(kFccwSwitch[part] + "_force: setup: the order is not at the head of the queue, " + (head == null ? "nothing" : head.GetType().FullName) + " is");
            if (part == 5 || part == 4) sFccwFirst = sFccwAll[0];
            if (part == 5 || part == 4) sFccwAll.RemoveAt(0);  // done: EA takes it off the list
            if (part == 6) ((PrivateEye)s.Occupation).ReportsToWrite = 1;
            s.InteractionQueue.DeQueue(true);  // the ordered task is finished
            InteractionInstance next = s.InteractionQueue.GetHeadInteraction();
            sFccwBug = next == null;
            if (part == 5) left += ", on the lot of the objects " + (s.LotCurrent == sFccwAll[0].LotCurrent);
            sFccwWhat = "one task was ordered and is done, one is left, the Sim stands there " + sFccwBug + left;
            if (part == 6) sFccwWhat += ", computer taken " + sFccwAll[0].InUse + ", reports left " + ((PrivateEye)s.Occupation).ReportsToWrite + ", queue empty " + s.InteractionQueue.IsInteractionQueueEmpty();
            if (next != null) r["next"] = next.GetType().FullName;
            s.InteractionQueue.CancelAllInteractions();
            // Then an order that ends the way EA's CancelAllInteractions (lightning, a meteor, a phone call) leaves a running one: UserCanceled
            // without a click. For the report op called does it.
            if (part == 6) return;
            // The case names the first place again: this list is the case's own list too, and EA refuses an order on a place that is not on it.
            if (part == 4 || part == 5) sFccwAll.Insert(0, sFccwFirst);
            InteractionInstance second = part == 4 || part == 5 ? FccwOrder(part == 4 ? (InteractionDefinition)PrivateEyeInteractions.SnoopForClues.Singleton : PrivateEyeInteractions.DustForPrints.Singleton, sFccwFirst) : FccwFirst(part);
            if (s.InteractionQueue.GetHeadInteraction() != second) throw new McpException(kFccwSwitch[part] + "_force: setup: the second order is not at the head of the queue");
            second.Cancelled = true;
            second.CancelledReason = ExitReason.UserCanceled;
            s.InteractionQueue.DeQueue(false);
            bool goes = s.InteractionQueue.GetHeadInteraction() != null;
            sFccwBug |= !goes;
            sFccwWhat += ", carries on after EA cancelled an order " + goes;
            s.InteractionQueue.CancelAllInteractions();
        }

        // EA's own cancel of a running order (InteractionQueue.CancelNthInteraction) marks the order and gives the Sim the reason; the order then
        // ends with false and comes out of the queue (ProcessOneInteraction). In one command nothing runs, so the head is locked as if it did.
        static void FccwEnds(Sim s, InteractionInstance i, string kind)
        {
            InteractionQueue q = s.InteractionQueue;
            FieldInfo locked = typeof(InteractionQueue).GetField("mIsHeadInteractionLocked", kFccwAll), sel = typeof(PlumbBob).GetField("mSelectedActor", kFccwAll);
            if (q.GetHeadInteraction() != i) throw new McpException("called: the report is not at the head of the queue");
            s.ClearExitReasons();
            locked.SetValue(q, true);
            if (kind == "reaction") q.CancelInteraction(i.Id, ExitReason.HigherPriorityNext);
            else if (kind == "route") s.AddExitReason(ExitReason.RouteFailed);
            else
            {
                Sims3.Gameplay.UI.HudModel hud = Sims3.UI.Responder.Instance.HudModel as Sims3.Gameplay.UI.HudModel;
                if (hud == null) throw new McpException("no HudModel");
                object was = sel.GetValue(PlumbBob.Singleton);
                try { sel.SetValue(PlumbBob.Singleton, s); hud.CancelInteraction(i.Id); }  // the click on the cross asks the selected Sim
                finally { sel.SetValue(PlumbBob.Singleton, was); }
            }
            ExitReason want = kind == "reaction" ? ExitReason.HigherPriorityNext : kind == "route" ? ExitReason.RouteFailed : ExitReason.UserCanceled;
            if (!s.HasExitReason(want) || !q.HasInteraction(i)) { locked.SetValue(q, false); throw new McpException("called: the report did not get the reason " + want + " (the Sim has " + s.ExitReason + ")"); }
            q.DeQueue(false);
            s.ClearExitReasons();
        }

        // op called: one report waits; the player orders it, and it ends early. Called away (reaction): the same computer is next, three times in a
        // row, the fourth time it is given up. Clicked away, or no way to the computer: nothing is added.
        static object FccwCalled(string kind)
        {
            Sim s = sFccwHired;
            if (ModOn("carryreport") != true || ModOn("carryonpi") != true) throw new McpException("called needs the switches on");
            if (kind != "reaction" && kind != "click" && kind != "route") throw new McpException("called: kind reaction|click|route");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.InteractionQueue.IsInteractionQueueEmpty()) throw new McpException("called: the Sim is still busy (longer waitS after setup)");
            FccwFree(s);
            if (s.LotCurrent != sFccwAll[0].LotCurrent) FrspStand(s, sFccwAll[0].Position);
            FccwFitNow(s);
            PrivateEye eye = (PrivateEye)s.Occupation;
            eye.ReportsToWrite = 1;
            eye.ReportProgress = 0.3f;  // begun
            InteractionInstance now = FccwFirst(6);
            int again = 0;
            bool same = true;
            for (int n = 0; n < 5; n++)
            {
                FccwEnds(s, now, kind);
                now = s.InteractionQueue.GetHeadInteraction();
                if (now == null) break;
                again++;
                same &= now is Sims3.Gameplay.Objects.Electronics.Computer.WriteStakeoutReport && now.Target == sFccwAll[0];
            }
            s.InteractionQueue.CancelAllInteractions();
            bool good = same && again == (kind == "reaction" ? 3 : 0);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "carryreport called (switch on): a begun report ended for " + kind + ", reports left " + eye.ReportsToWrite + "; taken up again " + again + " times in a row, at the same computer " + (again > 0 && same) + "; verdict: " + (good ? "FIXED" : "BROKEN");
            return r;
        }

        static string FccwRead(int part, out bool bug)
        {
            bug = sFccwBug;
            return sFccwWhat;
        }

        static void FccwUndo()
        {
            if (sFccwHired != null && !sFccwHired.HasBeenDestroyed)
            {
                if (sFccwStill) FccwStay(sFccwHired, false);
                FccwStats(true);
                if (sFccwHired.OpportunityManager != null) ((Dictionary<ulong, Opportunity>)FccwGet(sFccwHired.OpportunityManager, typeof(Sims3.Gameplay.Utilities.GenericManager<OpportunityNames, Opportunity, Opportunity>), "mValues")).Remove((ulong)OpportunityCategory.Career);
            }
            FrspBack();
            FccwTest(null);
            if (sFccwJob is GhostHunter.GhostHunterJob) ((FccwVoidFn)FccwFn(typeof(FccwVoidFn), sFccwJob, typeof(GhostHunter.GhostHunterJob), "ShutDown"))();
            if (sFccwJob is FireFightingJob)
            {
                FirefighterEmergencySituation f = (FirefighterEmergencySituation)FccwGet(sFccwJob, typeof(FireFightingJob), "mSituation");
                if (f != null) { FccwSet(sFccwJob, typeof(FireFightingJob), "mSituation", null); f.Exit(); }
            }
            if (sFccwChild != null && !sFccwChild.HasBeenDestroyed)
            {
                if (sFccwChildStill && sFccwChild.Autonomy != null) FccwStay(sFccwChild, false);
                sFccwChild.SetPosition(sFccwWas);
            }
            sFccwChildStill = false;
            FccwFire();
            foreach (GameObject g in sFccwMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFccwMade.Clear(); sFccwAll.Clear();
            sFccwJob = null; sFccwChild = null; sFccwLot = null; sFccwFirst = null; sFccwWhat = null; sFccwBug = false; sFccwPlay = false; sFccwStill = false;
            sFccwSet = false; sFccwBase = null;
        }
    }
}
