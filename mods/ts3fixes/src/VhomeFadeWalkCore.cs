namespace Ts3Fixes
{
    // Game-independent rules of vhomefadewalk and the NPC spawn-probe labels (VhomeFadeWalk.cs, ResidentSpawnSlot.cs,
    // docs/783). Self-check: tools/selftest/vhomefadewalk.
    public static class VhomeFadeWalkCore
    {
        public const int kExempt = 0;   // not EA's route of a GoToVirtualHomeInternal run, a household / selectable Sim, or already on the lot
        public const int kUnseen = 1;   // nobody sees the Sim: EA's fade stays as it is
        public const int kWould = 2;    // seen, switch off: EA fades the Sim where it stands
        public const int kWalk = 3;     // seen, switch on: an ordinary walk toward an off-screen road spot first, then EA's fade

        // After EA's route of GoToVirtualHomeInternal.Run (RouteInsideShell / RouteToLot) returned false; EA's next line is
        // FadeOut(destroyObject). ctx: the failed route belongs to this run's own Sim; offLot: the Sim is not on the trip's
        // target lot; standing: in the world and not parented (driving a boat, in a car, carried: never routed on foot,
        // the same test as ServiceDecide); seen: UfWhy says someone may see it.
        public static int Decide(bool on, bool ctx, bool household, bool offLot, bool standing, bool seen)
        {
            if (!ctx || household || !offLot || !standing) return kExempt;
            if (!seen) return kUnseen;
            return on ? kWalk : kWould;
        }

        // servicefadewalk (docs/783 §3): ServiceSituation.CleanUp is about to fade the worker where it stands (EA: destroy flag,
        // no virtual home, service household, alive). live: live mode, not travelling or shutting down; pendingShow: the
        // worker is still hidden (its show alarm runs); standing: not in a vehicle or parented; onLot: on a real lot;
        // special: the situation ends into a game-state change (GameEntry / MainMenu cleanup). seen: UfWhy.
        public static int ServiceDecide(bool on, bool live, bool fade, bool household, bool pendingShow, bool standing, bool onLot, bool special, bool seen)
        {
            if (!live || !fade || household || pendingShow || !standing || !onLot || special) return kExempt;
            if (!seen) return kUnseen;
            return on ? kWalk : kWould;
        }

        // The deferred fade of a worker sent walking: EA's fade runs once the walk is over (ended or failed), nobody sees the
        // worker any more, or kFadeCapMin sim-minutes passed.
        public const float kFadeCapMin = 30f;
        public static bool FadeNow(bool walkOver, bool seen, float minutes) { return walkOver || !seen || minutes >= kFadeCapMin; }

        // The deferred fade destroys the worker, so the facts ServiceDecide took are read again at every poll (review 12-11
        // H2): otherService: a service situation other than the ended one holds the worker now (a new request took him);
        // serviceHousehold / virtualHome as in EA's fade branch (a worker who moved in is no service household Sim any more).
        // False = the fade is off for good (the alarm stops, the worker stays).
        public static bool StillFade(bool otherService, bool serviceHousehold, bool virtualHome)
        {
            return !otherService && serviceHousehold && !virtualHome;
        }

        // The road spot EA's own off-screen search gave. EA's service code (Service.GetPositionNearLotCorners) asks 30 m first,
        // then 200 m, and takes posResults[0] unchecked. The engine answers points about the asked distance away, not inside
        // it: s2804 (on arm) found none after the test Sim moved 4 m from a spot the off arm got "200 m" away, because the old
        // test refused anything past exactly 200 m. Used when it lies far enough from the Sim to be worth the walk and within
        // kSlack of the asked distance (a point far past the ask is not the answer EA meant).
        public const float kMinM = 4f, kMaxM = 200f, kSlack = 1.25f;
        public static readonly float[] kAsks = { 30f, kMaxM };
        public static bool GoalOk(float dist, float asked) { return dist >= kMinM && dist <= asked * kSlack; }

        // Label of an IsPointInLotSafelyRoutable spot probe: who the spot is for. resident: the NPC being placed (null when
        // the EA caller placed nobody we know); router: the selected Sim whose door rights the plan used.
        public static string ProbeWho(string resident, string router)
        {
            return (resident != null ? resident : "an NPC") + " (router " + (router != null ? router : "?") + ", its door rights)";
        }

        // Outcome of a resident's spot after EA's selected-Sim plan failed. locked: doors the plan found locked; slotPass:
        // the resident passes every one of them (residentspawnslot); walk: -1 not tried, 0 no way out, 1 reaches outside
        // (residentspawnwalk); slotOn / walkOn: the two switches.
        public static string RsOutcome(int locked, bool slotPass, bool slotOn, int walk, bool walkOn)
        {
            if (locked > 0 && slotPass) return slotOn ? "accepted (residentspawnslot)" : "would accept (residentspawnslot off)";
            if (walk == 1) return walkOn ? "accepted (residentspawnwalk)" : "would accept (residentspawnwalk off)";
            if (walk == 0) return "kept: no way out for the resident either";
            return locked > 0 ? "kept: a locked door the resident cannot pass" : "kept";
        }
    }
}
