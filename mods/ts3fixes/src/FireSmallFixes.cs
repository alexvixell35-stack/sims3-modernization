using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two small EA fixes around fire tiles (docs/985 §3b, §3c), each off by default with a household variant.
    //
    // firegonetile / firegonetilehh (kFireGoneTile / kFireGoneTileHh). [verified, decompiled] ExtinguishBase.RemoveFire
    // tests the tile after the walk only for "someone else is using it" (UseCount != 0: go on to the next tile). A tile
    // that was destroyed during the walk (put out by another Sim, a sprinkler, rain, its lifetime) has UseCount 0, so the
    // Sim sprays the empty spot for the full Fire.TimeToExtinguish (15 sim-minutes for a full fire). Fix:
    // Fire.TimeToExtinguish answers 0 for a destroyed tile, so EA's timed loop ends on its next tick and the Sim goes on
    // to the next tile as it does for a tile in use. Not changed: EA still sends its put-out event for that tile.
    // Counters: [7180] destroyed tiles not sprayed, [7181] would (off), [7182] errors.
    //
    // firewatchlist / firewatchlisthh (kFireWatchList / kFireWatchListHh). [verified, decompiled] FireSource.WatchFire.Run
    // adds the Sim to the fire's mSimsWatchingFire first. Its three failed-route exits return without removing it (the
    // exit for a Sim who will not watch does remove it). FireSource.FireReaction skips every Sim in that list, so a Sim
    // whose walk to the watching spot failed no longer reacts to that fire at all, and the list's count picks the road
    // spots of later watchers. Fix: a watch that returns false or throws removes its Sim from the list.
    // Counters: [7184] Sims removed, [7185] would (off), [7186] errors.
    // FireGoneTileCheck / FireWatchListCheck("result") log "<sw> result (switch on|off): would n=.., fixed n=.., errors n=..; hh on|off"
    // (repros firegonetile-force, firewatchlist-force).
    public static partial class Fixes
    {
        const int kFgt = 7180, kFwl = 7184;
        const BindingFlags kFsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sFwlList = typeof(FireSource).GetField("mSimsWatchingFire", kFsfAll);

        static void ApplyFireSmallFixes()
        {
            // called from ApplyTuned: the package tuning is set there
            if (Instantiator.kFireGoneTile || Instantiator.kFireGoneTileHh)  // default off: no hook
                TunedLog("kFireGoneTile", Patch(typeof(Fire), "TimeToExtinguish", new Type[] { typeof(Sim) }, typeof(FgtTimeHook), "TimeHook", "TimeOrig"), "firegonetile hook");
            if (Instantiator.kFireWatchList || Instantiator.kFireWatchListHh)
            {
                if (sFwlList == null) AppliedLog().Add("firewatchlist: FireSource.mSimsWatchingFire not found, not patched");
                else TunedLog("kFireWatchList", Patch(typeof(FireSource.WatchFire), "Run", Type.EmptyTypes, typeof(FwlRunHook), "RunHook", "RunOrig"), "firewatchlist hook");
            }
        }

        public class FgtTimeHook
        {
            public float TimeHook(Sim actor)
            {
                float ea = TimeOrig(actor);
                try
                {
                    Fire f = (Fire)(object)this;
                    if (!f.HasBeenDestroyed) return ea;
                    int[] c = PatchCounters();
                    if (!ShortcutOn(IsPlayerSim(actor) ? "firegonetilehh" : "firegonetile")) { c[kFgt + 1]++; return ea; }
                    c[kFgt]++;
                    return FirePutOutCore.GoneTileTime(true, true, ea);
                }
                catch (Exception) { PatchCounters()[kFgt + 2]++; return ea; }
            }
            public float TimeOrig(Sim actor) { return 0f; } // receives Fire.TimeToExtinguish(Sim)'s original body
        }

        public class FwlRunHook
        {
            public bool RunHook()
            {
                bool finished = false, result = false;
                try { result = RunOrig(); finished = true; return result; }
                finally
                {
                    try { FwlAfter((InteractionInstance)(object)this, finished, result); }
                    catch (Exception) { PatchCounters()[kFwl + 2]++; }  // nothing in FwlAfter yields
                }
            }
            public bool RunOrig() { return false; } // receives FireSource.WatchFire.Run()'s original body
        }

        static void FwlAfter(InteractionInstance ii, bool finished, bool result)
        {
            if (finished && result) return;
            Sim a = ii.InstanceActor;
            FireSource src = ii.Target as FireSource;
            if (a == null || src == null) return;
            List<Sim> list = sFwlList.GetValue(src) as List<Sim>;
            bool listed = list != null && list.Contains(a);
            if (!FirePutOutCore.WatchRemove(true, finished, result, listed)) return;
            int[] c = PatchCounters();
            if (!ShortcutOn(IsPlayerSim(a) ? "firewatchlisthh" : "firewatchlist")) { c[kFwl + 1]++; return; }
            while (list.Remove(a)) { }
            c[kFwl]++;
        }

        public static object FireSmallFixesCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "run")
            {
                bool ok = FirePutOutCore.GoneTileTime(true, true, 15f) == 0f
                    && FirePutOutCore.GoneTileTime(true, false, 15f) == 15f   // control: a live tile keeps EA's time
                    && FirePutOutCore.GoneTileTime(false, true, 15f) == 15f   // control: switch off
                    && FirePutOutCore.WatchRemove(true, true, false, true) && FirePutOutCore.WatchRemove(true, false, false, true)
                    && !FirePutOutCore.WatchRemove(true, true, true, true)    // control: a watch that ran keeps EA's list
                    && !FirePutOutCore.WatchRemove(true, true, false, false); // control: not listed
                return "FireSmallFixesCheck run: rules " + (ok ? "ok" : "WRONG") + ", watcher list " + (sFwlList != null ? "ok" : "MISSING")
                    + ", live firegonetile " + CkLive("firegonetile") + ", firewatchlist " + CkLive("firewatchlist");
            }
            return "FireSmallFixesCheck result: gone tiles not sprayed " + c[kFgt] + ", would " + c[kFgt + 1] + ", errors " + c[kFgt + 2]
                + "; watchers removed " + c[kFwl] + ", would " + c[kFwl + 1] + ", errors " + c[kFwl + 2];
        }

        // One log line per switch per ask (queue logRequire reads ts3native.log). "run" is FireSmallFixesCheck's.
        public static object FireGoneTileCheck(string what)
        {
            if (what != "result") return FireSmallFixesCheck(what);
            int[] c = PatchCounters();
            string line = "firegonetile result (switch " + (ShortcutOn("firegonetile") ? "on" : "off") + "): would " + (kFgt + 1) + "=" + c[kFgt + 1]
                + ", fixed " + kFgt + "=" + c[kFgt] + ", errors " + (kFgt + 2) + "=" + c[kFgt + 2] + "; hh " + (ShortcutOn("firegonetilehh") ? "on" : "off");
            DiagLine(line);
            return line;
        }

        public static object FireWatchListCheck(string what)
        {
            if (what != "result") return FireSmallFixesCheck(what);
            int[] c = PatchCounters();
            string line = "firewatchlist result (switch " + (ShortcutOn("firewatchlist") ? "on" : "off") + "): would " + (kFwl + 1) + "=" + c[kFwl + 1]
                + ", fixed " + kFwl + "=" + c[kFwl] + ", errors " + (kFwl + 2) + "=" + c[kFwl + 2] + "; hh " + (ShortcutOn("firewatchlisthh") ? "on" : "off");
            DiagLine(line);
            return line;
        }
    }
}
