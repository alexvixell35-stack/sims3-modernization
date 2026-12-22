using System;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // helmportkeep (docs/2650, tuning kHelmPortKeep, ON by default: restores EA's intent, a state repair).
    //
    // [verified, decompiled Helm / Houseboat / Lot] Helm.AbandonPort.Run and Helm.MoveToPort.Run call Houseboat.LeavePort(Actor)
    // when the boat is Docked and ignore its result: AbandonPort then always calls UnsetPortGangway, MoveToPort always calls
    // SetPortGangway(new gangway) and pushes Helm.ReturnToPort. LeavePort returns false with the boat still Docked when a Sim stays
    // on the gangway's docking footprint after EA's push, when the driver gets an exit reason in WaitForSafeToRoute (up to 15
    // sim-minutes after any gangway crossing) or when the leave route does not plan. The boat then lies in its old dock, Docked,
    // with no port (AbandonPort) or another port (MoveToPort): the old gangway no longer names it, so Lot.IsUnoccupiedPortLot
    // offers that dock to other houseboats, and the pushed ReturnToPort fails its Test (Docked).
    // Fix: after EA's Run, when the boat was Docked before, is still Docked and its port changed, put the old port back with
    // EA's SetPortGangway (only if no other houseboat took the old gangway) and RefreshReturnToPortButton, and end the
    // interaction as failed. When LeavePort worked (the boat is no longer Docked) nothing is touched: a player's order does
    // what the player asked. A state repair, not a fake: it applies to all Sims, household included (docs/1024).
    // The hooks go in only when the switch is on at load; flipped off at runtime they keep EA's result and count "would".
    // Counters: [108012] port kept (Abandon Port), [108013] port kept (Move To Port), [108014] would (switch off), [108015] errors,
    // [108016] old gangway taken by another houseboat (EA's result kept). Check: HelmPortKeepChecks.cs.
    public static partial class Fixes
    {
        const int kHpkAbandon = 108012, kHpkMove = 108013, kHpkWould = 108014, kHpkErrors = 108015, kHpkTaken = 108016;

        static void ApplyHelmPortKeep()
        {
            if (!ShortcutOn("helmportkeep")) return;
            Patch(typeof(Helm.AbandonPort), "Run", Type.EmptyTypes, typeof(HpkAbandonHook), "RunHook", "RunOrig");
            Patch(typeof(Helm.MoveToPort), "Run", Type.EmptyTypes, typeof(HpkMoveHook), "RunHook", "RunOrig");
        }

        // Pure (also used by the check). 0 = EA's result stands, 1 = would (switch off), 2 = put the old port back,
        // 3 = old gangway taken (EA's result stands).
        internal static int HpkDecide(bool wasDocked, bool hadPort, bool stillDocked, bool portChanged, bool on, bool oldFree)
        {
            if (!wasDocked || !hadPort || !stillDocked || !portChanged) return 0;
            if (!on) return 1;
            return oldFree ? 2 : 3;
        }

        static Houseboat HpkBoat(Helm helm)
        {
            return helm != null && helm.LotCurrent != null ? helm.LotCurrent.GetHouseboat() : null;
        }

        static bool HpkAfter(Houseboat hb, bool wasDocked, Gangway before, bool result, int keptSlot)
        {
            int[] c = PatchCounters();
            try
            {
                if (hb == null || hb.HasBeenDestroyed || before == null) return result;
                Gangway now = hb.GetPortGangway();
                Houseboat holder = before.HasBeenDestroyed ? null : before.GetHouseboat();
                bool oldFree = !before.HasBeenDestroyed && (holder == null || holder == hb);
                switch (HpkDecide(wasDocked, true, hb.CurrentStatus == Houseboat.Status.Docked, now != before, ShortcutOn("helmportkeep"), oldFree))
                {
                    case 1: c[kHpkWould]++; return result;
                    case 2:
                        hb.SetPortGangway(before);
                        hb.RefreshReturnToPortButton();
                        c[keptSlot]++;
                        return false;
                    case 3: c[kHpkTaken]++; return result;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHpkErrors]++; }
            return result;
        }

        // Read before EA's Run (no yield between this and EA's LeavePort call).
        static Houseboat HpkBefore(Helm helm, out bool docked, out Gangway port)
        {
            docked = false; port = null;
            try
            {
                Houseboat hb = HpkBoat(helm);
                if (hb == null) return null;
                docked = hb.CurrentStatus == Houseboat.Status.Docked;
                port = hb.GetPortGangway();
                return hb;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHpkErrors]++; return null; }
        }

        public class HpkAbandonHook
        {
            public bool RunHook()
            {
                Helm.AbandonPort self = (Helm.AbandonPort)(object)this;
                bool docked; Gangway port;
                Houseboat hb = HpkBefore(self.Target, out docked, out port);
                return HpkAfter(hb, docked, port, RunOrig(), kHpkAbandon);
            }
            public bool RunOrig() { return false; } // the original
        }

        public class HpkMoveHook
        {
            public bool RunHook()
            {
                Helm.MoveToPort self = (Helm.MoveToPort)(object)this;
                bool docked; Gangway port;
                Houseboat hb = HpkBefore(self.Target, out docked, out port);
                return HpkAfter(hb, docked, port, RunOrig(), kHpkMove);
            }
            public bool RunOrig() { return false; } // the original
        }
    }
}
