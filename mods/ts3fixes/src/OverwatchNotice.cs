using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // NRaas Overwatch's Stuck Check V2 shows one notice per reset Sim ("StuckCheck:Unroutable"), from
    // StuckCheck.ResetTask.OnPerform after the reset (docs/145 §13). Switch "overwatchstucknotice" (tuning
    // kOverwatchStuckNoticeSummary, default off): the reset runs exactly as before; only that notice is held, and one summary
    // notice per 2 sim-hours names the Sims ("Overwatch reset N stuck Sims in the last 2 hours: A, B, C (+M more)").
    // How the notice is caught without touching NRaas's Notify: Overwatch's Common.Notify queues into the static list
    // Common.sNotices whenever it is not null (its load-up buffering). The OnPerform hook puts a list of ours there for the
    // length of the original call, then puts the old value back (only if nobody replaced ours meanwhile). Of what was
    // queued, the notice whose text equals Overwatch's own Localize("StuckCheck:" + mSuffix, ...) for that Sim is held;
    // everything else goes on as Overwatch would have sent it (into the old list, or shown through Common.Notify(StoredNotice)).
    // Other Overwatch notices (ResetCheck's "...One"/"...Two", cleanup reports) never pass through ResetTask and stay untouched.
    // Overwatch absent, or ResetTask / Common shaped differently: logged once, nothing patched.
    // Window: opens at the first held notice, summary at +2 sim-hours, nothing held = no notice; world quit clears it unshown.
    // Trigger: OverwatchStuckNoticeNow (repros.json owstucknotice-*). Counters: [290] notices held, [291] summaries shown,
    // [292] Sims named in summaries.
    public static partial class Fixes
    {
        static bool sOwNoticeTried, sOwNoticeReady;
        static FieldInfo sOwnSim, sOwnSuffix, sOwnNotices, sOwnText, sOwnDest; // ResetTask.mSim / mSuffix, Common.sNotices, StoredNotice.mText, ResetTask.mDestination
        static MethodInfo sOwnLocalize, sOwnNotify, sOwnPerform;     // Common.Localize(string, bool, object[]), Common.Notify(StoredNotice), ResetTask.Perform
        static readonly OverwatchNoticeCore sOwNotice = new OverwatchNoticeCore();

        internal static void ApplyOverwatchNotice(bool lastTry)
        {
            ApplyOwRelRetry(lastTry);  // OwRelRetry.cs
            if (sOwNoticeTried) return;
            Assembly ow = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == "NRaasOverwatch") { ow = a; break; }
            if (ow == null)
            {
                if (lastTry) { sOwNoticeTried = true; AppliedLog().Add("overwatchstucknotice: Overwatch not loaded, off"); }
                return;
            }
            sOwNoticeTried = true;
            Type reset = ow.GetType("NRaas.OverwatchSpace.Alarms.StuckCheck+ResetTask"), common = ow.GetType("NRaas.Common"),
                stored = ow.GetType("NRaas.Common+StoredNotice");
            sOwnSim = reset == null ? null : reset.GetField("mSim", kInstAll);
            sOwnSuffix = reset == null ? null : reset.GetField("mSuffix", kInstAll);
            sOwnDest = reset == null ? null : reset.GetField("mDestination", kInstAll);
            if (sOwnDest != null && sOwnDest.FieldType != typeof(Vector3)) sOwnDest = null;  // owresethidden's prevention needs it; the backstop does not
            sOwnPerform = reset == null ? null : reset.GetMethod("Perform", kStaticAll, null, new Type[] { typeof(Sim), typeof(Vector3), typeof(string) }, null);
            sOwnNotices = common == null ? null : common.GetField("sNotices", kStaticAll);
            sOwnText = stored == null ? null : stored.GetField("mText");
            sOwnLocalize = common == null ? null : common.GetMethod("Localize", kStaticAll, null, new Type[] { typeof(string), typeof(bool), typeof(object[]) }, null);
            sOwnNotify = common == null || stored == null ? null : common.GetMethod("Notify", kStaticAll, null, new Type[] { stored }, null);
            if (sOwnSim == null || sOwnSim.FieldType != typeof(Sim) || sOwnSuffix == null || sOwnSuffix.FieldType != typeof(string)
                || sOwnNotices == null || stored == null || sOwnNotices.FieldType != typeof(List<>).MakeGenericType(stored)
                || sOwnText == null || sOwnText.FieldType != typeof(string) || sOwnLocalize == null || sOwnLocalize.ReturnType != typeof(string)
                || sOwnNotify == null)
            {
                AppliedLog().Add("overwatchstucknotice: StuckCheck.ResetTask or Common.sNotices differs from V123, off");
                return;
            }
            sOwNoticeReady = Instantiator.kHitchCauseHooks
                ? Patch(reset, "OnPerform", Type.EmptyTypes, typeof(HcOnPerformHook), "PerformHook", "PerformOrig")
                : Patch(reset, "OnPerform", Type.EmptyTypes, typeof(OwResetHook), "PerformHook", "PerformOrig");
            if (Instantiator.kHitchCauseHooks) TunedLog("kHitchCauseHooks", sOwNoticeReady, "Overwatch ResetTask.OnPerform timing");
            if (sOwNoticeReady) World.OnWorldQuitEventHandler += delegate { sOwNotice.Clear(); }; // flushed unshown
        }

        internal static void OverwatchNoticeWorldLoad() { sOwNotice.Clear(); }

        // ResetTask.OnPerform runs with the ResetTask as this; static helpers only (see OwAlarmHook).
        public class OwResetHook
        {
            public void PerformHook()
            {
                if (OwIdleHomeSkip(this)) return;  // owidlehome (OwIdleHome.cs, docs/903): idle-at-home NPC, no Stationary reset
                OwResetHiddenBefore(this);
                if (!ShortcutOn("overwatchstucknotice")) { PerformOrig(); OwResetHiddenAfter(this); return; }
                Sim sim = null;
                string suffix = null, name = null;
                ulong id = 0;
                IList prev = null, ours = null;
                try
                {
                    sim = (Sim)sOwnSim.GetValue(this);
                    suffix = (string)sOwnSuffix.GetValue(this);
                    if (sim != null && sim.SimDescription != null) { id = sim.SimDescription.SimDescriptionId; name = sim.FullName; } // before the reset
                    prev = (IList)sOwnNotices.GetValue(null);
                    ours = (IList)Activator.CreateInstance(sOwnNotices.FieldType);
                    sOwnNotices.SetValue(null, ours);
                }
                catch (Exception e) { OwNoticeFailed(e); ours = null; }
                try { PerformOrig(); }
                finally { if (ours != null) OwNoticeSort(ours, prev, sim, suffix, id, name); }
                OwResetHiddenAfter(this);
            }
            public void PerformOrig() { } // receives StuckCheck.ResetTask.OnPerform's original header
        }

        // owresethidden, prevention: before Overwatch's reset runs, its destination is checked the way Overwatch will use it
        // (Instantiation.FindRoutableLocation: FindGoodLocation Routable | PreferEmptyTiles from the destination, else None).
        // If that landing is in a hidden or closed room (HrSpotBad), the destination is replaced by a spot EA's reset would
        // accept: FindGoodLocation from the destination passing Sim.IsPointInLotSafelyRoutable (the visible side of the
        // wall, next to where Overwatch meant to put the Sim), else EA's AttemptToFindSafeLocation from where the Sim stands,
        // else the lot's entry point (HrGoodSpot). Overwatch then runs unchanged with that destination, so the Sim never
        // stands in the hidden room, not even for a tick. A good landing (or an NRaas build that already rejects hidden
        // rooms) is left alone: nothing changes then. [5140] destinations replaced; [5127] would replace (switch off).
        static void OwResetHiddenBefore(object task)
        {
            if (sOwnDest == null || sOwnSim == null) return;
            try
            {
                Sim sim = sOwnSim.GetValue(task) as Sim;
                if (sim == null || sim.HasBeenDestroyed || !sim.InWorld || sim.SimDescription == null || sim.SimDescription.IsTombMummy) return;
                if (ShortcutOn("owresethiddenhhx") && IsPlayerSim(sim)) return;  // review 2026-12-03: household rule, Overwatch's own landing
                Vector3 dest = (Vector3)sOwnDest.GetValue(task);
                if (dest == Vector3.Invalid) return;  // Overwatch uses EA's own placement then
                Vector3 land = OwFindRoutable(sim, dest);
                if (!HrSpotBad(land, sim)) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("owresethidden")) { c[5127]++; return; }
                LotLocation loc = LotLocation.Invalid;
                Lot lot = LotManager.GetLot(World.GetLotLocation(dest, ref loc));
                Vector3 safe = Vector3.Invalid, fwd;
                if (lot != null && !lot.IsWorldLot && GlobalFunctions.FindGoodLocation(sim, new World.FindGoodLocationParams(dest), out safe, out fwd)
                    && (!sim.IsPointInLotSafelyRoutable(lot, safe) || HrSpotBad(safe, sim))) safe = Vector3.Invalid;
                if (safe == Vector3.Invalid && (!sim.AttemptToFindSafeLocation(false, out safe, out fwd) || HrSpotBad(safe, sim))) safe = Vector3.Invalid;
                if (safe == Vector3.Invalid && lot != null && !lot.IsWorldLot) safe = HrGoodSpot(lot, sim);
                if (safe == Vector3.Invalid || HrSpotBad(safe, sim)) return;  // nothing better: the after-check is the backstop
                sOwnDest.SetValue(task, safe);
                c[5140]++;
                string what = "owresethidden: Overwatch's reset would have landed in hidden/closed room " + World.GetRoomId(land) + " on " + (lot != null ? lot.Name : "?") + ", destination moved to room " + World.GetRoomId(safe);
                ShortcutLog(sim.FullName + " -> " + what);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5126]++; }
        }

        // NRaas Instantiation.FindRoutableLocation's search (V123 source), for the prediction above.
        static Vector3 OwFindRoutable(Sim sim, Vector3 start)
        {
            Vector3 result, fwd;
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(start);
            p.BooleanConstraints = FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.PreferEmptyTiles;
            if (GlobalFunctions.FindGoodLocation(sim, p, out result, out fwd)) return result;
            p.BooleanConstraints = FindGoodLocationBooleans.None;
            GlobalFunctions.FindGoodLocation(sim, p, out result, out fwd);
            return result;
        }

        // owresethidden (docs/552 sec 13, default off). Overwatch's route-fail Stuck Check (StuckCheck.OnPostPlan: 10 failed
        // plans from one spot over 30 sim-minutes) resets the Sim AT THE FAILED ROUTE'S DESTINATION: ResetTask.OnPerform ->
        // Instantiation.AttemptToPutInSafeLocation(sim, r.GetDestPoint()) -> SetPosition(FindRoutableLocation(dest)), a
        // FindGoodLocation (Routable | PreferEmptyTiles, then None) with no StayInRoom, no routability and no room test
        // [verified, NRaas source]. The destination it could not reach, or the nearest free tile to it (a busy bar slot:
        // across the wall into the venue's hidden void), can be a world-builder hidden room or a room the Sim cannot leave.
        // After Overwatch's reset, a Sim standing in such a spot (HrSpotBad) is placed by EA's own reset placement
        // (AttemptToPutInSafeLocation: rejects hidden rooms, HiddenSafeSpotCheck scan 0 of 82 accepted) in the same tick:
        // Overwatch's reset already moved it, only the landing changes; a door the player locked is never crossed (the Sim
        // lands outside the room). Tomb mummies are left (EA locks them in on purpose). This is the backstop behind
        // OwResetHiddenBefore (a landing it could not predict or fix). Counters: [5124] re-placed, [5125] still in a bad
        // spot after EA's placement, [5126] errors, [5127] (OwResetHiddenBefore) would have been prevented with the switch on.
        static void OwResetHiddenAfter(object task)
        {
            try
            {
                Sim sim = sOwnSim != null ? sOwnSim.GetValue(task) as Sim : null;
                if (sim == null || sim.HasBeenDestroyed || !sim.InWorld || sim.SimDescription == null || sim.SimDescription.IsTombMummy) return;
                if (ShortcutOn("owresethiddenhhx") && IsPlayerSim(sim)) return;  // review 2026-12-03: household rule, as OwResetHiddenBefore
                if (!HrSpotBad(sim.Position, sim)) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("owresethidden")) return;  // counted as [5127] by OwResetHiddenBefore
                int room = sim.RoomId;
                Lot lot = sim.LotCurrent;
                sim.AttemptToPutInSafeLocation(false);
                bool still = HrSpotBad(sim.Position, sim);
                c[still ? 5125 : 5124]++;
                if (still) HrOwRetrapped(sim.SimDescription.SimDescriptionId);  // hiddenroomnpc may try again today (HiddenRoom.cs)
                string what = "owresethidden: Overwatch reset left the Sim in hidden/closed room " + room + " on " + (lot != null ? lot.Name : "?") + (still ? ", EA's placement kept it there" : ", re-placed by the game's safe-spot placement");
                ShortcutLog(sim.FullName + " -> " + what);
                MovedSims()[sim.FullName] = what + " @" + Math.Round(sim.Position.x, 1) + "," + Math.Round(sim.Position.z, 1) + " " + SimClock.CurrentTime().ToString();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5126]++; }
        }

        static bool sOwNoticeFailLogged;
        static void OwNoticeFailed(Exception e)
        {
            if (sOwNoticeFailLogged) return;
            sOwNoticeFailLogged = true;
            AppliedLog().Add("overwatchstucknotice: " + e.GetType().Name + " " + e.Message + " (notices left to Overwatch)");
        }

        // Puts Overwatch's notice list back and sorts what OnPerform queued: its stuck notice held, the rest sent on.
        static void OwNoticeSort(IList ours, IList prev, Sim sim, string suffix, ulong id, string name)
        {
            uint hcT0 = SrcNowUs(); // owresettime (HitchCause.cs)
            IList now = prev;
            try
            {
                object cur = sOwnNotices.GetValue(null);
                if (ReferenceEquals(cur, ours)) sOwnNotices.SetValue(null, prev);
                else now = (IList)cur; // Overwatch replaced the list meanwhile (world quit or load-up flush): keep theirs
            }
            catch (Exception e) { OwNoticeFailed(e); }
            if (ours.Count == 0) return;
            string expected = null;
            try
            {
                if (sim != null && suffix != null)
                    expected = (string)sOwnLocalize.Invoke(null, new object[] { "StuckCheck:" + suffix, sim.IsFemale, new object[] { sim } });
            }
            catch (Exception e) { OwNoticeFailed(e); }
            foreach (object notice in ours)
            {
                if (expected != null && expected == (string)sOwnText.GetValue(notice)) { OwNoticeHold(id, name); expected = null; continue; } // the one notice per reset
                try { if (now != null) now.Add(notice); else sOwnNotify.Invoke(null, new object[] { notice }); }
                catch (Exception e) { OwNoticeFailed(e); }
            }
            if (ShortcutOn("owresettime")) HcLine("owreset: notice sort " + name + ", " + (unchecked(SrcNowUs() - hcT0) / 1000) + " ms");
        }

        static void OwNoticeHold(ulong id, string name)
        {
            PatchCounters()[290]++;
            if (sOwNotice.Hold(id, name))
                AlarmManager.Global.AddAlarm(OverwatchNoticeCore.kWindowMinutes, TimeUnit.Minutes, OwNoticeFlush, "Ts3Fixes.OverwatchStuckNotice", AlarmType.NeverPersisted, null);
        }

        static void OwNoticeFlush()
        {
            int named; // NeverPersisted alarm: fires only in the world that opened the window (quit/load clear it)
            string text = sOwNotice.Take(out named);
            if (text == null) return;
            int[] c = PatchCounters();
            c[291]++;
            c[292] += named;
            StyledNotification.Show(new StyledNotification.Format(text, StyledNotification.NotificationStyle.kGameMessagePositive));
        }

        // Agent trigger (repros.json owstucknotice-*): Overwatch's own ResetTask.Perform(sim, Invalid, "Unroutable") for up to
        // n Sims that are not in the active household, as its Stuck Check does for an unroutable Sim (forced: these Sims are not
        // stuck, Overwatch resets them anyway). Returns the Sims started.
        public static string OverwatchStuckNoticeNow(int n)
        {
            if (!sOwNoticeReady || sOwnPerform == null) return "hook not in place (see applied log)";
            List<string> started = new List<string>();
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (started.Count >= n) break;
                if (IsPlayerSim(s) || !s.InWorld) continue;  // NPCs only (PlayerSims.cs)
                sOwnPerform.Invoke(null, new object[] { s, Vector3.Invalid, "Unroutable" });
                started.Add(s.FullName);
            }
            return started.Count + " ResetTasks: " + string.Join(", ", started.ToArray());
        }
    }
}
