namespace Ts3Fixes
{
    // Game-independent rules of LaneHolderPush.cs (laneholderpush / laneholderpushhh, docs/705), checked offline by
    // tools/selftest/laneholderpush.
    //
    // A Sim standing in an interaction on a door's lane end closes the door to every plan (docs/686 §7a). EA's door push
    // (RoutingComponent.PushSimsStatic, Door.DoAdditionalLaneChecks and standwaitfix's call) is not taken by a Sim that runs
    // an interaction (only IBePushedCanCancel ones, three objects) and, when EA forces it out of the interaction, only by a
    // push of a strictly higher priority (InteractionQueue.AddNextIfPossible -> HigherPriorityNext, InteractionPriority.
    // CompareTo: level, then value). Two waits are left with no exit: laneidlenudge's holders that never reach LoopIdle (the
    // 49 WaitForExitReason loops: Phone.Call, DoLoop/DoTimedLoop, GroupChatB, WaitToBeTalkedTo ...) and standwaitlane's
    // holders whose game push was refused. Here the same push is forced out of the interaction, at the waiter's priority
    // when that is higher, else one step above the holder's own autonomous priority (same level, value + 1): an
    // autonomous Sim never outranks a player's order, an NPC's scripted behaviour (NonCriticalNPCBehavior and above) or a
    // queued higher action. The holder then walks EA's own BePushed route; nothing is teleported.
    public static class LaneHolderPushCore
    {
        public const float kSlotM = 1.5f;        // a holder this close to its interaction's target object stands at the object (its slot): kept
        public const float kCooldownMin = 5f;    // one forced push per holder per this many sim-min (no back and forth)
        public const int kDueRefusals = 2;       // standwaitlane: the game's push was refused this often in the wait

        public const int kGo = 0, kNotDue = 1, kWalking = 2, kOrder = 3, kPrivacy = 4, kExempt = 5, kWould = 6, kPosture = 7,
            kPartner = 8, kAtSlot = 9, kOutranked = 10, kCooling = 11, kPet = 12;
        public static readonly string[] kNames = { "push", "not due", "walking", "a player's order", "in a privacy situation",
            "household (laneholderpushhh off)", "off: would push", "not standing", "its interaction is with the waiter",
            "at its object", "an NPC behaviour or a queued action outranks it", "pushed a moment ago", "not a human" };

        // What the interaction targets: none, a Sim, an object in an inventory (a phone), an object in the world.
        // Terrain (MopPuddle, a Go Here's wait): open floor, not an object's slot (the soaks' top holder, docs/705 §1).
        public const int kTgtNone = 0, kTgtSim = 1, kTgtInv = 2, kTgtObject = 3, kTgtFloor = 4;

        // due: the wait has run its course (laneidlenudge: marked again after kNoIdleMin with no idle; standwaitlane:
        // kDueRefusals game pushes refused); walking: routing through; privacy: the Sim of a privacy situation; order: its
        // running (else head) interaction is the player's; standing: standing posture; partner: its interaction's target or
        // its social / sync partner is the waiter (pushing it ends what the waiter walks to); target / targetDist: what the
        // interaction targets and how far the holder is from it; outranked: Priority() found no push that may outrank it;
        // human: not a pet; household: player-controlled; on / hhOn: laneholderpush / laneholderpushhh; sinceMin: sim-min
        // since this holder's last forced push (negative = never).
        public static int Decide(bool due, bool walking, bool privacy, bool order, bool standing, bool partner, int target, float targetDist,
            bool outranked, bool human, bool household, bool on, bool hhOn, float sinceMin)
        {
            if (!due) return kNotDue;
            if (walking) return kWalking;
            if (privacy) return kPrivacy;
            if (order) return kOrder;
            if (!human) return kPet;
            if (!standing) return kPosture;
            if (partner) return kPartner;
            if (target == kTgtObject && !(targetDist > kSlotM)) return kAtSlot;
            if (outranked) return kOutranked;
            if (household && !hhOn) return on ? kExempt : kWould;
            if (sinceMin >= 0f && sinceMin < kCooldownMin) return kCooling;
            return on ? kGo : kWould;
        }

        // Levels as InteractionPriorityLevel numbers: Zero 0, Autonomous 1, NonCriticalNPCBehavior 2, UserDirected 3.
        public const int kLvAutonomous = 1;

        // The push priority: the waiter's when it is strictly higher than the holder's (EA's own rule takes it); else one
        // value step above the holder's when the holder is autonomous (level <= Autonomous); else none (false: outranked).
        public static bool Priority(int waiterLevel, float waiterValue, int holderLevel, float holderValue, out int level, out float value)
        {
            if (Compare(waiterLevel, waiterValue, holderLevel, holderValue) > 0) { level = waiterLevel; value = waiterValue; return true; }
            level = holderLevel; value = holderValue + 1f;
            if (holderLevel > kLvAutonomous || !(value > holderValue)) { level = -1; value = 0f; return false; }  // NaN / huge values: none
            return true;
        }

        // InteractionPriority.CompareTo
        public static int Compare(int aLevel, float aValue, int bLevel, float bValue)
        {
            if (aLevel != bLevel) return aLevel > bLevel ? 1 : -1;
            if (aValue > bValue) return 1;
            if (aValue < bValue) return -1;
            return 0;
        }

        // standwaitlane's due: the game's push refused at least kDueRefusals times in this wait
        public static bool StandWaitDue(int notTaken) { return notTaken >= kDueRefusals; }
    }
}
