using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // houseboatwait / houseboatwaitlog (docs/711, default off). EA bug: an NPC at a houseboat's helm hangs for hours in
    // Helm.ReturnToPort (IP soaks s2781-s2784: 10 npcstallend lines "Helm+ReturnToPort stuck 3.0-3.2 sim-h", the same
    // Sims hang again later).
    //
    // [verified, decompiled] Houseboat.WaitForSafeToRoute(driver), called before every houseboat route (ReturnToPort twice,
    // LeavePort, RouteToSlot, RouteToRadialRange), loops with a 10-tick sleep until the boat has no route of its own and the
    // "safe to move" time has passed. Gangway route handlers (a Sim walking within 5.5 m of the gangway) and HouseboatJig
    // placement push that time to now + 15 sim-min each time (FreezeHouseboatMovement). With a driver the only other exit
    // is an ExitReason.Default bit on the driver: the player's cancel, or a higher-priority push. An NPC driver gets
    // neither, so on a boat with Sims coming and going (or a route that never clears) the loop has no exit for it.
    //
    // Fix: the wait is timed per driver. When it passes kHouseboatWaitMinutes, houseboatwaitlog writes one line with the
    // boat's state (own route, safe-to-move time, status, autopilot); with houseboatwait on and an NPC driver (never a
    // household or selected Sim: the player can cancel theirs) the driver gets CanceledByScript, which is the loop's own
    // exit: WaitForSafeToRoute returns false and the helm interaction fails the game's way (docking footprint released in
    // ReturnToPort's finally, the route not run). Nothing is moved or teleported.
    //
    // The hook (WaitForSafeToRoute, stub WaitOrig) is installed only when houseboatwait or houseboatwaitlog is on at load.
    // Counters 8752-8755. Check: HouseboatWaitCheck.
    //
    // Helm step diagnostic (houseboatwaitlog, docs/711 §6; log only, nothing changes). The IP soak s2791-s2794 put the
    // ReturnToPort hang outside WaitForSafeToRoute. npcstallend's pass (NpcStallEnd.cs, also with npcstallend off while
    // houseboatwaitlog is on) asks HbhStall for each Sim whose head instance kept still: when the head is Helm.ReturnToPort,
    // one "houseboathelm:" line after kHouseboatWaitMinutes and one more when npcstallend is about to cut it. It names the
    // step: Run started or not (InteractionInstance.StandardEntryCalled: Run's first call), the posture transition the queue
    // runs (InteractionQueue.TransitionInteraction, e.g. Helm+Enter), an open WaitForSafeToRoute, the Sim's posture, the
    // helm's use list (each user manning this helm or not), routing / parent / distance to the helm, and the boat (status,
    // driver, own route, autopilot, port gangway, safe-to-move time, owner household and whether the Sim lives there).
    // Counters 8810-8814: lines past kHouseboatWaitMinutes, lines at npcstallend's cut, of those before Run, in Run, errors.
    public static partial class Fixes
    {
        const int kHbwWaits = 8752, kHbwLong = 8753, kHbwEnded = 8754, kHbwErrors = 8755;

        class HbwWait
        {
            public Sim Driver;
            public object Boat;
            public DateAndTime Start;
            public AlarmHandle Alarm = AlarmHandle.kInvalidHandle;
            public bool Done;
        }

        static readonly Dictionary<ulong, HbwWait> sHbw = new Dictionary<ulong, HbwWait>();
        static FieldInfo sHbwSafe;
        static string sHbwMissing = "not installed (switches off at load)", sHbwLast = "";

        static void ApplyHouseboatWait()
        {
            if (!ShortcutOn("houseboatwait") && !ShortcutOn("houseboatwaitlog")) return;
            sHbwMissing = "";
            sHbwSafe = typeof(Houseboat).GetField("mSafeToMoveTime", kInstAll);
            if (sHbwSafe == null || sHbwSafe.FieldType != typeof(DateAndTime)) sHbwMissing += "mSafeToMoveTime ";  // only for the log line
            if (!Patch(typeof(Houseboat), "WaitForSafeToRoute", new Type[] { typeof(Sim) }, typeof(HbwHook), "WaitHook", "WaitOrig"))
                sHbwMissing += "WaitForSafeToRoute";
            sHbwMissing = sHbwMissing.Trim();
        }

        // `this` is the game's Houseboat.
        public abstract class HbwHook : GameObject
        {
            public bool WaitHook(Sim driver)
            {
                long w = SaveHold.Put(HbwBegin(this, driver));  // token in the sleeping frame (SaveHold, docs/1016 §20); lost to a load: the alarm's HbwCheck still ends it
                try { return WaitOrig(driver); }
                finally { HbwEnd(SaveHold.Get<HbwWait>(w)); SaveHold.Drop(w); }
            }
            // WaitHook as released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool WaitHook_v035(Sim driver)
            {
                HbwWait w = HbwBegin(this, driver);
                try { return WaitOrig(driver); }
                finally { HbwEnd(w); }
            }
            public bool WaitOrig(Sim driver) { return true; }  // receives WaitForSafeToRoute's original body
        }

        static HbwWait HbwBegin(object boat, Sim driver)
        {
            try
            {
                if (driver == null || driver.HasBeenDestroyed) return null;  // the autopilot: its own stop request ends the wait
                PatchCounters()[kHbwWaits]++;
                HbwWait w = new HbwWait { Driver = driver, Boat = boat, Start = SimClock.CurrentTime() };
                HbwWait old;
                if (sHbw.TryGetValue(driver.ObjectId.Value, out old)) HbwEnd(old);
                sHbw[driver.ObjectId.Value] = w;
                float min = Instantiator.kHouseboatWaitMinutes > 0f ? Instantiator.kHouseboatWaitMinutes : 60f;
                w.Alarm = AlarmManager.Global.AddAlarm(min, TimeUnit.Minutes, delegate { HbwCheck(w); }, "Ts3Fixes.HouseboatWait", AlarmType.NeverPersisted, null);
                return w;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHbwErrors]++; return null; }
        }

        static void HbwEnd(HbwWait w)
        {
            if (w == null || w.Done) return;
            w.Done = true;
            try
            {
                if (w.Alarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(w.Alarm);
                HbwWait cur;
                if (w.Driver != null && sHbw.TryGetValue(w.Driver.ObjectId.Value, out cur) && object.ReferenceEquals(cur, w)) sHbw.Remove(w.Driver.ObjectId.Value);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHbwErrors]++; }
        }

        // The wait passed kHouseboatWaitMinutes: log the boat's state; with houseboatwait on, an NPC driver takes the loop's own exit.
        static void HbwCheck(HbwWait w)
        {
            try
            {
                w.Alarm = AlarmHandle.kInvalidHandle;
                if (w.Done || w.Driver == null || w.Driver.HasBeenDestroyed) return;
                int[] c = PatchCounters();
                c[kHbwLong]++;
                Houseboat hb = w.Boat as Houseboat;
                bool npc = !IsPlayerSim(w.Driver), on = ShortcutOn("houseboatwait");
                string safe = "?";
                if (hb != null && sHbwSafe != null)
                {
                    DateAndTime t = (DateAndTime)sHbwSafe.GetValue(hb);
                    safe = t == DateAndTime.Invalid ? "none" : SimClock.ElapsedTime(TimeUnit.Minutes, SimClock.CurrentTime(), t).ToString("0.0") + " sim-min ahead";
                }
                bool end = on && npc;
                sHbwLast = "houseboatwait: " + w.Driver.FullName + (npc ? " npc" : " household") + ", " + RflIa(w.Driver.CurrentInteraction) + ": waited "
                    + SimClock.ElapsedTime(TimeUnit.Minutes, w.Start).ToString("0") + " sim-min for safe to route; boat "
                    + (hb == null ? "gone" : hb.CurrentStatus + ", own route " + (hb.CurrentRoute != null ? "yes" : "none") + ", safe to move " + safe + ", autopilot " + (hb.IsAutopiloting ? "yes" : "no"))
                    + "; fix " + (end ? "on: ended (CanceledByScript, the loop's own exit)" : on ? "on: kept (household driver)" : "off: kept");
                if (ShortcutOn("houseboatwaitlog")) DiagLine(sHbwLast);
                if (!end) return;
                w.Driver.AddExitReason(ExitReason.CanceledByScript);
                c[kHbwEnded]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHbwErrors]++; }
        }

        const int kHbhStalled = 8810, kHbhCut = 8811, kHbhBeforeRun = 8812, kHbhInRun = 8813, kHbhErrors = 8814;
        static int sHbhLines;

        // From NpcStallEnd.cs, for a Sim whose head instance kept still for hours (cut: npcstallend is about to cancel it).
        // True when this instance needs no more asking (not a ReturnToPort, or its stall line written); the cut line is
        // written either way.
        static bool HbhStall(Sim s, InteractionInstance head, double hours, bool cut)
        {
            try
            {
                Helm.ReturnToPort rtp = head as Helm.ReturnToPort;
                if (rtp == null) return true;
                float min = Instantiator.kHouseboatWaitMinutes > 0f ? Instantiator.kHouseboatWaitMinutes : 60f;
                if (!cut && hours * 60.0 < min) return false;
                int[] c = PatchCounters();
                c[cut ? kHbhCut : kHbhStalled]++;
                bool run = rtp.StandardEntryCalled;
                c[run ? kHbhInRun : kHbhBeforeRun]++;
                if (sHbhLines++ < 200) DiagLine(HbhLine(s, rtp, hours, cut, run));
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHbhErrors]++; return true; }
        }

        static string HbhLine(Sim s, Helm.ReturnToPort rtp, double hours, bool cut, bool run)
        {
            Helm helm = rtp.Target;
            HbwWait w;
            bool waiting = sHbw.TryGetValue(s.ObjectId.Value, out w) && !w.Done;
            string line = "houseboathelm: " + s.FullName + (IsPlayerSim(s) ? " household" : " npc") + ", Helm+ReturnToPort still "
                + hours.ToString("0.0") + " sim-h" + (cut ? ", npcstallend cuts it" : "") + "; step: "
                + (run ? "in Run (" + (waiting ? "WaitForSafeToRoute " + SimClock.ElapsedTime(TimeUnit.Minutes, w.Start).ToString("0") + " sim-min" : "boat route or docking") + ")"
                       : "before Run, transition " + RflIa(s.InteractionQueue.TransitionInteraction) + ", running " + RflIa(s.InteractionQueue.RunningInteraction))
                + "; posture " + (s.Posture == null ? "none" : s.Posture.GetType().Name + (s.Posture is Helm.HelmPosture ? (object.ReferenceEquals(s.Posture.Container, helm) ? " (this helm)" : " (another helm)") : ""))
                + "; route: routing " + (s.IsRouting ? "yes" : "no") + ", parent " + (s.Parent == null ? "none" : s.Parent.GetType().Name);
            if (helm == null || helm.HasBeenDestroyed) return line + "; helm gone";
            line += ", " + (s.Position - helm.Position).Length().ToString("0.0") + " m from the helm; helm " + (helm.Repairable != null && helm.Repairable.Broken ? "broken, " : "") + "used by";
            List<Sim> users = helm.ActorsUsingMe;
            if (users == null || users.Count == 0) line += " nobody";
            else
                for (int i = 0; i < users.Count && i < 4; i++)
                {
                    Sim u = users[i];
                    if (u == null || u.HasBeenDestroyed) { line += " (gone Sim)"; continue; }
                    bool mans = u.Posture is Helm.HelmPosture && object.ReferenceEquals(u.Posture.Container, helm);
                    line += " " + (object.ReferenceEquals(u, s) ? "self" : u.FullName) + (mans ? " (manning)" : " (not manning: " + (u.Posture == null ? "none" : u.Posture.GetType().Name) + ")");
                }
            Lot boatLot = helm.LotCurrent;
            Houseboat hb = boatLot != null ? boatLot.GetHouseboat() : null;
            if (hb == null) return line + "; boat none";
            Sim driver = hb.GetDriver();
            string safe = "?";
            if (sHbwSafe != null)
            {
                DateAndTime t = (DateAndTime)sHbwSafe.GetValue(hb);
                safe = t == DateAndTime.Invalid ? "none" : SimClock.ElapsedTime(TimeUnit.Minutes, SimClock.CurrentTime(), t).ToString("0.0") + " sim-min ahead";
            }
            Household owner = boatLot.Household;
            return line + "; boat " + hb.CurrentStatus + ", driver " + (driver == null ? "none" : object.ReferenceEquals(driver, s) ? "self" : driver.FullName)
                + ", own route " + (hb.CurrentRoute != null ? "yes" : "none") + ", autopilot " + (hb.IsAutopiloting ? "yes" : "no")
                + ", port gangway " + (hb.GetPortGangway() != null ? "yes" : "none") + ", safe to move " + safe
                + ", owner " + (owner == null ? "none" : owner.Name) + (object.ReferenceEquals(s.LotHome, boatLot) ? " (the Sim lives here)" : "")
                + (object.ReferenceEquals(s.LotCurrent, boatLot) ? ", Sim on board" : ", Sim off board");
        }

        // houseboathelmend (docs/711 §7, default off; rule in HouseboatHelmEndCore.cs). From NpcStallEnd.cs for a Sim whose
        // head instance kept still. An unseen NPC's Helm.ReturnToPort still for kHouseboatWaitMinutes gets EA's cancel
        // (CancelInteraction: CanceledByScript, the interaction's own exit) and the boat EA's own driverless return
        // (Houseboat.RequestAutopilotReturnToPort, as Helm.OnRentalEnded does): the boat drives its route to the port gangway,
        // nothing is placed. Without it the same NPC hangs about 3 sim-h, npcstallend cuts it, and the next move-port alarm
        // pushes it again (Lincoln Porter 4 times in s2802). True when the instance was ended. done: no more asking.
        const int kHbeEnded = 9040, kHbeSkipSeen = 9041, kHbeSkipBoat = 9042, kHbeErrors = 9043;

        static bool HbeTry(Sim s, InteractionInstance head, double hours, ref bool done)
        {
            try
            {
                Helm.ReturnToPort rtp = head as Helm.ReturnToPort;
                bool player = rtp != null && (IsPlayerSim(s) || HouseholdExempt(s));
                double lim = HouseboatHelmEndCore.LimitMinutes(Instantiator.kHouseboatWaitMinutes);
                int v = HouseboatHelmEndCore.Decide(rtp != null, hours * 60.0, lim, player, false, false, false);
                if (v == HouseboatHelmEndCore.kWait) return false;
                // unseen asked as false first: past the limit an NPC's helm return answers kSkipSeen, the only answer worth the boat lookups
                if (v != HouseboatHelmEndCore.kSkipSeen) { done = true; return false; }  // not a helm return, or a player's Sim
                Helm helm = rtp.Target;
                Lot boatLot = helm != null && !helm.HasBeenDestroyed ? helm.LotCurrent : null;
                Houseboat hb = boatLot != null ? boatLot.GetHouseboat() : null;
                Sim driver = hb != null ? hb.GetDriver() : null;
                bool boatOk = HouseboatHelmEndCore.BoatOk(hb != null, hb != null && hb.CurrentStatus == Houseboat.Status.Docked,
                    hb != null && hb.GetPortGangway() != null, helm != null && helm.Repairable != null && helm.Repairable.Broken,
                    hb != null && hb.IsAutopiloting, driver != null && !object.ReferenceEquals(driver, s));
                bool aboard = false;
                if (boatLot != null)
                    foreach (Sim o in new List<Sim>(LotManager.Actors))
                        if (o != null && !o.HasBeenDestroyed && object.ReferenceEquals(o.LotCurrent, boatLot) && (IsPlayerSim(o) || HouseholdExempt(o))) { aboard = true; break; }
                bool unseen = SafeUfWhy(s) == 0;
                v = HouseboatHelmEndCore.Decide(true, hours * 60.0, lim, false, unseen, boatOk, aboard);
                int[] c = PatchCounters();
                if (v == HouseboatHelmEndCore.kSkipSeen) { c[kHbeSkipSeen]++; return false; }  // asked again next pass: it may go off screen
                if (v != HouseboatHelmEndCore.kEnd) { c[kHbeSkipBoat]++; done = true; return false; }
                done = true;
                s.InteractionQueue.CancelInteraction(head, false);
                hb.RequestAutopilotReturnToPort();
                c[kHbeEnded]++;
                if (ShortcutOn("houseboatwaitlog") && sHbhLines++ < 200)
                    DiagLine("houseboathelmend: " + s.FullName + " npc, Helm+ReturnToPort still " + hours.ToString("0.0") + " sim-h, ended (EA cancel); boat "
                        + hb.CurrentStatus + " goes to port on EA's autopilot return");
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHbeErrors]++; done = true; return false; }
        }

        // HouseboatWaitCheck run: the rule with controls (read-only). HouseboatWaitCheck result: the counters.
        public static object HouseboatWaitCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "houseboatwait: waits " + c[kHbwWaits] + ", past " + Instantiator.kHouseboatWaitMinutes + " sim-min " + c[kHbwLong] + ", ended " + c[kHbwEnded]
                + ", errors " + c[kHbwErrors] + ", open " + sHbw.Count + "; helm stalls logged " + c[kHbhStalled] + ", at npcstallend's cut " + c[kHbhCut]
                + " (before Run " + c[kHbhBeforeRun] + ", in Run " + c[kHbhInRun] + "), errors " + c[kHbhErrors]
                + "; houseboathelmend " + (ShortcutOn("houseboathelmend") ? "on" : "off") + ": ended " + c[kHbeEnded] + ", kept on screen " + c[kHbeSkipSeen]
                + ", kept (boat or player aboard) " + c[kHbeSkipBoat] + ", errors " + c[kHbeErrors] + "; " + GlMembers(sHbwMissing) + (sHbwLast.Length > 0 ? "; last: " + sHbwLast : "");
            if (what == "result") return counters;
            if (what != "run") return "houseboatwait <run|result>";
            bool on = ShortcutOn("houseboatwait");
            // the loop's exit test is ExitReason.Default on the driver: CanceledByScript must be in it, the bits EA leaves out must not
            bool exitOk = (ExitReason.Default & ExitReason.CanceledByScript) != 0;
            bool ctlMask = (ExitReason.Default & ExitReason.MidRoutePushRequested) == 0;
            bool fixedNow = on && exitOk && sHbwMissing.Length == 0;
            // houseboathelmend rule: the logged 3.2 sim-h NPC stall ends; a player's Sim, a Sim on screen and a boat with a player's Sim aboard are kept
            double lim = HouseboatHelmEndCore.LimitMinutes(Instantiator.kHouseboatWaitMinutes);
            bool helmRule = HouseboatHelmEndCore.Decide(true, 192, lim, false, true, true, false) == HouseboatHelmEndCore.kEnd
                && HouseboatHelmEndCore.Decide(true, 192, lim, true, true, true, false) == HouseboatHelmEndCore.kSkipPlayer
                && HouseboatHelmEndCore.Decide(true, 192, lim, false, false, true, false) == HouseboatHelmEndCore.kSkipSeen
                && HouseboatHelmEndCore.Decide(true, 192, lim, false, true, true, true) == HouseboatHelmEndCore.kSkipPlayerAboard;
            bool controls = exitOk && ctlMask && helmRule && Instantiator.kHouseboatWaitMinutes > 0f;
            return "houseboatwait check (switch " + (on ? "on" : "off") + ", log " + (ShortcutOn("houseboatwaitlog") ? "on" : "off") + "): an NPC driver's wait ends after "
                + Instantiator.kHouseboatWaitMinutes + " sim-min=" + fixedNow + "; control: CanceledByScript is the loop's exit=" + exitOk + ", push bit not=" + ctlMask
                + "; controls ok=" + controls + "; verdict: " + GlVerdict(on, fixedNow, controls, sHbwMissing.Length == 0 || !on) + "; " + counters;
        }
    }
}
