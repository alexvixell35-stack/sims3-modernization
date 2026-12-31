// docs/12392 package VH: when the Sims in a far, unseen vehicle are asked to get out (pure; the game side is not written yet).
namespace Ts3Fixes
{
    public static class OtherSimsVehicleCore
    {
        // kOther: a kind whose own GetOut has not been read. kCar: taxi, service car and any car the Sim does not own.
        public const int kOther = 0, kOwnCar = 1, kCar = 2, kPolice = 3, kBike = 4, kMotorcycle = 5, kBroom = 6, kHoverTrain = 7, kBoat = 8;
        // steps: kKill = KillRoute(false) only; kGetOut = the Sims of Order, one at a time; kPark = Park(null, driver); kExit = the police Exit()
        public const int kHold = 0, kWait = 1, kKill = 2, kGetOut = 3, kPark = 4, kExit = 5, kDone = 6;
        // kNotInCar: involved without sitting in it (owner, caller, a teen outside)
        public const int kPassenger = 0, kDriver = 1, kPoolDriver = 2, kTeen = 3, kOfficer = 4, kNotInCar = 5;
        // 0 is unknown, so a scope nobody set counts as household; kOtherSim is the only one that may be touched
        public const int kUnknownScope = 0, kHouseholdSim = 1, kSelectedSim = 2, kOtherSim = 3;

        public struct Occupant { public int Role, Scope; public bool Seen; }

        // one per vehicle and, against a new car for the same trip, per driver; memory only
        public sealed class Record { public double FirstSeen = -1, KilledAt = -1, FailedAt = -1; public string Logged; }

        // now, grace, killLimit and retryMin are sim-minutes. routing = a route list is filled on the car or on anyone in it.
        // oneByOneSafe: the class does not release itself at the first get-out. policeRule: the police rule, asked again this pass.
        // Call with fresh inputs every pass and again right before the act.
        public static int Plan(int kind, Occupant[] sims, bool routing, bool oneByOneSafe, bool policeRule, Record rec, double now, double grace, double killLimit, double retryMin, out string why)
        {
            why = null;
            if (rec.FirstSeen < 0) rec.FirstSeen = now;
            int inside = 0, pool = 0;
            bool mayTouch = true, seen = false;
            foreach (Occupant s in sims)
            {
                if (s.Scope != kOtherSim) mayTouch = false;
                if (s.Seen) seen = true;
                if (s.Role != kNotInCar) inside++;
                if (s.Role == kPoolDriver) pool++;
            }
            if (inside == 0) return kDone;
            if (!mayTouch) { why = "vehicle with the household"; return kHold; }
            if (kind == kBoat) { why = "boat place test not read"; return kHold; }
            if (kind <= kOther || kind > kBoat) { why = "kind not read"; return kHold; }
            if (seen) { why = "vehicle seen"; return kHold; }
            if (pool == inside) { why = "only the pool driver in it"; return kHold; }
            // ShouldRelease of Bicycle and HoverTrain has not been read
            if (inside > 1 && (!oneByOneSafe || kind == kBike || kind == kMotorcycle || kind == kHoverTrain)) { why = "may release at the first get-out"; return kHold; }
            if (kind == kPolice && !policeRule) { why = "police rule does not ask"; return kHold; }
            if (rec.FailedAt >= 0 && now - rec.FailedAt < retryMin) { why = "get-out failed, tried again later"; return kHold; }
            if (!routing) return kGetOut;
            if (rec.KilledAt >= 0)
            {
                // never a second kill: the action keeps its kill type and a second one does nothing
                if (now - rec.KilledAt < killLimit) { why = "route ending"; return kWait; }
                why = "route end did not come";
                return kHold;
            }
            if (kind != kPolice && now - rec.FirstSeen < grace) { why = "driving"; return kWait; }
            return kKill;
        }

        public static void Killed(Record rec, double now) { rec.KilledAt = now; }

        // who gets out, as indexes into sims: passengers and teens, then the driver or officer; never the pool driver
        public static int[] Order(Occupant[] sims)
        {
            var order = new System.Collections.Generic.List<int>();
            for (int i = 0; i < sims.Length; i++) if (sims[i].Role == kPassenger || sims[i].Role == kTeen) order.Add(i);
            for (int i = 0; i < sims.Length; i++) if (sims[i].Role == kDriver || sims[i].Role == kOfficer) order.Add(i);
            return order.ToArray();
        }

        // checked after every GetOut. EA sets the position even when it found no good place; the Sim is then asked under his own type
        public static bool Out(bool parentNull, bool routingParentNull, bool postureGone, bool simValid) { return parentNull && routingParentNull && postureGone && simValid; }

        // after the get-outs, same pass, no wait in between
        public static int After(int kind, bool allOut, Record rec, double now, out string why)
        {
            why = null;
            if (!allOut) { rec.FailedAt = now; why = "get-out failed"; return kHold; }
            if (kind == kOwnCar) return kPark;
            return kind == kPolice ? kExit : kDone;
        }

        // one log line per vehicle and reason: true when this hold has not been written yet
        public static bool Line(Record rec, int step, string why)
        {
            if (step != kHold || why == rec.Logged) return false;
            rec.Logged = why;
            return true;
        }
    }
}
