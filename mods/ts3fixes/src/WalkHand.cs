using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // savestackmap and the walk-style release of GoHomeHook (gohomewalk) and VirtualHomeHook (vhomewalk), docs/1016 §15.
    // Neither hook method changes (a Sim asleep in either is on a saved stack; their IL must stay as in v0.3.5). Rules: WalkHandCore.cs.
    //   record: GhWalkCount (GoHomeHook, before EA's Run) and VfwEnter (VirtualHomeHook, before EA's Run) note the Sim's count before
    //     EA's request, with savestackmap on; the finally (GhWalkRelease / VhRelease) forgets it. Our memory only, never saved,
    //     cleared at world load and quit. A Run that starts with the switch off is never handed: its frame is held, as before.
    //   hand-over: at the start of every save with savestackmap on (CbSaveFlush, before EA writes anything), a Sim whose running
    //     interaction is that Run and whose count went up gets EA's request moved onto the interaction (its walk-style helper,
    //     which EA's Cleanup releases on every end: done, cancelled, reset, removed from the queue). The count does not change,
    //     so the walk does not change, household Sims included.
    //   finally: a request handed in this session, or found on the interaction after a load, is left to EA's Cleanup.
    //   map: SaveStackHooks.cs leaves a frame of either hook out only when nothing is left for its finally (SmWalkFree).
    //   load: the Sims whose running Run holds a handed request are noted again, so a finally that still runs (a stack that was
    //     written with our frame) leaves it to Cleanup too.
    // Counters: gohomewalk's 2477 (released or handed) / 2478 (errors), vhomewalk's 3402 / 3404 [own slots asked for].
    public static partial class Fixes
    {
        const int kWhCap = 256;
        static readonly Dictionary<Sim, int> sGhOpen = new Dictionary<Sim, int>();
        static readonly Dictionary<Sim, Dictionary<Sim.WalkStyle, int>> sVhOpen = new Dictionary<Sim, Dictionary<Sim.WalkStyle, int>>();
        static readonly Dictionary<Sim, bool> sGhHanded = new Dictionary<Sim, bool>();
        static readonly Dictionary<Sim, bool> sVhHanded = new Dictionary<Sim, bool>();
        static readonly Dictionary<Type, FieldInfo> sWhHelperMap = new Dictionary<Type, FieldInfo>();
        static string sWhLast = "";

        // ---- records (before EA's Run) ----
        static void WhOpenGh(Sim sim, int before)
        {
            if (sim == null) return;
            sGhHanded.Remove(sim);  // a new Run: an earlier hand-over of this Sim is over
            if (!ShortcutOn("savestackmap")) { sGhOpen.Remove(sim); return; }  // off: no hand-over at a save, nothing to note
            if (sGhOpen.Count >= kWhCap && !sGhOpen.ContainsKey(sim)) sGhOpen.Clear();
            sGhOpen[sim] = before;
        }

        static void WhOpenVh(Sim sim)
        {
            try
            {
                if (sim == null) return;
                sVhHanded.Remove(sim);
                if (!ShortcutOn("savestackmap")) { sVhOpen.Remove(sim); return; }
                IDictionary<Sim.WalkStyle, int> t = GhTable(sim);
                if (sVhOpen.Count >= kWhCap && !sVhOpen.ContainsKey(sim)) sVhOpen.Clear();
                sVhOpen[sim] = t == null ? null : new Dictionary<Sim.WalkStyle, int>(t);
            }
            catch (Exception) { PatchCounters()[3404]++; }
        }

        // ---- EA's state ----
        // The Sim's running interaction when it is a GoHome (home) or a GoToVirtualHomeInternal (!home) of that Sim.
        static InteractionInstance WhRun(Sim sim, bool home)
        {
            InteractionInstance run = sim != null && sim.InteractionQueue != null ? sim.InteractionQueue.RunningInteraction : null;
            if (run == null || run.InstanceActor != sim) return null;
            return (home ? run is GoHome : run is Sim.GoToVirtualHome.GoToVirtualHomeInternal) ? run : null;
        }

        // GoHome.WalkStyle / GoToVirtualHomeInternal.SimWalkStyle, public fields in EA 1.69 [verified, metadata]; a property is accepted too
        static Sim.WalkStyle WhStyle(InteractionInstance ii)
        {
            string n = ii is GoHome ? "WalkStyle" : "SimWalkStyle";
            for (Type t = ii.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(n, kInstAll | BindingFlags.DeclaredOnly);
                if (f != null && f.FieldType == typeof(Sim.WalkStyle)) return (Sim.WalkStyle)f.GetValue(ii);
                PropertyInfo p = t.GetProperty(n, kInstAll | BindingFlags.DeclaredOnly);
                if (p != null && p.PropertyType == typeof(Sim.WalkStyle) && p.CanRead) return (Sim.WalkStyle)p.GetValue(ii, null);
            }
            throw new MissingMemberException(n);
        }

        // Does the interaction's walk-style helper (InteractionInstance.RequestWalkStyle; SibFix.cs reads the same map) hold style
        // for sim? EA's GoHome and GoToVirtualHomeInternal request theirs on the Sim (docs/560 §2, docs/608 §4), never on the
        // helper, so a hold there is the hand-over's.
        static bool WhHolds(InteractionInstance ii, Sim sim, Sim.WalkStyle style)
        {
            if (ii == null || sim == null || sSfWalkHelper == null) return false;
            object h = sSfWalkHelper.GetValue(ii);
            if (h == null) return false;
            FieldInfo f;
            if (!sWhHelperMap.TryGetValue(h.GetType(), out f)) sWhHelperMap[h.GetType()] = f = h.GetType().GetField("mWalkStyleRequests", kInstAll);
            IEnumerable<KeyValuePair<Sim, List<Sim.WalkStyle>>> d = f == null ? null : f.GetValue(h) as IEnumerable<KeyValuePair<Sim, List<Sim.WalkStyle>>>;
            if (d == null) return false;
            foreach (KeyValuePair<Sim, List<Sim.WalkStyle>> kv in d) if (kv.Key == sim && kv.Value != null && kv.Value.Contains(style)) return true;
            return false;
        }

        // ---- hand-over at a save start ----
        // CbSaveFlush (CloudedBorn.cs) runs it first, in EA's static save calls (every save path), before anything is written.
        static void WalkHandSave()
        {
            if (!ShortcutOn("savestackmap")) return;
            int[] c = PatchCounters();
            int gh = 0, vh = 0;
            foreach (KeyValuePair<Sim, int> e in sGhOpen)
            {
                try { if (WhHand(e.Key, e.Value, true, true)) { sGhHanded[e.Key] = true; c[2477]++; gh++; } }
                catch (Exception) { c[2478]++; }
            }
            bool vOn = ShortcutOn("vhomewalk");
            foreach (KeyValuePair<Sim, Dictionary<Sim.WalkStyle, int>> e in sVhOpen)
            {
                try
                {
                    InteractionInstance run = WhRun(e.Key, false);
                    int before = -1;
                    if (run != null && e.Value != null && !e.Value.TryGetValue(WhStyle(run), out before)) before = -1;  // WsCount's -1: no entry
                    if (WhHand(e.Key, before, false, vOn)) { sVhHanded[e.Key] = true; c[3402]++; vh++; }
                }
                catch (Exception) { c[3404]++; }
            }
            if (gh + vh > 0) { sWhLast = "save: handed gohome=" + gh + " vhome=" + vh; DiagLine("walkhand: " + sWhLast); }
        }

        // One Sim: the request EA's Run added moves onto the running interaction. Count before = count after.
        static bool WhHand(Sim sim, int before, bool home, bool on)
        {
            if (sim == null || sim.HasBeenDestroyed) return false;
            InteractionInstance run = WhRun(sim, home);
            Sim.WalkStyle st = run == null ? Sim.WalkStyle.AutoSelect : WhStyle(run);
            bool styleSet = st != Sim.WalkStyle.AutoSelect;
            int now = styleSet ? GhCount(sim, st) : -1;
            if (!WalkHandCore.Hand(before, now, run != null, styleSet, styleSet && WhHolds(run, sim, st), on, IsPlayerSim(sim))) return false;  // IsPlayerSim, not HouseholdExempt: a save change, which HouseholdToo never lifts (CLAUDE.md)
            run.RequestWalkStyle(st);     // the interaction's helper: EA's Cleanup releases it
            sim.UnrequestWalkStyle(st);   // EA's Sim-level request, which only our finally would have released
            return true;
        }

        // ---- the hooks' finally (GhWalkRelease, VhRelease): true = leave the request to EA's Cleanup ----
        static bool GhLeftToCleanup(Sim sim, Sim.WalkStyle style)
        {
            sGhOpen.Remove(sim);
            bool here = sGhHanded.Remove(sim);
            return WalkHandCore.LeaveToCleanup(here, WhHolds(WhRun(sim, true), sim, style));
        }

        static bool VhLeftToCleanup(Sim sim, Sim.WalkStyle style)
        {
            sVhOpen.Remove(sim);
            bool here = sVhHanded.Remove(sim);
            return WalkHandCore.LeaveToCleanup(here, WhHolds(WhRun(sim, false), sim, style));
        }

        // ---- savestackmap (SaveStackHooks.cs SmFrames): may a GoHomeHook / VirtualHomeHook frame with this `this` be left out? ----
        static bool SmWalkFree(object self)
        {
            try
            {
                InteractionInstance ii = self as InteractionInstance;
                if (!(ii is GoHome) && !(ii is Sim.GoToVirtualHome.GoToVirtualHomeInternal)) return false;
                Sim.WalkStyle st = WhStyle(ii);
                bool styleSet = st != Sim.WalkStyle.AutoSelect;
                return WalkHandCore.MapFree(styleSet, styleSet && WhHolds(ii, ii.InstanceActor as Sim, st));
            }
            catch (Exception) { return false; }  // doubt: the frame stays, as before
        }

        // ---- world load and quit (Instantiator) ----
        // After a load nothing of ours is in memory: the Sims whose running Run holds a handed request (the save had it on the
        // interaction) are noted again, for a finally that still runs. The line proves in a save run that the helper is saved.
        public static void WalkHandWorldLoad()
        {
            WalkHandWorldQuit();
            int gh = 0, vh = 0;
            foreach (Sim sim in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                try
                {
                    InteractionInstance run = WhRun(sim, true);
                    if (run != null && WhHolds(run, sim, WhStyle(run))) { sGhHanded[sim] = true; gh++; }
                    run = WhRun(sim, false);
                    if (run != null && WhHolds(run, sim, WhStyle(run))) { sVhHanded[sim] = true; vh++; }
                }
                catch (Exception) { PatchCounters()[2478]++; }
            }
            if (gh + vh > 0) { sWhLast = "load: handed found gohome=" + gh + " vhome=" + vh; DiagLine("walkhand: " + sWhLast); }
        }

        public static void WalkHandWorldQuit()
        {
            sGhOpen.Clear(); sVhOpen.Clear(); sGhHanded.Clear(); sVhHanded.Clear();
        }
    }
}
