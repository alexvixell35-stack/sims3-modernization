namespace Ts3Fixes
{
    public static class RegRoleNullCore
    {
        // regrolenull: answer EA's own "no register" (false) before EA's TryGetRegister body runs? Only when the switch is on
        // and the tender has no role (EA's `role == null && role.RoleGivingObject == null` then throws). A null tender throws
        // the same way. A role with no giver is EA's own false already, so it goes to EA's body.
        public static bool Skip(bool on, bool tenderNull, bool roleNull)
        {
            return on && (tenderNull || roleNull);
        }
    }
}
