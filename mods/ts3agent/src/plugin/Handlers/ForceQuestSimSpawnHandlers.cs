using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros of questsimspawn (docs/12395) without a trip. A quest step of the tables gets the line "a Sim in role X is here"; the role's
    // Sim is a description made here, without a body, in a role type nobody has in this town. Then EA's chained add or EA's import is called.
    // questsimspawn_force op run, case before | shift | empty | gone | dead;  op read (poll until done);  op undo.
    //   before / shift: his Sim before / in the role's hours. empty: every Sim of one role type of the town loses the job for the test.
    //   gone: an import whose target exists no more, the quest asks for the role. dead: control, the quest asked for this one dead Sim.
    // op run also gives the fix its turn and reads the answer in the same task (not for empty: that one waits for EA's role task).
    // op run and hold start a task and answer at once; op wait: done, failed (setup, or the step it stopped at).
    // op hold: for the save test, two quests: one step waits, one next step was given and cancelled. op replant: the lines again after the load.
    // op held: who waits. "setup:" says nothing about the fix.
    public static partial class Handlers
    {
        static void RegisterForceQuestSimSpawn() { Dispatcher.Register("questsimspawn_force", QsfForce); }

        class QsfWas { public Opportunity.OpportunitySharedData Data; public ArrayList List; public OpportunityTargetTypes Type; public string Target; }
        class QsfPicked { public Opportunity Prev, Step; public OpportunityNames Last; }
        class QsfJob { public SimDescription Sim; public IRoleGiver Giver; public Role.RoleType Type; }
        static readonly List<QsfWas> sQsfWas = new List<QsfWas>();
        static readonly List<QsfJob> sQsfJobs = new List<QsfJob>();
        static readonly List<QsfPicked> sQsfPicks = new List<QsfPicked>();  // [0] the step under test, [1] the cancelled one of the save test
        static SimDescription sQsfMade;
        static int[] sQsfBase;
        static string sQsfCase;
        static Role.RoleType sQsfType;
        static int sQsfDropped;
        const int kQsf = 119456;

        static Type QsfFixes()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes", false); if (t != null) return t; }
            throw new McpException("setup: ts3fixes is not loaded");
        }

        static FieldInfo QsfField(string name) { return QsfFixes().GetField(name, BindingFlags.NonPublic | BindingFlags.Static); }

        // The waiting steps of the fix; drop: this one is taken off.
        static bool QsfWaits(OpportunityNames guid, bool drop)
        {
            FieldInfo f = QsfField("sQswHeld");
            IList l = f == null ? null : f.GetValue(null) as IList;
            if (l == null) throw new McpException("setup: the fix's list of waiting steps was not found");
            bool found = false;
            for (int i = l.Count - 1; i >= 0; i--)
            {
                if ((OpportunityNames)l[i].GetType().GetField("Next").GetValue(l[i]) != guid) continue;
                found = true;
                if (drop) l.RemoveAt(i);
            }
            return found;
        }

        static void QsfPlant(Opportunity o, object line)
        {
            QsfWas w = new QsfWas(); w.Data = o.SharedData; w.List = w.Data.mRequirementList; w.Type = w.Data.mTargetType; w.Target = w.Data.mTargetData;
            sQsfWas.Add(w);
            w.Data.mRequirementList = QckOnly(line);
        }

        static void QsfPutBack() { QsfPutBack(0); }
        static void QsfPutBack(int from)
        {
            for (int i = sQsfWas.Count - 1; i >= from; i--) { QsfWas w = sQsfWas[i]; w.Data.mRequirementList = w.List; w.Data.mTargetType = w.Type; w.Data.mTargetData = w.Target; sQsfWas.RemoveAt(i); }
        }

        static object QsfLine(Role.RoleType t)
        {
            Opportunity.OpportunitySharedData.RequirementInfo r = new Opportunity.OpportunitySharedData.RequirementInfo();
            r.mType = RequirementType.WorldHasSimInRole; r.mGuid = (ulong)t;
            return r;
        }

        // A finished step and its next one, free of world, target and source, that this Sim could take. once: EA gives the finished step once.
        static QsfPicked QsfPick(Sim me, bool once)
        {
            OpportunityManager m = me.OpportunityManager; OpportunityHistory hist = me.SimDescription.OpportunityHistory;
            Dictionary<string, int> why = new Dictionary<string, int>();
            QtjStep("pick a quest");
            foreach (OpportunityNames g in Enum.GetValues(typeof(OpportunityNames)))
            {
                Opportunity p = OpportunityManager.GetStaticOpportunity(g);
                Opportunity s = p == null ? null : OpportunityManager.GetStaticOpportunity(p.SharedData.mCompletionTriggerOpportunity);
                if (p == null) continue;
                if (s == null || s == p) { QtjNo(why, "no next step"); continue; }
                if (p.OpportunityCategory != s.OpportunityCategory || !QckPlain(s)) { QtjNo(why, "next step in another slot, bound to a world or a finished-before test"); continue; }
                if (s.SetupObjectType != OpportunityObjectTypes.Undefined || s.SharedData.mSourceType != OpportunityTargetTypes.Undefined || s.SharedData.mTargetType != OpportunityTargetTypes.Undefined) { QtjNo(why, "needs a source, target or object"); continue; }
                if (m.GetActiveOpportunity(s.OpportunityCategory) != null || hist.HasCurrentOpportunity(s.OpportunityCategory)) { QtjNo(why, "slot taken"); continue; }
                if (hist.HasCompletedOpportunity(me, p.Guid) || hist.HasCompletedOpportunity(me, s.Guid)) { QtjNo(why, "done before"); continue; }
                if (hist.HasRejectedOpportunity(s.Guid)) { QtjNo(why, "rejected before"); continue; }
                if (sQsfPicks.Count > 0 && sQsfPicks[0].Step.OpportunityCategory == s.OpportunityCategory) { QtjNo(why, "same slot as the first quest"); continue; }
                if (once && ((p.RepeatLevel != Repeatability.Never && p.RepeatLevel != Repeatability.OncePerHousehold) || p.SharedData.mCompletionWinChance < 100)) { QtjNo(why, "repeatable or not sure to be won"); continue; }
                int planted = sQsfWas.Count;
                int n = 0;
                for (Opportunity o = s; o != null && n < 40; o = OpportunityManager.GetStaticOpportunity(o.SharedData.mCompletionTriggerOpportunity), n++) QsfPlant(o, null);
                if (n >= 40 || !s.IsAvailable(me)) { QsfPutBack(planted); QtjNo(why, "not available to this Sim"); continue; }
                QsfPicked r = new QsfPicked(); r.Prev = p; r.Step = s; r.Last = hist.GetLastOpportunity(s.OpportunityCategory);
                sQsfPicks.Add(r);
                return r;
            }
            throw QtjNone(why);
        }

        static readonly FieldInfo sQsfFrom = typeof(RoleData).GetField("mStartTime", BindingFlags.Instance | BindingFlags.NonPublic), sQsfTo = typeof(RoleData).GetField("mEndTime", BindingFlags.Instance | BindingFlags.NonPublic);
        static RoleData sQsfHours;  // the role type whose hours the test has set
        static object sQsfWasFrom, sQsfWasTo;

        static void QsfHoursBack()
        {
            if (sQsfHours == null) return;
            sQsfFrom.SetValue(sQsfHours, sQsfWasFrom);
            sQsfTo.SetValue(sQsfHours, sQsfWasTo);
            sQsfHours = null; sQsfWasFrom = sQsfWasTo = null;
        }

        // A role type nobody has in this town. Its hours are set for the test, until the undo: from an hour ago (shift 1) or in six hours (0),
        // for six hours. The clock stays, so the shops of the town stay as they are.
        static void QsfRole(int shift)
        {
            if (sQsfFrom == null || sQsfTo == null) throw new McpException("setup: the hours of EA's role data were not found");
            Dictionary<string, int> why = new Dictionary<string, int>();
            foreach (Role.RoleType t in Role.RoleTypes)
            {
                if (t == Role.RoleType.None || t == Role.RoleType.LocationMerchant) continue;
                List<Role> have = RoleManager.GetRolesOfType(t);
                if (have != null && have.Count > 0) { QtjNo(why, "somebody has it"); continue; }
                RoleData d = RoleData.GetDataForCurrentWorld(t, true);
                if (d == null) { QtjNo(why, "no data"); continue; }
                if (d.FillRoleFrom == Role.RoleFillFrom.CustomCreatedSim || (d.AvailableAgeSpecies & CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags(CASAgeGenderFlags.Adult | CASAgeGenderFlags.Human)) == 0) { QtjNo(why, "not for a grown human"); continue; }
                if (d.FillRoleFrom == Role.RoleFillFrom.PeopleWhoDontLiveInThisWorld) { QtjNo(why, "for people from another world"); continue; }  // EA's quests never find these, see QsfMake
                if (d.Number > 1) { QtjNo(why, "EA would hire more"); continue; }  // more than the one of the test
                bool given = false;
                foreach (IRoleGiver g in Sims3.Gameplay.Queries.GetObjects<IRoleGiver>()) if (g.RoleType == t) { given = true; break; }
                if (given) { QtjNo(why, "an object gives it"); continue; }  // EA would fill it itself
                float now = SimClock.HoursPassedOfDay, from = (now + (shift == 1 ? 23f : 6f)) % 24f;
                sQsfHours = d; sQsfWasFrom = sQsfFrom.GetValue(d); sQsfWasTo = sQsfTo.GetValue(d);
                sQsfFrom.SetValue(d, new float[] { from });
                sQsfTo.SetValue(d, new float[] { (from + 6f) % 24f });
                if (d.IsValidTimeForRole() != (shift == 1)) throw new McpException("setup: the hours set for the role " + t + " do not hold");
                sQsfType = t;
                return;
            }
            string no = "";
            foreach (KeyValuePair<string, int> k in why) no += (no.Length > 0 ? ", " : "") + k.Key + " " + k.Value;
            throw new McpException("setup: no free role type; refused: " + no);
        }

        static void QsfMake(bool role)
        {
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.Adult; spec.Normalize();
            sQsfMade = spec.Instantiate();
            if (sQsfMade == null) throw new McpException("setup: no Sim description could be made");
            // EA's role task (RoleManager.UpdateAndGetRolesThatNeedPeople) takes the role from everyone who fails EA's test for role Sims; the
            // service household fails it, the tourists' household does not. His home world is this one, as for every role EA's quests ask for (all
            // are filled with residents or townies): EA's question for a role Sim (SocialComponent.FindSimOfRelationshipType) leaves out everybody from another world.
            if (Household.TouristHousehold == null) throw new McpException("setup: no household of the tourists");
            Household.TouristHousehold.Add(sQsfMade);
            sQsfMade.HomeWorld = GameUtils.GetCurrentWorld();  // Add gives him the home world of the first one in it
            sQsfMade.Contactable = true;
            MiniSimDescription.AddMiniSim(sQsfMade);
            if (sQsfMade.CreatedSim != null) throw new McpException("setup: the made Sim has a body already");
            if (role && !Role.IsSimGoodForRole(sQsfMade, RoleData.GetDataForCurrentWorld(sQsfType, true), null)) throw new McpException("setup: EA would not keep the made Sim in the role " + sQsfType);
            if (role) RoleManager.sRoleManager.AddRole(new Role(RoleData.GetDataForCurrentWorld(sQsfType, true), sQsfMade, null));
        }

        // Every Sim of the role type with the fewest Sims in the town, in its hours, loses the job.
        static void QsfEmpty()
        {
            List<Role> best = null;
            foreach (Role.RoleType t in Role.RoleTypes)
            {
                List<Role> l = RoleManager.GetRolesOfType(t);
                if (l.Count == 0 || (best != null && l.Count >= best.Count)) continue;
                bool ok = true;
                foreach (Role r in l)
                {
                    IRoleGiver g = r.RoleGivingObject;
                    IRoleGiverExtended x = g as IRoleGiverExtended;
                    bool open = r.Data != null && r.Data.IsValidTimeForRole();
                    if (x != null) { float from, to; x.GetRoleTimes(out from, out to); open = SimClock.IsTimeBetweenTimes(from, to); }
                    if (g == null || !g.InWorld || g.LotCurrent == null || !g.LotCurrent.IsCommunityLot || !open || r.SimInRole == null || r.SimInRole.SimDescription.Household == Household.ActiveHousehold) { ok = false; break; }
                }
                if (ok) best = new List<Role>(l);
            }
            if (best == null) throw new McpException("setup: no role in this town whose Sims are all at work in open shops now");
            sQsfType = best[0].Type;
            foreach (Role r in best)
            {
                QsfJob j = new QsfJob(); j.Sim = r.SimInRole.SimDescription; j.Giver = r.RoleGivingObject; j.Type = r.Type;
                sQsfJobs.Add(j);
                r.RemoveSimFromRole();
            }
        }

        static void QsfRehire()
        {
            MethodInfo make = typeof(Role).GetMethod("CreateRole", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            foreach (QsfJob j in sQsfJobs)
            {
                Role now = j.Giver.CurrentRole;
                if (now != null && j.Sim.AssignedRole == now) continue;
                if (now != null) now.RemoveSimFromRole();
                if (j.Sim.AssignedRole != null || make == null) continue;
                Role r = make.Invoke(null, new object[] { RoleData.GetDataForCurrentWorld(j.Type, true), j.Sim, j.Giver }) as Role;
                if (r == null) continue;
                RoleManager.sRoleManager.AddRole(r);
                j.Giver.CurrentRole = r;
            }
            sQsfJobs.Clear();
        }

        static void QsfUndo(Sim me)
        {
            if (me != null && me.OpportunityManager != null)
                foreach (QsfPicked p in sQsfPicks)
                {
                    OpportunityHistory hist = me.SimDescription.OpportunityHistory;
                    QsfWaits(p.Step.Guid, true);
                    me.OpportunityManager.CancelOpportunity(p.Step.Guid);  // also takes the import's entry out of the history
                    hist.SetLastOpportunityGiven(p.Last, p.Step.OpportunityCategory);
                    hist.DEBUG_ForceNotCompleteOpportunity(p.Prev.Guid);
                }
            sQsfPicks.Clear();
            QtjGiveBack(me);
            QsfPutBack();
            QsfRehire();
            SimDescription d = sQsfMade; sQsfMade = null;
            if (d != null && d.AssignedRole != null) d.AssignedRole.RemoveSimFromRole();
            QsfHoursBack();
            if (d == null) return;
            if (d.CreatedSim != null) d.CreatedSim.Destroy();
            ulong id = d.SimDescriptionId;
            if (d.Household != null) d.Household.Remove(d);
            d.Dispose(true, false, true);
            if (MiniSimDescription.Find(id) != null) MiniSimDescription.RemoveMSD(id);
        }

        static bool QsfChain(Sim me, QsfPicked p)
        {
            QtjStep("SetLastOpportunityGiven");
            me.SimDescription.OpportunityHistory.SetLastOpportunityGiven(p.Prev.Guid, p.Step.OpportunityCategory);  // as after the finished step
            List<OpportunityNames> chain = new List<OpportunityNames>(); chain.Add(p.Prev.Guid);
            Opportunity added;
            QtjStep("AddOpportunityNow " + p.Step.Guid);
            return me.OpportunityManager.AddOpportunityNow(p.Step.Guid, null, null, chain, false, out added);
        }

        // EA's import as TravelFixup calls it, with a target object id that finds nothing.
        static void QsfImport(Sim me, Opportunity step, ulong targetDesc)
        {
            OpportunityHistory hist = me.SimDescription.OpportunityHistory;
            hist.AddCurrentOpportunity(step.OpportunityCategory, step.Guid, 0UL, targetDesc, new List<OpportunityNames>(), new List<int>(), "", "", "");
            OpportunityHistory.OpportunityExportInfo info = hist.GetCurrentOpportunity(step.OpportunityCategory);
            info.OriginalTarget.WorldId = info.OriginalSource.WorldId = info.WorldStartedIn = GameUtils.GetCurrentWorld();
            info.OriginalTarget.ObjectId = new ObjectGuid(kVifStaleId);
            info.OriginalSource.ObjectId = me.ObjectId;
            OpportunityManager.OpportunityPropagateInfo target = new OpportunityManager.OpportunityPropagateInfo(null, null, OpportunityTargetTypes.Sim, MiniSimDescription.Find(targetDesc), info.OriginalTarget);
            IList removed = VifRemoved(me.OpportunityManager);
            int before = removed.Count;
            QtjStep("AddOpportunityFromTravel " + step.Guid);
            me.OpportunityManager.AddOpportunityFromTravel(info, step.Guid, null, target, info.Chain, false);
            sQsfDropped = removed.Count - before;
            while (removed.Count > before) removed.RemoveAt(removed.Count - 1);  // no notice later
        }

        static object QsfForce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Sim me = Sim.ActiveActor;
            if (op == "undo") { QtjStop(); QsfUndo(me); return QckLine("undone"); }
            if (me == null || me.OpportunityManager == null) throw new McpException("setup: no played Sim");
            if (op == "run" || op == "hold")
            {
                QtjStop();
                QsfUndo(me);
                sQsfCase = op == "hold" ? "save" : a.Str("case", "before"); sQsfDropped = 0;
                return QtjStart("questsimspawn force " + sQsfCase, delegate
                {
                    sQsfDone = null;
                    QsfRun(me);  // no undo in a catch here: the game's Mono loses the exception (docs/8100). op undo puts everything back
                    if (sQsfCase != "save" && sQsfCase != "empty") { QsfTries(me); sQsfDone = QsfTake(me); }
                    return "questsimspawn force: " + sQsfCase + ", " + sQsfPicks[0].Prev.Guid + " -> " + sQsfPicks[0].Step.Guid + ", role " + sQsfType;
                });
            }
            Dictionary<string, object> job = QtjRead();
            if (op == "wait") { if (job == null) throw new McpException("setup: run op run or hold first"); return job; }
            if (job != null && (job.ContainsKey("failed") || !(bool)job["done"])) throw new McpException((string)job["line"]);
            if (sQsfPicks.Count == 0) throw new McpException("setup: run op run or hold first");
            if (op == "replant")
            {
                QsfPutBack();  // if the tables outlived the load
                foreach (QsfPicked p in sQsfPicks)
                {
                    p.Step = OpportunityManager.GetStaticOpportunity(p.Step.Guid); p.Prev = OpportunityManager.GetStaticOpportunity(p.Prev.Guid);
                    int n = 0;
                    for (Opportunity o = p.Step; o != null && n < 40; o = OpportunityManager.GetStaticOpportunity(o.SharedData.mCompletionTriggerOpportunity), n++) QsfPlant(o, n == 0 ? QsfLine(sQsfType) : null);
                }
                OpportunityHistory hist = me.SimDescription.OpportunityHistory;
                OpportunityNames was = sQsfPicks[0].Prev.Guid, last = hist.GetLastOpportunity(sQsfPicks[0].Step.OpportunityCategory);
                return QckLine("replanted; waiting right after the load: " + (QsfWaits(sQsfPicks[0].Step.Guid, false) ? "yes" : "no") + "; last given " + (last == was ? "KEPT" : "CLEARED, now " + last)
                    + "; finished step recorded: " + (hist.HasCompletedOpportunity(me, was) ? "yes" : "no"));
            }
            OpportunityNames guid = sQsfPicks[0].Step.Guid;
            bool there = me.OpportunityManager.HasOpportunity(guid), waits = QsfWaits(guid, false), on = ModOn("questsimspawn") == true;
            Dictionary<string, object> res = Util.Obj();
            if (op == "held")
            {
                OpportunityNames no = sQsfPicks[1].Step.Guid;
                bool back = me.OpportunityManager.HasOpportunity(no) || QsfWaits(no, false);
                res["done"] = waits || there;
                res["line"] = "questsimspawn save: " + guid + " " + (there ? "is there" : waits ? "waits" : "is LOST") + "; cancelled " + no + " " + (back ? "CAME BACK" : "stays gone") + "; errors " + QckCount(kQsf + 2)
                    + "; verdict: " + ((waits || there) && !back && QckCount(kQsf + 2) == 0 ? "KEPT" : "NOBUG");
                return res;
            }
            if (op != "read") throw new McpException("questsimspawn_force: op run|wait|read|undo|hold|replant|held");
            return QsfResult(sQsfDone != null && sQsfDone.Done ? sQsfDone : QsfTake(me));
        }

        delegate void QsfVoidFn();
        // What op run has read itself, right after EA's call and the fix's turn. The made Sim's body is read by op read, a step later: the engine
        // lists a new object only from the next tick on (r32-big01 found the same body one step later, r40-big01 not in the same tick).
        class QsfSeen { public bool There, Waits, On, Found, NoRole, Done; public int[] K; public string Last; }
        static QsfSeen sQsfDone;

        // The fix's own turn, called right after EA's call instead of by its timer, so that EA's role task has no time in between: it takes the
        // role from a Sim without a body in the role's hours. EA starts a role in a task of its own, so there it takes more than one turn.
        static void QsfTries(Sim me)
        {
            if (ModOn("questsimspawn") != true) return;
            MethodInfo m = QsfFixes().GetMethod("QswRun", BindingFlags.NonPublic | BindingFlags.Static);
            if (m == null) throw new McpException("setup: an older ts3fixes without QswRun");
            QsfVoidFn turn = (QsfVoidFn)Delegate.CreateDelegate(typeof(QsfVoidFn), m);
            for (int i = 0; i < 5; i++)  // our number
            {
                QtjStep("the fix's turn " + (i + 1));
                turn();
                if (!QsfWaits(sQsfPicks[0].Step.Guid, false)) return;
                Simulator.Sleep((uint)SimClock.ConvertToTicks(2f, TimeUnit.Minutes));
            }
        }

        static QsfSeen QsfTake(Sim me)
        {
            QsfSeen q = new QsfSeen();
            OpportunityNames guid = sQsfPicks[0].Step.Guid;
            q.There = me.OpportunityManager.HasOpportunity(guid); q.Waits = QsfWaits(guid, false); q.On = ModOn("questsimspawn") == true;
            q.Done = !q.On || !q.Waits;
            int[] c = VifCounters(); q.K = new int[13];
            for (int i = 0; i < q.K.Length; i++) q.K[i] = c[kQsf + i] - sQsfBase[kQsf + i];
            q.NoRole = sQsfMade != null && sQsfMade.AssignedRole == null;
            q.Found = me.SocialComponent.FindSimOfRelationshipType(OpportunityRelationshipTypes.InRole, new object[] { sQsfType.ToString(), null }, LongTermRelationshipTypes.Undefined) != null;
            q.Last = (string)QsfField("sQswPlaced").GetValue(null);
            return q;
        }

        // The made Sim's own body: it stands in the town when the engine lists it, EA counts it as in the world and it has a lot (the street is EA's world lot).
        static string QsfBody(out bool stands)
        {
            stands = false;
            Sim b = sQsfMade == null ? null : sQsfMade.CreatedSim;
            if (b == null) return "none";
            bool listed = false;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s == b) { listed = true; break; }
            Lot lot = b.LotCurrent;
            stands = listed && !b.HasBeenDestroyed && b.InWorld && lot != null && b.Position != Vector3.Origin && b.Position != Vector3.Invalid;
            return (stands ? "in the world yes" : "in the world NO") + " (destroyed " + (b.HasBeenDestroyed ? "yes" : "no") + ", listed by the engine " + (listed ? "yes" : "no") + ", in world " + (b.InWorld ? "yes" : "no")
                + ", lot " + (lot == null ? "none" : lot.IsWorldLot ? "the street" : lot.IsCommunityLot ? "a community lot" : "a home lot") + ")";
        }

        static Dictionary<string, object> QsfResult(QsfSeen q)
        {
            int[] k = q.K;
            if (!q.There && (sQsfCase == "before" || sQsfCase == "shift" || sQsfCase == "gone") && q.NoRole) throw new McpException("setup: EA's role task took the made Sim's role away in between, run again");
            bool stands;
            string body = QsfBody(out stands);
            bool own = sQsfCase == "before" ? k[3] == 1 && stands : sQsfCase == "shift" ? k[4] == 1 && k[3] == 0 && stands : sQsfCase == "empty" ? k[5] >= 1 : k[6] == 1 && stands && sQsfDropped == 0;
            string v;
            if (sQsfCase == "dead") v = !q.There && !q.Waits && sQsfDropped == 1 && k[0] == 0 && k[1] == 0 && k[2] == 0 ? "CONTROL OK" : "NOBUG";
            else if (k[2] != 0) v = "NOBUG";
            else if (q.On) v = q.There && !q.Waits && k[1] == 1 && k[0] == 0 && k[8] == 0 && own ? "FIXED" : "NOBUG";
            else v = !q.There && !q.Waits && k[0] == 1 && k[1] == 0 && body == "none" && (sQsfCase != "gone" || sQsfDropped == 1) ? "BROKEN" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["done"] = q.Done;
            res["line"] = "questsimspawn force (switch " + (q.On ? "on" : "off") + ") " + sQsfCase + ": " + sQsfPicks[0].Step.Guid + " " + (q.There ? "is there" : q.Waits ? "waits" : "is gone") + ", role " + sQsfType + "; EA dropped " + sQsfDropped + ", body of the made Sim: " + body + ", EA finds a Sim in the role " + (q.Found ? "yes" : "no")
                + ", would " + k[0] + ", held " + k[1] + ", errors " + k[2] + ", placed " + k[3] + ", role starts " + k[4] + ", role task asked " + k[5] + ", other target " + k[6] + ", added " + k[7] + ", given up " + k[8] + ", tries " + k[11] + ", no body made " + k[12] + ", last Sim to bring: " + q.Last + "; verdict: " + v;
            return res;
        }

        static void QsfRun(Sim me)
        {
            QtjStep("free the quest slots");
            QtjFreeSlots(me);
            QsfPicked p = QsfPick(me, sQsfCase == "save");
            QtjStep(sQsfCase == "empty" ? "RemoveSimFromRole" : "find a free role");
            if (sQsfCase == "empty") QsfEmpty();
            else QsfRole(sQsfCase == "shift" || sQsfCase == "save" ? 1 : 0);
            if (sQsfCase == "save")
            {
                QsfPicked no = QsfPick(me, true);
                OpportunityHistory hist = me.SimDescription.OpportunityHistory;
                QtjStep("empty old record");  // as in every manager made since the last load: EA's load then clears "last given"
                FieldInfo old = typeof(OpportunityManager).GetField("mCompletedOpportunities", BindingFlags.Instance | BindingFlags.NonPublic);
                if (old == null) throw new McpException("setup: EA's old record was not found");
                if (old.GetValue(me.OpportunityManager) == null) old.SetValue(me.OpportunityManager, new Dictionary<ulong, bool>());
                QtjStep("mark the finished steps");
                hist.DEBUG_ForceCompleteOpportunity(p.Prev.Guid);
                QtjStep("mark the second quest's finished step");
                hist.DEBUG_ForceCompleteOpportunity(no.Prev.Guid);
                QtjStep("give the second quest's step");  // the last line when QsfChain itself can't be started
                if (!QsfChain(me, no)) throw new McpException("setup: EA refuses the second quest's step with nothing missing");
                QtjStep("CancelOpportunity " + no.Step.Guid);
                me.OpportunityManager.CancelOpportunity(no.Step.Guid, true);
                no.Step.SharedData.mRequirementList = QckOnly(QsfLine(sQsfType));  // now only "it was given" keeps it away
            }
            else if (sQsfCase != "empty") QtjStep("make the role Sim");
            if (sQsfCase != "empty" && sQsfCase != "save") QsfMake(sQsfCase != "dead");
            sQsfBase = (int[])VifCounters().Clone();
            Opportunity.OpportunitySharedData d = p.Step.SharedData;
            if (sQsfCase == "gone" || sQsfCase == "dead")
            {
                d.mTargetType = OpportunityTargetTypes.Sim;
                d.mTargetData = sQsfCase == "gone" ? "InRole," + sQsfType : "Neighbor";
                ulong id = 0x7FFFFFF0DEADBEE1UL;  // nobody
                if (sQsfCase == "dead") { sQsfMade.SetDeathStyle(SimDescription.DeathType.Drown, false); id = sQsfMade.SimDescriptionId; }
                if (sQsfCase == "gone" && SimDescription.Find(id) != null) throw new McpException("setup: the test id finds a Sim");
                QsfImport(me, p.Step, id);
                return;
            }
            d.mRequirementList = QckOnly(QsfLine(sQsfType));
            if (QsfChain(me, p)) throw new McpException("setup: EA added the step, the Sim was not missing");
        }
    }
}
