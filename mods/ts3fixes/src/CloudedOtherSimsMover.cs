// docs/12392 section 5: unicorn, vehicle, rider, carrier, homeless. Rule slot of package M: this file is that package's alone.
// Only the unicorn leaves. A ride or a carry holds the lot while it lasts; CloudedOtherSimsPairs.cs asks EA to end it.
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.PetSystems;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        internal static OsAnswer OsMoverAsk(Sim s, Lot lot, int type, Dictionary<Sim, bool> carriers)
        {
            if (type == OtherSimsCore.kUnicorn)
            {
                string no = OsUnicornNo(s);
                if (no != null) return OsHold(type, no);
                OsAnswer a = new OsAnswer(); a.Type = type; a.Act = OtherSimsCore.kLeave; a.Why = "unseen, EA's despawn";
                return a;
            }
            // the Sims in a vehicle, on a horse or carried are held by OsRideHold already: the horse and the carrier are left
            if (type == OtherSimsCore.kRider) return OsHold(type, "ridden");
            if (type == OtherSimsCore.kCarrier) return OsHold(type, "carrying");
            if (type == OtherSimsCore.kVehicle) return OsHold(type, "in vehicle");
            return OsHold(type, "not proven that EA makes the body again");   // homeless, docs/12392 5.4
        }

        internal static bool OsMoverLeave(Sim s, Lot lot, int type)
        {
            if (type != OtherSimsCore.kUnicorn || OsUnicornNo(s) != null) return false;   // asked again: the pool can have changed
            UnicornPool.DespawnNPCUnicorn();
            return true;
        }

        // EA 1.69 S:674760-674817: DespawnNPCUnicorn reads SimDescriptionIds[0] of the pool and no other id
        static string OsUnicornNo(Sim s)
        {
            PetPool pool;
            bool has = PetPoolManager.TryGetPetPool(PetPoolType.Unicorn, out pool, false) && pool.SimDescriptionIds.Count > 0;
            ulong first = has ? pool.SimDescriptionIds[0] : 0;
            SimDescription d = has ? SimDescription.Find(first) : null;
            return OtherSimsMoverCore.Unicorn(has, first == s.SimDescription.SimDescriptionId, d != null && d.CreatedSim == s);
        }

        // asked for every Sim before its own type, so a tourist in a taxi is held as a ride too
        static bool OsRideHold(Sim s, Lot lot, out OsAnswer a)
        {
            SimRoutingComponent rc = s.SimRoutingComponent;
            Sim on = s.Parent as Sim;
            bool rides = s.IsInRidingPosture || (on != null && on.SimDescription.IsHorse);
            int type;
            string why = OtherSimsMoverCore.Ride(s.Parent is Vehicle || s.Posture is SittingInVehicle, rc != null && rc.RoutingParent is Vehicle, rides, on != null, out type);
            if (why != null && type == OtherSimsCore.kVehicle)
            {
                Vehicle v = (s.Parent as Vehicle) ?? (s.Posture == null ? null : s.Posture.Container as Vehicle);
                if (v != null) { a = OsVhAsk(v, s); return true; }   // package VH; only getting in keeps the plain hold
            }
            a = why != null && type != OtherSimsCore.kVehicle && on != null ? OsPairAsk(s, lot, type) : OsHold(type, why);
            return why != null;
        }
    }
}
// mutant: ["ride answer dropped","return why != null;","return false;"]
// mutant: ["unicorn refusal ignored","if (no != null) return OsHold(type, no);","if (no == \"\") return OsHold(type, no);"]
// mutant: ["homeless leaves","return OsHold(type, \"not proven that EA makes the body again\");","{ OsAnswer h = OsHold(type, \"not proven that EA makes the body again\"); h.Act = OtherSimsCore.kLeave; return h; }"]
// mutant: ["unicorn exit never started","UnicornPool.DespawnNPCUnicorn();\n            return true;","UnicornPool.DespawnNPCUnicorn();\n            return false;"]
