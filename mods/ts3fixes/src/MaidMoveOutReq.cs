using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Scenarios;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // maidmoveoutreq (tuning kMaidMoveOutReq, on by default; docs/2511). EA bug fix.
    //
    // [verified, decompiled] Service requests are kept per lot (Service.mLotsRequested, keyed by LotId). The maid's
    // request is recurrent (kIsRecurrent True), so it is never used up. Only MovingSituation.CleanUpLotForMoveOut (and
    // Edit Town lot type changes, character import) call Services.ClearServicesForLot. Lot.MoveOut itself calls only
    // Service.OnMoveOut (butlers). So a household that moves through RealEstateManager.MoveHomeLot ("Move to this Lot"),
    // StoryProgression MoveToLargerHouse / MoveToSmallerHouse / EmigrateHousehold / MergeHouseholds or Household.MoveOut
    // leaves its maid request on the old lot: a pool maid comes to the empty lot every day and cleans it, and a family
    // that later moves in gets a maid it never hired and pays for each visit.
    //
    // Fix: a hook on Lot.MoveOut(Household). After EA's body, when a household left and the lot is now empty (no
    // household, no virtual residents, not a property of the active household, which EA lets players hire services
    // for), EA's own Services.ClearServicesForLot runs: the step EA's MovingSituation move-out does. In Edit Town the
    // move and rotate of a lot moves the household out and back in, so there the clear waits: the lot and the household
    // are recorded, and a hook on Lot.MoveIn(Household, bool) clears the lot's requests only when another household moves
    // in. Saves that already hold a maid request on an empty lot: a world-load sweep drops the maid's request there.
    // Service NPCs and requests only; no Sim is moved and no player order is touched.
    //
    // Counters: [13250] requests cleared at move-out, [13251] cleared when another household moved in after an Edit Town
    // move-out, [13252] maid requests dropped at world load, [13253] errors, [14260] would: the switch is off at run time
    // and EA keeps a request on an emptied lot (move-out, move-in or load sweep; the detection is read-only).
    // Check: MaidMoveOutReqChecks.cs.
    public static partial class Fixes
    {
        const int kMmrqMoveOut = 13250, kMmrqMoveIn = 13251, kMmrqLoad = 13252, kMmrqErrors = 13253, kMmrqWould = 14260;

        static readonly FieldInfo sMmrqRequests = typeof(Service).GetField("mLotsRequested", kInstAll);
        static readonly Dictionary<ulong, Household> sMmrqLeft = new Dictionary<ulong, Household>();

        static void ApplyMaidMoveOutReq()
        {
            if (!ShortcutOn("maidmoveoutreq")) return;
            Patch(typeof(Lot), "MoveOut", new Type[] { typeof(Household) }, typeof(MmrqLotHook), "MoveOutHook", "MoveOutOrig");
            Patch(typeof(Lot), "MoveIn", new Type[] { typeof(Household), typeof(bool) }, typeof(MmrqLotHook), "MoveInHook", "MoveInOrig");
            World.OnWorldLoadFinishedEventHandler -= MmrqWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += MmrqWorldLoaded;
        }

        // Pure (also used by the check): is the lot left with nobody a service could be for?
        internal static bool MmrqEmpty(bool hasHousehold, int virtualResidents, bool activeProperty, bool rodentsScenario)
        {
            return !hasHousehold && virtualResidents == 0 && !activeProperty && !rodentsScenario;
        }

        // Pure: at a move-in, clear the requests a recorded earlier household left? Only for a different household.
        internal static bool MmrqClearAtMoveIn(bool recorded, bool sameHousehold, bool lotEmpty, bool onLoad)
        {
            return recorded && !sameHousehold && lotEmpty && !onLoad;
        }

        static bool MmrqLotEmpty(Lot lot)
        {
            if (lot == null || lot.IsWorldLot) return false;
            return MmrqEmpty(lot.Household != null, lot.VirtualSlotsFilled, lot.EffectiveHousehold != null, lot.MoveInScenario is Rodents);
        }

        static bool MmrqAnyRequest(Lot lot)
        {
            foreach (Service s in Services.AllServices)
                if (s != null && s.IsServiceRequested(lot)) return true;
            return false;
        }

        static void MmrqWorldLoaded(object sender, EventArgs e)
        {
            sMmrqLeft.Clear();
            Simulator.AddObject(new LoopTask(delegate { MmrqSweep(); }));
        }

        // World load: maid requests on lots nobody lives on.
        internal static int MmrqSweep()
        {
            bool on = ShortcutOn("maidmoveoutreq");
            int n = 0;
            try
            {
                Maid maid = Maid.Instance;
                IDictionary req = maid != null && sMmrqRequests != null ? sMmrqRequests.GetValue(maid) as IDictionary : null;
                if (req == null) return 0;
                List<ulong> ids = new List<ulong>();
                foreach (object k in req.Keys) ids.Add((ulong)k);
                foreach (ulong id in ids)
                {
                    Lot lot = LotManager.GetLot(id);
                    if (lot == null || !MmrqLotEmpty(lot) || !maid.IsServiceRequested(lot)) continue;
                    if (!on) { PatchCounters()[kMmrqWould]++; continue; }
                    maid.ClearServiceForLot(lot);
                    PatchCounters()[kMmrqLoad]++;
                    n++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMmrqErrors]++; }
            return n;
        }

        public class MmrqLotHook
        {
            public Household MoveOutHook(Household household)
            {
                Household left = MoveOutOrig(household);
                if (left == null) return left;
                try
                {
                    Lot lot = (Lot)(object)this;
                    if (!MmrqLotEmpty(lot)) return left;
                    bool on = ShortcutOn("maidmoveoutreq");
                    if (GameStates.IsEditTownState) { if (on) sMmrqLeft[lot.LotId] = left; return left; }
                    sMmrqLeft.Remove(lot.LotId);
                    if (!MmrqAnyRequest(lot)) return left;
                    if (!on) { PatchCounters()[kMmrqWould]++; return left; }
                    Services.ClearServicesForLot(lot);
                    PatchCounters()[kMmrqMoveOut]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMmrqErrors]++; }
                return left;
            }
            public Household MoveOutOrig(Household household) { return null; } // receives Lot.MoveOut(Household)'s original body

            public void MoveInHook(Household household, bool bOnLoad)
            {
                try
                {
                    Lot lot = (Lot)(object)this;
                    Household prev;
                    if (household != null && sMmrqLeft.TryGetValue(lot.LotId, out prev))
                    {
                        sMmrqLeft.Remove(lot.LotId);
                        if (MmrqClearAtMoveIn(true, prev == household, lot.Household == null, bOnLoad) && MmrqAnyRequest(lot))
                        {
                            if (!ShortcutOn("maidmoveoutreq")) PatchCounters()[kMmrqWould]++;
                            else
                            {
                                Services.ClearServicesForLot(lot);
                                PatchCounters()[kMmrqMoveIn]++;
                            }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMmrqErrors]++; }
                MoveInOrig(household, bOnLoad);
            }
            public void MoveInOrig(Household household, bool bOnLoad) { } // receives Lot.MoveIn(Household, bool)'s original body
        }
    }
}
