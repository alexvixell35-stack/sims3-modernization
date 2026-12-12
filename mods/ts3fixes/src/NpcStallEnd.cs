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
    // Each stall is counted once. Log "npcstallend: <name> <definition> stuck H sim-h, ended; ea3h: ..." (why EA's own 3 h
    // exit did not fire, NpcLoopExit.cs NleWhy, docs/719), capped.
    // npcstallfinished (sub-switch, default off; docs/719 §11): a cut that falls due while EA's ExitReason.Finished is set on
    // the Sim (EA already ended the loop; the Sim is in EA's exit steps) waits until kNpcStallEndHours after the first pass
    // that saw the flag. Counters [9620] held, [9621] cuts into EA's exit with the switch off, [9622] cuts after the hold,
    // [9623] held stalls that left the head without our cut.
    public static partial class Fixes
    {
        const int kNse = 4100;
        // docs/745 §3 (2026-12-12): [9612-9615] exempt stalls by kind (household / player joint / pushed in a situation / pushed
        // with no situation), [9616] orphans ended (npcstallendorphan on), [9617] orphans that would be judged (off), [9618] errors.
        const int kNseOrphan = 9612;
        const int kNsf = 9620;  // npcstallfinished (docs/719 §11): held / would hold (off) / cut after the hold / held stalls that left the head
        sealed class NseTrack { public WeakReference Head; public Vector3 Pos; public long Since; public int Verdict = -1; public bool Tried; public long FinishedAt = -1; public bool FinHeld; }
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
            NslWorldLoad();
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

        // NseJoint's two halves (docs/745 §3): true = a household / selected Sim takes part (or doubt); above: the instance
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
            bool known = sNse.TryGetValue(id, out t);
            if (head == null)
            {
                if (known && t.FinHeld && !t.Tried) c[kNsf + 3]++;  // npcstallfinished: a held stall that ended without our cut
                sNse.Remove(id);
                return;
            }
            bool same = known && t.Head != null && object.ReferenceEquals(t.Head.Target, head);
            if (!known || NpcStallEndCore.Progress(same, (s.Position - t.Pos).Length()) || t.Since > now)
            {
                if (known && t.FinHeld && !t.Tried) c[kNsf + 3]++;  // npcstallfinished: a held stall that ended without our cut
                sNse[id] = new NseTrack { Head = new WeakReference(head), Pos = s.Position, Since = now };
                return;
            }
            if (t.FinishedAt < 0 && NpcStallEndCore.FinishedSet((int)s.ExitReason)) t.FinishedAt = now;  // first pass that saw EA's Finished flag
            WwdSim(s, head);  // watchwaitdead (WatchWaitDead.cs): dead watcher listeners off a performer's watcher wait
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
            // docs/745 §3: why an exempt stall is exempt; npcstallendorphan judges a pushed instance whose Sim has no situation left
            int exKind = !exempt ? -1 : NpcStallEndCore.ExemptKind(household, playerJoint, above, household || playerJoint || NseInSituation(s));
            int v = NpcStallEndCore.Decide(exempt, hours, limit, exempt ? null : NpcStallEndCore.Kind(def), busy, outfit, t.Tried);
            if (v == NpcStallEndCore.kExempt && exKind == NpcStallEndCore.kExOrphan)
            {
                int vo = NpcStallEndCore.DecideOrphan(ShortcutOn("npcstallendorphan"), exKind, hours, limit, NpcStallEndCore.Kind(def), busy, outfit, t.Tried);
                if (vo == NpcStallEndCore.kEnd)
                {
                    int fin = NsfGate(s, t, now, limit, hours, def, c);  // npcstallfinished composes: an orphan in EA's exit is held too
                    if (fin < 0) return;
                    t.Tried = true;
                    t.Verdict = vo;
                    s.InteractionQueue.CancelInteraction(head, false);  // the same EA cancel as below
                    c[kNseOrphan + 4]++;
                    NseLog(s.FullName + " " + def + " stuck " + hours.ToString("0.0") + " sim-h, pushed with no situation left, ended (npcstallendorphan)" + NsfNote(fin));
                    return;
                }
                if (vo != NpcStallEndCore.kExempt) v = vo;  // the orphan answers as an autonomous stall would (wait, kept kind, tried)
                else if (t.Verdict != v && NpcStallEndCore.DecideOrphan(true, exKind, hours, limit, NpcStallEndCore.Kind(def), busy, outfit, t.Tried) == NpcStallEndCore.kEnd)
                    c[kNseOrphan + 5]++;  // off: would end it (once per stall: t.Verdict is set to kExempt below)
            }
            if (v == NpcStallEndCore.kWait) return;
            if (v == NpcStallEndCore.kEnd)
            {
                int fin = NsfGate(s, t, now, limit, hours, def, c);  // npcstallfinished (docs/719 §11)
                if (fin < 0) return;
                t.Tried = true;
                t.Verdict = v;
                string why = NleWhy(s, head);  // docs/719: why EA's own 3 h exit did not fire (read before the cancel)
                NslRec step = NslBefore(s, head, def);  // npcstallendlog (docs/719 §9): the cancel's step log, log only
                s.InteractionQueue.CancelInteraction(head, false);  // EA's cancel: CanceledByScript, the interaction's own exit
                NslAfter(step, s, head);
                c[kNse]++;
                NseLog(s.FullName + " " + def + " stuck " + hours.ToString("0.0") + " sim-h, ended"
                    + NsfNote(fin) + why);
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

        // npcstallfinished (docs/719 §11), for every npcstallend cut (the autonomous one and npcstallendorphan's): a cut that
        // falls due while EA's Finished flag was seen on this head waits the limit from that pass. -1 = held (no cut this
        // pass), else the FinishedVerdict the cut runs with (counted).
        static int NsfGate(Sim s, NseTrack t, long now, double limit, double hours, string def, int[] c)
        {
            int fin = NpcStallEndCore.FinishedVerdict(ShortcutOn("npcstallfinished"), t.FinishedAt >= 0,
                t.FinishedAt >= 0 ? SimClock.ConvertFromTicks(now - t.FinishedAt, TimeUnit.Hours) : 0, limit);
            if (fin == NpcStallEndCore.kFinHold)
            {
                if (!t.FinHeld)
                {
                    t.FinHeld = true;
                    c[kNsf]++;
                    NseLog(s.FullName + " " + def + " stuck " + hours.ToString("0.0") + " sim-h, held: EA's Finished flag seen "
                        + SimClock.ConvertFromTicks(now - t.FinishedAt, TimeUnit.Hours).ToString("0.0") + " sim-h ago (npcstallfinished)");
                }
                return -1;
            }
            if (fin == NpcStallEndCore.kFinWould) c[kNsf + 1]++;
            else if (fin == NpcStallEndCore.kFinCutAfter) c[kNsf + 2]++;
            return fin;
        }

        static string NsfNote(int fin)
        {
            return fin == NpcStallEndCore.kFinWould ? " (in EA's exit: Finished flag set, npcstallfinished off)"
                : fin == NpcStallEndCore.kFinCutAfter ? " (Finished flag seen past the limit too)" : "";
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
