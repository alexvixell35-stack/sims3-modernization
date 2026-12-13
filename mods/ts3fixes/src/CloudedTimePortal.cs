using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §77 (kCloudedTimePortal, default off; needs [Clouded] Born): a lot whose only holder is a world-file TimePortal (Oasis
    // Landing base camp, GPE8_Future) may be born. "Clouded = away" (docs/376 §11): readers of a clouded portal get EA's not-there
    // answer; the portal's dependants are replayed at page-in from EA's own bodies [verified, decompiled 1.67]:
    // - TimePortal.PostWorldInit per portal: UpdateState(State, fromFixUp: true), then IsBroken = false when GameStates.HasTravelData.
    //   The hook keeps EA's HasTravelData value of that call; a lot paged in before PostWorldInit ran gets EA's own call.
    // - CauseEffectService.OnWorldChangeRequest (a CauseEffectEvent) calls RestartPortal on every loaded portal; the hook counts those
    //   calls; a born portal paged in after one gets RestartPortal once (its result reads only the current world state, so one call
    //   equals several [inferred, I-660-92]).
    // - the planned household target (§11.3): the travel arrival (TravelUtil.LocateHomeAndPlaceSimsAtVacationWorld) moves the household
    //   into its vacation home (Lot.MoveIn pre-hook pages it in) and then reads that lot's portal for the spawn spot
    //   (ShouldArriveByTimePortal). A page-in that has to settle for a frame would leave EA reading no portal, so after EA's move-in
    //   the hook waits for the home lot frame by frame (EA's own ChooseHomeLot sleeps in the same call), ceiling kTpArriveFrames.
    // Household rule: the home and owned lots are never born (rules 3-5); the arrival lot is the household's plan, paged in, never
    // skipped. Re-cloud rows (kFlagPaged) are not replayed here: the re-cloud classifier does not lift the portal.
    public static partial class Fixes
    {
        static int sTpInitTravel = -1;     // -1 = TimePortal.PostWorldInit not run this world, else EA's HasTravelData there (0/1)
        static int sTpWorldChanges;        // OnWorldChangeRequest calls with a CauseEffectEvent this world
        static int sTpLines;

        static bool TpOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedTimePortal; }

        static void ApplyCloudedTimePortal()
        {
            Patch(typeof(TimePortal), "PostWorldInit", typeof(CbTpHooks), "InitHook", "InitOrig");
            Patch(typeof(CauseEffectService), "OnWorldChangeRequest", typeof(CbTpWorldHook), "ChangeHook", "ChangeOrig");
            Patch(typeof(TravelUtil), "ProcessDeedsAndMoveInHousehold", typeof(CbTpHooks), "ArriveHook", "ArriveOrig");
        }

        static void TpWorldQuit() { sTpInitTravel = -1; sTpWorldChanges = 0; sTpLines = 0; }

        // page-in of a born row (CbWorldStartReplay): EA's world-start body per portal, then the restart EA gave loaded portals
        static void CbTimePortalReplay(Lot lot, uint flags)
        {
            if (!CloudedTimePortalCore.Replay(CloudedCore.TimePortalLift, (flags & CloudedCore.kFlagPaged) != 0)) return;
            TimePortal[] ps = lot.GetObjects<TimePortal>();
            if (ps.Length == 0) return;
            bool init = CloudedCore.TimePortalInitDue(sTpInitTravel), restart = CloudedTimePortalCore.Restart(sTpWorldChanges);
            MethodInfo up = null;
            foreach (MethodInfo m in typeof(TimePortal).GetMethods(kCbAny))
                if (m.Name == "UpdateState" && m.GetParameters().Length == 2) up = m;
            PropertyInfo st = typeof(TimePortal).GetProperty("State", kCbAny);
            if (init && (up == null || st == null)) { CbDiag("cloudedborn: time portal replay missing UpdateState/State"); return; }
            int n = 0;
            foreach (TimePortal p in ps)
            {
                if (p == null || p.HasBeenDestroyed) continue;
                if (init)
                {
                    up.Invoke(p, new object[] { st.GetValue(p, null), true });
                    if (CloudedTimePortalCore.Unbreak(sTpInitTravel)) p.IsBroken = false;
                }
                if (restart) p.RestartPortal();
                n++;
            }
            if (sTpLines++ < 20) DiagLine("cloudedborn: time portal replay lot=0x" + lot.LotId.ToString("X16") + " portals=" + n + " init=" + init + " travel=" + sTpInitTravel + " restart=" + restart + " changes=" + sTpWorldChanges);
        }

        public class CbTpHooks
        {
            public static void InitHook()
            {
                int travel = -1;
                try { travel = GameStates.HasTravelData ? 1 : 0; } catch (Exception) { }
                InitOrig();
                sTpInitTravel = travel;
            }
            public static void InitOrig() { } // receives TimePortal.PostWorldInit's original body

            public static void ArriveHook(Household household)
            {
                ArriveOrig(household);
                try
                {
                    Lot home = household == null ? null : household.LotHome;
                    if (!CloudedTimePortalCore.ArriveWait(TpOn(), home != null, home != null ? CbCount() : 0, home != null ? CbIndex(home.LotId) : -1)) return;
                    int f = 0;
                    while (CloudedTimePortalCore.ArriveMore(CbIndex(home.LotId) >= 0, f, sCbFails.ContainsKey(home.LotId))) { Simulator.Sleep(0u); f++; CbFirst(home, "travel arrival"); }
                    bool inLot = CbIndex(home.LotId) < 0;
                    DiagLine("cloudedborn: travel arrival lot=0x" + home.LotId.ToString("X16") + " frames=" + f + (inLot ? " paged" : " still out (EA spawns without the lot's portal)"));
                }
                catch (Exception x) { ShortcutLog("cloudedborn: travel arrival threw " + x.GetType().Name); }
            }
            public static void ArriveOrig(Household household) { } // receives TravelUtil.ProcessDeedsAndMoveInHousehold's original body
        }

        public class CbTpWorldHook
        {
            public ListenerAction ChangeHook(Event e)
            {
                if (e is CauseEffectEvent) sTpWorldChanges++;
                return ChangeOrig(e);
            }
            public ListenerAction ChangeOrig(Event e) { return ListenerAction.Keep; } // receives CauseEffectService.OnWorldChangeRequest
        }
    }
}
