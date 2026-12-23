using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Prom limousine and school recital (docs/12269). No tuning value changes. Counters are would / fixed / errors.
    // [verified, decompiled]
    //
    //   promlimoaddress  [115703-115705] ON   the prom limousine comes to where the played family lives on the day
    //   recitalalone     [115706-115708] ON   a child or teen with nobody else of the household in the world can attend his recital
    //   recitalfamily    [115709-115711] OFF  babies and toddlers are not called to the recital
    public static partial class Fixes
    {
        const int kPsyLimo = 115703, kPsyAlone = 115706, kPsyFamily = 115709;
        const BindingFlags kPsyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sPsyStart = typeof(CarpoolManager.CarpoolData).GetField("mStartLotId", kPsyAll);
        static readonly Type sPsyRecital = typeof(SchoolRabbitHole).GetNestedType("AttendRecital", kPsyAll);

        static void ApplyPromRecital()
        {
            if (ShortcutOn("promlimoaddress"))
            {
                if (sPsyStart != null) Patch(typeof(CarpoolManager.CarpoolData), "DoPickup", Type.EmptyTypes, typeof(PsyLimoHook), "PickupHook", "PickupOrig");
                else AppliedLog().Add("promlimoaddress: not found: CarpoolData.mStartLotId");
            }
            if (ShortcutOn("recitalalone") || ShortcutOn("recitalfamily"))
            {
                if (sPsyRecital != null) Patch(sPsyRecital, "AddFollowers", new Type[] { typeof(List<ulong>) }, typeof(PsyRecitalHook), "FollowHook", "FollowOrig");
                else AppliedLog().Add("recitalalone, recitalfamily: not found: SchoolRabbitHole.AttendRecital");
            }
        }

        // Pure (also used by the check): is the start of the ride another lot than the home of the played family?
        internal static bool PsyMoved(bool prom, ulong start, ulong home) { return prom && home != 0 && start != home; }

        // The prom's order is the one that asks PromSituation for its riders.
        static bool PsyProm(CarpoolManager.CarpoolData ride)
        {
            RiderListDelegate riders = ride.RiderDelegate;
            return riders != null && riders.Method.DeclaringType == typeof(PromSituation);
        }

        public class PsyLimoHook
        {
            public void PickupHook()
            {
                try
                {
                    CarpoolManager.CarpoolData ride = (CarpoolManager.CarpoolData)(object)this;
                    Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
                    if (PsyMoved(PsyProm(ride), ride.StartLotId, home == null ? 0 : home.LotId))
                    {
                        int[] c = PatchCounters();
                        if (!ShortcutOn("promlimoaddress")) c[kPsyLimo]++;
                        else
                        {
                            sPsyStart.SetValue(ride, home.LotId);  // EA reads it again for the way, the riders and the parking
                            c[ride.StartLotId == home.LotId ? kPsyLimo + 1 : kPsyLimo + 2]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPsyLimo + 2]++; }
                PickupOrig();
            }
            public void PickupOrig() { }
        }

        public class PsyRecitalHook
        {
            public void FollowHook(List<ulong> followers)
            {
                FollowOrig(followers);
                try
                {
                    int[] c = PatchCounters();
                    Sim star = ((Interaction<Sim, RabbitHole>)(object)this).Actor;
                    int small = 0;
                    foreach (Sim s in star.Household.Sims)
                    {
                        if (s == star || !s.SimDescription.ToddlerOrBelow || !followers.Contains(s.SimDescription.SimDescriptionId)) continue;
                        small++;
                        if (ShortcutOn("recitalfamily")) followers.Remove(s.SimDescription.SimDescriptionId);
                    }
                    if (small > 0) c[ShortcutOn("recitalfamily") ? kPsyFamily + 1 : kPsyFamily]++;
                    if (followers.Count > 0) return;
                    // EA's Run gives up on an empty list, and takes the star himself off it before he sets out: with only his own
                    // name on it he goes alone.
                    if (ShortcutOn("recitalalone"))
                    {
                        followers.Add(star.SimDescription.SimDescriptionId);
                        c[kPsyAlone + 1]++;
                    }
                    else if (small > 0) followers.Add(star.SimDescription.SimDescriptionId);  // the list is empty only because of recitalfamily
                    else c[kPsyAlone]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPsyAlone + 2]++; }
            }
            public void FollowOrig(List<ulong> followers) { }
        }

        // Harness checks (docs/12269). Read-only. run: the pure rows; result: the counters (also to ts3native.log).
        public static object PromlimoaddressCheck(string what) { return PsyCheck("promlimoaddress", what, kPsyLimo); }
        public static object RecitalaloneCheck(string what) { return PsyCheck("recitalalone", what, kPsyAlone); }
        public static object RecitalfamilyCheck(string what) { return PsyCheck("recitalfamily", what, kPsyFamily); }

        static object PsyCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1] + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = PsyMoved(true, 1, 2) && !PsyMoved(true, 2, 2) && !PsyMoved(false, 1, 2) && !PsyMoved(true, 1, 0);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
