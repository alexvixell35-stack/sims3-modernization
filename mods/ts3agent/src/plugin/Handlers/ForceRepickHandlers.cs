using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros of ts3fixes repickmemo / repickmemohh, rolerepush and firereplanmemo / firereplanmemohh (docs/994, docs/995;
    // repros repickmemo-force, rolerepush-force, firereplanmemo-force). Test set-up only: each trigger runs EA's own queue,
    // scoring and fire-plan methods in one call (no yield), so nothing between the failures and the repeat can change.
    // Every step: {op: "setup", who: "npc"|"hh"} snapshots the counters (household queues cancelled when no household Sim is
    //   idle); "trigger" picks an idle teen+ human Sim then (npc: not the active household, not selectable; hh: the active
    //   household) and, for the queue steps, an object near it with a visible interaction no earlier arm used.
    // repickmemo_force {op: "trigger"}: twice, an autonomous instance of that interaction (search type Autonomy, as autonomy's pick) put at the
    //   queue head and InteractionQueue.DeQueue(false) (a failed pick, no exit reason: "test or posture failed"); then autonomy's
    //   score of the same pair (TestAndCalculateScore, Autonomous flag). {op: "read"}: the line + counter deltas.
    // rolerepush_force {op: "trigger"}: an idle NPC with an AssignedRole (else one borrowed from RoleManager for the trigger
    //   only, restored at once): twice a role push (not autonomous, search type None) at the head dequeued with
    //   exit reason RouteFailed; then the role's next push of the same (definition, target) through InteractionQueue.Add.
    // firereplanmemo_force {op: "trigger"}, on the active household's home lot: every door of the lot
    //   locked for anybody (CommonDoor.SetLockType, restored after), the Sim put at the lot's entry point, a room found whose
    //   EA plan pair (PlanToPointRadialRange 1.5-3 m, then 0-3 m) fails PortalLocked, a fire added there (FireManager.AddFire),
    //   ReactToFire.PlanToNearestFire called twice (two Runs of the reaction), the fire put out, locks and position restored.
    public static partial class Handlers
    {
        delegate Sims3.Gameplay.Interfaces.IGameObject RpfPlanFn(Route r);
        static void RegisterForceRepick()
        {
            Dispatcher.Register("repickmemo_force", ForceRepickMemo);
            Dispatcher.Register("rolerepush_force", ForceRoleRepush);
            Dispatcher.Register("firereplanmemo_force", ForceFireReplanMemo);
        }

        static Sim sRpfSim;
        static string sRpfWho = "", sRpfFacts = "";
        static int[] sRpfC0;
        static GameObject sRpfTarget;
        static InteractionObjectPair sRpfPair;
        static readonly Dictionary<ulong, bool> sRpfUsed = new Dictionary<ulong, bool>();

        static int[] RpfCounters(string step)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 6796) throw new McpException(step + ": ts3fixes counters 6760-6796 missing (ts3fixes without repickmemo loaded?)");
            return c;
        }

        static bool RpfIdle(Sim x)
        {
            return x != null && !x.HasBeenDestroyed && x.InWorld && x.SimDescription != null && x.SimDescription.IsHuman && x.SimDescription.TeenOrAbove
                && x.InteractionQueue != null && x.InteractionQueue.GetHeadInteraction() == null && x.Autonomy != null;
        }

        static bool RpfNpc(Sim x)
        {
            return x.Household != null && x.Household != Household.ActiveHousehold && !x.IsSelectable && x != PlumbBob.SelectedActor;
        }

        static Sim RpfPick(string step, bool hh, bool needRole)
        {
            Sim alt = null;
            foreach (Sim x in new List<Sim>(LotManager.Actors))
            {
                if (!RpfIdle(x) || (hh ? x.Household != Household.ActiveHousehold : !RpfNpc(x))) continue;
                if (!needRole || x.SimDescription.AssignedRole != null) return x;
                if (alt == null) alt = x;
            }
            if (alt != null) return alt;
            throw new McpException(step + ": no idle teen+ human " + (hh ? "household" : "NPC") + " Sim");
        }

        static FieldInfo RpfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("repick force: field " + t.Name + "." + name + " not found");
            return f;
        }

        // an object near the Sim with a visible interaction (not a Sim, door or a target used by an earlier arm)
        static void RpfPickTarget(string step, Sim s, bool autonomous)
        {
            sRpfTarget = null; sRpfPair = null;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(s.Position, 12f))
            {
                if (o == null || o is Sim || o is Door || !o.InWorld || o.ObjectId.Value == 0 || sRpfUsed.ContainsKey(o.ObjectId.Value)) continue;
                List<InteractionObjectPair> l = o.Interactions;
                if (l == null) continue;
                foreach (InteractionObjectPair p in l)
                {
                    if (p == null || p.InteractionDefinition == null || p.InteractionDefinition.GetType().FullName.Contains("PianistPerform")) continue;
                    InteractionInstance i;
                    try { i = p.InteractionDefinition.CreateInstance(o, s, new InteractionPriority(autonomous ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.High), autonomous, true); }
                    catch (Exception) { continue; }
                    if (i == null || i.Hidden || i.InteractionObjectPair == null) continue;
                    // a pushed instance goes through EA's Test in InteractionQueue.Add: one that fails or throws there tells nothing
                    // (GetJobInRabbitHole.Test throws on a rabbit hole without that career)
                    try { if (!autonomous && !i.Test()) continue; }
                    catch (Exception) { continue; }
                    sRpfTarget = o; sRpfPair = p;
                    sRpfUsed[o.ObjectId.Value] = true;
                    return;
                }
            }
            throw new McpException(step + ": no object with a visible interaction within 12 m of " + s.FullName);
        }

        static InteractionInstance RpfInstance(bool autonomous)
        {
            InteractionInstance i = sRpfPair.InteractionDefinition.CreateInstance(sRpfTarget, sRpfSim,
                new InteractionPriority(autonomous ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.High), autonomous, true);
            if (i == null) throw new McpException("repick force trigger: the interaction made no instance");
            // autonomy's pick carries search type Autonomy (the fix's AfcFromSearch); a role push keeps None
            RpfField(typeof(InteractionInstance), "mAutonomySearchType").SetValue(i, autonomous ? AutonomySearchType.Autonomy : AutonomySearchType.None);
            return i;
        }

        // the instance put at the head of the empty queue and dequeued as failed (EA's DeQueue(false) after a failed Run)
        static void RpfFailHead(InteractionInstance i, bool routeFailed)
        {
            Sim s = sRpfSim;
            List<InteractionInstance> list = RpfField(typeof(InteractionQueue), "mInteractionList").GetValue(s.InteractionQueue) as List<InteractionInstance>;
            if (list == null || list.Count != 0) throw new McpException("repick force trigger: the Sim's queue is not empty");
            s.ClearExitReasons();
            list.Insert(0, i);
            if (routeFailed) s.AddExitReason(ExitReason.RouteFailed);
            try { s.InteractionQueue.DeQueue(false); }
            finally { s.ClearExitReasons(); }
        }

        // setup: the arm and the counter snapshot; household Sims that are all busy get their queues cancelled (the trigger
        // step waits a few seconds). The Sim and target are picked at trigger time, so autonomy cannot take them in between.
        static object RpfSetup(string step, Args a, int[] c)
        {
            bool hh = a.Str("who", "npc") == "hh";
            sRpfSim = null; sRpfTarget = null; sRpfPair = null; sRpfWho = hh ? "household" : "npc"; sRpfFacts = "";
            int cancelled = 0;
            if (hh && Household.ActiveHousehold != null)
            {
                bool idle = false;
                foreach (Sim x in Household.ActiveHousehold.AllActors) if (RpfIdle(x)) idle = true;
                if (!idle)
                    foreach (Sim x in Household.ActiveHousehold.AllActors)
                        if (x != null && x.InteractionQueue != null && x.SimDescription != null && x.SimDescription.IsHuman && x.SimDescription.TeenOrAbove) { x.InteractionQueue.CancelAllInteractions(); cancelled++; }
            }
            sRpfC0 = (int[])c.Clone();
            Dictionary<string, object> r = Util.Obj();
            r["who"] = sRpfWho; r["cancelled"] = cancelled;
            return r;
        }

        static void RpfCheckTrigger(string step, bool needRole, bool pickTarget, bool autonomous)
        {
            if (sRpfC0 == null) throw new McpException(step + " trigger: run setup first");
            sRpfSim = RpfPick(step, sRpfWho == "household", needRole);
            if (pickTarget) RpfPickTarget(step, sRpfSim, autonomous);
        }

        static int RpfD(int[] c, int slot) { return c[slot] - sRpfC0[slot]; }

        static Dictionary<string, object> RpfRead(string step, string line, int[] c, int[] slots, string[] names)
        {
            DiagLine(line);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line;
            for (int k = 0; k < slots.Length; k++) r[names[k]] = RpfD(c, slots[k]);
            return r;
        }

        static object ForceRepickMemo(Args a)
        {
            RequireLive();
            const string step = "repickmemo_force";
            string op = a.Str("op", "read");
            int[] c = RpfCounters(step);
            if (op == "setup") return RpfSetup(step, a, c);
            bool hh = sRpfWho == "household";
            if (op == "trigger")
            {
                RpfCheckTrigger(step, false, true, true);
                RpfFailHead(RpfInstance(true), false);
                RpfFailHead(RpfInstance(true), false);
                string score;
                try { score = sRpfPair.TestAndCalculateScore(sRpfSim.Autonomy, AutonomySearchType.Autonomy, InteractionFlags.Autonomous).ToString("0.##"); }
                catch (Exception e) { score = "threw " + e.GetType().Name; }
                sRpfFacts = sRpfSim.FullName + " (" + sRpfWho + ") " + sRpfPair.InteractionDefinition.GetType().Name + " on " + sRpfTarget.GetType().Name
                    + ": 2 failed picks dequeued, autonomy score after " + score;
                Dictionary<string, object> r = Util.Obj();
                r["facts"] = sRpfFacts;
                return r;
            }
            if (sRpfC0 == null) throw new McpException(step + " read: run setup and trigger first");
            int would = hh ? 6773 : 6764, fixd = hh ? 6772 : 6763;
            int dW = RpfD(c, would), dF = RpfD(c, fixd), dE = RpfD(c, 6771), dB = RpfD(c, 6762);
            // BROKEN: the pick was blocked by the memo but EA scored it again (would); FIXED: the memo refused the offer
            string verdict = sRpfFacts.Length == 0 || dB == 0 ? "NOBUG" : dF > 0 ? "FIXED" : dW > 0 ? "BROKEN" : "NOBUG";
            string line = "repickmemo force (switch " + (ModOn("repickmemo") == true ? "on" : "off") + "): hh " + (ModOn("repickmemohh") == true ? "on" : "off") + ", "
                + (sRpfFacts.Length > 0 ? sRpfFacts : "not triggered") + ", counters blocks +" + dB + " would +" + dW + " fixed +" + dF + " errors +" + dE + "; verdict: " + verdict;
            return RpfRead(step, line, c, new int[] { 6762, would, fixd, 6771 }, new string[] { "blocks", "would", "fixed", "errors" });
        }

        static object ForceRoleRepush(Args a)
        {
            RequireLive();
            const string step = "rolerepush_force";
            string op = a.Str("op", "read");
            int[] c = RpfCounters(step);
            if (op == "setup") return RpfSetup(step, a, c);
            if (op == "trigger")
            {
                RpfCheckTrigger(step, true, true, false);
                Sim s = sRpfSim;
                Role own = s.SimDescription.AssignedRole, borrowed = null;
                if (own == null)
                {
                    foreach (List<Role> l in RoleManager.sRoleManager.mRoles.Values)
                    {
                        if (l != null) foreach (Role x in l) if (x != null) { borrowed = x; break; }
                        if (borrowed != null) break;
                    }
                    if (borrowed == null) throw new McpException(step + " trigger: no idle NPC with a role and no role in RoleManager to lend");
                    s.SimDescription.AssignedRole = borrowed;
                }
                bool added;
                try
                {
                    RpfFailHead(RpfInstance(false), true);
                    RpfFailHead(RpfInstance(false), true);
                    InteractionInstance next = RpfInstance(false);
                    added = s.InteractionQueue.Add(next);
                    if (s.InteractionQueue.HasInteraction(next)) s.InteractionQueue.CancelInteraction(next.Id, ExitReason.CanceledByScript);
                }
                finally
                {
                    if (borrowed != null) s.SimDescription.AssignedRole = null;
                    s.ClearExitReasons();
                }
                sRpfFacts = sRpfWho + " (role " + (own != null ? own.GetType().Name : "lent " + borrowed.GetType().Name) + ") " + sRpfPair.InteractionDefinition.GetType().Name
                    + " on " + sRpfTarget.GetType().Name + ": 2 role pushes failed their route, next push " + (added ? "queued" : "refused");
                Dictionary<string, object> r = Util.Obj();
                r["facts"] = sRpfFacts;
                return r;
            }
            if (sRpfC0 == null) throw new McpException(step + " read: run setup and trigger first");
            int dW = RpfD(c, 6783), dF = RpfD(c, 6782), dE = RpfD(c, 6785), dB = RpfD(c, 6781);
            string verdict = sRpfFacts.Length == 0 || dB == 0 ? "NOBUG" : dF > 0 && sRpfFacts.EndsWith("refused") ? "FIXED" : dW > 0 ? "BROKEN" : "NOBUG";
            string line = "rolerepush force (switch " + (ModOn("rolerepush") == true ? "on" : "off") + "): " + (sRpfFacts.Length > 0 ? sRpfFacts : "not triggered")
                + ", counters blocks +" + dB + " would +" + dW + " fixed +" + dF + " errors +" + dE + "; verdict: " + verdict;
            return RpfRead(step, line, c, new int[] { 6781, 6783, 6782, 6785 }, new string[] { "blocks", "would", "fixed", "errors" });
        }

        static int RpfPlanPair(Sim s, Vector3 p, Lot lot, int room)
        {
            Route r = s.CreateRoute();
            if (r == null) return -1;
            r.PlanToPointRadialRange(p, 1.5f, 3f, RouteDistancePreference.NoPreference, RouteOrientationPreference.TowardsObject, lot.LotId, new int[] { room });
            if (!r.PlanResult.Succeeded())
                r.PlanToPointRadialRange(p, 0f, 3f, RouteDistancePreference.PreferFurthestFromRouteDestination, RouteOrientationPreference.TowardsObject, lot.LotId, new int[] { room });
            return (int)r.PlanResult.mType;
        }

        static object ForceFireReplanMemo(Args a)
        {
            RequireLive();
            const string step = "firereplanmemo_force";
            string op = a.Str("op", "read");
            int[] c = RpfCounters(step);
            if (op == "setup") return RpfSetup(step, a, c);
            if (op == "trigger")
            {
                RpfCheckTrigger(step, false, false, false);
                Sim s = sRpfSim;
                Lot lot = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
                if (lot == null) throw new McpException(step + " trigger: the active household has no home lot");
                Vector3 back = s.Position;
                List<KeyValuePair<CommonDoor, CommonDoor.tLock>> locks = new List<KeyValuePair<CommonDoor, CommonDoor.tLock>>();
                Fire fire = null;
                try
                {
                    foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
                    {
                        locks.Add(new KeyValuePair<CommonDoor, CommonDoor.tLock>(d, d.LockType));
                        d.SetLockType(CommonDoor.tLock.Anybody);
                    }
                    if (locks.Count == 0) throw new McpException(step + " trigger: the home lot has no door");
                    s.SetPosition(lot.EntryPoint());
                    // a room whose EA plan pair fails PortalLocked from outside (every door locked), the case the memo keeps
                    Vector3 at = Vector3.Empty;
                    int room = 0, tried = 0;
                    Dictionary<int, bool> seen = new Dictionary<int, bool>();
                    foreach (GameObject o in lot.GetObjects<GameObject>())
                    {
                        if (o == null || o is Sim || o is Door || o.Level != 0 || o.RoomId == 0 || seen.ContainsKey(o.RoomId)) continue;
                        seen[o.RoomId] = true;
                        tried++;
                        if (RpfPlanPair(s, o.PositionOnFloor, lot, o.RoomId) == 18) { at = o.PositionOnFloor; room = o.RoomId; break; }
                        if (tried >= 12) break;
                    }
                    if (room == 0) throw new McpException(step + " trigger: no room of the home lot fails PortalLocked from the entry point with every door locked (" + tried + " rooms tried)");
                    fire = Sims3.Gameplay.Controllers.FireManager.AddFire(at, true);
                    if (fire == null) throw new McpException(step + " trigger: the game made no fire in room " + room);
                    InteractionInstance i = FireSource.ReactToFire.Singleton.CreateInstance(fire, s, new InteractionPriority(InteractionPriorityLevel.Fire, 0f), false, true);
                    MethodInfo m = typeof(FireSource.ReactToFire).GetMethod("PlanToNearestFire", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(Route) }, null);
                    if (i == null || m == null) throw new McpException(step + " trigger: ReactToFire instance or PlanToNearestFire not found");
                    Route r1 = s.CreateRoute(), r2 = s.CreateRoute();
                    RpfPlanFn plan = (RpfPlanFn)Delegate.CreateDelegate(typeof(RpfPlanFn), i, m);  // bind-ok: concrete; hooked, so Invoke would throw
                    plan(r1);
                    plan(r2);
                    sRpfFacts = s.FullName + " (" + sRpfWho + ") fire in room " + room + " behind " + locks.Count + " locked doors: plan 1 " + r1.PlanResult.mType + ", plan 2 " + r2.PlanResult.mType;
                }
                finally
                {
                    if (fire != null) try { fire.ExtinguishFireNow(true); } catch (Exception) { }
                    foreach (KeyValuePair<CommonDoor, CommonDoor.tLock> kv in locks) try { kv.Key.SetLockType(kv.Value); } catch (Exception) { }
                    try { s.SetPosition(back); } catch (Exception) { }
                }
                Dictionary<string, object> r = Util.Obj();
                r["facts"] = sRpfFacts;
                return r;
            }
            if (sRpfC0 == null) throw new McpException(step + " read: run setup and trigger first");
            int dW = RpfD(c, 6794), dF = RpfD(c, 6790), dE = RpfD(c, 6795), dR = RpfD(c, 6792);
            // BROKEN: the second Run planned again with nothing changed (would); FIXED: it reused the saved failure
            string verdict = sRpfFacts.Length == 0 || dR == 0 ? "NOBUG" : dF > 0 ? "FIXED" : dW > 0 ? "BROKEN" : "NOBUG";
            string line = "firereplanmemo force (switch " + (ModOn("firereplanmemo") == true ? "on" : "off") + "): hh " + (ModOn("firereplanmemohh") == true ? "on" : "off") + ", "
                + (sRpfFacts.Length > 0 ? sRpfFacts : "not triggered") + ", counters recorded +" + dR + " would +" + dW + " fixed +" + dF + " errors +" + dE + "; verdict: " + verdict;
            return RpfRead(step, line, c, new int[] { 6792, 6794, 6790, 6795 }, new string[] { "recorded", "would", "fixed", "errors" });
        }
    }
}
