// docs/12392 package P: when a rider or a carried child is asked to part (pure; game side in CloudedOtherSimsPairs.cs).
namespace Ts3Fixes
{
    public static class OtherSimsPairsCore
    {
        public const int kOther = 0, kRide = 1, kChild = 2, kPet = 3;

        // null = push now. Sim-minutes; sincePush below 0 = never pushed
        public static string Hold(int kind, bool household, bool onLot, bool unseen, bool queued, double together, double rideMin, double sincePush, double limitMin, double retryMin)
        {
            if (household) return "pair with the household";
            if (kind == kPet) return "carried pet";
            if (kind != kRide && kind != kChild) return "carried, posture not known";
            if (!onLot) return "pair not on the lot";
            if (!unseen) return "pair seen";
            if (sincePush >= 0 && sincePush < limitMin) return "pushed, not apart yet";
            if (sincePush >= 0 && sincePush < limitMin + retryMin) return "push failed, tried again later";
            if (queued) return "EA's own is queued";
            if (kind == kRide && together < rideMin) return "riding";
            return null;
        }
    }
}
