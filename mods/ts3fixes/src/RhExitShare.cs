using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Sims leave a rabbit hole together through one door (docs/686 §50). A player's wish: several Sims go in and come
    // out of one rabbit hole at once through the same entrance, clipping at the door is fine.
    //
    // [disassembly-verified, RabbitHole.AnimateExitRabbitHole / GetExitSlot] every Sim that leaves asks GetExitSlot for
    // an exit slot. A slot is reserved (ReservedExitSlots) from that moment until the Sim has faded in on it, the door
    // has opened, the walk-out animation has played and the door has closed (AnimateExitRabbitHole's finally). With
    // every exit slot reserved, the next Sim sleeps 30 ticks a round until one is free (one Sim per slot and walk-out,
    // household Sims too; CanSimSkipExitWait only skips the NPC pacing before it). After 15 sim-minutes the game clears
    // all reservations. The door itself is counted (AnimateDoorOpen / AnimateDoorClose keep an open count per door), so
    // two Sims at one door are the game's own case. Coming out is no walk: SetPosition on the slot, FadeIn, a solo
    // animation, and the dynamic footprint stays off until after it, so Sims on one slot never wait for each other.
    //
    // Fix (swap of RabbitHole.GetExitSlot, after the game's NPC pacing): when every exit slot is held, a Sim in scope
    // takes the held slot whose last Sim came out longest ago, as soon as kRhExitGap sim-minutes have passed since that
    // Sim was given it (default 1: the next Sim fades in while the one before walks out, a small crowd leaving through
    // one door, no two Sims playing the same frames on one spot). The slot gets one more ReservedExitSlots entry, so the
    // game's finally of each Sim removes one and the slot stays reserved for Sims out of scope until the last has left.
    // A slot that comes free during the gap is the game's pick. The game's door, animations, events and posture follow
    // unchanged. Entering is rhshare / rhsharehh (ObjShare.cs, docs/686 §14).
    //
    // Scope: rhexitshare = Sims the player does not control, rhexitsharehh = household and selected Sims too. The Sim is
    // the one whose task runs the exit (unknown = the game's wait). Mounted exits, horses, riders, Sims carrying a child
    // and toddlers keep the game's wait. Nothing is bypassed: the Sim is already inside, a locked door or rabbit hole
    // never comes into it, and no order is changed. Counters 5128-5139, counted with the switch off. Check: RhExitShareCheck.
    public static partial class Fixes
    {
        const int kRxsAsked = 5128, kRxsAllHeld = 5129, kRxsGameWaits = 5130, kRxsGameTenths = 5131, kRxsShared = 5132, kRxsGapTenths = 5133,
            kRxsWould = 5134, kRxsExempt = 5135, kRxsKept = 5136, kRxsBackToGame = 5137, kRxsErrors = 5138, kRxsGameMaxTenths = 5139;

        static readonly Dictionary<ulong, long> sRxsGrant = new Dictionary<ulong, long>();  // rabbit hole + exit slot -> sim ticks the slot was last given; cleared at world quit (HeldRefsWorldQuit)
        static readonly LineCapCore sRxsCap = new LineCapCore(30, 60000, 600);
        static readonly int[] sRxsSiteErrors = new int[3];
        static readonly string[] kRxsSites = { "decide", "share", "grant" };
        static string sRxsMissing = "", sRxsLast = "", sRxsLastError = "";

        static void ApplyRhExitShare()
        {
            if (!Patch(typeof(RabbitHole), "GetExitSlot", new Type[] { typeof(bool) }, typeof(RxsSlotHook), "SlotHook", "SlotOrig"))
            {
                sRxsMissing = "RabbitHole.GetExitSlot";
                AppliedLog().Add("rhexitshare: not found: " + sRxsMissing);
            }
        }

        static void RxsError(int site, Exception e)
        {
            PatchCounters()[kRxsErrors]++;
            sRxsLastError = "rhexitshare: error at " + kRxsSites[site] + ": " + e.GetType().Name + ": " + e.Message;
            if (sRxsSiteErrors[site]++ < 3) DiagLine(sRxsLastError);
        }

        static void RxsLine(string text)
        {
            sRxsLast = "rhexitshare: " + text;
            if (ShortcutOn("linewaitlog") && sRxsCap.Take(System.Environment.TickCount)) DiagLine(sRxsLast);
        }

        static ulong RxsKey(RabbitHole rh, Slot slot) { return unchecked(rh.ObjectId.Value * 1000003UL + (uint)slot); }

        static long RxsLastGrant(RabbitHole rh, Slot slot)
        {
            long t;
            return sRxsGrant.TryGetValue(RxsKey(rh, slot), out t) ? RhExitShareCore.Grant(t, SimClock.CurrentTicks) : 0L;
        }

        static bool RxsAllHeld(RabbitHole rh, List<Slot> list)
        {
            List<Slot> held = rh.ReservedExitSlots;
            for (int i = 0; i < list.Count; i++)
                if (!held.Contains(list[i])) return false;
            return true;
        }

        // The Sim whose task runs the exit (AnimateExitRabbitHole runs on the leaving Sim's interaction); null = unknown.
        static Sim RxsTaskSim()
        {
            try
            {
                IScriptProxy p = Simulator.GetProxy(Simulator.CurrentTask);
                return p != null ? p.Target as Sim : null;
            }
            catch (ResetException) { throw; }
            catch (Exception) { return null; }
        }

        // Our wait for a Sim in scope while every exit slot is held. Answer: the shared slot, or Slot.None when a slot came
        // free or the game's 15 sim-minutes passed (the game's code then runs). No catch round the sleep: a reset must
        // unwind the Sim's stack.
        static Slot RxsShare(RabbitHole rh, List<Slot> list, Sim s)
        {
            long start = SimClock.CurrentTicks;
            long gap = SimClock.ConvertToTicks(RhExitShareCore.Gap(Instantiator.kRhExitGap), TimeUnit.Minutes);
            while (true)
            {
                int i = -1;
                long now = SimClock.CurrentTicks;
                try
                {
                    if (!RxsAllHeld(rh, list) || RhExitShareCore.GiveUp(OjsMinutes(start))) { PatchCounters()[kRxsBackToGame]++; return Slot.None; }
                    long[] last = new long[list.Count];
                    for (int k = 0; k < last.Length; k++) last[k] = RxsLastGrant(rh, list[k]);
                    i = RhExitShareCore.Pick(last);
                    if (i >= 0 && RhExitShareCore.Ready(last[i], now, gap))
                    {
                        Slot slot = list[i];
                        rh.ReservedExitSlots.Add(slot);  // one more entry: each Sim's finally removes one
                        sRxsGrant[RxsKey(rh, slot)] = now;
                        int[] c = PatchCounters();
                        float min = OjsMinutes(start);
                        c[kRxsShared]++;
                        c[kRxsGapTenths] += RhExitShareCore.Tenths(min);
                        RxsLine(s.FullName + " " + ShlWho(s) + " comes out of " + rh.GetType().Name + " by exit slot " + slot + " another Sim still uses, waited "
                            + min.ToString("0.0") + " sim-min, " + list.Count + " exit slot(s)");
                        return slot;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RxsError(1, e); PatchCounters()[kRxsBackToGame]++; return Slot.None; }
                Simulator.Sleep(10u);
            }
        }

        // After the game's GetExitSlot: the slot's grant time, and the game's wait when every slot was held at the ask.
        static void RxsGameDone(RabbitHole rh, Slot slot, long start, bool waited)
        {
            try
            {
                if (rh == null) return;
                sRxsGrant[RxsKey(rh, slot)] = SimClock.CurrentTicks;
                if (!waited) return;
                int[] c = PatchCounters();
                int t = RhExitShareCore.Tenths(OjsMinutes(start));
                c[kRxsGameWaits]++;
                c[kRxsGameTenths] += t;
                if (t > c[kRxsGameMaxTenths]) c[kRxsGameMaxTenths] = t;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RxsError(2, e); }
        }

        public abstract class RxsSlotHook : RabbitHole
        {
            public Slot SlotHook(bool isMounted)
            {
                RabbitHole rh = null;
                List<Slot> list = null;
                Sim s = null;
                int d = RhExitShareCore.kNone;
                bool allHeld = false;
                try
                {
                    rh = RabbitHoleProxy;
                    list = rh == null ? null : isMounted ? rh.MountedExitSlots : rh.ExitSlots;
                    if (list != null && list.Count > 0)
                    {
                        int[] c = PatchCounters();
                        c[kRxsAsked]++;
                        allHeld = RxsAllHeld(rh, list);
                        if (allHeld)
                        {
                            c[kRxsAllHeld]++;
                            s = RxsTaskSim();
                            bool known = s != null && !s.HasBeenDestroyed;
                            d = RhExitShareCore.Exit(ShortcutOn("rhexitshare"), true, isMounted, known,
                                known && RhExitShareCore.Scope(ShortcutOn("rhexitsharehh"), IsPlayerSim(s)), known && OjsRhPlain(s));
                            if (d == RhExitShareCore.kWould) c[kRxsWould]++;
                            else if (d == RhExitShareCore.kExempt) c[kRxsExempt]++;
                            else if (d == RhExitShareCore.kKeep) c[kRxsKept]++;
                        }
                    }
                    else rh = null;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RxsError(0, e); d = RhExitShareCore.kNone; rh = null; }
                if (d == RhExitShareCore.kGo)
                {
                    Slot got = RxsShare(rh, list, s);
                    if (got != Slot.None) return got;
                }
                long start = SimClock.CurrentTicks;
                Slot r = SlotOrig(isMounted);
                RxsGameDone(rh, r, start, allHeld);
                return r;
            }
            // SlotHook as released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md, docs/1032). Frozen: its code stays as released (tools/selftest/hookbodies checks it; comments and spacing may change).
            public Slot SlotHook_v035(bool isMounted)
            {
                RabbitHole rh = null;
                List<Slot> list = null;
                Sim s = null;
                int d = RhExitShareCore.kNone;
                bool allHeld = false;
                try
                {
                    rh = RabbitHoleProxy;
                    list = rh == null ? null : isMounted ? rh.MountedExitSlots : rh.ExitSlots;
                    if (list != null && list.Count > 0)
                    {
                        int[] c = PatchCounters();
                        c[kRxsAsked]++;
                        allHeld = RxsAllHeld(rh, list);
                        if (allHeld)
                        {
                            c[kRxsAllHeld]++;
                            s = RxsTaskSim();
                            bool known = s != null && !s.HasBeenDestroyed;
                            d = RhExitShareCore.Exit(ShortcutOn("rhexitshare"), true, isMounted, known,
                                known && ShlScope(s, ShortcutOn("rhexitsharehh")), known && OjsRhPlain(s));
                            if (d == RhExitShareCore.kWould) c[kRxsWould]++;
                            else if (d == RhExitShareCore.kExempt) c[kRxsExempt]++;
                            else if (d == RhExitShareCore.kKeep) c[kRxsKept]++;
                        }
                    }
                    else rh = null;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RxsError(0, e); d = RhExitShareCore.kNone; rh = null; }
                if (d == RhExitShareCore.kGo)
                {
                    Slot got = RxsShare(rh, list, s);
                    if (got != Slot.None) return got;
                }
                long start = SimClock.CurrentTicks;
                Slot r = SlotOrig(isMounted);
                RxsGameDone(rh, r, start, allHeld);
                return r;
            }
            public Slot SlotOrig(bool isMounted) { return Slot.None; }  // receives GetExitSlot's original body
        }

        // ---- check ------------------------------------------------------------------------------------------------------

        static string RxsCounters()
        {
            int[] c = PatchCounters();
            string sites = "";
            for (int i = 0; i < sRxsSiteErrors.Length; i++)
                if (sRxsSiteErrors[i] > 0) sites += (sites.Length > 0 ? ", " : "") + kRxsSites[i] + " " + sRxsSiteErrors[i];
            return "rhexitshare: exits asked " + c[kRxsAsked] + ", every exit slot held " + c[kRxsAllHeld] + "; game's exit slot waits " + c[kRxsGameWaits]
                + ", " + (c[kRxsGameTenths] / 10f).ToString("0.0") + " sim-min, longest " + (c[kRxsGameMaxTenths] / 10f).ToString("0.0")
                + "; shared a held exit slot " + c[kRxsShared] + ", gap waits " + (c[kRxsGapTenths] / 10f).ToString("0.0") + " sim-min; would " + c[kRxsWould]
                + ", exempt " + c[kRxsExempt] + ", horse / rider / carrier / toddler / mounted " + c[kRxsKept] + ", slot came free (game's) " + c[kRxsBackToGame]
                + "; gap " + RhExitShareCore.Gap(Instantiator.kRhExitGap).ToString("0.0") + "; errors " + c[kRxsErrors]
                + (sites.Length > 0 ? " (" + sites + "; last: " + sRxsLastError + ")" : "") + "; " + GlMembers(sRxsMissing)
                + (sRxsLast.Length > 0 ? "; last: " + sRxsLast : "");
        }

        // Rabbit holes with Sims inside or exit slots held: Sims in the rabbit hole posture, exit slots held / all.
        static string RxsLot()
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder("rhexitshare lot:");
            int n = 0;
            foreach (RabbitHole rh in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
            {
                int inside = 0;
                foreach (Sim s in rh.ActorsUsingMe)
                {
                    InRabbitHolePosture p = s == null ? null : s.Posture as InRabbitHolePosture;
                    if (p != null && p.CurrentRabbitHole == rh) inside++;
                }
                int held = rh.ReservedExitSlots.Count;
                if (inside == 0 && held == 0) continue;
                n++;
                b.Append(" " + rh.GetType().Name + " inside " + inside + ", exit slot reservations " + held + " of " + rh.ExitSlots.Count + " exit slots;");
            }
            if (n == 0) b.Append(" none");
            return b.ToString();
        }

        // For a repro's poll: Sims of the active household inside a rabbit hole, exit slot reservations held anywhere, the
        // sim clock in minutes of the day.
        static Dictionary<string, object> RxsCount()
        {
            Dictionary<string, object> r = new Dictionary<string, object>();
            int inside = 0, held = 0;
            Household h = Household.ActiveHousehold;
            if (h != null)
                foreach (Sim s in h.AllActors)
                    if (s != null && s.Posture is InRabbitHolePosture) inside++;
            foreach (RabbitHole rh in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) held += rh.ReservedExitSlots.Count;
            r["inside"] = inside;
            r["exit_held"] = held;
            r["sim_minute"] = Math.Round(SimClock.HoursPassedOfDay * 60f, 1);
            return r;
        }

        // Repro rhexitstale-force (docs/12236): every exit slot of one rabbit hole is held and stamped two days ahead, as after loading an
        // earlier save; a Sim must get a shared slot at once. Control: a stamp of now is not ready. All in one tick, then put back.
        static object RxsStale()
        {
            RabbitHole rh = null;
            foreach (RabbitHole x in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                if (x != null && !x.HasBeenDestroyed && x.RabbitHoleProxy == x && x.ExitSlots != null && x.ExitSlots.Count > 0 && x.ReservedExitSlots.Count == 0) { rh = x; break; }
            Sim s = Sim.ActiveActor;
            if (rh == null || s == null) return "rhexitshare stale: verdict: NOSETUP no free rabbit hole or no active Sim";
            List<Slot> list = rh.ExitSlots;
            Dictionary<ulong, long> old = new Dictionary<ulong, long>(sRxsGrant);
            try
            {
                long now = SimClock.CurrentTicks, gap = SimClock.ConvertToTicks(1f, TimeUnit.Minutes);
                rh.ReservedExitSlots.AddRange(list);
                foreach (Slot x in list) sRxsGrant[RxsKey(rh, x)] = now;
                bool control = !RhExitShareCore.Ready(RxsLastGrant(rh, list[0]), now, gap);
                foreach (Slot x in list) sRxsGrant[RxsKey(rh, x)] = now + SimClock.ConvertToTicks(2f, TimeUnit.Days);
                bool ready = RhExitShareCore.Ready(RxsLastGrant(rh, list[0]), now, gap);
                bool shared = ready && RxsShare(rh, list, s) != Slot.None;  // ready: answers without a sleep
                string r = "rhexitshare stale: " + rh.GetType().Name + ", " + list.Count + " exit slot(s) held, stamps two days ahead: " + (shared ? "shared at once" : "waits")
                    + "; control, stamp of now: " + (control ? "waits" : "ready") + "; errors " + PatchCounters()[kRxsErrors] + "; verdict: "
                    + (!control ? "UNEXPECTED" : shared ? "FIXED" : ready ? "UNEXPECTED" : "BROKEN");
                DiagLine(r);
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return "rhexitshare stale: verdict: ERROR " + e.GetType().Name + ": " + e.Message; }
            finally
            {
                rh.ReservedExitSlots.Clear();
                sRxsGrant.Clear();
                foreach (KeyValuePair<ulong, long> k in old) sRxsGrant[k.Key] = k.Value;
            }
        }

        // RhExitShareCheck run: the rules with controls (read-only). Bug case: a Sim leaving while every exit slot is held
        // waits for one. result: the counters. lot: rabbit holes with Sims inside or exit slots held.
        public static object RhExitShareCheck(string what)
        {
            if (what == "result") return RxsCounters();
            if (what == "lot") return RxsLot();
            if (what == "count") return RxsCount();
            if (what == "stale") return RxsStale();
            if (what != "run") return "rhexitshare <run|result|lot|count|stale>";
            bool on = ShortcutOn("rhexitshare");
            const int Go = RhExitShareCore.kGo;
            bool fixedNow = RhExitShareCore.Exit(on, true, false, true, true, true) == Go;
            bool controls = RhExitShareCore.Exit(true, false, false, true, true, true) == RhExitShareCore.kNone
                && RhExitShareCore.Exit(true, true, true, true, true, true) == RhExitShareCore.kKeep
                && RhExitShareCore.Exit(true, true, false, false, true, true) == RhExitShareCore.kKeep
                && RhExitShareCore.Exit(true, true, false, true, true, false) == RhExitShareCore.kKeep
                && RhExitShareCore.Exit(true, true, false, true, false, true) == RhExitShareCore.kExempt
                && RhExitShareCore.Exit(false, true, false, true, true, true) == RhExitShareCore.kWould
                && RhExitShareCore.Pick(new long[] { 5, 3, 9 }) == 1 && RhExitShareCore.Pick(new long[0]) == -1
                && RhExitShareCore.Ready(0, 10, 100) && !RhExitShareCore.Ready(50, 100, 100) && RhExitShareCore.Ready(50, 150, 100)
                && RhExitShareCore.Gap(-1f) == 0f && RhExitShareCore.Gap(9f) == RhExitShareCore.kMaxGap && !RhExitShareCore.GiveUp(15f) && RhExitShareCore.GiveUp(15.1f);
            return "rhexitshare check (rhexitshare " + (on ? "on" : "off") + ", household " + (ShortcutOn("rhexitsharehh") ? "on" : "off")
                + "): a Sim leaving while every exit slot is held shares one=" + fixedNow + "; control: free slot, mounted, unknown Sim, horse / carrier, out of scope, off, pick, gap, give-up="
                + controls + "; controls ok=" + controls + "; verdict: " + GlVerdict(on, fixedNow, controls, sRxsMissing.Length == 0) + "; " + RxsCounters();
        }
    }
}
