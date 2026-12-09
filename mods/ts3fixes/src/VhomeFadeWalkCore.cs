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
        // target lot; seen: UfWhy says someone may see it.
        public static int Decide(bool on, bool ctx, bool household, bool offLot, bool seen)
        {
            if (!ctx || household || !offLot) return kExempt;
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

        // The road spot EA's own off-screen search gave: used when it lies far enough from the Sim to be worth the walk and
        // inside the search radius (EA's service code uses the same 200 m).
        public const float kMinM = 4f, kMaxM = 200f;
        public static bool GoalOk(float dist) { return dist >= kMinM && dist <= kMaxM; }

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
