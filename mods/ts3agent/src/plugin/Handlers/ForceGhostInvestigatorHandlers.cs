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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/9102 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sims are NPCs. One step lends an adult of the player's household a ghost hunter career for the moment of the test,
    // because EA's code looks at that household only; undo gives the old job back.
    public static partial class Handlers
    {
        static void RegisterForceGhostInvestigator()
        {
            Dispatcher.Register("pitoolsback_force", delegate (Args a) { return FgiRun(a, 0); });
            Dispatcher.Register("pistationpay_force", delegate (Args a) { return FgiRun(a, 1); });
            Dispatcher.Register("spiritrelease_force", delegate (Args a) { return FgiRun(a, 2); });
            Dispatcher.Register("spiritinside_force", delegate (Args a) { return FgiRun(a, 3); });
            Dispatcher.Register("ghostretry_force", delegate (Args a) { return FgiRun(a, 4); });
            Dispatcher.Register("ghostdrive_force", delegate (Args a) { return FgiRun(a, 5); });
            Dispatcher.Register("spiritstay_force", delegate (Args a) { return FgiRun(a, 6); });
            Dispatcher.Register("investigatebar_force", delegate (Args a) { return FgiRun(a, 7); });
            Dispatcher.Register("pifamily_force", delegate (Args a) { return FgiRun(a, 8); });
            Dispatcher.Register("tonepartners_force", delegate (Args a) { return FgiRun(a, 9); });
        }

        static ulong sFgiStayLot;     // spiritstay: the lot and the place that the first arm found
        static Vector3 sFgiStayAt;
        static readonly string[] kFgiSwitch = { "pitoolsback", "pistationpay", "spiritrelease", "spiritinside", "ghostretry", "ghostdrive", "spiritstay", "investigatebar", "pifamily", "tonepartners" };
        static readonly int[] kFgiWould = { 78060, 78063, 78066, 78069, 78072, 78075, 78078, 78081, 78084, 78087 };
        const BindingFlags kFgiAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgiBase;
        static bool sFgiSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FgiPick(params Sim[] not)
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
        static T FgiObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFgiMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFgiMade = new List<GameObject>();
        delegate void FgiVoidFn();
        static object FgiGet(object o, Type t, string f) { return t.GetField(f, kFgiAll).GetValue(o); }
        static void FgiSet(object o, Type t, string f, object v) { t.GetField(f, kFgiAll).SetValue(o, v); }
        static Delegate FgiFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgiAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FgiMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFgiAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFgiHired;
        // played: the played Sim. The game empties the pocket of another Sim of things it can make again, and some mods give NPCs no experience.
        static Sim FgiHire(Sims3.Gameplay.Careers.OccupationNames career, int level) { return FgiHire(career, level, false); }
        static Sim FgiHire(Sims3.Gameplay.Careers.OccupationNames career, int level, bool played)
        {
            Sim s = null;
            if (played)
            {
                s = Sim.ActiveActor;
                if (s == null || s.LotCurrent == null || s.LotCurrent.IsWorldLot) throw new McpException("the played Sim is not on a lot");
                if (s.Occupation != null) s.Occupation.LeaveJob(false, Sims3.Gameplay.Careers.Career.LeaveJobReason.kQuit);
            }
            else
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFgiHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FgiFire()
        {
            Sim s = sFgiHired;
            sFgiHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FgiSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FgiSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FgiBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FgiGet(sFgiHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FgiSet(sFgiHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FgiSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FgiSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        static readonly Sim[] sFgiSims = new Sim[2];
        static GhostHunter.GhostHunterJob sFgiJob;
        static ISpirit sFgiSpirit;
        static Occupation sFgiLent, sFgiHad;
        static SimDescription sFgiLender;
        static bool sFgiBug;
        static float sFgiWas;
        static string sFgiWhat;
        delegate bool FgiReachFn(IGameObject o, Sim a, int size, float min, float max);
        delegate void FgiSeenFn(Sim s, ReactionBroadcaster rb);
        static Delegate FgiFn(Type d, object o, Type t, string m, Type[] args) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgiAll, null, args, null)); }  // bind-ok: EA's concrete methods
        static Lot FgiHouse()
        {
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsResidentialLot && !l.HasVirtualResidentialSlots && l.Household != null && !l.Household.IsActive && l.CountObjects<Sims3.Gameplay.Interfaces.IBed>() > 0) return l;
            throw new McpException("no furnished house of another household");
        }

        // An adult of the player's household gets a ghost hunter career for the test (EA's code looks at that household only);
        // undo gives the old job back.
        static void FgiLend()
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
                if (s.SimDescription.YoungAdultOrAbove)
                {
                    sFgiLender = s.SimDescription; sFgiHad = s.Occupation;
                    sFgiLent = new GhostHunter(OccupationNames.GhostHunter);
                    sFgiLent.OwnerDescription = s.SimDescription;
                    FgiSet(s.CareerManager, typeof(CareerManager), "mJob", sFgiLent);
                    return;
                }
            throw new McpException("no adult in the household");
        }

        static object FgiRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgiSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgiUndo(); sFgiSet = true; FgiSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgiSet; FgiUndo(); return r; }
            if (!sFgiSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 78089) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgiBase = (int[])c.Clone(); FgiTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFgiBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgiWould[part];
            int would = c[ws] - sFgiBase[ws], fixd = c[ws + 1] - sFgiBase[ws + 1], err = c[ws + 2] - sFgiBase[ws + 2];
            bool bug;
            string detail = FgiRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgiSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgiSwitch[part];
            switch (sw)
            {
                case "pitoolsback":
                {
                    Sim s = FgiHire(OccupationNames.PrivateEye, 4, true);  // hired again he starts at half of his level
                    foreach (IGameObject g in s.Inventory.FindAllOfType(typeof(IMagnifyingGlass))) s.Inventory.RemoveByForce(g);  // as leaving the career does
                    foreach (IGameObject g in s.Inventory.FindAllOfType(typeof(IDustingKit))) s.Inventory.RemoveByForce(g);
                    if (s.Occupation.Level != 4) throw new McpException("pitoolsback_force: level " + s.Occupation.Level);
                    break;
                }
                case "pistationpay":
                {
                    sFgiSims[0] = FgiPick();
                    break;
                }
                case "spiritrelease":
                {
                    Sim s = FgiHire(OccupationNames.GhostHunter, 1, true);
                    if (s.LotCurrent.GetMetaAutonomyType == Lot.MetaAutonomyType.Graveyard) throw new McpException("spiritrelease_force: the Sim is at a graveyard");
                    GameObject jar = GlobalFunctions.CreateObjectOutOfWorld("spiritJar", ProductVersion.EP2) as GameObject;
                    if (jar == null || !s.Inventory.TryToAdd(jar)) throw new McpException("spiritrelease_force: no spirit jar");
                    sFgiMade.Add(jar);
                    sFgiWas = (float)FgiGet(s.Occupation, typeof(XpBasedCareer), "mXp");
                    break;
                }
                case "spiritinside":
                {
                    FgiLend();
                    JobCreationSpec one = new JobCreationSpec(sFgiLent, JobId.SpiritInvasion);
                    one.mLot = FgiHouse();
                    sFgiJob = new GhostHunter.GhostHunterJob(one);
                    Dictionary<Lot, Job> jobs = new Dictionary<Lot, Job>();
                    jobs[one.mLot] = sFgiJob;
                    FgiSet(sFgiLent, typeof(Occupation), "mJobs", jobs);
                    if (!Sims3.Gameplay.Objects.SpiritMaker.MakeSpirit(one.mLot, true, out sFgiSpirit)) throw new McpException("spiritinside_force: no place for a spirit");
                    sFgiWas = (float)FgiGet(null, typeof(Sims3.Gameplay.Objects.Spawners.Spirit), "kSpiritInvasionMChanceToAllowOutside");
                    break;
                }
                case "ghostretry":
                {
                    Sim s = FgiHire(OccupationNames.GhostHunter, 1);
                    JobCreationSpec one = new JobCreationSpec(s.Occupation, JobId.GhostlyPresence);
                    one.mLot = s.LotCurrent;
                    sFgiJob = new GhostHunter.GhostHunterJob(one);
                    FgiBook(sFgiJob, one.mLot, TaskId.FindGhost);
                    IGameObject o = GlobalFunctions.CreateObjectOutOfWorld("SocialJigOnePerson");
                    o.SetPosition(new Vector3(-9000f, 0f, -9000f));  // a marker at a place where nobody fits
                    sFgiMade.Add((GameObject)o);
                    Sims3.Gameplay.Utilities.PairedListDictionary<int, List<IGameObject>> all = new Sims3.Gameplay.Utilities.PairedListDictionary<int, List<IGameObject>>();
                    all[1] = new List<IGameObject>(new IGameObject[] { o });
                    FgiSet(sFgiJob, typeof(GhostHunter.GhostHunterJob), "mJigs", all);
                    break;
                }
                case "ghostdrive":
                {
                    Sim s = FgiHire(OccupationNames.GhostHunter, 1);
                    Lot far = null;
                    foreach (Lot l in LotManager.AllLots) if (l != s.LotCurrent && !l.IsWorldLot && l.IsResidentialLot && l.Household != null && !l.Household.IsActive) { far = l; break; }
                    if (far == null) throw new McpException("ghostdrive_force: no second lot");
                    JobCreationSpec one = new JobCreationSpec(s.Occupation, JobId.SpiritInvasion);
                    one.mLot = far;
                    sFgiJob = new GhostHunter.GhostHunterJob(one);
                    FgiBook(sFgiJob, far, TaskId.SuctionSpirit);
                    JobCreationSpec two = new JobCreationSpec(s.Occupation, JobId.SpiritInvasion);
                    two.mLot = s.LotCurrent;
                    FgiBook(new GhostHunter.GhostHunterJob(two), s.LotCurrent, TaskId.SuctionSpirit);
                    s.Motives.CreateMotive(CommodityKind.BeAGhostHunter);
                    break;
                }
                case "spiritstay":
                {
                    Sim s = FgiHire(OccupationNames.GhostHunter, 1);
                    break;
                }
                case "investigatebar":
                {
                    Sim s = FgiHire(OccupationNames.GhostHunter, 1);
                    JobCreationSpec one = new JobCreationSpec(s.Occupation, JobId.RabbitHoleInvestigation);
                    one.mLot = s.LotCurrent;
                    sFgiJob = new GhostHunter.GhostHunterJob(one);
                    FgiSet(sFgiJob, typeof(GhostHunter.GhostHunterJob), "mTotalTime", 200f);
                    FgiSet(sFgiJob, typeof(GhostHunter.GhostHunterJob), "mProgress", 0.5f);  // half of it was done before the break
                    break;
                }
                case "pifamily":
                {
                    foreach (Sim a in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        foreach (Sim b in a.Household == null || a.IsSelectable || !a.IsHuman || a.HasBeenDestroyed || !a.InWorld ? new List<Sim>() : a.Household.Sims)
                            if (sFgiSims[0] == null && a != b && b.InWorld && !b.IsSleeping && !a.IsSleeping && a.Service == null && b.Service == null && !a.Household.IsSpecialHousehold && b.SimDescription.TeenOrAbove && a.SimDescription.TeenOrAbove) { sFgiSims[0] = a; sFgiSims[1] = b; }
                    if (sFgiSims[0] == null) throw new McpException("pifamily_force: no two NPCs of one family in the world");
                    sFgiSims[1].InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "tonepartners":
                {
                    foreach (Sim a in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (sFgiSims[0] == null && !a.HasBeenDestroyed && a.IsHuman && !a.IsSelectable && a.Occupation is Career && !(a.Occupation is School) && ((Career)a.Occupation).Coworkers != null) sFgiSims[0] = a;
                    if (sFgiSims[0] == null) throw new McpException("tonepartners_force: no NPC with an ordinary job");
                    break;
                }
            }
        }

        static void FgiTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgiSwitch[part];
            switch (sw)
            {
                case "pitoolsback":
                {
                    sFgiHired.Occupation.OnRejoiningQuitCareer();
                    sFgiBug = !sFgiHired.Inventory.ContainsType(typeof(IMagnifyingGlass), 1);
                    sFgiWhat = "hired again at level " + sFgiHired.Occupation.Level + ", no magnifying glass " + sFgiBug;
                    break;
                }
                case "pistationpay":
                {
                    Sims3.Gameplay.Objects.RabbitHoles.PoliceStation[] p = Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.RabbitHoles.PoliceStation>();
                    if (p.Length == 0) throw new McpException("pistationpay_force: no police station in this world");
                    Sims3.Gameplay.Objects.RabbitHoles.PoliceStation.LowLevelPoliceWork w = (Sims3.Gameplay.Objects.RabbitHoles.PoliceStation.LowLevelPoliceWork)FgiMake(typeof(Sims3.Gameplay.Objects.RabbitHoles.PoliceStation.LowLevelPoliceWork), p[0], sFgiSims[0]);
                    new Sims3.Gameplay.Objects.RabbitHoles.PrivateEyePoliceWorkTones.PrivateEyeWorkHardTone().OnTimePassed(w, 60f, 60f);  // one hour of hard work
                    float tuned = (float)FgiGet(null, typeof(Sims3.Gameplay.Objects.RabbitHoles.PrivateEyePoliceWorkTones.PrivateEyeWorkHardTone), "kWorkHardExtraMoney");
                    sFgiBug = w.ExtraMoneyEarned > tuned + 0.1f;
                    sFgiWhat = "tuned bonus for one hour " + tuned + ", paid " + w.ExtraMoneyEarned;
                    break;
                }
                case "spiritrelease":
                {
                    Type t = typeof(Sims3.Gameplay.Objects.Spawners.Spirit.SpiritJar).GetNestedType("Release", kFgiAll);
                    InteractionInstance i = FgiMake(t, sFgiMade[0], sFgiHired);
                    if (!sFgiHired.InteractionQueue.AddNext(i))  // EA's test refuses it for a jar that no hand put there: straight into the list
                        ((List<InteractionInstance>)FgiGet(sFgiHired.InteractionQueue, typeof(InteractionQueue), "mInteractionList")).Add(i);
                    break;
                }
                case "spiritinside":
                {
                    FgiSet(null, typeof(Sims3.Gameplay.Objects.Spawners.Spirit), "kSpiritInvasionMChanceToAllowOutside", 0f);  // for this moment no spirit may go outside
                    int outside = 0;
                    for (int n = 0; n < 40; n++) { ((Sims3.Gameplay.Objects.Spawners.Spirit)sFgiSpirit).MoveToNewLocation(); if (sFgiSpirit.IsOutside) outside++; }
                    FgiSet(null, typeof(Sims3.Gameplay.Objects.Spawners.Spirit), "kSpiritInvasionMChanceToAllowOutside", sFgiWas);
                    sFgiBug = outside > 2;
                    sFgiWhat = "no spirit may go outside, 40 moves, outside " + (sFgiBug ? "many" : "none or few");
                    break;
                }
                case "ghostretry":
                {
                    string error = "none";
                    try { sFgiJob.UnhideGhostsInRoom(1); } catch (Exception e) { error = e.GetType().Name; }
                    bool marked = ((Sims3.Gameplay.Utilities.PairedListDictionary<int, List<IGameObject>>)FgiGet(sFgiJob, typeof(GhostHunter.GhostHunterJob), "mJigs")).ContainsKey(1);
                    sFgiBug = error != "none" || !marked;
                    sFgiWhat = "a ghost without a place is lost for the scan " + sFgiBug + " (script error " + error + ", its marker is kept " + marked + ")";
                    break;
                }
                case "ghostdrive":
                {
                    ((FgiVoidFn)FgiFn(typeof(FgiVoidFn), sFgiJob, typeof(GhostHunter.GhostHunterJob), "ShutDown"))();  // the first job runs out
                    sFgiBug = !sFgiHired.Motives.HasMotive(CommodityKind.BeAGhostHunter);
                    sFgiWhat = "the hunter at the second job has no drive to work any more " + sFgiBug;
                    break;
                }
                case "spiritstay":
                {
                    int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    int would = c[78078], done = c[78079], tries = 0;
                    ulong known = sFgiStayLot;  // such places are rare (1 in some 200 to 350): the second arm uses the one that the first arm found
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (known != 0 && l.LotId != known) continue;
                        if (l.IsWorldLot || !l.IsResidentialLot || l.Household == null || l.Household.IsActive || tries >= 1500) continue;
                        JobCreationSpec one = new JobCreationSpec(sFgiHired.Occupation, JobId.SpiritInvasion);
                        one.mLot = l;
                        FgiReachFn reach = (FgiReachFn)FgiFn(typeof(FgiReachFn), new GhostHunter.GhostHunterJob(one), typeof(GhostHunter.GhostHunterJob), "IsObjectInValidLocation", new Type[] { typeof(IGameObject), typeof(Sim), typeof(int), typeof(float), typeof(float) });
                        if (!Sims3.Gameplay.Objects.SpiritMaker.MakeSpirit(l, true, out sFgiSpirit)) continue;
                        for (int n = 0; n < 30 && c[78078] == would && c[78079] == done; n++, tries++)
                        {
                            if (known != 0) sFgiSpirit.SetPosition(sFgiStayAt);
                            else ((Sims3.Gameplay.Objects.Spawners.Spirit)sFgiSpirit).MoveToNewLocation();
                            sFgiBug = !reach(sFgiSpirit, sFgiHired, 0, 3f, 3f);
                        }
                        if (c[78078] != would || c[78079] != done) { sFgiStayLot = l.LotId; sFgiStayAt = sFgiSpirit.Position; }
                        sFgiSpirit.Destroy();
                        sFgiSpirit = null;
                        if (c[78078] != would || c[78079] != done) break;
                    }
                    sFgiWhat = "after " + tries + " places: a spirit in reach of the gun would jump away " + sFgiBug;
                    break;
                }
                case "investigatebar":
                {
                    float time = sFgiJob.GetTotalTime();
                    sFgiBug = time > 101f;
                    sFgiWhat = "half done, 100 minutes left, the bar starts with " + time;
                    break;
                }
                case "pifamily":
                {
                    ReactionBroadcaster rb = new ReactionBroadcaster(sFgiSims[0], new ReactionBroadcasterParams(), delegate { });
                    ((FgiSeenFn)Delegate.CreateDelegate(typeof(FgiSeenFn), typeof(PrivateEyeInteractions.SearchThroughGarbage).GetMethod("SearchThroughGarbageReactionCallback", kFgiAll)))(sFgiSims[1], rb);  // bind-ok: EA's static method
                    sFgiBug = sFgiSims[1].InteractionQueue.HasInteractionOfType(PrivateEyeInteractions.PrivateEyeCaught.Singleton);
                    rb.Dispose();
                    sFgiWhat = "a family member breaks up the search " + sFgiBug;
                    break;
                }
                case "tonepartners":
                {
                    HangWithCoworkersTone t = new HangWithCoworkersTone();
                    t.Career = (Career)sFgiSims[0].Occupation;
                    t.OnTimePassed(null, 120f, 0f);  // two hours are over: other people to talk to
                    int n = (int)FgiGet(t, typeof(HangWithCoworkersTone), "mNumSwitches");
                    sFgiBug = n > 1;
                    sFgiWhat = "the next change comes after " + 2 * n + " hours";
                    break;
                }
            }
        }

        static string FgiRead(int part, out bool bug)
        {
            if (part == 2)
            {
                foreach (InteractionInstance i in sFgiHired.InteractionQueue.InteractionList)
                    if (i.Target == sFgiMade[0]) throw new McpException("spiritrelease_force: the spirit is not released yet");
                float now = (float)FgiGet(sFgiHired.Occupation, typeof(XpBasedCareer), "mXp");
                bug = now > sFgiWas;
                return "released at home, away from a graveyard, experience for the graveyard " + bug;
            }
            bug = sFgiBug;
            return sFgiWhat;
        }

        static void FgiUndo()
        {
            if (sFgiLender != null) FgiSet(sFgiLender.CareerManager, typeof(CareerManager), "mJob", sFgiHad);
            if (sFgiSpirit != null && !sFgiSpirit.HasBeenDestroyed) sFgiSpirit.Destroy();
            if (sFgiHired != null && sFgiHired.Motives != null) sFgiHired.Motives.RemoveMotive(CommodityKind.BeAGhostHunter);
            FgiFire();
            if (sFgiSims[1] != null) sFgiSims[1].InteractionQueue.CancelAllInteractions();
            foreach (GameObject g in sFgiMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFgiMade.Clear();
            sFgiSims[0] = null; sFgiSims[1] = null; sFgiJob = null; sFgiSpirit = null; sFgiLent = null; sFgiHad = null; sFgiLender = null; sFgiWhat = null; sFgiBug = false; sFgiWas = 0f;
            sFgiSet = false; sFgiBase = null;
        }
    }
}
