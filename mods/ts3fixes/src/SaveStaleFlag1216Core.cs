namespace Ts3Fixes
{
    // Game-independent rule of SaveStaleFlag1216.cs (docs/2074). Self-check: tools/selftest/ssffix1216.
    public static class SaveStaleFlag1216Core
    {
        // OptionsModel.mSaveInProgress still true when a world has just finished loading: no save of this world can have started,
        // so the flag is a leftover of a save task that died with the previous world (travel inside an async save).
        public static bool ShouldClear(bool on, bool flag) { return on && flag; }
    }
}
