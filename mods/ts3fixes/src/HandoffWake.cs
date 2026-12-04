using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // handoffwake / handoffwakehh (docs/935 §4.1, default off). Siblings of linewake: EA wait loops that poll a hand-off with a
    // fixed Sim.WaitForExitReason(period) and read their own exit condition only when the period ends. [verified, decompiled;
    // found by tools/static/idlegap-siblings.semgrep.yml]
    //   0 put out a fire     Fireplace+PutOutFireInteraction, FirePit+PutOutFire  (Fireplace.WaitToPutOut: users leave, 2 min)
    //   1 picnic pack-up     PicnicBasket+CleanUp      (Sims on the blanket leave, kWaitForExitReasonDefaultTime)
    //   2 fire pit put-away  FirePit+PutAway           (Sims at the fire pit leave, kWaitForExitReasonDefaultTime)
    //   3 hot tub get-out    HotTubBase+GetOut         (the Sim moved by its ChangeSeat frees its old seat, 1 min)
    //   4 Murphy bed         MurphyBed+PullDown        (footprint clear after the shoo, kSimMinutesBeforeShooingAgain 3 min)
    //   5 seesaw join        Seesaw+Join               (participant 1 starts its Teeter, 1 min)
    //   6 deliver            DeliverInteraction        (the recipient is reachable on the delivery lot, 1 min)
    // Not here: the privacy shoo (privacyshoo, docs/686 §51, already ends that wait), the interior designer's evaluation
    // (the instance it waits on lives only in its base class's frame; lead).
    // Fix: one shared helper. On Sim.WaitForExitReason (hook installed only when the package has kHandoffWake, kHandoffWakeHh
    // or kIdleGapLog True), when the Sim's running interaction is a site, the asked period is the site's poll and the site's
    // exit condition is false now, EA's own wait runs in 2-tick slices; the first slice after which the condition holds
    // returns false (no exit reason), as EA's wait does at the end of the period, so EA's loop reads its condition at once.
    // Edge-triggered (HandoffWakeCore.Step): true-at-start never ends a wait, so no loop can spin. Exit reasons, timeouts,
    // shoo retries and the period cap are EA's; the condition is EA's loop condition (or a part that implies it), read with
    // EA's own members. NPCs with handoffwake, household and selected Sims with handoffwakehh. Counters 6042-6054.
    // Check: HandoffWakeCheck.
    public static partial class Fixes
    {
        const int kHofWaits = 6042, kHofWakes = 6043, kHofWould = 6044, kHofTicks = 6045, kHofWouldTicks = 6046, kHofErrors = 6047, kHofSite0 = 6048;
        const int kHofSites = 7;
        static readonly string[] kHofNames = { "fire put-out", "picnic pack-up", "fire pit put-away", "hot tub get-out", "Murphy bed shoo", "seesaw join", "deliver" };

        sealed class HofSite { public int Id; public float Period; }
        static readonly Dictionary<Type, HofSite> sHofTypes = new Dictionary<Type, HofSite>();   // interaction type (and subclasses, cached) -> site
        static readonly Dictionary<Type, HofSite> sHofCache = new Dictionary<Type, HofSite>();
        static Type sHofChangeSeat, sHofTeeter, sHofSeesaw;
        static FieldInfo sHofOldSeat, sHofP1;
        static MethodInfo sHofLotForDelivery;
        static uint sHofMurphyHash;
        static bool sHofPatched;
        static string sHofMissing = "", sHofLast = "", sHofLastError = "";

        static void ApplyHandoffWake()
        {
            if (!Instantiator.kHandoffWake && !Instantiator.kHandoffWakeHh && !Instantiator.kIdleGapLog) return;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Assembly objs = typeof(Sims3.Gameplay.Objects.Beds.Bed).Assembly, sys = typeof(Sim).Assembly;
            List<string> miss = new List<string>();
            HofAdd(objs, "Sims3.Gameplay.Objects.Fireplaces.Fireplace+PutOutFireInteraction", 0, 2f, miss);
            HofAdd(objs, "Sims3.Gameplay.Objects.Environment.FirePit+PutOutFire", 0, 2f, miss);
            HofAdd(objs, "Sims3.Gameplay.Objects.CookingObjects.PicnicBasket+CleanUp", 1, Sim.kWaitForExitReasonDefaultTime, miss);
            HofAdd(objs, "Sims3.Gameplay.Objects.Environment.FirePit+PutAway", 2, Sim.kWaitForExitReasonDefaultTime, miss);
            HofAdd(objs, "Sims3.Gameplay.Objects.Plumbing.HotTubBase+GetOut", 3, 1f, miss);
            Type murphy = objs.GetType("Sims3.Gameplay.Objects.Beds.MurphyBed");
            FieldInfo mh = murphy != null ? murphy.GetField("kFootprintHash", all) : null;
            FieldInfo mw = murphy != null ? murphy.GetNestedType("PullDown", all) != null ? murphy.GetNestedType("PullDown", all).GetField("kSimMinutesBeforeShooingAgain", all) : null : null;
            if (mh != null && mw != null) { sHofMurphyHash = (uint)mh.GetValue(null); HofAdd(objs, "Sims3.Gameplay.Objects.Beds.MurphyBed+PullDown", 4, (float)mw.GetValue(null), miss); }
            else miss.Add("MurphyBed.kFootprintHash / PullDown.kSimMinutesBeforeShooingAgain");
            HofAdd(objs, "Sims3.Gameplay.Objects.Environment.Seesaw+Join", 5, 1f, miss);
            HofAdd(sys, "Sims3.Gameplay.Opportunities.DeliverInteraction", 6, 1f, miss);
            sHofChangeSeat = objs.GetType("Sims3.Gameplay.Objects.Plumbing.HotTubBase+ChangeSeat");
            sHofOldSeat = sHofChangeSeat != null ? sHofChangeSeat.GetField("OldSeat", all) : null;
            sHofSeesaw = objs.GetType("Sims3.Gameplay.Objects.Environment.Seesaw");
            sHofP1 = sHofSeesaw != null ? sHofSeesaw.GetField("Participant1", all) : null;
            sHofTeeter = objs.GetType("Sims3.Gameplay.Objects.Environment.Seesaw+Teeter");
            Type dt = sys.GetType("Sims3.Gameplay.Opportunities.DeliverInteraction");
            sHofLotForDelivery = dt != null ? dt.GetMethod("GetLotForDelivery", all, null, Type.EmptyTypes, null) : null;
            if (sHofOldSeat == null) miss.Add("HotTubBase+ChangeSeat.OldSeat");
            if (sHofP1 == null || sHofTeeter == null) miss.Add("Seesaw.Participant1 / Seesaw+Teeter");
            if (sHofLotForDelivery == null) miss.Add("DeliverInteraction.GetLotForDelivery");
            sHofPatched = Patch(typeof(Sim), "WaitForExitReason", new Type[] { typeof(float), typeof(ExitReason) }, typeof(HofSimHook), "WaitHook", "WaitOrig");
            if (!sHofPatched) miss.Add("Sim.WaitForExitReason");
            sHofMissing = string.Join(", ", miss.ToArray());
            if (sHofMissing.Length > 0) AppliedLog().Add("handoffwake: not found: " + sHofMissing);
        }

        static void HofAdd(Assembly a, string name, int id, float period, List<string> miss)
        {
            Type t = a.GetType(name);
            if (t == null) { miss.Add(name); return; }
            HofSite s = new HofSite(); s.Id = id; s.Period = period;
            sHofTypes[t] = s;
        }

        static HofSite HofSiteOf(Type t)
        {
            HofSite s;
            if (sHofCache.TryGetValue(t, out s)) return s;
            for (Type b = t; b != null && s == null; b = b.BaseType) sHofTypes.TryGetValue(b, out s);
            if (sHofCache.Count < 4096) sHofCache[t] = s;
            return s;
        }

        // the site's exit condition, read with EA's members
        static bool HofDone(int id, InteractionInstance ii, Sim me)
        {
            GameObject t = ii.Target as GameObject;
            switch (id)
            {
                case 0: return t != null && t.ActorsUsingMe.Count == 0;                                // while (ActorsUsingMe.Count > 0)
                case 1:
                case 2: return t != null && t.GetReferrersUsersAndContainedActors(me).Count == 0;     // while (GetSimsUsing*().Count > 0)
                case 3:
                {
                    if (t == null) return false;
                    bool found = false;
                    foreach (Sim s in t.GetReferrersUsersAndContainedActors(me))
                    {
                        if (s == null || s.InteractionQueue == null) continue;
                        foreach (InteractionInstance q in s.InteractionQueue.InteractionList)
                        {
                            if (q == null || q.GetType() != sHofChangeSeat || q.Target != t) continue;
                            GameObject seat = sHofOldSeat.GetValue(q) as GameObject;
                            if (seat == null) continue;
                            if (seat.InUse) return false;  // every pending swap's old seat must be free
                            found = true;
                        }
                    }
                    return found;
                }
                case 4:
                {
                    if (t == null) return false;
                    Sim[] a = Sims3.Gameplay.Queries.GetSimsIntersectingFootprint(t.ObjectId, sHofMurphyHash, 0f);
                    if (a == null) return true;
                    foreach (Sim s in a) if (s != null && s != me) return false;
                    return true;
                }
                case 5:
                {
                    if (t == null || !sHofSeesaw.IsInstanceOfType(t)) return false;
                    Sim p1 = sHofP1.GetValue(t) as Sim;
                    if (p1 == null) return true;  // EA's loop breaks on Participant1 == null
                    InteractionInstance cur = p1.CurrentInteraction;
                    if (cur != null && cur.GetType() == sHofTeeter) return true;  // CurrentInteraction == the Teeter it pushed
                    return false;
                }
                case 6:
                {
                    Sim r = ii.Target as Sim;
                    Lot lot = sHofLotForDelivery.Invoke(ii, null) as Lot;
                    if (r == null || lot == null || r.LotCurrent != lot) return false;
                    if (lot.IsResidentialLot && !r.IsOutside && !r.IsInPublicResidentialRoom && !me.IsGreetedOnLot(lot)) return false;
                    return r.Posture == null || r.Posture.GetType().Name != "SwimmingInPool";  // the loop's break condition
                }
            }
            return false;
        }

        // Sim.WaitForExitReason hook step: the site and mode, or -1 for EA's wait
        static int HofBegin(Sim me, float minutes, out InteractionInstance ii, out int mode, out bool doneAtStart)
        {
            ii = null; mode = 0; doneAtStart = true;
            try
            {
                if (sHofTypes.Count == 0 || minutes <= 0f || me == null || Simulator.CurrentTask != me.ObjectId) return -1;
                bool npcOn = ShortcutOn("handoffwake"), hhOn = ShortcutOn("handoffwakehh"), census = ShortcutOn("idlegaplog");
                if (!npcOn && !hhOn && !census) return -1;
                InteractionQueue q = me.InteractionQueue;
                ii = q != null ? q.RunningInteraction : null;
                if (ii == null) return -1;
                HofSite s = HofSiteOf(ii.GetType());
                if (s == null || !HandoffWakeCore.PeriodMatch(s.Period, minutes)) return -1;
                mode = HandoffWakeCore.Mode(IsPlayerSim(me), npcOn, hhOn, census);
                if (mode == 0) return -1;
                doneAtStart = HofDone(s.Id, ii, me);
                if (doneAtStart) return -1;  // edge-triggered: never for a condition already true
                PatchCounters()[kHofWaits]++;
                return s.Id;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { HofError(e); return -1; }
        }

        // after a slice: true = end the wait now
        static bool HofAfter(int id, InteractionInstance ii, Sim me, int mode, long end, ref bool seen)
        {
            if (seen) return false;
            try
            {
                bool now = HofDone(id, ii, me);
                int step = HandoffWakeCore.Step(mode, false, now, seen);
                if (step == HandoffWakeCore.kKeep) return false;
                seen = true;
                int saved = (int)Math.Max(0L, end - SimClock.CurrentTicks);
                int[] c = PatchCounters();
                if (step == HandoffWakeCore.kEnd)
                {
                    c[kHofWakes]++; c[kHofTicks] += saved; c[kHofSite0 + id]++;
                    sHofLast = me.FullName + ": " + kHofNames[id] + " " + saved + " ticks early";
                    return true;
                }
                c[kHofWould]++; c[kHofWouldTicks] += saved;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { HofError(e); seen = true; return false; }
        }

        public class HofSimHook
        {
            public bool WaitHook(float simMinutes, ExitReason acceptedExitReasons)
            {
                Sim me = (Sim)(object)this;
                InteractionInstance ii; int mode; bool atStart;
                int id = HofBegin(me, simMinutes, out ii, out mode, out atStart);
                if (id < 0) return WaitOrig(simMinutes, acceptedExitReasons);
                long end = SimClock.CurrentTicks + SimClock.ConvertToTicks(simMinutes, TimeUnit.Minutes);
                bool seen = false;
                while (true)
                {
                    float slice = LnwSlice(end);  // LineWake.cs: 2 ticks or what is left, 0 when the period is over
                    if (slice <= 0f) break;
                    if (WaitOrig(slice, acceptedExitReasons)) return true;
                    if (HofAfter(id, ii, me, mode, end, ref seen)) break;
                }
                return false;  // ended early (the hand-off happened) or the period ran out: EA's wait answers false too
            }
            public bool WaitOrig(float simMinutes, ExitReason acceptedExitReasons) { return false; }  // receives Sim.WaitForExitReason
        }

        static void HofError(Exception e)
        {
            int n = PatchCounters()[kHofErrors]++;
            sHofLastError = "handoffwake: error: " + e.GetType().Name + ": " + e.Message + NpWhere(e);
            if (n < 3) DiagLine(sHofLastError);
        }

        static string HofCounters()
        {
            int[] c = PatchCounters();
            string per = "";
            for (int i = 0; i < kHofSites; i++) if (c[kHofSite0 + i] > 0) per += (per.Length > 0 ? ", " : "") + kHofNames[i] + " " + c[kHofSite0 + i];
            return "handoffwake: hook " + (sHofPatched ? "in" : "not installed (needs kHandoffWake, kHandoffWakeHh or kIdleGapLog True in the package)") + "; waits sliced " + c[kHofWaits]
                + "; ended early " + c[kHofWakes] + " (" + c[kHofTicks] + " ticks" + (per.Length > 0 ? "; " + per : "") + "); compare mode: would " + c[kHofWould] + " (" + c[kHofWouldTicks] + " ticks)"
                + "; errors " + c[kHofErrors] + (sHofLastError.Length > 0 ? " (last: " + sHofLastError + ")" : "") + (sHofMissing.Length > 0 ? "; not found: " + sHofMissing : "")
                + (sHofLast.Length > 0 ? "; last: " + sHofLast : "");
        }

        // HandoffWakeCheck run: the rules with controls; result: the counters
        public static object HandoffWakeCheck(string what)
        {
            if (what == "result") return HofCounters();
            if (what != "run") return "handoffwake <run|result>";
            bool on = ShortcutOn("handoffwakehh");
            bool fixedNow = HandoffWakeCore.Step(1, false, true, false) == HandoffWakeCore.kEnd && HandoffWakeCore.Mode(true, false, true, false) == 1 && HandoffWakeCore.PeriodMatch(2f, 2f);
            bool controls = HandoffWakeCore.Step(1, true, true, false) == HandoffWakeCore.kKeep && HandoffWakeCore.Step(1, false, false, false) == HandoffWakeCore.kKeep
                && HandoffWakeCore.Step(2, false, true, false) == HandoffWakeCore.kWould && HandoffWakeCore.Mode(true, true, false, false) == 0 && !HandoffWakeCore.PeriodMatch(2f, 1f);
            return "handoffwake check (handoffwakehh " + (on ? "on" : "off") + ", handoffwake " + (ShortcutOn("handoffwake") ? "on" : "off") + "): a met hand-off ends the poll=" + fixedNow
                + "; control: true at start, not met, compare mode, household without handoffwakehh, other period=" + controls + "; verdict: " + GlVerdict(on, fixedNow, controls, sHofPatched && sHofMissing.Length == 0) + "; " + HofCounters();
        }
    }
}
