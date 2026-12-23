namespace Ts3Fixes
{
    // Game-independent rule of consignreturnhh (ConsignReturn.cs, docs/2099). Self-check: tools/selftest/consignreturn.
    public static class ConsignReturnCore
    {
        // What happens to one object that was consigned when the trip home started. 0 = leave it, 1 = undo the consign's
        // DisableInteractions (EnableInteractions once), 2 = would undo it (switch off).
        public const int kLeave = 0, kEnable = 1, kWould = 2;
        // mutant: ["destroyed enabled","if (gone || !disabled) return kLeave;","if (!disabled) return kLeave;"]
        // mutant: ["off enables","return on ? kEnable : kWould;","return kEnable;"]
        // gone: null, or EA destroyed it (its Sim was not found in the world); disabled: its interactions are still off.
        public static int Decide(bool on, bool gone, bool disabled)
        {
            if (gone || !disabled) return kLeave;
            return on ? kEnable : kWould;
        }
    }
}
