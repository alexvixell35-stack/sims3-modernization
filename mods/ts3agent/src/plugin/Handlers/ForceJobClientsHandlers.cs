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
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/9202 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The test Sim is an NPC without a job who becomes a stylist; undo ends the job.
    public static partial class Handlers
    {
        static void RegisterForceJobClients()
        {
            Dispatcher.Register("stylistoffer_force", delegate (Args a) { return FjkRun(a, 0); });
            Dispatcher.Register("stylistnoparent_force", delegate (Args a) { return FjkRun(a, 1); });
            Dispatcher.Register("stylistsolicit_force", delegate (Args a) { return FjkRun(a, 2); });
            Dispatcher.Register("makeoveragain_force", delegate (Args a) { return FjkRun(a, 3); });
            Dispatcher.Register("clienthold_force", delegate (Args a) { return FjkRun(a, 4); });
            Dispatcher.Register("renotraits_force", delegate (Args a) { return FjkRun(a, 5); });
            Dispatcher.Register("renodark_force", delegate (Args a) { return FjkRun(a, 6); });
            Dispatcher.Register("renoreview_force", delegate (Args a) { return FjkRun(a, 7); });
            Dispatcher.Register("selfemployedwish_force", delegate (Args a) { return FjkRun(a, 8); });
        }

        static readonly string[] kFjkSwitch = { "stylistoffer", "stylistnoparent", "stylistsolicit", "makeoveragain", "clienthold", "renotraits", "renodark", "renoreview", "selfemployedwish" };
        static readonly int[] kFjkWould = { 79120, 79123, 79126, 79129, 79132, 79135, 79138, 79141, 79144 };
        const BindingFlags kFjkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFjkBase;
        static bool sFjkSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FjkPick(params Sim[] not)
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
        static T FjkObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFjkMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFjkMade = new List<GameObject>();
        delegate void FjkVoidFn();
        static object FjkGet(object o, Type t, string f) { return t.GetField(f, kFjkAll).GetValue(o); }
        static void FjkSet(object o, Type t, string f, object v) { t.GetField(f, kFjkAll).SetValue(o, v); }
        static Delegate FjkFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFjkAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FjkMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFjkAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // An idle NPC without a job who takes this active career for the test; undo ends it.
        static Sim sFjkHired;
        static Sim FjkHire(Sims3.Gameplay.Careers.OccupationNames career, int level)
        {
            Sim s = null;
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (c != null && !c.HasBeenDestroyed && c.SimDescription.CreatedSim == c && c.InWorld && c.IsHuman && !c.IsSelectable && c.SimDescription.YoungAdultOrAbove && !c.SimDescription.Elder && !c.SimDescription.IsPregnant && !c.SimDescription.IsGhost && !c.SimDescription.IsRobot
                    && !c.SimDescription.IsMummy && c.Service == null && c.SimDescription.AssignedRole == null && c.Occupation == null && c.SimDescription.CareerManager.School == null && c.LotCurrent != null && !c.LotCurrent.IsWorldLot && c.Household != null && c.Parent == null)
                { s = c; break; }
            if (s == null) throw new McpException("no idle NPC without a job on a lot");
            s.InteractionQueue.CancelAllInteractions();
            Sims3.Gameplay.Careers.CareerLocation at = null;
            if (Sims3.Gameplay.Careers.Occupation.GetOccupationType(career) == Sims3.Gameplay.Careers.OccupationType.Rabbithole)
            {
                at = Sims3.Gameplay.Careers.Career.FindClosestCareerLocation(s, career);
                if (at == null) throw new McpException("this town has no place of work for " + career);
            }
            if (!s.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(career, at, false, true)) || s.Occupation == null || s.Occupation.Guid != career) throw new McpException("the game refused the career " + career);
            sFjkHired = s;
            for (int i = 1; i < level && s.Occupation.Level < level; i++) s.Occupation.PromoteSim();
            return s;
        }

        static void FjkFire()
        {
            Sim s = sFjkHired;
            sFjkHired = null;
            if (s == null || s.HasBeenDestroyed || s.Occupation == null) return;
            s.InteractionQueue.CancelAllInteractions();
            FjkSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mJobs", null);  // made by hand for the test
            FjkSet(s.Occupation, typeof(Sims3.Gameplay.Careers.Occupation), "mCurrentJobLocation", null);
            s.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
        }

        // Books a job of the hired Sim by hand; with a task it counts as set up.
        static void FjkBook(Sims3.Gameplay.Careers.Job job, Lot lot, params Sims3.Gameplay.Careers.TaskId[] tasks)
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FjkGet(sFjkHired.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FjkSet(sFjkHired.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            if (tasks.Length == 0) return;
            FjkSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FjkSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
        }
        // An adult of the player's household has this career for the test; undo gives back what that Sim had.
        static Sims3.Gameplay.Careers.Occupation sFjkLent, sFjkHad;
        static Sim FjkLend(Sims3.Gameplay.Careers.OccupationNames career)
        {
            Sims3.Gameplay.Careers.Occupation o = Sims3.Gameplay.Careers.CareerManager.GetStaticOccupation(career);
            if (o == null) throw new McpException("the career " + career + " is not in this game");
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (!s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsVisuallyPregnant) continue;
                sFjkHad = s.Occupation;
                sFjkLent = o.Clone();
                sFjkLent.OwnerDescription = s.SimDescription;
                Sims3.Gameplay.Careers.Career c = sFjkLent as Sims3.Gameplay.Careers.Career;
                if (c != null) FjkSet(c, typeof(Sims3.Gameplay.Careers.Career), "mCurLevel", c.CareerLevels["Base"][1]);
                FjkSet(s.CareerManager, typeof(Sims3.Gameplay.Careers.CareerManager), "mJob", sFjkLent);
                return s;
            }
            throw new McpException("the household has no adult");
        }

        static void FjkUnlend()
        {
            Sims3.Gameplay.Careers.Occupation o = sFjkLent;
            sFjkLent = null;
            if (o == null) return;
            Type t = typeof(Sims3.Gameplay.Careers.Occupation);
            Sims3.Gameplay.EventSystem.EventListener l = FjkGet(o, t, "mTaskEventListener") as Sims3.Gameplay.EventSystem.EventListener;
            if (l != null) Sims3.Gameplay.EventSystem.EventTracker.RemoveListener(l);
            FjkSet(o, t, "mCurrentJobLocation", null);
            FjkSet(o, t, "mJobs", null);
            foreach (string f in new string[] { "mRegularWorkDayGoToWorkHandle", "mRegularWorkDayTwoHoursBeforeStartHandle", "mRegularWorkDayStartHandle", "mRegularWorkDayEndHandle" }) Sims3.Gameplay.Utilities.AlarmManager.Global.RemoveAlarm((Sims3.Gameplay.Utilities.AlarmHandle)FjkGet(o, t, f));
            FjkSet(o.OwnerDescription.CareerManager, typeof(Sims3.Gameplay.Careers.CareerManager), "mJob", sFjkHad);
            sFjkHad = null;
        }

        // A job made by hand on this lot; it is on the map, and with a task it counts as set up.
        static readonly List<Sims3.Gameplay.Careers.Job> sFjkJobs = new List<Sims3.Gameplay.Careers.Job>();
        static Sims3.Gameplay.Careers.JobCreationSpec FjkSpec(Sims3.Gameplay.Careers.Occupation o, Sims3.Gameplay.Careers.OccupationNames data, Sims3.Gameplay.Careers.JobId id, Lot lot)
        {
            Sims3.Gameplay.Careers.JobCreationSpec spec = new Sims3.Gameplay.Careers.JobCreationSpec(data, id);
            spec.mOccupation = o;
            spec.mLot = lot;
            spec.mHoursAvailable = 4;
            return spec;
        }

        static T FjkPut<T>(T job, Lot lot, bool visible, params Sims3.Gameplay.Careers.TaskId[] tasks) where T : Sims3.Gameplay.Careers.Job
        {
            Type o = typeof(Sims3.Gameplay.Careers.Occupation), j = typeof(Sims3.Gameplay.Careers.Job);
            Dictionary<Lot, Sims3.Gameplay.Careers.Job> jobs = (Dictionary<Lot, Sims3.Gameplay.Careers.Job>)FjkGet(job.Occupation, o, "mJobs");
            if (jobs == null) { jobs = new Dictionary<Lot, Sims3.Gameplay.Careers.Job>(); FjkSet(job.Occupation, o, "mJobs", jobs); }
            jobs[lot] = job;
            sFjkJobs.Add(job);
            FjkSet(job, j, "bMapTagEnabled", visible);
            FjkSet(job, j, "bMapTagFirstEnabled", visible);
            if (tasks.Length == 0) return job;
            FjkSet(job, j, "mTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            FjkSet(job, j, "mPendingTasks", new List<Sims3.Gameplay.Careers.TaskId>(tasks));
            return job;
        }

        static bool FjkVisible(Sims3.Gameplay.Careers.Job job) { return (bool)FjkGet(job, typeof(Sims3.Gameplay.Careers.Job), "bMapTagEnabled"); }

        static void FjkDropJobs()
        {
            Type j = typeof(Sims3.Gameplay.Careers.Job);
            foreach (Sims3.Gameplay.Careers.Job job in sFjkJobs)
            {
                Sims3.Gameplay.Utilities.AlarmManager.Global.RemoveAlarm((Sims3.Gameplay.Utilities.AlarmHandle)FjkGet(job, j, "mTimeoutAlarmHandle"));
                job.CloseNewJobNotification();
            }
            sFjkJobs.Clear();
        }

        static Lot FjkLot(bool home, params Lot[] not)
        {
            foreach (Lot l in LotManager.AllLots)
                if (!l.IsWorldLot && Array.IndexOf(not, l) < 0 && l.GetSimsCount() == 0 && (home ? l.IsResidentialLot && l.Household != null && !l.Household.IsActive : l.IsCommunityLot)) return l;
            throw new McpException(home ? "no empty home of another household" : "no empty community lot");
        }

        // The messages on the screen right now.
        static int FjkNotes()
        {
            System.Collections.IDictionary d = FjkGet(Sims3.UI.NotificationManager.Instance, typeof(Sims3.UI.NotificationManager), "mNotifications") as System.Collections.IDictionary;
            int n = 0;
            foreach (System.Collections.ICollection c in d.Values) n += c.Count;
            return n;
        }
        delegate bool TraitTestFn(TraitNames t);
        delegate bool FjkBoolFn();
        static readonly Sim[] sFjkSims = new Sim[1];
        static Job sFjkJob;
        static object sFjkNote;
        static Trait sFjkTrait;
        static InteriorDesigner.Renovation sFjkPlan;
        static bool sFjkBug;
        static string sFjkWhat;

        static Stylist.Makeover FjkMakeover(Sim s, JobId id, Lot lot, SimDescription client)
        {
            Type t = typeof(Stylist).GetNestedType("MakeoverCreationSpec", kFjkAll);
            JobCreationSpec spec = (JobCreationSpec)t.GetConstructor(kFjkAll, null, new Type[] { typeof(Stylist), typeof(JobId) }, null).Invoke(new object[] { s.Occupation, id });
            spec.mLot = lot;
            spec.mJobDestinationType = spec.JobStaticData.DestinationType;  // as in EA's TryCreateJobForCustomer; without it EA's trip has no destination
            spec.mHoursAvailable = 4;
            FjkSet(spec, t, "Client", client);
            return (Stylist.Makeover)typeof(Stylist.Makeover).GetConstructor(kFjkAll, null, new Type[] { t }, null).Invoke(new object[] { spec });
        }

        // EA's trip to a makeover that is set up, with the stylist counted as on the client's lot already: Run gives an order and does
        // not walk, and on that lot a refused order does not end it. EA's checks are asked first, in EA's order, so that a refusal has a name.
        static void FjkGo(GoToOccupationJobLocation go, Stylist.Makeover job)
        {
            const string no = "makeoveragain_force: EA's trip to the job was refused: ";
            Occupation o = sFjkHired.Occupation;
            Type occ = typeof(Occupation);
            GoToOccupationJobLocation.Definition d = go.InteractionDefinition as GoToOccupationJobLocation.Definition;
            if (d == null || d.GetJobForLot(sFjkHired, go.GetInteractionParameters()) != job) throw new McpException(no + "GetJobForLot does not find the job on its lot");
            InteractionDefinition visit;
            GameObject target;
            job.GetInteractionDefinitionAndTargetToGoToWork(out visit, out target);
            if (visit == null || target == null) throw new McpException(no + "GetInteractionDefinitionAndTargetToGoToWork gives no order or no target");
            Lot lot = target as Lot;
            if (lot == null) throw new McpException(no + "its target is a " + target.GetType().Name + ", not a lot");
            FieldInfo at = typeof(GameObject).GetField("mLotCurrent", kFjkAll);
            object was = at.GetValue(sFjkHired), cooldown = FjkGet(null, occ, "sJobCooldownList");
            Lot place = (Lot)FjkGet(o, occ, "mCurrentJobLocation");
            try
            {
                at.SetValue(sFjkHired, lot);
                FjkSet(null, occ, "sJobCooldownList", Activator.CreateInstance(cooldown.GetType(), new object[] { 200, false }));  // the test leaves no entry
                if (sFjkHired.LotCurrent != lot) throw new McpException("makeoveragain_force: the stylist does not count as on the client's lot");
                if (!Stylist.Makeover.IsValidMakeoverTargetForJob(job.MakeoverTarget, sFjkHired, job.Id, lot)) throw new McpException("makeoveragain_force: IsValidMakeoverTargetForJob refuses the client now");
                if (!((FjkBoolFn)FjkFn(typeof(FjkBoolFn), go, typeof(GoToOccupationJobLocation), "Run"))())
                    throw new McpException(no + "the only check left is ITakeSimToWorkLocation, for " + visit.GetType().FullName);
            }
            finally
            {
                sFjkHired.InteractionQueue.CancelAllInteractions();
                if (place == null) o.SetCurrentJobLocation(null);  // takes EA's listeners off again
                FjkSet(null, occ, "sJobCooldownList", cooldown);
                at.SetValue(sFjkHired, was);
            }
        }

        static object FjkRun(Args a, int part)
        {
            RequireLive();
            string sw = kFjkSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FjkUndo(); sFjkSet = true; FjkSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFjkSet; FjkUndo(); return r; }
            if (!sFjkSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 79146) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFjkBase = (int[])c.Clone(); FjkTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFjkBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFjkWould[part];
            int would = c[ws] - sFjkBase[ws], fixd = c[ws + 1] - sFjkBase[ws + 1], err = c[ws + 2] - sFjkBase[ws + 2];
            bool bug;
            string detail = FjkRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FjkSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFjkSwitch[part];
            switch (sw)
            {
                case "stylistoffer":
                {
                    Sim s = FjkHire(OccupationNames.Stylist, 1), client = null;
                    foreach (Sim h in Household.ActiveHousehold.Sims) client = h;  // a played Sim is no valid client, like one at school or in a towel
                    Lot l = FjkLot(true);
                    sFjkJob = FjkPut(FjkMakeover(s, JobId.StylistHairstyle, l, client.SimDescription), l, true);
                    break;
                }
                case "stylistnoparent":
                {
                    Type t = typeof(Stylist).GetNestedType("MakeoverCreationSpec", kFjkAll);
                    sFjkNote = t.GetConstructor(kFjkAll, null, new Type[] { typeof(JobId), typeof(ulong) }, null).Invoke(new object[] { JobId.StylistFamilyMovedToTown, FjkLot(true).LotId });
                    ((System.Collections.IList)FjkGet(null, typeof(Stylist), "sPendingJobData")).Add(sFjkNote);  // a family whose child has no parent in town
                    break;
                }
                case "stylistsolicit":
                {
                    Sim s = FjkHire(OccupationNames.Stylist, 3);
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (o.IsNPC && o.IsHuman && o.InWorld && o != s && o.LotHome == null && o.Household != null && o.SimDescription.YoungAdultOrAbove && !o.IsPerformingAService && o.SimDescription.AssignedRole == null && !o.SimDescription.IsGhost && !o.SimDescription.IsPregnant && o.Parent == null) { sFjkSims[0] = o; break; }
                    if (sFjkSims[0] == null) throw new McpException("stylistsolicit_force: nobody without a home in town");
                    break;
                }
                case "makeoveragain":
                    break;  // all in the trigger, in one command: the hired Sim may leave town between two commands
                case "renotraits":
                {
                    TraitTestFn counts = (TraitTestFn)FjkFn(typeof(TraitTestFn), null, typeof(InteriorDesigner.Renovation), "TraitHasModifier");
                    Sim a = FjkPick(), b = FjkPick(a), c = null;
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (c != null || o == a || o == b || !o.IsHuman || !o.IsNPC) continue;
                        foreach (Trait t in o.TraitManager.List) if (t.IsVisible && counts(t.Guid) && !Relationship.Get(a, o, true).KnownTraitsContains(o.SimDescription, (ulong)t.Guid)) { c = o; sFjkTrait = t; }
                    }
                    if (c == null) throw new McpException("renotraits_force: nobody has a trait that counts for a renovation");
                    Relationship.Get(a, c, true).InformationAbout(c).LearnTrait(sFjkTrait, a.SimDescription, c.SimDescription, false, false);
                    sFjkPlan = (InteriorDesigner.Renovation)typeof(InteriorDesigner.Renovation).GetConstructor(kFjkAll, null, Type.EmptyTypes, null).Invoke(null);
                    FjkSet(sFjkPlan, typeof(InteriorDesigner.Renovation), "mSim", a);
                    FjkSet(sFjkPlan, typeof(InteriorDesigner.Renovation), "mPrimaryClient", b);
                    FjkSet(sFjkPlan, typeof(InteriorDesigner.Renovation), "mSecondaryClient", c);
                    break;
                }
            }
        }

        static void FjkTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFjkSwitch[part];
            switch (sw)
            {
                case "stylistoffer":
                {
                    sFjkJob.FinishDayAtWork();  // the end of the shift
                    sFjkBug = FjkVisible(sFjkJob);
                    sFjkWhat = "the offer stays on after the shift and can come back at night " + sFjkBug;
                    break;
                }
                case "stylistnoparent":
                {
                    Type t = typeof(Stylist).GetNestedType("StylistEventListener", kFjkAll);
                    try { ((FjkVoidFn)FjkFn(typeof(FjkVoidFn), null, t, "PrunePendingJobData"))(); } catch (NullReferenceException) { sFjkBug = true; }
                    sFjkWhat = "looking through the noted jobs ended with a script error " + sFjkBug;
                    break;
                }
                case "stylistsolicit":
                {
                    // SIMULATED: she counts as on a lived-in lot, the two as well enough acquainted (EA asks strangers never) and no job as done lately.
                    FieldInfo at = typeof(GameObject).GetField("mLotCurrent", kFjkAll);
                    object was = at.GetValue(sFjkSims[0]), cooldown = FjkGet(null, typeof(Occupation), "sJobCooldownList");
                    object ltr = FjkGet(null, typeof(Styling), "kLtrThresholdForMakeover"), stc = FjkGet(null, typeof(Styling), "kStcThresholdForMakeover");
                    Stylist job = (Stylist)sFjkHired.Occupation;
                    Lot l = FjkLot(true, sFjkHired.LotHome);
                    try
                    {
                        at.SetValue(sFjkSims[0], l);
                        FjkSet(null, typeof(Occupation), "sJobCooldownList", Activator.CreateInstance(cooldown.GetType(), new object[] { 200, false }));
                        FjkSet(null, typeof(Styling), "kLtrThresholdForMakeover", -1000f);
                        FjkSet(null, typeof(Styling), "kStcThresholdForMakeover", -1000f);
                        if (sFjkSims[0].LotCurrent != l) throw new McpException("stylistsolicit_force: the client does not count as on the lot");
                        if (job.Level < Stylist.FreestyleMakeoverUnlockJobLevel) throw new McpException("stylistsolicit_force: the stylist has only level " + job.Level);
                        if (!Styling.CanSimReceiveMakeover(sFjkSims[0], sFjkHired, false)) throw new McpException("stylistsolicit_force: CanSimReceiveMakeover refuses this client");
                        sFjkBug = job.CanCreateRandomJobForCustomer(sFjkSims[0]);
                    }
                    finally
                    {
                        FjkSet(null, typeof(Styling), "kStcThresholdForMakeover", stc);
                        FjkSet(null, typeof(Styling), "kLtrThresholdForMakeover", ltr);
                        FjkSet(null, typeof(Occupation), "sJobCooldownList", cooldown);
                        at.SetValue(sFjkSims[0], was);
                    }
                    sFjkWhat = "somebody without a home can be asked for a job " + sFjkBug;
                    break;
                }
                case "makeoveragain":
                {
                    Sim s = FjkHire(OccupationNames.Stylist, 3);
                    Lot l = null;
                    foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (o == null || o == s || o.HasBeenDestroyed || o.SimDescription == null || o.SimDescription.CreatedSim != o || o.LotHome == null || !o.LotHome.IsResidentialLot || !Stylist.Makeover.IsValidMakeoverTargetForJob(o, s, JobId.StylistHairstyle, o.LotHome)) continue;
                        sFjkSims[0] = o; l = o.LotHome;
                        break;
                    }
                    if (l == null) throw new McpException("makeoveragain_force: nobody in town is a valid client");
                    sFjkJob = FjkPut(FjkMakeover(s, JobId.StylistHairstyle, l, sFjkSims[0].SimDescription), l, true, TaskId.Hairstyle);  // begun yesterday
                    // SIMULATED: the meeting ends as in EA's wait of the client after the shift, then EA's Run of the trip is called (FjkGo); nobody walks.
                    Type mk = typeof(Stylist.Makeover);
                    Situation old = Stylist.MakeoverSituation.CreateMakeoverSituation((Stylist.Makeover)sFjkJob);
                    FjkSet(sFjkJob, mk, "mMakeoverSituation", old);
                    old.Child.Exit();
                    if (!old.SituationExited || !sFjkJob.HasBeenSetup) throw new McpException("makeoveragain_force: the meeting did not end, or the job went with it");
                    GoToOccupationJobLocation go = sFjkHired.Occupation.CreateGoToActiveCareerJobInteraction(sFjkJob) as GoToOccupationJobLocation;
                    if (go == null) throw new McpException("makeoveragain_force: the game gives no trip to this job");
                    FjkGo(go, (Stylist.Makeover)sFjkJob);
                    Situation meet = FjkGet(sFjkJob, mk, "mMakeoverSituation") as Situation;
                    sFjkBug = meet == null || meet.SituationExited;
                    if (!sFjkBug) meet.Exit();  // before its first look at the client
                    sFjkWhat = "the stylist goes to a client who has not been told " + sFjkBug;
                    break;
                }
                case "clienthold":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "renotraits":
                {
                    bool there = false;
                    foreach (object t in sFjkPlan.GetKnownTraits()) there |= ReferenceEquals(t, sFjkTrait);
                    sFjkBug = !there;
                    sFjkWhat = "a trait the architect has learned is not in the panel " + sFjkBug;
                    break;
                }
                case "renodark":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "renoreview":
                {
                    throw new McpException("no forced repro");
                    break;
                }
                case "selfemployedwish":
                {
                    throw new McpException("no forced repro");
                    break;
                }
            }
        }

        static string FjkRead(int part, out bool bug)
        {
            bug = sFjkBug;
            return sFjkWhat;
        }

        static void FjkUndo()
        {
            if (sFjkNote != null) ((System.Collections.IList)FjkGet(null, typeof(Stylist), "sPendingJobData")).Remove(sFjkNote);
            if (sFjkJob != null)
            {
                Situation meet = FjkGet(sFjkJob, typeof(Stylist.Makeover), "mMakeoverSituation") as Situation;
                if (meet != null && !meet.SituationExited) meet.Exit();
            }
            FjkDropJobs();
            FjkFire();
            sFjkSims[0] = null; sFjkJob = null; sFjkNote = null; sFjkTrait = null; sFjkPlan = null; sFjkWhat = null; sFjkBug = false;
            sFjkSet = false; sFjkBase = null;
        }
    }
}
