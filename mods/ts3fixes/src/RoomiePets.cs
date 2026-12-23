using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three small bugs (docs/12288). All ON by default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    // Nothing here is remembered in a static: every answer comes from EA's own saved fields, so a load or a trip in between changes nothing.
    //
    //   petadoptcaller     [116253-116255] a pet ordered by phone or computer goes to the Sim who ordered it
    //   roommatemarkgone   [116256-116258] a roommate who left the list in any way loses the roommate mark; stuck marks heal at load
    //   woohooresetend     [116259-116261] WooHoo in a tent, igloo or actor's trailer that a reset broke off stops making passers-by react
    public static partial class Fixes
    {
        const int kRmpPet = 116253, kRmpMark = 116256, kRmpWoo = 116259;
        const BindingFlags kRmpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sRmpCaller = typeof(SocialWorkerPetAdoptionSituation).GetField("mAdoptingOwner", kRmpAll);
        static readonly FieldInfo sRmpManager = typeof(Household).GetField("sRoommateManager", kRmpAll);
        static readonly FieldInfo sRmpAlarm = typeof(WooHoo).GetField("mJealousyAlarm", kRmpAll);
        static readonly FieldInfo sRmpTent = typeof(Tent).GetField("mWooHooBroadcaster", kRmpAll);
        static readonly FieldInfo sRmpIgloo = typeof(Igloo).GetField("mWooHooBroadcaster", kRmpAll);
        static readonly Type sRmpTrailerWoo = typeof(ActorTrailer).GetNestedType("WooHoo", kRmpAll);
        static readonly FieldInfo sRmpTrailer = sRmpTrailerWoo == null ? null : sRmpTrailerWoo.GetField("mWooHooReactionBroadcast", kRmpAll);

        static bool RmpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static bool RmpHave(string sw, object member, string name)
        {
            if (member == null) AppliedLog().Add(sw + ": not found: " + name);
            return member != null;
        }

        static void ApplyRoomiePets()
        {
            if (ShortcutOn("petadoptcaller") && RmpHave("petadoptcaller", sRmpCaller, "SocialWorkerPetAdoptionSituation.mAdoptingOwner"))
                Patch(typeof(SocialWorkerSituation), "IsAdultSimOnLot", new Type[] { typeof(GameObject) }, typeof(RmpDoorHook), "OnLotHook", "OnLotOrig");
            if (ShortcutOn("roommatemarkgone") && RmpHave("roommatemarkgone", sRmpManager, "Household.sRoommateManager"))
                Patch(typeof(RoommateManager), "RemoveRoommateInternal", new Type[] { typeof(SimDescription) }, typeof(RmpMarkHook), "RemoveHook", "RemoveOrig");
            if (ShortcutOn("woohooresetend"))
            {
                if (RmpHave("woohooresetend", sRmpAlarm, "WooHoo.mJealousyAlarm") && RmpHave("woohooresetend", sRmpTent, "Tent.mWooHooBroadcaster") && RmpHave("woohooresetend", sRmpIgloo, "Igloo.mWooHooBroadcaster"))
                    Patch(typeof(WooHoo), "Cleanup", Type.EmptyTypes, typeof(RmpBedHook), "CleanupHook", "CleanupOrig");
                if (RmpHave("woohooresetend", sRmpTrailer, "ActorTrailer+WooHoo.mWooHooReactionBroadcast"))
                    Patch(sRmpTrailerWoo, "Cleanup", Type.EmptyTypes, typeof(RmpTrailerHook), "CleanupHook", "CleanupOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this Sim left out of the draw at the door? Only when the caller himself passes EA's test and this is somebody else.
        internal static bool RmpNotTheCaller(bool eaYes, bool callerThere, bool isCaller) { return eaYes && callerThere && !isCaller; }

        // Is this mark left over? It is set, and EA's list knows neither of the two.
        internal static bool RmpStuckMark(bool marked, bool aListed, bool bListed) { return marked && !aListed && !bListed; }

        // Is this broadcaster left over? The act of this order had begun, and EA's own end did not take the broadcaster away.
        internal static bool RmpActLeft(bool begun, bool broadcasting) { return begun && broadcasting; }

        // ---- petadoptcaller ----------------------------------------------------------------------------------------------------
        // AdoptPet.PostPetTeleportToLot draws one of the Sims this test lets through and gives him the parent mark, the greeting and the
        // notice. It is the only user of the test in this situation. The situation keeps the caller, and EA saves it with the situation.
        // With the caller away, dead, moved out or too young EA's test says no for him, and EA's draw stays as it is.

        public class RmpDoorHook
        {
            public bool OnLotHook(GameObject gameObject)
            {
                bool ea = OnLotOrig(gameObject);
                try
                {
                    SocialWorkerPetAdoptionSituation s = ea ? (object)this as SocialWorkerPetAdoptionSituation : null;
                    Sim caller = s == null ? null : sRmpCaller.GetValue(s) as Sim;
                    if (caller == null || caller == gameObject || caller.HasBeenDestroyed) return ea;
                    if (!RmpNotTheCaller(ea, OnLotOrig(caller), false) || !RmpTry("petadoptcaller", kRmpPet)) return ea;
                    PatchCounters()[kRmpPet + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRmpPet + 2]++; }
                return ea;
            }
            public bool OnLotOrig(GameObject gameObject) { return false; }
        }

        // ---- roommatemarkgone --------------------------------------------------------------------------------------------------
        // EA clears the mark by walking the household the roommate is in. A roommate who died or moved out is in none at that moment, so
        // nothing is cleared. Whoever is off EA's list is nobody's roommate: all his marks go.

        static int RmpClearMarks(SimDescription who)
        {
            Dictionary<SimDescription, Relationship> all;
            int n = 0;
            if (who == null || Relationship.sAllRelationships == null || !Relationship.sAllRelationships.TryGetValue(who, out all) || all == null) return 0;
            bool act = ShortcutOn("roommatemarkgone");
            foreach (Relationship r in all.Values)
                if (r != null && r.Roommates) { n++; if (act) r.Roommates = false; }
            if (n > 0) PatchCounters()[act ? kRmpMark + 1 : kRmpMark] += n;
            return n;
        }

        public class RmpMarkHook
        {
            public bool RemoveHook(SimDescription roommate)
            {
                bool gone = RemoveOrig(roommate);
                try { if (gone && !((RoommateManager)(object)this).IsNPCRoommate(roommate)) RmpClearMarks(roommate); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRmpMark + 2]++; }
                return gone;
            }
            public bool RemoveOrig(SimDescription roommate) { return false; }
        }

        // After a load, at home only: marks between two Sims of whom EA's list knows neither. The list is saved with the world, is EA's only
        // word on who is a roommate, and is read as it was loaded; without one nothing is touched.
        public static void RoommateMarkWorldLoad() { RmpHealMarks(); }

        static int RmpHealMarks()
        {
            try
            {
                if (!ShortcutOn("roommatemarkgone") || sRmpManager == null || !GameUtils.IsInstalled(ProductVersion.EP9) || GameUtils.IsAnyTravelBasedWorld()) return 0;
                RoommateManager m = sRmpManager.GetValue(null) as RoommateManager;
                if (m == null || Relationship.sAllRelationships == null) return 0;
                int n = 0;
                foreach (KeyValuePair<SimDescription, Dictionary<SimDescription, Relationship>> of in Relationship.sAllRelationships)
                {
                    if (of.Value == null) continue;
                    foreach (Relationship r in of.Value.Values)
                    {
                        if (r == null || !r.Roommates || r.SimDescriptionA == null || r.SimDescriptionB == null) continue;
                        if (!RmpStuckMark(true, m.IsNPCRoommate(r.SimDescriptionA), m.IsNPCRoommate(r.SimDescriptionB))) continue;
                        r.Roommates = false;
                        n++;
                    }
                }
                if (n > 0) { PatchCounters()[kRmpMark + 1] += n; DiagLine("roommatemarkgone: " + n + " leftover roommate marks cleared after the load"); }
                return n;
            }
            catch (Exception) { PatchCounters()[kRmpMark + 2]++; }
            return 0;
        }

        // ---- woohooresetend ----------------------------------------------------------------------------------------------------
        // Tent and igloo start their broadcaster in PreWooHooBehavior and end it in PostWooHooBehavior, which only the undisturbed act
        // reaches. The alarm is set in the line before the start and by nobody else, so it says that the act of this order had begun; an order
        // that only waited changes nothing. A reset cleans up the orders before it takes the Sim's posture away, so the bed is still known.

        static BedMultiPart RmpBed(Sim s) { return s == null || s.Posture == null ? null : s.Posture.Container as BedMultiPart; }

        static void RmpEnd(FieldInfo field, object owner)
        {
            ReactionBroadcaster b = field.GetValue(owner) as ReactionBroadcaster;
            if (!RmpActLeft(true, b != null) || !RmpTry("woohooresetend", kRmpWoo)) return;
            field.SetValue(owner, null);
            b.Dispose();
            PatchCounters()[kRmpWoo + 1]++;
        }

        public class RmpBedHook
        {
            public void CleanupHook()
            {
                BedMultiPart bed = null;
                try
                {
                    WooHoo me = (object)this as WooHoo;
                    if (me != null && (AlarmHandle)sRmpAlarm.GetValue(me) != AlarmHandle.kInvalidHandle) bed = RmpBed(me.Actor) ?? RmpBed(me.Target);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRmpWoo + 2]++; }
                CleanupOrig();
                try
                {
                    if (bed is Tent) RmpEnd(sRmpTent, bed);
                    else if (bed is Igloo) RmpEnd(sRmpIgloo, bed);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRmpWoo + 2]++; }
            }
            public void CleanupOrig() { }
        }

        // The trailer's order keeps the broadcaster itself and starts it only when the act begins.
        public class RmpTrailerHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                try { RmpEnd(sRmpTrailer, this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRmpWoo + 2]++; }
            }
            public void CleanupOrig() { }
        }
    }
}
