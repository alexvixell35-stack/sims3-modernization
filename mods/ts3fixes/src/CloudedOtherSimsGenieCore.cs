// docs/12392 section 8.1: when a genie is an ordinary resident (pure; game side in CloudedOtherSimsGenie.cs).
namespace Ts3Fixes
{
    public static class OtherSimsGenieCore
    {
        // null = free: may lose its body and is made again by our own return
        public static string Keeps(bool off, bool occult, bool tied, bool home, bool household)
        {
            if (off) return "genie:off";
            if (!occult) return "genie:unknown";
            if (tied) return "genie:lamp";
            if (!home) return "genie:no home";
            if (household) return "genie:household";
            return null;
        }
    }
}
