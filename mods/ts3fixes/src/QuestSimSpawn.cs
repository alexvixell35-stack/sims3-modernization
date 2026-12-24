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
    // asked for by role or as a local: EA's own target setup picks another; 4. otherwise try again every kQswEvery sim-minutes, and after
    // kQswGiveUp hours the quest ends with EA's own message.
    // Nothing of ours is saved. "Still waiting" is read from EA's data: chained step = the finished step is still the last one given in its
    // category, is recorded as completed, and its next step was neither given nor done. Import = the history holds it, the manager does not.
    // 119456 would, 119457 held, 119458 errors, 119459 Sims placed, 119460 role starts asked for, 119461 role task asked for,
    // 119462 other target picked, 119463 held step added, 119464 given up, 119465 "last given" kept at a load, 119466 would, 119467 tries for a held step, 119468 EA made no body. 119469-119480 spare.
    // EA fault at a load: OpportunityManager.Fixup moves the manager's OLD record (completed, last given) into the Sim's history when the manager
    // still has one. Every new manager is made with an empty one, so the first load, or an arrival, after it was made overwrites all "last given"
    // entries with nothing. Here such an empty record is dropped first, as EA does after moving it. A record with something in it is EA's to move.
    public static partial class Fixes
    {
        const int kQsw = 119456;
        const float kQswEvery = 15f;   // sim-minutes between two tries: our number
        const long kQswGiveUp = 24;    // sim-hours: one full day, so that every merchant's shift starts once: our number
        delegate void QswVoidFn();

        class QswHold
        {
            public OpportunityManager Mgr; public OpportunityNames Prev, Next; public List<OpportunityNames> Chain; public bool AllowReject;
            public OpportunityManager.OpportunityPropagateInfo Src, Tgt; public OpportunityHistory.OpportunityExportInfo Import; public long Until;
        }
        static readonly List<QswHold> sQswHeld = new List<QswHold>();
        static readonly List<SimDescription> sQswWanted = new List<SimDescription>();  // Sims a held import waits for
        static AlarmHandle sQswAlarm = AlarmHandle.kInvalidHandle;
        static bool sQswTrying, sQswRunning;
        static bool sQswLook;  // the first look after a load is still to come; that one is logged
        static int sQswLines;
        static string sQswSaid = "";  // what the last look said, for the check
        static readonly FieldInfo sQswOldDone = typeof(OpportunityManager).GetField("mCompletedOpportunities", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sQswOldLast = typeof(OpportunityManager).GetField("mLastOpportunities", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sQswDone = typeof(OpportunityHistory).GetField("mCompletedOpportunities", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo sQswStart = typeof(Role).GetMethod("StartRoleAlarmHandler", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyQuestSimSpawn()
        {
            World.OnWorldLoadFinishedEventHandler += delegate
            {
                QswClear();
                if (!ShortcutOn("questsimspawn")) return;
                sQswLook = true; sQswLines = 0;
                QswArm(sVacDefer.Count > 0 ? 1f : kQswEvery);
                if (sQswAlarm == AlarmHandle.kInvalidHandle) DiagLine("questsimspawn: load: no alarm could be set, waiting steps are not looked for");
            };
            World.OnWorldQuitEventHandler += delegate { QswClear(); };
            Patch(typeof(OpportunityManager), "Fixup", typeof(QswFixupHook), "FixupHook", "FixupOrig");
        }

        // An instance method, as EA's is (see QckHook).
        public class QswFixupHook
        {
            public void FixupHook()
            {
                try { QswKeepLast((OpportunityManager)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception e) { QswError(e); }
                FixupOrig();
            }
            public void FixupOrig() { } // receives EA's body
        }

        static void QswKeepLast(OpportunityManager m)
        {
            if (sQswOldDone == null || sQswOldLast == null || m.Actor == null || m.Actor.SimDescription == null) return;
            Dictionary<ulong, bool> done = sQswOldDone.GetValue(m) as Dictionary<ulong, bool>;
            OpportunityNames[] last = sQswOldLast.GetValue(m) as OpportunityNames[];
            OpportunityHistory hist = m.Actor.SimDescription.OpportunityHistory;
            if (done == null || done.Count > 0 || last == null || hist == null) return;
            foreach (OpportunityNames n in last) if (n != OpportunityNames.Undefined) return;
            string lost = "";
            for (int i = 0; i < last.Length; i++)
            {
                OpportunityNames n = hist.GetLastOpportunity((OpportunityCategory)i);
                if (n != OpportunityNames.Undefined) lost += " " + (OpportunityCategory)i + "=" + n;
            }
            if (lost.Length == 0) return;
            bool on = ShortcutOn("questsimspawn");
            PatchCounters()[kQsw + (on ? 9 : 10)]++;
            if (on) sQswOldDone.SetValue(m, null);
            DiagLine("questsimspawn: load: EA " + (on ? "would have cleared" : "clears") + " the last given quests of a Sim:" + lost);
        }

        static void QswClear() { sQswHeld.Clear(); sQswWanted.Clear(); sQswAlarm = AlarmHandle.kInvalidHandle; sQswTrying = false; sQswRunning = false; sQswLook = false; sQswSaid = ""; }

        static void QswArm(float minutes)
        {
            if (sQswAlarm != AlarmHandle.kInvalidHandle || AlarmManager.Global == null) return;
            sQswAlarm = AlarmManager.Global.AddAlarm(minutes, TimeUnit.Minutes, delegate { sQswAlarm = AlarmHandle.kInvalidHandle; QswStart(); }, "ts3fixes questsimspawn", AlarmType.NeverPersisted, null);
        }

        // Its own task: placing a Sim and EA's quest dialog may wait.
        static void QswStart() { if (!sQswRunning) Simulator.AddObject(new OneShotFunction(QswRun)); }

        static void QswError(Exception e)
        {
            if (PatchCounters()[kQsw + 2]++ < 5) DiagLine("questsimspawn: error " + e.GetType().Name + ": " + e.Message);
        }

        static void QswRun()
        {
            if (sQswRunning || sVacQuitting) return;
            sQswRunning = true;
            try { QswTick(); }
            catch (ResetException) { throw; }
            catch (Exception e) { QswError(e); }
            finally { sQswRunning = false; }
            if (sQswHeld.Count > 0 || sQswWanted.Count > 0 || sQswLook) QswArm(kQswEvery);
        }

        static void QswTick()
        {
            if (!ShortcutOn("questsimspawn")) { sQswHeld.Clear(); sQswWanted.Clear(); sQswLook = false; return; }
            foreach (SimDescription d in sQswWanted.ToArray())
            {
                sQswWanted.Remove(d);  // first: placing may wait, and an error must not bring the same Sim up for ever
                try { QswPlace(d); }
                catch (ResetException) { throw; }
                catch (Exception e) { QswError(e); }
            }
            try { QswFind(); }
            catch (ResetException) { throw; }
            catch (Exception e) { QswError(e); }
            foreach (QswHold h in sQswHeld.ToArray())
            {
                bool keep = false;
                try { keep = QswStep(h); }
                catch (ResetException) { throw; }
                catch (Exception e) { QswError(e); }  // not tried again: a wait that throws has no end
                if (!keep) sQswHeld.Remove(h);
            }
        }

        // One try. True: go on waiting.
        static bool QswStep(QswHold h)
        {
            if (!QswStillWaiting(h)) return false;
            Opportunity next = OpportunityManager.GetStaticOpportunity(h.Next);
            PatchCounters()[kQsw + 11]++;
            QswBring(h.Mgr.Actor, next);
            if (h.Import != null && VacIsHeld(h.Mgr, h.Next)) return true;  // #1168's wait has it, and that one has its own end
            bool last = h.Import != null && !QswImportWaits(h.Import, next);  // nobody to wait for any more: EA's import decides, once (its message is not repeated)
            if (QswTry(h)) { PatchCounters()[kQsw + 7]++; DiagLine("questsimspawn: " + h.Next + " added"); return false; }
            if (last || !QswStillWaiting(h)) { DiagLine("questsimspawn: " + h.Next + " waits no longer (" + (last ? "EA's import decided" : "refused, or another quest was given") + ")"); return false; }
            if (SimClock.CurrentTime().Ticks < h.Until) return true;
            QswGiveUp(h, next);
            return false;
        }

        // ---- what waits ----

        // EA's HasCurrentOpportunity only asks for null; a loaded save has an entry for every slot, the empty ones carry no quest.
        static bool QswSlotTaken(OpportunityHistory hist, OpportunityCategory cat)
        {
            OpportunityHistory.OpportunityExportInfo i = hist.GetCurrentOpportunity(cat);
            return i != null && i.Guid != OpportunityNames.Undefined;
        }

        static bool QswStillWaiting(QswHold h)
        {
            Sim sim = h.Mgr.Actor;
            if (sim == null || sim.HasBeenDestroyed || sim.OpportunityManager != h.Mgr) return false;
            OpportunityHistory hist = sim.SimDescription.OpportunityHistory;
            Opportunity next = OpportunityManager.GetStaticOpportunity(h.Next);
            if (next == null || h.Mgr.GetActiveOpportunity(next.OpportunityCategory) != null) return false;
            if (h.Import != null) return hist.GetCurrentOpportunity(next.OpportunityCategory) == h.Import;
            Opportunity prev = OpportunityManager.GetStaticOpportunity(h.Prev);
            return prev != null && prev.OpportunityCategory == next.OpportunityCategory && hist.GetLastOpportunity(prev.OpportunityCategory) == h.Prev && !QswSlotTaken(hist, next.OpportunityCategory)
                && !hist.HasRejectedOpportunity(h.Next);
        }

        static bool QswInWorld(Sim sim, Opportunity o)
        {
            WorldName w = o.TargetWorldRequired;
            if (w == WorldName.SunsetValley) w = sim.SimDescription.HomeWorld;
            return w == WorldName.Undefined || w == GameUtils.GetCurrentWorld();
        }

        // EA's own question also counts what another member of the household finished.
        static bool QswDoneByHim(OpportunityHistory hist, OpportunityNames guid)
        {
            Dictionary<ulong, bool> done = sQswDone == null ? null : sQswDone.GetValue(hist) as Dictionary<ulong, bool>;
            return done != null && done.ContainsKey((ulong)guid);
        }

        // An import with a Sim who can still be brought in (then #1168's wait takes it) or with a target that another Sim can stand in for.
        static bool QswImportWaits(OpportunityHistory.OpportunityExportInfo info, Opportunity o)
        {
            if (ShortcutOn("vacimportfix") && (VacDeferOf(info.OriginalTarget, info.TargetSimDescriptionId) == EaVacationCore.kImportDefer
                || VacDeferOf(info.OriginalSource, info.SourceSimDescriptionId) == EaVacationCore.kImportDefer)) return true;
            return QswTargetGone(info, o);
        }

        // Would EA's import find the source? If not it cancels with its message, whatever the target is.
        static bool QswSourceThere(OpportunityHistory.OpportunityExportInfo info)
        {
            Opportunity.SourceOrTargetInfo s = info.OriginalSource;
            if (s == null || s.ObjectId == ObjectGuid.InvalidObjectGuid || s.WorldId != GameUtils.GetCurrentWorld() || GlobalFunctions.ConvertGuidToObject<GameObject>(s.ObjectId) != null) return true;
            SimDescription d = SimDescription.Find(info.SourceSimDescriptionId);
            return (d != null && d.CreatedSim != null) || VacDeferOf(s, info.SourceSimDescriptionId) == EaVacationCore.kImportNotHere;
        }

        static bool QswHas(OpportunityManager m, OpportunityNames next, bool import)
        {
            foreach (QswHold h in sQswHeld) if (h.Mgr == m && h.Next == next && (h.Import != null) == import) return true;
            return false;
        }

        // The first look after a load, one line per quest slot with something in it.
        static void QswFound(OpportunityCategory cat, OpportunityNames last, string what)
        {
            if (!sQswLook || sQswLines++ >= 40) return;
            string line = cat + ", last given " + last + ": " + what;
            sQswSaid += (sQswSaid.Length == 0 ? "" : " | ") + line;
            DiagLine("questsimspawn: load: " + line);
        }

        // Null: this chained step was lost only because its Sim is not here. Only what is certain: EA gives the finished step once, this Sim finished
        // it himself (EA notes that for steps inside a chain), and nothing was given to him after it. A next step he refused, cancelled, failed or
        // finished was given, so it is not found here.
        static string QswNotWaiting(Sim sim, OpportunityManager m, OpportunityHistory hist, Opportunity prev, Opportunity next)
        {
            if (prev == null) return "not in the tables";
            if (next == null) return "has no next step";
            if (prev.RepeatLevel != Repeatability.Never && prev.RepeatLevel != Repeatability.OncePerHousehold) return "can be repeated, so finished now or earlier can't be told";
            if (prev.OpportunityCategory != next.OpportunityCategory) return "the next step is in another slot";
            if (prev.SharedData.mCompletionWinChance < 100) return "could have been lost";
            if (QswHas(m, next.Guid, false)) return "waits already";
            if (!QswDoneByHim(hist, prev.Guid)) return "not finished by him (cancelled, failed or a first step)";
            if (hist.HasCompletedOpportunity(sim, next.Guid)) return "the next step was finished before";
            if (hist.HasRejectedOpportunity(next.Guid)) return "the next step was refused";
            return QswWaitsForSim(sim, next) ? null : "the next step " + next.Guid + " needs no missing Sim, belongs to another world or has another condition that fails";
        }

        // After a load or a trip: what waits by EA's own saved data.
        static void QswFind()
        {
            if (Household.ActiveHousehold == null) return;  // sQswLook stays: looked for again at the next try
            try { QswFindAll(); }
            finally { sQswLook = false; }
        }

        static void QswFindAll()
        {
            if (sQswLook) { sQswSaid = ""; DiagLine("questsimspawn: load: looking for waiting quest steps"); }
            foreach (Sim sim in Household.ActiveHousehold.AllActors.ToArray())
            {
                OpportunityManager m = sim.OpportunityManager;
                if (m == null || sim.SimDescription == null || sim.SimDescription.OpportunityHistory == null) continue;
                OpportunityHistory hist = sim.SimDescription.OpportunityHistory;
                OpportunityHistory.OpportunityExportInfo[] now = hist.GetCurrentOpportunities();
                for (int i = 0; i < now.Length; i++)
                {
                    OpportunityCategory cat = (OpportunityCategory)i;
                    OpportunityNames last = hist.GetLastOpportunity(cat);
                    if (m.GetActiveOpportunity(cat) != null) { QswFound(cat, last, "a quest is running"); continue; }
                    // A loaded save has an entry for every slot; the empty ones carry no quest.
                    if (now[i] != null && now[i].Guid != OpportunityNames.Undefined)
                    {
                        if (VacIsHeld(m, now[i].Guid)) { QswFound(cat, last, "travelled quest " + now[i].Guid + " is held by vacimportfix"); QswPlace(SimDescription.Find(now[i].TargetSimDescriptionId)); QswPlace(SimDescription.Find(now[i].SourceSimDescriptionId)); continue; }  // held during the load
                        if (QswHas(m, now[i].Guid, true)) continue;
                        Opportunity o = OpportunityManager.GetStaticOpportunity(now[i].Guid);
                        if (o == null || !QswInWorld(sim, o)) { QswFound(cat, last, "travelled quest " + now[i].Guid + " belongs to another world"); continue; }
                        if (!QswImportWaits(now[i], o)) { QswFound(cat, last, "travelled quest " + now[i].Guid + " waits for nobody"); continue; }
                        QswFound(cat, last, "travelled quest " + now[i].Guid + " waits");
                        // After a trip this is only the time the entry was read at; EA would fail the quest as expired. Its own time limit starts with the import.
                        now[i].ExpirationTime = new DateAndTime(long.MaxValue);
                        QswAdd(m, OpportunityNames.Undefined, now[i].Guid, now[i].Chain, null, null, false, now[i]);
                        continue;
                    }
                    if (last == OpportunityNames.Undefined) continue;
                    Opportunity prev = OpportunityManager.GetStaticOpportunity(last);
                    Opportunity next = prev == null ? null : OpportunityManager.GetStaticOpportunity(prev.SharedData.mCompletionTriggerOpportunity);
                    string no = QswNotWaiting(sim, m, hist, prev, next);
                    QswFound(cat, last, no == null ? "finished, " + next.Guid + " waits" : no);
                    if (no != null) continue;
                    List<OpportunityNames> chain = new List<OpportunityNames>();
                    for (Opportunity p = prev; p != null && !chain.Contains(p.Guid); p = OpportunityManager.GetStaticOpportunity(p.SharedData.mParentOpportunity)) chain.Insert(0, p.Guid);
                    QswAdd(m, prev.Guid, next.Guid, chain, null, null, !prev.TriggerQuietly, null);
                }
            }
        }

        static void QswAdd(OpportunityManager m, OpportunityNames prev, OpportunityNames next, List<OpportunityNames> chain, OpportunityManager.OpportunityPropagateInfo src,
            OpportunityManager.OpportunityPropagateInfo tgt, bool allowReject, OpportunityHistory.OpportunityExportInfo import)
        {
            QswHold h = new QswHold();
            h.Mgr = m; h.Prev = prev; h.Next = next; h.Chain = chain; h.Src = src; h.Tgt = tgt; h.AllowReject = allowReject; h.Import = import;
            h.Until = SimClock.CurrentTime().Ticks + SimClock.ConvertToTicks(kQswGiveUp, TimeUnit.Hours);
            sQswHeld.Add(h);
            PatchCounters()[kQsw + 1]++;
            DiagLine("questsimspawn: " + next + " waits for a Sim who is not here");
        }

        // ---- the two places a quest is lost ----

        // Is a Sim who is not here the only reason? The step's own lines and the later steps' lines about such a Sim are out while EA's test runs.
        static bool QswWaitsForSim(Sim sim, Opportunity step)
        {
            if (!QswInWorld(sim, step)) return false;
            if (step.IsAvailable(sim)) return QswNeeds(step).Count > 0;  // the test passes, the target's setup did not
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
        static void QswMissed(OpportunityManager m, OpportunityNames guid, OpportunityManager.OpportunityPropagateInfo src, OpportunityManager.OpportunityPropagateInfo tgt,
            List<OpportunityNames> chain, bool allowReject)
        {
            if (m.Actor == null || chain == null || chain.Count == 0) return;
            Opportunity next = OpportunityManager.GetStaticOpportunity(guid);
            Opportunity prev = OpportunityManager.GetStaticOpportunity(chain[chain.Count - 1]);
            if (next == null || prev == null || m.GetActiveOpportunity(next.OpportunityCategory) != null) return;
            OpportunityHistory hist = m.Actor.SimDescription.OpportunityHistory;
            if (hist.GetLastOpportunity(prev.OpportunityCategory) == guid) return;  // offered, and the player said no
            if (QswHas(m, guid, false) || !QswWaitsForSim(m.Actor, next)) return;
            if (!ShortcutOn("questsimspawn")) { PatchCounters()[kQsw]++; return; }
            // The finished step had this slot until now, so it is the last one given; a load without this fix may have cleared the entry.
            if (prev.OpportunityCategory == next.OpportunityCategory) hist.SetLastOpportunityGiven(prev.Guid, prev.OpportunityCategory);
            QswAdd(m, prev.Guid, guid, new List<OpportunityNames>(chain), src, tgt, allowReject, null);
            QswStart();
        }

        // #1168's wait holds this import: its Sim is brought in a tick later, and the wait's listener then runs the import.
        static void QswWant(ulong descId)
        {
            if (descId == 0 || !ShortcutOn("questsimspawn")) return;
            SimDescription d = SimDescription.Find(descId);
            if (d == null || d.CreatedSim != null) return;
            if (!sQswWanted.Contains(d)) sQswWanted.Add(d);
            QswStart();
        }

        // The travelled target is gone or dead, and the quest asked for a role or a local, not for this Sim.
        static bool QswTargetGone(OpportunityHistory.OpportunityExportInfo info, Opportunity o)
        {
            Opportunity.SourceOrTargetInfo t = info.OriginalTarget;
            if (t == null || info.TargetSimDescriptionId == 0 || t.ObjectId == ObjectGuid.InvalidObjectGuid || t.WorldId != GameUtils.GetCurrentWorld()) return false;
            SimDescription d = SimDescription.Find(info.TargetSimDescriptionId);
            if (d != null && d.DeathStyle == SimDescription.DeathType.None) return false;
            if (d == null && GlobalFunctions.ConvertGuidToObject<GameObject>(t.ObjectId) != null) return false;
            return QswKind(QswTargetData(o)) != null && QswSourceThere(info);
        }

        static bool QswImportGone(OpportunityManager m, OpportunityHistory.OpportunityExportInfo info, OpportunityNames guid)
        {
            try
            {
                Opportunity o = OpportunityManager.GetStaticOpportunity(guid);
                if (o == null || m.Actor == null || m.HasOpportunity(o.OpportunityCategory) || !QswInWorld(m.Actor, o) || !QswTargetGone(info, o)) return false;
                if (ShortcutOn("questsimspawn")) return true;
                PatchCounters()[kQsw]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { QswError(e); return false; }
        }

        // The travel export has no expiry time (#1168): an import that waited here must not expire by the wait.
        static bool QswNotExpired(DateAndTime ends)
        {
            if (ends.Ticks == 0) return true;
            foreach (QswHold h in sQswHeld)
                if (sQswTrying && h.Import != null && h.Import.ExpirationTime.Ticks == ends.Ticks) return EaVacationCore.HeldNotExpired(ends.Ticks, h.Until - SimClock.ConvertToTicks(kQswGiveUp, TimeUnit.Hours));
            return false;
        }

        static void QswImportDone(OpportunityManager m, OpportunityHistory.OpportunityExportInfo info, OpportunityNames guid, bool ok)
        {
            try
            {
                if (!ok)
                {
                    if (!QswHas(m, guid, true)) { QswAdd(m, OpportunityNames.Undefined, guid, info.Chain, null, null, false, info); QswStart(); }
                    return;
                }
                PatchCounters()[kQsw + 6]++;
                Opportunity o = OpportunityManager.GetStaticOpportunity(guid);
                Opportunity now = o == null ? null : m.GetActiveOpportunity(o.OpportunityCategory);
                Sim target = now == null ? null : now.TargetObject as Sim;
                if (target == null) return;
                info.TargetSimDescriptionId = target.SimDescription.SimDescriptionId;  // the trip back looks for him, not for the old one
                now.SavedTargetName = now.GetTargetName();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { QswError(e); }
        }

        // ---- who is needed ----

        static string QswTargetData(Opportunity o)
        {
            OpportunityTargetTypes type = o.SharedData.mTargetType; string data = o.SharedData.mTargetData;
            if (type == OpportunityTargetTypes.PreviousTarget || type == OpportunityTargetTypes.PreviousSource)
                if (OpportunityManager.FindOriginalSourceOrTarget(o, type, out type, out data) == null) return null;
            return type == OpportunityTargetTypes.Sim ? data : null;
        }

        // "InRole,<role>[,<register>]", "VacationLocal[,...]": its parts without a leading gender. Else null.
        static string[] QswKind(string data)
        {
            if (string.IsNullOrEmpty(data)) return null;
            string[] p = data.Split(',');
            int at = p[0].Trim() == "Female" || p[0].Trim() == "Male" ? 1 : 0;
            if (p.Length <= at) return null;
            string[] r = new string[p.Length - at];
            for (int i = 0; i < r.Length; i++) r[i] = p[i + at].Trim();
            return (r[0] == "InRole" && r.Length > 1) || r[0] == "VacationLocal" ? r : null;
        }

        static List<string[]> QswNeeds(Opportunity o)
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
            string[] t = QswKind(QswTargetData(o));
            if (t != null) l.Add(t);
            return l;
        }

        static void QswBring(Sim actor, Opportunity o)
        {
            foreach (string[] n in QswNeeds(o))
            {
                if (n[0] == "InRole") QswBringRole(n);
                else if (actor.SocialComponent.FindSimsOfRelationshipType(OpportunityRelationshipTypes.VacationLocal, 1, n.Length == 4 ? new object[] { n[1], n[2], n[3] } : null, LongTermRelationshipTypes.Undefined, null).Count == 0) QswBringLocal();
            }
        }

        static bool QswRegisterFits(IRoleGiver g, string register)
        {
            if (string.IsNullOrEmpty(register)) return true;
            IShoppingRegister r = g as IShoppingRegister;
            return r != null && r.GetRegisterType.ToString() == register;
        }

        static void QswBringRole(string[] n)
        {
            string reg = n.Length > 2 ? n[2] : null;
            Role away = null;
            foreach (Role.RoleType t in Role.RoleTypes)
            {
                if (t.ToString() != n[1]) continue;
                foreach (Role r in RoleManager.GetRolesOfType(t))
                {
                    if (!QswRegisterFits(r.RoleGivingObject, reg)) continue;
                    if (r.SimInRole != null) return;
                    if (away == null) away = r;
                }
            }
            if (away != null)
            {
                foreach (SimDescription d in Household.EverySimDescription()) if (d.AssignedRole == away) { QswPlace(d); return; }
                return;
            }
            foreach (IRoleGiver g in Sims3.Gameplay.Queries.GetObjects<IRoleGiver>())
            {
                if (g.CurrentRole != null || g.RoleType.ToString() != n[1] || !g.InWorld || !QswRegisterFits(g, reg)) continue;
                RoleManager.sForceSimulate = true;  // EA's role task fills it now instead of in up to two hours (only in the shop's hours, as always)
                PatchCounters()[kQsw + 5]++;
                return;
            }
        }

        static void QswBringLocal()
        {
            foreach (SimDescription d in Household.AllSimsLivingInWorld())
            {
                if (d.AssignedRole != null || d.CreatedSim != null || !d.YoungAdultOrAbove || GameUtils.GetWorldType(d.HomeWorld) != WorldType.Vacation) continue;
                if (QswPlace(d)) return;
            }
        }

        static bool QswInShift(Role r)
        {
            IRoleGiverExtended x = r.RoleGivingObject as IRoleGiverExtended;
            if (x == null) return r.Data != null && r.Data.IsValidTimeForRole();
            float from, to;
            x.GetRoleTimes(out from, out to);
            return SimClock.IsTimeBetweenTimes(from, to);
        }

        // A Sim who exists as a description only. In his shift EA's own role start does it all. Before it he is placed like EA's role start places
        // him, without the role running: he is where he is after any shift, and the shift finds him in the world and makes no second Sim.
        static string sQswPlaced = "";  // what the last try to bring a Sim came to, for the check's result
        static bool QswPlace(SimDescription d)
        {
            sQswPlaced = "he may not be brought (in town, dead, on service, played, or away for a reason of EA's)";
            if (d == null || !d.IsValidDescription || d.CreatedSim != null || d.DeathStyle != SimDescription.DeathType.None || d.IsServicePerson || d.Household == null || d.Household.IsActive
                || d.IsEnrolledInBoardingSchool() || d.IsAwayForPassport || d.IsTimeTraveler || d.IsImaginaryFriend) return false;  // away for a reason of EA's
            Role r = d.AssignedRole;
            if (r != null && r.IsTryingToStartRole) { sQswPlaced = "EA is starting his role"; return true; }
            if (r != null && !r.IsActive && QswInShift(r) && sQswStart != null)
            {
                ((QswVoidFn)Fixes.Bind(typeof(QswVoidFn), r, sQswStart))();
                PatchCounters()[kQsw + 4]++;
                sQswPlaced = "his role was started";
                return true;
            }
            if (d.LotHome != null) d.SendSimHome();
            else d.Instantiate(LotManager.SelectRandomLotForNPCMoveIn(null));
            sQswPlaced = d.CreatedSim == null ? "EA made no body" : "placed";
            if (d.CreatedSim == null) { PatchCounters()[kQsw + 12]++; DiagLine("questsimspawn: EA made no body for a Sim who is waited for, tried again later"); return false; }
            PatchCounters()[kQsw + 3]++;
            return true;
        }

        // ---- the next try and the end ----

        static bool QswTry(QswHold h)
        {
            sQswTrying = true;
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
            finally { sQswTrying = false; }
        }

        static void QswGiveUp(QswHold h, Opportunity next)
        {
            Sim sim = h.Mgr.Actor;
            OpportunityHistory hist = sim.SimDescription.OpportunityHistory;
            // EA's own marks: given (chained step), no longer held (import). So it does not come back after a load.
            if (h.Import != null) hist.RemoveCurrentOpportunity(next.OpportunityCategory);
            else { Opportunity prev = OpportunityManager.GetStaticOpportunity(h.Prev); hist.SetLastOpportunityGiven(h.Next, prev.OpportunityCategory); }
            PatchCounters()[kQsw + 8]++;
            DiagLine("questsimspawn: " + h.Next + " given up, its Sim did not come");
            sim.ShowTNSIfSelectable(Localization.LocalizeString(sim.IsFemale, "Gameplay/Opportunities:CannotCompleteOpportunity", sim, next.Name), StyledNotification.NotificationStyle.kGameMessagePositive, ObjectGuid.InvalidObjectGuid, sim.ObjectId);
        }

        // run: the wiring. result: the counters. look: the look after a load once more (a test puts its lines into the quest tables only after the load).
        public static object QuestSimSpawnCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string s = "questsimspawn result (switch " + (ShortcutOn("questsimspawn") ? "on" : "off") + "): would " + kQsw + "=" + c[kQsw] + ", fixed " + (kQsw + 1) + "=" + c[kQsw + 1] + ", errors " + (kQsw + 2) + "=" + c[kQsw + 2]
                    + ", placed " + c[kQsw + 3] + ", role starts " + c[kQsw + 4] + ", role task asked " + c[kQsw + 5] + ", other target " + c[kQsw + 6] + ", added " + c[kQsw + 7] + ", given up " + c[kQsw + 8] + ", waiting " + sQswHeld.Count + ", last given kept " + c[kQsw + 9] + ", would be cleared " + c[kQsw + 10] + ", tries " + c[kQsw + 11] + ", no body made " + c[kQsw + 12];
                DiagLine(s);
                return s + "; the last Sim to bring: " + (sQswPlaced.Length == 0 ? "none" : sQswPlaced) + "; the last look said: " + sQswSaid;
            }
            if (what == "look")
            {
                string first = sQswLook ? "is still to come" : "ran: " + (sQswSaid.Length == 0 ? "nothing to say" : sQswSaid);
                sQswLook = true; sQswLines = 0;
                QswStart();
                return "questsimspawn look: the first one after the load " + first + "; looking again";
            }
            bool ok = EpSwapCount(typeof(QckHook)) == 1 && EpSwapCount(typeof(VacImportHook)) == 1 && EpSwapCount(typeof(QswFixupHook)) == 1 && sQswOldDone != null && sQswOldLast != null && sQswStart != null;
            return "questsimspawn check: hooks and role start " + (ok ? "there" : "missing") + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
        }
    }
}
