using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // resortmgrnull (tuning kResortMgrNull, ON by default: crash guard; docs/2804).
    //
    // [verified, decompiled] Lot.ResortManager is made lazily: the static resort alarms (ResortManager.ThoughtBubbleCheck,
    // ResortDegradationCheck, HourlyCheck, SendNPCsToFeed, DailyUpdate), buying the lot, ChangeLotTypeHelper and a VIP door's
    // LoadWorldBuilderData each do "if (lot.ResortManager == null) lot.ResortManager = new ResortManager(lot)". A lot placed
    // from the library as a resort (EditTownModel.EndPlaceLotContents sets CommercialLotSubType only) is a resort with no
    // manager until the next of those alarms. Four EA sites read the manager of such a lot without a null test:
    //   1. CommonDoor.IsAllowedThrough, VIP lock case: null-tested inside the owner branch, then resortManager.Closed.
    //   2. InteractionDefinitionUtilities.ResortTests: resortManager.Closed (every interaction test on the lot).
    //   3. Sim.RouteToVIPRoom.Definition.AddInteractions: allLot.ResortManager.GetAssignedVIPGroupId over every resort lot.
    //   4. Sim.Kill(DeathType, GameObject, bool): allLot.ResortManager.CheckOutSim over every resort lot, after the KillSim
    //      interaction is already queued.
    // Fix: each hook calls EA's body; only when it throws a NullReferenceException while the null-manager state holds is
    // EA's own "no manager" answer given: 1. DoorRestriction (what EA returns for a manager that is not Closed, as a new
    // manager is: the lock stays), 2. true (EA's not-Closed answer), 3. the menu built with the manager-less lots skipped
    // (no VIP group, as GetAssignedVIPGroupId returns 0 on a new manager), 4. the check-out finished on the lots that have a
    // manager (CheckOutSim is a no-op where the Sim is not checked in) and true (the KillSim is queued). Any other exception
    // goes on as before. All Sims (a crash guard; nothing is skipped that EA would have done).
    //
    // Counters: [30140] would (the EA throw seen, switch off: rethrown), [30141] fixed, [30142] errors, [30143] door,
    // [30144] tests, [30145] VIP menu, [30146] kill (fixed or would, per site). Check: ResortMgrNullChecks.cs.
    public static partial class Fixes
    {
        const int kRmnWould = 30140, kRmnFixed = 30141, kRmnErrors = 30142, kRmnSite = 30143;  // site slots 30143..30146
        static ConstructorInfo sRmnVipDefCtor;
        static IntPtr sRmnDoorRule;  // CommonDoor.IsAllowedThrough with our guard on EA's own body (zero: not swapped, or a mod's body below it)
        static string sRmnMissing = "";

        static void ApplyResortMgrNull()
        {
            if (!ShortcutOn("resortmgrnull")) return;
            MethodInfo door = typeof(CommonDoor).GetMethod("IsAllowedThrough", new Type[] { typeof(int), typeof(int), typeof(Sim) });
            bool eaDoor = door != null && door.DeclaringType == typeof(CommonDoor);  // false: a mod replaced it before us
            Patch(typeof(CommonDoor), "IsAllowedThrough", new Type[] { typeof(int), typeof(int), typeof(Sim) }, typeof(RmnDoorHook), "AllowedHook", "AllowedOrig");
            if (eaDoor && OwnSwap(door)) sRmnDoorRule = door.MethodHandle.Value;
            Patch(typeof(InteractionDefinitionUtilities), "ResortTests", null, typeof(RmnTestsHook), "TestsHook", "TestsOrig");
            Patch(typeof(Sim), "Kill", new Type[] { typeof(SimDescription.DeathType), typeof(GameObject), typeof(bool) }, typeof(RmnKillHook), "KillHook", "KillOrig");
            Type def = typeof(Sim.RouteToVIPRoom).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
            sRmnVipDefCtor = def != null ? def.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(Lot) }, null) : null;
            if (sRmnVipDefCtor == null) { sRmnMissing = "Sim.RouteToVIPRoom+Definition(Lot)"; AppliedLog().Add("resortmgrnull: not found: " + sRmnMissing); return; }
            Patch(def, "AddInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(Sim), typeof(List<InteractionObjectPair>) }, typeof(RmnVipHook), "AddHook", "AddOrig");
        }

        // Is m EA's CommonDoor.IsAllowedThrough under our door guard? A swapped method reads as declared by the hook's class, so the
        // door table and the door memo (DoorMirror.cs, DoorShare.cs) took every ordinary door for a mod's. OwnSwap: a mod that
        // replaced the method after us still counts as a mod. The guard changes no answer they keep: it only says "locked", at a
        // VIP door of a resort lot; the memo keeps "unlocked" answers off resort lots, DoorShare and the door table's rule only
        // the lock type Anybody.
        static bool RmnEaDoorRule(MethodInfo m)
        {
            return m != null && sRmnDoorRule != IntPtr.Zero && m.MethodHandle.Value == sRmnDoorRule && OwnSwap(m);
        }

        // Pure (also used by the check): does the guard answer in place of EA's throw? Only for the null-manager state, and
        // only with the switch on; off, EA's throw goes on (counted as would).
        internal static bool RmnAnswer(bool nullManagerState, bool on)
        {
            return nullManagerState && on;
        }

        // a resort-type lot whose manager the static alarms have not made yet
        internal static bool RmnNullResort(Lot lot)
        {
            return lot != null && lot.CommercialLotSubType == CommercialLotSubType.kEP10_Resort && lot.ResortManager == null;
        }

        static bool RmnAnyNullResort()
        {
            foreach (Lot l in LotManager.AllLots) if (RmnNullResort(l)) return true;
            return false;
        }

        // true: answer (fixed counted); false: rethrow (would counted when the state holds)
        static bool RmnTake(bool state, int site)
        {
            if (!state) return false;
            int[] c = PatchCounters();
            c[kRmnSite + site]++;
            if (RmnAnswer(true, ShortcutOn("resortmgrnull"))) { c[kRmnFixed]++; return true; }
            c[kRmnWould]++;
            return false;
        }

        static int RmnKillsQueued(Sim s)
        {
            int n = 0;
            if (s == null || s.InteractionQueue == null) return 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is Urnstone.KillSim) n++;
            return n;
        }

        // A method of its own: a try inside the hook's catch would make its `throw;` raise ExecutionEngineException (docs/5600).
        static bool RmnVipDoor(CommonDoor d, Sim actor)
        {
            try { return actor != null && actor.SimDescription != null && d.LockType == CommonDoor.tLock.VIPRoom && RmnNullResort(d.LotCurrent); }
            catch (Exception) { PatchCounters()[kRmnErrors]++; return false; }
        }

        public class RmnDoorHook
        {
            public PortalRestriction AllowedHook(int srcRoomId, int destRoomId, Sim actor)
            {
                try { return AllowedOrig(srcRoomId, destRoomId, actor); }
                catch (NullReferenceException)
                {
                    if (!RmnTake(RmnVipDoor((CommonDoor)(object)this, actor), 0)) throw;
                    return PortalRestriction.DoorRestriction;
                }
            }
            public PortalRestriction AllowedOrig(int srcRoomId, int destRoomId, Sim actor) { return PortalRestriction.None; } // receives CommonDoor.IsAllowedThrough's original body
        }

        public class RmnTestsHook
        {
            public static bool TestsHook(InteractionDefinition interactionDefinition, Sim actor, Lot ownerLot, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                try { return TestsOrig(interactionDefinition, actor, ownerLot, ref greyedOutTooltipCallback); }
                catch (NullReferenceException)
                {
                    bool state = actor != null && RmnNullResort(ownerLot);
                    if (!RmnTake(state, 1)) throw;
                    return true;
                }
            }
            public static bool TestsOrig(InteractionDefinition interactionDefinition, Sim actor, Lot ownerLot, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; } // receives InteractionDefinitionUtilities.ResortTests's original body
        }

        public class RmnVipHook
        {
            public void AddHook(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results)
            {
                int before = results != null ? results.Count : 0;
                try { AddOrig(iop, actor, target, results); }
                catch (NullReferenceException)
                {
                    bool state = results != null && actor != null && actor == target && RmnAnyNullResort();
                    if (!RmnTake(state, 2)) throw;
                    // EA's loop again from the start, the lots without a manager skipped (no VIP group there)
                    if (results.Count > before) results.RemoveRange(before, results.Count - before);
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (l == null || l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort) continue;
                        ResortManager m = l.ResortManager;
                        if (m == null || m.GetAssignedVIPGroupId(actor) == 0) continue;
                        results.Add(new InteractionObjectPair((InteractionDefinition)sRmnVipDefCtor.Invoke(new object[] { l }), actor));
                    }
                }
            }
            public void AddOrig(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results) { } // receives Sim.RouteToVIPRoom.Definition.AddInteractions's original body
        }

        public class RmnKillHook
        {
            public bool KillHook(SimDescription.DeathType deathType, GameObject target, bool playDeathAnim)
            {
                Sim me = (Sim)(object)this;
                int before = RmnKillsQueued(me);
                try { return KillOrig(deathType, target, playDeathAnim); }
                catch (NullReferenceException)
                {
                    // the throw came after EA queued the KillSim (a new one is in the queue) while a resort lot has no manager
                    bool state = GameUtils.IsInstalled(ProductVersion.EP10) && RmnKillsQueued(me) > before && RmnAnyNullResort();
                    if (!RmnTake(state, 3)) throw;
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (l == null || l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort) continue;
                        ResortManager m = l.ResortManager;
                        if (m != null) m.CheckOutSim(me);
                    }
                    return true;
                }
            }
            public bool KillOrig(SimDescription.DeathType deathType, GameObject target, bool playDeathAnim) { return false; } // receives Sim.Kill(DeathType, GameObject, bool)'s original body
        }
    }
}
