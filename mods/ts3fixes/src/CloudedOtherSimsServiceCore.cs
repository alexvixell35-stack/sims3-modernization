// docs/12392 section 4: which service Sim on duty may leave an unseen lot (pure; game side in CloudedOtherSimsService.cs).
namespace Ts3Fixes
{
    // what the rule reads; every default holds or is a plain "no"
    public struct OtherServiceFacts
    {
        public int Kind;
        public bool Body, Npc, Alive, Here;                       // Worker with a body and motives; NPC household; DeathStyle 0; on the asked lot
        public bool Socializing, Leaving, PlayerLot, Scenario;    // Scenario: a move-in scenario of the lot sends workers without a request
        public bool Requested, ChildHere, Fire, FireAsked, BoxGone;
        public int Workers;
    }

    public static class OtherServiceCore
    {
        public const int kOther = 0, kMaid = 1, kRepairman = 2, kPizza = 3, kBabysitter = 4, kFirefighter = 5;
        static readonly string[] sKinds = { "service", "maid", "repairman", "pizza", "babysitter", "firefighter" };
        public static string KindName(int k) { return k < 0 || k >= sKinds.Length ? sKinds[kOther] : sKinds[k]; }

        // null = may leave, else why the lot stays loaded
        public static string Hold(OtherServiceFacts f)
        {
            if (f.Kind <= kOther || f.Kind >= sKinds.Length) return "service type";
            if (!f.Body) return "no worker body";
            if (!f.Npc) return "worker outside the NPC household";
            if (!f.Alive) return "dead worker";
            if (!f.Here) return "not on its lot";
            if (f.Socializing) return "socializing";
            if (f.Leaving) return "leaves by itself";
            if (f.PlayerLot) return "the player's lot";
            if (f.Scenario) return "move-in scenario";
            // EA clears a request when the worker is made. Still open (tuning, a mod): a new worker comes at once. The maid has a day test
            if (f.Requested && f.Kind != kMaid) return "request still open";
            if (f.Kind == kMaid && f.Workers != 1) return "second maid";   // EA replaces the second maid of a dirty lot the same day
            if (f.Kind == kBabysitter && f.ChildHere) return "child on the lot";
            if (f.Kind == kFirefighter && f.Fire) return "fire";
            if (f.Kind == kFirefighter && f.FireAsked) return "fire call open";
            if (f.Kind == kPizza && f.BoxGone) return "pizza not delivered, no box";
            return null;
        }
    }
}
