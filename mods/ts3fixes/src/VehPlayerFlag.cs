using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // vehplayerflag (tuning kVehPlayerFlag, ON by default, EA intent; docs/3800). Cars and boats keep EA's native
    // "player object" route flag in step with who rides them.
    //
    // [verified, decompiled Car/Boat/BoatMultipleOccupancy/BoatSingleOccupancy/BoatTaxi] EA sets the flag
    // (Route.SetIsPlayerObject, true) when the first rider of the active household boards (OnSimAddedToCar /
    // OnSimAddedToBoat: IsInActiveHousehold and PlayerSimCount() == 1) and clears it in ReleaseSim only when
    // PlayerSimCount() went from non-zero to zero across the release. PlayerSimCount() is computed against the household
    // that is active NOW, so after a household switch, or while no Sim is selected (SelectedActor null: travel, Edit Town,
    // the selected Sim dies), the riders no longer count, the count before the release is already 0 and the flag is never
    // cleared: that vehicle keeps it until an active-household Sim boards and leaves it again. The other way round, Sims of
    // the new active household already riding never get it. Bicycle and MagicBroom clear on every release, so only the
    // switch half applies to them.
    // [verified, Ghidra on TS3W 1.67: RouteManager_SetIsPlayerObject 0x74E2D0] the native writes one byte at +0x38 of the
    // object's Steering component (component id from the "Steering" descriptor, next to SetFadePriority's +0x34 and
    // SetCarSpeed's +0xC0). [inferred] Its reader is not in the Steering component's own methods; by its neighbours it
    // belongs to the vehicle steering and fade settings EA gives player vehicles.
    // Fix: the flag follows EA's own rule at all times. After every car or boat ReleaseSim, a vehicle whose flag EA set
    // and that has no active-household rider left is cleared; after a household switch (PlumbBob's
    // CheckForChangeInActiveHousehold), every ridden vehicle gets the value EA would give it at boarding for the new
    // household. The flag is only ever set to a value EA itself sets for that rider state; no route, rider or vehicle
    // changes. A shadow of the flag (set where EA sets it) tells a stale flag from one that is already off.
    //
    // Counters: [36400] would (a stale flag seen with the runtime switch off), [36401] fixed at release, [36402] errors,
    // [36403] fixed at a household switch (car or boat), [36404] bicycles and brooms synced at a switch.
    // The hooks go in only when the switch is on at load.
    public static partial class Fixes
    {
        const int kVpfWould = 36400, kVpfFixed = 36401, kVpfErrors = 36402, kVpfSwitch = 36403, kVpfBike = 36404;
        static readonly Dictionary<ulong, bool> sVpfShadow = new Dictionary<ulong, bool>();
        static readonly FieldInfo sVpfCur = typeof(PlumbBob).GetField("sCurrentNonNullHousehold", BindingFlags.Static | BindingFlags.NonPublic);

        static void ApplyVehPlayerFlag()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sVpfShadow.Clear(); };  // flags of the vehicles of the game played before
            if (!ShortcutOn("vehplayerflag")) return;
            Patch(typeof(Car), "OnSimAddedToCar", new Type[] { typeof(Sim) }, typeof(VpfCarAddHook), "AddHook", "AddOrig");
            Patch(typeof(Boat), "OnSimAddedToBoat", new Type[] { typeof(Sim) }, typeof(VpfBoatAddHook), "AddHook", "AddOrig");
            Type[] rel = new Type[] { typeof(Sim), typeof(bool) };
            Patch(typeof(Car), "ReleaseSim", rel, typeof(VpfCarRelHook), "RelHook", "RelOrig");
            Patch(typeof(BoatMultipleOccupancy), "ReleaseSim", rel, typeof(VpfBoatMultiRelHook), "RelHook", "RelOrig");
            Patch(typeof(BoatSingleOccupancy), "ReleaseSim", rel, typeof(VpfBoatSingleRelHook), "RelHook", "RelOrig");
            Patch(typeof(BoatTaxi), "ReleaseSim", rel, typeof(VpfBoatTaxiRelHook), "RelHook", "RelOrig");
            Patch(typeof(PlumbBob), "CheckForChangeInActiveHousehold", new Type[] { typeof(Household), typeof(bool) }, typeof(VpfSwitchHook), "SwitchHook", "SwitchOrig");
        }

        // Pure (also used by the check): what the flag must be, by EA's rule: on while at least one rider is in the household
        // that counts as active (EA's IsInActiveHousehold), off otherwise.
        internal static bool VpfWanted(int activeRiders) { return activeRiders > 0; }
        // Pure: does a release leave a stale flag? EA cleared it itself when the count went from non-zero to zero.
        internal static bool VpfStaleAfterRelease(bool shadowOn, int before, int after) { return shadowOn && after == 0 && before == 0; }

        // Riders of a car or a boat in household hh (null = EA's IsInActiveHousehold: the selected Sim's household).
        internal static int VpfRiders(Vehicle v, Household hh)
        {
            if (hh == null) hh = PlumbBob.SelectedActor != null ? PlumbBob.SelectedActor.Household : null;
            if (hh == null) return 0;
            int n = 0;
            if (v.Driver != null && v.Driver.Household == hh) n++;
            Sim[] p = v is Car ? ((Car)v).Passengers : v is Boat ? ((Boat)v).Passengers : null;
            if (p != null) foreach (Sim s in p) if (s != null && s.Household == hh) n++;
            return n;
        }

        static void VpfSet(Vehicle v, bool on)
        {
            Route.SetIsPlayerObject(v.ObjectId, on);
            sVpfShadow[v.ObjectId.Value] = on;
        }

        // after EA's OnSimAddedTo*: EA set the flag when a is the first active-household rider
        static void VpfAfterAdd(Vehicle v, Sim a)
        {
            try { if (a != null && a.IsInActiveHousehold && VpfRiders(v, null) == 1) sVpfShadow[v.ObjectId.Value] = true; }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kVpfErrors]++; }
        }

        static void VpfAfterRelease(Vehicle v, int before)
        {
            int[] c = PatchCounters();
            try
            {
                if (v == null) return;
                ulong id = v.ObjectId.Value;
                bool shadow;
                if (!sVpfShadow.TryGetValue(id, out shadow) || !shadow) return;
                if (v.HasBeenDestroyed) { sVpfShadow.Remove(id); return; }
                int after = VpfRiders(v, null);
                if (before != 0 && after == 0) { sVpfShadow[id] = false; return; }  // EA cleared it itself
                if (!VpfStaleAfterRelease(true, before, after)) return;
                if (!ShortcutOn("vehplayerflag")) { c[kVpfWould]++; return; }  // switch flipped off after load: EA's stale flag kept
                VpfSet(v, false);
                c[kVpfFixed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kVpfErrors]++; }
        }

        // after a household switch: every ridden vehicle gets EA's boarding value for the new household
        static void VpfResync(Household hh)
        {
            int[] c = PatchCounters();
            try
            {
                if (hh == null) return;
                bool on = ShortcutOn("vehplayerflag");
                foreach (Vehicle v in Sims3.Gameplay.Queries.GetObjects<Vehicle>())
                {
                    if (v == null || v.HasBeenDestroyed) continue;
                    if (v is Car || v is Boat)
                    {
                        bool shadow;
                        sVpfShadow.TryGetValue(v.ObjectId.Value, out shadow);
                        bool want = VpfWanted(VpfRiders(v, hh));
                        if (want == shadow) continue;
                        if (!on) { c[kVpfWould]++; continue; }
                        VpfSet(v, want);
                        c[kVpfSwitch]++;
                    }
                    else if ((v is Bicycle || v is MagicBroom) && v.Driver != null && on)
                    {
                        Route.SetIsPlayerObject(v.ObjectId, v.Driver.Household == hh);  // EA sets it at boarding, clears it at every release
                        c[kVpfBike]++;
                    }
                }
                // drop shadows of vehicles that are gone
                List<ulong> gone = null;
                foreach (KeyValuePair<ulong, bool> kv in sVpfShadow)
                    if (Simulator.GetProxy(new ObjectGuid(kv.Key)) == null) { if (gone == null) gone = new List<ulong>(); gone.Add(kv.Key); }
                if (gone != null) foreach (ulong k in gone) sVpfShadow.Remove(k);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kVpfErrors]++; }
        }

        public static object VehPlayerFlagResult(string what)
        {
            int[] c = PatchCounters();
            string line = "vehplayerflag result (switch " + (ShortcutOn("vehplayerflag") ? "on" : "off") + "): would " + kVpfWould + "=" + c[kVpfWould]
                + ", fixed " + kVpfFixed + "=" + c[kVpfFixed] + ", errors " + kVpfErrors + "=" + c[kVpfErrors]
                + ", fixed at switch " + kVpfSwitch + "=" + c[kVpfSwitch] + ", bikes synced " + kVpfBike + "=" + c[kVpfBike];
            bool rows = VpfWanted(1) && !VpfWanted(0) && VpfStaleAfterRelease(true, 0, 0) && !VpfStaleAfterRelease(true, 1, 0)
                && !VpfStaleAfterRelease(false, 0, 0) && !VpfStaleAfterRelease(true, 0, 1);
            if (what == "result") { DiagLine(line); return line; }
            return "vehplayerflag check: rows=" + rows + ", shadows " + sVpfShadow.Count + "; " + line;
        }

        public class VpfCarAddHook
        {
            public void AddHook(Sim a) { AddOrig(a); VpfAfterAdd((Vehicle)(object)this, a); }
            public void AddOrig(Sim a) { }
        }
        public class VpfBoatAddHook
        {
            public void AddHook(Sim a) { AddOrig(a); VpfAfterAdd((Vehicle)(object)this, a); }
            public void AddOrig(Sim a) { }
        }
        public class VpfCarRelHook
        {
            public void RelHook(Sim s, bool immediate)
            {
                Vehicle v = (Vehicle)(object)this;
                int before = 0;
                try { before = VpfRiders(v, null); } catch (Exception) { }
                RelOrig(s, immediate);
                VpfAfterRelease(v, before);
            }
            public void RelOrig(Sim s, bool immediate) { }
        }
        public class VpfBoatMultiRelHook
        {
            public void RelHook(Sim s, bool immediate)
            {
                Vehicle v = (Vehicle)(object)this;
                int before = 0;
                try { before = VpfRiders(v, null); } catch (Exception) { }
                RelOrig(s, immediate);
                VpfAfterRelease(v, before);
            }
            public void RelOrig(Sim s, bool immediate) { }
        }
        public class VpfBoatSingleRelHook
        {
            public void RelHook(Sim s, bool immediate)
            {
                Vehicle v = (Vehicle)(object)this;
                int before = 0;
                try { before = VpfRiders(v, null); } catch (Exception) { }
                RelOrig(s, immediate);
                VpfAfterRelease(v, before);
            }
            public void RelOrig(Sim s, bool immediate) { }
        }
        public class VpfBoatTaxiRelHook
        {
            public void RelHook(Sim s, bool immediate)
            {
                Vehicle v = (Vehicle)(object)this;
                int before = 0;
                try { before = VpfRiders(v, null); } catch (Exception) { }
                RelOrig(s, immediate);
                VpfAfterRelease(v, before);
            }
            public void RelOrig(Sim s, bool immediate) { }
        }
        public class VpfSwitchHook
        {
            public static void SwitchHook(Household newHousehold, bool bForce)
            {
                Household before = null;
                try { if (sVpfCur != null) before = sVpfCur.GetValue(null) as Household; } catch (Exception) { }
                SwitchOrig(newHousehold, bForce);
                if (newHousehold != null && before != null && before != newHousehold) VpfResync(newHousehold);  // a real switch only, not every selection
            }
            public static void SwitchOrig(Household newHousehold, bool bForce) { }
        }
    }
}
