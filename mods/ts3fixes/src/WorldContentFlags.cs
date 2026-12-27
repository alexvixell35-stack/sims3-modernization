using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3201: WorldContentFlags, a shared per-world "is this content here at all" answer for gates on hot checks that
    // only matter when some content exists (tomb or hidden rooms, diving lots). One scan of LotManager.AllLots after the
    // world loads and again, lazily, after every in-world sub-state exit (build, buy, blueprint, Edit Town, CAS): those
    // are the only places tomb tables (TombRoomManager.RetrieveTombRoomInfoFromTombRoomMarkers: world start-up, build/buy
    // exit, lot import) and lot types (Edit Town) change. [verified, decompiled TombRoomManager, Lot.IsDivingLot]
    // A gate asks WcfNo(bit): true only in live mode, with the world loaded and a scan newer than the last sub-state exit,
    // when no lot has that content. Every other moment (load, build mode, a sub-state change not yet seen) answers false,
    // so the caller runs EA's own path. EventTracker.SendEvent is synchronous, so the flags are never stale in live mode.
    // Counters: [32808] scans, [32809] last scan's content bits (1 tomb or hidden rooms, 2 diving lots), [32816] errors.
    public static partial class Fixes
    {
        internal const int kWcfTombs = 1, kWcfDiving = 2;
        const int kWcfScans = 32808, kWcfBits = 32809, kWcfErrors = 32816;
        static bool sWcfReady, sWcfLive, sWcfDirty = true, sWcfHooked;
        static int sWcfContent;
        static EventListener sWcfEnter, sWcfExit;

        // Called by each gate's Apply when its switch is on at load; registers once.
        static void WcfInstall()
        {
            if (sWcfHooked) return;
            sWcfHooked = true;
            World.OnWorldLoadFinishedEventHandler += WcfLoaded;
            World.OnWorldQuitEventHandler += WcfQuit;
        }

        static void WcfLoaded(object sender, EventArgs e)
        {
            try
            {
                sWcfEnter = EventTracker.AddListener(EventTypeId.kEnterInWorldSubState, WcfOnEnter);
                sWcfExit = EventTracker.AddListener(EventTypeId.kExitInWorldSubState, WcfOnExit);
                sWcfDirty = true;
                sWcfLive = GameStates.IsLiveState;
                sWcfReady = sWcfEnter != null && sWcfExit != null;
            }
            catch (Exception) { sWcfReady = false; PatchCounters()[kWcfErrors]++; }
        }

        static void WcfQuit(object sender, EventArgs e)
        {
            sWcfReady = false; sWcfLive = false; sWcfDirty = true; sWcfEnter = null; sWcfExit = null;
        }

        static ListenerAction WcfOnEnter(Event e)
        {
            InWorldSubStateEvent ev = e as InWorldSubStateEvent;
            sWcfLive = ev != null && ev.State != null && (int)ev.State.StateId == (int)InWorldState.SubState.LiveMode;
            return ListenerAction.Keep;
        }

        static ListenerAction WcfOnExit(Event e)
        {
            sWcfLive = false;
            sWcfDirty = true; // the next live gate call scans again
            return ListenerAction.Keep;
        }

        // Pure (also used by the check): the content bits of one lot.
        internal static int WcfLotBits(bool tombTable, bool diving)
        {
            return (tombTable ? kWcfTombs : 0) | (diving ? kWcfDiving : 0);
        }

        static void WcfScan()
        {
            int bits = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null) continue;
                bits |= WcfLotBits(lot.TombRoomManager != null && lot.TombRoomManager.HasAnyTombOrHiddenRooms(), lot.IsDivingLot);
            }
            sWcfContent = bits;
            sWcfDirty = false;
            int[] c = PatchCounters();
            c[kWcfScans]++;
            c[kWcfBits] = bits;
        }

        // True only when the world certainly has none of this content right now (see above); false means "run EA's path".
        internal static bool WcfNo(int bit)
        {
            if (!sWcfReady || !sWcfLive) return false;
            if (sWcfDirty)
            {
                try { WcfScan(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWcfErrors]++; return false; }
            }
            return (sWcfContent & bit) == 0;
        }

        // For the check and the agent step: "ready live dirty bits".
        internal static string WcfState()
        {
            return "ready " + sWcfReady + ", live " + sWcfLive + ", dirty " + sWcfDirty + ", content " + sWcfContent;
        }
    }
}
