using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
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
    // docs/998: "did not take" is said only when the same head is still there NpcStallEndCore.kTriedGraceMinutes (30) after
    // the cancel. One pass (10) was too early: a cancelled strength workout finishes its repetition and plays its exit
    // first, and 18 of 95 were counted as failures although the Sim left (5 soaks, 2026-12-05). A head that leaves more
    // than 10 sim-minutes after the cancel is counted as a slow exit [7373], with the minutes and the target in the log.
    // Left alone: the allowed kinds of NpcStallEndCore.Kind (sleep, work or school, performing, service roles, fishing,
    // reading, watching), Sims routing, in a rabbit hole posture, parented (vehicle, boat, helm, carried), with a role, babies
    // and toddlers, and Sims whose task is inside an outfit wait (outfitwaitend's).
    // Household rule (docs/1024 §3, Rodney 2026-12-19): the deadline applies to every Sim, but a household, selected or
    // unknown-scope Sim gets kHouseholdHours (12) and keeps a player-ordered interaction without limit (NpcStallEndCore.Ordered).
    // Counters [4100] ended, [4101] household Sim's ordered interaction kept past 12 h, [4102] skipped (allowed kind or busy), [4103] errors, [4104] cancels that did not
    // take, [4105] left to outfitwaitend (outfit wait), [4106] cleared outfit waits ended (OutfitWait.cs), [4107] passes.
    // Each stall is counted once. Log "npcstallend: <name> <definition> stuck H sim-h, ended; ea3h: ..." (why EA's own 3 h
    // exit did not fire, NpcLoopExit.cs NleWhy, docs/719), capped.
    // The pass also runs with only houseboatwaitlog on, then it tracks and logs (HbhStall, HouseboatWait.cs) and cancels nothing.
    // With houseboathelmend on it also asks HbeTry (HouseboatWait.cs, docs/711 §7) for an unseen NPC's still Helm+ReturnToPort.
    public static partial class Fixes
    {
        const int kNse = 4100;
        sealed class NseTrack { public WeakReference Head; public Vector3 Pos; public long Since, TriedAt; public int Verdict = -1; public bool Tried, HelmDone, HelmEndDone; public string What; }
        const int kNseSlowExit = 7373;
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
            bool on = ShortcutOn("npcstallend"), helmLog = ShortcutOn("houseboatwaitlog");  // houseboatwaitlog: the helm step log only (HouseboatWait.cs)
            bool helmEnd = ShortcutOn("houseboathelmend");  // houseboathelmend: an unseen NPC's still Helm+ReturnToPort (HouseboatWait.cs, docs/711 §7)
            if (!on && !helmLog && !helmEnd) { if (sNse.Count > 0) sNse.Clear(); return; }
            int[] c = PatchCounters();
            if (on) c[kNse + 7]++;
            long now = SimClock.CurrentTicks;
            double limit = NpcStallEndCore.Limit(Instantiator.kNpcStallEndHours);
            Dictionary<ulong, bool> live = new Dictionary<ulong, bool>();
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try { if (s != null && !s.HasBeenDestroyed && s.SimDescription != null) { live[s.ObjectId.Value] = true; NseSim(s, now, limit, c, on, helmLog); } }
                catch (Exception) { c[kNse + 3]++; }
            }
            List<ulong> gone = null;
            foreach (ulong id in sNse.Keys) if (!live.ContainsKey(id)) (gone ?? (gone = new List<ulong>())).Add(id);
            if (gone != null) foreach (ulong id in gone) sNse.Remove(id);
        }

        static void NseSim(Sim s, long now, double limit, int[] c, bool on, bool helmLog)
        {
            ulong id = s.ObjectId.Value;
            InteractionInstance head = s.InteractionQueue != null ? s.InteractionQueue.GetHeadInteraction() : null;
            NseTrack t;
            bool known = sNse.TryGetValue(id, out t);
            bool same = known && head != null && t.Head != null && object.ReferenceEquals(t.Head.Target, head);
            if (known && t.Tried && t.Verdict != NpcStallEndCore.kTried)
            {
                double left = SimClock.ConvertFromTicks(now - t.TriedAt, TimeUnit.Minutes);
                if (NpcStallEndCore.SlowExit(true, same, left))
                {
                    c[kNseSlowExit]++;
                    NseLog(s.FullName + " " + t.What + " left " + left.ToString("0") + " sim-min after the cancel (slow exit)");
                }
            }
            if (head == null) { sNse.Remove(id); return; }
            if (!known || NpcStallEndCore.Progress(same, (s.Position - t.Pos).Length()) || t.Since > now)
            {
                sNse[id] = new NseTrack { Head = new WeakReference(head), Pos = s.Position, Since = now };
                return;
            }
            double hours = SimClock.ConvertFromTicks(now - t.Since, TimeUnit.Hours);
            if (helmLog && !t.HelmDone) t.HelmDone = HbhStall(s, head, hours, false);
            if (!t.HelmEndDone && ShortcutOn("houseboathelmend") && HbeTry(s, head, hours, ref t.HelmEndDone)) return;  // ended: the instance is gone
            if (!on || hours <= limit) return;
            bool household = IsPlayerSim(s);  // household, selected, unknown scope; covers HouseholdExempt, which is never wider
            bool ordered;
            string prio = NseOrdered(head, out ordered);
            bool linkOrdered = false;
            int link = NpcStallEndCore.kLinkNone;
            try
            {
                InteractionInstance li = head.LinkedInteractionInstance;
                if (li != null)
                {
                    Sim ps = li.InstanceActor;
                    if (ps == null) link = NpcStallEndCore.kLinkUnreadable;
                    else if (IsPlayerSim(ps)) { link = NpcStallEndCore.kLinkPlayer; NseOrdered(li, out linkOrdered); }
                    else link = NpcStallEndCore.kLinkNpc;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { link = NpcStallEndCore.kLinkUnreadable; }  // EA's cancel ends the partner's half too: unreadable counts as ordered
            NpcStallEndCore.WithLink(link, linkOrdered, ref household, ref ordered);
            string def = NseDefName(head);
            SimDescription d = s.SimDescription;
            bool busy = s.IsRouting || s.SimInRabbitHolePosture || s.Parent != null || d.AssignedRole != null || d.ToddlerOrBelow;
            bool outfit = sNseOutfitWait.ContainsKey(id);
            int v = NpcStallEndCore.Decide(household, ordered, hours, limit, NpcStallEndCore.Kind(def), busy, outfit, t.Tried,
                t.Tried ? SimClock.ConvertFromTicks(now - t.TriedAt, TimeUnit.Minutes) : 0);
            if (v == NpcStallEndCore.kWait) return;
            string who = "; " + (household ? "household" : "NPC") + ", priority " + prio + ", limit " + NpcStallEndCore.LimitFor(household, limit).ToString("0.#") + " h";
            if (v == NpcStallEndCore.kEnd)
            {
                t.Tried = true;
                t.TriedAt = now;
                t.What = def + NseTarget(head);
                t.Verdict = v;
                if (helmLog) HbhStall(s, head, hours, true);  // log only, before the cancel changes the state
                string why = NleWhy(s, head);  // docs/719: why EA's own 3 h exit did not fire (read before the cancel)
                NslRec step = NslBefore(s, head, def);  // npcstallendlog (docs/719 §9): the cancel's step log, log only
                s.InteractionQueue.CancelInteraction(head, false);  // EA's cancel: CanceledByScript, the interaction's own exit
                NslAfter(step, s, head);
                c[kNse]++;
                NseLog(s.FullName + " " + def + NseTarget(head) + " stuck " + hours.ToString("0.0") + " sim-h, ended" + why + who);
                return;
            }
            if (t.Verdict == v) return;  // each stall counted once per verdict
            t.Verdict = v;
            switch (v)
            {
                case NpcStallEndCore.kExempt:
                    c[kNse + 1]++;
                    NseLog(s.FullName + " " + def + " still " + hours.ToString("0.0") + " sim-h, kept (ordered)" + who);
                    break;
                case NpcStallEndCore.kSkipKind: c[kNse + 2]++; break;
                case NpcStallEndCore.kSkipOutfit: c[kNse + 5]++; break;
                case NpcStallEndCore.kTried:
                    c[kNse + 4]++;
                    NseLog(s.FullName + " " + def + NseTarget(head) + " stuck " + hours.ToString("0.0") + " sim-h, cancel did not take (left to the watchdog): cancelled flag "
                        + head.Cancelled + ", exit reasons " + s.ExitReason + (s.IsRouting ? ", routing" : "") + who);
                    break;
            }
        }

        // " target <type>" for the log (docs/998: which object a stall is at)
        static string NseTarget(InteractionInstance head)
        {
            try { return head.Target == null ? "" : " target " + head.Target.GetType().Name; }
            catch (Exception) { return ""; }
        }

        // Player-ordered read of one interaction (NpcStallEndCore.Ordered); the priority text is for the log.
        static string NseOrdered(InteractionInstance ii, out bool ordered)
        {
            try
            {
                InteractionPriorityLevel level = ii.GetPriority().Level;
                bool userFlag = ii.GetInteractionParameters().UserDirected;
                ordered = NpcStallEndCore.Ordered(true, (int)level, (int)InteractionPriorityLevel.UserDirected, userFlag);
                return level + (ii.Autonomous ? " autonomous" : "") + (userFlag ? " userflag" : "");
            }
            catch (ResetException) { throw; }
            catch (Exception) { ordered = NpcStallEndCore.Ordered(false, 0, 0, false); return "?"; }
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
