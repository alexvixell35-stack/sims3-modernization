// docs/12392 sections 5 and 6: the mover and tie decisions (pure; game side in CloudedOtherSimsMover.cs and CloudedOtherSimsTied.cs).
namespace Ts3Fixes
{
    public static class OtherSimsMoverCore
    {
        // a ride, whatever else the Sim is (role, unicorn, resident); null = none. OtherSimsCore type in type
        public static string Ride(bool inVehicle, bool gettingIn, bool rides, bool carried, out int type)
        {
            type = OtherSimsCore.kVehicle;
            if (inVehicle) return "in vehicle";
            if (gettingIn) return "getting into a vehicle";
            type = OtherSimsCore.kRider;
            if (rides) return "riding";
            type = OtherSimsCore.kCarrier;
            if (carried) return "carried";
            type = OtherSimsCore.kNotMine;
            return null;
        }

        // null = may leave. EA's despawn takes the first id of the pool only, and does nothing without a body
        public static string Unicorn(bool pool, bool first, bool body)
        {
            if (!pool) return "no unicorn pool";
            if (!first) return "not the pool's first unicorn";
            if (!body) return "not the body EA would send away";
            return null;
        }

        // the first tie that holds; null = none. A relationship alone is no input: it lives on the SimDescription, not on the body
        public static string Tie(bool unknown, bool linked, bool situation, bool guest, bool call, bool queued, bool opportunity, bool pregnant)
        {
            if (unknown) return "tie:unknown";
            if (linked) return "tie:situation with the household";
            if (situation) return "tie:running situation";
            if (guest) return "tie:guest";
            if (call) return "tie:call";
            if (queued) return "tie:queued";
            if (opportunity) return "tie:opportunity";
            if (pregnant) return "tie:pregnant";
            return null;
        }

        // a situation of the Sim that holds: its own service job is the service rule's, a chat group ends by itself (as DhKeeps)
        public static bool SituationHolds(bool ownService, bool chat)
        {
            if (ownService) return false;
            if (chat) return false;
            return true;
        }
    }
}
// mutant: ["no pool lets the first id go","if (!pool) return","if (!pool && !first) return"]
// mutant: ["no pool lets this body go","if (!pool) return","if (!pool && !body) return"]
// mutant: ["first id needs a body","if (!first) return","if (!first && !body) return"]
// mutant: ["body needs the first id","if (!body) return","if (!body && !first) return"]
// mutant: ["in vehicle needs no getting in","if (inVehicle) return","if (inVehicle && gettingIn) return"]
// mutant: ["getting in needs a vehicle","if (gettingIn) return","if (gettingIn && inVehicle) return"]
// mutant: ["carried needs riding","if (carried) return","if (carried && rides) return"]
// mutant: ["unknown tie needs a link","if (unknown) return","if (unknown && linked) return"]
// mutant: ["guest needs a call","if (guest) return","if (guest && call) return"]
// mutant: ["call needs a guest","if (call) return","if (call && guest) return"]
// mutant: ["opportunity needs pregnancy","if (opportunity) return","if (opportunity && pregnant) return"]
// mutant: ["pregnancy needs an opportunity","if (pregnant) return","if (pregnant && opportunity) return"]
// mutant: ["running situation needs a link","if (situation) return","if (situation && linked) return"]
// mutant: ["other situation needs a chat","if (chat) return false;","if (!chat) return false;"]
// mutant: ["no situation holds","if (ownService) return false;","if (ownService || true) return false;"]
