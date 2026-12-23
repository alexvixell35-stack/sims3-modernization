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
using Sims3.UI.Controller;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // questsimspawn (ON by default, docs/12395): a quest step whose own Sim is not in the world brings him in and waits, it is not lost.
    // Order: 1. a Sim that exists as a description only is placed (a role Sim in his shift by EA's own role start, everyone else as EA places
    // him, at home or off screen); 2. an empty role: EA's role task is asked to run now; 3. on a trip, a target that is gone or dead and was
    // asked for by role or as a local: EA's own target setup picks another; 4. otherwise try again every kQssEvery sim-minutes, and after
    // kQssGiveUp hours the quest ends with EA's own message.
    // Nothing of ours is saved. "Still waiting" is read from EA's data: chained step = the finished step is still the last one given in its
    // category, is recorded as completed, and its next step was neither given nor done. Import = the history holds it, the manager does not.
    // 119456 would, 119457 held, 119458 errors, 119459 Sims placed, 119460 role starts asked for, 119461 role task asked for,
    // 119462 other target picked, 119463 held step added, 119464 given up. 119465-119480 spare.
    public static partial class Fixes
    {
        const int kQss = 119456;
        const float kQssEvery = 15f;   // sim-minutes between two tries: our number
        const long kQssGiveUp = 24;    // sim-hours: one full day, so that every merchant's shift starts once: our number
        delegate void QssVoidFn();

        class QssHold
        {
            public OpportunityManager Mgr; public OpportunityNames Prev, Next; public List<OpportunityNames> Chain; public bool AllowReject;
            public OpportunityManager.OpportunityPropagateInfo Src, Tgt; public OpportunityHistory.OpportunityExportInfo Import; public long Until;
        }
        static readonly List<QssHold> sQssHeld = new List<QssHold>();
        static readonly List<SimDescription> sQssWanted = new List<SimDescription>();  // Sims a held import waits for
        static AlarmHandle sQssAlarm = AlarmHandle.kInvalidHandle;
        static bool sQssTrying, sQssRunning;
        static readonly FieldInfo sQssDone = typeof(OpportunityHistory).GetField("mCompletedOpportunities", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo sQssStart = typeof(Role).GetMethod("StartRoleAlarmHandler", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyQuestSimSpawn()
        {
            World.OnWorldLoadFinishedEventHandler += delegate { QssClear(); if (ShortcutOn("questsimspawn")) QssArm(sVacDefer.Count > 0 ? 1f : kQssEvery); };
            World.OnWorldQuitEventHandler += delegate { QssClear(); };
        }

        static void QssClear() { sQssHeld.Clear(); sQssWanted.Clear(); sQssAlarm = AlarmHandle.kInvalidHandle; sQssTrying = false; sQssRunning = false; }

        static void QssArm(float minutes)
        {
            if (sQssAlarm != AlarmHandle.kInvalidHandle || AlarmManager.Global == null) return;
            sQssAlarm = AlarmManager.Global.AddAlarm(minutes, TimeUnit.Minutes, delegate { sQssAlarm = AlarmHandle.kInvalidHandle; QssStart(); }, "ts3fixes questsimspawn", AlarmType.NeverPersisted, null);
        }

        // Its own task: placing a Sim and EA's quest dialog may wait.
        static void QssStart() { if (!sQssRunning) Simulator.AddObject(new OneShotFunction(QssRun)); }

        static void QssError(Exception e)
        {
            if (PatchCounters()[kQss + 2]++ < 5) DiagLine("questsimspawn: error " + e.GetType().Name + ": " + e.Message);
        }

        static void QssRun()
        {
            if (sQssRunning || sVacQuitting) return;
            sQssRunning = true;
            try { QssTick(); }
            catch (ResetException) { throw; }
            catch (Exception e) { QssError(e); }
            finally { sQssRunning = false; }
            if (sQssHeld.Count > 0 || sQssWanted.Count > 0) QssArm(kQssEvery);
        }

        static void QssTick()
        {
            if (!ShortcutOn("questsimspawn")) { sQssHeld.Clear(); sQssWanted.Clear(); return; }
            foreach (SimDescription d in sQssWanted.ToArray())
            {
                sQssWanted.Remove(d);  // first: placing may wait, and an error must not bring the same Sim up for ever
                try { QssPlace(d); }
                catch (ResetException) { throw; }
                catch (Exception e) { QssError(e); }
            }
            try { QssFind(); }
            catch (ResetException) { throw; }
            catch (Exception e) { QssError(e); }
            foreach (QssHold h in sQssHeld.ToArray())
            {
                bool keep = false;
                try { keep = QssStep(h); }
                catch (ResetException) { throw; }
                catch (Exception e) { QssError(e); }  // not tried again: a wait that throws has no end
                if (!keep) sQssHeld.Remove(h);
            }
        }

        // One try. True: go on waiting.
        static bool QssStep(QssHold h)
        {
            if (!QssStillWaiting(h)) return false;
            Opportunity next = OpportunityManager.GetStaticOpportunity(h.Next);
            QssBring(h.Mgr.Actor, next);
            if (h.Import != null && VacIsHeld(h.Mgr, h.Next)) return true;  // #1168's wait has it, and that one has its own end
            bool last = h.Import != null && !QssImportWaits(h.Import, next);  // nobody to wait for any more: EA's import decides, once (its message is not repeated)
            if (QssTry(h)) { PatchCounters()[kQss + 7]++; return false; }
            if (last || !QssStillWaiting(h)) return false;  // or the player said no
            if (SimClock.CurrentTime().Ticks < h.Until) return true;
            QssGiveUp(h, next);
            return false;
        }

        // ---- what waits ----

        static bool QssStillWaiting(QssHold h)
        {
            Sim sim = h.Mgr.Actor;
            if (sim == null || sim.HasBeenDestroyed || sim.OpportunityManager != h.Mgr) return false;
            OpportunityHistory hist = sim.SimDescription.OpportunityHistory;
            Opportunity next = OpportunityManager.GetStaticOpportunity(h.Next);
            if (next == null || h.Mgr.GetActiveOpportunity(next.OpportunityCategory) != null) return false;
            if (h.Import != null) return hist.GetCurrentOpportunity(next.OpportunityCategory) == h.Import;
            Opportunity prev = OpportunityManager.GetStaticOpportunity(h.Prev);
            return prev != null && prev.OpportunityCategory == next.OpportunityCategory && hist.GetLastOpportunity(prev.OpportunityCategory) == h.Prev && !hist.HasCurrentOpportunity(next.OpportunityCategory)
                && !hist.HasRejectedOpportunity(h.Next);
        }

        static bool QssInWorld(Sim sim, Opportunity o)
        {
            WorldName w = o.TargetWorldRequired;
            if (w == WorldName.SunsetValley) w = sim.SimDescription.HomeWorld;
            return w == WorldName.Undefined || w == GameUtils.GetCurrentWorld();
        }

        // EA's own question also counts what another member of the household finished.
        static bool QssDoneByHim(OpportunityHistory hist, OpportunityNames guid)
        {
            Dictionary<ulong, bool> done = sQssDone == null ? null : sQssDone.GetValue(hist) as Dictionary<ulong, bool>;
            return done != null && done.ContainsKey((ulong)guid);
        }

        // An import with a Sim who can still be brought in (then #1168's wait takes it) or with a target that another Sim can stand in for.
        static bool QssImportWaits(OpportunityHistory.OpportunityExportInfo info, Opportunity o)
        {
            if (ShortcutOn("vacimportfix") && (VacDeferOf(info.OriginalTarget, info.TargetSimDescriptionId) == EaVacationCore.kImportDefer
                || VacDeferOf(info.OriginalSource, info.SourceSimDescriptionId) == EaVacationCore.kImportDefer)) return true;
            return QssTargetGone(info, o);
        }

        // Would EA's import find the source? If not it cancels with its message, whatever the target is.
        static bool QssSourceThere(OpportunityHistory.OpportunityExportInfo info)
        {
            Opportunity.SourceOrTargetInfo s = info.OriginalSource;
            if (s == null || s.ObjectId == ObjectGuid.InvalidObjectGuid || s.WorldId != GameUtils.GetCurrentWorld() || GlobalFunctions.ConvertGuidToObject<GameObject>(s.ObjectId) != null) return true;
            SimDescription d = SimDescription.Find(info.SourceSimDescriptionId);
            return (d != null && d.CreatedSim != null) || VacDeferOf(s, info.SourceSimDescriptionId) == EaVacationCore.kImportNotHere;
        }

        static bool QssHas(OpportunityManager m, OpportunityNames next, bool import)
        {
            foreach (QssHold h in sQssHeld) if (h.Mgr == m && h.Next == next && (h.Import != null) == import) return true;
            return false;
        }

        // After a load or a trip: what waits by EA's own saved data.
        static void QssFind()
        {
            if (Household.ActiveHousehold == null) return;
            foreach (Sim sim in Household.ActiveHousehold.AllActors.ToArray())
            {
                OpportunityManager m = sim.OpportunityManager;
                if (m == null || sim.SimDescription == null || sim.SimDescription.OpportunityHistory == null) continue;
                OpportunityHistory hist = sim.SimDescription.OpportunityHistory;
                OpportunityHistory.OpportunityExportInfo[] now = hist.GetCurrentOpportunities();
                for (int i = 0; i < now.Length; i++)
                {
                    OpportunityCategory cat = (OpportunityCategory)i;
                    if (m.GetActiveOpportunity(cat) != null) continue;
                    if (now[i] != null)
                    {
                        if (VacIsHeld(m, now[i].Guid)) { QssPlace(SimDescription.Find(now[i].TargetSimDescriptionId)); QssPlace(SimDescription.Find(now[i].SourceSimDescriptionId)); continue; }  // held during the load
                        if (QssHas(m, now[i].Guid, true)) continue;
                        Opportunity o = OpportunityManager.GetStaticOpportunity(now[i].Guid);
                        if (o == null || !QssInWorld(sim, o)) continue;
                        if (!QssImportWaits(now[i], o)) continue;
                        // After a trip this is only the time the entry was read at; EA would fail the quest as expired. Its own time limit starts with the import.
                        now[i].ExpirationTime = new DateAndTime(long.MaxValue);
                        QssAdd(m, OpportunityNames.Undefined, now[i].Guid, now[i].Chain, null, null, false, now[i]);
                        continue;
                    }
                    Opportunity prev = OpportunityManager.GetStaticOpportunity(hist.GetLastOpportunity(cat));
                    Opportunity next = prev == null ? null : OpportunityManager.GetStaticOpportunity(prev.SharedData.mCompletionTriggerOpportunity);
                    // Only what is certain: EA gives the finished step once, this Sim finished it himself (EA notes that for steps inside a chain),
                    // and nothing was given to him after it. A next step he refused, cancelled, failed or finished was given, so it is not found here.
                    if (next == null || (prev.RepeatLevel != Repeatability.Never && prev.RepeatLevel != Repeatability.OncePerHousehold) || prev.OpportunityCategory != next.OpportunityCategory
                        || prev.SharedData.mCompletionWinChance < 100 || QssHas(m, next.Guid, false)) continue;
                    if (!QssDoneByHim(hist, prev.Guid) || hist.HasCompletedOpportunity(sim, next.Guid) || hist.HasRejectedOpportunity(next.Guid)) continue;
                    if (!QssWaitsForSim(sim, next)) continue;
                    List<OpportunityNames> chain = new List<OpportunityNames>();
                    for (Opportunity p = prev; p != null && !chain.Contains(p.Guid); p = OpportunityManager.GetStaticOpportunity(p.SharedData.mParentOpportunity)) chain.Insert(0, p.Guid);
                    QssAdd(m, prev.Guid, next.Guid, chain, null, null, !prev.TriggerQuietly, null);
                }
            }
        }

        static void QssAdd(OpportunityManager m, OpportunityNames prev, OpportunityNames next, List<OpportunityNames> chain, OpportunityManager.OpportunityPropagateInfo src,
            OpportunityManager.OpportunityPropagateInfo tgt, bool allowReject, OpportunityHistory.OpportunityExportInfo import)
        {
            QssHold h = new QssHold();
            h.Mgr = m; h.Prev = prev; h.Next = next; h.Chain = chain; h.Src = src; h.Tgt = tgt; h.AllowReject = allowReject; h.Import = import;
            h.Until = SimClock.CurrentTime().Ticks + SimClock.ConvertToTicks(kQssGiveUp, TimeUnit.Hours);
            sQssHeld.Add(h);
            PatchCounters()[kQss + 1]++;
            ShortcutLog("questsimspawn: " + next + " waits for a Sim who is not here");
        }

        // ---- the two places a quest is lost ----

        // Is a Sim who is not here the only reason? The step's own lines and the later steps' lines about such a Sim are out while EA's test runs.
        static bool QssWaitsForSim(Sim sim, Opportunity step)
        {
            if (!QssInWorld(sim, step)) return false;
            if (step.IsAvailable(sim)) return QssNeeds(step).Count > 0;  // the test passes, the target's setup did not
            List<QckHeld> held = QckTakeOut(step);
            ArrayList eas = step.SharedData.mRequirementList;
            try
            {
                if (eas == null) return false;
                ArrayList rest = new ArrayList();
                foreach (object r in eas) if (!QckIsSimLine(r)) rest.Add(r);
                step.SharedData.mRequirementList = rest;
                return step.IsAvailable(sim);
            }
            finally { step.SharedData.mRequirementList = eas; QckPutBack(held); }
        }

        // A step that follows a finished one was not added.
        static void QssMissed(OpportunityManager m, OpportunityNames guid, OpportunityManager.OpportunityPropagateInfo src, OpportunityManager.OpportunityPropagateInfo tgt,
            List<OpportunityNames> chain, bool allowReject)
        {
            if (m.Actor == null || chain == null || chain.Count == 0) return;
            Opportunity next = OpportunityManager.GetStaticOpportunity(guid);
            Opportunity prev = OpportunityManager.GetStaticOpportunity(chain[chain.Count - 1]);
            if (next == null || prev == null || m.GetActiveOpportunity(next.OpportunityCategory) != null) return;
            if (m.Actor.SimDescription.OpportunityHistory.GetLastOpportunity(prev.OpportunityCategory) != prev.Guid) return;  // offered, and the player said no
            if (QssHas(m, guid, false) || !QssWaitsForSim(m.Actor, next)) return;
            if (!ShortcutOn("questsimspawn")) { PatchCounters()[kQss]++; return; }
            QssAdd(m, prev.Guid, guid, new List<OpportunityNames>(chain), src, tgt, allowReject, null);
            QssStart();
        }

        // #1168's wait holds this import: its Sim is brought in a tick later, and the wait's listener then runs the import.
        static void QssWant(ulong descId)
        {
            if (descId == 0 || !ShortcutOn("questsimspawn")) return;
            SimDescription d = SimDescription.Find(descId);
            if (d == null || d.CreatedSim != null) return;
            if (!sQssWanted.Contains(d)) sQssWanted.Add(d);
            QssStart();
        }

        // The travelled target is gone or dead, and the quest asked for a role or a local, not for this Sim.
        static bool QssTargetGone(OpportunityHistory.OpportunityExportInfo info, Opportunity o)
        {
            Opportunity.SourceOrTargetInfo t = info.OriginalTarget;
            if (t == null || info.TargetSimDescriptionId == 0 || t.ObjectId == ObjectGuid.InvalidObjectGuid || t.WorldId != GameUtils.GetCurrentWorld()) return false;
            SimDescription d = SimDescription.Find(info.TargetSimDescriptionId);
            if (d != null && d.DeathStyle == SimDescription.DeathType.None) return false;
            if (d == null && GlobalFunctions.ConvertGuidToObject<GameObject>(t.ObjectId) != null) return false;
            return QssKind(QssTargetData(o)) != null && QssSourceThere(info);
        }

        static bool QssImportGone(OpportunityManager m, OpportunityHistory.OpportunityExportInfo info, OpportunityNames guid)
        {
            try
            {
                Opportunity o = OpportunityManager.GetStaticOpportunity(guid);
                if (o == null || m.Actor == null || m.HasOpportunity(o.OpportunityCategory) || !QssInWorld(m.Actor, o) || !QssTargetGone(info, o)) return false;
                if (ShortcutOn("questsimspawn")) return true;
                PatchCounters()[kQss]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { QssError(e); return false; }
        }

        // The travel export has no expiry time (#1168): an import that waited here must not expire by the wait.
        static bool QssNotExpired(DateAndTime ends)
        {
            if (ends.Ticks == 0) return true;
            foreach (QssHold h in sQssHeld)
                if (sQssTrying && h.Import != null && h.Import.ExpirationTime.Ticks == ends.Ticks) return EaVacationCore.HeldNotExpired(ends.Ticks, h.Until - SimClock.ConvertToTicks(kQssGiveUp, TimeUnit.Hours));
            return false;
        }

        static void QssImportDone(OpportunityManager m, OpportunityHistory.OpportunityExportInfo info, OpportunityNames guid, bool ok)
        {
            try
            {
                if (!ok)
                {
                    if (!QssHas(m, guid, true)) { QssAdd(m, OpportunityNames.Undefined, guid, info.Chain, null, null, false, info); QssStart(); }
                    return;
                }
                PatchCounters()[kQss + 6]++;
                Opportunity o = OpportunityManager.GetStaticOpportunity(guid);
                Opportunity now = o == null ? null : m.GetActiveOpportunity(o.OpportunityCategory);
                Sim target = now == null ? null : now.TargetObject as Sim;
                if (target == null) return;
                info.TargetSimDescriptionId = target.SimDescription.SimDescriptionId;  // the trip back looks for him, not for the old one
                now.SavedTargetName = now.GetTargetName();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { QssError(e); }
        }

        // ---- who is needed ----

        static string QssTargetData(Opportunity o)
        {
            OpportunityTargetTypes type = o.SharedData.mTargetType; string data = o.SharedData.mTargetData;
            if (type == OpportunityTargetTypes.PreviousTarget || type == OpportunityTargetTypes.PreviousSource)
                if (OpportunityManager.FindOriginalSourceOrTarget(o, type, out type, out data) == null) return null;
            return type == OpportunityTargetTypes.Sim ? data : null;
        }

        // "InRole,<role>[,<register>]", "VacationLocal[,...]": its parts without a leading gender. Else null.
        static string[] QssKind(string data)
        {
            if (string.IsNullOrEmpty(data)) return null;
            string[] p = data.Split(',');
            int at = p[0].Trim() == "Female" || p[0].Trim() == "Male" ? 1 : 0;
            if (p.Length <= at) return null;
            string[] r = new string[p.Length - at];
            for (int i = 0; i < r.Length; i++) r[i] = p[i + at].Trim();
            return (r[0] == "InRole" && r.Length > 1) || r[0] == "VacationLocal" ? r : null;
        }

        static List<string[]> QssNeeds(Opportunity o)
        {
            List<string[]> l = new List<string[]>();
            if (o.SharedData.mRequirementList != null)
                foreach (object x in o.SharedData.mRequirementList)
                {
                    if (!QckIsSimLine(x)) continue;
                    Opportunity.OpportunitySharedData.RequirementInfo r = (Opportunity.OpportunitySharedData.RequirementInfo)x;
                    if (r.mType == RequirementType.HasVacationLocal) l.Add(new string[] { "VacationLocal", r.mData, r.mMinLevel.ToString(), r.mMaxLevel.ToString() });
                    else l.Add(new string[] { "InRole", ((Role.RoleType)r.mGuid).ToString(), r.mData });
                }
            string[] t = QssKind(QssTargetData(o));
            if (t != null) l.Add(t);
            return l;
        }

        static void QssBring(Sim actor, Opportunity o)
        {
            foreach (string[] n in QssNeeds(o))
            {
                if (n[0] == "InRole") QssBringRole(n);
                else if (actor.SocialComponent.FindSimsOfRelationshipType(OpportunityRelationshipTypes.VacationLocal, 1, n.Length == 4 ? new object[] { n[1], n[2], n[3] } : null, LongTermRelationshipTypes.Undefined, null).Count == 0) QssBringLocal();
            }
        }

        static bool QssRegisterFits(IRoleGiver g, string register)
        {
            if (string.IsNullOrEmpty(register)) return true;
            IShoppingRegister r = g as IShoppingRegister;
            return r != null && r.GetRegisterType.ToString() == register;
        }

        static void QssBringRole(string[] n)
        {
            string reg = n.Length > 2 ? n[2] : null;
            Role away = null;
            foreach (Role.RoleType t in Role.RoleTypes)
            {
                if (t.ToString() != n[1]) continue;
                foreach (Role r in RoleManager.GetRolesOfType(t))
                {
                    if (!QssRegisterFits(r.RoleGivingObject, reg)) continue;
                    if (r.SimInRole != null) return;
                    if (away == null) away = r;
                }
            }
            if (away != null)
            {
                foreach (SimDescription d in Household.EverySimDescription()) if (d.AssignedRole == away) { QssPlace(d); return; }
                return;
            }
            foreach (IRoleGiver g in Sims3.Gameplay.Queries.GetObjects<IRoleGiver>())
            {
                if (g.CurrentRole != null || g.RoleType.ToString() != n[1] || !g.InWorld || !QssRegisterFits(g, reg)) continue;
                RoleManager.sForceSimulate = true;  // EA's role task fills it now instead of in up to two hours (only in the shop's hours, as always)
                PatchCounters()[kQss + 5]++;
                return;
            }
        }

        static void QssBringLocal()
        {
            foreach (SimDescription d in Household.AllSimsLivingInWorld())
            {
                if (d.AssignedRole != null || d.CreatedSim != null || !d.YoungAdultOrAbove || GameUtils.GetWorldType(d.HomeWorld) != WorldType.Vacation) continue;
                if (QssPlace(d)) return;
            }
        }

        static bool QssInShift(Role r)
        {
            IRoleGiverExtended x = r.RoleGivingObject as IRoleGiverExtended;
            if (x == null) return r.Data != null && r.Data.IsValidTimeForRole();
            float from, to;
            x.GetRoleTimes(out from, out to);
            return SimClock.IsTimeBetweenTimes(from, to);
        }

        // A Sim who exists as a description only. In his shift EA's own role start does it all. Before it he is placed like EA's role start places
        // him, without the role running: he is where he is after any shift, and the shift finds him in the world and makes no second Sim.
        static bool QssPlace(SimDescription d)
        {
            if (d == null || !d.IsValidDescription || d.CreatedSim != null || d.DeathStyle != SimDescription.DeathType.None || d.IsServicePerson || d.Household == null || d.Household.IsActive
                || d.IsEnrolledInBoardingSchool() || d.IsAwayForPassport || d.IsTimeTraveler || d.IsImaginaryFriend) return false;  // away for a reason of EA's
            Role r = d.AssignedRole;
            if (r != null && r.IsTryingToStartRole) return true;
            if (r != null && !r.IsActive && QssInShift(r) && sQssStart != null)
            {
                ((QssVoidFn)Fixes.Bind(typeof(QssVoidFn), r, sQssStart))();
                PatchCounters()[kQss + 4]++;
                return true;
            }
            if (d.LotHome != null) d.SendSimHome();
            else d.Instantiate(LotManager.SelectRandomLotForNPCMoveIn(null));
            if (d.CreatedSim == null) return false;
            PatchCounters()[kQss + 3]++;
            return true;
        }

        // ---- the next try and the end ----

        static bool QssTry(QssHold h)
        {
            sQssTrying = true;
            try
            {
                if (h.Import != null)
                {
                    OpportunityHistory.OpportunityExportInfo i = h.Import;
                    OpportunityManager.OpportunityPropagateInfo s = i.SourceSimDescriptionId == 0 ? null : new OpportunityManager.OpportunityPropagateInfo(null, null, OpportunityTargetTypes.Sim, MiniSimDescription.Find(i.SourceSimDescriptionId), i.OriginalSource);
                    OpportunityManager.OpportunityPropagateInfo t = i.TargetSimDescriptionId == 0 ? null : new OpportunityManager.OpportunityPropagateInfo(null, null, OpportunityTargetTypes.Sim, MiniSimDescription.Find(i.TargetSimDescriptionId), i.OriginalTarget);
                    h.Mgr.AddOpportunityFromTravel(i, i.Guid, s, t, i.Chain, false);
                    return h.Mgr.HasOpportunity(i.Guid);
                }
                Opportunity added;
                return h.Mgr.AddOpportunityNow(h.Next, h.Src, h.Tgt, h.Chain, h.AllowReject, out added);
            }
            finally { sQssTrying = false; }
        }

        static void QssGiveUp(QssHold h, Opportunity next)
        {
            Sim sim = h.Mgr.Actor;
            OpportunityHistory hist = sim.SimDescription.OpportunityHistory;
            // EA's own marks: given (chained step), no longer held (import). So it does not come back after a load.
            if (h.Import != null) hist.RemoveCurrentOpportunity(next.OpportunityCategory);
            else { Opportunity prev = OpportunityManager.GetStaticOpportunity(h.Prev); hist.SetLastOpportunityGiven(h.Next, prev.OpportunityCategory); }
            PatchCounters()[kQss + 8]++;
            sim.ShowTNSIfSelectable(Localization.LocalizeString(sim.IsFemale, "Gameplay/Opportunities:CannotCompleteOpportunity", sim, next.Name), StyledNotification.NotificationStyle.kGameMessagePositive, ObjectGuid.InvalidObjectGuid, sim.ObjectId);
        }

        // run: the wiring. result: the counters.
        public static object QuestSimSpawnCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string s = "questsimspawn result (switch " + (ShortcutOn("questsimspawn") ? "on" : "off") + "): would " + kQss + "=" + c[kQss] + ", fixed " + (kQss + 1) + "=" + c[kQss + 1] + ", errors " + (kQss + 2) + "=" + c[kQss + 2]
                    + ", placed " + c[kQss + 3] + ", role starts " + c[kQss + 4] + ", role task asked " + c[kQss + 5] + ", other target " + c[kQss + 6] + ", added " + c[kQss + 7] + ", given up " + c[kQss + 8] + ", waiting " + sQssHeld.Count;
                DiagLine(s);
                return s;
            }
            bool ok = EpSwapCount(typeof(QckHook)) == 1 && EpSwapCount(typeof(VacImportHook)) == 1 && sQssStart != null;
            return "questsimspawn check: hooks and role start " + (ok ? "there" : "missing") + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
        }
    }
}
