using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // jamexitstuck / jamexitstuckhh (tunings kJamExitStuck, kJamExitStuckHh, both default off; local 2026-12-04).
    // Natural runs: npcstallend logged "cancel did not take (left to the watchdog)" for Jam heads 63 times against 164
    // clean ends in 12 one-hour jobs (Foosball: 6 against 332), so a leaving jammer hangs until a later Sim reset.
    // [verified, decompiled] JamController.RemoveJammer(Sim, playExitAnim: true): a jammer in SweetMoveRequested or
    // PlayingSweetMove first waits (Simulator.Sleep loop) for Playing; a jammer in Playing is set to PendingExit and waits
    // for Exited. Neither loop tests an exit reason, so a cancel cannot reach the Sim. Only the controller's update writes
    // those values (UpdateStateForJammers: PlayingSweetMove -> Playing, PendingExit -> Exited; UpdateAnimationForJammers:
    // SweetMoveRequested -> PlayingSweetMove), and it runs from PlayLoopCallBack, the handler of event 200 that every
    // jammer's state machine gets, which acts only for the machine of mJammers[0].
    // [verified, decompiled] Both leaving paths (JamWithInstrument.StopPlaying, the gig's ClearJamController) set the
    // instrument's JamController field to null right before RemoveJammer(Actor, true), and JamWithInstrument.Cleanup
    // removes the jammer only while that field still points at the controller.
    // [inferred] So a Sim reset in that wait leaves its JamInfo in mJammers; when it is mJammers[0], no event 200 comes
    // any more and every later leaver of that jam hangs. Counter [97932] measures how often the first jammer is such a one.
    // Fix: every 10 sim-minutes a pass walks the live jam controllers (BandInstrument.JamController of every band
    // instrument, plus the controllers of the last pass that still hold a waiting jammer, since a leaver's own instrument
    // has already let go). A jammer seen in the same wait state at three passes in a row (so at least 20 sim-minutes)
    // gets the value its RemoveJammer loop waits for, the write EA's update would have made: Exited for PendingExit,
    // Playing for SweetMoveRequested / PlayingSweetMove. EA's RemoveJammer then finishes as usual (removes the jammer,
    // stops the jam sound when it was the last, plays Exit).
    // Leaving test for the sweet-move states (a playing jammer may sit in them for a moment): the jammer's instrument no
    // longer points at this controller (EA's own null write above). PendingExit is written by RemoveJammer only.
    // Scope (HhSharedCore.Scope with IsPlayerSim, as mopclaim / cleandefer): jamexitstuck = NPCs, jamexitstuckhh =
    // household and selected Sims; a Sim of unknown scope or none (a jammer left behind) counts as household.
    // Counters [97930] Exited written, [97931] Playing written, [97932] of those, the jam's first jammer was detached from
    // the controller or its Sim gone, [97933] would: stuck leavers left alone (scope switch off, once per stuck state), [97934]
    // errors. Log "jamexitstuck: ..." capped at 100 lines a session, no names.
    public static partial class Fixes
    {
        const int kJes = 97930;
        internal const int kJesNone = 0, kJesWait = 1, kJesExited = 2, kJesPlaying = 3, kJesLeft = 4;
        const int kJesSeen = 3;  // sightings 10 sim-minutes apart: the state held at least 20 sim-minutes
        internal sealed class JesTrack { public JamInfo.PlayState St; public int Seen; }
        static readonly FieldInfo sJesJammers = B12F(typeof(JamController), "mJammers");
        static Dictionary<JamInfo, JesTrack> sJes = new Dictionary<JamInfo, JesTrack>();
        static readonly Dictionary<JamController, bool> sJesCtl = new Dictionary<JamController, bool>();
        static AlarmHandle sJesAlarm = AlarmHandle.kInvalidHandle;
        static int sJesLines;

        // jammer state, leaving (instrument let go of the controller), sightings in that state, HhSharedCore scope
        internal static int JesDecide(JamInfo.PlayState st, bool leaving, int seen, int scope)
        {
            bool sweet = st == JamInfo.PlayState.SweetMoveRequested || st == JamInfo.PlayState.PlayingSweetMove;
            if (st != JamInfo.PlayState.PendingExit && !(sweet && leaving)) return kJesNone;  // not a state a leaver waits on
            if (seen < kJesSeen) return kJesWait;
            if (scope != HhSharedCore.kGo) return kJesLeft;
            return sweet ? kJesPlaying : kJesExited;
        }

        // every world load (from UfTpCleanupWorldLoad, sim thread)
        static void JamExitWorldLoad()
        {
            sJes.Clear(); sJesCtl.Clear();
            if (AlarmManager.Global == null) return;
            if (sJesAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sJesAlarm);
            sJesAlarm = AlarmManager.Global.AddAlarmRepeating(10f, TimeUnit.Minutes, delegate { try { JesPass(); } catch (Exception) { PatchCounters()[kJes + 4]++; } },
                10f, TimeUnit.Minutes, "Ts3Fixes.JamExitStuck", AlarmType.NeverPersisted, null);
        }

        static void JesPass()
        {
            bool on = ShortcutOn("jamexitstuck"), hh = ShortcutOn("jamexitstuckhh");
            // both switches off: the world is not searched. Only a controller tracked before (or handed over by the forced repro) is still
            // read: a stuck leaver of it counts as would [97933] and nothing is written
            if (sJesJammers == null) { sJes.Clear(); sJesCtl.Clear(); return; }
            int[] c = PatchCounters();
            Dictionary<JamController, bool> ctl = new Dictionary<JamController, bool>();  // controller -> an instrument points at it
            foreach (JamController jc in sJesCtl.Keys) ctl[jc] = false;
            if (on || hh)
                foreach (BandInstrument b in Sims3.Gameplay.Queries.GetObjects<BandInstrument>())
                    if (b != null && b.JamController != null) ctl[b.JamController] = true;
            sJesCtl.Clear();
            Dictionary<JamInfo, JesTrack> next = new Dictionary<JamInfo, JesTrack>();
            foreach (KeyValuePair<JamController, bool> kv in ctl)
            {
                bool waiting = false;
                try { waiting = JesController(kv.Key, sJes, next, on, hh, c, true); }
                catch (Exception) { c[kJes + 4]++; }
                if (waiting || kv.Value) sJesCtl[kv.Key] = true;
            }
            sJes = next;
        }

        // one controller at one pass; true when a jammer of it is still tracked
        static bool JesController(JamController jc, Dictionary<JamInfo, JesTrack> prev, Dictionary<JamInfo, JesTrack> next, bool on, bool hh, int[] c, bool log)
        {
            List<JamInfo> list = sJesJammers.GetValue(jc) as List<JamInfo>;
            if (list == null || list.Count == 0) return false;
            bool tracked = false;
            foreach (JamInfo ji in list.ToArray())
            {
                if (ji == null) continue;
                JamInfo.PlayState st = ji.CurrentPlayState;
                bool leaving = ji.Instrument == null || ji.Instrument.JamController != jc;
                JesTrack t;
                int seen = prev.TryGetValue(ji, out t) && t.St == st ? t.Seen + 1 : 1;
                bool player = IsPlayerSim(ji.Actor);  // null (a jammer left behind) or unknown scope: household
                int v = JesDecide(st, leaving, seen, HhSharedCore.Scope(true, true, player, on, hh));
                if (v == kJesNone) continue;
                if (v == kJesWait || v == kJesLeft)
                {
                    next[ji] = new JesTrack { St = st, Seen = seen };
                    tracked = true;
                    if (v == kJesLeft && seen == kJesSeen) c[kJes + 3]++;
                    continue;
                }
                ji.CurrentPlayState = v == kJesExited ? JamInfo.PlayState.Exited : JamInfo.PlayState.Playing;  // what UpdateStateForJammers writes
                c[v == kJesExited ? kJes : kJes + 1]++;
                JamInfo first = list[0];
                bool firstOff = first == null || first.Instrument == null || first.Instrument.JamController != jc || first.Actor == null || first.Actor.HasBeenDestroyed;
                if (firstOff) c[kJes + 2]++;
                if (log && sJesLines++ < 100)
                    DiagLine("jamexitstuck: " + (player ? "household" : "NPC") + " jammer in " + st + " for " + ((seen - 1) * 10) + "+ sim-min, wrote "
                        + (v == kJesExited ? "Exited" : "Playing") + " (jammers " + list.Count + ", first jammer " + (firstOff ? "detached or gone" : "playing") + ")");
            }
            return tracked;
        }

        // JamExitStuckCheck run: a throwaway JamController (never attached to an instrument) holding three placeholder jammers
        //   with no instrument and no Sim (household scope): PendingExit, SweetMoveRequested, Playing. Three passes of the live
        //   per-controller code with the live switches (own tracking, a throwaway counter array, no log). Household part fixed:
        //   after pass 3 PendingExit -> Exited and SweetMoveRequested -> Playing. NPC part: the decision for an NPC leaver.
        //   Controls: nothing written before the third sighting, Playing left alone, a sweet move of a jammer still on its
        //   instrument not leaving, a stuck leaver of a switched-off scope left alone. Nothing in the world changes.
        public static object JamExitStuckCheck(string what)
        {
            string missing = sJesJammers == null ? "JamController.mJammers" : "";
            string counters = B582Counters("jamexitstuck", kJes, new string[] { "Exited written", "Playing written", "first jammer detached or gone", "left (scope off)", "errors" }, missing);
            if (what == "result") { string line = JesResult(); DiagLine(line); return line + " | " + counters; }
            if (what == "force" || what == "pass" || what == "read") return JesForce(what);
            if (what != "run") return "jamexitstuck <run|result|force|pass|read>";
            bool on = ShortcutOn("jamexitstuck"), hh = ShortcutOn("jamexitstuckhh");
            bool hhFixed = false, early = false, npcFixed = false, controls = false;
            try
            {
                npcFixed = JesDecide(JamInfo.PlayState.PendingExit, true, kJesSeen, HhSharedCore.Scope(true, true, false, on, hh)) == kJesExited
                    && JesDecide(JamInfo.PlayState.PlayingSweetMove, true, kJesSeen, HhSharedCore.Scope(true, true, false, on, hh)) == kJesPlaying;
                if (missing.Length == 0)
                {
                    JamController jc = new JamController();
                    JamInfo a = new JamInfo(), b = new JamInfo(), p = new JamInfo();
                    a.CurrentPlayState = JamInfo.PlayState.PendingExit;
                    b.CurrentPlayState = JamInfo.PlayState.SweetMoveRequested;
                    p.CurrentPlayState = JamInfo.PlayState.Playing;
                    sJesJammers.SetValue(jc, new List<JamInfo>(new JamInfo[] { a, b, p }));
                    Dictionary<JamInfo, JesTrack> prev = new Dictionary<JamInfo, JesTrack>();
                    int[] scratch = new int[kJes + 5];
                    for (int pass = 1; pass <= kJesSeen; pass++)
                    {
                        Dictionary<JamInfo, JesTrack> next = new Dictionary<JamInfo, JesTrack>();
                        JesController(jc, prev, next, on, hh, scratch, false);
                        prev = next;
                        if (pass == kJesSeen - 1) early = a.CurrentPlayState != JamInfo.PlayState.PendingExit || b.CurrentPlayState != JamInfo.PlayState.SweetMoveRequested;
                    }
                    hhFixed = a.CurrentPlayState == JamInfo.PlayState.Exited && b.CurrentPlayState == JamInfo.PlayState.Playing;
                    controls = !early && p.CurrentPlayState == JamInfo.PlayState.Playing;
                }
                controls = controls
                    && JesDecide(JamInfo.PlayState.PendingExit, true, kJesSeen - 1, HhSharedCore.kGo) == kJesWait
                    && JesDecide(JamInfo.PlayState.SweetMoveRequested, false, kJesSeen, HhSharedCore.kGo) == kJesNone
                    && JesDecide(JamInfo.PlayState.Playing, true, kJesSeen, HhSharedCore.kGo) == kJesNone
                    && JesDecide(JamInfo.PlayState.PendingExit, true, kJesSeen, HhSharedCore.kExempt) == kJesLeft
                    && JesDecide(JamInfo.PlayState.PendingExit, true, kJesSeen, HhSharedCore.kWould) == kJesLeft;
            }
            catch (Exception) { PatchCounters()[kJes + 4]++; }
            bool any = on || hh;
            bool fixedNow = any && npcFixed == on && hhFixed == hh;  // each part follows its own switch
            return B582Line("jamexitstuck", any, "stuck leaver given its awaited state (NPC part " + npcFixed + ", household part " + hhFixed + ", switches "
                + (on ? "on" : "off") + "/" + (hh ? "on" : "off") + ")", fixedNow, "written before 20 sim-min, Playing, non-leaver sweet move, scope off: untouched", controls, missing, counters);
        }

        static string JesSwitch() { return ShortcutOn("jamexitstuck") || ShortcutOn("jamexitstuckhh") ? "on" : "off"; }

        // the result line (queue logRequire reads it from ts3native.log)
        static string JesResult()
        {
            int[] c = PatchCounters();
            return "jamexitstuck result (switch " + JesSwitch() + "): would 97933=" + c[kJes + 3] + ", fixed 97930=" + c[kJes] + ", errors 97934=" + c[kJes + 4]
                + ", playing written 97931=" + c[kJes + 1] + ", first jammer detached 97932=" + c[kJes + 2];
        }

        // forced repro (jamexitstuck-force): 'force' builds a JamController never attached to an instrument whose two jammers
        // are leavers stuck in RemoveJammer's PendingExit wait (no instrument: EA's null write before RemoveJammer), one with a
        // household Sim and one with an NPC as Actor (the Sims are only read for scope, never touched), and hands it to the live
        // tracking (sJesCtl), as a controller of the last pass still holding a waiting jammer. 'pass' runs the live pass
        // (JesPass, the 10 sim-minute alarm's body, live switches and counters); 'read' returns the jammers' states, the
        // counter deltas since 'force' and the verdict. Nothing in the world changes.
        static JamController sJesForceCtl;
        static JamInfo sJesForceHh, sJesForceNpc;
        static int[] sJesForceBase;
        static int sJesForcePasses;
        static string JesForce(string what)
        {
            int[] c = PatchCounters();
            if (what == "force")
            {
                if (sJesJammers == null) return "jamexitstuck force: JamController.mJammers missing (setup failed)";
                Sim hhSim = null, npc = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                    if (IsPlayerSim(s)) { if (hhSim == null) hhSim = s; }
                    else if (npc == null && s.SimDescription.IsHuman) npc = s;
                }
                if (hhSim == null || npc == null) return "jamexitstuck force: no " + (hhSim == null ? "household Sim" : "NPC") + " in the world (setup failed)";
                if (sJesForceCtl != null) sJesCtl.Remove(sJesForceCtl);
                sJesForceCtl = new JamController();
                sJesForceHh = new JamInfo();  // EA's (Sim, instrument, state) constructor reads instrument.SkillName
                sJesForceHh.Actor = hhSim;
                sJesForceHh.CurrentPlayState = JamInfo.PlayState.PendingExit;
                sJesForceNpc = new JamInfo();
                sJesForceNpc.Actor = npc;
                sJesForceNpc.CurrentPlayState = JamInfo.PlayState.PendingExit;
                sJesJammers.SetValue(sJesForceCtl, new List<JamInfo>(new JamInfo[] { sJesForceHh, sJesForceNpc }));
                sJesCtl[sJesForceCtl] = true;
                sJesForceBase = new int[] { c[kJes], c[kJes + 1], c[kJes + 3], c[kJes + 4] };
                sJesForcePasses = 0;
                return "jamexitstuck force: setup, 2 leavers in PendingExit (one household Sim, one NPC)";
            }
            if (sJesForceCtl == null || sJesForceBase == null) return "jamexitstuck force: no setup (run 'force' first)";
            if (what == "pass")
            {
                if (!sJesCtl.ContainsKey(sJesForceCtl) && (sJesForceHh.CurrentPlayState == JamInfo.PlayState.PendingExit || sJesForceNpc.CurrentPlayState == JamInfo.PlayState.PendingExit))
                    sJesCtl[sJesForceCtl] = true;  // a pass may have dropped it before its first sighting
                try { JesPass(); } catch (Exception) { c[kJes + 4]++; }
                sJesForcePasses++;
                return "jamexitstuck force: pass " + sJesForcePasses + ", household " + sJesForceHh.CurrentPlayState + ", NPC " + sJesForceNpc.CurrentPlayState;
            }
            bool stuck = sJesForceHh.CurrentPlayState == JamInfo.PlayState.PendingExit && sJesForceNpc.CurrentPlayState == JamInfo.PlayState.PendingExit;
            bool done = sJesForceHh.CurrentPlayState == JamInfo.PlayState.Exited && sJesForceNpc.CurrentPlayState == JamInfo.PlayState.Exited;
            string v = sJesForcePasses < kJesSeen ? "NOBUG" : done ? "FIXED" : stuck ? "BROKEN" : "NOBUG";
            return "jamexitstuck force (switch " + JesSwitch() + "): household jammer " + sJesForceHh.CurrentPlayState + ", NPC jammer " + sJesForceNpc.CurrentPlayState
                + " after " + sJesForcePasses + " passes; would +" + (c[kJes + 3] - sJesForceBase[2]) + ", fixed +" + (c[kJes] - sJesForceBase[0])
                + ", errors +" + (c[kJes + 4] - sJesForceBase[3]) + "; verdict: " + v;
        }
    }
}
