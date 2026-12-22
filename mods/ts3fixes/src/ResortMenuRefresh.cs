using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // resortmenurefresh (tuning kResortMenuRefresh, ON by default: exact performance fix; docs/2801).
    //
    // [verified, decompiled Sims3.Gameplay.Objects.Resort.ResortFrontDesk / Sims3.Gameplay.Controllers.ResortManager]
    // The front desk's check-in menu entries (AskToCheckIn.Definition.AddInteractions on the clerk, and
    // AskToCheckInOffLot.Definition.AddInteractionsHelper on the desk, each for the plain and the "with" definition, plus
    // ResortFrontDesk.GetProxyInteractions, which calls the helper twice in a row) each start with
    // ResortManager.RefreshResortData(): ResortData.Refresh recomputes the rating, GetMaxOccupancy (3 lot scans),
    // GetExpenses (an IResortScoreObject lot scan with the upkeep and wage getters) and the price, and only when one of
    // them changed also the occupancy and UpdateAmentityObjectTotal (every object on the lot). One menu build calls it 2-6
    // times for the same manager. A repeat inside the same uninterrupted script run is a no-op: nothing between two menu
    // entries' AddInteractions writes the rating, the lot's objects, the shifts, the moonlighting hours, the price level or
    // the maintenance crew, Refresh's own side effect (UpdateAmentityObjectTotal) writes only the amenity data, which
    // Refresh does not read, and the compare then finds every value equal (pure getters, no random draw).
    // Fix (same results): on the menu path only (inside one of those AddInteractions calls), a RefreshResortData for the
    // manager refreshed last on the menu path in the same frame (GameUtils.GetFrameNumber), the same simulator tick
    // (Simulator.TicksElapsed) and the same script task (Simulator.CurrentTask), i.e. with no yield in between, is skipped.
    // Not skipped when the stored price is NaN (a resort with no rooms and no expenses: EA's compare is then never equal
    // and its repeat rewrites the same values). Every other caller (load, import, hourly and daily updates) is EA's path.
    // Read-only towards Sims: no household rule applies.
    //
    // Counters: [30110] refreshes saved (switch on), [30111] would save (runtime switch off), [30112] errors (EA's
    // Refresh ran). Check: ResortMenuRefreshChecks.cs.
    public static partial class Fixes
    {
        const int kRmrSaved = 30110, kRmrWould = 30111, kRmrErrors = 30112;
        static int sRmrDepth;
        static ResortManager sRmrMgr;
        static uint sRmrFrame;
        static long sRmrTick;
        static ObjectGuid sRmrTask;

        static void ApplyResortMenuRefresh()
        {
            if (!ShortcutOn("resortmenurefresh")) return;
            const BindingFlags nb = BindingFlags.Public | BindingFlags.NonPublic;
            Type ask = typeof(ResortFrontDesk).GetNestedType("AskToCheckIn", nb), off = typeof(ResortFrontDesk).GetNestedType("AskToCheckInOffLot", nb);
            Type askDef = ask != null ? ask.GetNestedType("Definition", nb) : null, offDef = off != null ? off.GetNestedType("Definition", nb) : null;
            if (askDef == null || offDef == null) { AppliedLog().Add("ResortFrontDesk check-in definitions not found, resortmenurefresh not patched"); return; }
            // the scope hooks first: a refresh skip without its scope would never fire, a scope without the skip costs nothing
            if (!Patch(askDef, "AddInteractions", null, typeof(RmrAskHook), "MenuHook", "MenuOrig")) return;
            if (!Patch(offDef, "AddInteractionsHelper", null, typeof(RmrOffHook), "MenuHook", "MenuOrig")) return;
            Patch(typeof(ResortManager), "RefreshResortData", null, typeof(RmrHook), "RefreshHook", "RefreshOrig");
        }

        // Pure (also used by the check): is this menu-path refresh a repeat that EA would make a no-op?
        internal static bool RmrRepeat(bool sameManager, bool sameFrame, bool sameTick, bool sameTask, bool priceNaN)
        {
            return sameManager && sameFrame && sameTick && sameTask && !priceNaN;
        }

        public class RmrAskHook
        {
            public void MenuHook(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results)
            {
                sRmrDepth++;
                try { MenuOrig(iop, actor, target, results); }
                finally { sRmrDepth--; }
            }
            public void MenuOrig(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results) { } // receives ResortFrontDesk.AskToCheckIn.Definition.AddInteractions's original body
        }

        public class RmrOffHook
        {
            public void MenuHook(InteractionObjectPair iop, Sim actor, ResortFrontDesk target, bool ignoreResortWorker, List<InteractionObjectPair> results)
            {
                sRmrDepth++;
                try { MenuOrig(iop, actor, target, ignoreResortWorker, results); }
                finally { sRmrDepth--; }
            }
            public void MenuOrig(InteractionObjectPair iop, Sim actor, ResortFrontDesk target, bool ignoreResortWorker, List<InteractionObjectPair> results) { } // receives ResortFrontDesk.AskToCheckInOffLot.Definition.AddInteractionsHelper's original body
        }

        public class RmrHook
        {
            public void RefreshHook()
            {
                if (sRmrDepth <= 0) { RefreshOrig(); return; }
                ResortManager m = (ResortManager)(object)this;
                int[] c = PatchCounters();
                uint frame = 0; long tick = 0; ObjectGuid task = ObjectGuid.InvalidObjectGuid;
                bool keyed = false;
                try
                {
                    frame = GameUtils.GetFrameNumber(); tick = Simulator.TicksElapsed(); task = Simulator.CurrentTask;
                    keyed = true;
                    if (RmrRepeat(ReferenceEquals(m, sRmrMgr), frame == sRmrFrame, tick == sRmrTick, task == sRmrTask, float.IsNaN(m.GetResortData().PricePerRoom)))
                    {
                        if (ShortcutOn("resortmenurefresh")) { c[kRmrSaved]++; return; }
                        c[kRmrWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRmrErrors]++; keyed = false; }
                sRmrMgr = null;  // a Refresh that throws leaves nothing to repeat
                RefreshOrig();
                if (keyed) { sRmrMgr = m; sRmrFrame = frame; sRmrTick = tick; sRmrTask = task; }
            }
            public void RefreshOrig() { } // receives ResortManager.RefreshResortData's original body
        }
    }
}
