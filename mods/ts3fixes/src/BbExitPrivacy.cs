using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // bbexitprivacy (tuning kBbExitPrivacy, ON by default, restores EA intent; docs/4903).
    //
    // [verified, decompiled Door / Lot / PrivacySituation / LotManager] Door privacy (route cost kPrivacyPortalCost on every
    // door of a room where a PrivacySituation runs: shower, toilet, bath) is recomputed only by Lot.UpdateDoorPrivacy, which
    // runs from the lot's Simulate when mbNeedPrivacyUpdate is set. The flag is set when a privacy handler is added or
    // removed, at lot load, and by Door.RecalculatePortalCost, which a new door calls from OnCreation / ImportContent but only
    // when build/buy is NOT on. Door.OnBuildBuyExit re-applies the stored mCost, and PrivacySituation.OnExitBuildBuyMode
    // re-registers its room callback but requests no update. So while a Sim holds privacy, a door added to that room in
    // build/buy keeps the normal cost, and a door that had privacy and was moved (or whose room id changed with the walls)
    // keeps kPrivacyPortalCost until that privacy situation ends.
    // Fix: at the end of ExitBuildBuyMode (EA's LotManager.ExitingBuildBuyMode event) the active lot's doors are compared with
    // the privacy rooms EA itself would use (targets of the lot's portal-path-plan handler that are PrivacySituations); when a
    // door's cost does not match, EA's own Lot.RequestPrivacyUpdate() is called, so the lot's next Simulate runs EA's
    // UpdateDoorPrivacy. Doors with velvet ropes or in an inventory are skipped (SetPortalCost ignores them). No swap.
    //
    // Counters: [43030] would (switch off at runtime: an exit left a door with the wrong privacy cost), [43031] fixed (update
    // requested), [43032] errors, [43033] doors found wrong.
    // Check: BbExitPrivacyChecks.cs.
    public static partial class Fixes
    {
        const int kBxpWould = 43030, kBxpFixed = 43031, kBxpErrors = 43032, kBxpDoors = 43033;

        static readonly FieldInfo sBxpHandler = typeof(Lot).GetField("mOnPortalPathPlanHandler", kInstAll);
        static readonly FieldInfo sBxpPrivacyCost = typeof(Door).GetField("kPrivacyPortalCost", kStaticAll);
        static bool sBxpListening;

        static void ApplyBbExitPrivacy()
        {
            if (!ShortcutOn("bbexitprivacy")) return;
            if (sBxpHandler == null || sBxpPrivacyCost == null) { AppliedLog().Add("bbexitprivacy: Lot.mOnPortalPathPlanHandler / Door.kPrivacyPortalCost not found, not installed"); return; }
            try
            {
                World.OnWorldLoadFinishedEventHandler -= BxpWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += BxpWorldLoaded;
                BxpListen();
                sBxpListening = true;
            }
            catch (Exception e) { AppliedLog().Add("bbexitprivacy: events threw " + e.GetType().Name); }
        }

        // LotManager's static events: re-added on every world load (removed first, so never twice)
        static void BxpListen()
        {
            LotManager.ExitingBuildBuyMode -= BxpExit;
            LotManager.ExitingBuildBuyMode += BxpExit;
        }

        static void BxpWorldLoaded(object sender, EventArgs e)
        {
            try { BxpListen(); } catch (Exception) { PatchCounters()[kBxpErrors]++; }
        }

        // Pure (also used by the check): a door is wrong when its cost says privacy and its room has none, or the reverse.
        internal static bool BxpWrong(bool privacyRoom, bool privacyCost) { return privacyRoom != privacyCost; }

        // The rooms EA's UpdateDoorPrivacy gives privacy to (null: the lot has no handler, so every door should be normal).
        internal static List<int> BxpRooms(Lot lot)
        {
            Delegate d = sBxpHandler == null ? null : sBxpHandler.GetValue(lot) as Delegate;
            if (d == null) return null;
            List<int> rooms = new List<int>();
            foreach (Delegate x in d.GetInvocationList())
            {
                PrivacySituation p = x.Target as PrivacySituation;
                if (p != null && p.SyncTarget != null) rooms.Add(p.SyncTarget.RoomId);
            }
            return rooms;
        }

        internal static int BxpWrongDoors(Lot lot)
        {
            if (lot == null || sBxpPrivacyCost == null) return 0;
            float privacy = (float)sBxpPrivacyCost.GetValue(null);
            List<int> rooms = BxpRooms(lot);
            int wrong = 0;
            foreach (Door door in lot.GetObjects<Door>())
            {
                if (door == null || door.HasBeenDestroyed || door.InInventory || door.HasVelvetRopes) continue;
                bool room = rooms != null && rooms.IndexOf(door.RoomId) >= 0;
                if (BxpWrong(room, door.PortalCost == privacy)) wrong++;
            }
            return wrong;
        }

        static void BxpExit()
        {
            int[] c = PatchCounters();
            try
            {
                Lot lot = LotManager.ActiveLot;
                int wrong = BxpWrongDoors(lot);
                if (wrong == 0) return;
                c[kBxpDoors] += wrong;
                if (!ShortcutOn("bbexitprivacy")) { c[kBxpWould]++; return; }
                lot.RequestPrivacyUpdate();
                c[kBxpFixed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBxpErrors]++; }
        }
    }
}
