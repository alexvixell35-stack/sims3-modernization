using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // npcstallend (tuning kNpcStallEnd, default off; kNpcStallEndHours 3; docs/649).
    // [measured, health.jsonl, OFF/sweep runs phase-20261115..19] NPCs stand for 6-23 sim-hours in one interaction instance
    // that never ends: PlayCatch (two children, 23 h overnight), WorkOut (18-24 h), Take Out Trash, Get Bills, Switch To
    // Outfit, Visit Community Lot (still at the venue), Dance Together. The watchdog's [48] stationary rule resets such a Sim
    // only after a whole sim-day (SetObjectToReset).
    // [verified, decompiled] PlayCatchObject.PlayCatchInteraction.RunPostRoute loops `while (!HasExitReason(Default))
    // PlayCatchLoop()` and never calls InteractionInstance.UpdateLoop, so EA's fun exit, stress exit and the 3 sim-hour
    // TimeoutForFunOrStressInteractions never apply, and the low-LOD cap of Interaction.DoLoop is not reached either: only a
    // cancel or a higher-priority push ends it. WorkOut, Get Bills and Take Out Trash have the same frozen motives as the
    // docs/601 outfit waits: their task sits in Sim.SwitchOutfitHelper.Wait (WorkOut's GoingToWorkOut change; the route-time
    // GoingOutside change), which ignores exit reasons, so a cancel cannot reach it; outfitwaitend ends those (own cause) and,
    // with this switch on, the "cleared" cause it left alone (OutfitWait.cs OutfitWaitEndTry, docs/649 §3).
    // This fix: every 10 sim-minutes a pass over LotManager.Actors tracks each Sim's head interaction instance and position.
    // A Sim that kept the same instance within 1 m for more than kNpcStallEndHours gets one EA cancel of that instance
    // (InteractionQueue.CancelInteraction(head, false): CanceledByScript on the actor, the interaction's own exit runs, so
    // postures, animations, linked partners (FinishLinkedInteraction) and commodity updates clean up as for a player cancel).
    // Never twice on one instance: a cancel that did not take is counted and left to the watchdog's sim-day reset.
    // Left alone: the allowed kinds of NpcStallEndCore.Kind (sleep, work or school, performing, service roles, fishing,
    // reading, watching), Sims routing, in a rabbit hole posture, parented (vehicle, boat, helm, carried), with a role, babies
    // and toddlers, and Sims whose task is inside an outfit wait (outfitwaitend's).
    // Household rule: HouseholdExempt and IsPlayerSim (household, selected, selectable, unknown scope) are never touched.
    // Counters [4100] ended, [4101] exempt, [4102] skipped (allowed kind or busy), [4103] errors, [4104] cancels that did not
    // take, [4105] left to outfitwaitend (outfit wait), [4106] cleared outfit waits ended (OutfitWait.cs), [4107] passes.
    // Each stall is counted once. Log "npcstallend: <name> <definition> stuck H sim-h, ended", capped.
    public static partial class Fixes
    {
        const int kNse = 4100;
        // docs/2002 §3 (2026-12-12): [9612-9615] exempt stalls by kind (household / player joint / pushed in a situation / pushed
        // with no situation), [9616] orphans ended (npcstallendorphan on), [9617] orphans that would be judged (off), [9618] errors.
        const int kNseOrphan = 9612;
        sealed class NseTrack { public WeakReference Head; public Vector3 Pos; public long Since; public int Verdict = -1; public bool Tried; }
        static readonly Dictionary<ulong, NseTrack> sNse = new Dictionary<ulong, NseTrack>();
        static readonly Dictionary<ulong, int> sNseOutfitWait = new Dictionary<ulong, int>();  // Sim object id -> outfit waits in progress (OutfitWait.cs)
        static AlarmHandle sNseAlarm = AlarmHandle.kInvalidHandle;
        static int sNseMinute = -1, sNseLogged, sNseLines;

        static void NseLog(string s)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sNseMinute) { sNseMinute = minute; sNseLogged = 0; }
            if (sNseLogged++ < 10 && sNseLines++ < 300) DiagLine("npcstallend: " + s);
        }

        // OutfitWait.cs WaitHook: a Sim's task enters / leaves SwitchOutfitHelper.Wait (sim thread)
        static void NseOutfitWait(Sim s, bool enter)
        {
            if (s == null) return;
            ulong id = s.ObjectId.Value;
            int n;
            sNseOutfitWait.TryGetValue(id, out n);
            n += enter ? 1 : -1;
            if (n > 0) sNseOutfitWait[id] = n; else sNseOutfitWait.Remove(id);
        }

        // every world load (from UfTpCleanupWorldLoad, sim thread)
        static void NpcStallWorldLoad()
        {
            sNse.Clear(); sNseOutfitWait.Clear();
            if (AlarmManager.Global == null) return;
            if (sNseAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sNseAlarm);
            sNseAlarm = AlarmManager.Global.AddAlarmRepeating(10f, TimeUnit.Minutes, delegate { try { NsePass(); } catch (Exception) { PatchCounters()[kNse + 3]++; } },
                10f, TimeUnit.Minutes, "Ts3Fixes.NpcStallEnd", AlarmType.NeverPersisted, null);
        }

        static void NsePass()
        {
            if (!ShortcutOn("npcstallend")) { if (sNse.Count > 0) sNse.Clear(); return; }
            int[] c = PatchCounters();
            c[kNse + 7]++;
            long now = SimClock.CurrentTicks;
            double limit = NpcStallEndCore.Limit(Instantiator.kNpcStallEndHours);
            Dictionary<ulong, bool> live = new Dictionary<ulong, bool>();
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try { if (s != null && !s.HasBeenDestroyed && s.SimDescription != null) { live[s.ObjectId.Value] = true; NseSim(s, now, limit, c); } }
                catch (Exception) { c[kNse + 3]++; }
            }
            List<ulong> gone = null;
            foreach (ulong id in sNse.Keys) if (!live.ContainsKey(id)) (gone ?? (gone = new List<ulong>())).Add(id);
            if (gone != null) foreach (ulong id in gone) sNse.Remove(id);
        }

        static readonly System.Reflection.FieldInfo sNseJammers = typeof(JamController).GetField("mJammers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        static bool NseExemptSim(Sim o, Sim self) { return o != null && o != self && (HouseholdExempt(o) || IsPlayerSim(o)); }

        // The head instance involves a household / selected Sim (its target, its linked instance's actor or target, a
        // co-user of its target object, a member of the same jam), or runs above Autonomous priority (pushed by a
        // situation, a role or an order, not chosen by autonomy). EA's cancel also ends the linked side
        // (FinishLinkedInteraction), so such an instance is left alone. Any doubt = exempt.
        static bool NseJoint(Sim s, InteractionInstance head) { bool above; return NsePlayerJoint(s, head, out above) || above; }

        // NseJoint's two halves (docs/2002 §3): true = a household / selected Sim takes part (or doubt); above: the instance
        // runs above Autonomous priority.
        static bool NsePlayerJoint(Sim s, InteractionInstance head, out bool above)
        {
            above = false;
            try
            {
                IGameObject target = head.Target;
                InteractionInstance linked = head.LinkedInteractionInstance;
                bool linkedExempt = linked != null && (NseExemptSim(linked.InstanceActor, s) || NseExemptSim(linked.Target as Sim, s));
                bool userExempt = false;
                GameObject obj = target as GameObject;
                if (obj != null && !(obj is Sim))
                {
                    List<Sim> users = obj.ActorsUsingMe;
                    if (users != null) foreach (Sim u in new List<Sim>(users)) if (NseExemptSim(u, s)) { userExempt = true; break; }
                    BandInstrument inst = obj as BandInstrument;
                    JamController jam = inst != null ? inst.JamController : null;
                    if (!userExempt && jam != null)
                    {
                        // the other members of the jam (each on an own instrument); the list unreadable = doubt = exempt
                        List<JamInfo> members = sNseJammers != null ? sNseJammers.GetValue(jam) as List<JamInfo> : null;
                        if (members == null) userExempt = true;
                        else foreach (JamInfo j in new List<JamInfo>(members)) if (j != null && NseExemptSim(j.Actor, s)) { userExempt = true; break; }
                    }
                }
                above = NpcStallEndCore.Joint(false, false, false, (int)head.GetPriority().Level, (int)InteractionPriorityLevel.Autonomous);
                return NpcStallEndCore.Joint(NseExemptSim(target as Sim, s), linkedExempt, userExempt, 0, 1);
            }
            catch (ResetException) { throw; }
            catch (Exception) { return true; }
        }

        static void NseSim(Sim s, long now, double limit, int[] c)
        {
            ulong id = s.ObjectId.Value;
            InteractionInstance head = s.InteractionQueue != null ? s.InteractionQueue.GetHeadInteraction() : null;
            NseTrack t;
            if (head == null) { sNse.Remove(id); return; }
            bool known = sNse.TryGetValue(id, out t);
            bool same = known && t.Head != null && object.ReferenceEquals(t.Head.Target, head);
            if (!known || NpcStallEndCore.Progress(same, (s.Position - t.Pos).Length()) || t.Since > now)
            {
                sNse[id] = new NseTrack { Head = new WeakReference(head), Pos = s.Position, Since = now };
                return;
            }
            double hours = SimClock.ConvertFromTicks(now - t.Since, TimeUnit.Hours);
            if (hours <= limit) return;
            bool household = HouseholdExempt(s) || IsPlayerSim(s);  // household rule: unknown scope counts as household
            bool above = false, playerJoint = false;
            if (!household) playerJoint = NsePlayerJoint(s, head, out above);  // a player Sim's joint activity or an ordered instance is never ended
            bool exempt = household || playerJoint || above;
            string def = NseDefName(head);
            SimDescription d = s.SimDescription;
            bool busy = !household && (s.IsRouting || s.SimInRabbitHolePosture || s.Parent != null || d.AssignedRole != null || d.ToddlerOrBelow);
            bool outfit = sNseOutfitWait.ContainsKey(id);
            // docs/2002 §3: why an exempt stall is exempt; npcstallendorphan judges a pushed instance whose Sim has no situation left
            int exKind = !exempt ? -1 : NpcStallEndCore.ExemptKind(household, playerJoint, above, household || playerJoint || NseInSituation(s));
            int v = NpcStallEndCore.Decide(exempt, hours, limit, exempt ? null : NpcStallEndCore.Kind(def), busy, outfit, t.Tried);
            if (v == NpcStallEndCore.kExempt && exKind == NpcStallEndCore.kExOrphan)
            {
                int vo = NpcStallEndCore.DecideOrphan(ShortcutOn("npcstallendorphan"), exKind, hours, limit, NpcStallEndCore.Kind(def), busy, outfit, t.Tried);
                if (vo == NpcStallEndCore.kEnd)
                {
                    t.Tried = true;
                    t.Verdict = vo;
                    s.InteractionQueue.CancelInteraction(head, false);  // the same EA cancel as below
                    c[kNseOrphan + 4]++;
                    NseLog(s.FullName + " " + def + " stuck " + hours.ToString("0.0") + " sim-h, pushed with no situation left, ended (npcstallendorphan)");
                    return;
                }
                if (vo != NpcStallEndCore.kExempt) v = vo;  // the orphan answers as an autonomous stall would (wait, kept kind, tried)
                else if (t.Verdict != v && NpcStallEndCore.DecideOrphan(true, exKind, hours, limit, NpcStallEndCore.Kind(def), busy, outfit, t.Tried) == NpcStallEndCore.kEnd)
                    c[kNseOrphan + 5]++;  // off: would end it (once per stall: t.Verdict is set to kExempt below)
            }
            if (v == NpcStallEndCore.kWait) return;
            if (v == NpcStallEndCore.kEnd)
            {
                t.Tried = true;
                t.Verdict = v;
                s.InteractionQueue.CancelInteraction(head, false);  // EA's cancel: CanceledByScript, the interaction's own exit
                c[kNse]++;
                NseLog(s.FullName + " " + def + " stuck " + hours.ToString("0.0") + " sim-h, ended");
                return;
            }
            if (t.Verdict == v) return;  // each stall counted once per verdict
            t.Verdict = v;
            switch (v)
            {
                case NpcStallEndCore.kExempt: c[kNse + 1]++; if (exKind >= 0) c[kNseOrphan + exKind]++; break;
                case NpcStallEndCore.kSkipKind: c[kNse + 2]++; break;
                case NpcStallEndCore.kSkipOutfit: c[kNse + 5]++; break;
                case NpcStallEndCore.kTried:
                    c[kNse + 4]++;
                    NseLog(s.FullName + " " + def + " stuck " + hours.ToString("0.0") + " sim-h, cancel did not take (left to the watchdog)");
                    break;
            }
        }

        // the Sim is in at least one situation (no component or unreadable = in one: doubt keeps EA's)
        static bool NseInSituation(Sim s)
        {
            try
            {
                SituationComponent sc = s.Autonomy != null ? s.Autonomy.SituationComponent : null;
                return sc == null || sc.Situations == null || sc.Situations.Count > 0;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNseOrphan + 6]++; return true; }
        }

        // Harness check (read only, except the TEST-ONLY age: aid of the forced repro npcstallendorphan-force-{off,on}, docs/2002 §3).
        //   result | where:<full name> | age:<full name>
        // age: sets the tracked stall's start back past the limit (the 3 sim-hour wait cannot fit a short load); the next 10
        // sim-minute pass judges the stall as it would after a real 3 sim-hour stall. Nothing else changes.
        public static object NpcStallEndCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == null || what == "result")
            {
                // the standard line, also to ts3native.log (queue logRequire reads the log); the long line stays first (repro regexes)
                string std = "npcstallendorphan result (switch " + (ShortcutOn("npcstallendorphan") ? "on" : "off") + "): would " + (kNseOrphan + 5) + "=" + c[kNseOrphan + 5]
                    + ", fixed " + (kNseOrphan + 4) + "=" + c[kNseOrphan + 4] + ", errors " + (kNseOrphan + 6) + "=" + c[kNseOrphan + 6]
                    + ", exempt orphan " + (kNseOrphan + 3) + "=" + c[kNseOrphan + 3] + ", npcstallend errors " + (kNse + 3) + "=" + c[kNse + 3];
                DiagLine(std);
                return "npcstallend (switch " + (ShortcutOn("npcstallend") ? "on" : "off") + ", orphan switch " + (ShortcutOn("npcstallendorphan") ? "on" : "off")
                    + "): passes " + c[kNse + 7] + ", ended " + c[kNse] + ", exempt " + c[kNse + 1] + " (household " + c[kNseOrphan] + ", player joint " + c[kNseOrphan + 1]
                    + ", pushed in a situation " + c[kNseOrphan + 2] + ", pushed with no situation " + c[kNseOrphan + 3] + "), orphans ended " + c[kNseOrphan + 4]
                    + ", off: would end " + c[kNseOrphan + 5] + ", skipped " + c[kNse + 2] + ", errors " + c[kNse + 3] + " / " + c[kNseOrphan + 6] + " | " + std;
            }
            bool age = what.StartsWith("age:", StringComparison.Ordinal);
            if (!age && !what.StartsWith("where:", StringComparison.Ordinal)) return "npcstallend check: result | where:<full name> | age:<full name>";
            Sim s = UsmSim(what.Substring(age ? 4 : 6));
            if (s == null) return (age ? "age" : "where") + ": Sim not found";
            InteractionInstance head = s.InteractionQueue != null ? s.InteractionQueue.GetHeadInteraction() : null;
            NseTrack t;
            bool tracked = sNse.TryGetValue(s.ObjectId.Value, out t) && t.Head != null && head != null && ReferenceEquals(t.Head.Target, head);
            long now = SimClock.CurrentTicks;
            double limit = NpcStallEndCore.Limit(Instantiator.kNpcStallEndHours);
            if (age && tracked && t.Verdict < 0) t.Since = now - SimClock.ConvertToTicks((float)(limit + 0.25), TimeUnit.Hours);
            SimDescription d = s.SimDescription;
            int sits = -1;
            try { SituationComponent sc = s.Autonomy != null ? s.Autonomy.SituationComponent : null; sits = sc != null && sc.Situations != null ? sc.Situations.Count : -1; }
            catch (Exception) { }
            string head1 = head == null ? "no head interaction" : "head " + NseDefName(head) + " priority " + head.GetPriority().Level + (head.Target is Sim ? " target " + ((Sim)head.Target).FullName : "");
            string state = s.FullName + ", " + head1 + ", situations " + sits + ", role " + (d != null && d.AssignedRole != null ? d.AssignedRole.GetType().Name : "none")
                + ", routing " + (s.IsRouting ? "yes" : "no") + ", " + (tracked ? "tracked " + SimClock.ConvertFromTicks(now - t.Since, TimeUnit.Hours).ToString("0.00") + " sim-h, verdict "
                + (t.Verdict < 0 ? "none" : t.Verdict == NpcStallEndCore.kEnd ? "ended" : t.Verdict == NpcStallEndCore.kExempt ? "exempt" : t.Verdict.ToString()) : "not tracked");
            if (!age) return "where: " + state;
            return tracked && t.Verdict < 0 ? "age: set back past the " + limit.ToString("0.#") + " sim-h limit: " + state : "age: not set (" + (tracked ? "already judged" : "not tracked yet") + "): " + state;
        }

        static string NseDefName(InteractionInstance head)
        {
            try
            {
                if (head.InteractionDefinition != null) return head.InteractionDefinition.GetType().FullName;
            }
            catch (Exception) { }
            return head.GetType().FullName;
        }
    }
}
