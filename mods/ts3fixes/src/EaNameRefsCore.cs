namespace Ts3Fixes
{
    // eanamerefs (docs/2214): the game-independent part. EA code names a visual effect or a sound by a string that no
    // installed pack holds (checked 2026-12-19 against the effect name table of every pack and the FNV-64 instance ids of
    // every audio tuning resource), while the effect or sound EA made for that spot exists under a near name. Only
    // these exact strings are remapped; any other name is passed through.
    public static class EaNameRefsCore
    {
        // EiffelTower.TurnOnWooHooEffect (EP1): the only Eiffel Tower woohoo effect in any pack is the petals one.
        public const string EiffelWooHooAsked = "ep1EiffelTowerWooHoo";
        public const string EiffelWooHooReal = "ep1EiffelTowerWooHooPetals";
        // Cooking.SetupAmbientRabbitholeSkillClassSounds, future world (EP11): EA's name carries a trailing space; the
        // present-day branch of the same method plays the name without it.
        public const string CookClassFutureAsked = "rhole_school_cook_class_oneshot ";
        public const string CookClassReal = "rhole_school_cook_class_oneshot";

        // The name to hand to the game: the real one when the switch is on and the asked name is one of the dead ones.
        public static string Pick(bool on, string asked)
        {
            if (!on || asked == null) return asked;
            if (asked == EiffelWooHooAsked) return EiffelWooHooReal;
            if (asked == CookClassFutureAsked) return CookClassReal;
            return asked;
        }
    }
}
