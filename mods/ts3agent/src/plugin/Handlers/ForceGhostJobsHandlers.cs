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

namespace Ts3Agent
{
    // Forced repros for docs/8800 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sim is an NPC without a job who becomes a ghost hunter for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceGhostJobs()
        {
            Dispatcher.Register("ghostjoblot_force", delegate (Args a) { return FgjRun(a, 0); });
            Dispatcher.Register("spiritspeed_force", delegate (Args a) { return FgjRun(a, 1); });
            Dispatcher.Register("ghoststory_force", delegate (Args a) { return FgjRun(a, 2); });
            Dispatcher.Register("ghostlamps_force", delegate (Args a) { return FgjRun(a, 3); });
            Dispatcher.Register("ghostgone_force", delegate (Args a) { return FgjRun(a, 4); });
            Dispatcher.Register("ghostreactlist_force", delegate (Args a) { return FgjRun(a, 5); });
        }

        static readonly string[] kFgjSwitch = { "ghostjoblot", "spiritspeed", "ghoststory", "ghostlamps", "ghostgone", "ghostreactlist" };
        static readonly int[] kFgjWould = { 75000, 75003, 75006, 75009, 75012, 75015 };
        const BindingFlags kFgjAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgjBase;
        static bool sFgjSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FgjPick(params Sim[] not)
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
        static T FgjObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFgjMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFgjMade = new List<GameObject>();
        delegate void FgjVoidFn();
        static object FgjGet(object o, Type t, string f) { return t.GetField(f, kFgjAll).GetValue(o); }
        static void FgjSet(object o, Type t, string f, object v) { t.GetField(f, kFgjAll).SetValue(o, v); }
        static Delegate FgjFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgjAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FgjMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFgjAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFgjHired;
        static Sim FgjHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFgjHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FgjFire()
        {
            Sim s = sFgjHired;
            sFgjHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FgjSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FgjSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FgjBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FgjGet(sFgjHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FgjSet(sFgjHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FgjSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FgjSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        static Delegate FgjFn(Type d, object o, Type t, string m, Type[] args) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgjAll, null, args, null)); }  // bind-ok: EA's concrete methods
        delegate void FgjUpdateFn(StateMachineClient smc, InteractionInstance.LoopData d);
        delegate bool FgjGhostFn(Vector3 position, out SimDescription ghost);
        delegate bool FgjReactFn(Sim actor, bool shouldReact);
        static readonly Sim[] sFgjSims = new Sim[1];
        static Lot sFgjLot;
        static GhostHunter.GhostHunterJob sFgjJob;
        static ISpirit sFgjSpirit;
        static Sims3.Gameplay.Abstracts.RabbitHole sFgjHole;
        static LightGameObject sFgjLamp;
        static LightGameObject.LightColor sFgjColour;
        static SimDescription sFgjGhost;
        static int sFgjPart;
        static bool sFgjWorked, sFgjCounts;
        static float sFgjWas;
        static bool sFgjBug;
        static string sFgjWhat;

        static object FgjRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgjSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgjUndo(); sFgjSet = true; FgjSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgjSet; FgjUndo(); return r; }
            if (!sFgjSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 75017) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgjBase = (int[])c.Clone(); FgjTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFgjBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgjWould[part];
            int would = c[ws] - sFgjBase[ws], fixd = c[ws + 1] - sFgjBase[ws + 1], err = c[ws + 2] - sFgjBase[ws + 2];
            bool bug;
            string detail = FgjRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgjSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgjSwitch[part];
            switch (sw)
            {
                case "ghostjoblot":
                {
                    Sim s = FgjHire(OccupationNames.GhostHunter, 1);
                    sFgjLot = s.LotCurrent;
                    Lot far = null;
                    foreach (Lot l in LotManager.AllLots) if (l != sFgjLot && !l.IsWorldLot && l.IsResidentialLot && l.Household != null && !l.Household.IsActive) { far = l; break; }
                    if (far == null) throw new McpException("ghostjoblot_force: no second lot");
                    JobCreationSpec one = new JobCreationSpec(s.Occupation, JobId.SpiritInvasion);
                    one.mLot = far;
                    JobCreationSpec two = new JobCreationSpec(s.Occupation, JobId.SpiritInvasion);
                    two.mLot = sFgjLot;
                    GhostHunter.GhostHunterJob there = new GhostHunter.GhostHunterJob(one);
                    sFgjJob = new GhostHunter.GhostHunterJob(two);
                    FgjBook(there, far, TaskId.SuctionSpirit);
                    FgjBook(sFgjJob, sFgjLot, TaskId.SuctionSpirit);
                    FgjSet(s.Occupation, typeof(Occupation), "mCurrentJobLocation", far);  // the last Go To Job was for the other lot
                    if (!Sims3.Gameplay.Objects.SpiritMaker.MakeSpirit(sFgjLot, false, out sFgjSpirit)) throw new McpException("ghostjoblot_force: no place for a spirit on the lot");
                    break;
                }
                case "spiritspeed":
                {
                    Sim s = FgjHire(OccupationNames.GhostHunter, 10);
                    sFgjLot = s.LotCurrent;
                    FieldInfo f = typeof(Sims3.Gameplay.Objects.Spawners.Spirit).GetField("kCaptureSpiritBaseLength", kFgjAll);
                    sFgjWas = (float)f.GetValue(null);
                    if (!Sims3.Gameplay.Objects.SpiritMaker.MakeSpirit(sFgjLot, false, out sFgjSpirit)) throw new McpException("spiritspeed_force: no place for a spirit on the lot");
                    break;
                }
                case "ghoststory":
                {
                    Sim s = FgjHire(OccupationNames.GhostHunter, 1);
                    foreach (Sims3.Gameplay.Abstracts.RabbitHole h in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Abstracts.RabbitHole>())
                        for (int n = 0; n < 3 && sFgjHole == null; n++) if (Sims3.Gameplay.Utilities.Localization.HasLocalizationString("Gameplay/ActiveCareer/ActiveCareers/GhostHunter:Investigation" + h.Guid + n)) { sFgjHole = h; sFgjPart = n; }
                    if (sFgjHole == null) throw new McpException("ghoststory_force: no rabbit hole with a story in this world");
                    JobCreationSpec one = new JobCreationSpec(s.Occupation, JobId.RabbitHoleInvestigation);
                    one.mLot = sFgjHole.LotCurrent;
                    one.mRabbitHole = sFgjHole;
                    sFgjJob = new GhostHunter.GhostHunterJob(one);
                    FgjBook(sFgjJob, one.mLot, TaskId.RabbitHoleInvestigation);
                    FgjSet(s.Occupation, typeof(Occupation), "mCurrentJobLocation", one.mLot);
                    break;
                }
                case "ghostlamps":
                {
                    Sim s = FgjHire(OccupationNames.GhostHunter, 1);
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (sFgjLamp != null) break;
                        if (l.IsWorldLot || l.Household != null && l.Household.IsActive) continue;
                        foreach (LightGameObject g in l.GetObjects<LightGameObject>()) if (g.InWorld && !g.IsBlackLight && !g.InteractionsDisabled) { sFgjLamp = g; sFgjLot = l; break; }
                    }
                    if (sFgjLamp == null) throw new McpException("ghostlamps_force: no lamp on a lot of somebody else");
                    sFgjColour = sFgjLamp.Color;
                    sFgjWas = sFgjLamp.Intensity;
                    LightGameObject.SetColorLight(sFgjLamp, LightGameObject.LightColor.Red);
                    sFgjLamp.SetLightIntensity(LightGameObject.LightIntensity.Dim);
                    JobCreationSpec one = new JobCreationSpec(s.Occupation, JobId.GhostInvasion);
                    one.mLot = sFgjLot;
                    sFgjJob = new GhostHunter.GhostHunterJob(one);
                    break;
                }
                case "ghostgone":
                {
                    Sim s = FgjHire(OccupationNames.GhostHunter, 1);
                    sFgjLot = s.LotCurrent;
                    JobCreationSpec one = new JobCreationSpec(s.Occupation, JobId.GhostInvasion);
                    one.mLot = sFgjLot;
                    sFgjJob = new GhostHunter.GhostHunterJob(one);
                    FgjBook(sFgjJob, sFgjLot, TaskId.EvictGhost);
                    if (!((FgjGhostFn)FgjFn(typeof(FgjGhostFn), sFgjJob, typeof(GhostHunter.GhostHunterJob), "CreateAngryGhost", new Type[] { typeof(Vector3), typeof(SimDescription).MakeByRefType() }))(s.Position, out sFgjGhost)) throw new McpException("ghostgone_force: no angry ghost");
                    break;
                }
                case "ghostreactlist":
                {
                    sFgjSims[0] = FgjPick();
                    break;
                }
            }
        }

        static void FgjTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgjSwitch[part];
            switch (sw)
            {
                case "ghostjoblot":
                {
                    Sim s = sFgjHired;
                    InteractionInstance i = FgjMake(typeof(Sims3.Gameplay.Objects.Spawners.Spirit).GetNestedType("CaptureSpirit", kFgjAll), sFgjSpirit, s);
                    if (!s.InteractionQueue.AddNext(i)) throw new McpException("ghostjoblot_force: the capture was not queued");
                    Job here = sFgjJob;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate  // which job counts while he works; the finished job is gone from the list
                    {
                        for (int n = 0; n < 6000 && s.InteractionQueue != null && s.InteractionQueue.HasInteraction(i); n++)
                        {
                            if (s.CurrentInteraction == i && i.StandardEntryCalled) { sFgjWorked = true; if (s.Occupation != null && s.Occupation.CurrentJob == here) { sFgjCounts = true; return; } }
                            Simulator.Sleep(0u);
                        }
                    }));
                    break;
                }
                case "spiritspeed":
                {
                    Sim s = sFgjHired;
                    InteractionInstance i = FgjMake(typeof(Sims3.Gameplay.Objects.Spawners.Spirit).GetNestedType("CaptureSpirit", kFgjAll), sFgjSpirit, s);
                    if (!s.InteractionQueue.AddNext(i)) throw new McpException("spiritspeed_force: the capture was not queued");
                    break;
                }
                case "ghoststory":
                {
                    Type t = typeof(GhostHunter).GetNestedType("InvestigateRabbitHole", kFgjAll);
                    float due = ((float[])FgjGet(null, t, "kTimeToShowTns"))[sFgjPart];
                    FgjSet(sFgjJob, typeof(GhostHunter.GhostHunterJob), "mTotalTime", 100f);
                    FgjSet(sFgjJob, typeof(GhostHunter.GhostHunterJob), "mProgress", due - 0.005f);  // just before the message is due
                    bool kept = sFgjHired.Occupation.CurrentJob == sFgjJob;
                    FgjBook(sFgjJob, sFgjHole.LotCurrent, TaskId.RabbitHoleInvestigation);  // again: the game may have dropped the hand-made job since setup
                    FgjSet(sFgjHired.Occupation, typeof(Occupation), "mCurrentJobLocation", sFgjHole.LotCurrent);
                    bool current = sFgjHired.OccupationAsActiveCareer.CurrentJob == sFgjJob;
                    bool bare = Sims3.Gameplay.Utilities.Localization.HasLocalizationString("Investigation" + sFgjHole.Guid + sFgjPart);  // EA's own test
                    InteractionInstance i = FgjMake(t, sFgjHole, sFgjHired);
                    InteractionInstance.LoopData d = new InteractionInstance.LoopData();
                    d.mDeltaTime = 1f;
                    int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                    int before = c[75007];
                    ((FgjUpdateFn)FgjFn(typeof(FgjUpdateFn), i, t, "Update"))(null, d);
                    sFgjBug = c[75007] == before && !bare;
                    sFgjWhat = "the text of part " + sFgjPart + " for " + sFgjHole.Guid + " exists, message sent " + !sFgjBug + " (EA finds its short key " + bare + ", job kept since setup " + kept + ", job current " + current
                        + ", due " + due + ", progress after " + sFgjJob.GetProgress() + ")";
                    break;
                }
                case "ghostlamps":
                {
                    float dim = sFgjLamp.Intensity;
                    ((FgjVoidFn)FgjFn(typeof(FgjVoidFn), sFgjJob, typeof(GhostHunter.GhostHunterJob), "EnableSpiritLighting"))();
                    ((FgjVoidFn)FgjFn(typeof(FgjVoidFn), sFgjJob, typeof(GhostHunter.GhostHunterJob), "DisableSpiritLighting"))();
                    sFgjBug = sFgjLamp.Color != LightGameObject.LightColor.Red || sFgjLamp.Intensity != dim;
                    sFgjWhat = "a dimmed red lamp is " + sFgjLamp.Color + " after the job, still dimmed " + (sFgjLamp.Intensity == dim);
                    break;
                }
                case "ghostgone":
                {
                    Sim s = sFgjHired;
                    ((FgjVoidFn)FgjFn(typeof(FgjVoidFn), sFgjJob, typeof(GhostHunter.GhostHunterJob), "ShutDown"))();  // as when the time is up
                    sFgjBug = sFgjGhost.IsValidDescription && Relationship.Get(s.SimDescription, sFgjGhost, false) != null;
                    sFgjWhat = "the hunter keeps a relationship with the ghost that is gone " + sFgjBug + " (ghost flag " + sFgjGhost.IsGhost + ")";
                    if (sFgjBug) sFgjGhost.Dispose();
                    break;
                }
                case "ghostreactlist":
                {
                    Type t = typeof(GhostHunter).GetNestedType("ReactToAngryGhost", kFgjAll);
                    Sims3.Gameplay.Utilities.PairedListDictionary<ulong, DateAndTime> seen = (Sims3.Gameplay.Utilities.PairedListDictionary<ulong, DateAndTime>)FgjGet(null, t, "sReactionsToAngryGhosts");
                    seen[1uL] = new DateAndTime(1L);  // somebody who saw a ghost long ago
                    seen.Remove(sFgjSims[0].SimDescription.SimDescriptionId);
                    ((FgjReactFn)Delegate.CreateDelegate(typeof(FgjReactFn), t.GetMethod("ShouldReactToAngryGhost", kFgjAll)))(sFgjSims[0], true);  // bind-ok: EA's static method
                    sFgjBug = seen.ContainsKey(1uL);
                    sFgjWhat = "an old entry is still in the list " + sFgjBug;
                    seen.Remove(1uL);
                    break;
                }
            }
        }

        static string FgjRead(int part, out bool bug)
        {
            if (part == 0)
            {
                if (!sFgjWorked) throw new McpException("ghostjoblot_force: the capture has not begun yet (the hunter does " + (sFgjHired.CurrentInteraction == null ? "nothing" : sFgjHired.CurrentInteraction.GetType().Name) + ")");
                bug = !sFgjCounts;
                return "work at a second job lot counts for the job of another lot " + bug + " (the hunter does " + (sFgjHired.CurrentInteraction == null ? "nothing" : sFgjHired.CurrentInteraction.GetType().Name) + ")";
            }
            if (part == 1)
            {
                float now = (float)typeof(Sims3.Gameplay.Objects.Spawners.Spirit).GetField("kCaptureSpiritBaseLength", kFgjAll).GetValue(null);
                bug = now != sFgjWas;
                return "tuned length of a capture " + sFgjWas + ", after one capture " + now;
            }
            bug = sFgjBug;
            return sFgjWhat;
        }

        static void FgjUndo()
        {
            if (sFgjSpirit != null && !sFgjSpirit.HasBeenDestroyed) sFgjSpirit.Destroy();
            FgjFire();
            if (sFgjWas != 0f && sFgjLamp == null) typeof(Sims3.Gameplay.Objects.Spawners.Spirit).GetField("kCaptureSpiritBaseLength", kFgjAll).SetValue(null, sFgjWas);
            if (sFgjLamp != null) { LightGameObject.SetColorLight(sFgjLamp, sFgjColour == LightGameObject.LightColor.Default ? LightGameObject.LightColor.White : sFgjColour); sFgjLamp.Intensity = sFgjWas; }
            foreach (GameObject g in sFgjMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFgjMade.Clear();
            sFgjSims[0] = null; sFgjLot = null; sFgjJob = null; sFgjSpirit = null; sFgjHole = null; sFgjLamp = null; sFgjGhost = null; sFgjWas = 0f; sFgjWhat = null; sFgjBug = false; sFgjWorked = false; sFgjCounts = false;
            sFgjSet = false; sFgjBase = null;
        }
    }
}
