using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // djboohome (tuning kDjBooHome, ON by default: restores EA's intended behavior; docs/2582). EA bug fix [verified,
    // decompiled DJTurntable.BooDJ / GoToLot / InteractionDefinition.Test / Sim.MakeSimGoHome]: BooDJ is autonomous only (Test
    // needs isAutonomous and music playing). A Sim that boos again while its boo wait (kMinBooWaitTime..kMaxBooWaitTime) has
    // not expired leaves with chance kChanceBooingSimWillLeave: Run pushes GoToLot to Actor.LotHome as a must-run continuation,
    // cancellableByPlayer false, and drops the Sim's boo entry.
    // (1) A Sim with no home lot (homeless townies, tourists) gets a GoToLot whose target is null: the queue's insert Test
    // returns Root_Null_Target, nothing is queued and the Sim stays. EA's own leave path for Sims without LotHome is
    // Sim.MakeSimGoHome (GoToVirtualHome). (2) An active-household Sim that boos autonomously gets a go-home the player cannot
    // cancel.
    // Fix: (1) when EA took the leave branch (seen through EA's own HasBooTimeExpired answer, recorded per Sim by a second
    // swap, and the boo entry gone after Run) for an NPC with no home lot, EA's Sim.MakeSimGoHome; (2) for a player's Sim with
    // a home lot, the GoToLot EA just queued (queue compared before and after) is made cancellable by the player. A player's
    // Sim with no home lot keeps EA's result (nothing queued). No teleport or fake. The hooks go in only when on at load.
    // Counters [13620] homeless NPCs sent to EA's virtual home, [13621] player's Sims' go-homes made cancellable, [13622] errors,
    // [14510] would: either case seen with the runtime switch off (the detection is read-only and runs only in BooDJ.Run, which
    // is rare), EA's result kept. Forced repro: djboohome-force (agent step djboohome_force).
    public static partial class Fixes
    {
        const int kDjbVirtual = 13620, kDjbCancel = 13621, kDjbErrors = 13622, kDjbWould = 14510;
        // EA's HasBooTimeExpired answer per Sim, only while one of our BooDJ.Run hooks waits for it
        static readonly Dictionary<ulong, bool> sDjbExpired = new Dictionary<ulong, bool>();

        static void ApplyDjBooHome()
        {
            if (!ShortcutOn("djboohome")) return;
            Patch(typeof(DJTurntable.BooDJ), "HasBooTimeExpired", typeof(DjbExpiredHook), "ExpiredHook", "ExpiredOrig");
            Patch(typeof(DJTurntable.BooDJ), "Run", typeof(DjbRunHook), "RunHook", "RunOrig");
        }

        // GoToLot entries now in the Sim's queue (the go-home EA pushes is one of them).
        static List<InteractionInstance> DjbGoToLots(Sim a)
        {
            List<InteractionInstance> list = new List<InteractionInstance>();
            if (a == null || a.InteractionQueue == null) return list;
            foreach (InteractionInstance ii in a.InteractionQueue.InteractionList)
                if (ii is GoToLot) list.Add(ii);
            return list;
        }

        // Agent check: hooks, switch, the rule rows, counters.
        public static string DjBooHomeCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "djboohome result (switch " + (ShortcutOn("djboohome") ? "on" : "off") + "): would " + kDjbWould + "=" + c[kDjbWould]
                    + ", fixed " + kDjbVirtual + "=" + c[kDjbVirtual] + ", errors " + kDjbErrors + "=" + c[kDjbErrors]
                    + ", cancellable " + kDjbCancel + "=" + c[kDjbCancel];
                DiagLine(line);
                return line;
            }
            bool rows = DjBooHomeCore.Decide(true, true, true, false, false, false) == DjBooHomeCore.kVirtualHome
                && DjBooHomeCore.Decide(true, true, false, true, true, false) == DjBooHomeCore.kCancellable
                && DjBooHomeCore.Decide(false, true, true, false, false, false) == DjBooHomeCore.kEa
                && !DjBooHomeCore.LeaveFired(true, true, true, false);
            return "djboohome " + what + ": hooks=" + (EpSwapCount(typeof(DjbExpiredHook)) + EpSwapCount(typeof(DjbRunHook))) + "/2 switch="
                + (ShortcutOn("djboohome") ? 1 : 0) + " rows=" + rows + " waiting=" + sDjbExpired.Count
                + " virtualhome=" + c[kDjbVirtual] + " cancellable=" + c[kDjbCancel] + " errors=" + c[kDjbErrors];
        }

        // Swapped onto DJTurntable.BooDJ.HasBooTimeExpired: records EA's answer for a waiting Run hook
        public class DjbExpiredHook
        {
            public bool ExpiredHook(Sim actor)
            {
                bool r = ExpiredOrig(actor);
                try
                {
                    ulong id = actor == null || actor.SimDescription == null ? 0 : actor.SimDescription.SimDescriptionId;
                    if (id != 0 && sDjbExpired.ContainsKey(id)) sDjbExpired[id] = r;
                }
                catch (Exception) { PatchCounters()[kDjbErrors]++; }
                return r;
            }
            public bool ExpiredOrig(Sim actor) { return false; } // receives DJTurntable.BooDJ.HasBooTimeExpired
        }

        // Swapped onto DJTurntable.BooDJ.Run: `this` is EA's interaction.
        public class DjbRunHook
        {
            public bool RunHook()
            {
                // The detection below is read-only (queue scan, boo entry), so it runs with the switch off too (would counter).
                Sim a = null;
                DJTurntable dj = null;
                ulong id = 0;
                bool hadEntry = false;
                List<InteractionInstance> before = null;
                try
                {
                    DJTurntable.BooDJ me = (DJTurntable.BooDJ)(object)this;
                    a = me.Actor;
                    dj = me.Target;
                    id = a.SimDescription.SimDescriptionId;
                    hadEntry = dj.SimBooWaitTime.ContainsKey(id);
                    before = DjbGoToLots(a);
                    sDjbExpired[id] = true;  // placeholder: "no answer seen" is read as expired (no leave)
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDjbErrors]++; a = null; }
                bool r;
                bool expiredSeen = false, expired = true;
                try { r = RunOrig(); }
                finally
                {
                    if (id != 0 && sDjbExpired.TryGetValue(id, out expired)) { expiredSeen = true; sDjbExpired.Remove(id); }
                }
                if (a == null || before == null) return r;
                try
                {
                    bool leave = DjBooHomeCore.LeaveFired(hadEntry, expiredSeen, expired, dj.SimBooWaitTime.ContainsKey(id));
                    GoToLot pushed = null;
                    foreach (InteractionInstance ii in DjbGoToLots(a))
                        if (!before.Contains(ii)) { pushed = (GoToLot)ii; break; }
                    int d = DjBooHomeCore.Decide(true, leave, a.LotHome == null, a.IsSelectable, pushed != null, pushed != null && pushed.CancellableByPlayer);
                    if (d != DjBooHomeCore.kEa && !ShortcutOn("djboohome")) PatchCounters()[kDjbWould]++;
                    else if (d == DjBooHomeCore.kVirtualHome)
                    {
                        Sim.MakeSimGoHome(a, false, a.InheritedPriority());
                        PatchCounters()[kDjbVirtual]++;
                    }
                    else if (d == DjBooHomeCore.kCancellable)
                    {
                        pushed.CancellableByPlayer = true;
                        PatchCounters()[kDjbCancel]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDjbErrors]++; }
                return r;
            }
            public bool RunOrig() { return false; } // receives DJTurntable.BooDJ.Run
        }
    }
}
