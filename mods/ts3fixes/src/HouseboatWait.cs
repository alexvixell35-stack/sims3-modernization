using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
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

        // HouseboatWaitCheck run: the rule with controls (read-only). HouseboatWaitCheck result: the counters.
        public static object HouseboatWaitCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "houseboatwait: waits " + c[kHbwWaits] + ", past " + Instantiator.kHouseboatWaitMinutes + " sim-min " + c[kHbwLong] + ", ended " + c[kHbwEnded]
                + ", errors " + c[kHbwErrors] + ", open " + sHbw.Count + "; " + GlMembers(sHbwMissing) + (sHbwLast.Length > 0 ? "; last: " + sHbwLast : "");
            if (what == "result") return counters;
            if (what != "run") return "houseboatwait <run|result>";
            bool on = ShortcutOn("houseboatwait");
            // the loop's exit test is ExitReason.Default on the driver: CanceledByScript must be in it, the bits EA leaves out must not
            bool exitOk = (ExitReason.Default & ExitReason.CanceledByScript) != 0;
            bool ctlMask = (ExitReason.Default & ExitReason.MidRoutePushRequested) == 0;
            bool fixedNow = on && exitOk && sHbwMissing.Length == 0;
            bool controls = exitOk && ctlMask && Instantiator.kHouseboatWaitMinutes > 0f;
            return "houseboatwait check (switch " + (on ? "on" : "off") + ", log " + (ShortcutOn("houseboatwaitlog") ? "on" : "off") + "): an NPC driver's wait ends after "
                + Instantiator.kHouseboatWaitMinutes + " sim-min=" + fixedNow + "; control: CanceledByScript is the loop's exit=" + exitOk + ", push bit not=" + ctlMask
                + "; controls ok=" + controls + "; verdict: " + GlVerdict(on, fixedNow, controls, sHbwMissing.Length == 0 || !on) + "; " + counters;
        }
    }
}
