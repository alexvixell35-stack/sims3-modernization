namespace Ts3Fixes
{
    // Game-independent rule of alarmquitremove (AlarmQuit.cs, docs/358 §17.7). Offline self-check with a model of the
    // game's alarm managers: tools/selftest/alarmquit.
    public static class AlarmQuitCore
    {
        // World quit, one of our static handles of an alarm on AlarmManager.Global. `held`: the handle is not the invalid
        // one. true = remove the alarm now, from the manager that issued the handle, and forget the handle, so the next
        // world's starter adds its alarm without a RemoveAlarm of a number from another manager.
        // Not "forget without removing": when the global slot is not emptied at world quit, the game carries our ownerless
        // alarm into the next world's manager and it would run twice. Not "skip the removal when the manager changed":
        // the same.
        public static bool RemoveAtQuit(bool on, bool held) { return on && held; }
    }
}
