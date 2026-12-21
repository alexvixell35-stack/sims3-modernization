using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Skills;

namespace Ts3Fixes
{
    // vehpick / vehpickhh (docs/984 §3, default off). Walking vs driving choice.
    // [verified, decompiled 1.67 Sim.GetOwnedAndUsableVehicle(Lot, bool, bool, bool, bool)] The preferred-vehicle branch
    // tests the bike rule on the wrong variable: `(bAllowBikes || (!(reservedVehicle is Bicycle) && !(reservedVehicle is
    // MagicBroom)))` (the reserved-vehicle branch above it has the same clause on its own variable). With no reserved
    // vehicle the clause is always true, so a Sim whose preferred vehicle is a bike or a broom gets it even when the caller
    // asked for no bikes: Sim.GetVehicle while carrying a child (CarryingChild posture), while in a GoHereWithSituation
    // (a trip with followers: SimRoutingComponent.DoRouteWithFollowers clears AllowBikes), on the travel sit-in-car
    // interactions; GoHereWithSituation.ShouldCarBeUsed (a bike answer means "no car", so the group walks behind a cyclist
    // instead of sharing a car or taxi); the leader choice (GetProperLeader / CanBePreferredLeader) and the learn-to-drive
    // car pick. Every other branch of the method honours bAllowBikes.
    // Fix: when the caller asked for no bikes and the Sim's preferred vehicle is a Bicycle or MagicBroom (and not the
    // vehicle of its current interaction, which EA returns first on purpose), the preferred vehicle is hidden for this one
    // call (SimDescription.SetPreferredVehicle(null), put back in a finally). EA's own method then runs its next branches
    // (motorcycle, inventory, parked cars, career car), all with bAllowBikes honoured. Nothing else changes; the player's
    // preferred vehicle is the same after the call. Not on the autonomy worker. NPCs with vehpick; household and
    // selectable Sims also need vehpickhh (a visible change: a household group trip or a parent carrying a toddler takes the
    // car or a taxi as EA meant instead of the bike).
    // simler90's core mod (this install) already tests the right variable; with it the hidden bike changes nothing.
    // Counters: [6630] calls with the bike hidden, [6631] household calls left alone (vehpickhh off), [6632] calls that
    // would hide with vehpick off, [6633] calls whose answer changed (EA's answer would have been the preferred bike),
    // [6634] errors.
    public static partial class Fixes
    {
        static readonly int kSwVehPick = SwSlot("vehpick");
        static readonly int kSwVehPickHh = SwSlot("vehpickhh");
        static bool sVehPickReady;

        static void ApplyVehPick()
        {
            sVehPickReady = Patch(typeof(Sim), "GetOwnedAndUsableVehicle", new Type[] { typeof(Lot), typeof(bool), typeof(bool), typeof(bool), typeof(bool) },
                typeof(VehPickHook), "OwnedHook", "OwnedOrig");
            // 2026-12-21: the learn-to-drive pick (household teens) lifts the vehpickhh gate, see VpLtdHook
            Patch(typeof(LearnToDriveSkill), "TryGetCarForLearnToDrive", null, typeof(VpLtdHook), "PickHook", "PickOrig");
        }

        public class VehPickHook : Sim
        {
            public Vehicle OwnedHook(Lot lot, bool bAddPending, bool bAllowBikes, bool bIgnoreCanDrive, bool bAllowUFO)
            {
                if (bAllowBikes) { Vehicle a = OwnedOrig(lot, bAddPending, bAllowBikes, bIgnoreCanDrive, bAllowUFO); LimoNote(this, a); return a; }
                IOwnableVehicle pref = null;
                bool hide = false;
                try { hide = VpShouldHide(this, out pref); }
                catch (Exception) { PatchCounters()[6634]++; if (sVpLtdDepth > 0) PatchCounters()[13381]++; hide = false; }
                if (!hide) { Vehicle a = OwnedOrig(lot, bAddPending, bAllowBikes, bIgnoreCanDrive, bAllowUFO); LimoNote(this, a); return a; }
                SetPreferredVehicle(null);
                Vehicle v;
                try { v = OwnedOrig(lot, bAddPending, bAllowBikes, bIgnoreCanDrive, bAllowUFO); }
                finally { SetPreferredVehicle(pref); }
                if (!ReferenceEquals(v, pref)) PatchCounters()[6633]++;
                LimoNote(this, v);  // limoleak (RworldLeads.cs)
                return v;
            }
            public Vehicle OwnedOrig(Lot lot, bool bAddPending, bool bAllowBikes, bool bIgnoreCanDrive, bool bAllowUFO) { return null; } // receives Sim.GetOwnedAndUsableVehicle(Lot, bool, bool, bool, bool)'s original body
        }

        // whether this call hides the preferred vehicle; counts the cases
        static bool VpShouldHide(Sim s, out IOwnableVehicle pref)
        {
            pref = null;
            if (s == null || s.SimDescription == null || OnWorker()) return false;
            pref = s.GetPreferredVehicle();
            bool bike = pref is Bicycle || pref is MagicBroom;
            if (!bike) return false;
            Sim.ISelectVehicleInteraction sel = s.CurrentInteraction as Sim.ISelectVehicleInteraction;
            bool isCurrent = sel != null && ReferenceEquals(sel.SelectedVehicle, pref);
            if (!RworldCore.PickHide(false, true, isCurrent)) return false;
            int[] c = PatchCounters();
            if (!SwOn(kSwVehPick)) { c[6632]++; return false; }
            if (sVpLtdDepth > 0 && IsPlayerSim(s) && !SwOn(kSwVehPickHh)) { c[13380]++; c[6630]++; return true; }  // learn-to-drive: EA crash fix, see VpLtdHook
            if (IsPlayerSim(s) && !SwOn(kSwVehPickHh)) { c[6631]++; return false; }
            c[6630]++;
            return true;
        }

        // Learn to Drive (2026-12-21) [verified, decompiled LearnToDriveSkill]: TryGetCarForLearnToDrive asks
        // GetOwnedAndUsableVehicle with bAllowBikes false for the teen, then the adult. With the preferred-branch bug above, a
        // teen or adult whose preferred vehicle is a bike, scooter, motorcycle or broom gets it as the "car". The lesson then
        // casts it: LearnToDrive.ResetCarTuning does ((Car)mCarTuningChangedVehicle).UpdateCarSoundSpec(), an
        // InvalidCastException (script error) and the adult cannot ride along. Learn to Drive is a household activity, so
        // vehpickhh would be needed too; this is an EA crash fix, so inside the learn-to-drive pick the household gate is
        // lifted (vehpick still decides). Counter [13380] household picks hidden there (also counted in 6630), [13381] errors.
        static int sVpLtdDepth;

        public class VpLtdHook
        {
            public static bool PickHook(Sim actor, Sim target, bool setPendingUse, out Vehicle car, ref Sims3.SimIFace.GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sVpLtdDepth++;
                try { return PickOrig(actor, target, setPendingUse, out car, ref greyedOutTooltipCallback); }
                finally { sVpLtdDepth--; }
            }
            public static bool PickOrig(Sim actor, Sim target, bool setPendingUse, out Vehicle car, ref Sims3.SimIFace.GreyedOutTooltipCallback greyedOutTooltipCallback) { car = null; return false; } // the original
        }

        static string VpCounters()
        {
            int[] c = PatchCounters();
            return "vehpick: bike hidden " + c[6630] + " (answer changed " + c[6633] + "), household left " + c[6631] + ", learn-to-drive household hidden " + c[13380] + ", would hide with the switch off " + c[6632] + ", errors " + c[6634];
        }

        // VehPickCheck run: the active Sim's preferred vehicle is set to one of its home lot's bikes (put back after);
        // GetOwnedAndUsableVehicle with bAllowBikes false must not answer that bike with the switch on (and the household
        // switch, as the active Sim is household); the switch-off answer is reported as EA's (the bike unless a mod fixed
        // it). The preferred vehicle is restored in a finally.
        public static object VehPickCheck(string what)
        {
            string counters = VpCounters();
            if (what == "result") return RwResult("vehpick", ShortcutOn("vehpick"), 6632, 6630, 6634, ", household left 6631=" + PatchCounters()[6631] + "; " + counters);
            if (what == "force") return VehPickForce();
            if (what != "run") return "vehpick <run|result>";
            bool on = ShortcutOn("vehpick") && ShortcutOn("vehpickhh");
            string missing = sVehPickReady ? "" : "Sim.GetOwnedAndUsableVehicle swap";
            bool gotBike = false, answeredBike = false, prefBack = false;
            try
            {
                Sim s = Sims3.Gameplay.Actors.Sim.ActiveActor;
                if (s == null) missing = EpJoin(missing, "active Sim");
                Bicycle bike = null;
                if (s != null && s.LotHome != null)
                    foreach (Bicycle b in Sims3.Gameplay.Queries.GetObjects<Bicycle>(s.LotHome)) if (b is IOwnableVehicle) { bike = b; break; }
                if (bike == null) missing = EpJoin(missing, "an ownable bike on the active Sim's home lot");
                if (s != null && bike != null)
                {
                    gotBike = true;
                    IOwnableVehicle old = s.GetPreferredVehicle();
                    try
                    {
                        s.SetPreferredVehicle(bike as IOwnableVehicle);
                        Vehicle v = s.GetOwnedAndUsableVehicle(s.LotCurrent, false, false, false, false);
                        answeredBike = ReferenceEquals(v, bike);
                        if (v != null && v.DestroyOnRelease && !v.InWorld) v.Destroy();
                    }
                    finally { s.SetPreferredVehicle(old); prefBack = ReferenceEquals(s.GetPreferredVehicle(), old); }
                }
            }
            catch (Exception e) { missing = EpJoin(missing, "threw " + e.GetType().Name); }
            bool controls = missing.Length == 0 && gotBike && prefBack;
            bool fixedNow = on && gotBike && !answeredBike;
            return B582Line("vehpick", on, "no-bike ask answered with the preferred bike " + answeredBike, fixedNow,
                "preferred vehicle restored " + prefBack, controls, missing, counters);
        }
    }
}
