using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // watchwaitdead / watchwaitdeadhh (kWatchWaitDead / kWatchWaitDeadHh, default off). Built from code, not yet run in game.
    // [verified, decompiled] PlayInstrument.DoPlayInstrument, after its play loop and StopPlaying, fires
    // PerformanceFinishedEvent and sleeps `while (PerformanceFinishedEvent != null && now < start +
    // LongestWatcherWaitTimeMinutes)` (120): no exit reason is read, so a cancel does nothing there (npcstallend "cancel
    // did not take" on Guitar / Piano / Drums / BassGuitar Jam; step log sample: "phase watcherwait listeners 2", the Sim's
    // exit reason already set before the cancel). A watcher (WatchBase.Run) takes its listener off only at the end of its
    // own Run or in its Cleanup, and only while its mPlayInstance is set. A listener whose watcher interaction is gone from
    // its Sim's queue, or whose Sim is destroyed, is never removed: the performer waits the full two sim-hours for nobody.
    // Fix: no hook. In npcstallend's pass over standing Sims (so it needs npcstallend on), a performer inside that wait
    // gets the dead listeners taken off the event (the watcher's own RemoveEventListeners write). EA's loop then ends as
    // soon as the live watchers are done; live watchers are never touched and EA's cap stays.
    // Scope: watchwaitdead = performers the player does not control; watchwaitdeadhh = household and selected performers
    // (acts only with watchwaitdead).
    // Counters: [9360] dead listeners removed / [9361] waits looked at / [9362] waits with only live listeners /
    // [9363] out of scope (would) / [9364] errors / [9365] lines. Log "watchwaitdead: ..." (no names, 50 lines a session).
    // Check: WatchWaitDeadCheck. Self-check: tools/selftest/watchwaitdead.
    public static partial class Fixes
    {
        const int kWwd = 9360;
        const BindingFlags kWwdDeclared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static FieldInfo WwdEventField(object o, string name)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, kWwdDeclared);
                if (f != null) return f;
            }
            return null;
        }

        static bool WwdDead(Delegate d)
        {
            InteractionInstance w = d.Target as InteractionInstance;
            if (w == null) return WatchWaitDeadCore.Dead(false, false, true);
            Sim a = w.InstanceActor;
            bool gone = a == null || a.HasBeenDestroyed || a.InteractionQueue == null;
            return WatchWaitDeadCore.Dead(true, gone, !gone && a.InteractionQueue.HasInteraction(w));
        }

        // Called from NseSim for a Sim that stood with the same head since the last pass.
        static void WwdSim(Sim s, InteractionInstance head)
        {
            bool on = ShortcutOn("watchwaitdead");
            if (!on && !ShortcutOn("watchwaitdeadlog")) return;
            int[] c = PatchCounters();
            try
            {
                FieldInfo stopF = WwdEventField(head, "mStopShouldBeCalled");
                if (stopF == null) return;  // not a PlayInstrument
                FieldInfo playF = WwdEventField(head, "mPlaying"), evF = WwdEventField(head, "PerformanceFinishedEvent");
                if (playF == null || evF == null) return;
                Delegate ev = evF.GetValue(head) as Delegate;
                Delegate[] list = ev == null ? null : ev.GetInvocationList();
                if (!WatchWaitDeadCore.InWait(true, (bool)playF.GetValue(head), (bool)stopF.GetValue(head), list == null ? 0 : list.Length)) return;
                c[kWwd + 1]++;
                int scope = WatchWaitDeadCore.Scope(IsPlayerSim(s), on, ShortcutOn("watchwaitdeadhh"));
                int dead = 0;
                Delegate left = ev;
                for (int i = 0; i < list.Length; i++)
                    if (WwdDead(list[i])) { dead++; left = Delegate.Remove(left, list[i]); }
                if (dead == 0) { c[kWwd + 2]++; return; }
                if (scope != WatchWaitDeadCore.kGo) { c[kWwd + 3]++; WwdLog("would remove " + dead + " of " + list.Length + " listeners"); return; }
                evF.SetValue(head, left);
                c[kWwd] += dead;
                WwdLog("removed " + dead + " of " + list.Length + " dead listeners from a performer's watcher wait");
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWwd + 4]++; }
        }

        static void WwdLog(string s) { int[] c = PatchCounters(); if (c[kWwd + 5] < 50) { c[kWwd + 5]++; DiagLine("watchwaitdead: " + s); } }

        public static string WatchWaitDeadCheck(string what)
        {
            int[] c = PatchCounters();
            bool rule = WatchWaitDeadCore.InWait(true, false, false, 1) && !WatchWaitDeadCore.InWait(true, true, false, 1)
                && WatchWaitDeadCore.Dead(true, false, false) && !WatchWaitDeadCore.Dead(true, false, true)
                && WatchWaitDeadCore.Scope(true, true, false) == WatchWaitDeadCore.kNone;
            return "watchwaitdead " + (ShortcutOn("watchwaitdead") ? "on" : "off") + ", watchwaitdeadhh " + (ShortcutOn("watchwaitdeadhh") ? "on" : "off")
                + ", npcstallend " + (ShortcutOn("npcstallend") ? "on" : "off") + ", rule " + (rule ? "ok" : "BAD")
                + "; removed " + c[kWwd] + ", waits " + c[kWwd + 1] + ", all live " + c[kWwd + 2] + ", would " + c[kWwd + 3] + ", errors " + c[kWwd + 4];
        }
    }
}
